using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Map = System.Collections.Generic.Dictionary<string,string>;
using Index = System.Collections.Generic.Dictionary<string,System.Collections.Generic.Dictionary<string,string>>;

namespace PartTree {
    // One private bare repo per project. The CAD object store is shared by hash.
    // projects.json is the UI index. It pins the expected Git IDs, so an external
    // ref movement never silently becomes an accepted merge.
    internal sealed class GitVault {
        public class Commit {
            public string id {get;set;} public string key {get;set;} public string title {get;set;}
            public string b {get;set;} public string user {get;set;} public string time {get;set;}
            public string[] parents {get;set;} public bool auto {get;set;}
        }
        public class Branch { public string id {get;set;} public string head {get;set;} public string name {get;set;} }
        public class Code { public string p {get;set;} public string id {get;set;} public string code {get;set;} }
        public class Release {
            public string name {get;set;} public string @ref {get;set;} public string time {get;set;}
            public string stage {get;set;} public string publishedBy {get;set;}
            public Dictionary<string,bool> checklist {get;set;}
            public string[] skipped {get;set;}
            public Code[] codes {get;set;}
        }
        public class Review { public string @ref {get;set;} public string @base {get;set;} public string status {get;set;} }
        public class Project {
            public string name {get;set;}
            public string id {get;set;} public bool demo {get;set;}
            public Review[] reviews {get;set;}
            public Commit[] commits {get;set;} public Branch[] branches {get;set;} public Release[] releases {get;set;}
        }
        public class State {
            public Project[] projects {get;set;}
            public Index git {get;set;}
        }
        public class Change { public string project {get;set;} public Map before {get;set;} public Map after {get;set;} }
        public class Intent {
            public string oldHash {get;set;}
            public string newData {get;set;}
            public List<Change> changes {get;set;}
        }
        readonly Store store;
        readonly string repos, pending;
        readonly GitRunner git;
        public string Version { get { return git.Version; } }
        public GitVault(string root, Store store) {
            this.store=store;
            repos=Path.Combine(root,"repos");
            pending=Path.Combine(root,"git-pending.json");
            git=new GitRunner();
            Directory.CreateDirectory(repos);
        }
        static string Pack(object o) { return Store.Json().Serialize(o); }
        static string Hash(string s) { return Program.Hash(Program.Utf.GetBytes(s)); }
        static State Parse(string data) {
            var db=String.IsNullOrEmpty(data) ? new State { projects=new Project[0] } : Store.Json().Deserialize<State>(data);
            if (db==null || db.projects==null) throw new InvalidDataException("本地项目索引格式不正确。");
            if (db.git==null) db.git=new Index();
            return db;
        }
        static Dictionary<string,Project> Real(State state) {
            return state.projects.Where(p=>!p.demo).ToDictionary(p=>Safe(p.id));
        }
        public bool Empty { get { return Real(Parse(store.Load())).Count==0; } }
        static string Safe(string id) {
            if(id==null || !Regex.IsMatch(id,@"\A[a-zA-Z0-9_-]{1,80}\z")) throw new InvalidDataException("项目或分支内部编码无效。");
            return id;
        }
        public string DirectoryOf(string id) {
            var dir=Path.Combine(repos,Safe(id)+".git");
            foreach (var path in new []{repos,dir}) {
                if(Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("仓库路径不能是链接目录。");
            }
            return dir;
        }
        public string GitHubUser { get; set; }

        // Only github-links.json stores the destination. Configuring a named
        // remote would cause Git to add refs/remotes/* on successful pushes.
        string RemoteSource(string project,out Map expected) {
            var state=Parse(store.Load());
            var p=Real(state)[Safe(project)];
            var dir=DirectoryOf(p.id);
            expected=References(p,state.git[project]);
            if(!Equal(Refs(dir),expected))throw Drift();
            return dir;
        }
        public void SetRemote(string project,string remote) {
            GitHubLink.Normalize(remote);
            Map expected;
            RemoteSource(project,out expected);
        }
        string RunRemote(string project,string url,bool push) {
            Map expected;
            var dir=RemoteSource(project,out expected);
            try { return git.RunRemote(dir,url,GitHubUser,push); }
            finally { if(!Equal(Refs(dir),expected))throw Drift(); }
        }
        public string PushRemote(string project,string remote) {
            var url=GitHubLink.Normalize(remote);
            RunRemote(project,url,true);
            return url;
        }
        public object CheckRemote(string project,string remote) {
            var rows=Lines(RunRemote(project,GitHubLink.Normalize(remote),false));
            var heads=rows.Count(x=>x.EndsWith("\trefs/heads/main",StringComparison.Ordinal)||x.Contains("\trefs/heads/work/"));
            var tags=rows.Count(x=>x.Contains("\trefs/tags/release/")&&!x.EndsWith("^{}",StringComparison.Ordinal));
            return new { ok=true,heads,tags };
        }
        static string Tag(int n) { return "release/"+(n+1).ToString("D4"); }
        static string Head(string id) { return id=="main"?"refs/heads/main":"refs/heads/work/"+Safe(id); }
        static Map References(Project p,Map ids) {
            var result=new Map();
            if(p!=null) {
                foreach(var b in p.branches) result.Add(Head(b.id),GitRunner.Oid(ids[b.head]));
                if(!result.ContainsKey("refs/heads/main")) throw new InvalidDataException("项目缺少主线。");
                for(int i=0;i<p.releases.Length;i++) result.Add("refs/tags/"+Tag(i),GitRunner.Oid(ids[Tag(i)]));
            }
            return result;
        }
        static string[] Lines(string s) { return s.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries); }
        static bool Equal(Map x,Map y) { return x.Count==y.Count && x.All(k=>y.ContainsKey(k.Key)&&y[k.Key]==k.Value); }
        static IOException Drift() { return new IOException("Git 分支或标签与项目索引不一致，操作已停止。请保留仓库与本机存档，检查外部改动。"); }
        Map Refs(string dir) {
            var result=new Map();
            foreach(string line in Lines(git.Run(dir,"for-each-ref --format=%(refname)%09%(objectname)"))) {
                var parts=line.Split('\t');
                if(parts.Length!=2) throw Drift();
                result.Add(parts[0],GitRunner.Oid(parts[1]));
            }
            return result;
        }
        string MakeCommit(string dir,Commit c,Map ids) {
            if(!Regex.IsMatch(c.id,@"\A[RS]\d+\z") || c.parents==null || c.parents.Length>2 || c.parents.Distinct().Count()!=c.parents.Length)
                throw new InvalidDataException("版本号或父节点无效。");
            var manifest=store.Manifest(c.key);
            var a=GitRunner.Oid(git.Run(dir,"hash-object -w --stdin",manifest));
            var b=GitRunner.Oid(git.Run(dir,"hash-object -w --stdin",Pack(c)));
            var tree=GitRunner.Oid(git.Run(dir,"mktree","100644 blob "+a+"\tmanifest.json\n100644 blob "+b+"\tversion.json\n"));
            var parents=String.Concat(c.parents.Select(id=>" -p "+GitRunner.Oid(ids[id])));
            string message=c.id+" · "+c.title.Replace('\0',' ')+"\n";
            return GitRunner.Oid(git.Run(dir,"commit-tree "+tree+parents,message,c.user,c.time));
        }
        string MakeTag(string dir,Release tag,int n,Map ids) {
            string text="object "+GitRunner.Oid(ids[tag.@ref])+"\ntype commit\ntag "+Tag(n)+
                "\ntagger PartTree <parttree@local.invalid> "+GitRunner.Stamp(tag.time)+"\n\n"+tag.name.Replace('\0',' ')+"\n";
            return GitRunner.Oid(git.Run(dir,"mktag",text));
        }
        Change Prepare(Project old,Project p,Map ids) {
            string dir=DirectoryOf(p.id);
            var before=References(old,ids);
            if(old==null) {
                Directory.CreateDirectory(dir);
                if(!Directory.EnumerateFileSystemEntries(dir).Any()) git.Run(dir,"init -q --bare --template= --object-format=sha1 --initial-branch=main .");
            }
            if (!Directory.Exists(dir) || !File.Exists(Path.Combine(dir,"HEAD"))) throw new IOException("找不到本地 Git 仓库，请检查存档。");
            if(!Equal(Refs(dir),before)) throw Drift();
            var n=old==null?0:old.commits.Length;
            var labels=old==null?0:old.releases.Length;
            if(old!=null) {
                if (Pack(old.commits)!=Pack(p.commits.Take(n).ToArray())||Pack(old.releases)!=Pack(p.releases.Take(labels).ToArray()))
                    throw new IOException("历史版本和已发布标签不能改写。");
                foreach(var prev in old.branches) {
                    var cur=p.branches.Single(x=>x.id==prev.id);
                    if(prev.head==cur.head) continue;
                    var tip=prev.head;
                    foreach(var c in p.commits.Skip(n).Where(x=>x.b==cur.id)) {
                        if(c.parents.FirstOrDefault()!=tip) throw Drift();
                        if(cur.id=="main") {
                            if(c.parents.Length!=2 || c.key!=p.commits.Single(x=>x.id==c.parents[1]).key) throw new IOException("主线必须采用送审节点的快照。");
                            if(old.reviews==null||!old.reviews.Any(r=>r.@ref==c.parents[1]&&r.@base==tip&&r.status=="待审核"))
                                throw new IOException("送审版本与当前主线不一致，请重新审核。");
                            var check=Compare(p.id,c.parents[1]);
                            if(check.conflicts>0 || check.mainOnly>0) throw new IOException("合入将覆盖主线中的改动，请先人工处理。");
                        }
                        tip=c.id;
                    }
                    if (cur.head!=tip) throw Drift();
                }
            }
            foreach(var c in p.commits.Skip(n)) ids.Add(c.id,MakeCommit(dir,c,ids));
            for(int i=labels;i<p.releases.Length;i++) {
                if(old!=null && p.releases[i].@ref!=old.branches.Single(b=>b.id=="main").head)
                    throw new IOException("正式版只能从当前主线发布。");
                ids.Add(Tag(i),MakeTag(dir,p.releases[i],i,ids));
            }
            return new Change{project=p.id,before=before,after=References(p,ids)};
        }
        void Apply(Change plan) {
            string dir=DirectoryOf(plan.project);
            var command=new StringBuilder("start\n");
            foreach(var pair in plan.after) {
                if(!Regex.IsMatch(pair.Key,@"\Arefs/(heads/(main|work/[a-zA-Z0-9_-]+)|tags/release/[0-9]+)\z")) throw Drift();
                string before;
                var oid=GitRunner.Oid(pair.Value);
                if(!plan.before.TryGetValue(pair.Key,out before)) command.AppendLine("create "+pair.Key+" "+oid);
                else if(before==oid)command.AppendLine("verify "+pair.Key+" "+oid);
                else command.AppendLine("update "+pair.Key+" "+oid+" "+GitRunner.Oid(before));
            }
            command.Append("prepare\ncommit\n");
            git.Run(dir,"update-ref --stdin",command.ToString().Replace("\r",""));
        }
        // After an interruption we finish publishing the matching index when Git
        // already moved, or keep the original index if no repo changed.
        void Recover() {
            if(!File.Exists(pending))return;
            var plan=Store.Json().Deserialize<Intent>(File.ReadAllText(pending,Program.Utf));
            var current=store.Load();
            if(current==plan.newData){File.Delete(pending);return;}
            if(Hash(current)!=plan.oldHash) throw Drift();
            var left=new List<Change>();
            foreach(var change in plan.changes) {
                var found=Refs(DirectoryOf(change.project));
                if(Equal(found,change.after))continue;
                if(!Equal(found,change.before)) throw Drift();
                left.Add(change);
            }
            if(left.Count<plan.changes.Count) {
                foreach(var change in left)Apply(change);
                store.Save(plan.newData);
            }
            File.Delete(pending);
        }
        public string Load(){Recover();return store.Load();}
        public Index Save(string json) {
            if(File.Exists(pending))throw new IOException("上次保存尚未完成。请重新启动 PartTree 以核对 Git 和本机索引。");
            string oldData=store.Load();
            var state=Parse(oldData);
            var old=Real(state);
            var next=Real(Parse(json));
            if(old.Keys.Except(next.Keys).Any())throw new InvalidDataException("保存时不能移除现有项目。");
            var changes=new List<Change>();
            foreach(var p in next.Values) {
                Project prev;
                if(!old.TryGetValue(p.id,out prev))state.git.Add(p.id,new Map());
                if(prev!=null&&Pack(prev)==Pack(p))continue;
                var delta=Prepare(prev,p,state.git[p.id]);
                if(!Equal(delta.after,delta.before))changes.Add(delta);
            }
            var root=Store.Json().Deserialize<Dictionary<string,object>>(json);
            root["git"]=state.git;
            var nextData=Pack(root);
            if(changes.Count==0){store.Save(nextData);return state.git;}
            var intent=new Intent{oldHash=Hash(oldData),newData=nextData,changes=changes};
            Store.Atomic(pending,Pack(intent));
            try {
                foreach(var change in changes) Apply(change);
                store.Save(nextData);
            } catch {
                Recover();
                if(store.Load()!=nextData)throw;
            }
            try { if(File.Exists(pending)) File.Delete(pending); } catch(IOException) { /* Recheck on next open. */ }
            return state.git;
        }

