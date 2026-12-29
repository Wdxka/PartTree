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
            // Stable NAS identity of a verified imported snapshot. Local Git IDs remain independent.
            public string originOid {get;set;} public string originRecord {get;set;}
            public string[] parents {get;set;} public bool auto {get;set;} public string @base {get;set;}
        }
        public class Branch { public bool draft {get;set;} public string token {get;set;} public bool tracking {get;set;} public string id {get;set;} public string head {get;set;} public string name {get;set;} }
        public class Code { public string p {get;set;} public string id {get;set;} public string code {get;set;} }
        public class Release {
            public string name {get;set;} public string @ref {get;set;} public string time {get;set;}
            public string stage {get;set;} public string publishedBy {get;set;}
            public Dictionary<string,bool> checklist {get;set;}
            public string[] skipped {get;set;}
            public Code[] codes {get;set;}
        }
        public class Review {
            public string id {get;set;} public string @ref {get;set;} public string @base {get;set;} public string status {get;set;}
            public string reason {get;set;} public string decidedBy {get;set;} public string decidedAt {get;set;}
            public string result {get;set;} public string taskId {get;set;}
        }
        public class Handoff {
            public string previous {get;set;} public string owner {get;set;} public string actor {get;set;} public string time {get;set;}
        }
        public class Project {
            public string work {get;set;} public string shareId {get;set;}
            public string name {get;set;}
            public string id {get;set;} public bool demo {get;set;}
            public string owner {get;set;} public Handoff[] ownerHistory {get;set;}
            public Code[] codes {get;set;}
            public string codePattern {get;set;}
            public Review[] reviews {get;set;}
            public Commit[] commits {get;set;} public Branch[] branches {get;set;} public Release[] releases {get;set;}
        }
        public class State {
            public Project[] projects {get;set;}
            // Visibility belongs to this account's UI index, never to the Git
            // project itself. Keep every commit, path token and tag reachable.
            public string[] removedProjects {get;set;}
            public long trashRevision {get;set;}
            public bool IsRemoved(string id) { return removedProjects!=null && removedProjects.Contains(id); }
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
        internal Func<Project,Commit,bool> VerifiedImport {get;set;}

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
        string RunRemote(string project,string url,bool push,TransferProgress progress=null) {
            Map expected;
            var dir=RemoteSource(project,out expected);
            try { return git.RunRemote(dir,url,GitHubUser,push,progress); }
            finally { if(!Equal(Refs(dir),expected))throw Drift(); }
        }
        public string PushRemote(string project,string remote,TransferProgress progress=null) {
            var url=GitHubLink.Normalize(remote);
            RunRemote(project,url,true,progress);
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
                foreach(var b in p.branches.Where(b=>!b.draft)) result.Add(Head(b.id),GitRunner.Oid(ids[b.head]));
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
        string MakeCommit(string dir,Commit c,Map ids,Store.UploadStage stage) {
            if(!Regex.IsMatch(c.id,@"\A[RS]\d+\z") || c.parents==null || c.parents.Length>2 || c.parents.Distinct().Count()!=c.parents.Length)
                throw new InvalidDataException("版本号或父节点无效。");
            var manifest=(stage==null?store:stage.content).Manifest(c.key);
            var scratch=stage==null?null:stage.scratch;
            var a=GitRunner.Oid(git.Run(dir,"hash-object -w --stdin",manifest,scratch:scratch));
            var b=GitRunner.Oid(git.Run(dir,"hash-object -w --stdin",Pack(c),scratch:scratch));
            var tree=GitRunner.Oid(git.Run(dir,"mktree","100644 blob "+a+"\tmanifest.json\n100644 blob "+b+"\tversion.json\n",scratch:scratch));
            var parents=String.Concat(c.parents.Select(id=>" -p "+GitRunner.Oid(ids[id])));
            string message=c.id+" · "+c.title.Replace('\0',' ')+"\n";
            return GitRunner.Oid(git.Run(dir,"commit-tree "+tree+parents,message,c.user,c.time,scratch));
        }
        string MakeTag(string dir,Release tag,int n,Map ids) {
            string text="object "+GitRunner.Oid(ids[tag.@ref])+"\ntype commit\ntag "+Tag(n)+
                "\ntagger PartTree <parttree@local.invalid> "+GitRunner.Stamp(tag.time)+"\n\n"+tag.name.Replace('\0',' ')+"\n";
            return GitRunner.Oid(git.Run(dir,"mktag",text));
        }
        static bool SameUser(string a,string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
        string LocalOwner(string name) {
            if(String.IsNullOrEmpty(name)||name=="项目负责人"||name=="设计师 A"||name=="设计师 B")return GitHubUser;
            if(!Regex.IsMatch(name,@"\A[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,37}[a-zA-Z0-9])?\z")||name.Contains("--"))
                throw new IOException("项目负责人必须填写有效的 GitHub 用户名。");
            return name;
        }
        public static bool MatchCode(string pattern,string value){
            pattern=pattern??"";value=value??"";
            if(pattern.Length>160||value.Length>60)throw new IOException("规则或编码超出长度限制。");
            try {
                var rule=new Regex(pattern,RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(75));
                return value.Length==0||rule.IsMatch(value);
            } catch(RegexMatchTimeoutException) {
                throw new IOException("编码匹配超时，请简化自定义编码正则。");
            } catch(ArgumentException) { throw new IOException("自定义编码正则无效，请检查后再保存。"); }
        }
        static void CheckCodes(Project old,Project p) {
            if(p.codePattern!=old.codePattern)MatchCode(p.codePattern,"");
            var previous=old.codes??new Code[0];
            var next=p.codes??new Code[0];
            if(previous.Length>next.Length)throw new IOException("不能移除已登记的文件内部编码。");
            var unique=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<next.Length;i++){
                var x=next[i];
                if(x==null||String.IsNullOrWhiteSpace(x.id)||String.IsNullOrWhiteSpace(x.p)||!ids.Add(x.id))
                    throw new IOException("文件内部编码缺失或重复。");
                if(!names.Add(x.p)&&i>=previous.Length)throw new IOException("同一文件不能重复登记。");
                if(i<previous.Length&&(previous[i].p!=x.p||previous[i].id!=x.id))throw new IOException("文件内部编码不能改变。");
                var value=(x.code??"").Trim();
                if(value.Length==0)continue;
                if(!unique.Add(value))throw new IOException("同一项目内的自定义编码不能重复。");
                if((i>=previous.Length||previous[i].code!=x.code)&&!MatchCode(p.codePattern,value))
                    throw new IOException("编码不符合当前项目正则规则。");
            }
        }
        void CheckOperator(Project old,Project p) {
            // Legacy import is lossless. Apply identity checks to new actions on
            // an existing project, without rewriting earlier authors or tags.
            var tracked=new HashSet<string>(p.branches.Where(b=>b.tracking).Select(b=>b.id));
            if(tracked.Contains("main")||tracked.Contains(p.work))
                throw new IOException("远端跟踪分支不能用作主线或工作目录。");
            if(old!=null&&old.branches.Any(b=>b.tracking!=tracked.Contains(b.id)))
                throw new IOException("既有分支的只读状态不能改写。");
            if(p.commits.Any(c=>c.auto&&tracked.Contains(c.b)))
                throw new IOException("远端跟踪分支不允许自动记录工作目录。");
            foreach(var b in p.branches.Where(x=>x.draft)) {
                if(b.id=="main"||b.tracking||String.IsNullOrEmpty(b.token)||!p.commits.Any(c=>c.id==b.head)||
                   p.commits.Any(c=>c.b==b.id)||old!=null&&old.branches.Any(x=>x.id==b.id&&!x.draft))
                    throw new IOException("未上传的工作副本不能包含分支提交或替代已有分支。");
            }
            if(old!=null) {
                if(p.commits.Skip(old.commits.Length).Any(c=>c.auto))
                    throw new IOException("已停用自动记录。请核对文件后手动上传。");
                foreach(var b in old.branches.Where(x=>x.draft)) {
                    var after=p.branches.Single(x=>x.id==b.id);
                    if(after.token!=b.token||after.draft!=(after.head==b.head))
                        throw new IOException("工作副本只能在上传新版本时创建分支。");
                }
            }
            if(p.shareId!=null) {
                Safe(p.shareId);
                if(old==null&&(p.commits.Length!=1||p.commits[0].originOid==null||p.commits[0].b!="main"))
                    throw new IOException("请从校验过的初始共享快照建立本机副本。");
            }
            if(old!=null&&old.shareId!=p.shareId)throw new IOException("共享项目标识不能改写。");
            foreach(var c in p.commits.Skip(old==null?0:old.commits.Length)) {
                if(c.originOid==null&&c.originRecord==null)continue;
                GitRunner.Oid(c.originOid);
                if(VerifiedImport!=null&&(!VerifiedImport(p,c)||c.user!=GitHubUser))
                    throw new IOException("接收版本与已校验的共享清单或父版本不一致，请重新收取。");
                if(!Regex.IsMatch(c.originRecord??"",@"\A[0-9a-f]{64}\z")||c.auto||
                    !(tracked.Contains(c.b)||(c.b=="main"&&old==null&&c.parents.Length==0)))
                    throw new IOException("共享来源只能标记在取回的只读版本或初始快照上。");
            }
            if(String.IsNullOrEmpty(GitHubUser)||old==null)return;
            CheckCodes(old,p);
            var owner=LocalOwner(old.owner);
            var next=LocalOwner(p.owner);
            var oldEvents=old.ownerHistory??new Handoff[0];
            var events=p.ownerHistory??new Handoff[0];
            var handoff=!SameUser(owner,next);
            if(Pack(oldEvents)!=Pack(events.Take(oldEvents.Length).ToArray())||events.Length!=oldEvents.Length+(handoff?1:0))
                throw new IOException("项目负责人变更需要保留交接记录。");
            if(handoff) {
                var last=events.Last();
                if(last.previous!=owner||last.owner!=next||last.actor!=GitHubUser||String.IsNullOrWhiteSpace(last.time))
                    throw new IOException("项目负责人交接记录不完整。");
            }
            bool allowed=SameUser(owner,GitHubUser)&&!handoff;
            const string denied="仅本机项目负责人可审核或发布。";
            var additions=p.commits.Skip(old.commits.Length).ToArray();
            foreach(var c in additions) {
                if(c.user!=GitHubUser)throw new IOException("提交人必须是实际登录账号。");
                if(c.b=="main"&&!allowed)throw new IOException(denied+" 当前提交需要主线权限。");
            }
            var reviews=p.reviews??new Review[0];
            var prior=old.reviews??new Review[0];
            if(prior.Length>reviews.Length)throw new IOException("审核记录不能移除。");
            for(int i=0;i<reviews.Length;i++) {
                var r=reviews[i];
                if(i>=prior.Length){
                    if(r.status!="待审核"||!p.commits.Any(c=>c.id==r.@ref&&c.b!="main"&&!c.auto&&!tracked.Contains(c.b)))
                        throw new IOException("请从工作分支的手动版本发起审核。");
                    continue;
                }
                var prev=prior[i];
                if(prev.id==r.id&&prev.@ref==r.@ref&&prev.@base==r.@base&&prev.status==r.status&&prev.reason==r.reason&&
                   prev.decidedBy==r.decidedBy&&prev.decidedAt==r.decidedAt&&prev.result==r.result&&prev.taskId==r.taskId)continue;
                if(!allowed||r.decidedBy!=GitHubUser||String.IsNullOrWhiteSpace(r.decidedAt))throw new IOException(denied+" 请检查审核记录是否已更改。");
                if(prev.id!=r.id||prev.@ref!=r.@ref||prev.@base!=r.@base||prev.status!="待审核")
                    throw new IOException("已处理的审核记录不能改写。");
                if(r.status=="已驳回"){
                    if(String.IsNullOrWhiteSpace(r.reason)||String.IsNullOrWhiteSpace(r.taskId))throw new IOException("驳回需要理由和修改待办。");
                } else if(r.status=="已替代"){
                    var resolution=additions.SingleOrDefault(c=>c.b=="main"&&c.id==r.result&&c.parents.Length==2);
                    if(resolution==null||!old.commits.Any(c=>c.id==resolution.parents[1]&&c.b!="main"&&
                        c.parents.Length==2&&c.parents[1]==prev.@ref))
                        throw new IOException("原申请与整理版本的来源不一致。");
                } else if(r.status!="已合入"||!additions.Any(c=>c.b=="main"&&c.id==r.result&&c.parents.Length==2&&c.parents[1]==r.@ref))
                    throw new IOException("审核结果与合入节点不一致。");
            }
            foreach(var c in additions.Where(x=>x.b=="main"))
                if(!reviews.Any(r=>r.result==c.id&&r.status=="已合入"&&r.decidedBy==GitHubUser))
                    throw new IOException("合入必须附有负责人的审核记录。");
            foreach(var r in p.releases.Skip(old.releases.Length)) {
                if(!allowed||r.publishedBy!=GitHubUser)throw new IOException(denied+" 当前操作需要发布权限。");
                var skip=r.skipped??new string[0];
                var files=store.Files(p.commits.Single(c=>c.id==r.@ref).key);
                foreach(var key in new[]{"model","references","drawing","bom","owner"}){
                    bool ok;
                    if(r.checklist!=null&&r.checklist.TryGetValue(key,out ok)&&ok)continue;
                    string ext=key=="references"?".SLDASM":key=="drawing"?".SLDDRW":null;
                    if(ext==null||!skip.Contains(key)||files.Any(f=>f.p.EndsWith(ext,StringComparison.OrdinalIgnoreCase)||
                        key=="drawing"&&(f.p.EndsWith(".dxf",StringComparison.OrdinalIgnoreCase)||f.p.EndsWith(".dwg",StringComparison.OrdinalIgnoreCase))))
                        throw new IOException("正式发布检查尚未完成。");
                }
                var codes=(p.codes??new Code[0]).GroupBy(x=>x.p,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.Last(),StringComparer.OrdinalIgnoreCase);
                if(r.codes==null||r.codes.Length!=files.Count||r.codes.Select(x=>x.p).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=files.Count)
                    throw new IOException("交付编码清单不完整。");
                var expected=new HashSet<string>(files.Select(f=>f.p),StringComparer.OrdinalIgnoreCase);
                foreach(var x in r.codes) {
                    Code value;
                    if(!expected.Contains(x.p)||!codes.TryGetValue(x.p,out value)||x.id!=value.id||x.code!=(value.code??""))
                        throw new IOException("交付编码与项目不一致。");
                }
            }
        }
        Change Prepare(Project old,Project p,Map ids,Store.UploadStage stage) {
            CheckOperator(old,p);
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
            foreach(var c in p.commits.Skip(n)) ids.Add(c.id,MakeCommit(dir,c,ids,stage));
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
        public Index Save(string json,bool fromDesktop=false) { return SaveCore(json,null,fromDesktop); }
        // The UI sends the reviewed identity, not source paths or file bytes.
        // Bind the transaction to the active worktree and its current parent.
        // If the NAS rejects a transfer the old branch refs and index stay put.
        internal delegate string Publisher(Store source,Project project,Commit commit,Map ids,List<Store.Entry> files);
        internal Index Upload(string json,string project,string version,string token,string key,Publisher destination,TransferProgress progress=null) {
            var state=Parse(store.Load());
            var old=Real(state)[Safe(project)];
            var next=Real(Parse(json))[project];
            var work=old.branches.Single(x=>x.id==old.work);
            var branch=next.branches.Single(x=>x.id==work.id);
            var c=next.commits.Last();
            if(state.IsRemoved(project)||old.work!=next.work||work.id=="main"||work.tracking||work.token!=token||
                String.IsNullOrEmpty(token)||branch.token!=token||branch.draft||branch.head!=version||
                next.commits.Length!=old.commits.Length+1||c.id!=version||c.key!=key||c.b!=work.id||c.auto||
                c.originOid!=null||c.parents==null||c.parents.FirstOrDefault()!=work.head||String.IsNullOrWhiteSpace(c.title))
                throw new IOException("工作目录、版本或分支有变化，请重新检查。");
            var parent=old.commits.Single(x=>x.id==work.head);
            if(key==parent.key&&!parent.auto&&c.parents.Length==1)throw new IOException("文件没有变化，无需重复上传。");
            if(next.releases.Length!=old.releases.Length||next.branches.Length!=old.branches.Length)
                throw new IOException("上传不能同时发布正式版或修改其他分支。");
            using(var stage=new Store.UploadStage(store,token)){
                if(stage.content.Snapshot(token,null,null,progress)!=key)throw new IOException("上传期间文件有变化，请重新核对后上传。");
                TransferProgress.Status(progress,"核对 Git 清单和父版本");
                return SaveCore(json,prepared=>{
                    var ids=prepared.git[project];
                    var repo=DirectoryOf(project);
                    var files=ReadFiles(repo,ids[version],key,stage.scratch);
                    if(destination!=null)destination(stage.content,next,c,ids,files);
                    TransferProgress.Status(progress,"更新本机分支和版本索引");
                    stage.Promote(key,repo);
                },false,stage,project);
            }
        }
        Index SaveCore(string json,Action<State> beforeApply,bool fromDesktop=false,Store.UploadStage stage=null,string project=null) {
            if(File.Exists(pending))throw new IOException("上次保存尚未完成。请重新启动 PartTree 以核对 Git 和本机索引。");
            string oldData=store.Load();
            var state=Parse(oldData);
            var old=Real(state);
            var requested=Parse(json);
            var next=Real(requested);
            if(old.Keys.Except(next.Keys).Any() ||
               state.projects.Select(x=>x.id).Except(requested.projects.Select(x=>x.id)).Any())
                throw new InvalidDataException("保存时不能移除现有项目。");
            if(requested.trashRevision!=state.trashRevision||requested.git.Keys.Except(state.git.Keys).Any())
                throw new InvalidDataException("本机项目列表已更新，请重新打开 PartTree。");
            var root=Store.Json().Deserialize<Dictionary<string,object>>(json);
            if(requested.removedProjects!=null) {
                var ids=new HashSet<string>(requested.projects.Select(p=>p.id));
                object active;
                if(requested.removedProjects.Any(id=>String.IsNullOrEmpty(id)||!ids.Remove(id)) ||
                   !root.TryGetValue("current",out active) ||
                   (ids.Count==0 ? (active as string)!="" : !ids.Contains(active as string)))
                    throw new InvalidDataException("项目列表已变化，请重新选择项目。");
            }
            var changes=new List<Change>();
            foreach(var p in next.Values) {
                Project prev;
                if(!old.TryGetValue(p.id,out prev))state.git.Add(p.id,new Map());
                if(prev!=null&&Pack(prev)==Pack(p))continue;
                if(fromDesktop&&prev!=null) {
                    // Metadata saves, including scans and settings, cannot
                    // turn a local worktree into a published branch. Imports
                    // are handled separately from the active work directory.
                    if(p.commits.Skip(prev.commits.Length).Any(c=>c.b==prev.work)||
                       p.branches.Any(b=>!b.tracking&&!b.draft&&prev.branches.All(x=>x.id!=b.id)&&
                           !p.commits.Skip(prev.commits.Length).Any(c=>c.b==b.id)))
                        throw new IOException("请从工作目录手动上传变更后再创建分支。");
                }
                // The desktop index can carry metadata changes for another
                // project (for example a review status read from the NAS).
                // It may not include another project's Git update here.
                bool other=stage!=null&&p.id!=project;
                if(other&&(prev==null||p.commits.Length!=prev.commits.Length||p.releases.Length!=prev.releases.Length))
                    throw new IOException("请逐个项目上传。");
                var delta=Prepare(prev,p,state.git[p.id],other?null:stage);
                if(other&&!Equal(delta.after,delta.before))throw new IOException("请逐个项目上传。");
                if(!Equal(delta.after,delta.before))changes.Add(delta);
            }
            root["git"]=state.git;
            var nextData=Pack(root);
            if(changes.Count==0){store.Save(nextData);return state.git;}
            // Git objects are still unreferenced. Publish the reviewed bytes
            // and read the NAS record back before any local ref becomes visible.
            if(beforeApply!=null){
                requested.git=state.git;
                beforeApply(requested);
            }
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
            var heads=p.branches.Where(b=>!b.draft).ToDictionary(b=>b.id,b=>reverse[refs[Head(b.id)]]);
            return new { path=dir, parents, heads, refs, version=Version };
        }
        // Compare file identities in three complete snapshots. Git can find the
        // common ancestor, but it must never attempt text merges on CAD data.
        public sealed class Difference {
            public string path,kind,originalHash,mainHash,reviewHash;
        }
        public sealed class Comparison {
            public string ancestor,main,version;
            public int conflicts,mainOnly;
            public List<Difference> rows;
        }
        static bool SameFile(Store.Entry x,Store.Entry y){
            return x==null?y==null:y!=null&&x.h==y.h&&x.p==y.p;
        }
        public Comparison Compare(string project,string version) {
            return ComparePair(project,null,version);
        }
        public Comparison ComparePair(string project,string leftVersion,string version) {
            var state=Parse(store.Load());
            var p=Real(state)[Safe(project)];
            var ids=state.git[project];
            var dir=DirectoryOf(project);
            if (!Equal(Refs(dir),References(p,ids))) throw Drift();
            var main=leftVersion??p.branches.Single(x=>x.id=="main").head;
            if(state.IsRemoved(project)||!ids.ContainsKey(main)||!ids.ContainsKey(version))throw Drift();
            var bases=Lines(git.Run(dir,"merge-base --all "+GitRunner.Oid(ids[main])+" "+GitRunner.Oid(ids[version])));
            if(bases.Length!=1)throw new IOException("两条路线有多个共同基准，无法可靠判断单方改动。请先取出副本人工核对。");
            var baseId=GitRunner.Oid(bases[0]);
            var ancestor=p.commits.Single(c=>ids[c.id]==baseId).id;
            var cache=new Dictionary<string,Dictionary<string,Store.Entry>>();
            foreach (var id in new[]{ancestor,main,version}.Distinct()) {
                var record=p.commits.Single(c=>c.id==id);
                cache.Add(id,ReadFiles(dir,ids[id],record.key).ToDictionary(e=>e.p,StringComparer.OrdinalIgnoreCase));
            }
            var original=cache[ancestor]; var left=cache[main]; var right=cache[version];
            var rows=new List<Difference>();
            int conflicts=0, mainOnly=0;
            foreach(var path in original.Keys.Concat(left.Keys).Concat(right.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x)) {
                Store.Entry o,l,r;
                original.TryGetValue(path,out o);
                left.TryGetValue(path,out l);
                right.TryGetValue(path,out r);
                if(SameFile(l,r))continue;
                string kind;
                if(!SameFile(l,o)&&!SameFile(r,o)){kind="双方改动";conflicts++;}
                else if(SameFile(r,o)){kind="仅主线";mainOnly++;}
                else kind=r==null?"送审移除":o==null?"送审新增":"送审修改";
                rows.Add(new Difference { path=path,kind=kind,originalHash=o==null?null:o.h,
                    mainHash=l==null?null:l.h,reviewHash=r==null?null:r.h });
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
        List<Store.Entry> ReadFiles(string dir,string oid,string key,string scratch=null) {
            string body=git.Run(dir,"cat-file blob "+GitRunner.Oid(oid)+":manifest.json",scratch:scratch);
            if(Hash(body)!=key)throw new InvalidDataException("Git 版本清单校验失败。");
            return Store.Json().Deserialize<List<Store.Entry>>(body);
        }
    }
}
