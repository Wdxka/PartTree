using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("PartTree")]
[assembly: AssemblyDescription("PartTree 机械版本管理 · Git + NAS 测试版")]
[assembly: AssemblyProduct("PartTree")]
[assembly: AssemblyVersion("0.10.0.0")]
[assembly: AssemblyFileVersion("0.10.0.0")]
namespace PartTree {
    static class Program {
        public static bool Testing,TestPreview;
        public static string Home, Runtime;
        public static readonly UTF8Encoding Utf = new UTF8Encoding(false, true);
        public static byte[] Resource(string name) {
            using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var dst = new MemoryStream()) {
                if (src == null) throw new FileNotFoundException(name);
                src.CopyTo(dst);
                return dst.ToArray();
            }
        }
        public static string Text(string name) { return Utf.GetString(Resource(name)).TrimStart('\ufeff'); }
        public static string Hash(byte[] data) {
            using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }
        static Assembly Resolve(object sender, ResolveEventArgs args) {
            var name = new AssemblyName(args.Name).Name;
            if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms") return null;
            return Assembly.Load(Resource(name + ".dll"));
        }
        static void UnpackLoader() {
            var data = Resource("WebView2Loader.dll");
            var expected = Hash(data);
            Runtime = Path.Combine(Home, "runtime", expected.Substring(0,16));
            Directory.CreateDirectory(Runtime);
            var dest = Path.Combine(Runtime,"WebView2Loader.dll");
            if (!File.Exists(dest)) {
                string temp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temp, data);
                File.Move(temp,dest);
            }
            if (Hash(File.ReadAllBytes(dest)) != expected) throw new IOException("内置组件校验失败，请移除损坏的文件再重启。\n" + dest);
        }
        public static void Fatal(Exception ex) {
            Environment.ExitCode = 1;
            if (Testing) File.WriteAllText(Path.Combine(Home, "failure.txt"), ex.ToString(), Utf);
            else MessageBox.Show("PartTree 无法启动。请检查磁盘空间和 Microsoft Edge WebView2 运行时。\n\n" + ex.Message, "PartTree", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        static void NotifyExisting(string versionMarker) {
            EventWaitHandle runningVersion;
            if (!EventWaitHandle.TryOpenExisting(versionMarker, out runningVersion)) {
                MessageBox.Show("同一份本机存档已由另一个 PartTree 窗口占用。若正在运行旧版本，请在任务栏通知区域右键点击旧版 PartTree 图标，选择「完全退出」，再打开 "+Path.GetFileName(Application.ExecutablePath)+"。若刚启动的是同一版本，请稍候再试。", "PartTree", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (runningVersion) {
                EventWaitHandle wake;
                if (EventWaitHandle.TryOpenExisting(@"Local\PartTree.Desktop.Show.V2", out wake)) {
                    using (wake) wake.Set();
                } else {
                    MessageBox.Show("PartTree 正在启动，请稍候。", "PartTree", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }
        [STAThread] static void Main(string[] args) {
#if SW_PREVIEW
            if(args.Length==1&&args[0]=="--sw-preview-worker"){PreviewWorker.Run();return;}
#endif
            Testing = Array.IndexOf(args,"--self-test") >= 0;
            TestPreview = Testing&&Array.IndexOf(args,"--preview-fixtures")>=0;
            Home = Testing ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"outputs","desktop-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"))
                           : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PartTree","LocalPreview","v2");
            bool fresh;
            string lockName = @"Local\PartTree.Desktop." + Hash(Utf.GetBytes(Home)).Substring(0,24);
            string versionMarker = lockName + ".Version." + typeof(Program).Assembly.GetName().Version;
            using (var single = new Mutex(true,lockName,out fresh)) {
                if (!fresh) {
                    if (Testing) Environment.ExitCode = 1;
                    else NotifyExisting(versionMarker);
                    return;
                }
                try {
                    using (var marker = Testing ? null : new EventWaitHandle(false,EventResetMode.ManualReset,versionMarker)) {
                        Directory.CreateDirectory(Home);
                        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                        Application.EnableVisualStyles();
                        Application.SetCompatibleTextRenderingDefault(false);
                        UnpackLoader();
                        Run();
                    }
                } catch (Exception ex) { Fatal(ex); }
            }
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Run() { Application.Run(new Desktop()); }
    }
}
