using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PartTree {
    // One isolated copy at a time per signed-in desktop. Only the parent window
    // can select a source. A child process never opens the vault or the original.
    sealed class PreviewService : IDisposable {
        readonly Store store;
        readonly GitVault vault;
        readonly string root;
        readonly object gate=new object();
        Session current;
        Task cleanup=Task.FromResult(0);
        bool closed;

        internal PreviewService(string home,Store store,GitVault vault) {
            this.store=store;this.vault=vault;root=Path.Combine(home,"sw-preview-tmp");
        }
        internal sealed class Source {
            public string path,name,hash,version,project;
            public long size;
        }
        sealed class Settings {
            public string current {get;set;}
            public string[] removedProjects {get;set;}
            public bool? swPreview {get;set;}
        }
        internal static void Authorize(string state,string project) {
            if(String.IsNullOrWhiteSpace(state))throw new IOException("请先完成登录并打开工作区。");
            var cfg=Store.Json().Deserialize<Settings>(state);
            if(cfg==null||cfg.swPreview==false)throw new IOException("请先在「扩展模块」启用 SW 模型预览。");
            if(!String.IsNullOrEmpty(project)&&(cfg.current!=project||
               (cfg.removedProjects??new string[0]).Contains(project)))
                throw new IOException("当前项目已变化，请重新选择文件。");
        }
        internal static void CheckName(string name) {
            if(String.IsNullOrWhiteSpace(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name!=Path.GetFileName(name)||
               !Store.SwDocument(name)||name.Any(Char.IsControl))throw new IOException("请选择有效的 SW 零件、装配体或工程图。");
        }
        internal Source Snapshot(string project,string version,string key,string relative,string hash) {
            if(String.IsNullOrEmpty(project))throw new IOException("未选择版本。");
            Authorize(store.Load(),project);
            var item=vault.Files(project,version,key).SingleOrDefault(x=>String.Equals(x.p,relative,StringComparison.Ordinal));
            if(item==null||item.h!=hash)throw new IOException("文件不在所选版本内，请刷新后重试。");
            string name=Path.GetFileName(item.p);
            CheckName(name);
            return new Source{path=store.ObjectPath(item.h),hash=item.h,size=item.size,name=name,version=version,project=project};
        }
        internal Source Local(string path) {
            Authorize(store.Load(),null);
            string name=Path.GetFileName(path);
            CheckName(name);
            if(path.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network)
                throw new IOException("请先将文件复制到本机，或预览已保存的项目版本。");
            for(var dir=new DirectoryInfo(Path.GetDirectoryName(path));dir!=null;dir=dir.Parent)
                if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("请直接选择本机文件，不能通过链接目录预览。");
            long length;
            CadStamp.Read(path,false,out length);
            return new Source{path=path,name=name,version="本机文件",size=length};
        }
        static void EnsureFolder(string dir) {
            if((Directory.CreateDirectory(dir).Attributes&FileAttributes.ReparsePoint)!=0)
                throw new IOException("临时预览目录不可用。");
        }
        // Keep the CAD extension so the registered thumbnail provider can read it.
        // The GUID and the fixed leaf prevent project paths from becoming output paths.
        internal static string Stage(string root,string ticket,Source source,CancellationToken cancel) {
            cancel.ThrowIfCancellationRequested();
            CheckName(source.name);
            Guid guid;
            if(!Guid.TryParseExact(ticket,"N",out guid))throw new InvalidDataException();
            if(source.size<=0)throw new IOException("文件为空，无法预览。");
            EnsureFolder(root);
            var dir=Path.Combine(root,ticket);
            if(Directory.Exists(dir))throw new IOException("预览目录已存在。");
            EnsureFolder(dir);
            var copy=Path.Combine(dir,"model"+Path.GetExtension(source.name).ToLowerInvariant());
            bool own=false;
            try {
                long length;
                string before=CadStamp.Read(source.path,false,out length);
                if(length!=source.size)throw new IOException("文件大小与记录不符，请核对所选版本。");
                using(var input=new FileStream(source.path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,131072,FileOptions.SequentialScan))
                using(var output=new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    own=true;
                    using(var sha=source.hash==null?null:SHA256.Create()) {
                        var buf=new byte[131072];int n;
                        while((n=input.Read(buf,0,buf.Length))>0) {
                            cancel.ThrowIfCancellationRequested();
                            if(output.Position+n>source.size)throw new IOException("文件正在变化，请稍后重试。");
                            if(sha!=null)sha.TransformBlock(buf,0,n,null,0);
                            output.Write(buf,0,n);
                        }
                        if(output.Position!=source.size||before!=CadStamp.Read(source.path,false,out length))
                            throw new IOException("文件正在变化，请保存后再试。");
                        if(sha!=null) {
                            sha.TransformFinalBlock(new byte[0],0,0);
                            if(BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant()!=source.hash)
                                throw new IOException("版本对象校验失败，已停止预览。");
                        }
                    }
                }
                cancel.ThrowIfCancellationRequested();
                File.SetAttributes(copy,FileAttributes.ReadOnly);
                return copy;
            } catch {
                if(own)RemoveCopy(copy);
                else try{Directory.Delete(dir);}catch{}
                throw;
            }
        }
        internal static void RemoveCopy(string file) {
            if(String.IsNullOrEmpty(file))return;
            var dir=Path.GetDirectoryName(file);
            try {
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
                if(File.Exists(file)){
                    if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return;
                    File.SetAttributes(file,FileAttributes.Normal);
                    File.Delete(file);
                }
                Directory.Delete(dir,false);
            } catch(IOException){} catch(UnauthorizedAccessException){}
        }
        internal static bool Installed {
            get {try{return Type.GetTypeFromProgID("EModelView.EModelViewControl",false)!=null;}catch{return false;}}
        }
        sealed class Session {
            internal readonly string id=Guid.NewGuid().ToString("N");
            internal CancellationTokenSource cancel=new CancellationTokenSource();
            internal string file;
            internal Source source;
            internal Process worker;
            internal Task<object> operation;
        }
        static void Stop(Process process) {
            if(process==null)return;
            try {
                if(process.WaitForExit(180))return;
                if(process.CloseMainWindow()&&process.WaitForExit(1600))return;
                if(!process.HasExited)process.Kill();
                process.WaitForExit(2000);
            } catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
            finally {process.Dispose();}
        }
        // The active operation owns its process and streams until completion.
        // Revoke the ticket immediately. Clean up on a background thread after
        // the copy/reader has returned, without racing its file or COM handle.
        void Release() {
            var old=current;
            if(old==null)return;
            current=null;
            old.cancel.Cancel();
            var finish=Task.Run(async()=>{
                try{await old.operation.ConfigureAwait(false);}catch(Exception){ /* Reported to the original caller. */ }
                Stop(old.worker);
                RemoveCopy(old.file);
                old.cancel.Dispose();
            });
            cleanup=cleanup.IsCompleted?finish:Task.WhenAll(cleanup,finish);
        }
        internal Task Clear() {
            lock(gate){Release();return cleanup;}
        }
        public void Dispose() {
            Task finish;
            lock(gate){closed=true;Release();finish=cleanup;}
            // On exit there is no message loop left to run an async continuation.
            finish.Wait(4200);
        }
        void Require(Session s) {
            if(closed||current!=s||s==null||s.cancel.IsCancellationRequested)throw new OperationCanceledException("预览已关闭。");
        }
        async Task<PreviewWorker.Result> Launch(Session session,string mode) {
            var args=new PreviewWorker.Request {file=session.file,name=session.source.name,version=session.source.version,
                parent=Process.GetCurrentProcess().Id,mode=mode,offscreen=Program.Testing};
            var start=new ProcessStartInfo(Application.ExecutablePath,"--sw-preview-worker"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
                WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory
            };
            Process proc=null;
            bool keep=false;
            try {
                lock(gate)Require(session);
                proc=Process.Start(start);
                proc.StandardInput.WriteLine(PreviewWorker.Encode(args));proc.StandardInput.Close();
                var read=proc.StandardOutput.ReadLineAsync();
                var timeout=Task.Delay(mode=="image"?12000:30000,session.cancel.Token);
                if(await Task.WhenAny(read,timeout).ConfigureAwait(false)!=read) {
                    session.cancel.Token.ThrowIfCancellationRequested();
                    throw new IOException(mode=="image"?"读取预览图超时。":"eDrawings 加载超时，请检查安装及文件版本。");
                }
                var line=await read;
                if(String.IsNullOrEmpty(line))throw new IOException("预览进程提前结束，原文件未改动。");
                var result=PreviewWorker.Decode<PreviewWorker.Result>(line);
                if(result==null||!String.IsNullOrWhiteSpace(result.error))
                    throw new IOException(result==null?"未获得预览结果。":result.error);
                lock(gate){
                    Require(session);
                    keep=mode=="view";
                    if(keep)session.worker=proc;
                }
                return result;
            } finally {
                if(!keep)Stop(proc);
            }
        }
        internal Task<object> Prepare(Func<Source> source) {
            lock(gate){
                if(closed)throw new IOException("请重新登录。");
                Release();
                var next=current=new Session();
                return next.operation=Task.Run<object>(async()=>{
                    try {
                        next.cancel.Token.ThrowIfCancellationRequested();
                        next.source=source();
                        if(next.source.size<32)throw new IOException("文件过小，无法读取 SW 预览数据。");
                        next.file=Stage(root,next.id,next.source,next.cancel.Token);
                        string png="",notice="";
                        try{png=(await Launch(next,"image").ConfigureAwait(false)).png;}
                        catch(IOException ex){notice=ex.Message;}
                        lock(gate)Require(next);
                        return new {ticket=next.id,name=next.source.name,size=next.source.size,png,notice,interactive=Installed};
                    } catch {
                        lock(gate){if(current==next)Release();}
                        throw;
                    }
                });
            }
        }
        internal Task<object> View(string ticket,bool probe) {
            lock(gate) {
                var s=current;
                if(s==null||s.id!=ticket||!s.operation.IsCompleted)throw new IOException("预览内容已切换，请重新选择文件。");
                if(s.worker!=null){
                    if(!s.worker.HasExited)throw new IOException("该文件的交互预览已打开，可在任务栏切换。");
                    s.worker.Dispose();s.worker=null;
                }
                return s.operation=Task.Run<object>(async()=>{
                    Authorize(store.Load(),s.source.project);
                    if(!Installed)throw new IOException("未检测到 eDrawings，请安装 64 位 eDrawings 2024 或兼容版本。");
                    return await Launch(s,probe?"check":"view").ConfigureAwait(false);
                });
            }
        }
    }
}
