using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace PartTree {
    // The issue destination never comes from a CAD project, module, or WebView message.
    internal sealed class FeedbackStore {
        public const string Repo="Wdxka/PartTree";
        public static readonly string Version=typeof(Program).Assembly.GetName().Version.ToString(3);
        public sealed class Item {
            public string id,type,title,detail,state,updated,version,message;
            public int number;
        }
        readonly long owner;
        readonly string folder;
        readonly byte[] purpose;
        static readonly Regex Key=new Regex(@"\A[a-f0-9]{32}\z");
        public FeedbackStore(string home,long user) {
            if (user<1) throw new InvalidDataException("请先登录 GitHub。");
            owner=user;
            folder=Path.Combine(home,"feedback","issues");
            purpose=Program.Utf.GetBytes("PartTree/issues/v1/"+Repo+"/"+owner.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        string FileFor(string id) {
            if(!Key.IsMatch(id??""))throw new InvalidDataException("反馈编号无效。");
            return Path.Combine(folder,id+".ptf");
        }
        Item Read(string id) {
            var info=new FileInfo(FileFor(id));
            if(!info.Exists || info.Length>512*1024 || (info.Attributes&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("找不到这条反馈。");
            var bytes=ProtectedData.Unprotect(Convert.FromBase64String(File.ReadAllText(info.FullName)),purpose,DataProtectionScope.CurrentUser);
            var item=Store.Json().Deserialize<Item>(Program.Utf.GetString(bytes));
            if(item==null||item.id!=id)throw new InvalidDataException("反馈记录损坏。");
            return item;
        }
        Item Write(Item item,string state,string message="") {
            item.state=state;
            item.message=message;
            item.updated=DateTime.UtcNow.ToString("o");
            Directory.CreateDirectory(folder);
            var bytes=Program.Utf.GetBytes(Store.Json().Serialize(item));
            Store.Atomic(FileFor(item.id),Convert.ToBase64String(ProtectedData.Protect(bytes,purpose,DataProtectionScope.CurrentUser)));
            return item;
        }
        IEnumerable<Item> Records(){
            if(!Directory.Exists(folder))yield break;
            foreach(var file in Directory.EnumerateFiles(folder,"*.ptf")){
                Item item;
                try { item=Read(Path.GetFileNameWithoutExtension(file)); }
                catch(Exception ex) {
                    if(ex is IOException || ex is FormatException || ex is CryptographicException || ex is InvalidDataException || ex is ArgumentException) continue;
                    throw;
                }
                yield return item;
            }
        }
        public object List(){
            var rows=Records().OrderByDescending(x=>x.updated,StringComparer.Ordinal).ToArray();
            // Keep the bridge response small. Full reports are opened individually.
            return rows.Select(x=>new {x.id,x.type,x.title,x.number,x.state,x.updated}).ToArray();
        }
        public Item Get(string id){return Read(id);}
        public Item Hold(string id) {
            var item=Read(id);
            if(item.state!="queued")throw new IOException("该反馈已不在待发送列表中，请刷新。");
            return Write(item,"draft");
        }
        public Item Save(GitHubSession session,string id,string kind,string title,string detail,bool send) {
            if(session.UserId!=owner)throw new IOException("请重新登录原账号。");
            if(File.Exists(FileFor(id))) {
                var old=Read(id);
                if(old.state!="draft" && old.state!="failed")return old;
            }
            title=title.Trim();
            detail=detail.Trim().Replace("\r\n","\n");
            if(kind!="bug"&&kind!="feature")throw new InvalidDataException("请选择报告问题或功能建议。");
            if((send&&(title==""||detail==""))||(!send&&title==""&&detail==""))
                throw new InvalidDataException(send?"请填写标题和详细说明。":"请先填写草稿。");
            if(title.Length>150||detail.Length>12000||title.Any(Char.IsControl)||detail.Contains('\0'))
                throw new InvalidDataException("标题限 150 字，详细说明限 12000 字，不能包含无效字符。");
            var item=new Item{id=id,type=kind,title=title,detail=detail,version=Version};
            Write(item,send?"queued":"draft");
            return send?Deliver(session,item):item;
        }
        public Item RetryOne(GitHubSession session) {
            var next=Records().Where(x=>x.state=="queued").OrderBy(x=>x.updated,StringComparer.Ordinal).FirstOrDefault();
            return next==null?null:Deliver(session,next);
        }
        Item Deliver(GitHubSession session,Item item) {
            if (session.UserId!=owner || item.state!="queued")throw new IOException("账号或反馈状态已改变。");
            try { session.Verify(); }
            catch(GitHubOfflineException) { return Write(item,"queued","连接 GitHub 失败。联网后会自动重试，也可在反馈记录中撤回。"); }
            catch(IOException ex) { return Write(item,"failed",ex.Message); }
            if(session.UserId!=owner)throw new IOException("GitHub 账号已更改，未发送反馈。");
            // A crash or timeout after entering POST must never trigger a second POST.
            Write(item,"unknown","未收到提交结果。请先在仓库中核对，系统不会自动重发。");
            try {
                item.number=session.CreateIssue((item.type=="bug"?"[Bug] ":"[功能建议] ")+item.title,
                    item.detail+"\n\n---\nPartTree "+item.version);
            }
            catch(GitHubUnknownException ex) {return Write(item,"unknown",ex.Message);}
            catch(IOException ex) {return Write(item,"failed",ex.Message);}
            return Write(item,"sent");
        }
        public string Link(string id) {
            var n=String.IsNullOrEmpty(id)?0:Read(id).number;
            return "https://github.com/"+Repo+"/issues"+(n>0?"/"+n.ToString(System.Globalization.CultureInfo.InvariantCulture):"");
        }
    }
}
