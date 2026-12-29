using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace PartTree {
    // Re-create the ZIP only from a verified release tag, its Git manifest and
    // the immutable object store. No source path comes from the WebView.
    internal static class DeliveryPack {
        internal static string Cell(string text) {
            var value=(text??"").Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
            var first=value.TrimStart().TrimStart('\uFEFF').TrimStart();
            if(first.Length>0 && "=+-@＝＋－＠".Contains(first[0]))value="'"+value;
            return "\""+value.Replace("\"","\"\"")+"\"";
        }
        static void Text(ZipArchive zip,Dictionary<string,string> expected,string name,string value) {
            byte[] data=Program.Utf.GetBytes(value);
            using(var output=zip.CreateEntry(name,CompressionLevel.Optimal).Open())
                output.Write(data,0,data.Length);
            expected.Add(name,Program.Hash(data));
        }
        static void Verify(string file,Dictionary<string,string> expected,TransferProgress progress) {
            using(var stream=File.OpenRead(file))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read,false,Encoding.UTF8)) {
                var batch=new TransferProgress.Batch(progress,"回读校验交付包",zip.Entries.Sum(e=>e.Length),zip.Entries.Count);
                foreach(var entry in zip.Entries) {
                    batch.Start(entry.FullName,entry.Length);
                    string sha;
                    using(var bytes=entry.Open()) {
                        if(!expected.TryGetValue(entry.FullName,out sha)||TransferProgress.Digest(bytes,batch.Pass("校验文件"))!=sha)
                            throw new InvalidDataException("交付包回读校验失败，未生成正式文件。"+entry.FullName);
                    }
                    expected.Remove(entry.FullName);
                }
                if(expected.Count!=0)throw new InvalidDataException("交付包缺少文件。");
                batch.Finish();
            }
        }
        public static object Create(Store store, GitVault git,string project,int index,string version,string key,string target,TransferProgress progress=null) {
            var folder=store.OutputFolder(target);
            var state=Store.Json().Deserialize<GitVault.State>(store.Load());
            var p=state.projects.Single(x=>!x.demo&&x.id==project);
            if(index<0||index>=p.releases.Length||p.releases[index].@ref!=version)
                throw new InvalidDataException("正式版不匹配，请返回审核与发布重新选择。");
            var release=p.releases[index];
            var oid=git.ConfirmRelease(project,index,version);
            var entries=git.Files(project,version,key);
            NasStore.CheckFiles(entries);
            var history=release.codes!=null;
            var codes=(release.codes??new GitVault.Code[0]).ToDictionary(x=>x.p,StringComparer.OrdinalIgnoreCase);
            var rows=new List<object>();
            var csv=new StringBuilder("\uFEFF相对路径,类型,内部编码,自定义编码,字节数,SHA-256\r\n");
            var expected=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            string name="PartTree-"+version+"-"+oid.Substring(0,9)+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".zip";
            var dest=Path.Combine(folder,name);
            var temp=dest+".partial";
            bool owned=false;
            try {
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    owned=true;
                    using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true,Encoding.UTF8)) {
                        var batch=new TransferProgress.Batch(progress,"导出 ZIP 交付包",entries);
                        foreach(var f in entries) {
                            batch.Start(f);
                            var src=store.ObjectPath(f.h);
                            var zipPath="CAD/"+f.p.Replace('\\','/');
                            var info=new FileInfo(src);
                            if(!info.Exists||info.Length!=f.size||(info.Attributes&FileAttributes.ReparsePoint)!=0)
                                throw new InvalidDataException("存档缺失或文件大小异常，已停止交付。"+f.p);
                            using(var input=File.OpenRead(src))
                            using(var bytes=zip.CreateEntry(zipPath,CompressionLevel.Fastest).Open())
                                TransferProgress.Copy(input,bytes,batch.Pass("压缩文件"));
                            expected.Add(zipPath,f.h);
                            GitVault.Code item;
                            if(!codes.TryGetValue(f.p,out item)){
                                if(history)throw new InvalidDataException("发布时的文件编码清单不完整。"+f.p);
                                item=new GitVault.Code();
                            }
                            var ext=Path.GetExtension(f.p).ToUpperInvariant();
                            string kind=ext==".SLDASM"?"装配体":ext==".SLDDRW"?"工程图":ext==".SLDPRT"?"零件":Store.CadFormats.ContainsKey(ext)?Store.CadFormats[ext]:"配套文件";
                            rows.Add(new {path=zipPath,kind,id=item.id,code=item.code,bytes=f.size,sha256=f.h});
                            csv.AppendLine(String.Join(",",Cell(f.p),kind,Cell(item.id),Cell(item.code),
                                f.size.ToString(CultureInfo.InvariantCulture),Cell(f.h)));
                        }
                        batch.Finish();
                        Text(zip,expected,"文件清单.csv",csv.ToString());
                        Text(zip,expected,"manifest.json",Store.Json().Serialize(new {
                            format="PartTree.Delivery.1",project=p.name,release=release.name,release.stage,version,commit=oid,
                            release.time,release.publishedBy,release.checklist,release.skipped,
                            codesAtRelease=history,count=rows.Count,files=rows
                        }));
                        Text(zip,expected,"交付说明.txt","\uFEFF"+p.name+"   "+release.name+"   "+version+
                            "\r\nGit "+oid+"\r\n发布时间 "+release.time+"\r\n"+
                            "共 "+rows.Count+" 个项目文件。完整解压后再打开，请保持 CAD 子目录结构。\r\n"+
                            "请在 SolidWorks 中重建模型，检查配合、外部引用、图框和工程图版本。\r\n"+
                            "文件清单按文件计数，不包含装配用量和项目外引用。校验值见 manifest.json。\r\n"+
                            (history?"编码已按发布时锁定。":"旧版没有保存发布时的编码，相关列留空。")+"\r\n");
                    }
                    output.Flush(true);
                }
                Verify(temp,expected,progress);
                string sha;
                using(var input=File.OpenRead(temp)){
                    var final=new TransferProgress.Batch(progress,"计算交付包校验值",input.Length,1);
                    final.Start(name,input.Length);
                    sha=TransferProgress.Digest(input,final.Pass("计算 SHA-256"));
                    final.Finish();
                }
                long length=new FileInfo(temp).Length;
                File.Move(temp,dest);owned=false;
                return new { path=dest,bytes=length,sha256=sha,count=entries.Count,oid,history };
            } finally {
                if(owned&&File.Exists(temp))File.Delete(temp);
            }
        }
    }
}
