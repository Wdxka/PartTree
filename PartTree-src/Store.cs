using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PartTree {
    // File identity and NTFS change time survive a user-visible timestamp
    // being restored. The handle requests only metadata, never a write lock.
    static class CadStamp {
        [StructLayout(LayoutKind.Sequential)]
        struct Info {
            public uint attributes,createdLo,createdHi,accessedLo,accessedHi,writtenLo,writtenHi,
                volume,sizeHi,sizeLo,links,indexHi,indexLo;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Basic { public long created,accessed,written,changed; public uint attributes; }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle,out Info info);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle handle,int kind,out Basic info,int bytes);
        internal const FileAttributes UnsafeAttributes=FileAttributes.ReparsePoint|FileAttributes.Directory|FileAttributes.ReadOnly|FileAttributes.Offline|FileAttributes.Temporary;
        internal static string Read(string path,bool writable,out long length,bool singleLink=false) {
            // FILE_READ_ATTRIBUTES, share read/write/delete, OPEN_EXISTING, OPEN_REPARSE_POINT
            using(var f=CreateFile(path,0x80,7,IntPtr.Zero,3,0x00200000,IntPtr.Zero)) {
                Info i;Basic b;
                if(f.IsInvalid||!GetFileInformationByHandle(f,out i)||!GetFileInformationByHandleEx(f,0,out b,Marshal.SizeOf(typeof(Basic))))
                    throw new IOException("无法确认工作文件状态，请核对权限和文件位置。");
                var flags=(FileAttributes)i.attributes;
                if(singleLink&&i.links!=1)throw new IOException("本机存档含有硬链接，请先检查文件。");
                if((flags&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)
                    throw new IOException("发现链接或云占位文件，无法保证快照完整。");
                if(writable && ((flags&UnsafeAttributes)!=0||i.links!=1||b.changed<=0))
                    throw new IOException("只读、链接、占位文件或不可靠的时间戳，已禁止写回。");
                length=((long)i.sizeHi<<32)|i.sizeLo;
                return String.Join("-",i.volume,i.indexHi,i.indexLo,b.created,b.written,b.changed,length);
            }
        }
    }

    // The renderer only gets opaque folder handles. All output paths are chosen
    // by the native picker and restores always go into a fresh subdirectory.
    sealed partial class Store {
        public class Entry { public string p, h; public long size; }
        readonly string home, objects, manifests, index, registry;
        readonly Dictionary<string,string> roots;
        public static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 67108864, RecursionLimit = 100 }; }
        // CAD types drive picking and presentation. Project content can also
        // include ordinary supporting files, never automatic SW writes.
        internal static readonly Dictionary<string,string> CadFormats=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {".sldprt","PRT"},{".sldasm","ASM"},{".slddrw","DRW"},
            {".step","STEP"},{".stp","STEP"},{".stpz","STEP"},{".stepz","STEP"},
            {".stpx","STEP"},{".stpxz","STEP"},{".p21","STEP"},
            {".igs","IGES"},{".iges","IGES"},
            {".x_t","Parasolid"},{".x_b","Parasolid"},{".xmt_txt","Parasolid"},{".xmt_bin","Parasolid"},
            {".sat","ACIS"},{".sab","ACIS"},{".jt","JT"},
            {".stl","STL"},{".3mf","3MF"},{".dxf","DXF"},{".dwg","DWG"}
        };
        internal static string CadPatterns(params string[] formats) {
            return String.Join(";",CadFormats.Where(x=>formats.Length==0||formats.Contains(x.Value)).Select(x=>"*"+x.Key));
        }
        internal static bool SwDocument(string path) {
            if(!Cad(path))return false;
            string kind=CadFormats[Path.GetExtension(path)];
            return kind=="PRT"||kind=="ASM"||kind=="DRW";
        }
        public Store(string root) {
            home = root;
            objects = Path.Combine(home,"objects");
            manifests = Path.Combine(home,"manifests");
            index = Path.Combine(home,"projects.json");
            registry = Path.Combine(home,"folders.json");
            Directory.CreateDirectory(objects);
            Directory.CreateDirectory(manifests);
            roots = File.Exists(registry) ? Json().Deserialize<Dictionary<string,string>>(File.ReadAllText(registry)) : new Dictionary<string,string>();
        }
        public string Load() { return File.Exists(index) ? File.ReadAllText(index) : ""; }
        public void Save(string content) {
            if (Json().DeserializeObject(content) == null) throw new InvalidDataException("缺少项目数据。");
            Atomic(index,content);
        }
        internal static void Atomic(string file, string data) {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using(var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                    var bytes = Program.Utf.GetBytes(data);
                    f.Write(bytes, 0, bytes.Length);
                    f.Flush(true);
                }
                if (!File.Exists(file)) { File.Move(temp,file);return; }
                // A short-lived reader of either name can prevent Windows
                // ReplaceFile from rotating the backup (including error 1175).
                // Retry only the atomic operation while both inputs remain.
                // Never delete the old file or fall back to an in-place write.
                for(int attempt=0;;attempt++) {
                    try { File.Replace(temp,file,file+".bak",true);return; }
                    catch(Exception error) {
                        int code=error.HResult&0xffff;
                        if(attempt>=5||!(error is IOException||error is UnauthorizedAccessException)||
                            (code!=32&&code!=33&&code!=1175&&code!=5)||!File.Exists(file)||!File.Exists(temp))throw;
                        System.Threading.Thread.Sleep(20*(attempt+1));
                    }
                }
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        static string DirPath(string dir) { return Path.GetFullPath(dir).TrimEnd('\\') + "\\"; }
        static bool Inside(string candidate,string parent) { return DirPath(candidate).StartsWith(DirPath(parent), StringComparison.OrdinalIgnoreCase); }
        public string LocalFolder(string dir) {
            var full = DirPath(dir);
            if (full.StartsWith(@"\\") || new DriveInfo(Path.GetPathRoot(full)).DriveType == DriveType.Network)
                throw new IOException("当前为本地测试版，请选择本机上的工作副本。");
            if (full.Length <= 3) throw new IOException("请选择项目文件夹，不能使用整个磁盘。");
            for (var info = new DirectoryInfo(full); info != null; info = info.Parent) {
                if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("目录不可用或属于链接目录，请改用本地普通文件夹。");
            }
            if (Inside(full,home) || Inside(home,full)) throw new IOException("请在 PartTree 数据目录之外选择项目文件夹。");
            return full.TrimEnd('\\');
        }
        public string Register(string full) {
            full = LocalFolder(full);
            foreach (var item in roots) if (String.Equals(item.Value,full,StringComparison.OrdinalIgnoreCase)) return item.Key;
            var id = Guid.NewGuid().ToString("N");
            roots.Add(id,full);
            try { Atomic(registry,Json().Serialize(roots)); }
            catch { roots.Remove(id); throw; }
            return id;
        }
        public string Folder(string token) {
            string dir;
            if(!roots.TryGetValue(token,out dir)) throw new IOException("工作目录未登记。");
            return LocalFolder(dir);
        }
        internal static bool Cad(string rel) {
            var name = Path.GetFileName(rel);
            return !String.IsNullOrEmpty(name)&&!name.StartsWith("~")&&!name.StartsWith(".")&&CadFormats.ContainsKey(Path.GetExtension(name));
        }
        // An engineering project may include BOMs, supplier formats and
        // extensionless files. Skip transient/private sidecars and files that
        // would be executable on Windows when restored from an untrusted NAS.
        static readonly HashSet<string> ExcludedExtensions=new HashSet<string>(
            (".tmp .temp .bak .swp .swo .lock .lck .partial .crdownload .part .dwl .dwl2 .slderr "+
             ".exe .com .dll .sys .ocx .cpl .scr .msi .msp .msu .mst .pif .cmd .bat .ps1 .psm1 .psd1 .psc1 "+
             ".vbs .vbe .js .jse .wsf .wsh .wsc .hta .jar .reg .inf .lnk .url .scf .library-ms .search-ms "+
             ".chm .application .appref-ms .gadget .sldswp .swp .swb .pem .pfx .key .p12").Split(' '),StringComparer.OrdinalIgnoreCase);
        internal static bool ProjectFolder(string name) {
            return !String.IsNullOrEmpty(name)&&!name.StartsWith(".")&&!name.StartsWith("~")&&
                !name.EndsWith(".partial",StringComparison.OrdinalIgnoreCase)&&
                !name.Equals("PartTree-v1",StringComparison.OrdinalIgnoreCase)&&
                !name.Equals("$RECYCLE.BIN",StringComparison.OrdinalIgnoreCase)&&
                !name.Equals("System Volume Information",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool ProjectFile(string relative) {
            if(String.IsNullOrEmpty(relative))return false;
            string name=Path.GetFileName(relative);
            if(String.IsNullOrEmpty(name)||name.StartsWith(".")||name.StartsWith("~")||name.EndsWith("~")||
                name.Equals("desktop.ini",StringComparison.OrdinalIgnoreCase)||name.Equals("thumbs.db",StringComparison.OrdinalIgnoreCase)||
                name.Equals("autorun.inf",StringComparison.OrdinalIgnoreCase)||ExcludedExtensions.Contains(Path.GetExtension(name)))return false;
            if(name!=relative) {
                var parts=relative.Split('\\','/');
                for(int i=0;i<parts.Length-1;i++)if(!ProjectFolder(parts[i]))return false;
            }
            return true;
        }
        internal static bool Include(FileSystemInfo item) {
            if((item.Attributes&(FileAttributes.System|FileAttributes.Hidden|FileAttributes.Temporary))!=0)return false;
            return item is DirectoryInfo?ProjectFolder(item.Name):ProjectFile(item.Name);
        }
        static void ListProject(DirectoryInfo dir, int prefix, List<Entry> all) {
            foreach (var item in dir.GetFileSystemInfos()) {
                if(!Include(item))continue;
                if ((item.Attributes & (FileAttributes.ReparsePoint|FileAttributes.Offline)) != 0)
                    throw new IOException("发现链接或云占位文件，无法保证快照完整。请检查 " + item.FullName);
                if (item is DirectoryInfo) ListProject((DirectoryInfo)item,prefix,all);
                else {
                    long length;
                    string stamp=CadStamp.Read(item.FullName,false,out length);
                    all.Add(new Entry { p=item.FullName.Substring(prefix),size=length,h=stamp });
                }
            }
        }
        static List<Entry> Enumerate(string dir) {
            var list = new List<Entry>();
            ListProject(new DirectoryInfo(dir),DirPath(dir).Length,list);
            list.Sort((a,b) => StringComparer.Ordinal.Compare(a.p,b.p));
            return list;
        }
        static string Digest(string path,Action<long> progress=null,CancellationToken stop=default(CancellationToken)) {
            using(var f=File.OpenRead(path))return TransferProgress.Digest(f,progress,stop);
        }
        static void CheckId(string id) {
            if (id == null || !Regex.IsMatch(id,@"\A[a-f0-9]{64}\z")) throw new InvalidDataException("版本标识无效。");
        }
        Store fallback;
        internal string ObjectPath(string hash) {
            CheckId(hash);
            if(fallback!=null){
                string existing=fallback.ObjectPath(hash);
                if(File.Exists(existing))return existing;
            }
            return Path.Combine(objects,hash.Substring(0,2),hash);
        }

        // A single upload is prepared beside the live vault on the same
        // volume. Existing content is verified in place. New bytes, the
        // manifest and unreferenced Git objects stay private until success.
        internal sealed class UploadStage:IDisposable {
            readonly Store live;
            readonly string path;
            internal readonly Store content;
            internal readonly string scratch;
            internal UploadStage(Store store,string token) {
                live=store;
                var source=store.Folder(token);
                path=Path.Combine(live.home,"upload-"+Guid.NewGuid().ToString("N"));
                if(Directory.Exists(path))throw new IOException("上传暂存目录已被占用。");
                content=new Store(path){fallback=store};
                content.roots.Add(token,source);
                scratch=Directory.CreateDirectory(Path.Combine(path,"git")).FullName;
            }
            // Only move new, immutable objects. Never replace an existing file.
            internal void Promote(string key,string repo) {
                foreach(var e in content.Files(key).GroupBy(x=>x.h).Select(g=>g.First())){
                    var from=content.ObjectPath(e.h);
                    var to=live.ObjectPath(e.h);
                    if(from==to)continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.Move(from,to);
                }
                string manifest=Path.Combine(live.manifests,key+".json");
                if(File.Exists(manifest))live.Manifest(key);
                else File.Move(Path.Combine(content.manifests,key+".json"),manifest);
                var objects=Path.Combine(repo,"objects");
                foreach(var prefix in new DirectoryInfo(scratch).GetDirectories()){
                    if(!Regex.IsMatch(prefix.Name,@"\A[0-9a-f]{2}\z")||(prefix.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                    string dir=Path.Combine(objects,prefix.Name);
                    Directory.CreateDirectory(dir);
                    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("Git 对象目录不能为链接。");
                    foreach(var file in prefix.GetFiles()){
                        if(!Regex.IsMatch(file.Name,@"\A[0-9a-f]{38}\z")||(file.Attributes&FileAttributes.ReparsePoint)!=0)
                            throw new IOException("Git 暂存对象无效。");
                        string target=Path.Combine(dir,file.Name);
                        if(!File.Exists(target))File.Move(file.FullName,target);
                    }
                }
            }
            void Clear(DirectoryInfo dir) {
                if(!Inside(dir.FullName,path)||(dir.Attributes&FileAttributes.ReparsePoint)!=0)return;
                foreach(var item in dir.GetFileSystemInfos()){
                    if((item.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                    if(item is DirectoryInfo)Clear((DirectoryInfo)item);
                    else {
                        if((item.Attributes&FileAttributes.ReadOnly)!=0)item.Attributes&=~FileAttributes.ReadOnly;
                        item.Delete();
                    }
                }
                dir.Delete(false);
            }
            public void Dispose() {
                try { Clear(new DirectoryInfo(path)); }
                catch(IOException) { /* A temporarily locked scratch file is never a version. */ }
                catch(UnauthorizedAccessException) { }
            }
        }
        internal long FilesHashed {get; private set;}
        string ReadContent(string file,long size,bool save,TransferProgress.Batch batch) {
            // SolidWorks keeps an open write handle even after a successful
            // Ctrl+S. Do not lock it out of the next save or rename.
            using (var f = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,131072,FileOptions.SequentialScan)) {
                if (f.Length != size || (save && size == 0 && Cad(file))) throw new IOException("文件正在保存或为空，稍后重试。 " + file);
                FilesHashed++;
                var hash=TransferProgress.Digest(f,batch.Pass("读取文件",0,save?1.0/3:1));
                if(!save)return hash;
                var dst = ObjectPath(hash);
                if (File.Exists(dst)) {
                    if (new FileInfo(dst).Length != size || Digest(dst,batch.Pass("校验已有内容",1.0/3,1)) != hash) throw new InvalidDataException("本地存档校验失败。 " + file);
                    return hash;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                var temp = dst + ".tmp-" + Guid.NewGuid().ToString("N");
                try {
                    f.Position = 0;
                    using (var output = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        TransferProgress.Copy(f,output,batch.Pass("写入本机",1.0/3,2.0/3));output.Flush(true);
                    }
                    if(Digest(temp,batch.Pass("回读校验",2.0/3,1)) != hash) throw new IOException("文件写入校验失败。");
                    try { File.Move(temp,dst); }
                    catch(IOException) { if (!File.Exists(dst) || Digest(dst)!=hash) throw; }
                } finally { if (File.Exists(temp)) File.Delete(temp); }
                return hash;
            }
        }
        public string Snapshot(string token) {
            return Snapshot(token,null,null);
        }
        internal string Snapshot(string token,Func<Entry,string> reuse,Action<Entry,string> remember,TransferProgress progress=null) {
            List<Entry> files;
            return Measure(token,true,out files,reuse,remember,progress);
        }
        // Inspection computes exactly the identity an upload would have. It
        // must not create objects, manifests, Git refs or even a temp file.
        internal object Inspect(string token,string previous,Func<Entry,string> reuse=null,Action<Entry,string> remember=null,TransferProgress progress=null) {
            List<Entry> files;
            string key=Measure(token,false,out files,reuse,remember,progress);
            return Changes(previous,key,files);
        }
        internal bool Matches(string token,string key,TransferProgress progress=null) {
            List<Entry> files;
            return Measure(token,false,out files,null,null,progress)==key;
        }
        string Measure(string token,bool save,out List<Entry> list,Func<Entry,string> reuse,Action<Entry,string> remember,TransferProgress progress) {
            var dir = Folder(token);
            TransferProgress.Status(progress,"正在统计工作目录");
            list = Enumerate(dir);
            var batch=new TransferProgress.Batch(progress,save?"准备并校验本机存档":"核对工作目录",list);
            if (save&&list.Count==0) throw new IOException("工作目录为空，暂不能上传空版本。原有版本已保留。");
            var serializer = Json();
            var before = serializer.Serialize(list);
            foreach(var item in list) {
                batch.Start(item);
                string hash=reuse==null?null:reuse(item);
                if(hash==null)hash=ReadContent(Path.Combine(dir,item.p),item.size,save,batch);
                if(remember!=null)remember(item,hash);
                item.h=hash;
            }
            if (before != serializer.Serialize(Enumerate(dir))) throw new IOException("保存期间工作目录发生了变化，请重试。");
            var body = serializer.Serialize(list);
            var key = Program.Hash(Program.Utf.GetBytes(body));
            if(save){
                var file = Path.Combine(manifests,key + ".json");
                if (!File.Exists(file)) Atomic(file,body);
                else if (Digest(file) != key) throw new IOException("已有版本清单损坏。");
            }
            batch.Finish();
            return key;
        }
        public string Manifest(string key) {
            CheckId(key);
            var bytes = File.ReadAllBytes(Path.Combine(manifests,key + ".json"));
            if (Program.Hash(bytes) != key) throw new IOException("版本清单校验失败。");
            return Program.Utf.GetString(bytes);
        }
        public List<Entry> Files(string key) {
            if(String.IsNullOrEmpty(key)) return new List<Entry>();
            return Json().Deserialize<List<Entry>>(Manifest(key));
        }
        public object Capture(string token,string previous,string expected=null,TransferProgress progress=null) {
            var key = Snapshot(token,null,null,progress);
            if(expected!=null&&expected!=key)throw new IOException("接收副本与共享版本不一致。请核对文件后重新取出。");
            return Changes(previous,key);
        }
        internal object Changes(string previous,string key) {
            return Changes(previous,key,Files(key));
        }
        internal object Changes(string previous,string key,List<Entry> files) {
            var old = Files(previous).ToDictionary(e => e.p, e => e.h);
            var changes = new List<object>();
            foreach(var f in files) {
                string h;
                if(!old.TryGetValue(f.p,out h)) changes.Add(new { p = f.p, op = "新增", size = f.size });
                else if (h != f.h) changes.Add(new { p = f.p, op = "修改", size = f.size });
                old.Remove(f.p);
            }
            foreach(var p in old.Keys) changes.Add(new { p, op = "移除" });
            return new { key, count = files.Count, bytes = files.Sum(f => f.size), hasSw = files.Any(f=>SwDocument(f.p)), changes };
        }
        internal string OutputFolder(string target) {
            var dest = LocalFolder(target);
            if (roots.Values.Any(w => Inside(dest,w))) throw new IOException("请选在已登记的工作目录之外，以免副本被重复收录。");
            return dest;
        }
        public string Restore(string key,string target,List<Entry> gitFiles=null, Func<Entry,string> source=null,CancellationToken stop=default(CancellationToken),
                TransferProgress progress=null,string stage=null) {
            var dest = OutputFolder(target);
            var list = gitFiles ?? Files(key);
            if (list.Count == 0) throw new IOException("此版本没有文件。");
            string name = "PartTree-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0,8);
            var final = Path.Combine(dest,name);
            var temp = final + ".partial";
            if (Directory.Exists(temp) || Directory.Exists(final)) throw new IOException("目标文件夹已存在，请重试。");
            Directory.CreateDirectory(temp);
            try {
                var batch=new TransferProgress.Batch(progress,stage??(source==null?"取出工作副本":"从 NAS 下载副本"),list);
                foreach(var entry in list) {
                    stop.ThrowIfCancellationRequested();
                    batch.Start(entry);
                    var path = Path.GetFullPath(Path.Combine(temp,entry.p));
                    if (!path.StartsWith(DirPath(temp),StringComparison.OrdinalIgnoreCase) || entry.p.Contains(":") || Path.IsPathRooted(entry.p) || !ProjectFile(entry.p))
                        throw new InvalidDataException("版本中存在无效路径。");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using(var input=File.OpenRead(source==null?ObjectPath(entry.h):source(entry))) {
                        if(input.Length!=entry.size)throw new IOException("副本校验失败。文件大小已变化。"+entry.p);
                        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072))
                            TransferProgress.Copy(input,output,batch.Pass(source==null?"复制文件":"下载文件",0,.5),stop);
                    }
                    if (Digest(path,batch.Pass("回读校验",.5,1),stop) != entry.h)throw new IOException("副本校验失败。 " + entry.p);
                }
                stop.ThrowIfCancellationRequested();
                // Explorer and file indexers may briefly hold a newly written
                // child without FILE_SHARE_DELETE. Retry only the final rename
                // of this operation's own verified, uniquely named directory.
                for(int attempt=0;;attempt++) {
                    stop.ThrowIfCancellationRequested();
                    try { Directory.Move(temp,final);break; }
                    catch(Exception ex) {
                        int code=ex.HResult&0xffff;
                        if(!(ex is IOException||ex is UnauthorizedAccessException)||attempt>=6||
                           (code!=5&&code!=32&&code!=33)||Directory.Exists(final)||File.Exists(final)||
                           !Directory.Exists(temp)||(File.GetAttributes(temp)&FileAttributes.ReparsePoint)!=0)throw;
                        if(stop.WaitHandle.WaitOne(20<<attempt))stop.ThrowIfCancellationRequested();
                    }
                }
                batch.Finish();
                return final;
            } catch(OperationCanceledException){throw;}
            catch (Exception ex) { throw new IOException("取出未完成，原文件未改动。未完成的副本位于 " + temp + "。 " + ex.Message); }
        }
    }
}
