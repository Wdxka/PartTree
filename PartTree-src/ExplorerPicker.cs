using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PartTree {
    // Use the Windows Common Item Dialog even on .NET Framework 4.8, whose
    // FolderBrowserDialog still opens a desktop-only SHBrowseForFolder tree.
    internal static class ExplorerPicker {
        internal enum Purpose { Shared, Project, Cad, Upload, Local, Copy, Delivery }
        internal const uint Folders=0x20,FileSystem=0x40,NoDirectoryChange=0x8,PathExists=0x800,
            FileExists=0x1000,NoTestFile=0x10000,NoRecent=0x2000000;
        const int Cancelled=unchecked((int)0x800704C7);
        const uint FileSystemPath=0x80058000;
        const string Computer="::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        internal struct Filter {
            [MarshalAs(UnmanagedType.LPWStr)] public string name;
            [MarshalAs(UnmanagedType.LPWStr)] public string pattern;
            public Filter(string label,string extensions){name=label;pattern=extensions;}
        }
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IItem {
            void BindToHandler(IntPtr ctx,ref Guid bhid,ref Guid iid,out IntPtr result);
            void GetParent(out IItem parent);
            void GetDisplayName(uint type,[MarshalAs(UnmanagedType.LPWStr)]out string name);
            void GetAttributes(uint mask,out uint flags);
            void Compare(IItem other,uint hint,out int order);
        }
        [ComImport,Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        class FileOpenDialog {}
        [ComImport,Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IDialog {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count,[MarshalAs(UnmanagedType.LPArray,SizeParamIndex=0)]Filter[] filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events,out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IItem item);
            void SetFolder(IItem item);
            void GetFolder(out IItem item);
            void GetCurrentSelection(out IItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)]string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)]out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string text);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)]string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)]string text);
            void GetResult(out IItem item);
            void AddPlace(IItem item,uint placement);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)]string ext);
            void Close(int result);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IItem item);

        internal static string Title(Purpose purpose) {
            switch(purpose) {
                case Purpose.Shared:return "选择 PartTree 共享根目录（包含 PartTree-v1 的文件夹）";
                case Purpose.Project:return "选择完整的 SolidWorks 工程文件夹";
                case Purpose.Cad:return "选取 SolidWorks、STEP 等 CAD 文件，定位所在文件夹";
                case Purpose.Upload:return "选择团队的 NAS 共享根目录";
                case Purpose.Local:return "选择本机 SolidWorks 工程文件夹";
                case Purpose.Delivery:return "选择交付包的保存位置（工作目录以外）";
                default:return "选择本机存放位置（将在其中新建独立工作副本）";
            }
        }
        internal static string ExistingFolder(string input) {
            // Only resolve an explicitly selected/entered filesystem location.
            // Never pass user-supplied shell names, URLs or relative paths to COM.
            if(String.IsNullOrWhiteSpace(input))return null;
            string path=input.Trim().Trim('"').Replace('/','\\');
            if(path.Length>1024||path.StartsWith(@"\\?\")||path.StartsWith(@"\\.\")||
               !(path.StartsWith(@"\\")||(path.Length>=3&&Char.IsLetter(path[0])&&path[1]==':'&&path[2]=='\\')))return null;
            try {
                path=Path.GetFullPath(path);
                if(path.StartsWith(@"\\")&&path.Trim('\\').Split('\\').Length<2)return null;
                if(Directory.Exists(path))return path;
                if(Store.Cad(path)&&File.Exists(path))return Path.GetDirectoryName(path);
            } catch(Exception e) {
                if(!(e is ArgumentException||e is IOException||e is NotSupportedException||e is UnauthorizedAccessException))throw;
            }
            return null;
        }
        static bool SetLocation(IDialog dialog,string path) {
            IItem item=null;Guid iid=typeof(IItem).GUID;
            try {
                if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item)<0||item==null)return false;
                dialog.SetFolder(item);return true;
            } catch(COMException){return false;}
            finally { if(item!=null)Marshal.ReleaseComObject(item); }
        }
        internal static IDialog Create(Purpose purpose,string existingFolder) {
            var dialog=(IDialog)new FileOpenDialog();
            bool cad=purpose==Purpose.Cad;
            try {
                uint flags;
                dialog.GetOptions(out flags);
                flags|=FileSystem|NoDirectoryChange|PathExists|NoRecent|NoTestFile;
                dialog.SetOptions(cad?(flags|FileExists)&~Folders:(flags|Folders)&~FileExists);
                if(cad) {
                    var types=new[]{
                        new Filter("支持的 CAD 文件",Store.CadPatterns()),
                        new Filter("STEP (*.step, *.stp 等)",Store.CadPatterns("STEP")),
                        new Filter("IGES / Parasolid / ACIS / JT",Store.CadPatterns("IGES","Parasolid","ACIS","JT")),
                        new Filter("STL / 3MF",Store.CadPatterns("STL","3MF")),
                        new Filter("DXF / DWG",Store.CadPatterns("DXF","DWG")),
                        new Filter("SolidWorks 文件",Store.CadPatterns("ASM","PRT","DRW")),
                        new Filter("装配体 (*.SLDASM)","*.sldasm"),
                        new Filter("零件 (*.SLDPRT)","*.sldprt"),
                        new Filter("工程图 (*.SLDDRW)","*.slddrw")
                    };
                    dialog.SetFileTypes((uint)types.Length,types);dialog.SetFileTypeIndex(1);
                }
                dialog.SetTitle(Title(purpose));
                dialog.SetOkButtonLabel(cad?"定位文件夹":purpose==Purpose.Copy||purpose==Purpose.Delivery?"选择此位置":"选择此文件夹");
                if(existingFolder==null||!SetLocation(dialog,existingFolder))SetLocation(dialog,Computer);
                return dialog;
            } catch {Marshal.ReleaseComObject(dialog);throw;}
        }
        internal static string ReadResult(IDialog dialog,int hr,Purpose purpose) {
            if(hr==Cancelled)return null;
            Marshal.ThrowExceptionForHR(hr);
            IItem item=null;
            try {
                dialog.GetResult(out item);
                string path;item.GetDisplayName(FileSystemPath,out path);
                if(String.IsNullOrWhiteSpace(path))throw new IOException("请选择可访问的磁盘或共享文件夹。");
                if(purpose==Purpose.Cad&&!Store.Cad(path))throw new IOException("请选择已保存的 SolidWorks、STEP、IGES 等 CAD 文件。");
                return path;
            } finally {if(item!=null)Marshal.ReleaseComObject(item);}
        }
        public static async Task<string> Pick(Form owner,Purpose purpose,string hint=null) {
            // Return to the WebView2 message loop before pumping modal shell
            // events. A disconnected share must not block creation of the picker.
            await Task.Yield();
            string start=null;
            if(!String.IsNullOrWhiteSpace(hint)) {
                var lookup=Task.Run(()=>ExistingFolder(hint));
                if(await Task.WhenAny(lookup,Task.Delay(1200))==lookup)start=await lookup;
            }
            if(owner.IsDisposed||!owner.IsHandleCreated)return null;
            IDialog dialog=null;
            try {
                dialog=Create(purpose,start);
                return ReadResult(dialog,dialog.Show(owner.Handle),purpose);
            } catch(COMException) {
                throw new IOException("Windows 文件选择窗口暂不可用，请检查路径和网络权限后重试。");
            } finally {if(dialog!=null)Marshal.ReleaseComObject(dialog);}
        }
    }
}
