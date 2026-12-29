using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form { }
    static class EngineeringChecks {
        static int passed;
        static void Check(bool condition,string label){
            if(!condition)throw new Exception(label);
            passed++;Console.WriteLine("PASS "+label);
        }
        static void Deny(Action check,string label){
            try{check();}catch(IOException){Check(true,label);return;}catch(InvalidDataException){Check(true,label);return;}
            throw new Exception("Allowed: "+label);
        }
        static Store.Entry Entry(string name,char hex){
            return new Store.Entry{p=name,h=new string(hex,64),size=12};
        }
        static void Resolve(){
            var fixedPart=Entry(@"parts\base.SLDPRT",'a');
            var left=new List<Store.Entry>{fixedPart,Entry("cap.SLDPRT",'b'),Entry("drawing.SLDDRW",'c')};
            var right=new List<Store.Entry>{fixedPart,Entry("cap.SLDPRT",'d'),Entry("layout.SLDASM",'e')};
            var rows=new List<GitVault.Difference>{
                new GitVault.Difference{path="cap.SLDPRT"},new GitVault.Difference{path="drawing.SLDDRW"},
                new GitVault.Difference{path="layout.SLDASM"}};
            var choices=new Dictionary<string,string>{{"cap.SLDPRT","source"},{"drawing.SLDDRW","main"},{"layout.SLDASM","source"}};
            var result=Resolution.Select(left,right,rows,choices);
            Check(result.Count==4&&result.Contains(fixedPart)&&result.Contains(right[1])&&result.Contains(left[2]),"mix main, source and unchanged files");
            choices["drawing.SLDDRW"]="source";
            choices["cap.SLDPRT"]="manual";
            result=Resolution.Select(left,right,rows,choices);
            Check(result.Count==3&&!result.Contains(left[2])&&result.Contains(left[1]),"explicit removal and manual main baseline");
            choices["layout.SLDASM"]="manual";
            Check(Resolution.Select(left,right,rows,choices).Contains(right[2]),"manual selection falls back to available file");
            choices["cap.SLDPRT"]="guess";
            Deny(()=>Resolution.Select(left,right,rows,choices),"invalid resolution");
            choices.Remove("cap.SLDPRT");
            Deny(()=>Resolution.Select(left,right,rows,choices),"missing choice");
            Deny(()=>Resolution.Select(left,right,rows,rows.ToDictionary(r=>r.path,r=>"main")),"no changes");
            Deny(()=>Resolution.Select(left,new List<Store.Entry>(),left.Select(e=>new GitVault.Difference{path=e.p}).ToList(),left.ToDictionary(x=>x.p,x=>"source")),"all files removed");
            Check(left.Count==3&&right.Count==3&&left[1].h!=right[1].h,"source manifests stay intact");
        }
        static void Queue(){
            var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"engineering-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(dir);
            Program.Home=dir;
            var root=Path.Combine(dir,"vault");
            var store=new Store(root);
            var destination=Path.Combine(dir,"isolated");
            var key=new string('a',64);
            var project=new GitVault.Project{id="p",name="synthetic",commits=new[]{
                new GitVault.Commit{id="R01",key=key,b="main"},new GitVault.Commit{id="S01",key=key,b="a",auto=true}}};
            var ids=new Dictionary<string,string>{{"R01",new string('1',40)},{"S01",new string('2',40)}};
            var data=new GitVault.State{projects=new[]{project},git=new Dictionary<string,Dictionary<string,string>>{{"p",ids}}};
            Action save=()=>store.Save(Store.Json().Serialize(data));
            save();
            var box=new NasOutbox(dir,44,store);
            var legacy=box.Snapshot();
            legacy.rules.Add(new NasOutbox.Rule{project="p",root=destination,cursor=2,anchor=ids["S01"]});
            Store.Atomic(Path.Combine(dir,"nas-outbox.json"),Store.Json().Serialize(legacy));
            Check(box.Snapshot().items.Count==0,"no retroactive automatic sharing");
            project.commits=project.commits.Concat(new[]{
                new GitVault.Commit{id="S02",key=key,b="b",auto=true},
                new GitVault.Commit{id="S03",key=key,b="b"},
                new GitVault.Commit{id="R02",key=key,b="main"}}).ToArray();
            ids.Add("S02",new string('3',40));ids.Add("S03",new string('4',40));ids.Add("R02",new string('5',40));
            save(); // simulate interruption between vault persistence and queue discovery
            box=new NasOutbox(dir,44,store);
            Check(box.Snapshot().items.Count==0&&box.Snapshot().rules.Single().cursor==2,"old sharing rule is inert on startup");
            var item=box.Enqueue(destination,"p","S02",key,ids["S02"]).items.Single();
            Check(item.version=="S02"&&item.oid==ids["S02"],"explicit send pins the selected legacy version");
            Check(box.Enqueue(destination,"p","S02",key,item.oid).items.Count==1,"recover idempotently after restart");
            Deny(()=>box.Enqueue(destination,"p","S02",key,ids["S03"]),"wrong Git ID");
            Deny(()=>new NasOutbox(dir,45,store).Snapshot(),"wrong local account");
            Deny(()=>box.Send(new NasStore(Path.Combine(dir,"other")),null,item.id),"wrong NAS root");
            data.removedProjects=new[]{"p"};save();
            var paused=new NasOutbox(dir,44,store);
            Check(paused.Snapshot().items.Single().id==item.id,"removed project keeps queued version on restart");
            Deny(()=>paused.Send(new NasStore(destination),null,item.id),"removed project blocks queued upload");
            Deny(()=>paused.Enqueue(destination,"p","S03",key,ids["S03"]),"removed project blocks new uploads");
            Check(paused.Snapshot().rules.Count==1,"removing a project keeps legacy settings inert");
            data.removedProjects=new string[0];save();
            var resumed=box.Snapshot();
            Check(resumed.items.Single().oid==item.oid&&resumed.rules.Single().project=="p","restoring retains the authorized snapshot and rule");
            box.Remove(item.id);
            Check(new NasOutbox(dir,44,store).Snapshot().items.Count==0,"cancelled item stays cancelled");
            project.commits=project.commits.Concat(new[]{new GitVault.Commit{id="S04",key=key,b="b",auto=true}}).ToArray();
            ids.Add("S04",new string('6',40));save();
            Check(box.Snapshot().items.Count==0&&new NasOutbox(dir,44,store).Snapshot().items.Count==0,
                "new legacy snapshots never enter the queue");
            Check(box.RemoveLegacyRule("p").rules.Count==0&&box.Snapshot().items.Count==0,"forget a legacy sharing rule without sending anything");
            File.WriteAllText(Path.Combine(dir,"nas-outbox.json"),"{",Program.Utf);
            Deny(()=>box.Snapshot(),"invalid queue is never sent");
            Check(!Directory.Exists(destination),"queue tests perform no network writes");
            foreach(var bad in new[]{@"D:relative",@"\relative",@"\\incomplete",@"C:\",@"C:\root\PartTree-v1\objects"})
                Deny(()=>NasSettings.Normalize(bad),"reject ambiguous or internal NAS path "+bad);
        }
        static void Delivery(){
            var home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"delivery-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Program.Home=home;
            var work=Directory.CreateDirectory(Path.Combine(home,"work")).FullName;
            var output=Directory.CreateDirectory(Path.Combine(home,"packages")).FullName;
            var root=Path.Combine(home,"vault");
            var store=new Store(root);
            var vault=new GitVault(root,store);
            var part=Path.Combine(work,"=component.SLDPRT");
            File.WriteAllText(part,"CAD001",Program.Utf);
            File.WriteAllText(Path.Combine(work,"加工.StEp"),"ISO-10303-21;",Program.Utf);
            File.WriteAllText(Path.Combine(work,"BOM.xlsx"),"materials",Program.Utf);
            var key=store.Snapshot(store.Register(work));
            const string date="2020-08-10T16:00:00Z";
            var record=new GitVault.Project{id="archive",name="archive",commits=new[]{
                new GitVault.Commit{id="R01",key=key,b="main",title="fixture",user="engineer",time=date,parents=new string[0]}},
                branches=new[]{new GitVault.Branch{id="main",head="R01"}},
                releases=new[]{new GitVault.Release{name="old",@ref="R01",time=date}}};
            vault.Save(Store.Json().Serialize(new GitVault.State{projects=new[]{record}}));
            var links=Store.Json().Deserialize<GitVault.State>(vault.Load()).git["archive"];
            Func<string,string[],string> visibility=(active,removed)=>Store.Json().Serialize(
                new {current=active,projects=new[]{record},removedProjects=removed});
            Deny(()=>vault.Save(visibility("archive",new[]{"archive"})),"cannot activate a removed project");
            Deny(()=>vault.Save(visibility("archive",new[]{"bad"})),"unknown removal ID rejected");
            Deny(()=>vault.Save(visibility("",new[]{"archive","archive"})),"duplicate removal rejected");
            Deny(()=>vault.Save("{\"projects\":[]}"),"removal cannot discard Git-backed projects");
            vault.Save(visibility("",new[]{"archive"}));
            var reopened=new GitVault(root,new Store(root));
            var restored=Store.Json().Deserialize<GitVault.State>(reopened.Load());
            Check(restored.IsRemoved("archive")&&!reopened.Empty&&restored.git["archive"]["R01"]==links["R01"],
                "empty picker is persistent without freeing the vault");
            var after=reopened.Save(visibility("archive",new string[0]))["archive"];
            Check(after.Count==links.Count&&links.All(k=>after[k.Key]==k.Value)&&File.ReadAllText(part)=="CAD001",
                "restore keeps original Git commit, tag and CAD contents");
            Deny(()=>DeliveryPack.Create(store,vault,"archive",0,"R01",key,work),"reject delivery inside a work folder");
            var frames=new List<TransferProgress.Update>();
            var meter=new TransferProgress(frames.Add,0);
            DeliveryPack.Create(store,vault,"archive",0,"R01",key,output,meter);
            var archive=Directory.GetFiles(output,"*.zip").Single();
            var phases=frames.GroupBy(x=>x.stage).ToList();
            Check(phases.Count==3&&phases.All(group=>group.First().done==0&&group.Last().complete&&
                group.Last().done==group.Last().total&&group.Select(x=>x.done).SequenceEqual(group.Select(x=>x.done).OrderBy(x=>x)))&&
                phases[0].Last().count==3&&phases[1].Last().count==6&&phases[2].Last().total==new FileInfo(archive).Length,
                "ZIP export, read-back and final digest report separate, monotonic file and byte counts");
            var original=Program.Hash(File.ReadAllBytes(archive));
            Check(DeliveryPack.Cell("  =x").StartsWith("\"'")&&DeliveryPack.Cell("@x").StartsWith("\"'")&&DeliveryPack.Cell("a\"b")=="\"a\"\"b\"",
                "neutralize spreadsheet formula cells and escape quotes");
            using(var file=File.OpenRead(archive))
            using(var zip=new System.IO.Compression.ZipArchive(file,System.IO.Compression.ZipArchiveMode.Read))
            using(var reader=new StreamReader(zip.GetEntry("文件清单.csv").Open())){
                var text=reader.ReadToEnd();
                Check(text.Contains("\"加工.StEp\",STEP,")&&text.Contains("\"BOM.xlsx\",配套文件,")&&
                    zip.GetEntry("CAD/加工.StEp").Length==13&&zip.GetEntry("CAD/BOM.xlsx").Length==9,
                    "STEP and ordinary project attachments retain correct labels and payload in delivery");
            }
            var obj=store.ObjectPath(store.Files(key).Single(e=>e.p=="=component.SLDPRT").h);
            File.WriteAllText(obj,"BAD001",Program.Utf);
            frames.Clear();
            Deny(()=>DeliveryPack.Create(store,vault,"archive",0,"R01",key,output,meter),"reject same-size corrupt delivery object");
            Check(frames.Count(x=>x.complete)==1&&!frames.Last().complete&&frames.Last().action=="校验文件",
                "a failed ZIP read-back never completes verification or starts the final digest");
            Check(Directory.GetFiles(output).Length==1&&original==Program.Hash(File.ReadAllBytes(archive))&&File.ReadAllText(part)=="CAD001",
                "no incomplete ZIP and no overwrite after a failed export");
        }
        public static int Main(){
            try{Resolve();Queue();Delivery();Console.WriteLine("PASS "+passed+" engineering checks");return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
