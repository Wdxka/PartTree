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
            public bool verifyAll;
        }
        public sealed class Rule {
            public string project {get;set;}
            public string root {get;set;}
            public string anchor {get;set;}
            public int cursor {get;set;}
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
        // Legacy rules are readable for migration and trash cleanup only.
        // No scan, login or address change can discover versions to upload.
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
        public Data RemoveLegacyRule(string project) {
            lock(gate){
                var d=Read();
                if(d.rules.RemoveAll(r=>r.project==project)>0)Save(d);
                return d;
            }
        }
        public Data Enqueue(string root,string project,string version,string key,string oid,bool verifyAll=false){
            lock(gate){
                var s=State();var p=Project(s,project);
                var c=p.commits.SingleOrDefault(x=>x.id==version);
                if(c==null||c.key!=key||s.git[project][version]!=oid)throw Invalid();
                var d=Read();
                var target=NasSettings.Normalize(root);
                Add(d,p,c,target,oid);
                if(verifyAll)d.items.First(x=>Same(target,x.root)&&x.project==p.id&&x.version==c.id&&x.oid==oid).verifyAll=true;
                Save(d);
                return d;
            }
        }
        public Data Remove(string id){
            lock(gate){
                var d=Read();d.items.RemoveAll(i=>i.id==id);Save(d);return d;
            }
        }
        public Data Send(NasStore target,GitVault git,string id,TransferProgress progress=null){
            Item item;
            lock(gate){
                item=Read().items.SingleOrDefault(i=>i.id==id);
                if(item==null||!Same(item.root,target.Root))throw new IOException("共享地址与已确认的目标不一致，已暂停此项。");
                var s=State();
                var p=Project(s,item.project);
                if(!p.commits.Any(c=>c.id==item.version&&c.key==item.key)||s.git[item.project][item.version]!=item.oid)throw Invalid();
            }
            try {
                target.Publish(store,git,item.project,item.version,item.key,progress,item.verifyAll);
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
