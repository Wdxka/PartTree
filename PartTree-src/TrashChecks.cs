using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form {}
    static class TrashChecks {
        const long User=731;
        static int passed;
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateHardLink(string link,string original,IntPtr security);
        static void Check(bool value,string name) {
            if(!value)throw new Exception(name);
            passed++;
        }
        static void Refuse(Action f,string name) {
            try { f(); } catch(IOException){passed++;return;} catch(InvalidDataException){passed++;return;}
            throw new Exception("Expected refusal: "+name);
        }
        static string Pack(object x){return Store.Json().Serialize(x);}
        static string Digest(string p){return Program.Hash(File.ReadAllBytes(p));}
        static Dictionary<string,string> Tree(string folder) {
            return Directory.GetFiles(folder,"*",SearchOption.AllDirectories).ToDictionary(x=>x,Digest);
        }
        static void Intact(string folder,Dictionary<string,string> before,string name) {
            var after=Tree(folder);
            Check(after.Count==before.Count&&before.All(x=>after.ContainsKey(x.Key)&&after[x.Key]==x.Value),name);
        }
        static string FileIn(string home,string name,string value) {
            string path=Path.Combine(home,name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,value,Program.Utf);
            return path;
        }
        static object Project(string id,string collab,string token,string key,string next=null) {
            var commits=new List<object>{
                new {id="R01",b="main",key,title="first",user="Tester",time="2026-01-01T00:00:00Z",parents=new string[0]}
            };
            if(next!=null)commits.Add(new {id="S01",b="a",key=next,title="latest",user="Tester",time="2026-02-01T00:00:00Z",parents=new[]{"R01"}});
            return new {id,collabId=collab,name=id,work="a",owner="Tester",commits,
                branches=new object[]{new {id="main",head="R01"},new {id="a",head=next==null?"R01":"S01",token}},
                releases=new object[0],tasks=new {name="Task-"+id},futureField=new[]{21,22,23}};
        }
        static string Label(string name){return "trash-check-"+Guid.NewGuid().ToString("N").Substring(0,8)+"-"+name;}
        static void Projects(string home) {
            string root=Path.Combine(home,"vault");
            var store=new Store(root);
            var git=new GitVault(root,store);
            var queue=new NasOutbox(home,User,store);
            var trash=new ProjectTrash(home,User,store,git,queue);
            string work=Path.Combine(home,"work"),extra=Path.Combine(home,"second"),nas=Path.Combine(home,"remote");
            string part=FileIn(work,"上壳.SLDPRT","shared");
            string token=store.Register(work),first=store.Snapshot(token);
            string sharedHash=store.Files(first).Single().h;
            string unique=FileIn(work,"卡扣.SLDPRT","private-part");
            string second=store.Snapshot(token),exclusive=store.Files(second).Single(x=>x.p=="卡扣.SLDPRT").h;
            FileIn(extra,"总装.SLDASM","assembly");
            FileIn(extra,"上壳.SLDPRT","shared");
            string also=store.Register(extra),third=store.Snapshot(also);
            File.WriteAllText(Path.Combine(extra,"上壳.SLDPRT"),"revised");
            string fourth=store.Snapshot(also);
            var projects=new object[]{Project("delete","p-1",token,first,second),Project("later","p-2",token,first),Project("keep","p-2",also,third,fourth),
                new {id="sample",demo=true,commits=new[]{new {id="R01",key="sample"}}}};
            var ids=git.Save(Pack(new {projects,current="keep",removedProjects=new string[0]}));
            FileIn(nas,"PartTree-v1/test.json","remote");FileIn(home,"sw-recovery/test.SLDPRT","backup");
            string peer=FileIn(home,"accounts/881/vault/projects.json","independent");
            var legacy=queue.Snapshot();
            foreach(string id in new[]{"delete","keep"})
                legacy.rules.Add(new NasOutbox.Rule{project=id,root=nas,cursor=1,anchor=ids[id]["R01"]});
            Store.Atomic(Path.Combine(home,"nas-outbox.json"),Pack(legacy));
            queue.Enqueue(nas,"delete","S01",second,ids["delete"]["S01"]);
            queue.Enqueue(nas,"keep","R01",third,ids["keep"]["R01"]);
            GitHubLink.Set(home,"delete","org/discard");GitHubLink.Set(home,"keep","org/keep");
            var paths=new[]{"collab-cache/p-1.json","collab-cache/p-1.json.bak","collab-outbox/p-1.json","collab-outbox/p-1.json.bak"};
            foreach(string path in paths)FileIn(home,path,"private");
            string pending=FileIn(home,"collab-outbox/p-2.json","other");
            string cache=FileIn(home,"collab-cache/p-2.json","other");
            string[] removed={"sample","delete","later"};
            git.Save(Pack(new {projects,current="keep",removedProjects=removed,preferences=new {skin="blue"}}));
            string original=store.Load();
            var before=Tree(home);
            Refuse(()=>trash.Preview("keep",false),"active visible project");
            Refuse(()=>trash.Preview("unknown",false),"unknown id");
            Refuse(()=>trash.Preview("../work",false),"path as id");
            Refuse(()=>trash.Preview("delete",true),"ambiguous scope");
            Refuse(()=>trash.Commit("fake","yes"),"made up ticket");
            Refuse(()=>git.Save(Pack(new {projects=projects.Take(3),current="keep",removedProjects=new[]{"delete","later"}})),"regular save removes demo");
            var one=trash.Preview("delete",false);
            Check(one.uploads==1&&one.collab==1&&one.shared==1&&one.objects==1&&one.bytes==new FileInfo(unique).Length&&one.versions==2,"preview counts");
            Refuse(()=>trash.Commit(one.ticket,""),"missing confirmation");
            Refuse(()=>trash.Commit(one.ticket,"yes"),"ticket consumed");
            Refuse(()=>trash.Commit(trash.Preview("",true).ticket,"yes"),"bulk needs its own confirmation");
            Intact(home,before,"previews and refusals leave everything unchanged");

            var outdated=trash.Preview("delete",false);
            git.Save(Pack(new {projects,current="keep",removedProjects=new[]{"sample","later"}}));
            Refuse(()=>trash.Commit(outdated.ticket,"yes"),"restored between preview and commit");
            git.Save(original);
            outdated=trash.Preview("delete",false);
            queue.Remove(queue.Snapshot().items.Single(i=>i.project=="delete").id);
            Refuse(()=>trash.Commit(outdated.ticket,"yes"),"upload queue changes after preview");
            string rogue=FileIn(git.DirectoryOf("delete"),"accidental.SLDPRT","stray");
            Refuse(()=>trash.Preview("delete",false),"unexpected file in bare project repository");
            File.Move(rogue,Path.Combine(home,"rescued.SLDPRT"));
            string linked=Path.Combine(home,"hardlink");
            Check(CreateHardLink(linked,store.ObjectPath(exclusive),IntPtr.Zero),"create hard-linked isolated fixture");
            Refuse(()=>trash.Preview("delete",false),"hard-linked object");
            File.Delete(linked);

            var prior=Tree(home);
            var block=trash.Preview("delete",false);
            using(File.Open(store.ObjectPath(exclusive),FileMode.Open,FileAccess.Read,FileShare.Read))
                Refuse(()=>trash.Commit(block.ticket,"yes"),"locked exclusive file");
            Intact(home,prior,"rollback restores repository and manifest");
            git.ReadLog("delete");git.ReadLog("keep");
            block=trash.Preview("delete",false);
            using(File.Open(Path.Combine(root,"projects.json"),FileMode.Open,FileAccess.Read,FileShare.Read))
                Refuse(()=>trash.Commit(block.ticket,"yes"),"locked index");
            Intact(home,prior,"rollback after metadata update");
            Check(!trash.RestartRequired,"unlocked after rollback");

            var ready=trash.Preview("delete",false);
            var result=trash.Commit(ready.ticket,"yes");
            Check(result.ids.SequenceEqual(new[]{"delete"})&&!result.cleaning,"commit one");
            Refuse(()=>trash.Commit(ready.ticket,"yes"),"successful ticket cannot replay");
            Refuse(()=>git.Save(original),"stale UI cannot recreate removed project");
            Check(!Directory.Exists(git.DirectoryOf("delete"))&&!File.Exists(store.ObjectPath(exclusive))&&
                !File.Exists(Path.Combine(root,"manifests",second+".json")),"private history, manifest and snapshot deleted");
            Check(store.Files(first).Count==1&&File.Exists(store.ObjectPath(sharedHash))&&store.Folder(token)==work,"other removed project shares same manifest and token");
            Check(paths.All(x=>!File.Exists(Path.Combine(home,x)))&&File.Exists(pending)&&File.Exists(cache),"only exclusive collaboration files removed");
            Check(GitHubLink.Get(home,"delete")==""&&GitHubLink.Get(home,"keep").Contains("org/keep"),"only local remote binding removed");
            Check(result.queue.items.Single().project=="keep"&&queue.Snapshot().rules.Single().project=="keep","pending versions and rules filtered");
            Check(!store.Load().Contains("Task-delete")&&store.Load().Contains("Task-keep")&&store.Load().Contains("futureField")&&store.Load().Contains("blue"),"unknown UI fields preserved");
            var backups=Directory.GetFiles(root,"*.bak").Concat(Directory.GetFiles(home,"*.bak")).Select(path=>File.ReadAllText(path)).ToArray();
            Check(backups.All(x=>!x.Contains("delete")&&!x.Contains("org/discard"))&&backups.Any(x=>x.Contains("Task-keep")),"backups keep other history and remove all deleted records");
            Check(!Directory.GetDirectories(root,"purge-*").Any()&&!Directory.GetFiles(root,"trash-*.json").Any(),"no private staging left");
            git.ReadLog("later");git.ReadLog("keep");
            var bulk=trash.Preview("",true);
            Check(bulk.ids.Length==2&&bulk.shared==1&&bulk.bytes==0&&bulk.collab==0,"shared historical object and collaboration id retained");
            result=trash.Commit(bulk.ticket,"清空");
            Check(!result.cleaning&&!Directory.Exists(git.DirectoryOf("later"))&&File.Exists(cache)&&File.Exists(pending),"clear bin keeps active project");
            Refuse(()=>trash.Preview("",true),"empty bin");
            Check(!File.ReadAllText(Path.Combine(root,"projects.json.bak")).Contains("later")&&
                !File.ReadAllText(Path.Combine(root,"folders.json.bak")).Contains(token),"backup project records and tokens filtered");
            Refuse(()=>store.Folder(token),"last reference to folder token gone");
            Check(store.Folder(also)==extra&&File.Exists(store.ObjectPath(sharedHash))&&!File.Exists(Path.Combine(root,"manifests",first+".json")),"different manifest retained same object");
            var outDir=Directory.CreateDirectory(Path.Combine(home,"copies")).FullName;
            var restored=store.Restore(third,outDir,git.Files("keep","R01",third));
            Check(File.ReadAllText(Path.Combine(restored,"上壳.SLDPRT"))=="shared","retained older revision still restorable");
            Check(File.ReadAllText(unique)=="private-part"&&File.ReadAllText(part)=="shared"&&File.ReadAllText(peer)=="independent"&&
                File.ReadAllText(Path.Combine(nas,"PartTree-v1/test.json"))=="remote"&&
                File.ReadAllText(Path.Combine(home,"sw-recovery/test.SLDPRT"))=="backup","protect work tree, recovery, NAS and another account");
            Check(store.Register(work)!=token,"work folder can be re-registered");
            git.ReadLog("keep");
        }

        // Interrupt an actual child process on each side of the atomic index switch.
        static void Interrupt(string folder,string step) {
            var tx=new TrashTransaction(folder,User);
            tx.Drop("collab-cache/p-1.json");
            tx.Replace("vault/folders.json","original","updated");
            tx.Replace(TrashTransaction.Index,"before","after");
            tx.Checkpoint=name=>{if(name==step)Environment.Exit(73);};
            tx.Apply();
        }
        static void Restart(string home,string step,bool committed) {
            string first=FileIn(home,"collab-cache/p-1.json","cache");
            string index=FileIn(home,TrashTransaction.Index,"before");
            string folders=FileIn(home,"vault/folders.json","original");
            using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--interrupt \""+home+"\" "+step){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
            })){
                Check(child.WaitForExit(20000)&&child.ExitCode==73,"interruption point reached");
            }
            Check(File.Exists(Path.Combine(home,"vault/trash-pending.json")),"interrupted operation has durable journal");
            Refuse(()=>new TrashTransaction(home,User+1).Recover(),"other user cannot process journal");
            var tx=new TrashTransaction(home,User);
            if(committed){
                var stage=Directory.GetDirectories(Path.Combine(home,"vault"),"purge-*").Single();
                using(File.Open(Path.Combine(stage,"000000"),FileMode.Open,FileAccess.Read,FileShare.Read))
                    Check(!tx.Recover(),"locked staged file defers final cleanup");
                Check(File.Exists(Path.Combine(home,"vault/trash-committed.json")),"commit marker retained");
                File.WriteAllText(first,"new cache");
                File.WriteAllText(index,"new save");
                Check(tx.Recover()&&File.ReadAllText(index)=="new save"&&File.ReadAllText(first)=="new cache"&&File.ReadAllText(folders)=="updated","cleanup cannot touch newly recreated data");
            } else {
                Check(tx.Recover()&&File.ReadAllText(index)=="before"&&File.ReadAllText(first)=="cache"&&File.ReadAllText(folders)=="original","interruption restores original files and metadata");
            }
            Check(tx.Recover()&&!Directory.GetFileSystemEntries(Path.Combine(home,"vault"),"purge-*").Any()&&
                !Directory.GetFiles(Path.Combine(home,"vault"),"trash-*.json").Any(),"idempotent recovery");
        }
        static void Boundaries(string home){
            string source=FileIn(home,"work/原图.SLDPRT","test");
            var tx=new TrashTransaction(home,User);
            foreach(var bad in new[]{"../vault/projects.json","vault/../work/原图.SLDPRT","vault/repos/../../repo.git","vault/repos/con.git",
                "collab-cache/../secrets.json","vault/projects.json",source,@"\\server\share\project.git","sw-recovery/test.json","vault/repos/foo.git:bar"})
                Refuse(()=>tx.Drop(bad),"reject unmanaged path");
            var journal=new TrashTransaction.Journal{account=User,id=Guid.NewGuid().ToString("N"),entries=new List<TrashTransaction.Entry>{
                new TrashTransaction.Entry{path="../work/原图.SLDPRT"},new TrashTransaction.Entry{path=TrashTransaction.Index,before=new String('1',64),after=new String('2',64)}
            }};
            FileIn(home,"vault/trash-pending.json",Pack(journal));
            Refuse(()=>tx.Recover(),"reject malformed journal");
            Check(File.ReadAllText(source)=="test","boundary sentinel");
        }
        public static int Main(string[] args) {
            try {
                string root=AppDomain.CurrentDomain.BaseDirectory;
                if(args.Length==3&&args[0]=="--interrupt"){
                    string child=Path.GetFullPath(args[1]);
                    if(!child.StartsWith(Path.Combine(root,"trash-check-"),StringComparison.OrdinalIgnoreCase)||
                        !String.Equals(Path.GetDirectoryName(child),root.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return 1;
                    Interrupt(child,args[2]);return 2;
                }
                Projects(Path.Combine(root,Label("projects")));
                Boundaries(Path.Combine(root,Label("boundaries")));
                Restart(Path.Combine(root,Label("rollback")),"vault/folders.json",false);
                Restart(Path.Combine(root,Label("committed")),TrashTransaction.Index,true);
                Console.WriteLine("PASS "+passed+" permanent deletion and recovery checks");
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
