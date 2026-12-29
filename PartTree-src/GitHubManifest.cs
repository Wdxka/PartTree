using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace PartTree {
    // Resolve the branch once and pin both metadata reads to that exact Git
    // commit. No local ref is fetched and no credential crosses the WebView.
    internal sealed class GitHubManifest {
        internal sealed class Head {
            public string oid;
            public GitVault.Commit version;
            public List<Store.Entry> files;
        }
        sealed class Reference { public Target @object {get;set;} }
        sealed class Target { public string type {get;set;} public string sha {get;set;} }
        internal delegate Func<string,int,byte[]> Connect(TransferProgress progress,CancellationToken stop);
        readonly Connect connect;
        readonly Dictionary<string,Head> cache=new Dictionary<string,Head>();
        public GitHubManifest(Connect connect) { this.connect=connect; }

        public static string Branch(string value) {
            string branch=(value??"").Trim();
            if(branch=="")return "main";
            if(branch.Length>180||branch.Contains("..")||branch.Split('/').Any(s=>
                !Regex.IsMatch(s,@"\A[\p{L}\p{N}_-][\p{L}\p{N}_.-]*\z")||s.EndsWith(".")||s.EndsWith(".lock",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("GitHub 分支名无效，请填写 main 或 work/分支标识。");
            return branch;
        }
        sealed class ListedBranch { public string name {get;set;} public Target commit {get;set;} }
        internal sealed class BranchChoice { public string name,oid; }
        public List<BranchChoice> Branches(string repo,CancellationToken stop,TransferProgress progress=null) {
            var slug=GitHubLink.Slug(repo);
            var get=connect(progress,stop);
            var choices=new List<BranchChoice>();
            // Bound interactive browsing. A full ref can always be typed.
            for(int page=1;page<=5;page++) {
                stop.ThrowIfCancellationRequested();
                var path="/repos/"+slug+"/branches?per_page=100&page="+page;
                var list=Store.Json().Deserialize<List<ListedBranch>>(Program.Utf.GetString(get(path,1024*1024)));
                if(list==null||list.Count>100)throw new InvalidDataException("GitHub 分支列表无效。");
                foreach(var row in list) {
                    if(row==null||row.commit==null||String.IsNullOrWhiteSpace(row.name))continue;
                    try { choices.Add(new BranchChoice{name=Branch(row.name),oid=GitRunner.Oid(row.commit.sha)}); }
                    catch(InvalidDataException){ /* Unsupported refs stay out of the picker. */ }
                }
                if(list.Count<100)break;
            }
            return choices;
        }
        public Head Read(string repo,string branch,TransferProgress progress=null,CancellationToken stop=default(CancellationToken)) {
            var slug=GitHubLink.Slug(repo);
            var reference="/repos/"+slug+"/git/ref/heads/"+String.Join("/",Branch(branch).Split('/').Select(x=>Uri.EscapeDataString(x)));
            var get=connect(progress,stop);
            string oid;
            try {
                var target=Store.Json().Deserialize<Reference>(Program.Utf.GetString(get(reference,65536)));
                if(target==null||target.@object==null||target.@object.type!="commit")throw new InvalidDataException();
                oid=GitRunner.Oid(target.@object.sha);
            } catch(InvalidDataException) { throw new InvalidDataException("GitHub 没有返回有效的分支提交。"); }
              catch(ArgumentException) { throw new InvalidDataException("GitHub 分支信息格式不正确。"); }
            Head prior;
            if(cache.TryGetValue(reference,out prior)&&prior.oid==oid)return prior;
            string root="/repos/"+slug+"/contents/";
            var meta=get(root+"version.json?ref="+oid,128*1024);
            var raw=get(root+"manifest.json?ref="+oid,32*1024*1024);
            var json=Store.Json();
            GitVault.Commit version;
            List<Store.Entry> files;
            try {
                version=json.Deserialize<GitVault.Commit>(Program.Utf.GetString(meta));
                files=json.Deserialize<List<Store.Entry>>(Program.Utf.GetString(raw));
            } catch(Exception ex) {
                if(!(ex is ArgumentException||ex is InvalidOperationException||ex is FormatException||ex is OverflowException)) throw;
                throw new InvalidDataException("请使用 PartTree 推送的 version.json 和 manifest.json。");
            }
            if(version==null||!Regex.IsMatch(version.id??"",@"\A[RS][0-9]{1,12}\z")||
               String.IsNullOrWhiteSpace(version.user)||version.user.Length>512||String.IsNullOrWhiteSpace(version.title)||
               version.title.Length>4096||version.key!=Program.Hash(raw))
                throw new InvalidDataException("GitHub 版本与文件清单校验不一致，已停止拉取。");
            GitRunner.Stamp(version.time);
            NasStore.CheckFiles(files);
            if(files.Any(e=>!Store.ProjectFile(e.p))||files.Sum(e=>e.size)>(1L<<41))
                throw new InvalidDataException("GitHub 清单包含临时文件或超出项目容量。");
            if(cache.Count>=8)cache.Clear();
            return cache[reference]=new Head{oid=oid,version=version,files=files};
        }

        // Chunked responses have no Content-Length. Keep counting bytes and
        // enforce the same upper bound without inventing a percentage.
        internal static byte[] ReadBody(Stream stream,long length,int limit,string stage,TransferProgress progress,CancellationToken stop) {
            if(length>limit)throw new InvalidDataException("GitHub 版本文件过大，已停止读取。");
            if(progress!=null)progress.Received(stage,0,length);
            using(var data=new MemoryStream()) {
                var buffer=new byte[65536];
                while(true) {
                    stop.ThrowIfCancellationRequested();
                    int count=stream.Read(buffer,0,buffer.Length);
                    if(count==0)break;
                    if(data.Length+count>limit)throw new InvalidDataException("GitHub 版本文件过大，已停止读取。");
                    data.Write(buffer,0,count);
                    if(progress!=null)progress.Received(stage,data.Length,length);
                }
                stop.ThrowIfCancellationRequested();
                if(length>=0&&length!=data.Length)throw new IOException("GitHub 版本文件长度不符，请重新拉取对比。");
                if(progress!=null)progress.Received(stage,data.Length,length,true);
                return data.ToArray();
            }
        }
        internal static byte[] Get(string secret,string path,int limit,TransferProgress progress,CancellationToken stop) {
            stop.ThrowIfCancellationRequested();
            if(String.IsNullOrEmpty(secret))throw new IOException("读取 GitHub 版本需要重新登录。");
            string stage=path.Contains("/contents/manifest.json?")?"下载 GitHub 文件清单":
                path.Contains("/contents/version.json?")?"下载 GitHub 版本信息":"读取 GitHub 分支信息";
            TransferProgress.Status(progress,stage);
            if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create("https://api.github.com"+path);
            request.Method="GET";
            request.AllowAutoRedirect=false;
            request.Timeout=request.ReadWriteTimeout=12000;
            request.UserAgent="PartTree-Desktop";
            request.Accept=path.Contains("/contents/")?"application/vnd.github.raw+json":"application/vnd.github+json";
            request.Headers["X-GitHub-Api-Version"]="2022-11-28";
            request.Headers[HttpRequestHeader.Authorization]="Bearer "+secret;
            request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            try {
                using(var response=(HttpWebResponse)request.GetResponse()) {
                    if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("GitHub 未返回所选版本，请检查仓库地址。");
                    using(var stream=response.GetResponseStream())
                        return ReadBody(stream,response.ContentLength,limit,stage,progress,stop);
                }
            } catch(WebException ex) {
                using(var response=ex.Response as HttpWebResponse) {
                    int status=response==null?0:(int)response.StatusCode;
                    if(status==404)throw new IOException(path.Contains("/contents/")?
                        "找不到 PartTree 版本文件。请检查所选分支根目录下的 version.json 和 manifest.json。":
                        "找不到 GitHub 仓库或分支，请检查地址和读取权限。");
                    if(status==429||(status==403&&response.Headers["X-RateLimit-Remaining"]=="0"))
                        throw new IOException("GitHub 请求次数已达上限，请稍后再试。");
                    if(status==401||status==403)throw new IOException("当前 GitHub 账号无法读取此仓库，请确认授权。");
                    throw new IOException("暂时无法读取 GitHub，请检查网络。上次拉取的版本已保留。");
                }
            }
        }
    }
}
