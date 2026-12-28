using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PartTree {
    // A share has no writer for "current". Reconstruct the frontier from
    // immutable descriptors, including parents received out of order. Never
    // use clocks, display numbers, project names or equal CAD as ancestry.
    internal sealed class SharedGraph {
        const int Limit=128;
        static readonly string[] Empty=new string[0];
        readonly Dictionary<string,string[]> edges=new Dictionary<string,string[]>();
        readonly Dictionary<string,NasStore.Row> snapshots=new Dictionary<string,NasStore.Row>();
        readonly List<string> newestFirst=new List<string>();
        internal readonly List<NasStore.Row> rows;

        internal static string[] Links(GitVault.Project p,Dictionary<string,string> ids,GitVault.Commit at) {
            var byId=p.commits.ToDictionary(c=>c.id);
            var seen=new HashSet<string>();
            var queue=new Queue<GitVault.Commit>();
            var result=new List<string>();
            queue.Enqueue(at);
            while(queue.Count>0&&result.Count<Limit) {
                var item=queue.Dequeue();
                if(!seen.Add(item.id))continue;
                var oid=GitRunner.Oid(ids[item.id]);
                // A clone has its own local commit and the exact identity of
                // the received snapshot. Cross that boundary once, never
                // present a locally inferred base as a remote Git parent.
                if(item.originOid!=null) {
                    result.Add(oid+" "+GitRunner.Oid(item.originOid));
                    continue;
                }
                if(item.parents.Length==0)continue;
                result.Add(oid+" "+String.Join(" ",item.parents.Select(id=>GitRunner.Oid(ids[id]))));
                foreach(var id in item.parents)queue.Enqueue(byId[id]);
            }
            return result.Count==0?null:result.ToArray();
        }

        static InvalidDataException Invalid(){
            return new InvalidDataException("共享提交的版本关系有冲突或循环。已停止跟随，请核对 NAS 记录。");
        }
        internal static void Validate(NasStore.Record record) {
            if(record.links==null)return;
            if(record.links.Length==0||record.links.Length>Limit)throw Invalid();
            var reachable=new HashSet<string>{record.oid};
            var unique=new HashSet<string>();
            foreach(var row in record.links) {
                if(row==null||(row.Length!=81&&row.Length!=122))throw Invalid();
                var parts=row.Split(' ');
                if((parts.Length!=2&&parts.Length!=3)||!reachable.Contains(parts[0])||
                   !unique.Add(parts[0])||parts.Distinct().Count()!=parts.Length)throw Invalid();
                foreach(var parent in parts.Skip(1))reachable.Add(GitRunner.Oid(parent));
            }
        }

        internal SharedGraph(IEnumerable<NasStore.Row> source) {
            rows=source.OrderBy(x=>x.id,StringComparer.Ordinal).ToList();
            foreach(var row in rows) {
                var r=row.record;
                NasStore.Row prior;
                if(snapshots.TryGetValue(r.oid,out prior)) {
                    if(prior.record.key!=r.key)throw Invalid();
                } else snapshots.Add(r.oid,row);
                foreach(var link in r.links??Empty) {
                    var parts=link.Split(' ');
                    var parents=parts.Skip(1).ToArray();
                    string[] known;
                    if(edges.TryGetValue(parts[0],out known)) {
                        if(!known.SequenceEqual(parents))throw Invalid();
                    } else {
                        if(edges.Count>=100000)throw new InvalidDataException("该项目的共享版本关系过多，请拆分共享目录。");
                        edges.Add(parts[0],parents);
                    }
                }
            }
            // Check even disconnected components, without recursion on
            // untrusted input or a quadratic per-tip traversal.
            var children=edges.Keys.ToDictionary(x=>x,x=>0);
            foreach(var parents in edges.Values)
                foreach(var parent in parents)if(children.ContainsKey(parent))children[parent]++;
            var queue=new Queue<string>(children.Where(e=>e.Value==0).Select(e=>e.Key));
            while(queue.Count>0) {
                var next=queue.Dequeue();
                newestFirst.Add(next);
                foreach(var parent in edges[next])
                    if(children.ContainsKey(parent)&&--children[parent]==0)queue.Enqueue(parent);
            }
            if(newestFirst.Count!=children.Count)throw Invalid();
        }
        internal string[] Parents(string oid) {
            string[] found;
            return edges.TryGetValue(oid,out found)?found:Empty;
        }
        internal NasStore.Row Snapshot(string oid) {
            NasStore.Row found;
            return snapshots.TryGetValue(oid,out found)?found:null;
        }
        HashSet<string> Ancestors(IEnumerable<string> tips) {
            var seen=new HashSet<string>();
            var pending=new Stack<string>(tips.SelectMany(Parents));
            while(pending.Count>0) {
                var item=pending.Pop();
                if(!seen.Add(item))continue;
                foreach(var parent in Parents(item))pending.Push(parent);
            }
            return seen;
        }
        internal bool Contains(string tip,string ancestor) {
            return tip==ancestor||Ancestors(new[]{tip}).Contains(ancestor);
        }
        // Keep following a selected route when a previously declined peer
        // advances. Never hide a merge that also includes the chosen anchor.
        // Propagate both sets from old to new in a single pass.
        internal NasStore.Row[] Follow(NasStore.Row[] branch,NasStore.Row[] heads,NasStore.Row anchor,string[] others) {
            if(anchor==null||heads.Length<=1||others==null||others.Length==0)return heads;
            var ignored=new HashSet<string>(others);
            var side=new HashSet<string>(branch.Where(x=>ignored.Contains(x.id)).Select(x=>x.record.oid));
            var chosen=new HashSet<string>{anchor.record.oid};
            for(int i=newestFirst.Count-1;i>=0;i--) {
                var child=newestFirst[i];
                foreach(var parent in edges[child]) {
                    if(chosen.Contains(parent))chosen.Add(child);
                    if(side.Contains(parent))side.Add(child);
                }
            }
            return heads.Where(x=>chosen.Contains(x.record.oid)||!side.Contains(x.record.oid)).ToArray();
        }
        internal NasStore.Row[] Heads(IEnumerable<NasStore.Row> branch) {
            var group=branch.GroupBy(x=>x.record.oid).Select(g=>g.First()).ToArray();
            if(group.Length<=1)return group;
            var behind=Ancestors(group.Select(x=>x.record.oid));
            return group.Where(x=>!behind.Contains(x.record.oid)).ToArray();
        }
    }
}
