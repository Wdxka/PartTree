using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form { }
    static class SyncChecks {
        static int count;
        static readonly CancellationToken None=CancellationToken.None;
        static void Check(bool ok,string message) {
            if(!ok)throw new Exception(message);
            Console.WriteLine("PASS "+message);count++;
        }
        static void Reject(Action work,string message) {
            try {work();}
            catch(Exception ex) {
                if(!(ex is IOException||ex is InvalidDataException||ex is OperationCanceledException))throw;
                Check(true,message);return;
            }
            throw new Exception("Unexpected success: "+message);
        }
        static string Json(object value){return Store.Json().Serialize(value);}
        static string Folder(string name) {return Directory.CreateDirectory(Path.Combine(Program.Home,name)).FullName;}
        sealed class Client {
            public readonly string folder,token,login;
            public readonly Store store;
            public readonly GitVault git;
            public readonly GitVault.Project project;
            public Dictionary<string,string> ids;
            public GitVault.Commit Last { get {return project.commits.Last();} }
            public void Save() {
                ids=git.Save(Json(new GitVault.State{projects=new[]{project}}))[project.id];
            }
            public Client(string user,string projectId="unit",string initial="start",Action<string> populate=null,bool draft=false) {
                login=user;
                var home=Folder(user+"-vault");
                store=new Store(home);git=new GitVault(home,store);
                folder=Folder(user+"-work");token=store.Register(folder);
                if(populate==null) {
                    File.WriteAllText(Path.Combine(folder,"图.SLDDRW"),"keep");
                    File.WriteAllText(Path.Combine(folder,"壳.SLDPRT"),initial);
                } else populate(folder);
                var first=new GitVault.Commit{id="R01",time="2026-05-08T01:00:00Z",title="初版",b="main",user="lead",parents=new string[0],key=store.Snapshot(token)};
                project=new GitVault.Project{id=projectId,owner="lead",name="同名项目",work="design",
                    branches=new[]{new GitVault.Branch{id="main",head="R01",name="主线"},
                         new GitVault.Branch{id="design",head="R01",name="个人设计",token=token,draft=draft}},
                    commits=new[]{first},releases=new GitVault.Release[0],reviews=new GitVault.Review[0]};
                Save();git.GitHubUser=login;
            }
            public GitVault.Commit Edit(string text,int day) {
                File.WriteAllText(Path.Combine(folder,"壳.SLDPRT"),text);
                return CommitChange(text,day);
            }
            public GitVault.Commit CommitChange(string text,int day) {
                var c=new GitVault.Commit {id="S"+project.commits.Length.ToString("D2"),b="design",time="2026-05-"+day.ToString("D2")+"T01:00:00Z",title=text,user=login,
                    parents=new[]{project.branches[1].head},@base="R01",key=store.Snapshot(token)};
                project.commits=project.commits.Concat(new[]{c}).ToArray();project.branches[1].head=c.id;Save();
                return c;
            }
            public string Publish(NasStore share,GitVault.Commit node) {
                return share.Publish(store,git,project.id,node.id,node.key);
            }
            public void Accept(SharedFetch f) {
                var incoming=new GitVault.Branch{id="tracking",name="NAS 远端",tracking=true};
                var labels=new Dictionary<string,string>();
                project.branches=project.branches.Concat(new[]{incoming}).ToArray();
                foreach(var item in f.steps) {
                    var c=new GitVault.Commit{id="S"+project.commits.Length.ToString("D2"),b=incoming.id,key=item.key,time="2026-05-24T01:00:00Z",user=login,
                        parents=item.parents.Select(x=>labels.ContainsKey(x)?labels[x]:x).ToArray(),title="收取 "+item.title,@base="R01",originOid=item.oid,originRecord=item.record};
                    labels.Add(item.oid,c.id);incoming.head=c.id;project.commits=project.commits.Concat(new[]{c}).ToArray();
                }
                Save();
            }
        }
        static string WriteRecord(string root,string raw) {
            string id=Program.Hash(Program.Utf.GetBytes(raw));
            File.WriteAllText(Path.Combine(root,"PartTree-v1","versions",id+".json"),raw,Program.Utf);
            return id;
        }
        static void Run() {
            var share=new NasStore(Folder("share"));
            var a=new Client("alpha");var b=new Client("beta");
            var first=a.project.commits[0];
            var baseId=a.Publish(share,first);
            Check(a.ids["R01"]==b.ids["R01"]&&b.Publish(share,b.Last)==baseId,"one shared root for independent repositories");
            var a1=a.Edit("clip",25);
            var b1=b.Edit("hole",22);
            var hidden=b.Edit("never-export",21);
            var b3=b.Edit("both holes",17);
            var r3=b.Publish(share,b3);
            var info=share.Describe(r3);
            Check(info.links.Length==3&&info.links[0].StartsWith(info.oid+" "),"export parent edges through private intermediate commits");
            Check(!Json(info).Contains("never-export")&&!File.Exists(Path.Combine(share.Root,"PartTree-v1","manifests",hidden.key+".json"))&&
                Directory.GetFiles(Path.Combine(share.Root,"PartTree-v1","objects"),"*",SearchOption.AllDirectories).Length==3,"no unselected CAD or private messages published");
            var r1=b.Publish(share,b1);
            Check(b.Publish(share,b3)==r3&&share.List().rows.Count==3,"late parent does not change a previously published record");
            var from=new RemoteSources.Source{kind="share",root=share.Root,branch="个人设计",sourceId="unit",anchor=r1};
            var service=new RemoteSources(a.store,null);
            var latest=service.Check(from,first.key,false,None);
            Check(latest.info.record==r3&&latest.info.time==b3.time&&latest.changed,"a descendant wins even when its clock runs backwards");
            var aRecord=a.Publish(share,a1);
            var graph=new SharedGraph(share.List().rows);
            var tips=graph.Heads(graph.rows.Where(x=>x.record.branch=="个人设计"));
            Check(tips.Length==2&&tips.Any(x=>x.id==aRecord)&&tips.Any(x=>x.id==r3),"two real tips remain visible after out-of-order publication");
            var paused=service.Check(from,a1.key,true,None,"unit");
            Check(!paused.ready&&paused.paused&&paused.routes==2&&paused.ticket=="","automatic fetch pauses at a fork");
            Reject(()=>service.Pull(latest.ticket,first.key,null,None),"fork after comparison invalidates an outstanding ticket");
            Reject(()=>service.Check(from,a1.key,false,None,"unit",r1),"cannot silently bind to an outdated ancestor");
            var view=service.Check(from,a1.key,false,None,"unit",r3,true);
            Check(view.fetch.steps.Count==2&&view.fetch.steps[0].record==r1&&view.fetch.steps[1].record==r3&&view.fetch.basis=="R01"&&
                  view.fetch.steps[1].parents.Single()==b.ids["S01"]&&!view.fetch.byContent,"plan reconstructs shared history without private intermediate snapshots");
            Check(view.fetch.objects==2&&view.download==14&&view.fetch.steps.All(x=>x.snapshot==null),"estimate unique missing bytes before any transfer");
            var part=b.store.Files(b3.key).Single(f=>f.p=="壳.SLDPRT");
            string obj=share.ObjectFile(part),saved=a.store.Load();
            var events=new List<TransferProgress.Update>();
            service.Progress=new TransferProgress(events.Add,0);
            var good=File.ReadAllBytes(obj);File.WriteAllBytes(obj,new byte[good.Length]);
            Reject(()=>service.Pull(view.ticket,a1.key,null,None),"same-length damage stops the batch");
            Check(events.Count(u=>u.bytes>0&&u.action!=null&&u.action.EndsWith("校验本机存档",StringComparison.Ordinal))==1,"an unchanged drawing in two revisions is read and verified only once in a batch");
            Check(!events.Any(u=>u.complete),"incomplete transfer does not report success");
            Check(a.store.Load()==saved&&File.ReadAllText(Path.Combine(a.folder,"壳.SLDPRT"))=="clip"&&
                  !File.Exists(a.store.ObjectPath(part.h)),"neither the Git index nor the working tree moves on failure");
            File.WriteAllBytes(obj,good);
            Reject(()=>service.Pull(view.ticket,a1.key,null,None),"failed ticket is consumed");
            view=service.Check(from,a1.key,false,None,"unit",r3,true);
            Check(view.download==10&&view.fetch.objects==1,"retry reuses the completed first snapshot");
            Reject(()=>service.Pull(view.ticket,a1.key,null,new CancellationToken(true)),"cancel a retry before import");
            Check(a.store.Load()==saved,"cancelled batch never advances any local ref");
            view=service.Check(from,a1.key,false,None,"unit",r3,true);
            events.Clear();
            var pulled=service.Pull(view.ticket,a1.key,null,None);
            var frames=events.Where(x=>x.count>0).ToList();
            Check(frames.All(x=>x.total==18&&x.count==3)&&frames.Last().complete&&frames.Last().done==18&&
                frames.Select(x=>x.done).SequenceEqual(frames.Select(x=>x.done).OrderBy(x=>x))&&
                frames.Any(x=>x.action.StartsWith("版本 2/2")&&x.done>0&&x.done<x.total),
                "one cumulative, monotonic meter across two revisions and three unique objects");
            Check(pulled.fetch.steps.All(x=>x.snapshot!=null)&&a.store.Load()==saved,"verified download is separate from reference updates");
            a.git.VerifiedImport=service.VerifiedImport;
            var item=pulled.fetch.steps[0];
            var fabricated=new GitVault.Commit{originOid=item.oid,originRecord=item.record,key=item.key,parents=new[]{"S01"}};
            Check(!service.VerifiedImport(a.project,fabricated),"verified origin refuses an unrelated first parent");
            fabricated.parents=new[]{"R01"};fabricated.key=a1.key;
            Check(!service.VerifiedImport(a.project,fabricated),"verified origin rejects a substituted manifest");
            a.Accept(pulled.fetch);
            var received=a.Last;
            Check(received.parents.Single()=="S02"&&a.project.commits[2].parents.Single()=="R01"&&a.project.branches[1].head=="S01"&&
                a.project.branches[0].head=="R01","read-only ancestry does not use the local work tip");
            var again=service.Check(from,a1.key,false,None,"unit",r3,true);
            Check(again.fetch.existing==received.id&&again.fetch.steps.Count==0&&again.download==0,"repeat fetch recognizes original Git ID across stores");
            var relative=Resolution.WorkComparison(a.store,a.git,"unit",received.id,a1.id,a.token);
            Check(relative.conflicts==1&&relative.rows[0].path=="壳.SLDPRT"&&relative.ancestor=="R01","real merge-base identifies competing changes");
            Reject(()=>Resolution.WorkComparison(a.store,a.git,"unit",received.id,a1.id,b.token),"cannot substitute a different working directory token");
            Reject(()=>Resolution.Create(a.store,a.git,"unit",received.id,a1.id,"R02",null,"{}",Folder("out"),a.token),"stale merge base cannot create a copy");
            var choices=new Dictionary<string,string>{{"壳.SLDPRT","main"}};
            var copy=Resolution.Create(a.store,a.git,"unit",received.id,a1.id,"R01",null,Json(choices),Folder("out"),a.token);
            Check(Json(copy).Contains("token")&&File.ReadAllText(Path.Combine(a.folder,"壳.SLDPRT"))=="clip","a history-only merge can retain local CAD");
            var other=new Client("other","other","different");
            var foreign=new RemoteSources(other.store,null);
            Reject(()=>foreign.Check(from,other.Last.key,false,None,"other",r3,true),"matching project name and version are not sufficient ancestry");
            var legacy=new NasStore(Folder("old-library"));
            var oldId=b.Publish(legacy,b3);
            string path=Path.Combine(legacy.Root,"PartTree-v1","versions",oldId+".json");
            var fields=Store.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
            fields.Remove("links");File.Move(path,path+".saved");
            string legacyId=WriteRecord(legacy.Root,Json(fields));
            Check(b.Publish(legacy,b3)==legacyId&&legacy.List().rows.Count==1,"reuse exact pre-0.10 record with baseKey");
            var past=new RemoteSources.Source{kind="share",sourceId="unit",root=legacy.Root,branch="个人设计"};
            var fresh=new Client("fresh");
            var legacyReader=new RemoteSources(fresh.store,null);
            var oldPlan=legacyReader.Check(past,fresh.Last.key,false,None,"unit",legacyId,true);
            Check(oldPlan.fetch.byContent&&oldPlan.fetch.basis=="R01","legacy base matching is explicit and marked");
            Check(service.Check(past,a1.key,true,None,"unit").paused,"unanchored old binding pauses on polling");
            fields.Remove("baseKey");
            var without=new NasStore(Folder("oldest-library"));
            Directory.CreateDirectory(Path.Combine(without.Root,"PartTree-v1","versions"));
            string oldNoBase=WriteRecord(without.Root,Json(fields));
            Check(b.Publish(without,b3)==oldNoBase&&without.List().rows.Count==1,"original record format stays idempotent");
            var follow=new RemoteSources.Source{kind="share",root=share.Root,branch="个人设计",sourceId="unit",anchor=r3,others=new[]{aRecord}};
            var localNext=a.Edit("clip again",26);
            a.Publish(share,localNext);
            var same=service.Check(follow,received.key,true,None,"unit");
            Check(same.ready&&!same.changed&&same.info.record==r3,"advancing the other known route does not disturb a subscription");
            var r4=b.Publish(share,b.Edit("adjust hole",16));
            var update=service.Check(follow,received.key,true,None,"unit");
            Check(update.ready&&update.changed&&update.info.record==r4&&update.fetch.steps.Single().parents.Single()==received.id,
                "both peers advance, the selected side remains unambiguous");
            var third=new Client("charlie");
            third.Publish(share,third.Edit("third concept",28));
            Check(service.Check(follow,received.key,true,None,"unit").paused,"a genuinely new route still pauses follow");
            Reject(()=>service.Pull(update.ticket,received.key,null,None),"a new third route before download stops an approved pull");
            var bad=share.Describe(r3);bad.links=new[]{bad.oid+" "+bad.oid};
            WriteRecord(share.Root,Json(bad));Check(share.List().rejected==1,"malformed ancestry never enters the catalog");
            var cycle=share.Describe(r3);var tip=cycle.oid;var parent=b.ids["S01"];
            cycle.links=new[]{tip+" "+parent,parent+" "+tip};
            Reject(()=>new SharedGraph(new[]{new NasStore.Row{id=r3,record=cycle}}),"cyclic ancestry rejected without recursion");
            var clash=share.Describe(r3);clash.key=a1.key;
            Reject(()=>new SharedGraph(graph.rows.Concat(new[]{new NasStore.Row{id="other",record=clash}})),"a Git ID cannot stand for different manifests");
            var fork=share.Describe(r3);fork.links=new[]{fork.oid+" "+a.ids["S01"]};
            Reject(()=>new SharedGraph(graph.rows.Concat(new[]{new NasStore.Row{id="other",record=fork}})),"contradictory parent assertions fail closed");
            var run=new GitRunner();
            foreach(var repo in new[]{a.git,b.git})run.Run(repo.DirectoryOf("unit"),"fsck --full --strict");
            Check(true,"both bare repositories pass git fsck");
        }
        static void TransferChecks() {
            const int length=2*1024*1024;
            var input=new byte[length];new Random(317).NextBytes(input);
            var c=new Client("transfer",populate:dir=>{
                File.WriteAllBytes(Path.Combine(dir,"A.step"),input);
                File.WriteAllBytes(Path.Combine(dir,"副本.STP"),input);
                File.WriteAllText(Path.Combine(dir,"空.txt"),"");
            });
            var share=new NasStore(Folder("transfer-share"));
            var events=new List<TransferProgress.Update>();
            var meter=new TransferProgress(events.Add,0);
            var id=share.Publish(c.store,c.git,c.project.id,c.Last.id,c.Last.key,meter);
            var frames=events.Where(x=>x.count>0).ToList();
            Check(frames.Count>12&&frames.All(x=>x.total==length&&x.count==2)&&frames.Last().complete&&
                frames.Select(x=>x.done).SequenceEqual(frames.Select(x=>x.done).OrderBy(x=>x)),
                "NAS upload counts identical content once, including zero-byte attachments");
            Check(frames.Any(x=>x.action=="上传文件"&&x.bytes>0&&x.bytes<x.length&&x.done==x.bytes*.5)&&
                frames.Any(x=>x.action=="NAS 回读校验"&&x.bytes>0&&x.done>length/2)&&frames.All(x=>!Path.IsPathRooted(x.file)),
                "chunk counters for one large file and a separate read-back pass");
            events.Clear();
            share.Publish(c.store,c.git,c.project.id,c.Last.id,c.Last.key,meter);
            Check(events.Any(x=>x.unit=="nasDelta"&&x.total==0&&x.index==2)&&events.All(x=>x.action!="上传文件"&&x.action!="核对 NAS 已有内容"),
                "JSON manifest reuses existing files without CAD read-back");
            events.Clear();
            share.Publish(c.store,c.git,c.project.id,c.Last.id,c.Last.key,meter,true);
            Check(events.Any(x=>x.action=="核对 NAS 已有内容"&&x.bytes>0)&&events.All(x=>x.action!="上传文件"),
                "repeated publish is shown as verification, not another transfer");
            events.Clear();
            var path=share.Take(c.store,id,Folder("transfer-download"),meter);
            Check(events.All(x=>x.total==2*length&&x.count==3)&&events.Last().complete&&
                events.Any(x=>x.action=="下载文件"&&x.bytes>0&&x.bytes<length)&&
                events.Any(x=>x.action=="回读校验"&&x.bytes>0&&x.bytes<length)&&c.store.Matches(c.store.Register(path),c.Last.key),
                "NAS download reports actual files, read-back progress and validated bytes");
            events.Clear();
            var cancel=new CancellationTokenSource();
            Reject(()=>c.store.Restore(c.Last.key,Folder("transfer-cancel"),stop:cancel.Token,
                progress:new TransferProgress(x=>{events.Add(x);if(x.bytes>0)cancel.Cancel();},0)),
                "can interrupt a single large copy between chunks");
            Check(events.All(x=>!x.complete)&&Directory.GetDirectories(Folder("transfer-cancel")).All(x=>x.EndsWith(".partial")),
                "cancel never claims success or exposes a finished folder");
            events.Clear();
            var slow=new TransferProgress(events.Add,60000);
            c.store.Inspect(c.token,c.Last.key,progress:slow);
            Check(events.Count<=4&&events.Last().complete,"throttled progress still delivers terminal data");
            events.Clear();
            var empty=new TransferProgress.Batch(meter,"empty",0,2);
            empty.Start("a",0);empty.Pass("empty");empty.Start("b",0);empty.Pass("empty");empty.Finish();
            Check(events.Last().complete&&events.Last().done==2&&events.All(x=>!double.IsNaN(x.done)&&x.done<=2),
                "zero-byte transfers use a bounded file counter");
        }
        static void ManualUpload(string tutorial=null) {
            bool real=tutorial!=null;
            string user=real?"tutorial-files":"project-files";
            var share=new NasStore(Folder(user+"-share"));
            var client=new Client(user,draft:true,populate:path=>{
                if(real)File.Copy(Path.Combine(tutorial,"part.sldprt"),Path.Combine(path,"基准.SLDPRT"));
                else File.WriteAllText(Path.Combine(path,"装配.SLDASM"),"assembly");
            });
            var git=client.git;
            var store=client.store;
            var project=client.project;
            var repo=git.DirectoryOf(project.id);
            var run=new GitRunner();
            Func<string> inventory=()=>run.Run(repo,"cat-file --batch-all-objects --batch-check");
            var objectsBefore=inventory();
            var untouched=git.Load();
            Check(run.Run(repo,"for-each-ref --format=%(refname)")=="refs/heads/main","no working ref before upload");
            if(real) {
                foreach(var file in new[]{"gasket.igs","housing.x_b","base.dwg","rainbow.dxf"})
                    File.Copy(Path.Combine(tutorial,file),Path.Combine(client.folder,file));
            } else {
                File.WriteAllText(Path.Combine(client.folder,"外壳.step"),"ISO-10303-21;A");
                File.WriteAllText(Path.Combine(client.folder,"BOM.xlsx"),"B01");
                File.WriteAllText(Path.Combine(client.folder,"说明.pdf"),"drawing notes");
                File.WriteAllText(Path.Combine(client.folder,"other.custom"),"etc");
            }
            var preview=Store.Json().Deserialize<Dictionary<string,object>>(Json(store.Inspect(client.token,client.Last.key)));
            string key=(string)preview["key"];
            Check(Convert.ToInt32(preview["count"])==5&&inventory()==objectsBefore&&git.Load()==untouched,"inspection leaves Git and project index untouched");
            var commit=new GitVault.Commit{id="S01",b="design",key=key,@base="R01",parents=new[]{"R01"},title="工程交付",time="2026-12-01T00:00:00Z",user=user};
            project.commits=project.commits.Concat(new[]{commit}).ToArray();
            var branch=project.branches[1];branch.draft=false;branch.head=commit.id;
            Func<string> state=()=>Json(new {projects=new[]{project},current=project.id});
            Reject(()=>git.Save(state(),true),"settings save cannot create the first branch");
            Reject(()=>git.Upload(state(),project.id,commit.id,client.token,client.project.commits[0].key,null),"upload key must match the reviewed files");
            Reject(()=>git.Upload(state(),project.id,commit.id,"other",key,null),"upload token cannot be swapped");
            commit.auto=true;
            Reject(()=>git.Upload(state(),project.id,commit.id,client.token,key,null),"automatic commit refused by native upload");
            commit.auto=false;
            var original=Path.Combine(client.folder,real?"gasket.igs":"外壳.step");
            var stamp=File.GetLastWriteTimeUtc(original);
            var bytes=File.ReadAllBytes(original);
            var changed=(byte[])bytes.Clone();changed[0]^=1;
            File.WriteAllBytes(original,changed);File.SetLastWriteTimeUtc(original,stamp);
            Reject(()=>git.Upload(state(),project.id,commit.id,client.token,key,null),"new same-size change after a preview blocks the upload");
            File.WriteAllBytes(original,bytes);
            Reject(()=>git.Upload(state(),project.id,commit.id,client.token,key,(content,p,c,ids,files)=>{
                Check(git.Load()==untouched&&inventory()==objectsBefore,"live Git remains unchanged during transfer");
                throw new IOException("simulated NAS disk full");
            }),"interrupt after staging but before branch publication");
            Check(git.Load()==untouched&&inventory()==objectsBefore&&!Directory.GetDirectories(Path.GetDirectoryName(Path.GetDirectoryName(repo)),"upload-*").Any(),
                "failed upload leaves no version, scratch directory or loose Git object");
            string sharedId=null;
            var final=git.Upload(state(),project.id,commit.id,client.token,key,(content,p,c,ids,files)=>{
                sharedId=share.PublishPrepared(content,p,c,ids,files);
                Check(git.Load()==untouched&&inventory()==objectsBefore,"verified NAS snapshot precedes local branch creation");
                return sharedId;
            });
            Check(share.List().rows.Count==1&&share.Describe(sharedId).oid==final[project.id][commit.id]&&
                run.Run(repo,"rev-parse refs/heads/work/design")==final[project.id][commit.id],"upload creates exactly the approved Git and NAS version");
            var recovered=share.Take(store,sharedId,Folder(user+"-verification"));
            Check(store.Matches(store.Register(recovered),key)&&store.Matches(client.token,key)&&
                File.ReadAllBytes(original).SequenceEqual(bytes),"verified project copy matches the original working files");
            Reject(()=>git.Upload(state(),project.id,commit.id,client.token,key,null),"identical replay cannot create another branch");
            run.Run(repo,"fsck --full --strict");
        }

        // Optional, invoked with the same four local copies used by the
        // eDrawings checks. Exercise real binary files without opening CAD.
        static void Tutorial() {
            string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-fixtures");
            const string part=@"零件\压板.SLDPRT",extra=@"备件\压板.SLDPRT";
            var share=new NasStore(Folder("binary-share"));
            Action<string> populate=folder=>{
                Directory.CreateDirectory(Path.Combine(folder,"零件"));
                File.Copy(Path.Combine(dir,"assembly.sldasm"),Path.Combine(folder,"机构.SLDASM"));
                File.Copy(Path.Combine(dir,"sheets.slddrw"),Path.Combine(folder,"工程图.SLDDRW"));
                File.Copy(Path.Combine(dir,"part.sldprt"),Path.Combine(folder,part));
            };
            var a=new Client("cad-left",populate:populate);
            var b=new Client("cad-right",populate:populate);
            Check(a.ids["R01"]==b.ids["R01"],"tutorial copies share the exact baseline");
            File.Move(Path.Combine(a.folder,part),Path.Combine(a.folder,part+".bak"));
            var left=a.CommitChange("移除压板",22);
            string revised=Path.Combine(dir,"revision.sldprt");
            File.Copy(revised,Path.Combine(b.folder,part),true);
            var first=b.CommitChange("替换零件",23);
            Directory.CreateDirectory(Path.Combine(b.folder,"备件"));
            File.Copy(revised,Path.Combine(b.folder,extra));
            var last=b.CommitChange("增加备件",21);
            var target=b.Publish(share,last);
            b.Publish(share,first);
            var remote=new RemoteSources(a.store,null);
            var from=new RemoteSources.Source{kind="share",root=share.Root,sourceId="unit",branch="个人设计"};
            var view=remote.Check(from,left.key,false,None,"unit",target,true);
            Check(view.fetch.steps.Count==2&&view.fetch.objects==1&&view.download==new FileInfo(revised).Length,
                "two revisions and duplicate CAD paths need only one missing binary");
            var result=remote.Pull(view.ticket,left.key,null,None);
            a.git.VerifiedImport=remote.VerifiedImport;
            a.Accept(result.fetch);
            Directory.Move(share.Root,share.Root+"-offline");
            var right=a.Last;
            var diff=Resolution.WorkComparison(a.store,a.git,"unit",right.id,left.id,a.token);
            Check(diff.conflicts==1&&diff.rows.Count==2&&diff.rows.Single(x=>x.path==part).kind=="双方改动",
                "offline delete-versus-modify conflict on a real SLDPRT");
            var output=Folder("merged");
            var decisions=new Dictionary<string,string>{{extra,"source"}};
            Reject(()=>Resolution.Create(a.store,a.git,"unit",right.id,left.id,"R01",null,Json(decisions),output,a.token),
                "incomplete binary conflict choices blocked");
            Check(!Directory.EnumerateFileSystemEntries(output).Any(),"no partial working copy on a missing decision");
            decisions.Add(part,"manual");
            var copy=Resolution.Create(a.store,a.git,"unit",right.id,left.id,"R01",null,Json(decisions),output,a.token);
            var paths=Store.Json().Deserialize<Dictionary<string,object>>(Json(copy));
            string work=(string)paths["path"],reference=(string)paths["reference"];
            Check(work!=reference&&a.store.Snapshot((string)paths["token"])==right.key&&
                a.store.Snapshot(a.store.Register(reference))==right.key,"offline working and reference copies match the chosen binary manifest");
            Check(a.store.Snapshot(a.token)==left.key&&!File.Exists(Path.Combine(a.folder,part))&&b.store.Snapshot(b.token)==last.key,
                "both original CAD workspaces unchanged after merge preparation");
            foreach(var repo in new[]{a.git,b.git})new GitRunner().Run(repo.DirectoryOf("unit"),"fsck --full --strict");
            Check(true,"both tutorial Git repositories pass integrity checks");
            if(File.Exists(Path.Combine(dir,"gasket.igs")))ManualUpload(dir);
        }
        public static int Main(string[] args) {
            Program.Home=FolderAtStartup();
            try {
                if(args.Length==1&&args[0]=="--tutorial")Tutorial();
                else if(args.Length==0){Run();ManualUpload();TransferChecks();}
                else throw new ArgumentException("Unexpected arguments");
                Console.WriteLine("PASS "+count+" distributed checks");return 0;
            }
            catch(Exception ex){Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message);Console.Error.WriteLine(ex.StackTrace);return 1;}
        }
        static string FolderAtStartup(){
            return Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sync-"+Guid.NewGuid().ToString("N").Substring(0,10))).FullName;
        }
    }
}
