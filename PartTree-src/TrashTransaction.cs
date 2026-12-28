using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PartTree {
    // Only paths relative to this account's private store are eligible. No
    // workspace path, network destination or renderer-provided path is used.
    internal sealed class TrashTransaction {
        internal const string Index="vault/projects.json";
        const string Pending="vault/trash-pending.json", Done="vault/trash-committed.json";
        const string Id=@"(?!CON\.|PRN\.|AUX\.|NUL\.|COM\d\.|LPT\d\.)[a-zA-Z0-9_-]{1,80}";
        const string Hash="[0-9a-f]{64}";
        static readonly Regex Metadata=new Regex(@"\A(?:vault/(?:projects|folders)|nas-outbox|github-links)\.json(?:\.bak)?\z");
        static readonly Regex Removable=new Regex(@"\A(?:vault/repos/"+Id+@"\.git|vault/objects/[0-9a-f]{2}/"+Hash+
            @"|(?:vault/manifests/"+Hash+@"|collab-(?:cache|outbox)/"+Id+@")\.json(?:\.bak)?|vault/git-pending\.json\.bak)\z",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        // PartTree creates private, bare Git repositories without templates.
        // Unexpected files (including work trees, lock files and hooks) stay put.
        static readonly Regex GitFile=new Regex(@"\A(?:HEAD|config|description|packed-refs|FETCH_HEAD|ORIG_HEAD|shallow|info/(?:exclude|refs|commit-graph)|objects/(?:[a-f0-9]{2}/[a-f0-9]{38}|pack/pack-[a-f0-9]{40}\.(?:idx|pack|rev|bitmap)|info/(?:packs|commit-graph))|(?:logs/)?refs/(?:heads/(?:main|work/[a-zA-Z0-9_-]{1,80})|tags/release/[0-9]+)|logs/HEAD)\z");
        static readonly Regex GitFolder=new Regex(@"\A(?:objects(?:/(?:info|pack|[a-f0-9]{2}))?|info|logs|(?:logs/)?refs(?:/heads(?:/work)?|/tags(?:/release)?)?)\z");
        public sealed class Entry {
            public string path {get;set;}
            public string before {get;set;}
            public string after {get;set;}
        }
        public sealed class Journal {
            public string id {get;set;}
            public long account {get;set;}
            public List<Entry> entries {get;set;}
        }
        readonly string home;
        readonly Journal plan;
        readonly Dictionary<string,string> writes=new Dictionary<string,string>();
        internal TrashTransaction(string folder,long account) {
            home=Path.GetFullPath(folder).TrimEnd('\\');
            if(account<1||home.Length<3||home.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(home)).DriveType==DriveType.Network)
                throw Unsafe();
            for(var d=new DirectoryInfo(home);d!=null;d=d.Parent)
                if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)throw Unsafe();
            plan=new Journal {account=account,id=Guid.NewGuid().ToString("N"),entries=new List<Entry>()};
        }
        static IOException Unsafe(){return new IOException("本机存档中有异常路径、链接或未知文件。已停止清理，请检查存档。");}
        static IOException Changed(){return new IOException("本机存档发生变化，请重新检查回收站。");}
        static string Digest(string value){return Program.Hash(Program.Utf.GetBytes(value));}
        static bool DirectoryEntry(string name){return name.StartsWith("vault/repos/",StringComparison.Ordinal);}
        static bool Exists(string path,bool directory=false) {
            FileAttributes a;
            try { a=File.GetAttributes(path); }
            catch(FileNotFoundException){return false;}
            catch(DirectoryNotFoundException){return false;}
            if((a&FileAttributes.ReparsePoint)!=0||directory!=((a&FileAttributes.Directory)!=0))throw Unsafe();
            return true;
        }
        string Resolve(string name,bool folder=false) {
            var path=Path.GetFullPath(Path.Combine(home,name));
            if(!path.StartsWith(home+"\\",StringComparison.OrdinalIgnoreCase))throw Unsafe();
            var next=home;
            foreach(string part in name.Split('/')){
                next=Path.Combine(next,part);
                if(!Exists(next,next!=path||folder))break;
            }
            return path;
        }
        static void VisitRepo(string root,string relative,bool erase) {
            var dir=Path.Combine(root,relative);
            if(!Exists(dir,true))throw Changed();
            foreach(var path in Directory.EnumerateFileSystemEntries(dir)) {
                string name=path.Substring(root.Length+1).Replace('\\','/');
                if(GitFolder.IsMatch(name))VisitRepo(root,name,erase);
                else {
                    if(!GitFile.IsMatch(name)||!Exists(path))throw Unsafe();
                    long length;CadStamp.Read(path,false,out length,true);
                    if(erase)Erase(path);
                }
            }
            if(erase)Directory.Delete(dir);
        }
        static void Erase(string file) {
            var a=File.GetAttributes(file);
            if((a&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)throw Unsafe();
            if((a&FileAttributes.ReadOnly)!=0){
                long length;CadStamp.Read(file,false,out length,true);
                File.SetAttributes(file,a&~FileAttributes.ReadOnly);
            }
            File.Delete(file);
        }
        internal bool Has(string name) {
            if(!Metadata.IsMatch(name)&&!Removable.IsMatch(name)&&name!="vault/git-pending.json")throw Unsafe();
            return Exists(Resolve(name,DirectoryEntry(name)),DirectoryEntry(name));
        }
        internal string Read(string name) {
            if(!Metadata.IsMatch(name))throw Unsafe();
            return Has(name)?File.ReadAllText(Resolve(name),Program.Utf):null;
        }
        internal long Drop(string name) {
            if(!Removable.IsMatch(name))throw Unsafe();
            if(!Has(name))return 0;
            bool repo=DirectoryEntry(name);
            var path=Resolve(name,repo);
            long bytes=0;
            if(repo)VisitRepo(path,"",false);
            else CadStamp.Read(path,false,out bytes,true);
            plan.entries.Add(new Entry{path=name});
            return bytes;
        }
        internal void Replace(string name,string original,string updated) {
            if(!Metadata.IsMatch(name)||original==null||updated==null)throw Unsafe();
            if(original==updated)return;
            writes.Add(name,updated);
            plan.entries.Add(new Entry{path=name,before=Digest(original),after=Digest(updated)});
        }
        internal string Signature {get{return Digest(Store.Json().Serialize(plan.entries));}}
        void Check(Journal j) {
            if(j==null||j.account!=plan.account||!Regex.IsMatch(j.id??"",@"\A[a-f0-9]{32}\z")||
                j.entries==null||j.entries.Count==0||j.entries.Last()==null||j.entries.Last().path!=Index)throw Unsafe();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var e in j.entries) {
                if(e==null||e.path==null||!seen.Add(e.path))throw Unsafe();
                if(Metadata.IsMatch(e.path)) {
                    if(!Regex.IsMatch(e.before??"",@"\A"+Hash+@"\z")||!Regex.IsMatch(e.after??"",@"\A"+Hash+@"\z")||e.before==e.after)throw Unsafe();
                } else if(!Removable.IsMatch(e.path)||e.after!=null||e.before!=null)throw Unsafe();
            }
        }
        string Stage(Journal j){return Resolve("vault/purge-"+j.id,true);}
        static string Slot(string stage,int i){return Path.Combine(stage,i.ToString("D6",System.Globalization.CultureInfo.InvariantCulture));}
        bool Matches(Entry e,string digest) {var s=Read(e.path);return s!=null&&Digest(s)==digest;}
        void Rollback(Journal j) {
            var stage=Stage(j);
            for(int i=j.entries.Count-1;i>=0;--i){
                var e=j.entries[i];bool repo=DirectoryEntry(e.path);
                string slot=Slot(stage,i),dest=Resolve(e.path,repo);
                if(Exists(slot,repo)){
                    if(e.after!=null) {
                        if(Digest(File.ReadAllText(slot,Program.Utf))!=e.before)throw Changed();
                        if(!Exists(dest))File.Move(slot,dest);
                        else if(Matches(e,e.after))File.Replace(slot,dest,null,true);
                        else if(Matches(e,e.before))Erase(slot);
                        else throw Changed();
                    } else if(repo)Directory.Move(slot,dest);
                    else File.Move(slot,dest);
                }
                if(!Exists(dest,repo)||(e.before!=null&&!Matches(e,e.before)))throw Changed();
                if(Exists(slot+".new"))Erase(slot+".new");
            }
            if(Exists(stage,true))Directory.Delete(stage);
            File.Delete(Resolve(Pending));
        }
        bool Finish(Journal j) {
            try {
                var stage=Stage(j);
                if(Exists(stage,true)) {
                    for(int i=0;i<j.entries.Count;i++){
                        bool repo=DirectoryEntry(j.entries[i].path);
                        var slot=Slot(stage,i);
                        if(!Exists(slot,repo))continue;
                        if(repo){VisitRepo(slot,"",false);VisitRepo(slot,"",true);}
                        else Erase(slot);
                    }
                    Directory.Delete(stage);
                }
                File.Delete(Resolve(Done));
                return true;
            } catch(IOException){return false;}
              catch(UnauthorizedAccessException){return false;}
        }
        // The atomic projects.json replacement is the commit point. If the
        // process exits earlier, put every slot back. Once committed, retries
        // touch only numbered slots, never a newly created live object.
        internal static bool Open(string home,long account) {
            // Keep the normal login path unchanged for accounts with no journal.
            if(!File.Exists(Path.Combine(home,Pending))&&!File.Exists(Path.Combine(home,Done)))return true;
            return new TrashTransaction(home,account).Recover();
        }
        internal bool Recover() {
            bool pending=Exists(Resolve(Pending)),done=Exists(Resolve(Done));
            if(!pending&&!done)return true;
            if(pending&&done)throw Unsafe();
            var j=Store.Json().Deserialize<Journal>(File.ReadAllText(Resolve(pending?Pending:Done),Program.Utf));
            Check(j);
            if(pending) {
                var index=j.entries.Last();
                if(Matches(index,index.before)||!Has(Index)) {Rollback(j);return true;}
                if(!Matches(index,index.after))throw Changed();
                File.Move(Resolve(Pending),Resolve(Done));
            }
            return Finish(j);
        }
#if TRASH_TEST
        internal Action<string> Checkpoint;
#endif
        internal bool Apply() {
            Check(plan);
            string stage=Stage(plan);
            if(Exists(Resolve(Pending))||Exists(Resolve(Done))||Exists(stage,true))throw Changed();
            foreach(var e in plan.entries.Where(e=>e.before!=null))if(!Matches(e,e.before))throw Changed();
            Store.Atomic(Resolve(Pending),Store.Json().Serialize(plan));
            try {
                Directory.CreateDirectory(stage);
                for(int i=0;i<plan.entries.Count;++i){
                    var e=plan.entries[i];bool repo=DirectoryEntry(e.path);
                    string from=Resolve(e.path,repo),slot=Slot(Stage(plan),i);
                    if(e.after!=null) {
                        string temp=slot+".new";
                        if(Exists(temp)||Exists(slot))throw Unsafe();
                        using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                            var bytes=Program.Utf.GetBytes(writes[e.path]);f.Write(bytes,0,bytes.Length);f.Flush(true);
                        }
                        if(!Matches(e,e.before))throw Changed();
                        File.Replace(temp,from,slot,true);
                    } else if(repo)Directory.Move(from,slot);
                    else File.Move(from,slot);
#if TRASH_TEST
                    if(Checkpoint!=null)Checkpoint(e.path);
#endif
                }
            } catch {
                if(!Matches(plan.entries.Last(),plan.entries.Last().after)) {
                    Recover();
                    throw;
                }
            }
            return Recover();
        }
    }
}
