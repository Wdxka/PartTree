using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Diagnostics;
using System.Text;
using System.Linq;
using System.Globalization;

namespace PartTree {
    // Only executed by the separate --sw-preview-worker process. It does not
    // initialize PartTree, open an SW session or take a filename from a web frame.
    internal static class PreviewWorker {
        internal sealed class Request {
            public string mode {get;set;}
            public int parent {get;set;}
            public bool offscreen {get;set;}
            public string file {get;set;}
            public string name {get;set;}
            public string version {get;set;}
        }
        internal sealed class Result {
            public string png {get;set;}
            public string error {get;set;}
            public string engine {get;set;}
            public int count {get;set;}
            public bool moved {get;set;}
            public bool switched {get;set;}
        }
        internal static string Encode(object value) {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(Store.Json().Serialize(value)));
        }
        internal static T Decode<T>(string line) {
            return Store.Json().Deserialize<T>(Encoding.UTF8.GetString(Convert.FromBase64String(line)));
        }
        static bool replied;
        static void Reply(Result result) {
            if(replied)return;
            replied=true;
            Console.WriteLine(Encode(result));Console.Out.Flush();
        }
        static void Fail(string problem) {Reply(new Result{error=problem});}
        internal static void Run() {
            bool image=false;
            try{
                var line=Console.ReadLine();
                if(String.IsNullOrEmpty(line)||line.Length>32768)return;
                var data=Decode<Request>(line);
                image=data.mode=="image";
                if(!image&&data.mode!="view"&&data.mode!="check")return;
                PreviewService.CheckName(data.name);
                var file=new FileInfo(data.file);Guid id;
                if(!file.Exists||!file.IsReadOnly||(file.Attributes&FileAttributes.ReparsePoint)!=0||
                   file.Name!="model"+Path.GetExtension(data.name).ToLowerInvariant()||
                   !Guid.TryParseExact(file.Directory.Name,"N",out id)||file.Directory.Parent.Name!="sw-preview-tmp")
                    throw new InvalidDataException();
                using(var parent=Process.GetProcessById(data.parent)) {
                    if(parent.HasExited)return;
                    if(image)Reply(new Result{png=Thumbnail(file.FullName)});
                    else {
                        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                        Application.EnableVisualStyles();
                        Application.SetCompatibleTextRenderingDefault(false);
                        using(var viewer=new Viewer(data,parent))Application.Run(viewer);
                    }
                }
            } catch {
                Fail(image?"文件没有可用的保存预览图，或未安装 SW 缩略图组件。":"无法加载交互预览，请检查 eDrawings 安装和文件兼容性。");
            }
        }
        [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory {
            [PreserveSig]int GetImage(Size size,uint flags,out IntPtr image);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
        static extern void SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)]string file,IntPtr ctx,
            ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellItemImageFactory factory);
        [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr obj);
        static string Thumbnail(string file) {
            var iid=typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory factory;
            SHCreateItemFromParsingName(file,IntPtr.Zero,ref iid,out factory);
            IntPtr handle=IntPtr.Zero;
            try {
                // BIGGERSIZEOK | THUMBNAILONLY. Never present a generic file icon as CAD.
                int hr=factory.GetImage(new Size(1280,1280),0x01|0x08,out handle);
                if(hr<0||handle==IntPtr.Zero)throw new IOException();
                using(var original=Image.FromHbitmap(handle)) {
                    if(original.Width<32||original.Height<32||original.Width>16384||original.Height>16384)
                        throw new InvalidDataException();
                    var factor=Math.Min(1.0,1600.0/Math.Max(original.Width,original.Height));
                    using(var reduced=new Bitmap(Math.Max(1,(int)(original.Width*factor)),Math.Max(1,(int)(original.Height*factor)),PixelFormat.Format24bppRgb))
                    using(var output=new MemoryStream()) {
                        using(var g=Graphics.FromImage(reduced)){
                            g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                            g.DrawImage(original,0,0,reduced.Width,reduced.Height);
                        }
                        reduced.Save(output,ImageFormat.Png);
                        return Convert.ToBase64String(output.ToArray());
                    }
                }
            } finally {
                if(handle!=IntPtr.Zero)DeleteObject(handle);
                Marshal.FinalReleaseComObject(factory);
            }
        }
        // The installed, version-independent ActiveX control supplies geometry,
        // native mouse interaction and sheet/configuration navigation.
        sealed class EdHost:AxHost {
            public EdHost():base(Type.GetTypeFromProgID("EModelView.EModelViewControl",true).GUID.ToString()){}
            public object Ocx {get{return GetOcx();}}
        }
        sealed class Viewer:Form {
            readonly Request data;
            readonly Process parent;
            readonly EdHost host=new EdHost{Dock=DockStyle.Fill};
            readonly FlowLayoutPanel tools=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,BackColor=Color.White,Padding=new Padding(10,8,10,7)};
            readonly Label status=new Label{Dock=DockStyle.Bottom,Height=36,Padding=new Padding(15,0,12,0),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
            readonly Timer pulse=new Timer{Interval=300};
            readonly Stopwatch elapsed=Stopwatch.StartNew();
            static readonly Guid EventId=new Guid("0906AAFE-637C-467F-9939-A42D08669BBF");
            readonly Color ink=Color.FromArgb(28,47,72),accent=Color.FromArgb(33,92,181);
            object view;
            Button active;
            bool drawing,initializing,ready,closing,checking;
            int count,checkStep,target=-1;
            ComboBox pages;
            double[] before;
            string engine;
            readonly bool check;
            public Viewer(Request request,Process owner){
                data=request;parent=owner;check=request.mode=="check";
                drawing=Path.GetExtension(data.name).Equals(".slddrw",StringComparison.OrdinalIgnoreCase);
                Text="PartTree    |    "+data.name+"    ·    "+data.version+"    ·    只读预览";
                Font=new Font("Microsoft YaHei UI",9.5f);
                Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                BackColor=Color.FromArgb(240,245,251);ForeColor=ink;
                var area=Screen.FromPoint(Cursor.Position).WorkingArea;
                MinimumSize=new Size(Math.Min(660,area.Width),Math.Min(480,area.Height));
                Size=new Size(Math.Min(1080,area.Width),Math.Min(760,area.Height));
                StartPosition=FormStartPosition.CenterScreen;KeyPreview=true;
                if(check||data.offscreen){ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Location=new Point(-6000,60);}
                status.Text="正在加载 "+data.name+" …";
                Controls.Add(status);Controls.Add(tools);
                Shown+=(s,e)=>Open();
                FormClosing+=(s,e)=>Finish();
                pulse.Tick+=(s,e)=>Tick();
            }
            protected override bool ShowWithoutActivation {get{return check||data.offscreen;}}
            void Open() {
                try {
                    pulse.Start();
                    Controls.Add(host);host.BringToFront();
                    view=host.Ocx;
                    ComEventsHelper.Combine(view,EventId,3,new Action<string>(Loaded));
                    ComEventsHelper.Combine(view,EventId,5,new Action<string,int,string>(Failed));
                    // eDrawings 2024 EMVEnableFeatures. Suppress save, markup, menus
                    // and its own chrome. Set read-only and silent mode explicitly.
                    Put("EnableFeatures",1|2|4|8|64|512|1024|4096|16384|524288|1048576|2097152);
                    InvokeView("OpenDoc",data.file,false,false,true,"");
                } catch { Abort("无法打开 eDrawings 控件。请确认已安装 64 位 eDrawings 2024 或兼容版本。"); }
            }
            void Finish(){
                if(closing)return;
                closing=true;pulse.Stop();pulse.Dispose();
                if(!replied)Fail("已关闭交互预览。");
                if(view!=null)try{InvokeView("CloseActiveDoc","");}catch{}
            }
            void Abort(string message) {
                Fail(message);
                if(!closing&&!IsDisposed)BeginInvoke((Action)Close);
            }
            void Failed(string file,int code,string reason){
                Abort("eDrawings 无法读取这个文件（"+code+"）。请核对兼容版本及已保存的显示数据。");
            }
            object Member(string name,BindingFlags flags,params object[] args) {
                return view.GetType().InvokeMember(name,flags,null,view,args,CultureInfo.InvariantCulture);
            }
            object Get(string name,params object[] args){return Member(name,BindingFlags.GetProperty,args);}
            void Put(string name,object value){Member(name,BindingFlags.SetProperty,value);}
            void InvokeView(string name,params object[] args){Member(name,BindingFlags.InvokeMethod,args);}
            void Do(Action act) {
                if(!ready)return;
                try{act();Hint();host.Focus();}catch{status.Text="当前文件不支持此操作，请尝试其他视角。";}
            }
            Button Tool(string text,Action act) {
                var button=new Button{Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,FlatStyle=FlatStyle.Flat,
                    Padding=new Padding(9,3,9,3),Margin=new Padding(2),BackColor=Color.White,ForeColor=ink,UseVisualStyleBackColor=false};
                button.FlatAppearance.BorderSize=0;button.Click+=(s,e)=>Do(act);tools.Controls.Add(button);return button;
            }
            void Operator(string label,int op,bool initial=false) {
                Button item=null;
                Action select=()=>{
                    Put("ViewOperator",op);
                    if(active!=null){active.BackColor=Color.White;active.ForeColor=ink;}
                    active=item;active.BackColor=accent;active.ForeColor=Color.White;
                };
                item=Tool(label,select);
                if(initial)select();
            }
            void Orient(int index) {
                Put("ViewOrientation",index);
            }
            void Toolbar(){
                tools.SuspendLayout();
                if(!drawing)Operator("旋转",1,true);
                Operator("平移",4,drawing);
                Operator("缩放",2);
                Tool("适合窗口",()=>Orient(7));
                if(!drawing){
                    Tool("等轴测",()=>Orient(6));Tool("前视",()=>Orient(0));
                    Tool("俯视",()=>Orient(2));Tool("右视",()=>Orient(5));
                    Tool("边线",()=>{Put("ShowShadedEdges",!(bool)Get("ShowShadedEdges"));InvokeView("UpdateScene");});
                }
                // Some releases only expose the last saved configuration. Optional
                // sheet navigation must never prevent the model itself from loading.
                try {
                    count=Convert.ToInt32(Get(drawing?"SheetCount":"ConfigurationCount"));
                    if(count>1){
                        var menu=new ComboBox{Width=164,Margin=new Padding(3,5,2,2),DropDownStyle=ComboBoxStyle.DropDownList};
                        for(int i=0;i<count;i++)menu.Items.Add(Convert.ToString(Get(drawing?"SheetName":"ConfigurationName",i)));
                        int index=PageIndex();
                        menu.SelectedIndex=index>=0&&index<count?index:0;
                        menu.SelectionChangeCommitted+=(s,e)=>Do(()=>ChangePage(menu.SelectedIndex));
                        tools.Controls.Add(new Label{AutoSize=true,Text=drawing?"图纸页":"配置",Margin=new Padding(10,9,2,2)});
                        tools.Controls.Add(menu);
                        pages=menu;
                    }
                } catch(COMException){} catch(TargetInvocationException){} catch(MissingMethodException){}
                tools.ResumeLayout(true);
            }
            int PageIndex(){return Convert.ToInt32(Get(drawing?"CurrentSheetIndex":"CurrentConfigurationIndex"));}
            void ChangePage(int index){
                InvokeView(drawing?"ShowSheet":"ShowConfiguration",index);
                Orient(7);
            }
            void Hint(){
                status.Text="只读    ·    "+data.version+"    /    "+data.name+"      "+engine+
                    "     |     拖动使用当前工具，滚轮缩放，F 适合窗口，Esc 关闭";
            }
            void Loaded(string file) {
                if(closing||initializing||ready)return;
                // ActiveX calls can pump timer events while the sheet menu is
                // still being populated. Do not handle tools until it is ready.
                initializing=true;
                BeginInvoke((Action)(()=>{
                    if(closing||ready)return;
                    try {
                        if(!String.Equals(Path.GetFullPath(Convert.ToString(Get("FileName"))),data.file,StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException();
                        engine=Convert.ToString(Get("Version"));
                        Toolbar();Hint();Orient(7);
                        if(closing)return;
                        ready=true;
                        initializing=false;
                        if(!check)Reply(new Result{engine=engine,count=count});
                    } catch {Abort("无法核对 eDrawings 当前文档。请检查文件与查看器版本。");}
                }));
            }
            void CheckTool(string text) {
                var button=tools.Controls.OfType<Button>().Single(b=>b.Text==text);
                button.PerformClick();
                if(!button.Visible||!button.Enabled||!status.Text.StartsWith("只读",StringComparison.Ordinal))
                    throw new InvalidDataException();
            }
            void Tick(){
                if(closing)return;
                if(parent.HasExited){Close();return;}
                if(!replied&&elapsed.Elapsed.TotalSeconds>27){Abort("eDrawings 加载超时。");return;}
                if(!ready||!check||checking)return;
                checking=true;
                try{
                    // Real-file self-check reads the camera back after changing a view.
                    checkStep++;
                    if(checkStep==1){
                        CheckTool("缩放");
                        if(active.Text!="缩放")throw new InvalidDataException();
                        CheckTool("平移");
                        if(active.Text!="平移")throw new InvalidDataException();
                        if(!drawing){
                            CheckTool("旋转");
                            if(active.Text!="旋转")throw new InvalidDataException();
                            bool edges=(bool)Get("ShowShadedEdges");
                            CheckTool("边线");
                            if(edges==(bool)Get("ShowShadedEdges"))throw new InvalidDataException();
                            CheckTool("边线");
                        }
                        CheckTool("适合窗口");
                    }
                    if(checkStep==2&&count>1&&pages!=null){
                        target=(PageIndex()+1)%count;
                        pages.SelectedIndex=target;
                        ChangePage(target);
                    }
                    if(checkStep==2&&!drawing)CheckTool("前视");
                    if(checkStep==6&&!drawing){before=(double[])Get("ViewCamera");CheckTool("等轴测");}
                    if(checkStep==10||drawing&&checkStep==(count>1?6:2)) {
                        bool moved=!drawing&&before!=null&&!before.SequenceEqual((double[])Get("ViewCamera"));
                        if(host.ClientSize.Width<300||host.ClientSize.Height<180||!host.Visible)throw new InvalidDataException();
                        Reply(new Result{engine=engine,count=count,moved=moved,switched=target>=0&&PageIndex()==target});
                        Close();
                    }
                }catch{Abort("交互工具栏或视角验证失败，请检查 eDrawings。");}
                finally{checking=false;}
            }
            protected override bool ProcessCmdKey(ref Message msg,Keys key){
                if(key==Keys.Escape){Close();return true;}
                if(key==Keys.F){Do(()=>Orient(7));return true;}
                return base.ProcessCmdKey(ref msg,key);
            }
        }
    }
}
