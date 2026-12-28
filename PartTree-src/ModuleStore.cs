using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PartTree {
    internal static class ModuleStore {
        const string Folder="modules";
        const int MaxHtml=2*1024*1024;
        static readonly Regex Id=new Regex(@"\A[a-zA-Z][a-zA-Z0-9_-]{1,63}\z");
        sealed class Manifest { public string id {get;set;} public string name {get;set;} public string version {get;set;} public string entry {get;set;} public string description {get;set;} public string sha256 {get;set;} }
        public sealed class Item { public string id {get;set;} public string name {get;set;} public string version {get;set;} public string description {get;set;} public bool verified {get;set;} public bool bundled {get;set;} }
        public const string PreviewId="sw-preview";
        static string Root(string home){return Path.Combine(home,Folder);}
        static string Full(string root,string path){
            var value=Path.GetFullPath(path);var basePath=Path.GetFullPath(root).TrimEnd('\\')+"\\";
            if(!value.StartsWith(basePath,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("模块路径越界。");
            return value;
        }
        static Manifest ReadManifest(string root,string id){
            if(!Id.IsMatch(id??""))throw new InvalidDataException("模块标识无效。");
            var dir=Full(root,Path.Combine(root,id));
            if(!System.IO.Directory.Exists(dir)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new FileNotFoundException("找不到模块。");
            var file=Full(root,Path.Combine(dir,"manifest.json"));
            if(!File.Exists(file))throw new InvalidDataException("模块缺少 manifest.json。");
            var m=Store.Json().Deserialize<Manifest>(File.ReadAllText(file,Program.Utf));
            if(m==null||m.id!=id||String.IsNullOrWhiteSpace(m.name)||String.IsNullOrWhiteSpace(m.version)||String.IsNullOrWhiteSpace(m.entry))throw new InvalidDataException("模块清单格式无效。");
            if(!m.entry.EndsWith(".html",StringComparison.OrdinalIgnoreCase)||m.entry.IndexOf("..",StringComparison.Ordinal)>=0||Path.IsPathRooted(m.entry))throw new InvalidDataException("模块入口必须是模块目录内的 HTML 文件。");
            var entry=Full(dir,Path.Combine(dir,m.entry));
            if(!File.Exists(entry)||(File.GetAttributes(entry)&FileAttributes.ReparsePoint)!=0)throw new FileNotFoundException("找不到模块入口。");
            if(new FileInfo(entry).Length>MaxHtml)throw new InvalidDataException("模块入口文件过大。");
            if(!String.IsNullOrEmpty(m.sha256)) {
                using(var h=SHA256.Create())using(var stream=File.OpenRead(entry)) {
                    var hash=BitConverter.ToString(h.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
                    if(!String.Equals(hash,m.sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("模块校验值不匹配。");
                }
            }
            return m;
        }
        public static Item[] List(string home){
            var list=new List<Item>();
            var mod=Store.Json().Deserialize<Manifest>(Program.Text("sw-preview.manifest.json"));
            if(mod.id!=PreviewId||mod.entry!="index.html")throw new InvalidDataException("内置预览模块清单无效。");
            list.Add(new Item{id=mod.id,name=mod.name,version=mod.version,description=mod.description,verified=true,bundled=true});
            var root=Root(home);if(!System.IO.Directory.Exists(root))return list.ToArray();
            foreach(var dir in new DirectoryInfo(root).EnumerateDirectories()) {
                if(dir.Name.Equals(PreviewId,StringComparison.OrdinalIgnoreCase))continue;
                try {
                    var m=ReadManifest(root,dir.Name);
                    list.Add(new Item{id=m.id,name=m.name,version=m.version,description=m.description??"",verified=!String.IsNullOrEmpty(m.sha256)});
                } catch { }
            }
            return list.OrderBy(x=>x.name,StringComparer.OrdinalIgnoreCase).ToArray();
        }
        public static string Read(string home,string id){
            // A local folder with a matching name never supplies the bundled frame.
            if(String.Equals(id,PreviewId,StringComparison.OrdinalIgnoreCase))return Program.Text("sw-preview.index.html");
            var root=Root(home);var m=ReadManifest(root,id);return File.ReadAllText(Full(Path.Combine(root,id),Path.Combine(root,id,m.entry)),Program.Utf);
        }
        public static string Directory(string home){System.IO.Directory.CreateDirectory(Root(home));return Root(home);}
    }
}
