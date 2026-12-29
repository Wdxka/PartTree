using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PartTree {
    // The share is storage only. Objects, manifests and index records are
    // immutable. A record is visible only after all its dependencies were verified.
    internal sealed class NasStore {
        public const string DefaultAddress="";
        public readonly string Root;
        readonly string area, records, manifests, objects;
        sealed class Cached {
            public Record Value;
            public long Length,Modified,Created;
            public bool Matches(FileInfo f) {
                return f.Length==Length && f.LastWriteTimeUtc.Ticks==Modified && f.CreationTimeUtc.Ticks==Created;
            }
        }
        Dictionary<string,Cached> cache=new Dictionary<string,Cached>();
        readonly Dictionary<string,SharedGraph> graphs=new Dictionary<string,SharedGraph>();
        internal SharedGraph Graph(Listing list,string projectId) {
            SharedGraph graph;
            if(graphs.TryGetValue(projectId,out graph))return graph;
            if(graphs.Count>=16)graphs.Clear();
            return graphs[projectId]=new SharedGraph(list.rows.Where(x=>x.record.projectId==projectId));
        }
        public sealed class Record {
            public string projectId,project,branch,version,title,time,author,oid,key;
            public int count;
            public long bytes;
            public string baseKey;
            // Bounded child -> parent object IDs only. No private titles, paths
            // or additional CAD snapshots are published with this ancestry.
            public string[] links;
            internal Record Summary() {
                var result=(Record)MemberwiseClone();
                result.links=null;
                return result;
            }
        }
        const int MaxManifest=32*1024*1024,MaxRecord=32768;
        static readonly Regex Hex=new Regex(@"\A[0-9a-f]{64}\z");
        static readonly Regex Device=new Regex(@"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]|CONIN\$|CONOUT\$)\s*(\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        public NasStore(string root) {
            Root=root;
            area=Path.Combine(root,"PartTree-v1");
            records=Path.Combine(area,"versions");
            manifests=Path.Combine(area,"manifests");
            objects=Path.Combine(area,"objects");
        }
        static void Guard(string path,bool dir) {
            var attrs=File.GetAttributes(path);
            if((attrs&FileAttributes.ReparsePoint)!=0 || ((attrs&FileAttributes.Directory)!=0)!=dir)
                throw new IOException("共享库包含链接或类型异常的路径，操作已停止。");
        }
        static bool HasDirectory(string path) {
            try { Guard(path,true); return true; }
            catch(FileNotFoundException){return false;}
            catch(DirectoryNotFoundException){return false;}
        }
        static void Make(string path) {
            Directory.CreateDirectory(path);
            Guard(path,true);
        }
        void Connect() {
            if(String.IsNullOrWhiteSpace(Root))throw new IOException("请先在「NAS 共享」中设置共享地址。");
            try { Guard(Root,true); }
            catch (Exception ex) { throw new IOException("无法连接 NAS，请检查网络和当前 Windows 账户权限。"+ex.Message); }
        }
        public object Probe() { Connect();return NasProbe.Check(Root); }
        static void RequireHash(string id) {
            if (id==null||!Hex.IsMatch(id)) throw new InvalidDataException("共享版本标识无效。");
        }
        static string Digest(string path,long expected,Action<long> report=null) {
            Guard(path,false);
            using(var src=File.OpenRead(path)) {
                if(src.Length!=expected)throw new InvalidDataException("存储对象大小不符。");
                return TransferProgress.Digest(src,report);
            }
        }
        static bool WriteOnce(string dir,string hash,string suffix,long length,Func<Stream> source,TransferProgress.Batch batch=null) {
            RequireHash(hash);
            Guard(dir,true);
            string target=Path.Combine(dir,hash+suffix);
            if(File.Exists(target)) {
                if(Digest(target,length,batch==null?null:batch.Pass("核对 NAS 已有内容"))!=hash)throw new InvalidDataException("共享库已有同名但损坏的内容，未覆盖。");
                return false;
            }
            string temp=Path.Combine(dir,".tmp-"+Guid.NewGuid().ToString("N"));
            bool owned=false;
            try {
                using(var input=source())
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072)) {
                    owned=true;
                    if(input.Length!=length)throw new IOException("源对象大小不符。");
#if NAS_TEST
                    NasRaceChecks.PartialWrite(input,stream,length);
#endif
                    TransferProgress.Copy(input,stream,batch==null?null:batch.Pass("上传文件",0,.5));
                    stream.Flush(true);
                }
                if(Digest(temp,length,batch==null?null:batch.Pass("NAS 回读校验",.5,1))!=hash)throw new InvalidDataException("NAS 写入校验失败，未发布版本。");
                try { File.Move(temp,target);owned=false; }
                catch(IOException) {
                    if(!File.Exists(target)||Digest(target,length)!=hash)throw;
                }
                return true;
            } finally { if(owned)File.Delete(temp); }
        }
        static string Read(string dir,string hash,int maxBytes) {
            RequireHash(hash);Guard(dir,true);
            var path=Path.Combine(dir,hash+".json");
            Guard(path,false);
            using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new BinaryReader(f)) {
                if(f.Length<=0||f.Length>maxBytes)throw new InvalidDataException("NAS 记录大小异常。");
                var data=reader.ReadBytes((int)f.Length);
                if(Program.Hash(data)!=hash)throw new InvalidDataException("共享记录校验失败。");
                return Program.Utf.GetString(data);
            }
        }
        static void Validate(Record r) {
            if(r==null)throw new InvalidDataException("NAS 记录为空。");
            RequireHash(r.key);
            if(r.baseKey!=null)RequireHash(r.baseKey);
            GitRunner.Oid(r.oid);
            SharedGraph.Validate(r);
            if(!Regex.IsMatch(r.projectId??"",@"\A[a-zA-Z0-9_-]{1,80}\z")||!Regex.IsMatch(r.version??"",@"\A[SR][0-9]{1,12}\z")
                ||r.count<1||r.count>100000||r.bytes<0||r.bytes>(1L<<41))throw new InvalidDataException("无效的 NAS 记录。");
            DateTimeOffset dt;
            if(!DateTimeOffset.TryParse(r.time,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out dt))throw new InvalidDataException("共享版本时间无效。");
            foreach(var s in new[]{r.project,r.branch,r.title,r.author})
                if(String.IsNullOrWhiteSpace(s)||s.Length>512)throw new InvalidDataException("无效的共享版本信息。");
        }
        internal static void CheckFiles(List<Store.Entry> files) {
            if(files==null||files.Count<1||files.Count>100000)throw new InvalidDataException("文件清单大小异常。");
            var unique=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sizes=new Dictionary<string,long>(StringComparer.Ordinal);
            foreach(var e in files) {
                if(e==null||String.IsNullOrWhiteSpace(e.p)||e.size<0||e.size>(1L<<37)||e.p.Length>1024||
                   !unique.Add(e.p))
                    throw new InvalidDataException("共享清单中包含异常文件。");
                RequireHash(e.h);
                long size;
                if(sizes.TryGetValue(e.h,out size)&&size!=e.size)throw new InvalidDataException("相同内容的文件大小相互矛盾。");
                sizes[e.h]=e.size;
                foreach(var part in e.p.Split('\\')) {
                    if(String.IsNullOrEmpty(part)||part.Length>255||part.EndsWith(".")||part.EndsWith(" ")||
                       part.IndexOfAny(Path.GetInvalidFileNameChars())>=0||Device.IsMatch(part))
                        throw new InvalidDataException("共享清单包含无效路径，已停止取出。");
                }
                if(!Store.ProjectFile(e.p)||e.size==0&&Store.Cad(e.p))throw new InvalidDataException("共享清单中含有临时文件、受限路径或空 CAD 文件。");
            }
            foreach(var e in files){
                for(var parent=Path.GetDirectoryName(e.p);!String.IsNullOrEmpty(parent);parent=Path.GetDirectoryName(parent))
                    if(unique.Contains(parent))throw new InvalidDataException("共享清单中的文件与文件夹路径冲突。");
            }
        }
        Record GetRecord(string id) {
            var item=Store.Json().Deserialize<Record>(Read(records,id,MaxRecord));
            Validate(item);
            return item;
        }
        public sealed class Row {
            public string id; public Record record;
            internal Row Summary(){return new Row{id=id,record=record.Summary()};}
        }
        public sealed class Listing { public List<Row> rows; public int rejected; }
        public Listing List(bool verifyAll=true) {
            // A manual refresh, or the first successful read after an outage,
            // verifies every descriptor. Polling reuses only unchanged entries.
            try { return ListCore(verifyAll); }
            catch { cache.Clear();graphs.Clear();throw; }
        }
        Listing ListCore(bool verifyAll) {
            Connect();
            var rows=new List<Row>();int rejected=0;
            var next=new Dictionary<string,Cached>();
            if(HasDirectory(area)&&HasDirectory(records)) {
                foreach(FileInfo f in new DirectoryInfo(records).EnumerateFiles("*.json",SearchOption.TopDirectoryOnly)) {
                    string id=Path.GetFileNameWithoutExtension(f.Name);
                    if(!Hex.IsMatch(id)||(f.Attributes&FileAttributes.ReparsePoint)!=0){rejected++;continue;}
                    if(next.Count>=10000)throw new IOException("共享版本超过本测试版列表容量。");
                    Cached hit;
                    if(verifyAll||!cache.TryGetValue(id,out hit)||!hit.Matches(f)) {
                        try { hit=new Cached{Value=GetRecord(id),Length=f.Length,Modified=f.LastWriteTimeUtc.Ticks,Created=f.CreationTimeUtc.Ticks}; }
                        catch(FileNotFoundException){continue;}
                        catch(Exception ex) {
                            if(!(ex is InvalidDataException||ex is ArgumentException||ex is InvalidOperationException||ex is FormatException||ex is OverflowException))throw;
                            rejected++;continue;
                        }
                    }
                    next.Add(id,hit);
                    rows.Add(new Row{id=id,record=hit.Value});
                }
            }
            // Descriptor names are content hashes. Retain the derived graph
            // for unchanged polls, never across a repaired or missing record.
            if(cache.Count!=next.Count||next.Keys.Any(id=>!cache.ContainsKey(id)))graphs.Clear();
            cache=next;
            return new Listing{rows=rows,rejected=rejected};
        }
        // Manifest publication follows all object writes. A manifest is the
        // immutable receipt for its contents, including after a client restart.
        // Walk local ancestry first, skipping commits never shared to this NAS.
        HashSet<string> JsonBaseline(GitVault.Project p,GitVault.Commit current,Record target) {
            var known=new HashSet<string>(StringComparer.Ordinal);
            var visited=new HashSet<string>();
            var keys=new HashSet<string>();
            var commits=p.commits.ToDictionary(x=>x.id);
            var pending=new Queue<GitVault.Commit>();
            pending.Enqueue(current);
            while(pending.Count>0){
                var node=pending.Dequeue();
                if(!visited.Add(node.id))continue;
                RequireHash(node.key);
                if(keys.Add(node.key)){
                    try{
                        var entries=Store.Json().Deserialize<List<Store.Entry>>(Read(manifests,node.key,MaxManifest));
                        CheckFiles(entries);
                        foreach(var e in entries)known.Add(e.h);
                        // A merge can reuse files from either of its parents.
                        if(node==current)return known;
                        continue;
                    }catch(FileNotFoundException){ /* local-only snapshot */ }
                }
                foreach(var parent in node.parents??new string[0]){
                    GitVault.Commit ancestor;
                    if(commits.TryGetValue(parent,out ancestor))pending.Enqueue(ancestor);
                }
            }
            if(known.Count==0){
                // Independent histories can share a project. Use a published
                // JSON snapshot only for deduplication, never to infer parents.
                var baseline=new NasStore(Root).List(false).rows.Select(x=>x.record)
                    .Where(x=>x.projectId==target.projectId)
                    .OrderByDescending(x=>x.branch==target.branch).ThenByDescending(x=>x.time,StringComparer.Ordinal).FirstOrDefault();
                if(baseline!=null){
                    try{foreach(var e in ReadManifest(baseline))known.Add(e.h);}
                    catch(FileNotFoundException){ /* no reusable JSON */ }
                }
            }
            return known;
        }
        public string Publish(Store store,GitVault git,string project,string version,string key,TransferProgress progress=null,bool verifyAll=false) {
            var state=Store.Json().Deserialize<GitVault.State>(store.Load());
            var p=state.projects.Single(x=>!x.demo&&x.id==project);
            var c=p.commits.Single(x=>x.id==version&&x.key==key);
            var files=git.Files(project,version,key);
            return PublishPrepared(store,p,c,state.git[p.id],files,progress,verifyAll);
        }
        internal string PublishPrepared(Store store,GitVault.Project p,GitVault.Commit c,Dictionary<string,string> ids,List<Store.Entry> files,TransferProgress progress=null,bool verifyAll=false) {
            var key=c.key;
            CheckFiles(files);
            var manifest=Program.Utf.GetBytes(store.Manifest(key));
            if(manifest.Length>MaxManifest)throw new InvalidDataException("此版本的清单过大。");
            var r=new Record {projectId=p.shareId??p.id,project=p.name,version=c.id,oid=ids[c.id],branch=p.branches.Single(x=>x.id==c.b).name,
                title=c.title,key=key,author=c.user,time=c.time,count=files.Count,bytes=files.Sum(e=>e.size)};
            // A reviewer of a clone controls its private main only. A clone
            // must never advance the source team's "主线" subscription.
            if(p.shareId!=null&&c.b=="main")r.branch="副本主线 · "+p.id.Substring(0,Math.Min(10,p.id.Length));
            var basis=p.commits.FirstOrDefault(x=>x.b=="main"&&x.id==c.@base);
            if(c.b!="main"&&basis!=null&&basis.key!=c.key)r.baseKey=basis.key;
            r.links=SharedGraph.Links(p,ids,c);
            Validate(r);
            TransferProgress.Status(progress,"连接 NAS 并核对共享位置");
            Connect();Make(area);Make(records);Make(manifests);
            var json=Store.Json();
            var fields=json.Deserialize<Dictionary<string,object>>(json.Serialize(r));
            if(r.baseKey==null)fields.Remove("baseKey");
            if(r.links==null)fields.Remove("links");
            var data=Program.Utf.GetBytes(json.Serialize(fields));
            // Keep the exact same descriptor on retries from older clients,
            // both before and after baseKey was introduced.
            foreach(string field in new[]{"links","baseKey"}) {
                if(!fields.Remove(field))continue;
                var legacy=Program.Utf.GetBytes(json.Serialize(fields));
                if(File.Exists(Path.Combine(records,Program.Hash(legacy)+".json"))){data=legacy;break;}
            }
            if(data.Length>MaxRecord)throw new InvalidDataException("版本信息过长，请缩短说明后重试。");
            var id=Program.Hash(data);
            var unique=files.GroupBy(x=>x.h).Select(g=>g.First()).ToList();
            TransferProgress.Status(progress,verifyAll?"准备完整校验":"比对 NAS 版本 JSON 清单");
            var known=verifyAll?new HashSet<string>():JsonBaseline(p,c,r);
            var delta=unique.Where(f=>!known.Contains(f.h)).ToList();
            var folders=new HashSet<string>();
            long sent=0;
            int written=0;
            if(delta.Count>0)Make(objects);
            var batch=new TransferProgress.Batch(progress,verifyAll?"完整校验 NAS 文件":"上传 JSON 清单中的新增与修改",delta);
            foreach(var f in delta){
                batch.Start(f);
                var folder=Path.Combine(objects,f.h.Substring(0,2));
                if(folders.Add(folder))Make(folder);
                var source=store.ObjectPath(f.h);
                if(WriteOnce(folder,f.h,"",f.size,()=>{Guard(source,false);return File.OpenRead(source);},batch)){
                    sent+=f.size;written++;
                }
            }
            batch.Finish();
            if(progress!=null)progress.Report(new TransferProgress.Update{stage="文件增量完成",unit="nasDelta",total=sent,count=written,index=unique.Count-written,done=sent,complete=true});
            TransferProgress.Status(progress,"发布并核对 NAS 版本记录");
            WriteOnce(manifests,key,".json",manifest.Length,()=>new MemoryStream(manifest,false));
            WriteOnce(records,id,".json",data.Length,()=>new MemoryStream(data,false));
            GetRecord(id);
            return id;
        }
        public Record Describe(string id) {
            Connect();Guard(area,true);
            return GetRecord(id);
        }
        internal List<Store.Entry> ReadManifest(Record r) {
            Connect();Guard(area,true);
            var entries=Store.Json().Deserialize<List<Store.Entry>>(Read(manifests,r.key,MaxManifest));
            CheckFiles(entries);
            if(entries.Count!=r.count||entries.Sum(e=>e.size)!=r.bytes)throw new InvalidDataException("共享清单中的文件数或大小与版本不一致。");
            return entries;
        }
        internal string ObjectFile(Store.Entry e) {
            RequireHash(e.h);
            Guard(area,true);Guard(objects,true);
            var dir=Path.Combine(objects,e.h.Substring(0,2));
            Guard(dir,true);
            var obj=Path.Combine(dir,e.h);Guard(obj,false);
            return obj;
        }
        public string Take(Store store,string id,string target,TransferProgress progress=null) {
            var r=Describe(id);
            var entries=ReadManifest(r);
            return store.Restore(r.key,target,entries,ObjectFile,progress:progress);
        }
    }
}
