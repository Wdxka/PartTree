using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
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
        static readonly string[] types = { ".sldprt",".sldasm",".slddrw" };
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
            return !name.StartsWith("~") && !name.StartsWith(".") && types.Contains(Path.GetExtension(name).ToLowerInvariant());
        }
        static void ListCad(DirectoryInfo dir, int prefix, List<Entry> all) {
            foreach (var item in dir.GetFileSystemInfos()) {
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) {
                    if (item is DirectoryInfo || Cad(item.Name)) throw new IOException("发现链接或云占位文件，无法保证快照完整。请检查 " + item.FullName);
                    continue;
                }
                if (item is DirectoryInfo) ListCad((DirectoryInfo)item,prefix,all);
                else if (Cad(item.Name)) {
                    long length;
                    string stamp=CadStamp.Read(item.FullName,false,out length);
                    all.Add(new Entry { p=item.FullName.Substring(prefix),size=length,h=stamp });
                }
            }
        }
        static List<Entry> Enumerate(string dir) {
            var list = new List<Entry>();
            ListCad(new DirectoryInfo(dir),DirPath(dir).Length,list);
            list.Sort((a,b) => StringComparer.Ordinal.Compare(a.p,b.p));
            return list;
        }
        static string Sha(Stream stream) {
            using(var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        static string Digest(string path) { using (var f = File.OpenRead(path)) return Sha(f); }
        static void CheckId(string id) {
            if (id == null || !Regex.IsMatch(id,@"\A[a-f0-9]{64}\z")) throw new InvalidDataException("版本标识无效。");
        }
        internal string ObjectPath(string hash) { CheckId(hash); return Path.Combine(objects,hash.Substring(0,2),hash); }
        internal long FilesHashed {get; private set;}
        string Put(string file, long size) {
            // SolidWorks keeps an open write handle even after a successful
            // Ctrl+S. Do not lock it out of the next save or rename.
            using (var f = new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,131072,FileOptions.SequentialScan)) {
                if (f.Length != size || size == 0) throw new IOException("文件正在保存或为空，稍后重试。 " + file);
                FilesHashed++;
                var hash = Sha(f);
                var dst = ObjectPath(hash);
                if (File.Exists(dst)) {
                    if (new FileInfo(dst).Length != size || Digest(dst) != hash) throw new InvalidDataException("本地存档校验失败。 " + file);
                    return hash;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                var temp = dst + ".tmp-" + Guid.NewGuid().ToString("N");
                try {
                    f.Position = 0;
                    using (var output = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { f.CopyTo(output); output.Flush(true); }
                    if(Digest(temp) != hash) throw new IOException("文件写入校验失败。");
                    try { File.Move(temp,dst); }
                    catch(IOException) { if (!File.Exists(dst) || Digest(dst)!=hash) throw; }
                } finally { if (File.Exists(temp)) File.Delete(temp); }
                return hash;
            }
        }
        public string Snapshot(string token) {
            return Snapshot(token,null,null);
        }
        internal string Snapshot(string token,Func<Entry,string> reuse,Action<Entry,string> remember) {
            var dir = Folder(token);
            var list = Enumerate(dir);
            if (list.Count == 0) throw new IOException("没有可记录的 SolidWorks 零件、装配体或工程图。原有版本已保留。");
            var serializer = Json();
            var before = serializer.Serialize(list);
            foreach(var item in list) {
                string hash=reuse==null?null:reuse(item);
                if(hash==null)hash=Put(Path.Combine(dir,item.p),item.size);
                if(remember!=null)remember(item,hash);
                item.h=hash;
            }
            if (before != serializer.Serialize(Enumerate(dir))) throw new IOException("保存期间工作目录发生了变化，请重试。");
            var body = serializer.Serialize(list);
            var key = Program.Hash(Program.Utf.GetBytes(body));
            var file = Path.Combine(manifests,key + ".json");
            if (!File.Exists(file)) Atomic(file,body);
            else if (Digest(file) != key) throw new IOException("已有版本清单损坏。");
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
        public object Capture(string token,string previous,string expected=null) {
            var key = Snapshot(token);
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
                if(!old.TryGetValue(f.p,out h)) changes.Add(new { p = f.p, op = "新增" });
                else if (h != f.h) changes.Add(new { p = f.p, op = "修改" });
                old.Remove(f.p);
            }
            foreach(var p in old.Keys) changes.Add(new { p, op = "移除" });
            return new { key, count = files.Count, bytes = files.Sum(f => f.size), changes };
        }
        internal string OutputFolder(string target) {
            var dest = LocalFolder(target);
            if (roots.Values.Any(w => Inside(dest,w))) throw new IOException("请选在已登记的工作目录之外，以免副本被重复收录。");
            return dest;
        }
        public string Restore(string key,string target,List<Entry> gitFiles=null, Action<Entry,string> externalCopy=null,System.Threading.CancellationToken stop=default(System.Threading.CancellationToken)) {
            var dest = OutputFolder(target);
            var list = gitFiles ?? Files(key);
            if (list.Count == 0) throw new IOException("此版本没有文件。");
            string name = "PartTree-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0,8);
            var final = Path.Combine(dest,name);
            var temp = final + ".partial";
            if (Directory.Exists(temp) || Directory.Exists(final)) throw new IOException("目标文件夹已存在，请重试。");
            Directory.CreateDirectory(temp);
            try {
                foreach(var entry in list) {
                    stop.ThrowIfCancellationRequested();
                    var path = Path.GetFullPath(Path.Combine(temp,entry.p));
                    if (!path.StartsWith(DirPath(temp),StringComparison.OrdinalIgnoreCase) || entry.p.Contains(":") || Path.IsPathRooted(entry.p) || !Cad(entry.p))
                        throw new InvalidDataException("版本中存在无效路径。");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    if(externalCopy==null)File.Copy(ObjectPath(entry.h),path,false);
                    else externalCopy(entry,path);
                    if (Digest(path) != entry.h) throw new IOException("副本校验失败。 " + entry.p);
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
                return final;
            } catch (Exception ex) { throw new IOException("取出未完成，原文件未改动。未完成的副本位于 " + temp + "。 " + ex.Message); }
        }
    }
}
