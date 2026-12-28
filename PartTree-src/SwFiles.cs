using System;
using System.IO;
using System.Linq;

namespace PartTree {
    // Derive the write boundary from the native vault, never from a path in a
    // WebView message. Tokens are only valid in the currently signed-in vault.
    sealed class SwScope {
        public class Index { public string current {get;set;} public Project[] projects {get;set;} public string[] removedProjects {get;set;} }
        public class Project { public string id {get;set;} public string work {get;set;} public bool demo {get;set;} public bool auto {get;set;} public Branch[] branches {get;set;} }
        public class Branch { public string id {get;set;} public string token {get;set;} }
        public string project,branch,token;
        internal bool automatic;
        public static SwScope Read(string json) {
            if(String.IsNullOrEmpty(json))return null;
            var index=Store.Json().Deserialize<Index>(json);
            if(index.removedProjects!=null&&index.removedProjects.Contains(index.current))return null;
            var p=index.projects.SingleOrDefault(x=>x.id==index.current&&!x.demo);
            if(p==null||String.IsNullOrEmpty(p.work)||p.work=="main")return null;
            var b=p.branches.SingleOrDefault(x=>x.id==p.work);
            if(b==null||String.IsNullOrEmpty(b.token))return null;
            return new SwScope { project=p.id,branch=b.id,token=b.token,automatic=p.auto };
        }
        public bool Same(SwScope other) {
            return other!=null && project==other.project && branch==other.branch && token==other.token;
        }
    }
    // An attribute handle does not lock the model against manual Ctrl+S.
    // Check file identity AND change time, including replace-by-rename saves.
    sealed class SwFile {
        internal string path,relative;
        internal long size;
        string stamp;
        static readonly string[] Extensions={"",".SLDPRT",".SLDASM",".SLDDRW"};
        public static SwFile Inspect(Store store,SwScope scope,string path,int type) {
            if(scope==null)throw new IOException("请切换到已导入项目的本地工作分支。");
            string dir=store.Folder(scope.token)+"\\";
            if(String.IsNullOrEmpty(path) || !path.StartsWith(dir,StringComparison.OrdinalIgnoreCase)
                || !String.Equals(path,Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase) || path.IndexOf(':',2)>=0)
                throw new IOException("当前文档不在本项目的工作分支中。");
            string name=Path.GetFileName(path);
            if(type<1 || type>3 || !String.Equals(Extensions[type],Path.GetExtension(name),StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("~") || name.StartsWith("."))
                throw new IOException("临时文件或文档格式与扩展名不一致。");
            if(new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)
                throw new IOException("自动保存只支持本机固定磁盘。");
            store.LocalFolder(Path.GetDirectoryName(path));
            long length;
            var signature=CadStamp.Read(path,true,out length);
            if(length<=0)throw new IOException("文件为空或正在写入。");
            return new SwFile {path=path,relative=path.Substring(dir.Length),size=length,stamp=signature};
        }
        public bool Same(SwFile other) {
            return other!=null && String.Equals(path,other.path,StringComparison.OrdinalIgnoreCase) && stamp==other.stamp;
        }
        public void Verify(Store store,SwScope scope,int type) {
            if(!Same(Inspect(store,scope,path,type)))
                throw new IOException("磁盘上的文件已改变，可能已手动保存或被替换。请核对后重新启用。");
        }
        static void EnsureDirectory(string path) {
            Directory.CreateDirectory(path);
            for(var d=new DirectoryInfo(path);d!=null;d=d.Parent)
                if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("恢复目录不可用或为链接，已停止写入。");
        }
        public static string BackupRoot(string home) { return Path.Combine(home,"sw-recovery"); }
        public string BackupFolder(string home) {
            string name=Path.GetFileName(path);
            string prefix=name.Length<=32?name:Path.GetExtension(name).TrimStart('.');
            return Path.Combine(BackupRoot(home),prefix+" - "+Program.Hash(Program.Utf.GetBytes(path.ToUpperInvariant())).Substring(0,16));
        }
        public string BackupPath(string home) { return Path.Combine(BackupFolder(home),Path.GetFileName(path)); }
        // Keep one previous on-disk version per file. Only copy this one file
        // after SW reports it dirty. Do not compete for an exclusive CAD lock.
        internal sealed class Pending : IDisposable {
            internal string source,target;
            internal long size;
            public void Publish() {
                if(File.Exists(target)) {
                    if((File.GetAttributes(target)&CadStamp.UnsafeAttributes)!=0)throw new IOException("已有恢复副本不可替换。");
                    File.Replace(source,target,null);
                } else File.Move(source,target);
                source=null;
                if(new FileInfo(target).Length!=size)throw new IOException("本机恢复副本不完整。");
            }
            public void Dispose() {if(source!=null&&File.Exists(source))File.Delete(source);}
        }
        internal Pending Stage(string home,Action check) {
            string folder=BackupFolder(home);
            EnsureDirectory(BackupRoot(home)); EnsureDirectory(folder);
            string dst=BackupPath(home),temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".partial");
            var pending=new Pending {source=temp,target=dst,size=size};
            try {
                using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,131072,FileOptions.SequentialScan))
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,FileOptions.SequentialScan)) {
                    var buffer=new byte[131072];int n;
                    while((n=input.Read(buffer,0,buffer.Length))!=0) {
                        check();output.Write(buffer,0,n);
                    }
                    output.Flush(true);
                    if(output.Length!=size||input.Length!=size)throw new IOException("留存副本时文件发生变化。");
                }
                check();
                return pending;
            } catch { pending.Dispose();throw; }
        }
    }
}
