using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form { }
    static class RemoteChecks {
        static readonly CancellationToken None=CancellationToken.None;
        static int passed;
        static void Require(bool ok,string title) {
            if(!ok)throw new Exception(title);
            Console.WriteLine("PASS "+title);passed++;
        }
        static void Reject(Action f,string title) {
            try {f();}
            catch(Exception e) {
                if(!(e is InvalidDataException||e is IOException||e is OperationCanceledException))throw;
                Require(true,title);return;
            }
            throw new Exception("Unexpected success: "+title);
        }
        static string Folder(string name) {
            return Directory.CreateDirectory(Path.Combine(Program.Home,name)).FullName;
        }
        static void Write(string root,string name,string value) {
            var path=Path.Combine(root,name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,value,Program.Utf);
        }
        static string Contents(string root) {
            return String.Join("\n",Directory.GetFileSystemEntries(root,"*",SearchOption.AllDirectories).OrderBy(x=>x)
             .Select(x=>x.Substring(root.Length)+(File.Exists(x)?Program.Hash(File.ReadAllBytes(x)):"")));
        }
        sealed class BlobServer {
            public int calls;
            public string oid,manifest,version;
            public bool offline;
            public string branch="main";
            public void Point(GitVault vault,string id,string hash) {
                oid=hash;
                var git=new GitRunner();var dir=vault.DirectoryOf(id);
                manifest=git.Run(dir,"cat-file blob "+oid+":manifest.json");
                version=git.Run(dir,"cat-file blob "+oid+":version.json");
            }
            public byte[] Get(string path,int limit) {
                calls++;
                if(offline)throw new IOException("Offline");
                string content;
                if(path=="/repos/team/cad/git/ref/heads/"+branch) {
                    content=Store.Json().Serialize(new {@object=new {type="commit",sha=oid}});
                } else if(path=="/repos/team/cad/contents/version.json?ref="+oid)content=version;
                else if(path=="/repos/team/cad/contents/manifest.json?ref="+oid)content=manifest;
                else throw new Exception("Unexpected or unpinned GitHub request "+path);
                var bytes=Program.Utf.GetBytes(content);
                if(bytes.Length>limit)throw new Exception("Unbounded response");
                return bytes;
            }
            public GitHubManifest Api(){return new GitHubManifest((progress,stop)=>Get);}
        }
        static GitVault.Project Project(string id,string key) {
            var c=new GitVault.Commit{id="R01",key=key,title="初始设计",user="designer",b="main",time="2026-05-11T01:00:00.000Z",parents=new string[0]};
            return new GitVault.Project{id=id,name="上壳",owner="designer",commits=new[]{c},
                branches=new[]{new GitVault.Branch{id="main",head="R01",name="主线"}},releases=new GitVault.Release[0]};
        }
        static readonly Func<object,string> Pack=o=>Store.Json().Serialize(o);
        sealed class Snapshot { public object[] changes {get;set;} }
        static object[] Changes(RemoteSources.Result v) {
            return Store.Json().Deserialize<Snapshot>(Pack(v.snapshot)).changes;
        }
        static void DownloadProgress(){
            var body=new byte[196608];
            new Random(47).NextBytes(body);
            var frames=new List<TransferProgress.Update>();
            var meter=new TransferProgress(frames.Add,0);
            const string label="下载 GitHub 文件清单";
            Func<int,int,byte[]> read=(length,limit)=>{
                frames.Clear();
                using(var data=new MemoryStream(body))
                    return GitHubManifest.ReadBody(data,length,limit,label,meter,None);
            };
            Require(read(body.Length,body.Length).SequenceEqual(body)&&frames.All(x=>x.total==body.Length&&x.unit=="bytes")&&
                frames.Any(x=>x.done>0&&x.done<x.total)&&frames.Last().done==body.Length&&frames.Last().complete,
                "known GitHub response size, real intermediate bytes and completed body");
            Require(read(-1,body.Length).SequenceEqual(body)&&frames.All(x=>x.total==0)&&frames.Last().done==body.Length,
                "chunked GitHub response reports bytes without a fabricated denominator");
            Reject(()=>read(-1,body.Length-1),"chunked response still subject to the metadata size cap");
            Reject(()=>read(body.Length+1,body.Length+1),"truncated GitHub download rejected");
            Require(!frames.Any(x=>x.complete),"truncated download never signaled completion");
            frames.Clear();
            using(var stop=new CancellationTokenSource())
            using(var data=new MemoryStream(body)){
                var cancel=new TransferProgress(x=>{frames.Add(x);if(x.done>0)stop.Cancel();},0);
                Reject(()=>GitHubManifest.ReadBody(data,body.Length,body.Length,label,cancel,stop.Token),"cancel during a GitHub metadata download");
                Require(data.Position<body.Length&&frames.All(x=>!x.complete),"cancellation stops the next read");
            }
        }
        static void Run() {
            DownloadProgress();
            string server=Folder("NAS"),work=Folder("机械设计"),clone=Folder("downloads"),vault=Folder("local"),origin=Folder("origin");
            var local=new Store(vault);var upstream=new Store(origin);var git=new GitVault(origin,upstream);
            var publisher=new NasStore(server);
            var api=new BlobServer();var remote=new RemoteSources(local,api.Api());
            var source=new RemoteSources.Source{kind="folder",root=work};
            var share=new RemoteSources.Source{kind="share",root=server,sourceId="one",branch="主线"};
            Require(Pack(remote.Browse(server)).Contains("\"rows\":[]")&&Contents(server)=="","read-only browse of an empty share");
            Reject(()=>remote.Check(source,"",false,None),"an empty directory is not a delete-all");
            Reject(()=>remote.Check(new RemoteSources.Source{kind="folder",root=vault},"",false,None),"reject local object store as source");
            Reject(()=>remote.Check(new RemoteSources.Source{kind="folder",root="relative"},"",false,None),"reject relative folder");
            Reject(()=>remote.Check(new RemoteSources.Source{kind="folder",root=Path.Combine(work,"PartTree-v1")},"",false,None),"reject internal NAS paths");
            Reject(()=>remote.Check(new RemoteSources.Source{kind="unknown",root=work},"",false,None),"unknown source type");
            Write(work,@"零件\上壳.SLDPRT","part A");Write(work,"总成.sldasm","assembly");Write(work,"上壳.slddrw","drawing");
            Write(work,"~$总成.sldasm","lock");Write(work,".ignored.sldprt","hidden");Write(work,"note.txt","notes");
            var token=upstream.Register(work);var original=upstream.Snapshot(token);var before=Contents(work);
            var p=Project("one",original);var peer=Project("two",original);
            var index=new GitVault.State{projects=new[]{p,peer}};var ids=git.Save(Pack(index));
            api.Point(git,p.id,ids[p.id]["R01"]);
            publisher.Publish(upstream,git,p.id,"R01",original);publisher.Publish(upstream,git,peer.id,"R01",original);
            var catalog=Pack(remote.Browse(server));
            Require(catalog.Contains("\"projectId\":\"one\"")&&catalog.Contains("\"projectId\":\"two\""),"same names remain distinct by project ID");
            var preview=LocationPreview.Read(local,Path.Combine(work,"总成.sldasm"),None);
            Require(preview.root==work&&preview.selected=="总成.sldasm"&&!preview.shared&&preview.parts==0&&preview.assemblies==1&&preview.drawings==1&&preview.other==1&&
                preview.children.Single()=="零件","CAD file locates its folder without scanning children or counting lock files");
            var childPreview=LocationPreview.Read(local,Path.Combine(work,"零件"),None);
            Require(childPreview.parent==work&&childPreview.parts==1&&childPreview.name=="零件","navigate from a nested part to the project root");
            var found=LocationPreview.Read(local,Path.Combine(server,"PartTree-v1"),None);
            Require(found.root==server&&found.shared&&found.adjusted,"selecting PartTree-v1 identifies its owning share");
            Require(ExplorerPicker.ExistingFolder("\""+work+"\"")==work&&ExplorerPicker.ExistingFolder(Path.Combine(work,"总成.sldasm"))==work,"quoted paths and CAD selection are valid starting locations");
            Require(new[]{"shell:Desktop","../",@".\inside",@"\\?\C:\",@"\\.\C:\","https://example.org/",""}.All(pth=>ExplorerPicker.ExistingFolder(pth)==null),"never forward device paths, virtual shell items or URLs");
            Require(ExplorerPicker.ReadResult(null,unchecked((int)0x800704C7),ExplorerPicker.Purpose.Project)==null,"normal picker cancellation is not an error");
            Reject(()=>LocationPreview.Read(local,Path.Combine(work,"note.txt"),None),"non-CAD file does not silently select an entire directory");
            Reject(()=>LocationPreview.Read(local,Path.Combine(work,"~$总成.sldasm"),None),"reject SW lock file as locator");
            Reject(()=>LocationPreview.Read(local,Path.Combine(server,@"PartTree-v1\objects"),None),"never browse internal object folders as SW projects");
            Reject(()=>LocationPreview.Read(local,vault,None),"directory preview rejects local vault");
            Reject(()=>LocationPreview.Read(local,work,new CancellationToken(true)),"cancel a folder preview");
            var large=Folder("large-source");
            for(int i=0;i<=LocationPreview.Limit;i++)Write(large,i+".SLDPRT","small");
            var limited=LocationPreview.Read(local,large,None);
            Require(limited.truncated&&limited.parts==LocationPreview.Limit,"large directory preview bounded to 500 entries");
            Require(Contents(work)==before,"locating a project did not change any original files");
            var folder=remote.Check(source,"",false,None);
            Require(folder.key==original&&folder.ready&&folder.changed&&Changes(folder).Length==4&&folder.download==26,"ordinary folder matches the actual GitVault manifest");
            Require(Contents(work)==before&&Directory.GetFiles(Path.Combine(vault,"objects"),"*",SearchOption.AllDirectories).Length==0,"comparison creates no objects or share files");
            for(int n=0;n<5;n++)remote.Check(source,"",true,None);
            Require(remote.Hashed==4,"five unchanged polls hash zero extra files");
            var alternate=new RemoteSources.Source{kind="folder",root=Folder("second-work")};
            Write(alternate.root,"装配体.SLDASM","assembly B");
            for(int n=0;n<4;n++){remote.Check(alternate,"",true,None);remote.Check(source,"",true,None);}
            Require(remote.Hashed==5,"switching between two folders does not invalidate either hash cache");
            var otherSession=new RemoteSources(new Store(Folder("other")),api.Api());
            Reject(()=>otherSession.Pull(folder.ticket,"",clone,None),"account cannot use a ticket from a different workspace");
            Reject(()=>remote.Pull(folder.ticket,"",work,None),"reject clone inside its source");
            Reject(()=>remote.Pull("made-up","",clone,None),"reject a forged pull");
            var stop=new CancellationTokenSource();stop.Cancel();
            Reject(()=>remote.Check(source,"",false,stop.Token),"cancel remote comparison");
            var checkedFolder=remote.Check(source,"",false,None);
            using(var opened=new FileStream(Path.Combine(work,@"零件\上壳.SLDPRT"),FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite|FileShare.Delete))
                remote.Pull(checkedFolder.ticket,"",clone,None);
            string copy=local.Restore(original,clone);var localToken=local.Register(copy);
            Require(local.Snapshot(localToken)==original&&Contents(work)==before,"clone an open CAD file and keep its relative path");
            Reject(()=>remote.Pull(checkedFolder.ticket,"",clone,None),"each ticket is one-use");
            Require(!remote.Check(source,original,true,None).changed,"no change after initial pull");
            string sharedBefore=Contents(server);
            var nas=remote.Check(share,"",false,None);
            Require(nas.key==original&&nas.download==0&&nas.info.version=="R01","PartTree share uses verified local objects");
            remote.Pull(nas.ticket,"",clone,None);
            Require(Contents(server)==sharedBefore,"PartTree browse, check and pull never write to NAS");
            share.repo="https://github.com/team/cad.git";source.repo="team/cad";
            var aligned=remote.Check(share,original,false,None);
            Require(aligned.ready&&!aligned.changed&&aligned.source.repo=="team/cad"&&aligned.info.oid==api.oid&&api.calls==3,"resolve ref and pin both real Git blobs to the same SHA");
            var plain=remote.Check(source,original,true,None);
            Require(!plain.changed&&plain.ready&&api.calls==4,"an unchanged GitHub ref needs one request only");
            api.offline=true;Reject(()=>remote.Check(source,original,true,None),"GitHub unavailable never silently falls back to NAS");
            api.offline=false;
            Reject(()=>GitHubManifest.Branch("work/../main"),"reject GitHub branch traversal");
            Reject(()=>GitHubManifest.Branch("main?ref=attacker"),"reject GitHub branch query");
            Reject(()=>api.Api().Read("https://token@github.com/x/r","main"),"reject GitHub credentials in URL");
            api.branch="work/a";Require(api.Api().Read("team/cad","work/a").oid==api.oid,"support nested GitHub work branches");
            api.branch="main";var valid=api.manifest;api.manifest+=" ";
            Reject(()=>api.Api().Read("team/cad","main"),"reject tampered GitHub manifest bytes");api.manifest=valid;
            var goodOid=api.oid;api.oid="00";
            Reject(()=>api.Api().Read("team/cad","main"),"reject unexpected GitHub SHA");api.oid=goodOid;
            var goodVersion=api.version;api.version="{\"id\":\"R01\"}";
            Reject(()=>api.Api().Read("team/cad","main"),"reject an incomplete GitHub version descriptor");api.version=goodVersion;
            Write(copy,@"零件\上壳.SLDPRT","local edits");
            var originalTime=File.GetLastWriteTimeUtc(Path.Combine(work,@"零件\上壳.SLDPRT"));
            Write(work,@"零件\上壳.SLDPRT","part B");
            File.SetLastWriteTimeUtc(Path.Combine(work,@"零件\上壳.SLDPRT"),originalTime);
            source.repo="";
            var next=remote.Check(source,original,true,None);
            Require(next.changed&&Changes(next).Length==1&&next.download==6,"detect a same-size edit after restoring modified time");
            Write(work,"下壳.sldprt","base A");
            Reject(()=>remote.Pull(next.ticket,original,null,None),"a new NAS file after review invalidates the ticket");
            var pair=remote.Check(source,original,false,None);
            Reject(()=>remote.Pull(pair.ticket,next.key,null,None),"an outdated local baseline cannot accept another pull");
            string previousPath=Path.Combine(work,"上壳.slddrw");File.Move(previousPath,previousPath+".bak");
            var key=upstream.Snapshot(token);
            var update=new GitVault.Commit{id="S01",b="a",key=key,title="修改装配",user="designer",time="2026-05-12T02:00:00.000Z",parents=new[]{"R01"},@base="R01"};
            p.commits=new[]{p.commits[0],update};
            p.branches=new[]{p.branches[0],new GitVault.Branch{id="a",name="设计",head="S01"}};
            ids=git.Save(Pack(index));api.Point(git,p.id,ids[p.id]["S01"]);
            var mismatch=remote.Check(share,original,false,None);
            Require(!mismatch.ready&&mismatch.changed&&String.IsNullOrEmpty(mismatch.ticket)&&Changes(mismatch).Length==3,"GitHub ahead of NAS still reports added, changed, removed paths");
            share.branch="设计";publisher.Publish(upstream,git,p.id,"S01",key);
            var matches=remote.Check(share,original,false,None);
            Require(matches.ready&&matches.key==key&&matches.download==12,"track the selected project and branch, download only changed content");
            var catalog2=Pack(remote.Browse(server));
            Require(catalog2.Contains("\"branch\":\"设计\"")&&catalog2.Contains("\"branch\":\"主线\""),"different source branches stay selectable");
            source.repo="team/cad";
            Write(work,"临时新增.SLDASM","not in GitHub");
            Require(!remote.Check(source,original,false,None).ready,"extra ordinary CAD files block an inconsistent GitHub pull");
            File.Move(Path.Combine(work,"临时新增.SLDASM"),Path.Combine(work,"临时新增.tmp"));
            Write(work,"下壳.sldprt","base X");
            var wrong=remote.Check(source,original,false,None);
            Reject(()=>remote.Pull(wrong.ticket,original,null,None),"same-size NAS mismatch fails SHA before a local version exists");
            Require(!File.Exists(Path.Combine(vault,"manifests",key+".json")),"no manifest after a failed pull");
            Write(work,"下壳.sldprt","base A");
            var confirmed=remote.Check(source,original,false,None);
            api.oid=new string('7',40);
            Reject(()=>remote.Pull(confirmed.ticket,original,null,None),"GitHub advancing after preview requires new confirmation");
            var corrected=remote.Check(source,original,false,None);
            remote.Pull(corrected.ticket,original,null,None);
            var restored=local.Restore(key,clone);
            Require(!File.Exists(Path.Combine(restored,"上壳.slddrw"))&&File.Exists(Path.Combine(restored,"下壳.sldprt"))&&
                File.ReadAllText(Path.Combine(restored,@"零件\上壳.SLDPRT"))=="part B","updated files restore together into a fresh directory");
            Require(File.ReadAllText(Path.Combine(copy,@"零件\上壳.SLDPRT"))=="local edits"&&File.Exists(Path.Combine(copy,"上壳.slddrw")),"local edits and remotely removed files preserved in the working copy");
            api.oid=new string('6',40);api.version=api.version.Replace("修改装配","只改说明");
            Require(!remote.Check(source,key,false,None).changed,"description-only commit does not create another CAD version");
            var badFiles=new[]{new Store.Entry{p=@"..\失效.sldprt",h=new string('1',64),size=1}};
            api.manifest=Pack(badFiles);update.key=Program.Hash(Program.Utf.GetBytes(api.manifest));api.version=Pack(update);
            Reject(()=>api.Api().Read("team/cad","main"),"reject traversal even with matching GitHub SHA256");
            badFiles[0].p="~$locked.sldprt";api.manifest=Pack(badFiles);update.key=Program.Hash(Program.Utf.GetBytes(api.manifest));api.version=Pack(update);
            Reject(()=>api.Api().Read("team/cad","main"),"reject lock files in a validly hashed remote manifest");
            var duplicate=new List<Store.Entry>{
                new Store.Entry{p="上壳.sldprt",h=new string('2',64),size=7},
                new Store.Entry{p="装配.sldasm",h=new string('2',64),size=6}
            };
            Reject(()=>NasStore.CheckFiles(duplicate),"reject inconsistent sizes for duplicated content");
            duplicate[1].size=7;duplicate[1].p=@"上壳.SLDPRT\装配.sldasm";
            Reject(()=>NasStore.CheckFiles(duplicate),"reject file and directory collision before copying");
            source.repo="";var empty=Folder("empty");source.root=empty;
            Reject(()=>remote.Check(source,key,false,None),"empty NAS during disconnection cannot remove a project");
            Write(empty,@"PartTree-v1\held.sldprt","managed");Write(empty,@"copy.partial\held.sldprt","partial");Write(empty,@".git\held.sldprt","git");
            Reject(()=>remote.Check(source,key,true,None),"skip partial downloads, metadata and Git internals");
            source.root=work;
            Require(!remote.Check(source,key,false,None).changed,"reconnect without creating duplicate history");

            var exchange=Folder("交换模型");
            const string file="外壳.StEp";
            Write(exchange,file,"ISO-10303-21;END-ISO-10303-21;");
            var located=LocationPreview.Read(local,Path.Combine(exchange,file),None);
            Require(located.root==exchange&&located.exchange==1&&located.sample==file&&located.other==0&&
                ExplorerPicker.ExistingFolder(Path.Combine(exchange,file))==exchange,"pure STEP folder picker and preview");
            var exchangeSource=new RemoteSources.Source{kind="folder",root=exchange};
            var geometry=remote.Check(exchangeSource,"",false,None);
            Require(Changes(geometry).Length==1&&geometry.ready,"a STEP-only directory can be cloned");
            remote.Pull(geometry.ticket,"",clone,None);
            var restoredStep=local.Restore(geometry.key,clone);
            Require(File.ReadAllText(Path.Combine(restoredStep,file))==File.ReadAllText(Path.Combine(exchange,file)),
                "exchange-only restore retains extension case and all bytes");
            Write(exchange,"支架.STP","second");Write(exchange,"材料.xlsx","sheet");
            Write(exchange,@"图纸\装配.pdf","layout");Write(exchange,"notes","");Write(exchange,"test.cmd","ignore");
            var package=upstream.Snapshot(upstream.Register(exchange));
            var testProject=Project("exchange",package);
            index=Store.Json().Deserialize<GitVault.State>(git.Load());
            index.projects=index.projects.Concat(new[]{testProject}).ToArray();
            var nextIds=git.Save(Pack(index));
            api.Point(git,"exchange",nextIds["exchange"]["R01"]);
            exchangeSource.repo="team/cad";
            var same=remote.Check(exchangeSource,geometry.key,false,None);
            Require(same.key==package&&same.ready&&Changes(same).Length==4,"GitHub manifest and project attachments agree with local STEP folder");
            var sharedPackage=publisher.Publish(upstream,git,"exchange","R01",package);
            var fresh=publisher.Take(local,sharedPackage,clone);
            Require(local.Snapshot(local.Register(fresh))==package&&File.Exists(Path.Combine(fresh,"notes"))&&
                !File.Exists(Path.Combine(fresh,"test.cmd")),"NAS verified round trip with STEP, STP, XLSX, PDF and empty note");
            foreach(var blocked in new[]{@".git\config",@"PartTree-v1\manifests\file.json","a.cmd","a.ps1","a.url","a.lnk","a.step.exe","~$a.xlsx"}){
                var sample=new Store.Entry{p=blocked,h=new string('1',64),size=2};
                Reject(()=>NasStore.CheckFiles(new List<Store.Entry>{sample}),"reject program, private folder or sidecar: "+blocked);
            }
        }
        public static int Main() {
            Program.Home=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"remote-"+Guid.NewGuid().ToString("N"))).FullName;
            try { Run();Console.WriteLine("PASS "+passed+" remote checks");return 0; }
            catch(Exception ex) {
                Console.Error.WriteLine(ex.GetType().Name+" - "+ex.Message);
                Console.Error.WriteLine(ex.StackTrace);return 1;
            }
        }
    }
}
