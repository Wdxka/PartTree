using System;
using System.IO;
using System.Threading.Tasks;

namespace PartTree {
    // The desktop UI owns this controller. Each worker receives a snapshot of
    // its inputs and returns plain data. Never pass an RCW across threads.
    sealed class SwProtection {
        internal sealed class Preview {
            internal string session;
            internal SwScope scope;
            internal SwFile file;
            internal long issued;
            public string ticket,revision,readAt,relative;
            public long bytes;
            public SwDocument document;
            public SwRecovery recovery;
        }
        internal sealed class Report {
            public Preview preview;
            public bool armed,warn;
            public string target,status,lastSaved,next;
            public int minutes;
        }
        sealed class Result {
            internal SwFile saved;
            internal string message;
            internal int seconds;
            internal Result(string text,int wait) { message=text;seconds=wait; }
        }
        readonly Store store;
        readonly string home;
        readonly Func<ISwSession> connect;
        readonly Func<long> clock;
        readonly Func<bool> idle;
        readonly SwWorker worker;
        Preview preview,bound;
        int generation,period;
        long due;
        string status="",lastSaved="";
        bool warn;
        internal SwProtection(Store store,string home,SwWorker worker,Func<ISwSession> connect,Func<long> clock,Func<bool> idle) {
            this.store=store;this.home=home;this.worker=worker;this.connect=connect;this.clock=clock;this.idle=idle;
        }
        public bool Armed { get {return bound!=null;} }
        public string BackupDirectory {
            get {
                var file=bound!=null?bound.file:preview==null?null:preview.file;
                return file!=null&&File.Exists(file.BackupPath(home))?file.BackupFolder(home):SwFile.BackupRoot(home);
            }
        }
        public Report State() {
            return new Report {preview=preview,armed=Armed,target=Armed?bound.file.relative:"",
                status=status,lastSaved=lastSaved,warn=warn,minutes=period,
                next=Armed?DateTime.Now.AddMilliseconds(Math.Max(0,due-clock())).ToString("HH:mm:ss"):""};
        }
        public void Stop(string reason,bool problem=false) {
            generation++;
            worker.Stop();
            bound=preview=null;period=0;due=0;
            warn=problem;
            status=reason+(worker.Writing?" SW 正在完成已提交的写入，请核对结果。":"");
        }
        public bool ContextChanged(SwScope next) {
            var context=bound??preview;
            if(context==null)return false;
            if(context.scope==null?next==null:context.scope.Same(next))return false;
            Stop("项目或工作分支已切换，请重新读取。");
            lastSaved="";
            return true;
        }
        Preview Read(ISwSession sw) {
            var result=new Preview {session=sw.Session,revision=sw.Revision,recovery=sw.Preferences(),
                issued=clock(),ticket=Guid.NewGuid().ToString("N"),readAt=DateTime.Now.ToString("HH:mm:ss"),
                scope=SwScope.Read(store.Load())};
            var doc=result.document=sw.Busy()?new SwDocument {reason="SW 正在执行命令或显示对话框，请稍后读取。"}:sw.Current(null);
            if(String.IsNullOrEmpty(doc.reason)) {
                try {
                    var file=SwFile.Inspect(store,result.scope,doc.path,doc.type);
                    if(!sw.CurrentFormat(file.path))doc.reason="磁盘文件不是已确认的 SW 2024 格式。请检查版本，避免自动升级旧图。";
                    else {result.file=file;result.relative=file.relative;result.bytes=file.size;}
                } catch(IOException ex) {doc.reason=ex.Message;}
            }
            return result;
        }
        public async Task<Report> Refresh() {
            int current=generation;
            try {
                var item=await worker.Run(gate=>{using(var sw=connect())return Read(sw);});
                if(current!=generation)return State();
                if(Armed && item.session!=bound.session)Stop("SW 已重新启动，自动保存已停止。",true);
                else if(!Armed) {warn=false;status="";}
                preview=item;
            } catch(Exception ex) { if(current==generation)Stop(ex.Message,true); }
            return State();
        }
        Preview Require(string ticket) {
            var p=preview;
            if(p==null||String.IsNullOrEmpty(p.ticket)||p.ticket!=ticket||clock()-p.issued>180000)
                throw new IOException("上次读取已过期，请重新读取 SW。");
            return p;
        }
        static void VerifySession(ISwSession sw,Preview p) {
            if(sw.Session!=p.session)throw new IOException("SW 已重启或切换实例，请重新读取。");
        }
        static void Apply(ISwSession sw,SwRecovery old,SwRecovery target) {
            if(old.mode!=target.mode)sw.SetMode(target.mode);
            if(old.interval!=target.interval||old.mode!=target.mode&&sw.Preferences().interval!=target.interval)
                sw.SetInterval(target.interval);
            if(old.enabled!=target.enabled)sw.SetEnabled(target.enabled);
            if(!target.Same(sw.Preferences()))throw new IOException("SW 回读的设置与选择不一致。");
        }
        public async Task<Report> Configure(string ticket,int minutes) {
            if(Armed)throw new IOException("请先停止当前文件的自动保存。");
            if(minutes<1||minutes>120)throw new IOException("恢复间隔需为 1 至 120 分钟。");
            var p=Require(ticket);
            int current=generation;
            preview=null;
            try {
                var next=await worker.Run(gate=>{
                    using(var sw=connect()) {
                        VerifySession(sw,p);
                        var original=sw.Preferences();
                        if(!original.Same(p.recovery))throw new IOException("恢复设置已被修改，请重新读取。");
                        if(sw.Busy())throw new IOException("SW 正在操作，请稍后重试。");
                        var target=original.Copy();
                        target.mode=2;target.interval=minutes;target.enabled=true;
                        if(!target.Same(original)) {
                            gate.EnterWrite();
                            try { Apply(sw,original,target); }
                            catch(Exception) {
                                try { Apply(sw,sw.Preferences(),original); }
                                catch(Exception) {throw new IOException("恢复设置写入结果不确定，请在 SW 的「备份/恢复」中核对。");}
                                throw new IOException("设置未生效，已回读并确认原设置。");
                            }
                        }
                        // Do not hold a successful global write open while
                        // inspecting the active model again.
                        return new Preview {session=sw.Session,revision=sw.Revision,recovery=target,
                            issued=clock(),ticket=Guid.NewGuid().ToString("N"),readAt=DateTime.Now.ToString("HH:mm:ss"),
                            scope=p.scope,document=new SwDocument{reason="设置已更新，请重新读取要保存的文档。"}};
                    }
                },12000);
                if(generation==current){preview=next;status="已核对 SW 自动恢复设置。";warn=false;}
            } catch(Exception ex) { if(generation==current)Stop(ex.Message,true); }
            return State();
        }
        public async Task<Report> Arm(string ticket,int minutes,bool allowAssembly) {
            if(Armed)throw new IOException("请先停止当前自动保存。");
            if(minutes!=3&&minutes!=5&&minutes!=10&&minutes!=15)throw new IOException("请选择自动保存间隔。");
            var p=Require(ticket);
            if(p.file==null || p.scope==null)throw new IOException("当前文件无法启用自动保存。");
            if(p.document.type==2&&!allowAssembly)throw new IOException("请确认装配体保存可能影响性能。");
            int current=generation;
            preview=null;
            try {
                var item=await worker.Run(gate=>{
                    using(var sw=connect()) {
                        VerifySession(sw,p);
                        VerifyFile(p);
                        if(sw.Busy())throw new IOException("请完成当前 SW 命令后再启用。");
                        var doc=sw.Current(null);
                        if(!String.Equals(doc.path,p.file.path,StringComparison.OrdinalIgnoreCase)||p.document.type!=doc.type||!String.IsNullOrEmpty(doc.reason))
                            throw new IOException("当前文档或编辑状态已改变，请重新读取后确认。");
                        VerifyFile(p);
                        return new Preview {file=p.file,relative=p.relative,bytes=p.bytes,scope=p.scope,session=sw.Session,
                            document=doc,revision=sw.Revision,recovery=p.recovery,readAt=DateTime.Now.ToString("HH:mm:ss")};
                    }
                });
                if(current==generation) {
                    preview=bound=item;period=minutes;due=clock()+minutes*60000;
                    status="已启用，等待到期和键鼠空闲。";lastSaved="";warn=false;
                }
            } catch(Exception ex) { if(generation==current)Stop(ex.Message,true); }
            return State();
        }
        void VerifyFile(Preview p) {
            if(!p.scope.Same(SwScope.Read(store.Load())))throw new IOException("工作分支已改变，已停止自动保存。");
            p.file.Verify(store,p.scope,p.document.type);
        }
        sealed class ResumedInput : Exception {}
        Result TrySave(Preview p,SwGate gate,int minutes) {
            Action check=()=>{gate.Check();if(!idle())throw new ResumedInput();};
            try {
                check();VerifyFile(p);
                using(var sw=connect()) {
                    VerifySession(sw,p);
                    if(sw.Busy())return new Result("SW 命令或对话框仍在使用，稍后再检查。",60);
                    var info=sw.Current(p.file.path);
                    if(!String.Equals(info.path,p.file.path,StringComparison.OrdinalIgnoreCase))
                        return new Result("指定文档当前未激活，不会保存其他窗口。",60);
                    if(!String.IsNullOrEmpty(info.reason))return new Result(info.reason,60);
                    if(!info.dirty)return new Result("文档没有待保存的修改。",minutes*60);
                    if(info.type!=p.document.type)throw new IOException("文档类型已变化，已停止写回。");
                    check();
                    // Check cancellation and resumed input during the copy.
                    int errors,warnings;
                    bool ok;
                    using(var backup=p.file.Stage(home,check)) {
                        check();
                        ok=sw.Save(p.file.path,()=>{
                            VerifyFile(p);check();
                            backup.Publish();
                            p.file.Verify(store,p.scope,p.document.type);
                            check();gate.EnterWrite();
                        },out errors,out warnings);
                    }
                    if(!ok||errors!=0)throw new IOException("SW 保存未确认，错误码 "+errors+"，警告码 "+warnings+"。请核对原件和本机副本。");
                    if(warnings!=0)throw new IOException("SW 返回保存警告 "+warnings+"。请检查重建、视图和引用，再重新启用。");
                    var after=SwFile.Inspect(store,p.scope,p.file.path,p.document.type);
                    if(p.file.Same(after))throw new IOException("磁盘文件未确认更新，请在 SW 手动核对。");
                    return new Result("已保存到工作目录，写回前的文件已留在本机。",minutes*60){saved=after};
                }
            } catch(ResumedInput) { return new Result("检测到键鼠操作，已延后。",15); }
            catch(SwDeferred ex) { return new Result(ex.Message,60); }
        }
        public async Task<bool> Tick() {
            if(!Armed||worker.Busy||clock()<due)return false;
            if(!idle()) {
                due=clock()+15000;
                string text="到达间隔，等待键鼠连续空闲 45 秒。";
                if(status==text)return false;
                status=text;return true;
            }
            var p=bound;
            int current=generation,minutes=period;
            try {
                var result=await worker.Run(gate=>TrySave(p,gate,minutes),30000);
                if(generation!=current)return false;
                due=clock()+result.seconds*1000;
                if(result.saved!=null) {
                    p.file=result.saved;p.bytes=result.saved.size;p.document.dirty=false;
                    lastSaved=DateTime.Now.ToString("HH:mm:ss");
                    if(preview!=null&&preview.file!=null&&String.Equals(preview.file.path,p.file.path,StringComparison.OrdinalIgnoreCase))preview=p;
                }
                status=result.message;warn=false;
            } catch(Exception ex) {
                if(generation!=current)return false;
                Stop(ex.Message,true);
            }
            return true;
        }
    }
}
