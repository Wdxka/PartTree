using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace PartTree {
    // Collaboration metadata is separate from CAD objects and Git refs. Each
    // project has one small optimistic-concurrency snapshot on the NAS. A
    // file lock serializes writers, while revision prevents stale clients
    // from silently replacing another engineer's task or review state.
    internal sealed class NasCollab {
        public sealed class Snapshot {
            public int schema=1;
            public string projectId,project,owner,updatedAt,updatedBy;
            public long revision;
            public string head;
            public string tasks="null",reviews="[]";
            public bool queued;
            public string error;
        }
        sealed class Pending {
            public string root,projectId,project,owner,updatedBy,head,tasks,reviews;
            public long baseRevision;
        }
        readonly string home,cacheDir,pendingDir;
        NasStore nas;
        const int MaxState=4*1024*1024;
        static readonly Regex Id=new Regex(@"\A[a-zA-Z0-9_-]{1,80}\z",RegexOptions.CultureInvariant);
        public NasCollab(string home,NasStore nas) {
            this.home=home;this.nas=nas;
            cacheDir=Path.Combine(home,"collab-cache");
            pendingDir=Path.Combine(home,"collab-outbox");
        }
        public void SetNas(NasStore value) { nas=value; }
        static void CheckId(string id) { if(String.IsNullOrEmpty(id)||!Id.IsMatch(id))throw new InvalidDataException("协作项目编号无效。"); }
        static void CheckDirectory(string path) {
            var info=new DirectoryInfo(path);
            if(!info.Exists)throw new DirectoryNotFoundException("共享目录当前不可用，已保留本机记录。");
            if((info.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("协作目录不能是链接目录。");
        }
        static void Ensure(string path) { Directory.CreateDirectory(path);CheckDirectory(path); }
        string ProjectDir(string project,bool write=true) {
            CheckId(project);
            if(nas==null||String.IsNullOrWhiteSpace(nas.Root))throw new IOException("请先设置 NAS 地址，才能同步任务和审核。");
            // Polling must not create folders, especially if a mapped drive
            // or removable share has disappeared since the previous read.
            var root=nas.Root;
            CheckDirectory(root);
            foreach(var part in new[]{"PartTree-v1","collaboration",project}) {
                root=Path.Combine(root,part);
                if(write)Ensure(root);
                else if(Directory.Exists(root))CheckDirectory(root);
                else return null;
            }
            return root;
        }
        static string ReadFile(string path) {
            if(!File.Exists(path))return null;
            var info=new FileInfo(path);
            if(info.Length<=0||info.Length>MaxState)throw new InvalidDataException("协作状态文件过大。");
            return File.ReadAllText(path,Program.Utf);
        }
        Snapshot ReadCore(string project,string root) {
            var path=Path.Combine(root,"state.json");
            var data=ReadFile(path);
            if(String.IsNullOrEmpty(data))return new Snapshot{projectId=project};
            var state=Store.Json().Deserialize<Snapshot>(data);
            if(state==null||state.schema!=1||state.projectId!=project||state.revision<1||String.IsNullOrWhiteSpace(state.updatedBy))
                throw new InvalidDataException("NAS 协作状态格式无效。");
            if((state.tasks??"").Length>MaxState||(state.reviews??"").Length>MaxState)throw new InvalidDataException("协作任务或审核数据过大。");
            return state;
        }
        string CachePath(string project) { CheckId(project);Ensure(cacheDir);return Path.Combine(cacheDir,project+".json"); }
        string PendingPath(string project) { CheckId(project);Ensure(pendingDir);return Path.Combine(pendingDir,project+".json"); }
        public Snapshot Read(string project) {
            try {
                var root=ProjectDir(project,false);
                if(root==null)return new Snapshot{projectId=project};
                var state=ReadCore(project,root);
                if(state.revision>0)Store.Atomic(CachePath(project),Store.Json().Serialize(state));
                return state;
            } catch {
                var cached=ReadFile(CachePath(project));
                if(String.IsNullOrEmpty(cached))throw;
                var state=Store.Json().Deserialize<Snapshot>(cached);
                state.queued=true;state.error="当前无法读取 NAS，显示最近一次成功同步。";
                return state;
            }
        }
        static void WriteAtomic(string path,string data) {
            var dir=Path.GetDirectoryName(path);Ensure(dir);
            Store.Atomic(path,data);
        }
        // CreateDirectory succeeds for a directory owned by a competing
        // client too. CreateNew + an exclusive handle lets the file server
        // arbitrate writers and release the claim when this handle closes.
        static FileStream Claim(string path) {
            for(int i=0;i<50;i++) {
                try { return new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose); }
                catch(IOException ex) {
                    int code=ex.HResult&0xffff;
                    if(code!=80&&code!=183&&code!=32)throw;
                } catch(UnauthorizedAccessException) {
                    if(!File.Exists(path)&&!Directory.Exists(path))throw;
                }
                Thread.Sleep(60);
            }
            throw new IOException("其他成员正在更新协作状态，请稍后刷新。");
        }
        Snapshot Write(string project,string name,string owner,string user,string head,string tasks,string reviews,long baseRevision,string root) {
            using(Claim(Path.Combine(root,".lock"))) {
                var old=ReadCore(project,root);
                if(old.revision!=baseRevision)throw new IOException("NAS 协作状态已被其他成员更新，请先刷新后再提交。当前修订号 "+old.revision+"。");
                if(String.IsNullOrWhiteSpace(user)||user.Length>80)throw new IOException("协作操作人无效。");
                if((tasks??"").Length>MaxState||(reviews??"").Length>MaxState)throw new IOException("任务或审核数据过大。");
                var next=new Snapshot{schema=1,projectId=project,project=name??project,owner=owner??"",updatedBy=user,updatedAt=DateTime.UtcNow.ToString("o"),revision=old.revision+1,head=head??"",tasks=tasks??"null",reviews=reviews??"[]"};
                WriteAtomic(Path.Combine(root,"state.json"),Store.Json().Serialize(next));
                WriteAtomic(CachePath(project),Store.Json().Serialize(next));
                return next;
            }
        }
        public Snapshot Save(string project,string name,string owner,string user,string head,string tasks,string reviews,long baseRevision) {
            CheckId(project);
            try {
                var next=Write(project,name,owner,user,head,tasks,reviews,baseRevision,ProjectDir(project));
                next.queued=false;return next;
            } catch(Exception ex) {
                var pending=new Pending{root=nas==null?"":nas.Root,projectId=project,project=name,owner=owner,updatedBy=user,head=head,tasks=tasks,reviews=reviews,baseRevision=baseRevision};
                WriteAtomic(PendingPath(project),Store.Json().Serialize(pending));
                return new Snapshot{schema=1,projectId=project,project=name,owner=owner,updatedBy=user,revision=baseRevision,tasks=tasks,reviews=reviews,queued=true,error=ex.Message};
            }
        }
        public object Flush(string project) {
            var path=PendingPath(project);if(!File.Exists(path))return new { sent=false,queued=false };
            var pending=Store.Json().Deserialize<Pending>(ReadFile(path));
            if(pending==null||pending.projectId!=project)throw new InvalidDataException("待同步协作记录无效。");
            if(nas==null||!String.Equals(pending.root??"",nas.Root??"",StringComparison.OrdinalIgnoreCase))
                return new { sent=false,queued=true,paused=true };
            try {
                var next=Write(project,pending.project,pending.owner,pending.updatedBy,pending.head,pending.tasks,pending.reviews,pending.baseRevision,ProjectDir(project));
                File.Delete(path);return new { sent=true,queued=false,revision=next.revision };
            } catch(Exception ex) { return new { sent=false,queued=true,error=ex.Message }; }
        }
    }
}
