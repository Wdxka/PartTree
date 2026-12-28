using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PartTree {
    // Only local identifiers and the approved destination are queued.
    // The CAD bytes always come from an immutable Git-backed snapshot.
    internal sealed class NasOutbox {
        public sealed class Item {
            public string id,project,name,version,oid,key,root,title,error,added;
            public int attempts;
        }
        public sealed class Rule {
            public string project,root,anchor;
            public int cursor;
        }
        public sealed class Data {
            public long account;
            public List<Item> items;
            public List<Rule> rules;
        }
        readonly string path;
        readonly long user;
        readonly object gate=new object();
        readonly Store store;
        public NasOutbox(string home,long account,Store vault) {
            if(account<=0)throw new IOException("请先登录。");
            user=account;
            path=Path.Combine(home,"nas-outbox.json");
            store=vault;
        }
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static IOException Invalid(){return new IOException("NAS 队列异常，已暂停发送。请保留本机队列文件并检查账号和项目索引。");}
        Data Read() {
            if(!File.Exists(path))return new Data{account=user,items=new List<Item>(),rules=new List<Rule>()};
            try {
                var d=Store.Json().Deserialize<Data>(File.ReadAllText(path,Program.Utf));
                if(d==null||d.account!=user||d.items==null||d.rules==null||
                    d.items.Any(i=>i==null||String.IsNullOrEmpty(i.id)||String.IsNullOrEmpty(i.oid)||!Same(i.root,NasSettings.Normalize(i.root)))||
                    d.rules.Any(r=>r==null||r.cursor<1||String.IsNullOrWhiteSpace(r.project)||!Same(r.root,NasSettings.Normalize(r.root)))||
                    d.items.Select(x=>x.id).Distinct().Count()!=d.items.Count||d.rules.Select(x=>x.project).Distinct().Count()!=d.rules.Count)throw Invalid();
                return d;
            } catch {throw Invalid();}
        }
        void Save(Data d) {Store.Atomic(path,Store.Json().Serialize(d));}
        // Read without advancing any upload cursors while previewing a deletion.
        internal Data Snapshot(){lock(gate)return Read();}
        GitVault.State State(){return Store.Json().Deserialize<GitVault.State>(store.Load());}
        static GitVault.Project Project(GitVault.State s,string id) {
            if(s.IsRemoved(id))throw new IOException("此项目已从本机列表移除，请先恢复项目再共享。");
            var p=s.projects.SingleOrDefault(x=>!x.demo&&x.id==id);
            if(p==null||p.commits.Length<1)throw Invalid();
            return p;
        }
        static void Add(Data d,GitVault.Project p,GitVault.Commit c,string root,string oid) {
            if(d.items.Any(x=>Same(root,x.root)&&x.project==p.id&&x.version==c.id&&x.oid==oid))return;
            d.items.Add(new Item {id=Guid.NewGuid().ToString("N"),project=p.id,name=p.name,version=c.id,key=c.key,
                oid=oid,root=root,title=c.title,added=DateTime.UtcNow.ToString("o")});
        }
        // Record the consent boundary and the newly discovered versions in a single
        // atomic write. A crash after saving the project is recovered on the next read.
        public Data Reconcile(string activeRoot){
            lock(gate){
                var d=Read();
                if(d.rules.Count==0)return d;
                var s=State();
                bool changed=false;
                foreach(var rule in d.rules){
                    if(s.IsRemoved(rule.project))continue;
                    var p=Project(s,rule.project);
                    var ids=s.git[p.id];
                    if(rule.cursor>p.commits.Length||ids[p.commits[rule.cursor-1].id]!=rule.anchor)throw Invalid();
                    if(rule.cursor==p.commits.Length)continue;
                    // Advance across changes made while a destination was paused,
                    // but never enqueue them for a different (or previous) share.
                    if(Same(activeRoot,rule.root)) {
                        foreach(var c in p.commits.Skip(rule.cursor).Where(c=>c.auto&&c.b!="main"))
                            Add(d,p,c,rule.root,ids[c.id]);
                    }
                    rule.cursor=p.commits.Length;
                    rule.anchor=ids[p.commits.Last().id];
                    changed=true;
                }
                if(changed)Save(d);
                return d;
            }
        }
        public Data SetRule(string project,string root,bool enabled) {
            lock(gate){
                var d=Read();
                d.rules.RemoveAll(r=>r.project==project);
                if(enabled){
                    var s=State();var p=Project(s,project);
                    d.rules.Add(new Rule{project=project,root=NasSettings.Normalize(root),
                        cursor=p.commits.Length,anchor=s.git[project][p.commits.Last().id]});
                }
                Save(d);
                return d;
            }
        }
        public Data Enqueue(string root,string project,string version,string key,string oid){
            lock(gate){
                var s=State();var p=Project(s,project);
                var c=p.commits.SingleOrDefault(x=>x.id==version);
                if(c==null||c.key!=key||s.git[project][version]!=oid)throw Invalid();
                var d=Read();
                Add(d,p,c,NasSettings.Normalize(root),oid);
                Save(d);
                return d;
            }
        }
        public Data Remove(string id){
            lock(gate){
                var d=Read();d.items.RemoveAll(i=>i.id==id);Save(d);return d;
            }
        }
        public Data Send(NasStore target,GitVault git,string id){
            Item item;
            lock(gate){
                item=Read().items.SingleOrDefault(i=>i.id==id);
                if(item==null||!Same(item.root,target.Root))throw new IOException("共享地址与已确认的目标不一致，已暂停此项。");
                var s=State();
                var p=Project(s,item.project);
                if(!p.commits.Any(c=>c.id==item.version&&c.key==item.key)||s.git[item.project][item.version]!=item.oid)throw Invalid();
            }
            try {
                target.Publish(store,git,item.project,item.version,item.key);
            } catch(Exception ex) {
                lock(gate){
                    var d=Read();
                    var failed=d.items.SingleOrDefault(i=>i.id==id);
                    if(failed!=null){
                        failed.attempts++;
                        failed.error=ex.Message.Substring(0,Math.Min(ex.Message.Length,450));
                        d.items.Remove(failed);d.items.Add(failed); // let unrelated items proceed
                        Save(d);
                    }
                    return d;
                }
            }
            return Remove(id);
        }
    }
}
