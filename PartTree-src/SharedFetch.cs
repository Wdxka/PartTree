using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace PartTree {
    // Build a small local DAG above verified local commits. References in
    // parents are local R/S labels or incoming Git IDs resolved in order.
    // Only explicitly shared snapshots with a path to a known local base
    // are eligible. A private intermediate is traversed by ID, never read.
    internal sealed class SharedFetch {
        internal sealed class Step {
            public string record,oid,key,author,branch,version,title,time;
            public string[] parents;
            public object snapshot;
            internal string previous;
            internal List<Store.Entry> files;
        }
        public List<Step> steps=new List<Step>();
        public string existing,basis;
        public bool byContent;
        public int objects;
        internal readonly Dictionary<string,string> keys=new Dictionary<string,string>();
        internal long download;
        internal string Identity {
            get {return String.Join("|",steps.Select(x=>x.record+":"+String.Join(",",x.parents)))+"/"+existing+"/"+basis+"/"+byContent;}
        }
        // Pre-0.10 imports kept only the source record in UI metadata. Use
        // its verified descriptor + manifest to recognize those same commits.
        sealed class LegacyIndex { public LegacyProject[] projects {get;set;} }
        sealed class LegacyProject { public string id {get;set;} public LegacyCommit[] commits {get;set;} }
        sealed class LegacyCommit {
            public string id {get;set;}
            public Origin remoteSource {get;set;}
            public Origin received {get;set;}
        }
        sealed class Origin { public string record {get;set;} }

        // A private merge between two published snapshots may expand a
        // parent into several paths. Discard only redundant ancestors that
        // are already provably reachable from another candidate.
        static string[] Frontier(string[] candidates,Dictionary<string,string[]> history) {
            if(candidates.Length<=2)return candidates;
            var seen=new HashSet<string>();
            var visit=new Stack<string>(candidates.SelectMany(c=>history[c]));
            while(visit.Count!=0) {
                var at=visit.Pop();
                if(seen.Add(at))foreach(var parent in history[at])visit.Push(parent);
            }
            return candidates.Where(c=>!seen.Contains(c)).ToArray();
        }

        internal static SharedFetch Prepare(Store store,SharedGraph graph,NasStore.Row selected,string project,
                bool history,bool explicitSelection,CancellationToken stop) {
            var raw=store.Load();
            var state=Store.Json().Deserialize<GitVault.State>(raw);
            var p=state.projects.SingleOrDefault(x=>!x.demo&&x.id==project);
            if(p==null||state.IsRemoved(project))throw new IOException("请打开未移除的本机项目。");
            var ids=state.git[project];
            var plan=new SharedFetch();
            var local=new Dictionary<string,string>();
            var labels=p.commits.ToDictionary(c=>c.id);
            Action<string,GitVault.Commit> remember=(oid,c)=>{
                if(String.IsNullOrEmpty(oid))return;
                var source=graph.Snapshot(oid);
                if(source!=null&&source.record.key!=c.key)
                    throw new InvalidDataException("同一提交对应的文件清单不一致，请核对共享库。");
                string prior;
                if(!local.TryGetValue(oid,out prior))local.Add(oid,c.id);
                else if(labels[prior].key!=c.key)throw new InvalidDataException("本机来源标识不一致。");
            };
            foreach(var c in p.commits) {
                plan.keys[c.id]=c.key;
                remember(ids[c.id],c);
                remember(c.originOid,c);
            }
            if(p.commits.Any(c=>c.originOid==null)&&
                (raw.Contains("\"remoteSource\"")||raw.Contains("\"received\""))) {
                var old=Store.Json().Deserialize<LegacyIndex>(raw).projects.Single(x=>x.id==project);
                var byRecord=graph.rows.ToDictionary(row=>row.id);
                foreach(var c in old.commits) {
                    var origin=c.remoteSource??c.received;
                    NasStore.Row row;
                    var label=labels[c.id];
                    if(label.originOid==null&&origin!=null&&byRecord.TryGetValue(origin.record??"",out row)&&
                        (label.parents.Length==0||label.b!="main")&&row.record.key==label.key)remember(row.record.oid,label);
                }
            }
            var target=selected.record;
            if(local.TryGetValue(target.oid,out plan.existing)) {
                plan.basis=plan.existing;
                return plan;
            }

            var lineage=p.commits.ToDictionary(c=>c.id,c=>c.parents);
            var refs=new Dictionary<string,string[]>();
            var pending=new Stack<string>();
            pending.Push(target.oid);
            while(pending.Count>0) {
                stop.ThrowIfCancellationRequested();
                var oid=pending.Peek();
                string id;
                if(local.TryGetValue(oid,out id)) {
                    refs[oid]=new[]{id};
                    pending.Pop();continue;
                }
                var parents=graph.Parents(oid);
                var next=parents.FirstOrDefault(k=>!refs.ContainsKey(k));
                if(next!=null){pending.Push(next);continue;}
                pending.Pop();
                var source=oid==target.oid?selected:graph.Snapshot(oid);
                var found=Frontier(parents.SelectMany(k=>refs[k]).Distinct().ToArray(),lineage);
                // Older clients only exported a main manifest key. It may
                // be used once, by explicit choice, only if unambiguous.
                if(found.Length==0&&oid==target.oid&&explicitSelection&&target.baseKey!=null) {
                    var match=p.commits.Where(c=>c.b=="main"&&c.key==target.baseKey).ToArray();
                    if(match.Length==1){plan.byContent=true;found=new[]{match[0].id};}
                    if(match.Length>1)throw new IOException("多个主线版本的内容相同，无法确定共同基准。请取出副本核对。");
                }
                if(found.Length>2)throw new IOException("缺少中间合并记录，无法确定两条来源。请先分别收取更早的共享版本。");
                if(found.Length==0||source==null||(!history&&oid!=target.oid)) {
                    refs[oid]=found;
                    continue;
                }
                if(plan.steps.Count>=100)throw new IOException("本次收取超过 100 个版本。请先收取较早的共享版本，再继续。");
                var r=source.record;
                plan.steps.Add(new Step{record=source.id,oid=oid,key=r.key,author=r.author,branch=r.branch,title=r.title,
                    time=r.time,version=r.version,parents=found,previous=plan.keys[found[0]]});
                plan.keys[oid]=r.key;lineage[oid]=found;
                refs[oid]=new[]{oid};
            }
            if(plan.steps.Count==0||plan.steps.Last().oid!=target.oid)
                throw new IOException("找不到可核对的共同版本。请切换本机项目，或从「连接远端仓库」单独拉取。");
            plan.basis=plan.steps.First().parents[0];
            return plan;
        }

        int batchCount;
        long batchBytes;
        internal void Inspect(NasStore share,Store store,List<Store.Entry> tip,CancellationToken stop) {
            var seen=new Dictionary<string,long>();
            long total=0;
            foreach(var step in steps) {
                stop.ThrowIfCancellationRequested();
                step.files=step==steps.Last()?tip:share.ReadManifest(share.Describe(step.record));
                if(step.files.Any(f=>!Store.ProjectFile(f.p)))throw new InvalidDataException("历史版本包含临时文件，请核对来源。");
                if((total+=step.files.Count)>500000)throw new IOException("历史文件条目较多，请从更早的版本分批收取。");
                foreach(var file in step.files) {
                    long size;
                    if(seen.TryGetValue(file.h,out size)) {
                        if(size!=file.size)throw new InvalidDataException("历史版本中相同内容的文件大小不一致。");
                    } else {
                        seen.Add(file.h,file.size);
                        if(!File.Exists(store.ObjectPath(file.h))){objects++;download+=file.size;}
                    }
                }
            }
            batchCount=seen.Count;
            batchBytes=seen.Values.Sum();
        }
        internal void Import(NasStore share,Store store,CancellationToken stop,TransferProgress progress) {
            // The denominator spans the whole history, counting repeated files once.
            var batch=new TransferProgress.Batch(progress,"收取并校验共享版本",batchBytes,batchCount);
            int n=0;
            var verified=new HashSet<string>();
            foreach(var step in steps) {
                batch.Version="版本 "+(++n)+"/"+steps.Count+" · ";
                store.ImportRemote(step.files,step.key,share.ObjectFile,stop,progress,verified,batch);
                step.snapshot=store.Changes(step.previous,step.key,step.files);
            }
            batch.Finish();
        }
    }
}
