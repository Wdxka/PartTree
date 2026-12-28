using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Row=System.Collections.Generic.Dictionary<string,object>;

namespace PartTree {
    sealed partial class Store {
        // Only expire this account's private handles. Never follow their values.
        internal void ForgetFolders(IEnumerable<string> tokens) {
            foreach(var token in tokens)roots.Remove(token);
        }
    }

    internal sealed class ProjectTrash {
        readonly string home;
        readonly long account;
        readonly GitVault git;
        readonly Store store;
        readonly NasOutbox outbox;
        string ticket,signature,selection;
        DateTime expires;
        internal bool RestartRequired {get;private set;}
        internal bool Cleaning {get;private set;}
        internal ProjectTrash(string folder,long user,Store vault,GitVault history,NasOutbox queue,bool cleaning=false) {
            home=folder;account=user;store=vault;git=history;outbox=queue;Cleaning=cleaning;
        }
        internal sealed class Summary {
            public string ticket;
            public string[] ids;
            public int versions,objects,shared,uploads,collab;
            public long bytes;
        }
        internal sealed class Result {
            public string[] ids;
            public NasOutbox.Data queue;
            public bool cleaning;
            public long revision;
        }
        sealed class Plan {
            internal TrashTransaction tx;
            internal HashSet<string> tokens;
            internal NasOutbox.Data queue;
            internal long revision;
            internal Summary info=new Summary();
        }
        static IOException Changed(){return new IOException("项目列表或删除范围已变化，请返回回收站重新确认。");}
        static string Get(Row row,string key) {
            object v;return row.TryGetValue(key,out v)?v as string:null;
        }
        static IEnumerable<Row> Rows(Row row,string key) {
            return ((IEnumerable)row[key]).Cast<Row>();
        }
        static string Pack(object value){return Store.Json().Serialize(value);}
        static Row Parse(string value){return (Row)Store.Json().DeserializeObject(value);}
        static string Collaboration(Row project) {
            string id=Get(project,"collabId");
            if(!String.IsNullOrEmpty(id))return id;
            // Legacy projects derive their collaboration key from the name.
            string name=Get(project,"name");
            if(String.IsNullOrEmpty(name))name="项目";
            uint h=2166136261;
            for(int i=0;i<name.Length;i++){
                h=unchecked((h^name[i])*16777619);
                if(Char.IsSurrogatePair(name,i))i++;
            }
            return "p-"+h.ToString("x");
        }
        static void Prune(TrashTransaction tx,string path,string group,HashSet<string> keys) {
            string original=tx.Read(path);
            if(original==null)return;
            var root=Parse(original);
            var map=group==null?root:(Row)root[group];
            int n=map.Count;
            foreach(var key in keys)map.Remove(key);
            if(map.Count!=n)tx.Replace(path,original,Pack(root));
        }
        // Keep the previous backup of unrelated projects, but never allow
        // restoring a .bak to resurrect purged history or queued uploads.
        void PruneQueue(TrashTransaction tx,string path,HashSet<string> selected) {
            string original=tx.Read(path);
            if(original==null)return;
            var root=Parse(original);
            if(Convert.ToInt64(root["account"])!=account)throw Changed();
            bool changed=false;
            foreach(string key in new[]{"items","rules"}) {
                var rows=Rows(root,key).ToArray();
                var alive=rows.Where(x=>!selected.Contains(Get(x,"project"))).ToArray();
                if(rows.Length!=alive.Length){root[key]=alive;changed=true;}
            }
            if(changed)tx.Replace(path,original,Pack(root));
        }
        static void PruneIndex(Plan plan,string path,string original,Row root,HashSet<string> selected) {
            if(original==null)return;
            if(root==null)root=Parse(original);
            var projects=Rows(root,"projects").ToArray();
            var remaining=projects.Where(x=>!selected.Contains(Get(x,"id"))).ToArray();
            bool changed=projects.Length!=remaining.Length;
            root["projects"]=remaining;
            var hidden=new HashSet<string>();
            if(root.ContainsKey("removedProjects")&&root["removedProjects"]!=null) {
                var prior=((IEnumerable)root["removedProjects"]).Cast<string>().ToArray();
                var ids=prior.Where(id=>!selected.Contains(id)).ToArray();
                hidden.UnionWith(ids);
                root["removedProjects"]=ids;
                changed|=prior.Length!=ids.Length;
            }
            if(selected.Contains(Get(root,"current"))) {
                root["current"]=remaining.Select(p=>Get(p,"id")).FirstOrDefault(id=>!hidden.Contains(id))??"";
                changed=true;
            }
            if(root.ContainsKey("git")&&root["git"]!=null)
                foreach(string id in selected)changed|=((Row)root["git"]).Remove(id);
            if(changed) {
                root["trashRevision"]=plan.revision;
                plan.tx.Replace(path,original,Pack(root));
            }
        }
        // A whole manifest can be shared, as can a single part in otherwise
        // different assemblies. Count references across ALL retained history,
        // including projects still in the bin, not just current branch tips.
        void Snapshots(Plan p,GitVault.State state,HashSet<string> selected,bool verify) {
            var drop=new HashSet<string>();var keep=new HashSet<string>();
            var dropObjects=new HashSet<string>();var keepObjects=new HashSet<string>();
            var tx=p.tx;
            foreach(var project in state.projects.Where(x=>!x.demo)) {
                bool target=selected.Contains(project.id);
                if(target) {
                    string repo="vault/repos/"+project.id+".git";
                    if(tx.Has(repo)){
                        tx.Drop(repo);
                        if(verify)git.ReadLog(project.id);
                    }
                }
                foreach(var c in project.commits) {
                    if(!(target?drop:keep).Add(c.key))continue;
                    if(!Regex.IsMatch(c.key??"",@"\A[a-f0-9]{64}\z"))throw Changed();
                    var entries=tx.Has("vault/manifests/"+c.key+".json")?store.Files(c.key):git.Files(project.id,c.id,c.key);
                    if(entries==null||entries.Count==0)throw Changed();
                    foreach(var e in entries) {
                        if(!Regex.IsMatch(e.h??"",@"\A[a-f0-9]{64}\z"))throw Changed();
                        (target?dropObjects:keepObjects).Add(e.h);
                    }
                }
            }
            foreach(var key in drop.Except(keep)){
                string path="vault/manifests/"+key+".json";
                tx.Drop(path);tx.Drop(path+".bak");
            }
            p.info.shared=dropObjects.Count(keepObjects.Contains);
            foreach(var h in dropObjects.Except(keepObjects)) {
                var bytes=tx.Drop("vault/objects/"+h.Substring(0,2)+"/"+h);
                if(bytes>0){p.info.bytes+=bytes;p.info.objects++;}
            }
        }
        Plan Build(string project,bool all,bool verify) {
            var tx=new TrashTransaction(home,account);
            if(Cleaning)throw new IOException("上一次清理尚未完成。请先重试清理。");
            if(tx.Has("vault/git-pending.json"))throw new IOException("请先重启 PartTree，完成上次版本保存。");
            var original=tx.Read(TrashTransaction.Index);
            if(original==null)throw Changed();
            var state=Store.Json().Deserialize<GitVault.State>(original);
            var root=Parse(original);
            var removed=state.removedProjects;
            var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(removed==null||removed.Length==0||state.projects.Any(x=>!Regex.IsMatch(x.id??"",@"\A[a-zA-Z0-9_-]{1,80}\z")||!known.Add(x.id))||
                removed.Distinct().Count()!=removed.Length||removed.Except(state.projects.Select(x=>x.id)).Any()||
                removed.Contains(Get(root,"current"))||(all?!String.IsNullOrEmpty(project):!removed.Contains(project)))throw Changed();
            var ids=all?removed.Reverse().ToArray():new[]{project};
            var selected=new HashSet<string>(ids);
            var plan=new Plan {tx=tx,tokens=new HashSet<string>()};
            plan.info.ids=ids;
            plan.revision=checked(state.trashRevision+1);
            var projects=Rows(root,"projects").ToArray();
            var retainedTokens=new HashSet<string>();
            var collabs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sharedCollabs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var demos=new HashSet<string>(state.projects.Where(x=>x.demo).Select(x=>x.id));
            foreach(var row in projects) {
                string id=Get(row,"id");bool target=selected.Contains(id);
                if(target)plan.info.versions+=Rows(row,"commits").Count();
                if(demos.Contains(id))continue;
                (target?collabs:sharedCollabs).Add(Collaboration(row));
                foreach(var branch in Rows(row,"branches")) {
                    string token=Get(branch,"token");
                    if(!String.IsNullOrEmpty(token))(target?plan.tokens:retainedTokens).Add(token);
                }
            }
            plan.tokens.ExceptWith(retainedTokens);
            collabs.ExceptWith(sharedCollabs);
            if(selected.Any(id=>!demos.Contains(id))) {
                Snapshots(plan,state,selected,verify);
                foreach(var id in collabs) {
                    string pending="collab-outbox/"+id+".json",cache="collab-cache/"+id+".json";
                    if(tx.Has(pending))plan.info.collab++;
                    tx.Drop(pending);tx.Drop(pending+".bak");tx.Drop(cache);tx.Drop(cache+".bak");
                }
                foreach(var suffix in new[]{"",".bak"}) {
                    Prune(tx,"vault/folders.json"+suffix,null,plan.tokens);
                    Prune(tx,"github-links.json"+suffix,"remotes",selected);
                    PruneQueue(tx,"nas-outbox.json"+suffix,selected);
                }
                plan.queue=outbox.Snapshot();
                plan.info.uploads=plan.queue.items.RemoveAll(i=>selected.Contains(i.project));
                plan.queue.rules.RemoveAll(r=>selected.Contains(r.project));
            }
            tx.Drop("vault/git-pending.json.bak");
            string backup=TrashTransaction.Index+".bak";
            PruneIndex(plan,backup,tx.Read(backup),null,selected);
            PruneIndex(plan,TrashTransaction.Index,original,root,selected);
            return plan;
        }
        static string Signature(Plan p){return p.tx.Signature+Pack(p.info);}
        internal Summary Preview(string project,bool all) {
            ticket=null;
            var p=Build(project,all,false);
            selection=all?"*":project;
            signature=Signature(p);
            expires=DateTime.UtcNow.AddMinutes(10);
            p.info.ticket=ticket=Guid.NewGuid().ToString("N");
            return p.info;
        }
        internal Result Commit(string key,string confirmation) {
            if(String.IsNullOrEmpty(ticket)||key!=ticket||expires<DateTime.UtcNow)throw Changed();
            ticket=null;
            bool all=selection=="*";
            if(confirmation!=(all?"清空":"yes"))throw Changed();
            var p=Build(all?"":selection,all,true);
            if(signature!=Signature(p))throw Changed();
            try {Cleaning=!p.tx.Apply();}
            catch(Exception ex){
                RestartRequired=File.Exists(Path.Combine(home,"vault","trash-pending.json"));
                if(RestartRequired)throw new IOException("清理中断。请解除文件占用后完全退出并重启 PartTree，程序将自动核对本机存档。",ex);
                throw new IOException("未完成删除，请检查文件占用与目录权限。"+ex.Message,ex);
            }
            store.ForgetFolders(p.tokens);
            return new Result{ids=p.info.ids,queue=p.queue,cleaning=Cleaning,revision=p.revision};
        }
        internal bool Retry() {
            if(Cleaning)Cleaning=!new TrashTransaction(home,account).Recover();
            return !Cleaning;
        }
    }
}
