using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace PartTree {
    // Bounded, top-level metadata only. Opening a directory must not trigger
    // a recursive comparison, a content read, a registration or a NAS write.
    internal sealed class LocationPreview {
        internal const int Limit=500;
        public string root,name,parent,selected,sample;
        public bool shared,adjusted,truncated;
        public int parts,assemblies,drawings,exchange,other,folders;
        public string[] children;

        static bool IsFolder(FileAttributes flags) {
            return (flags&FileAttributes.Directory)!=0;
        }
        static bool Available(FileAttributes flags) {
            return (flags&(FileAttributes.ReparsePoint|FileAttributes.Offline))==0;
        }
        static string Parent(string root) {
            var parent=Directory.GetParent(root);
            if(parent==null)return null;
            try {return NasSettings.Normalize(parent.FullName);}
            catch(InvalidDataException){return null;}
        }
        internal static LocationPreview Read(Store store,string input,CancellationToken stop) {
            stop.ThrowIfCancellationRequested();
            var view=new LocationPreview();
            string path=(input??"").Trim().Trim('"').TrimEnd('\\','/');
            if(String.Equals(Path.GetFileName(path),"PartTree-v1",StringComparison.OrdinalIgnoreCase)) {
                path=Path.GetDirectoryName(path);
                view.adjusted=true;
            }
            path=NasSettings.Normalize(path);
            store.CheckSource(path,null);
            FileAttributes flags;
            try {flags=File.GetAttributes(path);}
            catch(Exception e) {
                if(!(e is IOException||e is UnauthorizedAccessException))throw;
                throw new IOException("找不到该位置或没有读取权限，请核对路径和共享盘连接。");
            }
            if(!Available(flags))throw new IOException("请选择可用的普通目录或已保存的 CAD 文件。");
            if(!IsFolder(flags)){
                if(!Store.Cad(path))throw new IOException("请选择 SolidWorks、STEP、IGES 等 CAD 文件或工程文件夹。");
                view.selected=Path.GetFileName(path);
                path=NasSettings.Normalize(Path.GetDirectoryName(path));
                store.CheckSource(path,null);
                if(!Available(File.GetAttributes(path)))throw new IOException("请选择实际的工程文件夹。");
            }
            view.root=path;view.name=NasSettings.Name(path);view.parent=Parent(path);
            var rows=new List<string>();
            string firstAssembly=null,firstPart=null,firstDrawing=null,firstExchange=null,firstOther=null;
            int seen=0;
            foreach(var item in new DirectoryInfo(path).EnumerateFileSystemInfos()) {
                stop.ThrowIfCancellationRequested();
                if(++seen>Limit){view.truncated=true;break;}
                if(!Available(item.Attributes))continue;
                if(item is DirectoryInfo){
                    if(item.Name.Equals("PartTree-v1",StringComparison.OrdinalIgnoreCase)){view.shared=true;continue;}
                    if(!Store.Include(item))continue;
                    rows.Add(item.Name);
                } else if(Store.Include(item)){
                    if(!Store.Cad(item.Name)){ view.other++;if(firstOther==null)firstOther=item.Name;continue; }
                    switch(item.Extension.ToLowerInvariant()){
                        case ".sldasm":view.assemblies++;if(firstAssembly==null)firstAssembly=item.Name;break;
                        case ".sldprt":view.parts++;if(firstPart==null)firstPart=item.Name;break;
                        case ".slddrw":view.drawings++;if(firstDrawing==null)firstDrawing=item.Name;break;
                        default:view.exchange++;if(firstExchange==null)firstExchange=item.Name;break;
                    }
                }
            }
            if(view.truncated&&!view.shared){
                var partTree=new DirectoryInfo(Path.Combine(path,"PartTree-v1"));
                view.shared=partTree.Exists&&Available(partTree.Attributes);
            }
            view.sample=view.selected??firstAssembly??firstPart??firstDrawing??firstExchange??firstOther;
            view.folders=rows.Count;
            view.children=rows.OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase).ToArray();
            return view;
        }
    }
}
