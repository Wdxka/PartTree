using System;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PartTree {
    // Separate entry point: only the common item dialogs created by this
    // process are exercised. Never send keyboard or mouse input to the desktop.
    sealed class Desktop : Form { }
    static class ExplorerChecks {
        [ComImport,Guid("00000114-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOleWindow {
            void GetWindow(out IntPtr window);
            void ContextSensitiveHelp(bool enabled);
        }
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll")]static extern IntPtr GetDlgItem(IntPtr window,int item);
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr window,uint message,IntPtr wParam,IntPtr lParam);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
        static void Check(bool ok,string message) { if(!ok)throw new Exception(message); }
        static void Exercise(Form owner,string folder,ExplorerPicker.Purpose purpose,string select) {
            var dialog=ExplorerPicker.Create(purpose,folder);
            try {
                uint flags;dialog.GetOptions(out flags);
                bool cad=purpose==ExplorerPicker.Purpose.Cad;
                Check(((flags&ExplorerPicker.Folders)!=0)!=cad,"Unexpected folder mode");
                Check((flags&ExplorerPicker.NoRecent)!=0&&(flags&ExplorerPicker.NoDirectoryChange)!=0,"Unexpected shell persistence");
                if(cad){uint index;dialog.GetFileTypeIndex(out index);Check(index==1,"Unexpected CAD filter");}
                bool checkedPath=false,submitted=false;
                IntPtr testedWindow=IntPtr.Zero;
                Action cancel=delegate {
                    if(testedWindow!=IntPtr.Zero)PostMessage(testedWindow,0x10,IntPtr.Zero,IntPtr.Zero);
                    else dialog.Close(unchecked((int)0x800704C7));
                };
                string problem="";
                using(var timer=new Timer{Interval=40}) {
                    int ticks=0;
                    timer.Tick+=delegate {
                        try {
                            if(++ticks>110){timer.Stop();problem="No response from test dialog";cancel();return;}
                            IntPtr window;((IOleWindow)dialog).GetWindow(out window);
                            if(window==IntPtr.Zero)return;
                            uint pid;GetWindowThreadProcessId(window,out pid);
                            Check(pid==System.Diagnostics.Process.GetCurrentProcess().Id,"Unexpected dialog owner");
                            testedWindow=window;
                            if(ticks<=4)SetWindowPos(window,IntPtr.Zero,-25000,-25000,0,0,0x15);
                            if(ticks<10||submitted)return;
                            ExplorerPicker.IItem current=null;
                            try {
                                dialog.GetFolder(out current);
                                if(current==null)return;
                                string actual;current.GetDisplayName(0x80058000,out actual);
                                if(!String.Equals(folder,actual,StringComparison.OrdinalIgnoreCase))return;
                                checkedPath=true;
                            } finally {if(current!=null)Marshal.ReleaseComObject(current);}
                            if(select==null){timer.Stop();cancel();return;}
                            if(cad)dialog.SetFileName(Path.GetFileName(select));
                            var ok=GetDlgItem(window,1);
                            Check(ok!=IntPtr.Zero&&PostMessage(window,0x111,new IntPtr(1),ok),"Could not confirm the test dialog");
                            submitted=true;
                        } catch(Exception ex){timer.Stop();problem=ex.Message;cancel();}
                    };
                    timer.Start();
                    int hr=dialog.Show(owner.Handle);
                    timer.Stop();
                    Check(problem=="",problem);Check(checkedPath,"Windows did not open the selected directory");
                    string result=ExplorerPicker.ReadResult(dialog,hr,purpose);
                    Check(String.Equals(result,select,StringComparison.OrdinalIgnoreCase),"Unexpected selection "+result);
                }
                Console.WriteLine("PASS Explorer {0} {1} in isolated project",purpose,select==null?"cancel":"accept");
            } finally {Marshal.ReleaseComObject(dialog);}
        }
        [STAThread] public static int Main() {
            using(var timeout=new System.Threading.Timer(_=>Environment.Exit(3),null,30000,System.Threading.Timeout.Infinite))
            try {return RunCases();}catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
        static int RunCases(){
            Application.EnableVisualStyles();
            string dir=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"picker-"+Guid.NewGuid().ToString("N"),"底盘总装")).FullName;
            string part=Path.Combine(dir,"底盘.sldasm");
            File.WriteAllText(part,"test fixture");
            string step=Path.Combine(dir,"底盘.STP");
            File.WriteAllText(step,"step fixture");
            string original=Environment.CurrentDirectory;
            using(var owner=new Form {ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-25000,-25000),Opacity=0}) {
                Exercise(owner,dir,ExplorerPicker.Purpose.Shared,null);
                Exercise(owner,dir,ExplorerPicker.Purpose.Project,dir);
                Exercise(owner,dir,ExplorerPicker.Purpose.Cad,part);
                Exercise(owner,dir,ExplorerPicker.Purpose.Cad,step);
            }
            Check(Environment.CurrentDirectory==original&&File.ReadAllText(part)=="test fixture"&&File.ReadAllText(step)=="step fixture"&&Directory.GetFileSystemEntries(dir).Length==2,"Picker changed source");
            Console.WriteLine("PASS Explorer navigation, path, file filter, cancellation and unchanged source");
            return 0;
        }
    }
}
