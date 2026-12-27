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
            box.SetRule("p",destination,true);
            Check(box.Reconcile().items.Count==0,"no retroactive automatic sharing");
            project.commits=project.commits.Concat(new[]{
                new GitVault.Commit{id="S02",key=key,b="b",auto=true},
                new GitVault.Commit{id="S03",key=key,b="b"},
                new GitVault.Commit{id="R02",key=key,b="main"}}).ToArray();
            ids.Add("S02",new string('3',40));ids.Add("S03",new string('4',40));ids.Add("R02",new string('5',40));
            save(); // simulate interruption between vault persistence and queue discovery
            box=new NasOutbox(dir,44,store);
            var item=box.Reconcile().items.Single();
            Check(item.version=="S02"&&item.oid==ids["S02"],"recover only the authorized automatic version");
            Check(box.Enqueue(destination,"p","S02",key,item.oid).items.Count==1,"recover idempotently after restart");
            Deny(()=>box.Enqueue(destination,"p","S02",key,ids["S03"]),"wrong Git ID");
            Deny(()=>new NasOutbox(dir,45,store).Reconcile(),"wrong local account");
            Deny(()=>box.Send(new NasStore(Path.Combine(dir,"other")),null,item.id),"wrong NAS root");
            box.Remove(item.id);
            Check(new NasOutbox(dir,44,store).Reconcile().items.Count==0,"cancelled item stays cancelled");
            ids["R02"]=ids["R01"];save();
            Deny(()=>box.Reconcile(),"changed consent boundary");
            File.WriteAllText(Path.Combine(dir,"nas-outbox.json"),"{",Program.Utf);
            Deny(()=>box.Reconcile(),"invalid queue is never sent");
            Check(!Directory.Exists(destination),"queue tests perform no network writes");
            foreach(var bad in new[]{@"D:relative",@"\relative",@"\\incomplete",@"C:\",@"C:\root\PartTree-v1\objects"})
                Deny(()=>NasSettings.Normalize(bad),"reject ambiguous or internal NAS path "+bad);
        }
        public static int Main(){
            try{Resolve();Queue();Console.WriteLine("PASS "+passed+" engineering checks");return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
