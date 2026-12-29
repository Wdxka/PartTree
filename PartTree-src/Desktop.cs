using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;

namespace PartTree {
    sealed partial class Desktop : Form {
        Store store;
        PreviewService preview;
        NasCollab collab;
        readonly CadMonitor cadMonitor=new CadMonitor();
        SwProtection protection;
        readonly SwWorker swWorker=new SwWorker();
        readonly System.Windows.Forms.Timer swTimer=new System.Windows.Forms.Timer { Interval=15000 };
        ToolStripItem stopSw;
        bool swChecking;
        long swTestClock;
        GitVault gitVault;
        NasStore nas;
        NasOutbox outbox;
        ProjectTrash trash;
        bool queueBusy,changingAddress,purging;
        int nasGeneration;
        int networkBusyGeneration = -1;
        bool networkBusy;
        string legacy,home,root;
        readonly GitHubSession account = new GitHubSession(Program.Home,Program.Testing);
        FeedbackStore feedback;
        bool authenticating, posting;
        LoginAttempt loginAttempt;
        bool exitAfterLogin;
        WebView2 web;
        NotifyIcon tray;
        bool exiting, minimize = true, working;
        int inflight;
        EventWaitHandle wake;
        RegisteredWaitHandle wait;
        readonly System.Windows.Forms.Timer localChanges = new System.Windows.Forms.Timer { Interval = 650 };
        readonly System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 30000 };
        readonly System.Windows.Forms.Timer watchdog = new System.Windows.Forms.Timer { Interval = 210000 };
        void TraceTest(string message) {
            if(Program.Testing) File.AppendAllText(Path.Combine(Program.Home,"trace.txt"),DateTime.Now.ToString("HH:mm:ss.fff")+" "+message+"\r\n",Program.Utf);
        }
        void OpenWorkspace() {
            // The first verified account inherits the pre-login vault in place.
            // Other accounts on the same Windows profile get separate local state.
            var binding=Path.Combine(Program.Home,"vault-owner.txt");
            var id=account.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if(account.UserId<=0)throw new IOException("请登录 GitHub。");
            if(!File.Exists(binding)) Store.Atomic(binding,id);
            bool primary=File.ReadAllText(binding,Program.Utf)==id;
            home=primary?Program.Home:Path.Combine(Program.Home,"accounts",id);
            root=Path.Combine(home,"vault");
            legacy=!primary?null:Program.Testing?Path.Combine(home,"legacy-vault"):Path.Combine(Path.GetDirectoryName(home),"v1","vault");
            bool cleaning=!TrashTransaction.Open(home,account.UserId);
            store = new Store(root);
            gitVault = new GitVault(root,store){GitHubUser=account.Login};
            preview=new PreviewService(home,store,gitVault);
            string share=NasSettings.Load(home);
            if(Program.Testing&&String.IsNullOrEmpty(share)){
                share=Path.Combine(home,"shared-test");
                Directory.CreateDirectory(share);
            }
            nas=new NasStore(share);
            OpenRemotes();
            collab=new NasCollab(home,nas);
            outbox=new NasOutbox(home,account.UserId,store);
            trash=new ProjectTrash(home,account.UserId,store,gitVault,outbox,cleaning);
            ++nasGeneration;
            feedback=new FeedbackStore(home,account.UserId);
            OpenProtection();
        }
        void OpenProtection() {
            Func<ISwSession> connect=()=>new SolidWorks2024();
            if(Program.Testing) {
                string sample=Path.Combine(Program.Home,@"fixture\零件\上壳.SLDPRT");
                var mock=new SwFixture(sample);
                mock.onSave=()=>{File.WriteAllText(sample,"modified part");mock.doc.dirty=false;};
                protection=new SwProtection(store,home,swWorker,mock.Connect,()=>swTestClock,()=>true);
            } else protection=new SwProtection(store,home,swWorker,connect,SwWorker.Milliseconds,SwWorker.Idle);
        }
        void SwChanged(bool notify=false) {
            bool enabled=protection!=null&&protection.Armed;
            if(stopSw!=null)stopSw.Enabled=enabled;
            swTimer.Enabled=enabled&&!Program.Testing&&!exiting;
            if(!notify||protection==null||exiting||IsDisposed||!IsHandleCreated||account.UserId<=0)return;
            var state=protection.State();
            if(web!=null&&web.CoreWebView2!=null)
                web.CoreWebView2.PostWebMessageAsJson(Store.Json().Serialize(new {swState=state}));
            if(state.warn && tray!=null){remoteTipProject=null;tray.ShowBalloonTip(5000,"SW 自动保存已停止",state.status,ToolTipIcon.Warning);}
        }
        async void OnSwTimer(object sender,EventArgs e) {
            var owner=protection;
            if(owner==null||!owner.Armed||working||swChecking||exiting||posting||inflight>remoteTransfers||authenticating||account.UserId<=0)return;
            swChecking=true;
            try {
                bool update=await owner.Tick();
                if(update&&owner==protection)SwChanged(true);
            } catch(Exception ex) {
                owner.Stop("自动保存已停止。"+ex.Message,true);swTimer.Stop();
            } finally {swChecking=false;}
        }
        async Task<object> SwCommand(string cmd,Dictionary<string,object> msg) {
            var service=protection;
            if(service==null)throw new IOException("请重新登录。");
            if(cmd=="swState")return service.State();
            if(cmd=="swStop") {
                service.Stop("已停止自动保存。");SwChanged();return service.State();
            }
            if(cmd=="swBackups") {
                string folder=service.BackupDirectory;
                if(!Directory.Exists(folder))throw new IOException("本账号还没有自动保存前的副本。");
                if(!Program.Testing)Process.Start("explorer.exe", "\""+folder+"\"");
                return true;
            }
            if(working||swChecking||swWorker.Busy||posting)throw new IOException("还有一项操作未完成，请稍后再试。");
            string ticket=Str(msg,"ticket");
            int minutes=Number(msg,"minutes",0);
            swChecking=true;
            try {
                if(Program.Testing&&cmd=="swAdvance") {
                    swTestClock+=5*60000;
                    if(await service.Tick())SwChanged(true);
                    return service.State();
                }
                if(cmd=="swRead")return await service.Refresh();
                if(Str(msg,"confirmed")!="yes")throw new IOException("请确认保存范围。");
                if(cmd=="swRecover")return await service.Configure(ticket,minutes);
                if(cmd=="swArm")return await service.Arm(ticket,minutes,Str(msg,"assembly")=="yes");
                throw new IOException("未知的 SW 请求。");
            } finally {swChecking=false;SwChanged();}
        }
        public Desktop() {
            Text = "PartTree "+FeedbackStore.Version+"  ·  机械版本管理    |    Git + NAS 测试版";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor = Color.FromArgb(244,246,250);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            float scale;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = Math.Max(1,g.DpiX/96f);
            MinimumSize = new Size(Math.Min(screen.Width,(int)(930*scale)), Math.Min(screen.Height,(int)(620*scale)));
            Size = new Size(Math.Min(screen.Width, (int)(1380*scale)),Math.Min(screen.Height,(int)(886*scale)));
            if (!Program.Testing && (Width >= screen.Width || Height >= screen.Height)) WindowState=FormWindowState.Maximized;
            var label = new Label { Text="PartTree     正在载入本地项目…", Dock=DockStyle.Fill, ForeColor=Color.FromArgb(40,63,92), TextAlign=ContentAlignment.MiddleCenter, Font=new Font("Microsoft YaHei UI",12) };
            Controls.Add(label);
            swTimer.Tick += OnSwTimer;
            Shown += async delegate { await Init(); };
            FormClosing += OnClose;
            FormClosed += delegate {
                StopRemotes();
                if(preview!=null)preview.Dispose();
                cadMonitor.Dispose();swWorker.Stop();swTimer.Dispose();
                localChanges.Dispose();poll.Dispose(); watchdog.Dispose();
                if (wait != null) wait.Unregister(null);
                if (wake != null) wake.Dispose();
                if (tray != null) { tray.Visible=false; tray.Dispose(); }
            };
        }
        void Restore() {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState=FormWindowState.Normal;
            Activate();
        }
        void ExitNow() {
            if(loginAttempt!=null) { exitAfterLogin=true; loginAttempt.Cancel();return; }
            if(swWorker.Writing){Restore();MessageBox.Show(this,"SW 写入尚未返回，请先检查 SW。","PartTree");return;}
            if (inflight > 0) { Restore(); MessageBox.Show(this,"正在保存或读取文件。请完成后再退出。","PartTree"); return; }
            exiting=true; Close();
        }
        void OnClose(object sender,FormClosingEventArgs e) {
            if (Program.Testing || exiting || e.CloseReason != CloseReason.UserClosing) return;
            if(loginAttempt!=null) { e.Cancel=true;ExitNow();return; }
            if (minimize && tray != null) {
                e.Cancel=true; Hide();
                if (!trayTip) { trayTip=true;remoteTipProject=null; tray.ShowBalloonTip(2500,"PartTree 仍在运行","双击托盘图标恢复窗口，右键可完全退出。",ToolTipIcon.Info); }
            } else if(inflight>0||swWorker.Writing) { e.Cancel=true; MessageBox.Show(this,"正在读取或写入文件，请稍后再关闭。","PartTree"); }
        }
        bool trayTip;
        void StartTray() {
            var menu = new ContextMenuStrip();
            menu.Items.Add("打开 PartTree",null,delegate { Restore(); });
            stopSw=menu.Items.Add("停止 SW 自动保存",null,delegate {
                if(protection!=null){protection.Stop("已从托盘停止自动保存。");SwChanged(true);}
            });
            stopSw.Enabled=false;
            menu.Items.Add("完全退出",null,delegate { ExitNow(); });
            tray = new NotifyIcon { Icon = Icon, ContextMenuStrip=menu, Text="PartTree "+FeedbackStore.Version+" · NAS 测试版", Visible=true };
            tray.DoubleClick += delegate { Restore(); };
            tray.BalloonTipClicked += delegate {
                Restore();
                var project=remoteTipProject;remoteTipProject=null;
                if(!String.IsNullOrEmpty(project)&&account.UserId>0&&web!=null&&web.CoreWebView2!=null)
                    web.CoreWebView2.PostWebMessageAsJson(Store.Json().Serialize(new {openRemote=project}));
            };
            wake = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\PartTree.Desktop.Show.V2");
            wait = ThreadPool.RegisterWaitForSingleObject(wake,delegate(object state,bool timed) { if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)Restore); },null,Timeout.Infinite,false);
        }
        async Task Init() {
            try {
                CoreWebView2Environment.SetLoaderDllFolderPath(Program.Runtime);
                if (Program.Testing) {
                    watchdog.Tick += delegate { Fail(new Exception("窗口测试超时。")); };
                    watchdog.Start();
                }
                var env = await CoreWebView2Environment.CreateAsync(null,Path.Combine(Program.Home,"view"));
                web = new WebView2 { Dock=DockStyle.Fill, DefaultBackgroundColor=BackColor };
                Controls.Add(web); web.BringToFront();
                await web.EnsureCoreWebView2Async(env);
                var c=web.CoreWebView2;
                c.Settings.AreDevToolsEnabled=false;
                c.Settings.AreDefaultContextMenusEnabled=false;
                c.Settings.IsStatusBarEnabled=false;
                c.Settings.IsZoomControlEnabled=true;
                c.Settings.AreHostObjectsAllowed=false;
                c.Settings.IsWebMessageEnabled=true;
                c.Settings.AreBrowserAcceleratorKeysEnabled=false;
                c.NewWindowRequested += (s,e) => e.Handled=true;
                c.PermissionRequested += (s,e) => e.State=CoreWebView2PermissionState.Deny;
                bool firstPage=true;
                c.NavigationStarting += (s,e) => {
                    TraceTest("navigation " + e.Uri.Substring(0,Math.Min(64,e.Uri.Length)));
                    if(!firstPage || !(e.Uri=="about:blank" || e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase))) e.Cancel=true;
                    firstPage=false;
                };
                if (Program.Testing) {
                    c.NavigationCompleted += async (s,e) => {
                        TraceTest("navigation completed " + e.IsSuccess + " " + e.WebErrorStatus);
                        TraceTest(await c.ExecuteScriptAsync("JSON.stringify([location.href.slice(0,60),document.readyState,typeof ready,document.body?.innerText.slice(0,300)])"));
                    };
                }
                c.WebMessageReceived += Message;
                c.ProcessFailed += (s,e) => {
                    TraceTest("process failed kind=" + e.ProcessFailedKind + " exit=" + e.ExitCode + " description=" + e.ProcessDescription);
                    if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited || e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited)
                        Fail(new Exception("界面进程已结束，请重启 PartTree。 (" + e.ProcessFailedKind + ", exit=" + e.ExitCode + ")"));
                };
                if (!Program.Testing) StartTray();
                poll.Tick += delegate { if(!working && !exiting && !swChecking && !swWorker.Writing) c.PostWebMessageAsJson("{\"tick\":true}"); };
                localChanges.Tick += delegate {
                    if(!working&&!exiting&&!swChecking&&!swWorker.Writing&&cadMonitor.Ready)
                        c.PostWebMessageAsJson("{\"localChanges\":true}");
                };
                localChanges.Start();
                var html = Program.Text("index.html")
                    .Replace("__APP_VERSION__",FeedbackStore.Version)
                    .Replace("/*styles*/",Program.Text("ui.css"))
                    .Replace("/*preview*/",Program.Text("sw-preview.bridge.js"))
                    .Replace("/*app*/",Program.Text("community.js")+"\n"+Program.Text("transfers.js")+"\n"+Program.Text("app.js")+"\n"+Program.Text("projects.js")+"\n"+Program.Text("remotes.js")+"\n"+Program.Text("nas.js")+"\n"+Program.Text("engineering.js")+"\n"+Program.Text("solidworks.js"))
                    .Replace("/*testing*/",Program.Testing ? Program.Text("checks.js") : "")
                    .Replace("__WORKFLOW__",Convert.ToBase64String(Program.Resource("Workflow.svg")))
                    .Replace("__TASKS__",Convert.ToBase64String(Program.Resource("Tasks.html")))
                    .Replace("__DEMO__",Convert.ToBase64String(Program.Resource("Demo.html")));
                c.NavigateToString(html);
            } catch(Exception ex) { Fail(ex); }
        }
        void Fail(Exception ex) { exiting=true; Program.Fatal(ex); Close(); }
        bool pickerOpen;
        readonly Dictionary<ExplorerPicker.Purpose,string> locations=new Dictionary<ExplorerPicker.Purpose,string>();
        async Task<string> Pick(ExplorerPicker.Purpose purpose,string hint=null) {
            if(pickerOpen)throw new IOException("请先完成当前文件选择。");
            pickerOpen=true;
            try {
                string last;
                if(String.IsNullOrWhiteSpace(hint)&&locations.TryGetValue(purpose,out last))hint=last;
                var path=await ExplorerPicker.Pick(this,purpose,hint);
                if(path!=null)locations[purpose]=purpose==ExplorerPicker.Purpose.Cad?Path.GetDirectoryName(path):path;
                return path;
            } finally {pickerOpen=false;}
        }
        async Task<object> Disk(Func<object> action) {
            if(swChecking||swWorker.Writing)throw new IOException("正在核对 SW 操作，请稍后重试。");
            if (working) throw new IOException("另一项文件操作尚未结束，请稍后重试。");
            working=true;
            try { return await Task.Run(action); }
            finally { working=false; }
        }
        async Task<object> Network(Func<object> action,bool listing=false) {
            int generation=nasGeneration;
            if(networkBusy && networkBusyGeneration==generation)throw new IOException("上次 NAS 操作仍在后台等待响应，请稍后重试。");
            networkBusy=true;
            networkBusyGeneration=generation;
            var job=Task.Run(action);
            if(listing && await Task.WhenAny(job,Task.Delay(12000))!=job) {
                FinishList(job,generation);
                throw new IOException("NAS 读取超时，后台仍在等待响应。请检查局域网和共享权限。");
            }
            try{return await job;}
            finally { if(networkBusyGeneration==generation) networkBusy=false; }
        }
        async void FinishList(Task<object> job,int generation) {
            try{await job;}catch(Exception){ /* A timed-out read never modifies the local project. */ }
            finally { if(networkBusyGeneration==generation) networkBusy=false; }
        }
        static string Str(Dictionary<string,object> obj,string key) { object v; return obj.TryGetValue(key,out v) ? Convert.ToString(v) : ""; }
        static int Number(Dictionary<string,object> obj,string key,int fallback) {
            object value; if(!obj.TryGetValue(key,out value)||value==null)return fallback;
            try{return Convert.ToInt32(value);}catch{return fallback;}
        }
        void CheckNasGeneration(Dictionary<string,object> msg) {
            int expected=Number(msg,"generation",nasGeneration);
            if(expected!=nasGeneration)throw new IOException("NAS 地址已变更，请重新操作。");
        }
        void LoginProgress(string stage,int seconds) {
            var current=loginAttempt;
            if(current==null||!IsHandleCreated||IsDisposed)return;
            BeginInvoke((Action)delegate {
                if(loginAttempt==current&&!exiting&&!IsDisposed && web.CoreWebView2!=null)
                    web.CoreWebView2.PostWebMessageAsJson(Store.Json().Serialize(new { authStage=stage,seconds }));
            });
        }
        async Task<object> Authenticate(string cmd,string login,bool browser) {
            if(authenticating||working||posting||inflight>1||swWorker.Writing)
                throw new IOException("正在处理其他操作，请稍后重试。");
            if(cmd!="signOut"&&store!=null&&account.UserId>0)
                throw new IOException("切换账号前请先退出当前账号。");
            cadMonitor.Dispose();
            StopRemotes();locations.Clear();
            if(preview!=null){preview.Dispose();preview=null;}
            if(protection!=null){protection.Stop("");protection=null;SwChanged();}
            authenticating=true;
            if(cmd!="signOut")loginAttempt=new LoginAttempt(LoginProgress);
            poll.Stop();
            try {
                return await Task.Run<object>(() => {
                    store=null;gitVault=null;nas=null;feedback=null;outbox=null;
                    collab=null;trash=null;
                    if(cmd=="signOut")account.SignOut();
                    else if(cmd=="signIn")account.SignIn(login,loginAttempt,browser);
                    else account.Resume(loginAttempt);
                    if(account.UserId>0){LoginProgress("opening",0);OpenWorkspace();}
                    return new { user=account.Login, remembered=account.Remembered, offline=account.Offline };
                });
            } catch(OperationCanceledException) {
                throw new IOException("已取消登录。可以重新选择授权方式。");
            } finally {
                if(loginAttempt!=null){loginAttempt.Dispose();loginAttempt=null;}
                authenticating=false;
                if(exitAfterLogin&&!exiting)BeginInvoke((Action)ExitNow);
            }
        }
        async Task<object> Feedback(string cmd,Dictionary<string,object> msg) {
            if(posting)throw new IOException("正在同步反馈，请稍候。");
            var id=Str(msg,"reportId");
            posting=true;
            try {
                return await Task.Run<object>(() => {
                    if(cmd=="feedbackList") return feedback.List();
                    if(cmd=="feedbackOpen") {
                        var url=feedback.Link(id);
                        if(!Program.Testing) Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
                        return url;
                    }
                    FeedbackStore.Item item;
                    if(cmd=="feedbackGet")item=feedback.Get(id);
                    else if(cmd=="feedbackHold")item=feedback.Hold(id);
                    else if(cmd=="feedbackSync")item=feedback.RetryOne(account);
                    else if(cmd=="feedbackSave"||cmd=="feedbackSend")
                        item=feedback.Save(account,id,Str(msg,"type"),Str(msg,"title"),Str(msg,"detail"),cmd=="feedbackSend");
                    else throw new InvalidOperationException();
                    return new { item,offline=account.Offline,login=account.Login };
                });
            } finally { posting=false; }
        }
        // Native file work runs off the UI thread. Never let an obsolete or
        // closed window interrupt a verified copy or a repository transaction.
        TransferProgress ProgressFor(Dictionary<string,object> msg,Func<bool> active=null,Stopwatch heartbeat=null) {
            var id=msg["id"];
            var user=account.UserId;
            var observation=Program.Testing&&remoteFixture!=null?remoteFixture.observation:null;
            return new TransferProgress(update=>{
                if(exiting||IsDisposed||!IsHandleCreated)return;
                try {
                    BeginInvoke((Action)(()=>{
                        if(exiting||IsDisposed||web.CoreWebView2==null||user!=account.UserId||active!=null&&!active())return;
                        if(heartbeat!=null)heartbeat.Restart();
                        try {web.CoreWebView2.PostWebMessageAsJson(Store.Json().Serialize(new {id,transfer=update}));}
                        catch(InvalidOperationException) { /* WebView is closing. */ }
                        catch(System.Runtime.InteropServices.COMException) { /* Detached renderer. */ }
                    }));
                } catch(InvalidOperationException) { /* Form is closing. */ }
                if(observation!=null)observation.Observe(update);
            },observation==null?125:0);
        }
        async Task<object> Dispatch(Dictionary<string,object> msg) {
            var cmd = Str(msg,"cmd");
            var progress=Str(msg,"meter")=="yes"?ProgressFor(msg):null;
            var token = Str(msg,"token");
            var key = Str(msg,"key");
            var project = Str(msg,"project");
            var version = Str(msg,"version");
            if(purging)throw new IOException("正在清理回收站，请稍候。");
            if (cmd=="exit") { BeginInvoke((Action)ExitNow); return true; }
            if(cmd=="cancelLogin")return loginAttempt!=null&&loginAttempt.Cancel();
            if(cmd=="signIn"||cmd=="signOut"||cmd=="resume")return await Authenticate(cmd,Str(msg,"login"),Str(msg,"browser")=="yes");
            if(Program.Testing&&cmd=="sessionTest"){
                if(msg.ContainsKey("mode"))account.TestMode=Str(msg,"mode");
                var replay=new GitHubSession(Program.Home,true){TestMode=account.TestMode};
                replay.Resume();
                return new { posts=account.TestPosts, body=account.TestBody, title=account.TestTitle, remembered=replay.Login, offline=replay.Offline };
            }
            if ((authenticating||account.UserId<1||store==null||feedback==null) &&
                !(Program.Testing&&(cmd=="screen"||cmd=="finish")))throw new IOException("请先登录 GitHub。");
            if(trash!=null&&trash.RestartRequired)throw new IOException("清理被中断，请完全退出并重新启动 PartTree 以恢复本机存档。");
            if(cmd=="trashPreview"||cmd=="trashCommit"||cmd=="trashRetry"){
                if(inflight>1||working||queueBusy||changingAddress||swChecking||swWorker.Writing||readingRemote!=null||remoteTransfers>0)
                    throw new IOException("本机正在读取或同步文件，请稍后再试。");
                purging=true;
                try {
                    if(cmd=="trashPreview")return await Disk(()=>trash.Preview(project,Str(msg,"all")=="yes"));
                    if(cmd=="trashRetry")return await Disk(()=>trash.Retry());
                    var result=(ProjectTrash.Result)await Disk(()=>trash.Commit(Str(msg,"ticket"),Str(msg,"confirmation")));
                    if(result.ids.Contains(remoteTipProject))remoteTipProject=null;
                    return result;
                } finally {purging=false;}
            }
            if(cmd.StartsWith("remote",StringComparison.Ordinal))return await RemoteCommand(cmd,msg);
            if(cmd.StartsWith("sw",StringComparison.Ordinal))return await SwCommand(cmd,msg);
            if(cmd=="collabRead") {
                if(collab==null)throw new IOException("请重新登录。");
                return await Task.Run(()=>collab.Read(Str(msg,"project")));
            }
            if(cmd=="collabSave") {
                if(collab==null)throw new IOException("请重新登录。");
                long revision=0;long.TryParse(Str(msg,"revision"),out revision);
                return await Task.Run(()=>collab.Save(Str(msg,"project"),Str(msg,"name"),Str(msg,"owner"),account.Login,
                    Str(msg,"head"),Str(msg,"tasks"),Str(msg,"reviews"),revision));
            }
            if(cmd=="collabFlush") {
                if(collab==null)throw new IOException("请重新登录。");
                return await Task.Run(()=>collab.Flush(Str(msg,"project")));
            }
            if (cmd=="init") return await Disk(()=>new { state=gitVault.Load(), trashCleaning=trash.Cleaning, user=account.Login, home=root, test=Program.Testing, testPreview=Program.TestPreview,
                gitVersion=gitVault.Version, legacy=legacy!=null&&File.Exists(Path.Combine(legacy,"projects.json")), nas=nas.Root, nasGeneration=nasGeneration,
                offline=account.Offline, feedbackRepo=FeedbackStore.Repo, appVersion=FeedbackStore.Version, cadFormats=Store.CadFormats, modules=ModuleStore.List(Program.Home) });
            if(cmd=="modules") return await Disk(()=>ModuleStore.List(Program.Home));
            if(cmd=="moduleContent") return await Disk(()=>ModuleStore.Read(Program.Home,Str(msg,"module")));
            if(cmd=="previewClear"){await preview.Clear();return true;}
            if(cmd=="previewVersion") {
                var service=preview;
                return await service.Prepare(()=>service.Snapshot(project,version,key,Str(msg,"relative"),Str(msg,"hash")));
            }
            if(cmd=="previewLocal"){
                var service=preview;
                string path;
                if(Program.Testing){
                    var test=Str(msg,"sample");
                    if(test=="")return null;
                    if(!Program.TestPreview||(test!="part.sldprt"&&test!="assembly.sldasm"&&test!="sheets.slddrw"))throw new IOException("未知的测试样例。");
                    path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-fixtures",test);
                } else using(var d=new OpenFileDialog{Title="选择本机 SW 文件用于只读预览",CheckFileExists=true,Multiselect=false,RestoreDirectory=true,
                         Filter="SolidWorks 文件|*.sldprt;*.sldasm;*.slddrw|零件|*.sldprt|装配体|*.sldasm|工程图|*.slddrw"}){
                    if(d.ShowDialog(this)!=DialogResult.OK)return null;
                    path=d.FileName;
                }
                return await service.Prepare(()=>service.Local(path));
            }
            if(cmd=="previewView"){
                bool keep=Program.TestPreview&&Str(msg,"keep")=="yes";
                return await preview.View(Str(msg,"ticket"),Program.Testing&&!keep);
            }
            if(cmd=="openModules") { if(!Program.Testing)Process.Start("explorer.exe", "\""+ModuleStore.Directory(Program.Home)+"\""); return true; }
            if(cmd.StartsWith("feedback",StringComparison.Ordinal)){
                if(swChecking||swWorker.Writing)throw new IOException("请等待当前 SW 操作完成。");
                try {return await Feedback(cmd,msg);}
                finally {if(account.UserId<=0 && protection!=null){cadMonitor.Dispose();protection.Stop("");protection=null;SwChanged();}}
            }
            if(cmd=="githubInfo") return await Disk(()=>GitHubLink.Info(home,project));
            if(cmd=="githubSet") {
                var remote=GitHubLink.Normalize(Str(msg,"remote"));
                return await Disk(()=>{ gitVault.SetRemote(project,remote); GitHubLink.Set(home,project,remote); return GitHubLink.Info(home,project); });
            }
            if(cmd=="githubPush") {
                if(Program.Testing)throw new IOException("隔离测试不访问 GitHub 仓库。");
                var remote=GitHubLink.Get(home,project);
                if(String.IsNullOrEmpty(remote))throw new InvalidDataException("请先设置 GitHub 仓库地址。");
                return await Disk(()=>gitVault.PushRemote(project,remote,progress));
            }
            if(cmd=="githubCheck") {
                if(Program.Testing)throw new IOException("隔离测试不访问 GitHub 仓库。");
                var remote=GitHubLink.Normalize(Str(msg,"remote"));
                if(String.IsNullOrEmpty(remote))throw new InvalidDataException("请先设置 GitHub 仓库地址。");
                return await Disk(()=>gitVault.CheckRemote(project,remote));
            }
            if(cmd=="nasPick") return Program.Testing ? null : await Pick(ExplorerPicker.Purpose.Upload,Str(msg,"address"));
            if(cmd.StartsWith("nas",StringComparison.Ordinal)&&changingAddress)
                throw new IOException("正在保存 NAS 地址，请稍后再试。");
            if(cmd=="nasSet") {
                if(queueBusy)throw new IOException("正在处理共享队列，请完成后再切换地址。");
                var address=NasSettings.Normalize(Str(msg,"address"));
                var next=new NasStore(address);
                changingAddress=true;
                try { await Task.Run(()=>{
                    NasSettings.Save(home,address);
                }); }
                finally { changingAddress=false; }
                nas=next; ++nasGeneration;
                if(collab!=null)collab.SetNas(next);
                networkBusy=false; networkBusyGeneration=-1;
                return new { address=nas.Root, name=NasSettings.Name(nas.Root), generation=nasGeneration };
            }
            if(cmd=="nasAddressCheck") {
                var address=NasSettings.Normalize(Str(msg,"address"));
                var candidate=new NasStore(address);
                return await Network(()=>candidate.Probe());
            }
            if(cmd=="nasList") { CheckNasGeneration(msg); var active=nas; var generation=nasGeneration;
                return await Network(()=>{
                    var data=active.List(Str(msg,"poll")!="yes");
                    return new {rows=data.rows.Select(x=>x.Summary()).ToArray(),data.rejected};
                },true); }
            if(cmd=="nasCheck") { CheckNasGeneration(msg); var active=nas;
                return await Network(()=>active.Probe()); }
            if(cmd=="nasQueue"||cmd=="nasRule"||cmd=="nasEnqueue"||cmd=="nasCancel"||cmd=="nasUpload") {
                if(!msg.ContainsKey("generation"))throw new IOException("请重新确认共享地址。");
                CheckNasGeneration(msg);
                if(queueBusy)throw new IOException("正在处理共享队列，请稍后重试。");
                queueBusy=true;
                try {
                    var active=nas;
                    var item=Str(msg,"item");
                    if(cmd=="nasUpload")return await Network(()=>outbox.Send(active,gitVault,item,progress));
                    if(cmd=="nasRule") {
                        if(Str(msg,"enabled")!="no")throw new IOException("已停用自动共享，请手动上传变更。");
                        return await Task.Run(()=>outbox.RemoveLegacyRule(project));
                    }
                    if(cmd=="nasEnqueue")return await Task.Run(()=>outbox.Enqueue(active.Root,project,version,key,Str(msg,"oid")));
                    if(cmd=="nasCancel")return await Task.Run(()=>outbox.Remove(item));
                    return await Task.Run(()=>outbox.Snapshot());
                } finally {queueBusy=false;}
            }
            if(cmd=="nasAdopt"||cmd=="nasTake") {
                CheckNasGeneration(msg); var active=nas; var generation=nasGeneration;
                var dest=Program.Testing?Path.Combine(Program.Home,"downloads"):await Pick(ExplorerPicker.Purpose.Copy);
                if(dest==null)return null;
                if(Program.Testing)Directory.CreateDirectory(dest);
                var sharedId=Str(msg,"sharedId");
                if(generation!=nasGeneration)throw new IOException("NAS 地址已变更，请重新操作。");
                if(cmd=="nasTake")return await Network(()=>active.Take(store,sharedId,dest,progress));
                var basis=Str(msg,"basis");
                var state=Store.Json().Deserialize<GitVault.State>(store.Load());
                var p=state.projects.Single(x=>x.id==project&&!x.demo);
                var node=p.commits.Single(x=>x.id==basis&&x.b=="main");
                var localStore=store;
                var record=(NasStore.Record)await Network(()=>active.Describe(sharedId));
                if(record.baseKey!=node.key||record.key!=key||record.key==node.key)
                    throw new IOException("共享版本与所选主线基准不一致。请单独取出后人工核对。");
                CheckNasGeneration(msg);
                await Disk(()=>gitVault.Files(project,basis,node.key));
                CheckNasGeneration(msg);
                var path=(string)await Network(()=>active.Take(localStore,sharedId,dest,progress));
                CheckNasGeneration(msg);
                return await Disk(()=>{
                    var handle=localStore.Register(path);
                    var snapshot=localStore.Capture(handle,node.key,record.key,progress);
                    return new { path,token=handle,snapshot,record };
                });
            }
            if (cmd=="gitLog") return await Disk(()=>gitVault.ReadLog(project));
            if (cmd=="compare") return await Disk(()=>gitVault.Compare(project,version));
            if (cmd=="legacy") return await Disk(()=>{
                if(trash.Cleaning)throw new IOException("请先完成回收站清理。");
                if(legacy==null)throw new IOException("仅初次绑定的账号能导入旧版存档。");
                if(!gitVault.Empty)throw new IOException("只能向空的 0.2 本地库复制旧项目。");
                if(String.IsNullOrEmpty(gitVault.Version))throw new IOException("请先安装 Git for Windows。");
                string old=LegacyImport.Stage(legacy,root);
                store=new Store(root);
                gitVault=new GitVault(root,store){GitHubUser=account.Login};
                OpenRemotes();
                if(preview!=null)preview.Dispose();
                preview=new PreviewService(home,store,gitVault);
                outbox=new NasOutbox(home,account.UserId,store);
                trash=new ProjectTrash(home,account.UserId,store,gitVault,outbox);
                OpenProtection();
                return old;
            });
            if (cmd=="license") return Program.Text("LICENSE.txt") + "\n\n" + Program.Text("NOTICE.txt");
            if (cmd=="save") {
                var value=Str(msg,"value");
                SwScope scope=null;
                var result=await Disk(()=>{
                    scope=SwScope.Read(value);
                    return gitVault.Save(value,true);
                });
                if(protection!=null&&protection.ContextChanged(scope))SwChanged(true);
                cadMonitor.CheckScope(scope);
                return result;
            }
            if(cmd=="codeRule")return await Task.Run(()=>GitVault.MatchCode(Str(msg,"pattern"),Str(msg,"value")));
            if (cmd=="prefs") {
                minimize = Str(msg,"tray")=="yes";
                poll.Interval = Math.Max(5,Math.Min(3600,Convert.ToInt32(msg["interval"])))*1000;
                poll.Start();
                return true;
            }
            if (cmd=="pick") {
                string path;
                if (Program.TestPreview&&Str(msg,"fixture")=="preview-again") {
                    path=Path.Combine(home,"预览测试"); // A second pick must not recreate the originals.
                } else if (Program.TestPreview&&Str(msg,"fixture")=="preview") {
                    path=Path.Combine(home,"预览测试");
                    Directory.CreateDirectory(path);
                    var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-fixtures");
                    File.Copy(Path.Combine(dir,"part.sldprt"),Path.Combine(path,"压板.SLDPRT"));
                    File.Copy(Path.Combine(dir,"assembly.sldasm"),Path.Combine(path,"机械爪.SLDASM"));
                    File.Copy(Path.Combine(dir,"sheets.slddrw"),Path.Combine(path,"教学图纸.SLDDRW"));
                } else if(Program.Testing&&Str(msg,"fixture")=="exchange") {
                    path=Path.Combine(Program.Home,"交换文件测试");
                    Directory.CreateDirectory(Path.Combine(path,"导出"));
                    File.WriteAllText(Path.Combine(path,"上壳.SLDPRT"),"first");
                } else if(Program.Testing&&Str(msg,"fixture")=="sync") {
                    path=Path.Combine(Program.Home,"两机测试","手持终端");
                    Directory.CreateDirectory(Path.Combine(path,"零件"));
                    File.WriteAllText(Path.Combine(path,"终端.SLDASM"),"asm0");
                    File.WriteAllText(Path.Combine(path,@"零件\上壳.SLDPRT"),"common0");
                    File.WriteAllText(Path.Combine(path,"旧图.SLDDRW"),"drawing0");
                } else if (Program.Testing) {
                    var other=Str(msg,"fixture")=="peer";
                    path = Path.Combine(Program.Home,other?"关联测试项目":Str(msg,"fixture")=="receiver"?"接收方项目":"fixture");
                    // Picking a previously registered folder must preserve later edits.
                    if(!Directory.Exists(path)) {
                        Directory.CreateDirectory(Path.Combine(path,"零件"));
                        File.WriteAllText(Path.Combine(path,"测试.SLDASM"),"test assembly");
                        File.WriteAllText(Path.Combine(path,@"零件\上壳.SLDPRT"),"test part");
                        File.WriteAllText(Path.Combine(path,"~$测试.SLDASM"),"lock");
                        if(other)File.WriteAllText(Path.Combine(path,"独立件.SLDPRT"),"other part");
                    }
                } else path=await Pick(ExplorerPicker.Purpose.Local);
                if (path==null) return null;
                if(swChecking||swWorker.Writing)throw new IOException("请等待当前 SW 操作完成。");
                var full = store.LocalFolder(path);
                return new { token=store.Register(full), path=full, name=Path.GetFileName(full) };
            }
            if (cmd=="inspect") {
                bool background=Str(msg,"background")=="yes";
                return await Disk(()=>background?cadMonitor.Poll(store,token,key):cadMonitor.Recheck(store,token,key,progress));
            }
            if (cmd=="capture"&&key=="")return await Disk(()=>store.Capture(token,key,progress:progress));
            if (cmd=="uploadWork") {
                var value=Str(msg,"value");
                var destination=Str(msg,"destination");
                if(destination!="local"&&destination!="nas")throw new IOException("请选择上传目标。");
                var target=destination=="nas"?nas:null;
                if(target!=null){
                    CheckNasGeneration(msg);
                    if(!msg.ContainsKey("generation")||target.Root==""||Str(msg,"address")!=target.Root)
                        throw new IOException("请重新确认 NAS 地址。");
                    if(queueBusy||changingAddress||networkBusy)throw new IOException("正在处理 NAS 操作，请稍后上传。");
                    queueBusy=true;
                }
                try {
                    GitVault.Publisher publish=null;
                    if(target!=null)publish=(source,p,c,ids,files)=>target.PublishPrepared(source,p,c,ids,files,progress);
                    var result=await Disk(()=>gitVault.Upload(value,project,version,token,key,publish,progress));
                    var scope=SwScope.Read(value);
                    if(protection!=null&&protection.ContextChanged(scope))SwChanged(true);
                    cadMonitor.CheckScope(scope);
                    return result;
                } finally {if(target!=null)queueBusy=false;}
            }
            if (cmd=="files") return await Disk(() => gitVault.Files(project,version,key));
            if (cmd=="delivery") {
                var dest=Program.Testing?Path.Combine(Program.Home,"deliveries"):await Pick(ExplorerPicker.Purpose.Delivery);
                if(dest==null)return null;
                if(Program.Testing)Directory.CreateDirectory(dest);
                int index=Number(msg,"release",-1);
                return await Disk(()=>DeliveryPack.Create(store,gitVault,project,index,version,key,dest,progress));
            }
            if(cmd=="workComparison")return await Disk(()=>Resolution.WorkComparison(store,gitVault,project,version,Str(msg,"main"),token,progress));
            if(cmd=="resolveFiles"||cmd=="resolveWork") {
                string dest=Program.Testing?Path.Combine(Program.Home,"copies"):await Pick(ExplorerPicker.Purpose.Copy);
                if(dest==null)return null;
                if(Program.Testing)Directory.CreateDirectory(dest);
                return await Disk(()=>Resolution.Create(store,gitVault,project,version,Str(msg,"main"),
                    Str(msg,"ancestor"),Str(msg,"review"),Str(msg,"choices"),dest,cmd=="resolveWork"?token:null,progress));
            }
            if (cmd=="copy") {
                string dest = Program.Testing ? Path.Combine(Program.Home,"copies") : await Pick(ExplorerPicker.Purpose.Copy);
                if (dest==null) return null;
                if (Program.Testing) Directory.CreateDirectory(dest);
                return await Disk(() => {
                    var path=store.Restore(key,dest,gitVault.Files(project,version,key),progress:progress);
                    return new { path, token=Str(msg,"branch")=="yes" ? store.Register(path) : "" };
                });
            }
            if (cmd=="openDir") {
                if (!Program.Testing) Process.Start("explorer.exe", "\""+(token=="" ? root : store.Folder(token))+"\"");
                return true;
            }
            if (cmd=="skinIn" && !Program.Testing) {
                using(var d = new OpenFileDialog { Filter="PartTree 皮肤 (*.json)|*.json", Title="导入皮肤方案" }) {
                    if(d.ShowDialog(this)!=DialogResult.OK) return null;
                    if(new FileInfo(d.FileName).Length > 32768) throw new InvalidDataException("皮肤文件过大。");
                    return File.ReadAllText(d.FileName);
                }
            }
            if (cmd=="skinOut" && !Program.Testing) {
                using(var d = new SaveFileDialog { Filter="PartTree 皮肤 (*.json)|*.json", FileName="PartTree-皮肤.json", OverwritePrompt=true }) {
                    if (d.ShowDialog(this)!=DialogResult.OK) return false;
                    if (!d.FileName.EndsWith(".json",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("请使用 .json 扩展名。");
                    File.WriteAllText(d.FileName,Str(msg,"value"),Program.Utf);
                    return true;
                }
            }
            if (Program.Testing) {
                if(cmd=="exchangeFixture") {
                    var dir=store.Folder(token);
                    if(dir!=Path.Combine(Program.Home,"交换文件测试"))throw new IOException("隔离目录不一致。");
                    var step=Path.Combine(dir,@"导出\上壳.StEp");
                    var stp=Path.Combine(dir,@"导出\支架.STP");
                    var pdf=Path.Combine(dir,"装配要求.pdf");
                    var kind=Str(msg,"step");
                    if(kind=="add")File.WriteAllText(step,"ISO-10303-21;A");
                    else if(kind=="edit") {
                        var stamp=File.GetLastWriteTimeUtc(step);
                        File.WriteAllText(step,"ISO-10303-21;B");
                        File.SetLastWriteTimeUtc(step,stamp);
                    } else if(kind=="remove")File.Move(step,step+".bak");
                    else if(kind=="restore")File.Move(step+".bak",step);
                    else if(kind=="files"){
                        File.WriteAllText(stp,"ISO-10303-21;C");
                        File.WriteAllText(pdf,"PDF document");
                        File.WriteAllText(Path.Combine(dir,"BOM.xlsx"),"BOM");
                        File.WriteAllText(Path.Combine(dir,"~$BOM.xlsx"),"lock");
                        File.WriteAllText(Path.Combine(dir,"尺寸.自定义"),"margin=1");
                    } else if(kind=="large"){
                        using(var f=File.Create(Path.Combine(dir,@"导出\底座精加工.step")))f.SetLength(4*1024*1024);
                    } else if(kind=="rename")File.Move(pdf,Path.Combine(dir,"图纸.pdf"));
                    else if(kind!="stats")throw new IOException();
                    return new { objects=Directory.GetFiles(Path.Combine(root,"objects"),"*",SearchOption.AllDirectories).Length,
                        manifests=Directory.GetFiles(Path.Combine(root,"manifests"),"*.json").Length,
                        stages=Directory.GetDirectories(root,"upload-*").Length,
                        git=Directory.GetFiles(Path.Combine(root,"repos"),"*",SearchOption.AllDirectories).Length };
                }
                if(cmd=="nasOffline" || cmd=="nasOnline") {
                    var isolated=Path.Combine(Program.Home,"shared-test");
                    var offline=isolated+"-unavailable";
                    if(cmd=="nasOffline") Directory.Move(isolated,offline);
                    else Directory.Move(offline,isolated);
                    return true;
                }
                if(cmd=="nasAddressFixture") {
                    var empty=Path.Combine(Program.Home,"address-empty");
                    Directory.CreateDirectory(empty);
                    return new { empty, shared=Path.Combine(Program.Home,"shared-test") };
                }
                if(cmd=="nasAddressReload") return NasSettings.Load(Program.Home);
                if(cmd=="moduleFixture") {
                    var dir=Path.Combine(Program.Home,"modules","demo-board");
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir,"manifest.json"),"{\"id\":\"demo-board\",\"name\":\"测试看板\",\"version\":\"1.0.0\",\"entry\":\"index.html\",\"description\":\"隔离模块测试\"}",Program.Utf);
                    File.WriteAllText(Path.Combine(dir,"index.html"),"<!doctype html><meta charset='utf-8'><h1>隔离模块</h1><p>模块页面在沙箱中运行。</p><script>document.body.dataset.module='ok'</script>",Program.Utf);
                    return true;
                }
                if(Program.TestPreview&&cmd=="previewEdit"){
                    string dir=store.Folder(token);
                    if(dir!=Path.Combine(Program.Home,"预览测试"))throw new IOException();
                    string fixtures=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-fixtures");
                    File.Copy(Path.Combine(fixtures,"revision.sldprt"),Path.Combine(dir,"压板.SLDPRT"),true);
                    File.Copy(Path.Combine(fixtures,"part.sldprt"),Path.Combine(dir,"新增件.SLDPRT"));
                    return true;
                }
                if(cmd=="syncFixture") {
                    var dir=store.Folder(token);
                    var source=Path.Combine(Program.Home,"两机测试","手持终端");
                    var part=Path.Combine(dir,@"零件\上壳.SLDPRT");
                    var drawing=Path.Combine(dir,"旧图.SLDDRW");
                    var step=Str(msg,"step");
                    if(dir==source&&step=="left") {
                        File.WriteAllText(part,"clip-left");
                        File.WriteAllText(Path.Combine(dir,"终端.SLDASM"),"local");
                    } else if(dir==source&&step=="dirty")File.WriteAllText(part,"unrecorded");
                    else if(dir.StartsWith(Path.Combine(Program.Home,"remote-downloads")+"\\",StringComparison.OrdinalIgnoreCase)) {
                        if(step=="right") {
                            File.WriteAllText(part,"hole-right");
                            File.Move(drawing,drawing+".bak");
                        } else if(step=="next")File.WriteAllText(Path.Combine(dir,"支架.SLDPRT"),"support");
                        else if(step=="advance")File.WriteAllText(Path.Combine(dir,"支架.SLDPRT"),"support2");
                        else if(step!="read")throw new IOException();
                    } else if(dir.StartsWith(Path.Combine(Program.Home,"copies")+"\\",StringComparison.OrdinalIgnoreCase)) {
                        if(step=="combine")File.WriteAllText(part,"clip and hole");
                        else if(step!="read")throw new IOException();
                    } else if(dir!=source||step!="read")throw new IOException();
                    return new {text=File.ReadAllText(part),assembly=File.ReadAllText(Path.Combine(dir,"终端.SLDASM")),
                        drawing=File.Exists(drawing),extra=File.Exists(Path.Combine(dir,"支架.SLDPRT"))};
                }
                if (cmd=="peerChange") {
                    var dir=store.Folder(token);
                    if(dir!=Path.Combine(Program.Home,"关联测试项目"))throw new IOException();
                    File.WriteAllText(Path.Combine(dir,"测试.SLDASM"),"changed assembly");
                    return true;
                }
                if (cmd=="resave") {
                    var dir=store.Folder(token);
                    if(!dir.StartsWith(Path.Combine(Program.Home,"copies")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException();
                    File.WriteAllText(Path.Combine(dir,@"零件\上壳.SLDPRT"),"revised while drafting");
                    return true;
                }
                if (cmd=="diverge") {
                    var dir=store.Folder(token);
                    if(!dir.StartsWith(Path.Combine(Program.Home,"copies")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new IOException();
                    File.WriteAllText(Path.Combine(dir,@"零件\上壳.SLDPRT"),"another design");
                    return true;
                }
                if (cmd=="wide") { ClientSize=new Size(1320,840); return true; }
                if (cmd=="narrow") { ClientSize=new Size(960,650); return true; }
                // Exercise WebView2 hit testing and native gesture sequencing in the
                // isolated self-test only. No system cursor or foreground window input.
                if (cmd=="pickerGesture") {
                    var view=web.CoreWebView2;
                    int x=Number(msg,"x",-1),y=Number(msg,"y",-1);
                    string gesture=Str(msg,"gesture");
                    if(x<0||y<0)throw new InvalidDataException();
                    if(gesture=="hold") {
                        await view.CallDevToolsProtocolMethodAsync("Input.dispatchTouchEvent",
                            Store.Json().Serialize(new {type="touchStart",touchPoints=new[]{new {x,y,id=1}}}));
                        await Task.Delay(800);
                        await view.CallDevToolsProtocolMethodAsync("Input.dispatchTouchEvent","{\"type\":\"touchEnd\",\"touchPoints\":[]}");
                    } else if(gesture=="wheel") {
                        await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
                            Store.Json().Serialize(new {type="mouseWheel",x,y,deltaX=0,deltaY=-120}));
                    } else if(gesture=="left"||gesture=="right") {
                        foreach(var type in new[]{"mousePressed","mouseReleased"})
                            await view.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
                                Store.Json().Serialize(new {type,x,y,button=gesture,clickCount=1}));
                    } else throw new InvalidDataException();
                    return true;
                }
                if (cmd=="screen") {
                    string name = Str(msg,"name");
                    if (!System.Text.RegularExpressions.Regex.IsMatch(name,"^[a-z0-9-]+$")) throw new InvalidDataException();
                    await Task.Delay(330);
                    using(var outFile = File.Create(Path.Combine(Program.Home,name+".png"))) await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,outFile);
                    return true;
                }
                if (cmd=="finish") {
                    File.WriteAllText(Path.Combine(Program.Home,"report.json"), Str(msg,"value"),Program.Utf);
                    Environment.ExitCode = Str(msg,"ok") == "yes" ? 0 : 1;
                    BeginInvoke((Action)Close); return true;
                }
            }
            throw new InvalidOperationException("此操作不可用。");
        }
        async void Message(object sender, CoreWebView2WebMessageReceivedEventArgs e) {
            if (exiting || e.Source!="about:blank") return;
            object id=null; object reply;
            bool counted=false;
            try {
                var payload=Store.Json().Deserialize<Dictionary<string,object>>(e.WebMessageAsJson);
                var command=Str(payload,"cmd");
                // Read-only background polling must not suspend SW protection,
                // sign-out or closing the window on a slow network.
                counted=command!="remoteCheck"&&command!="remoteBrowse"&&command!="remoteBranches"&&command!="remoteInspect";
                if(counted)++inflight;
                if(Program.Testing) TraceTest("command "+Str(payload,"cmd"));
                id=payload["id"];
                var result=await Dispatch(payload);
                reply = new { id, result };
            } catch(Exception ex) { reply=new { id, error=ex.Message }; }
            finally { if(counted)--inflight; }
            if(!exiting && !IsDisposed) {
                try { web.CoreWebView2.PostWebMessageAsJson(Store.Json().Serialize(reply)); }
                catch(Exception ex) { Fail(ex); }
            }
        }
    }
}
