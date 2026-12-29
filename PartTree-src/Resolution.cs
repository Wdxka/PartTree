using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace PartTree {
    // Build an isolated working tree. Only hashes from the two pinned manifests
    // may enter it. No CAD data, paths or version keys are accepted from the UI.
    internal static class Resolution {
        public static List<Store.Entry> Select(List<Store.Entry> main,List<Store.Entry> source,
                List<GitVault.Difference> rows,Dictionary<string,string> choices,bool allowSame=false) {
            if(choices==null||choices.Count!=rows.Count)throw new IOException("请逐项确认文件取舍。");
            var selected=main.ToDictionary(x=>x.p,StringComparer.OrdinalIgnoreCase);
            var other=source.ToDictionary(x=>x.p,StringComparer.OrdinalIgnoreCase);
            bool changed=false,manual=false;
            foreach(var row in rows) {
                string mode;
                if(!choices.TryGetValue(row.path,out mode)||!(mode=="main"||mode=="source"||mode=="manual"))
                    throw new IOException("存在未确认的文件。"+row.path);
                if(mode=="manual")manual=true;
                if(mode=="main"||(mode=="manual"&&selected.ContainsKey(row.path)))continue;
                Store.Entry item;
                if(other.TryGetValue(row.path,out item))selected[row.path]=item;
                else selected.Remove(row.path);
                changed=true;
            }
            if(!allowSame&&!manual&&!changed)throw new IOException("所选内容与当前主线一致。无需创建副本，可返回审核并记录处理意见。");
            if(selected.Count==0)throw new IOException("选取结果为空，请保留至少一个工程文件。");
            var result=selected.Values.OrderBy(x=>x.p,StringComparer.OrdinalIgnoreCase).ToList();
            NasStore.CheckFiles(result);
            return result;
        }
        public static GitVault.Comparison WorkComparison(Store store,GitVault git,string project,string version,string main,string token,TransferProgress progress=null) {
            var state=Store.Json().Deserialize<GitVault.State>(store.Load());
            var p=state.projects.SingleOrDefault(x=>x.id==project&&!x.demo);
            if(p==null||state.IsRemoved(project))throw new IOException("请打开本机项目。");
            var b=p.branches.Single(x=>x.id==p.work);
            if(b.tracking||b.head!=main||b.token!=token||b.id=="main"||String.IsNullOrEmpty(token))
                throw new IOException("当前工作分支已变化，请重新对比。");
            if(version==main||!p.commits.Any(c=>c.id==version&&p.branches.Any(x=>x.tracking&&x.id==c.b)))
                throw new IOException("请选择一个已收取的只读版本。");
            var diff=git.ComparePair(project,main,version);
            if(diff.ancestor==version)throw new IOException("当前工作分支已包含这个版本，无需再次合并。");
            if(!store.Matches(token,p.commits.Single(c=>c.id==main).key,progress))
                throw new IOException("工作目录还有未记录的修改。请先在版本历史中上传变更，再合并。");
            return diff;
        }
        public static object Create(Store store,GitVault git,string project,string version,string main,string ancestor,
                string review,string choicesJson,string dest,string token=null,TransferProgress progress=null) {
            var state=Store.Json().Deserialize<GitVault.State>(store.Load());
            var p=state.projects.Single(x=>x.id==project&&!x.demo);
            bool work=token!=null;
            if(!work&&!p.reviews.Any(x=>x.id==review&&x.@ref==version&&x.status=="待审核"))
                throw new IOException("原送审记录已变化，请重新审核。");
            var diff=work?WorkComparison(store,git,project,version,main,token,progress):git.Compare(project,version);
            if(diff.main!=main||diff.ancestor!=ancestor)throw new IOException("主线或共同版本已变化，请重新对比。");
            var choices=Store.Json().Deserialize<Dictionary<string,string>>(choicesJson);
            var left=git.Files(project,main,p.commits.Single(x=>x.id==main).key);
            var right=git.Files(project,version,p.commits.Single(x=>x.id==version).key);
            var files=Select(left,right,diff.rows,choices,work);
            var path=store.Restore(null,dest,files,progress:progress,stage:"生成合并工作副本");
            string reference="";
            try {
                if(choices.Values.Contains("manual"))reference=store.Restore(null,dest,right,progress:progress,stage:"生成对照副本");
                return new { path, reference, token=store.Register(path), count=files.Count };
            } catch(Exception ex) { throw new IOException("未建立分支。请保留已取出的副本 "+path+"。"+ex.Message); }
        }
    }
}
