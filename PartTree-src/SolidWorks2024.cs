using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace PartTree {
    // Only the dual interfaces used here, via IDispatch. IDs are from the 2024
    // type library. No SW runtime is loaded into PartTree or installed by it.
    [ComImport, Guid("83a33d22-27c5-11ce-bfd4-00400513bb57"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    interface SwApp2024 {
        [DispId(1)] object ActiveDoc { get; }
        [DispId(12)] string RevisionNumber();
        [DispId(44)] bool GetUserPreferenceToggle(int key);
        [DispId(45)] void SetUserPreferenceToggle(int key,bool value);
        [DispId(50)] int GetUserPreferenceIntegerValue(int key);
        [DispId(51)] bool SetUserPreferenceIntegerValue(int key,int value);
        [DispId(81)] object VersionHistory(string fileName);
        [DispId(119)] string GetUserPreferenceStringValue(int key);
        [DispId(166)] int GetProcessID();
        [DispId(228)] bool CommandInProgress { get; }
        [DispId(293)] void GetRunningCommandInfo(out int command,out string title,out bool active);
    }
    [ComImport, Guid("b90793fb-ef3d-4b80-a5c4-99959cdb6ceb"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    interface SwModel2024 {
        [DispId(65607)] string GetTitle();
        [DispId(65608)] string GetPathName();
        [DispId(65609)] int DocumentType();
        [DispId(65851)] bool IsEditingSelf();
        [DispId(65913)] bool IsOpenedViewOnly();
        [DispId(65914)] bool IsOpenedReadOnly();
        [DispId(65986)] bool GetSaveFlag();
        [DispId(66122)] int GetBlockingState();
        [DispId(66297)] bool Save3(int options,out int errors,out int warnings);
        [DispId(66306)] SwExtension2024 Extension { get; }
        [DispId(66308)] SwSketchManager2024 SketchManager { get; }
    }
    [ComImport, Guid("99f4d4af-f268-4ee1-8c55-041f7becf879"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    interface SwExtension2024 {
        [DispId(230)] int NeedsRebuild2 { get; }
        [DispId(234)] bool IsFutureVersion();
    }
    [ComImport, Guid("9ce9dace-e595-4d8f-b893-5ae4899517de"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    interface SwSketchManager2024 {
        [DispId(55)] object ActiveSketch { get; }
    }
    [ComImport, Guid("83a33d33-27c5-11ce-bfd4-00400513bb57"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    interface SwDrawing2024 {
        [DispId(146)] bool GetEditSheet();
        [DispId(190)] object ActiveDrawingView {get;}
        [DispId(216)] bool GetEditBlock();
        [DispId(275)] bool IsDetailingMode();
    }
    [ComImport, Guid("83a33d35-27c5-11ce-bfd4-00400513bb57"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    interface SwAssembly2024 {
        [DispId(115)] SwComponent2024 GetEditTargetComponent();
    }
    [ComImport, Guid("655d6f2a-5441-45d1-8cba-d35fb26988e4"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    interface SwComponent2024 {
        [DispId(121)] bool IsRoot();
    }

    sealed class SwRecovery {
        public bool enabled;
        public int interval,mode;
        public string directory;
        public bool Same(SwRecovery other) {
            return other!=null && enabled==other.enabled && mode==other.mode && interval==other.interval && directory==other.directory;
        }
        public SwRecovery Copy() { return (SwRecovery)MemberwiseClone(); }
    }
    sealed class SwDocument {
        internal string path;
        public string title,reason;
        public bool dirty;
        public int type;
    }
    sealed class SwDeferred : Exception {
        public SwDeferred(string reason):base(reason){}
    }
    interface ISwSession : IDisposable {
        string Session {get;}
        string Revision {get;}
        bool Busy();
        SwRecovery Preferences();
        void SetInterval(int value);
        void SetMode(int value);
        void SetEnabled(bool value);
        SwDocument Current(string target);
        bool CurrentFormat(string localFile);
        bool Save(string target,Action beforeWrite,out int errors,out int warnings);
    }

    // The complete lifetime of a connection is a single short-lived STA job.
    // No event sink, message filter, selection, activation or permanent RCW.
    sealed class SolidWorks2024 : ISwSession {
        const int AutoSaveEnable=319, AutoSaveInterval=3, AutoSaveIntervalMode=301, AutoSaveDirectory=53;
        const int SaveSilent=1;
        SwApp2024 app;
        SwModel2024 doc;
        public string Session {get;private set;}
        public string Revision {get;private set;}

        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
        static int SingleProcess(out string identity) {
            identity=null;
            int pid=0,session;
            using(var self=Process.GetCurrentProcess())session=self.SessionId;
            var all=Process.GetProcessesByName("SLDWORKS");
            try {
                foreach(var p in all) {
                    if(p.SessionId!=session)continue;
                    if(pid!=0)throw new IOException("发现多个 SOLIDWORKS 实例。为避免选错文件，请仅保留要连接的实例。");
                    pid=p.Id;
                    identity=pid+"-"+p.StartTime.ToUniversalTime().Ticks;
                }
            } finally { foreach(var p in all)p.Dispose(); }
            if(pid==0)throw new IOException("未检测到正在运行的 SOLIDWORKS 2024。请先打开 SW，再点读取。");
            return pid;
        }
        public SolidWorks2024() {
            if(Program.Testing)throw new InvalidOperationException("自测不连接真实 SW。");
            string identity;
            int pid=SingleProcess(out identity);
            try {
                app=(SwApp2024)Marshal.GetActiveObject("SldWorks.Application");
                if(app.GetProcessID()!=pid)throw new IOException("SW 连接与当前会话不一致，请重新读取。");
                Session=identity;
                Revision=app.RevisionNumber();
                if(String.IsNullOrEmpty(Revision)||!Revision.StartsWith("32.",StringComparison.Ordinal))
                    throw new IOException("本版仅连接 SOLIDWORKS 2024，请检查运行中的版本。");
            } catch { Dispose(); throw; }
        }
        public bool Busy() {
            string identity;
            int pid=SingleProcess(out identity);
            if(identity!=Session)throw new IOException("SW 会话已更换，请重新读取。");
            using(var p=Process.GetProcessById(pid)) {
                var handle=p.MainWindowHandle;
                if(handle==IntPtr.Zero||!IsWindowEnabled(handle))return true;
            }
            int command; string title; bool active;
            app.GetRunningCommandInfo(out command,out title,out active);
            return active || app.CommandInProgress;
        }
        public SwRecovery Preferences() {
            return new SwRecovery { enabled=app.GetUserPreferenceToggle(AutoSaveEnable),
                interval=app.GetUserPreferenceIntegerValue(AutoSaveInterval),
                mode=app.GetUserPreferenceIntegerValue(AutoSaveIntervalMode),
                directory=app.GetUserPreferenceStringValue(AutoSaveDirectory)??"" };
        }
        public void SetInterval(int value) {
            if(!app.SetUserPreferenceIntegerValue(AutoSaveInterval,value))throw new IOException("SW 未接受恢复间隔。");
        }
        public void SetMode(int value) {
            if(!app.SetUserPreferenceIntegerValue(AutoSaveIntervalMode,value))throw new IOException("SW 未接受恢复单位。");
        }
        public void SetEnabled(bool value) { app.SetUserPreferenceToggle(AutoSaveEnable,value); }
        static void Release(object value) {
            if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value);
        }
        static bool Exists(object value) {
            if(value==null)return false;
            Release(value);
            return true;
        }
        static string Guard(SwModel2024 model,int type) {
            if(type<1 || type>3)return "仅支持零件、装配体和工程图。";
            if(model.IsOpenedReadOnly() || model.IsOpenedViewOnly())return "只读或仅查看的文件不能写回。";
            if(model.GetBlockingState()!=0)return "SW 正在限制编辑，暂不写入。";
            if(type==2) {
                // SW 2024 returns the root component during ordinary assembly
                // editing. A non-null target alone does not imply in-context work.
                var target=((SwAssembly2024)model).GetEditTargetComponent();
                try {
                    if(!model.IsEditingSelf()||target==null||!target.IsRoot())
                        return "请确认当前正在编辑总装，并退出子件编辑。";
                } finally { Release(target); }
            }
            if(type==3) {
                // A drawing sheet always has an underlying sketch. Test the
                // drawing's actual editing modes instead of ActiveSketch.
                var drawing=(SwDrawing2024)model;
                if(drawing.IsDetailingMode())return "请先退出工程图的详图模式。";
                if(!drawing.GetEditSheet()||drawing.GetEditBlock()||Exists(drawing.ActiveDrawingView))
                    return "正在编辑图纸格式、图块或视图，请先回到图纸。";
            }
            var ext=model.Extension;
            try {
                if(ext.IsFutureVersion())return "文件来自更高版本的 SW。";
                if(ext.NeedsRebuild2!=0)return "模型需要重建，请在 SW 核对后重建。";
            } finally { Release(ext); }
            if(type==3)return "";
            var manager=model.SketchManager;
            try { if(Exists(manager.ActiveSketch))return "正在编辑草图，等待退出草图。"; }
            finally { Release(manager); }
            return "";
        }
        public SwDocument Current(string target) {
            Release(doc);doc=null;
            doc=(SwModel2024)app.ActiveDoc;
            if(doc==null)return new SwDocument {reason="SW 中还没有活动文档。"};
            var info=new SwDocument {path=doc.GetPathName()??""};
            if(target!=null&&!String.Equals(info.path,target,StringComparison.OrdinalIgnoreCase)) {
                info.reason="当前窗口为其他文档，未写入。";return info;
            }
            info.dirty=doc.GetSaveFlag();
            if(target!=null && !info.dirty)return info;
            info.type=doc.DocumentType();
            // Timed checks only need the target, dirty flag and type. The full
            // safety probe runs once, immediately before the actual Save3.
            if(target==null) {
                info.title=info.path==""?doc.GetTitle():Path.GetFileName(info.path);
                info.reason=info.path==""?"新文档请先在工作分支中手动保存一次。":Guard(doc,info.type);
            } else if(doc.GetBlockingState()!=0)info.reason="SW 暂时限制编辑，稍后再检查。";
            return info;
        }
        public bool CurrentFormat(string localFile) {
            var rows=app.VersionHistory(localFile) as Array;
            if(rows==null || rows.Rank!=1 || rows.Length==0)return false;
            // SOLIDWORKS 2024 on-disk major release code (not the COM revision).
            string version=Convert.ToString(rows.GetValue(rows.GetUpperBound(0))).Trim();
            return version=="17000" || version.StartsWith("17000[",StringComparison.Ordinal);
        }
        public bool Save(string target,Action beforeWrite,out int errors,out int warnings) {
            if(doc==null)throw new IOException("未找到待保存文档。");
            string reason=Guard(doc,doc.DocumentType());
            if(!String.IsNullOrEmpty(reason))throw new SwDeferred(reason);
            if(Busy())throw new SwDeferred("SW 命令或对话框仍在使用，稍后再检查。");
            var active=app.ActiveDoc;
            try {
                if(!Object.ReferenceEquals(active,doc) || !String.Equals(doc.GetPathName(),target,StringComparison.OrdinalIgnoreCase)
                    || !doc.GetSaveFlag())
                    throw new IOException("当前文档或编辑状态改变，本次未保存。");
                beforeWrite();
                // No SaveReferenced, SaveAs, forced rebuild, or SaveAll.
                bool ok=doc.Save3(SaveSilent,out errors,out warnings);
                return ok && !doc.GetSaveFlag() && String.Equals(doc.GetPathName(),target,StringComparison.OrdinalIgnoreCase);
            } finally { Release(active); }
        }
        public void Dispose() {
            Release(doc);doc=null;
            Release(app);app=null;
        }
    }
}
