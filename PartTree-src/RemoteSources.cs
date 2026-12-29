using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace PartTree {
    sealed partial class Store {
        internal void CheckSource(string source,string target) {
            if(Inside(home,source)||Inside(source,home))throw new IOException("来源不能包含本机版本库，也不能位于版本库内。");
            if(target!=null&&Inside(target,source))throw new IOException("请在远端来源之外选择工作目录，避免副本被重复收录。");
        }
        // Only create verified, content-addressed objects. An interrupted pull
        // may leave reusable objects, never a partial version or a modified CAD.
        internal void ImportRemote(List<Entry> files,string key,Func<Entry,string> locate,CancellationToken stop,TransferProgress progress,
                HashSet<string> verified=null,TransferProgress.Batch history=null) {
            NasStore.CheckFiles(files);
            var body=Json().Serialize(files);
            if(Program.Hash(Program.Utf.GetBytes(body))!=key)throw new InvalidDataException("远端文件清单校验失败。");
            // A large assembly can share nearly all parts across dozens of
            // revisions. Reuse only objects verified in this single transfer.
            var unique=files.GroupBy(f=>f.h).Select(g=>g.First()).Where(e=>verified==null||!verified.Contains(e.h)).ToList();
            var batch=history??new TransferProgress.Batch(progress,"下载并校验项目文件",unique);
            foreach(var e in unique) {
                stop.ThrowIfCancellationRequested();
                batch.Start(e);
                var dst=ObjectPath(e.h);
                if(File.Exists(dst)) {
                    string hash=RemoteSources.Copy(dst,e,null,stop,batch.Pass("校验本机存档"));
                    if(hash!=e.h)throw new IOException("本机版本库对象校验失败。"+e.p);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                var temp=dst+".pull-"+Guid.NewGuid().ToString("N");
                try {
                    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072)) {
                        RemoteSources.Copy(locate(e),e,output,stop,batch.Pass("下载文件",0,.5));
                        output.Flush(true);
                    }
                    if(RemoteSources.Copy(temp,e,null,stop,batch.Pass("校验下载结果",.5,1))!=e.h)throw new InvalidDataException("拉取后的文件校验失败。"+e.p);
                    try { File.Move(temp,dst); }
                    catch(IOException){if(!File.Exists(dst)||Digest(dst)!=e.h)throw;}
                } finally { if(File.Exists(temp))File.Delete(temp); }
            }
            stop.ThrowIfCancellationRequested();
            string manifest=Path.Combine(manifests,key+".json");
            if(!File.Exists(manifest))Atomic(manifest,body);
            if(Digest(manifest)!=key)throw new InvalidDataException("本机版本清单校验失败。");
            if(verified!=null)verified.UnionWith(unique.Select(e=>e.h));
            if(history==null)batch.Finish();
        }
    }

    // One instance per signed-in workspace. This service only reads the
    // selected share and never changes the account's publishing destination.
    internal sealed class RemoteSources {
        public sealed class Source {
            public string kind {get;set;}
            public string root {get;set;}
            public string sourceId {get;set;}
            public string branch {get;set;}
            public string repo {get;set;}
            public string gitBranch {get;set;}
            public string anchor {get;set;}
            public string[] others {get;set;}
        }
        public sealed class Info {
            public string version,author,time,title,oid,record,sharedOid;
        }
        public sealed class Result {
            public string ticket,name,previous,notice,key;
            public Source source;
            public Info info;
            public bool ready,changed;
            public object snapshot;
            public long download;
            public SharedFetch fetch;
            public int routes;
            public bool paused;
        }
        sealed class Plan {
            public Result view;
            public List<Store.Entry> files;
            public DateTime expires;
            public string identity,project,picked;
            public bool history;
            public NasStore share;
        }
        // At most one transfer may finish before its UI transaction. Only
        // retain immutable receipt data, never entire manifests or UI labels.
        sealed class Receipt {
            internal string oid,key,project,clone;
            internal string[] parents;
        }
        readonly Dictionary<string,Receipt> receipts=new Dictionary<string,Receipt>();
        internal bool VerifiedImport(GitVault.Project p,GitVault.Commit c) {
            Receipt receipt;
            lock(receipts) {
                if(!receipts.TryGetValue(c.originRecord??"",out receipt)||c.key!=receipt.key||c.originOid!=receipt.oid)return false;
            }
            if(receipt.clone!=null)return p.shareId==receipt.clone&&c.b=="main"&&c.parents.Length==0;
            if(receipt.project!=p.id||c.parents.Length!=receipt.parents.Length)return false;
            for(int i=0;i<c.parents.Length;i++) {
                string expected=receipt.parents[i];
                var parent=p.commits.SingleOrDefault(x=>x.id==c.parents[i]);
                if(parent==null||(expected.Length==40?parent.originOid:parent.id)!=expected)return false;
            }
            return true;
        }
        void Remember(Plan plan) {
            var v=plan.view;
            lock(receipts) {
                receipts.Clear();
                if(v.source.kind!="share")return;
                if(v.previous=="")receipts.Add(v.info.record,new Receipt{oid=v.info.sharedOid,key=v.key,clone=v.source.sourceId});
                else if(v.fetch!=null)foreach(var step in v.fetch.steps)
                    receipts.Add(step.record,new Receipt{oid=step.oid,key=step.key,parents=step.parents.ToArray(),project=plan.project});
            }
        }
        sealed class CachedFile { public string stamp,hash; }
        readonly Dictionary<string,Plan> tickets=new Dictionary<string,Plan>();
        readonly Dictionary<string,NasStore> libraries=new Dictionary<string,NasStore>(StringComparer.OrdinalIgnoreCase);
        // Interleaving polls for different projects must not evict the
        // previous project's hashes on every tick.
        readonly Dictionary<string,Dictionary<string,CachedFile>> folders=new Dictionary<string,Dictionary<string,CachedFile>>(StringComparer.OrdinalIgnoreCase);
        readonly Store store;
        readonly GitHubManifest github;
        public RemoteSources(Store store,GitHubManifest github) { this.store=store;this.github=github; }
        internal int Hashed {get;private set;}
        internal TransferProgress Progress {get;set;}

        NasStore Library(string path) {
            NasStore result;
            if(!libraries.TryGetValue(path,out result)) {
                if(libraries.Count>=8)libraries.Clear();
                libraries[path]=result=new NasStore(path);
            }
            return result;
        }
        static DateTimeOffset Time(NasStore.Row r) { return DateTimeOffset.Parse(r.record.time,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal); }
        internal object Branches(string repo,CancellationToken stop) {
            return github.Branches(repo,stop,Progress);
        }
        internal object Browse(string root) {
            var path=NasSettings.Normalize(root);
            store.CheckSource(path,null);
            var list=Library(path).List();
            var catalog=new List<NasStore.Row>();
            var forks=new Dictionary<string,int>();
            foreach(var project in list.rows.GroupBy(x=>x.record.projectId)) {
                var graph=new SharedGraph(project);
                foreach(var branch in graph.rows.GroupBy(x=>x.record.branch)) {
                    var heads=graph.Heads(branch);
                    foreach(var row in heads) {
                        catalog.Add(row.Summary());
                        if(heads.Length>1)forks.Add(row.id,heads.Length);
                    }
                }
            }
            // Time determines presentation order only.
            var rows=catalog.OrderByDescending(Time).ThenBy(x=>x.id,StringComparer.Ordinal).ToArray();
            return new {root=path,rows,forks,rejected=list.rejected};
        }
        static Source Normalize(Source input) {
            if(input==null||(input.kind!="folder"&&input.kind!="share"))throw new InvalidDataException("请选择远端来源。");
            bool shared=input.kind=="share";
            if(shared&&(String.IsNullOrWhiteSpace(input.sourceId)||String.IsNullOrWhiteSpace(input.branch)))throw new InvalidDataException("请先选择共享项目和分支。");
            var repo=String.IsNullOrWhiteSpace(input.repo)?"":GitHubLink.Slug(input.repo.Trim());
            return new Source{kind=input.kind,root=NasSettings.Normalize(input.root),sourceId=shared?input.sourceId:"",
                branch=shared?input.branch:"",anchor=shared?input.anchor:null,others=shared?input.others:null,repo=repo,gitBranch=repo==""?"":GitHubManifest.Branch(input.gitBranch)};
        }
        static void Guard(string path,bool folder) {
            var attr=File.GetAttributes(path);
            if((attr&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0||((attr&FileAttributes.Directory)!=0)!=folder)
                throw new IOException("远端包含链接或离线占位文件，已停止读取。"+Path.GetFileName(path));
        }
        static string Locate(string root,string name) {
            var current=root;
            Guard(current,true);
            var parts=name.Split('\\');
            for(int i=0;i<parts.Length;i++) {
                current=Path.Combine(current,parts[i]);
                Guard(current,i<parts.Length-1);
            }
            return current;
        }
        static void Walk(DirectoryInfo dir,int prefix,List<Store.Entry> all,CancellationToken stop,int depth,bool metadataOnly) {
            stop.ThrowIfCancellationRequested();
            if(depth>80)throw new IOException("远端文件夹层级过深。");
            Guard(dir.FullName,true);
            foreach(var item in dir.EnumerateFileSystemInfos()) {
                stop.ThrowIfCancellationRequested();
                if(!Store.Include(item))continue;
                if(item is DirectoryInfo) {
                    Walk((DirectoryInfo)item,prefix,all,stop,depth+1,metadataOnly);
                } else {
                    if((item.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)
                        throw new IOException("远端包含链接或离线占位文件。"+item.Name);
                    long length;
                    string stamp;
                    // Directory enumeration already contains the sizes and
                    // times needed for GitHub comparisons. Avoid opening a
                    // handle for every component over SMB just to poll.
                    if(metadataOnly){
                        var meta=(FileInfo)item;length=meta.Length;
                        stamp=meta.CreationTimeUtc.Ticks+"-"+meta.LastWriteTimeUtc.Ticks;
                    } else try { stamp=CadStamp.Read(item.FullName,false,out length); }
                    catch(IOException) {
                        // Some SMB implementations do not expose FileBasicInfo.
                        // A weak stamp is never used to skip a hash on later polls.
                        var f=new FileInfo(item.FullName);
                        Guard(item.FullName,false);
                        length=f.Length;stamp="?"+f.CreationTimeUtc.Ticks+"-"+f.LastWriteTimeUtc.Ticks+"-"+length;
                    }
                    if(length==0&&Store.Cad(item.Name)||length>(1L<<37))throw new IOException("远端文件正在保存、为空或过大。"+item.Name);
                    all.Add(new Store.Entry{p=item.FullName.Substring(prefix),h=stamp,size=length});
                    if(all.Count>100000)throw new IOException("远端文件超过 10 万个，请选择单个项目的文件夹。");
                }
            }
        }
        static List<Store.Entry> Inventory(string path,CancellationToken stop,bool metadataOnly=false) {
            var all=new List<Store.Entry>();
            Walk(new DirectoryInfo(path),path.Length+1,all,stop,0,metadataOnly);
            all.Sort((x,y)=>StringComparer.Ordinal.Compare(x.p,y.p));
            if(all.Count==0)throw new IOException("没有找到可收录的项目文件，请检查文件夹。原有版本已保留。");
            if(all.Sum(e=>e.size)>(1L<<41))throw new IOException("远端项目超过容量限制。");
            return all;
        }
        static string Hash(List<Store.Entry> entries) {
            var bytes=Program.Utf.GetBytes(Store.Json().Serialize(entries));
            if(bytes.Length>32*1024*1024)throw new IOException("文件清单过大，请选择更小的项目目录。");
            return Program.Hash(bytes);
        }
        internal static string Copy(string path,Store.Entry entry,Stream output,CancellationToken stop,Action<long> progress=null) {
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,131072,FileOptions.SequentialScan))
            using(var sha=SHA256.Create()) {
                if(input.Length!=entry.size)throw new IOException("NAS 文件大小已变化，请重新对比。"+entry.p);
                var buffer=new byte[131072];int n;long bytes=0;
                while((n=input.Read(buffer,0,buffer.Length))>0) {
                    stop.ThrowIfCancellationRequested();
                    if((bytes+=n)>entry.size)throw new IOException("NAS 文件正在写入，请稍后重新对比。"+entry.p);
                    sha.TransformBlock(buffer,0,n,buffer,0);
                    if(output!=null)output.Write(buffer,0,n);
                    if(progress!=null)progress(bytes);
                }
                sha.TransformFinalBlock(buffer,0,0);
                var hash=BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
                if(bytes!=entry.size||(output!=null&&hash!=entry.h))
                    throw new InvalidDataException("NAS 文件与版本清单不符，可能还在同步。请稍后重新对比。"+entry.p);
                return hash;
            }
        }
        void FillHashes(string root,List<Store.Entry> entries,string stamp,bool poll,CancellationToken stop) {
            Dictionary<string,CachedFile> hashes;
            if(!folders.TryGetValue(root,out hashes))hashes=new Dictionary<string,CachedFile>(StringComparer.Ordinal);
            var next=new Dictionary<string,CachedFile>(StringComparer.Ordinal);
            var batch=new TransferProgress.Batch(Progress,"核对 NAS 文件内容",entries);
            foreach(var e in entries) {
                stop.ThrowIfCancellationRequested();
                batch.Start(e);
                string path=Path.Combine(root,e.p);
                CachedFile f;
                if(!poll||e.h.StartsWith("?")||!hashes.TryGetValue(path,out f)||f.stamp!=e.h) {
                    f=new CachedFile {stamp=e.h,hash=Copy(Locate(root,e.p),e,null,stop,batch.Pass("读取文件"))};
                    Hashed++;
                }
                next[path]=f;e.h=f.hash;
            }
            if(stamp!=Hash(Inventory(root,stop)))throw new IOException("NAS 目录正在变化，请稍后重新对比。");
            if(!folders.ContainsKey(root)&&folders.Count>=32)folders.Remove(folders.Keys.First());
            folders[root]=next;
            if(!poll)batch.Finish();
        }
        static Info Meta(GitHubManifest.Head head) {
            var v=head.version;
            return new Info{version=v.id,author=v.user,time=v.time,title=v.title,oid=head.oid};
        }
        static string Difference(List<Store.Entry> actual,List<Store.Entry> expected) {
            var found=actual.ToDictionary(e=>e.p,StringComparer.Ordinal);
            foreach(var e in expected) {
                Store.Entry item;
                if(!found.TryGetValue(e.p,out item))return "NAS 尚缺少 "+e.p;
                if(item.size!=e.size)return "NAS 文件大小与清单不一致 · "+e.p;
            }
            return actual.Count!=expected.Count?"NAS 中还有清单以外的 CAD 文件。":"";
        }
        Plan Inspect(Source source,string previous,bool poll,CancellationToken stop,string project,string picked,bool history) {
            stop.ThrowIfCancellationRequested();
            var s=Normalize(source);
            store.CheckSource(s.root,null);
            var v=new Result{source=s,previous=previous??"",notice="",ready=true,ticket=""};
            var plan=new Plan{view=v,project=project,picked=picked,history=history};
            GitHubManifest.Head gh=null;
            if(s.repo!="") {
                TransferProgress.Status(Progress,"核对 GitHub 版本");
                gh=github.Read(s.repo,s.gitBranch,Progress,stop);
                TransferProgress.Status(Progress,"核对 NAS 目录和版本清单");
                v.info=Meta(gh);
                plan.files=gh.files;
                plan.identity=gh.oid;
            }
            stop.ThrowIfCancellationRequested();
            try {
                if(s.kind=="share") {
                    plan.share=Library(s.root);
                    var data=plan.share.List(!poll);
                    var graph=plan.share.Graph(data,s.sourceId);
                    var branch=graph.rows.Where(x=>x.record.branch==s.branch).ToArray();
                    if(branch.Length==0)throw new IOException("未找到已选的 PartTree 项目和分支，请检查来源。");
                    var heads=graph.Heads(branch);
                    v.routes=heads.Length;
                    NasStore.Row row;
                    if(!String.IsNullOrEmpty(picked)) {
                        row=branch.SingleOrDefault(x=>x.id==picked);
                        if(row==null||(!history&&!heads.Any(x=>x.id==row.id)))
                            throw new IOException("所选的共享版本已变化，请刷新后重新选择。");
                    } else {
                        var anchor=branch.FirstOrDefault(x=>x.id==s.anchor);
                        bool hasBase=!String.IsNullOrEmpty(previous)&&!String.IsNullOrEmpty(project);
                        var paths=graph.Follow(branch,heads,anchor,s.others);
                        if(paths.Length!=1||hasBase&&(anchor==null||anchor.record.key!=previous||
                            !graph.Contains(paths[0].record.oid,anchor.record.oid))||data.rejected!=0&&hasBase) {
                            v.ready=false;v.paused=true;
                            v.notice=heads.Length!=1?"同一分支有 "+heads.Length+" 条未汇合的路线。请选择要跟随的版本。":
                                data.rejected!=0?"部分共享记录校验失败，请检查共享库后再选择版本。":
                                "无法确认新版本继承自上次收取的提交，请重新选择路线。";
                            v.name=branch[0].record.project;v.info=new Info();
                            return plan;
                        }
                        row=paths[0];
                    }
                    if(!history) {
                        s.others=heads.Where(x=>x.record.oid!=row.record.oid).Select(x=>x.id).ToArray();
                        plan.identity+=":"+String.Join(",",s.others);
                    }
                    var r=plan.share.Describe(row.id);
                    v.name=r.project;
                    plan.identity+=":"+row.id;
                    if(gh==null) {
                        plan.files=plan.share.ReadManifest(r);
                        if(Hash(plan.files)!=r.key)throw new InvalidDataException("NAS 清单格式不匹配。");
                        v.info=new Info{version=r.version,author=r.author,time=r.time,title=r.title,oid=r.oid};
                    } else if(r.key!=gh.version.key) {
                        v.notice="NAS 最新版本 "+r.version+" 与 GitHub "+gh.version.id+" 的文件清单不同，请等待同步或检查分支。";
                    } else plan.share.ReadManifest(r);
                    v.info.record=row.id;
                    v.info.sharedOid=r.oid;
                    if(v.notice==""&&!String.IsNullOrEmpty(project)&&
                        (r.key!=v.previous||row.id!=s.anchor||!String.IsNullOrEmpty(picked))) {
                        // A GitHub-pinned check covers this single manifest only.
                        v.fetch=SharedFetch.Prepare(store,graph,row,project,history&&gh==null,!String.IsNullOrEmpty(picked),stop);
                        v.fetch.Inspect(plan.share,store,plan.files,stop);
                        plan.identity+=":"+v.fetch.Identity;
                    }
                } else {
                    v.name=Path.GetFileName(s.root);
                    var items=Inventory(s.root,stop,gh!=null);
                    string stamp=Hash(items);
                    plan.identity+=":"+stamp;
                    if(gh==null) {
                        FillHashes(s.root,items,stamp,poll,stop);
                        plan.files=items;v.info=new Info{version="目录快照",title=v.name,author="",time="",oid=""};
                    } else {
                        // With a GitHub manifest, comparison only needs NAS
                        // metadata. The actual byte hashes are checked on pull.
                        v.notice=Difference(items,gh.files);
                    }
                }
            } catch(Exception ex) {
                if(gh==null||!(ex is IOException||ex is UnauthorizedAccessException))throw;
                v.notice="已读到 GitHub 清单，NAS 暂不可用。"+ex.Message;
            }
            NasStore.CheckFiles(plan.files);
            if(plan.files.Any(e=>!Store.ProjectFile(e.p)))throw new InvalidDataException("清单包含临时文件。");
            v.key=Hash(plan.files);
            if(gh!=null&&gh.version.key!=v.key)throw new InvalidDataException("GitHub 文件清单不是 PartTree 标准格式。");
            v.changed=v.previous!=v.key||v.fetch!=null&&v.fetch.steps.Count>0&&!String.IsNullOrEmpty(picked);
            v.ready=v.notice=="";
            v.snapshot=store.Changes(v.previous,v.key,plan.files);
            v.download=plan.files.GroupBy(e=>e.h).Select(g=>g.First()).Where(e=>!File.Exists(store.ObjectPath(e.h))).Sum(e=>e.size);
            if(v.fetch!=null&&v.fetch.steps.Count>0)v.download=v.fetch.download;
            plan.identity+=":"+v.key;
            stop.ThrowIfCancellationRequested();
            return plan;
        }
        public Result Check(Source source,string previous,bool poll,CancellationToken stop,
                string project="",string picked="",bool history=false) {
            var plan=Inspect(source,previous,poll,stop,project,picked,history);
            var view=plan.view;
            if(view.ready&&view.changed) {
                foreach(var id in tickets.Where(x=>x.Value.expires<DateTime.UtcNow).Select(x=>x.Key).ToList())tickets.Remove(id);
                if(tickets.Count>=12)tickets.Remove(tickets.OrderBy(x=>x.Value.expires).First().Key);
                view.ticket=Guid.NewGuid().ToString("N");
                plan.expires=DateTime.UtcNow.AddMinutes(15);
                tickets[view.ticket]=plan;
            }
            return view;
        }
        void Confirm(Plan plan,CancellationToken stop) {
            var current=Inspect(plan.view.source,plan.view.previous,true,stop,plan.project,plan.picked,plan.history);
            if(!current.view.ready||current.identity!=plan.identity)throw new IOException("远端在对比后发生变化，请重新拉取对比。");
        }
        public Result Pull(string ticket,string previous,string target,CancellationToken stop) {
            Plan plan;
            if(!tickets.TryGetValue(ticket??"",out plan)||plan.expires<DateTime.UtcNow||plan.view.previous!=(previous??""))
                throw new IOException("对比结果已失效，请重新拉取对比。");
            tickets.Remove(ticket);
            var v=plan.view;
            if(String.IsNullOrEmpty(previous)!=(target!=null))throw new InvalidDataException("首次连接需要本地工作目录。");
            store.CheckSource(v.source.root,target);
            TransferProgress.Status(Progress,"确认远端版本和文件清单");
            Confirm(plan,stop);
            if(v.fetch!=null&&v.fetch.steps.Count>0)v.fetch.Import(plan.share,store,stop,Progress);
            else store.ImportRemote(plan.files,v.key,e=>plan.share==null?Locate(v.source.root,e.p):plan.share.ObjectFile(e),stop,Progress);
            TransferProgress.Status(Progress,"复核远端版本和文件清单");
            Confirm(plan,stop);
            stop.ThrowIfCancellationRequested();
            Remember(plan);
            v.ticket="";
            return v;
        }
    }
}