        public object ReadLog(string project) {
            var state=Parse(store.Load());
            var p=Real(state)[Safe(project)];
            var ids=state.git[project];
            var dir=DirectoryOf(project);
            var refs=Refs(dir);
            if(!Equal(refs,References(p,ids)))throw Drift();
            var reverse=p.commits.ToDictionary(c=>ids[c.id],c=>c.id);
            var parents=new Dictionary<string,string[]>();
            foreach(string row in Lines(git.Run(dir,"rev-list --parents --topo-order --branches --tags"))) {
                var oids=row.Split(' ');
                var id=reverse[oids[0]];
                parents.Add(id,oids.Skip(1).Select(x=>reverse[x]).ToArray());
            }
            if(parents.Count!=p.commits.Length||p.commits.Any(c=>!parents.ContainsKey(c.id)||!parents[c.id].SequenceEqual(c.parents)))throw Drift();
            var heads=p.branches.ToDictionary(b=>b.id,b=>reverse[refs[Head(b.id)]]);
            return new { path=dir, parents, heads, refs, version=Version };
        }
        // Compare file identities in three complete snapshots. Git can find the
        // common ancestor, but it must never attempt text merges on CAD data.
        public sealed class Comparison {
            public string ancestor,main,version;
            public int conflicts,mainOnly;
            public List<object> rows;
        }
        public Comparison Compare(string project,string version) {
            var state=Parse(store.Load());
            var p=Real(state)[Safe(project)];
            var ids=state.git[project];
            var dir=DirectoryOf(project);
            if (!Equal(Refs(dir),References(p,ids))) throw Drift();
            var main=p.branches.Single(x=>x.id=="main").head;
            var baseId=GitRunner.Oid(git.Run(dir,"merge-base "+GitRunner.Oid(ids[main])+" "+GitRunner.Oid(ids[version])));
            var ancestor=p.commits.Single(c=>ids[c.id]==baseId).id;
            var cache=new Dictionary<string,Map>();
            foreach (var id in new[]{ancestor,main,version}.Distinct()) {
                var record=p.commits.Single(c=>c.id==id);
                cache.Add(id,ReadFiles(dir,ids[id],record.key).ToDictionary(e=>e.p,e=>e.h,StringComparer.OrdinalIgnoreCase));
            }
            var original=cache[ancestor]; var left=cache[main]; var right=cache[version];
            var rows=new List<object>();
            int conflicts=0, mainOnly=0;
            foreach(var path in original.Keys.Concat(left.Keys).Concat(right.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x)) {
                string o,l,r;
                original.TryGetValue(path,out o);
                left.TryGetValue(path,out l);
                right.TryGetValue(path,out r);
                if(l==r)continue;
                string kind;
                if(l!=o && r!=o){kind="双方改动";conflicts++;}
                else if(r==o){kind="仅主线";mainOnly++;}
                else kind=r==null?"送审移除":o==null?"送审新增":"送审修改";
                rows.Add(new { path, kind });
            }
            return new Comparison { ancestor=ancestor, main=main, version=version, rows=rows, conflicts=conflicts, mainOnly=mainOnly };
        }
        public List<Store.Entry> Files(string project,string version,string key) {
            var state=Parse(store.Load());
            var p=Real(state)[Safe(project)];
            var selected=p.commits.Single(c=>c.id==version);
            if(key!=selected.key)throw new InvalidDataException("版本与文件清单不匹配。");
            return ReadFiles(DirectoryOf(project),state.git[project][version],key);
        }
        public string ConfirmRelease(string project,int index,string version) {
            Map ids;
            string dir=RemoteSource(project,out ids);
            string tag="refs/tags/"+Tag(index);
            string target=git.Run(dir,"rev-parse --verify "+tag+"^{commit}");
            if(!ids.ContainsKey(tag)||!ids.ContainsKey("refs/heads/main")||!Regex.IsMatch(version,@"\AR[0-9]+\z"))throw Drift();
            var state=Parse(store.Load());
            if(state.git[project][version]!=target) throw Drift();
            return target;
        }
        List<Store.Entry> ReadFiles(string dir,string oid,string key) {
            string body=git.Run(dir,"cat-file blob "+GitRunner.Oid(oid)+":manifest.json");
            if(Hash(body)!=key)throw new InvalidDataException("Git 版本清单校验失败。");
            return Store.Json().Deserialize<List<Store.Entry>>(body);
        }
    }
}
