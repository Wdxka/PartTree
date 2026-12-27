using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form { }
    // Compile with /define:NAS_TEST. Default to a local, synthetic share.
    // Remote tests require --nas and an explicit UNC test directory.
    static class NasRaceChecks {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool CreateDirectory(string path,IntPtr securityAttributes);
        const string Project="PTConcurrency";
        const int Block=131072;
        static string home,share,stage,client,networkRoot;
        static bool inject;
        static readonly List<string> passed=new List<string>();
        static readonly Dictionary<string,string> ownedFiles=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> ownedDirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string,string> fingerprints=new Dictionary<string,string>();
        static readonly string[] names={@"01\终端总装.SLDASM",@"02\上壳.SLDPRT",@"03\上壳.SLDDRW",@"04\通用件.SLDPRT",@"05\共用件.SLDPRT"};
        static readonly int[] lengths={256*1024,1024*1024,128*1024,64*1024,64*1024};
        public class Row {public string id {get;set;} public NasStore.Record record {get;set;}}
        public class Listing {public Row[] rows {get;set;} public int rejected {get;set;}}
        static void Require(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
        static void Pass(string label){passed.Add(label);Console.WriteLine("PASS "+label);}
        static string Json(object obj){return Store.Json().Serialize(obj);}
        static string Signal(string tag){return Path.Combine(home,tag+".signal");}
        static void Flag(string tag,string value="ok"){Store.Atomic(Signal(tag),value);}
        static void WaitFor(string tag) {
            var watch=Stopwatch.StartNew();
            while(!File.Exists(Signal(tag))) {
                if(watch.Elapsed.TotalSeconds>45)throw new TimeoutException("Timeout: "+tag);
                Thread.Sleep(25);
            }
        }
        static byte[] Payload(int i,int variant) {
            var data=new byte[lengths[i]];
            new Random(1121+i+(i==1?variant*55:0)).NextBytes(data);
            if(i==4)return Payload(3,variant);
            return data;
        }
        static void WriteFixture(string folder,int variant){
            for(int i=0;i<names.Length;i++) {
                string target=Path.Combine(folder,names[i]);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(target,Payload(i,variant));
            }
        }
        // Enabled only with /define:NAS_TEST. Both writers stop inside the
        // real CreateNew/flush/rename loop while the .tmp file is incomplete.
        public static void PartialWrite(Stream source, FileStream dest,long length) {
            if(!inject || length!=lengths[1])return;
            inject=false;
            var bytes=new byte[Block];
            int offset=0;
            while(offset<Block){int n=source.Read(bytes,offset,Block-offset);Require(n>0,"premature EOF");offset+=n;}
            dest.Write(bytes,0,Block);dest.Flush(true);
            Flag(stage+client,Path.GetFileName(dest.Name));
            WaitFor(stage+"go");
            if(stage=="fail")throw new IOException("Injected stream failure at 128 KiB");
        }
        static string ShareDir(string run,bool net) {
            Require(Regex.IsMatch(run,@"\A[0-9a-f]{24}\z"),"test id");
            home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"run-"+run);
            if(!net)return Path.Combine(home,"local-share");
            Require(Regex.IsMatch(networkRoot??"", @"\A\\\\[^\\/:*?""<>|\s]+\\[^\\/:*?""<>|]+(?:\\[^\\/:*?""<>|]+)*\\?\z")
                && !networkRoot.StartsWith(@"\\.\") && !networkRoot.Split('\\').Any(p=>p=="."||p==".."),
                "Explicit UNC test directory required for --nas.");
            return Path.Combine(Path.GetFullPath(networkRoot),".parttree-race-"+run);
        }
        static GitVault.Commit Commit(string id,string branch,string key,string parent){
            return new GitVault.Commit {id=id,b=branch,key=key,title="Synthetic "+branch+" "+id,user="Test "+branch,
                time="2026-12-27T00:00:00Z",parents=parent==null?new string[0]:new[]{parent}};
        }
        static void Sender(string role) {
            client=role;
            Program.Home=Path.Combine(home,role);
            string work=Path.Combine(Program.Home,"work");
            Directory.CreateDirectory(work);
            string vault=Path.Combine(Program.Home,"vault");
            var store=new Store(vault);
            var git=new GitVault(vault,store);
            var nas=new NasStore(share);
            WriteFixture(work,0);
            var token=store.Register(work);
            string key0=store.Snapshot(token);
            WriteFixture(work,role=="A"?1:2);
            string key1=store.Snapshot(token);
            var commits=new List<GitVault.Commit>{Commit("R01","main",key0,null),Commit("S01",role,key1,"R01")};
            if(role=="A"){WriteFixture(work,3);commits.Add(Commit("S02",role,store.Snapshot(token),"S01"));}
            var project=new GitVault.Project {id=Project,name="PartTree Synthetic Test",commits=commits.ToArray(),
                branches=new[]{new GitVault.Branch{id="main",name="main",head="R01"},new GitVault.Branch{id=role,name=role,head=commits.Last().id}},
                reviews=new GitVault.Review[0],releases=new GitVault.Release[0]};
            git.Save(Json(new GitVault.State{projects=new[]{project}}));
            foreach(var c in commits) {
                stage=c.id=="R01"?"same":c.id=="S01"?"fork":"fail";
                inject=true;
                string id=null;
                try { id=nas.Publish(store,git,Project,c.id,c.key); }
                catch(IOException e) {
                    if(stage!="fail"||!e.Message.Contains("Injected stream failure"))throw;
                    Flag("interrupted");WaitFor("retry");
                    id=nas.Publish(store,git,Project,c.id,c.key);
                }
                Require(!inject,"sync barrier not triggered");
                Flag(stage+client+"id",id);
                WaitFor(stage+"done");
            }
            Require(!Directory.Exists(Path.Combine(work,".git")),"unexpected worktree mutation");
        }
        static Process Start(string run,bool net,string role) {
            var info=new ProcessStartInfo(typeof(NasRaceChecks).Assembly.Location,"worker "+run+" "+(net?"nas":"local")+" "+role) {
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory
            };
            if(net)info.EnvironmentVariables["PARTTREE_TEST_SHARE"]=networkRoot;
            return Process.Start(info);
        }
        static Row[] Rows(NasStore nas,int count) {
            var list=Store.Json().Deserialize<Listing>(Json(nas.List()));
            Require(list.rows.Length==count && list.rejected==0,"unexpected published version count: "+list.rows.Length+" vs "+count);
            return list.rows;
        }
        static string RecordPath(string id){return Path.Combine(share,"PartTree-v1","versions",id+".json");}
        static string ObjectPath(string hash){return Path.Combine(share,"PartTree-v1","objects",hash.Substring(0,2),hash);}
        static void Remember(string file,string hash){
            Require(Regex.IsMatch(hash,@"\A[0-9a-f]{64}\z")&&Program.Hash(File.ReadAllBytes(file))==hash,"unexpected bytes");
            ownedFiles[file]=hash;
            string dir=Path.GetDirectoryName(file);
            while(dir!=share){
                Require(dir.StartsWith(share+"\\",StringComparison.OrdinalIgnoreCase),"outside sandbox");
                ownedDirs.Add(dir);
                dir=Path.GetDirectoryName(dir);
            }
        }
        static void Verify(Row row,int variant,Store dest,string target,NasStore nas) {
            var r=row.record;
            Require(r.projectId==Project&&r.count==names.Length&&r.bytes==lengths.Sum(),"metadata");
            Remember(RecordPath(row.id),row.id);
            Remember(Path.Combine(share,"PartTree-v1","manifests",r.key+".json"),r.key);
            string path=nas.Take(dest,row.id,target);
            Require(Directory.GetFiles(path,"*",SearchOption.AllDirectories).Length==names.Length,"missing CAD file");
            for(int i=0;i<names.Length;i++){
                var hash=Program.Hash(Payload(i,variant));
                Require(Program.Hash(File.ReadAllBytes(Path.Combine(path,names[i])))==hash,"mixed content");
                Remember(ObjectPath(hash),hash);
            }
            fingerprints[path]=row.id;
        }
        static void Hold(string tag,int count,NasStore shareView,params string[] roles) {
            foreach(string role in roles) WaitFor(tag+role);
            var tmp=Directory.GetFiles(share,".tmp-*",SearchOption.AllDirectories);
            Require(tmp.Length==roles.Length,"unexpected number of uncommitted files");
            foreach(string role in roles) {
                var path=tmp.Single(x=>Path.GetFileName(x)==File.ReadAllText(Signal(tag+role)));
                bool denied=false;
                try{using(var f=File.OpenRead(path)){}}
                catch(IOException ex){denied=(ex.HResult&65535)==32;}
                Require(denied,"second process bypassed the writing handle");
            }
            Rows(shareView,count);
            Flag(tag+"go");
        }
        static void NoTemps() {
            Require(Directory.GetFiles(share,".tmp-*",SearchOption.AllDirectories).Length==0,"temporary file leaked");
        }
        static void Clean() {
            // Only remove previously identified test files whose bytes still match.
            Require(Path.GetFileName(share)=="local-share"||Regex.IsMatch(Path.GetFileName(share),@"\A\.parttree-race-[a-f0-9]{24}\z"),"unrecognised test directory");
            foreach(string folder in ownedDirs.Concat(new[]{share}))
                Require((File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0,"unexpected link");
            foreach(var file in ownedFiles) {
                Require(file.Key.StartsWith(share+"\\",StringComparison.OrdinalIgnoreCase),"cleanup path");
                Require((File.GetAttributes(file.Key)&FileAttributes.ReparsePoint)==0,"unexpected link");
                Require(Program.Hash(File.ReadAllBytes(file.Key))==file.Value,"changed by other process");
            }
            foreach(var file in ownedFiles)File.Delete(file.Key);
            foreach(var dir in ownedDirs.OrderByDescending(x=>x.Length))Directory.Delete(dir,false);
            Directory.Delete(share,false);
            Require(!Directory.Exists(share),"test directory remains");
        }

        static string Published(string tag){WaitFor(tag+"id");return File.ReadAllText(Signal(tag+"id"));}
        static void Run(bool net) {
            string run=Guid.NewGuid().ToString("N").Substring(0,24);
            share=ShareDir(run,net);
            Program.Home=home;
            Directory.CreateDirectory(home);
            var dest=new Store(Path.Combine(home,"reader"));
            string copies=Path.Combine(home,"copies");
            Directory.CreateDirectory(copies);
            Console.WriteLine("Local: "+home);
            Console.WriteLine("Test share: "+share);
            Require(CreateDirectory(share,IntPtr.Zero),"exclusive temp folder creation failed");
            var nas=new NasStore(share);
            var watch=Stopwatch.StartNew();
            Rows(nas,0);
            using(var a=Start(run,net,"A"))
            using(var b=Start(run,net,"B")){
                Console.WriteLine("Writer A pid "+a.Id+", writer B pid "+b.Id+", reader pid "+Process.GetCurrentProcess().Id);
                Require(a.Id!=b.Id,"distinct client processes required");
                Hold("same",0,nas,"A","B");
                Pass("两个写入进程各写入 128 KiB 时，第三进程看不到未完成版本，独占写入生效");
                string sharedId=Published("sameA");
                Require(sharedId==Published("sameB"),"simultaneous publish changed identity");
                var root=Rows(nas,1).Single();
                Require(root.id==sharedId,"wrong version published");
                Verify(root,0,dest,copies,nas);NoTemps();
                Pass("并发上传同一 R01 只生成一条记录，5 份文件恢复完整");
                Flag("samedone");
                Hold("fork",1,nas,"A","B");
                var idA=Published("forkA");var idB=Published("forkB");
                var rows=Rows(nas,3);
                Require(idA!=idB&&rows.Count(x=>x.record.version=="S01")==2,"lost divergent version");
                var ra=rows.Single(x=>x.id==idA&&x.record.branch=="A");
                var rb=rows.Single(x=>x.id==idB&&x.record.branch=="B");
                Require(ra.record.oid!=rb.record.oid,"branch identity lost");
                Verify(ra,1,dest,copies,nas);Verify(rb,2,dest,copies,nas);
                NoTemps();Pass("同名 S01 两个分支均保留，Git 提交号不同，上壳内容未串版");
                Flag("forkdone");
                Hold("fail",3,nas,"A");
                WaitFor("interrupted");NoTemps();Rows(nas,3);
                Pass("S02 上传 128 KiB 后注入写入中断，原有 3 版可见且无残留临时文件");
                Flag("retry");var retry=Published("failA");
                var final=Rows(nas,4).Single(x=>x.id==retry&&x.record.version=="S02");
                Verify(final,3,dest,copies,nas);
                NoTemps();Pass("手动重试后只新增一份完整 S02");
                Flag("faildone");
                Require(a.WaitForExit(30000)&&b.WaitForExit(30000)&&a.ExitCode==0&&b.ExitCode==0,"writer failed");
            }
            var blockedPath=ObjectPath(Program.Hash(Payload(1,3)));
            var latest=Rows(nas,4).Single(x=>x.record.version=="S02");
            string recovery=Path.Combine(home,"retry");
            Directory.CreateDirectory(recovery);
            bool failed=false;
            using(var blocker=File.Open(blockedPath,FileMode.Open,FileAccess.Read,FileShare.None)){
                try{nas.Take(dest,latest.id,recovery);}catch(IOException){failed=true;}
            }
            Require(failed&&Directory.GetDirectories(recovery).Length==1&&Directory.GetDirectories(recovery).All(x=>x.EndsWith(".partial")),"failed read looked complete");
            Verify(latest,3,dest,recovery,nas);
            Pass("读取中途被锁时只保留本机 .partial，解锁后取出新副本完整");
            var files=Directory.GetFiles(share,"*",SearchOption.AllDirectories);
            Require(files.Length==ownedFiles.Count&&files.All(x=>ownedFiles.ContainsKey(x)),"unexpected shared objects");
            int n=Directory.GetFiles(Path.Combine(share,"PartTree-v1","objects"),"*",SearchOption.AllDirectories).Length;
            Require(n==7&&files.Length==15,"deduplication failed");
            Pass("4 份版本共 20 个文件引用，只存储 7 份独立内容、4 份清单和 4 条记录");
            var elapsed=watch.ElapsedMilliseconds;
            Clean();Pass("仅清理本轮已校验的 15 个共享文件及空测试目录，完成后目录不存在");
            Store.Atomic(Path.Combine(home,"report.json"),Json(new{passed,realShare=net,share,elapsedMs=elapsed,filesPerVersion=names.Length,
                bytesPerVersion=lengths.Sum(),versions=4,uniqueObjects=n,copiesVerified=fingerprints.Count,cleaned=true}));
            Console.WriteLine("PASS "+passed.Count+" checks, "+elapsed+" ms before cleanup.");
        }
        public static int Main(string[] args){
            try {
                if(args.Length==4&&args[0]=="worker"){
                    Require(args[3]=="A"||args[3]=="B","role");
                    Require(args[2]=="nas"||args[2]=="local","invalid mode");
                    networkRoot=Environment.GetEnvironmentVariable("PARTTREE_TEST_SHARE");
                    share=ShareDir(args[1],args[2]=="nas");
                    Require(Directory.Exists(home)&&Directory.Exists(share),"missing isolated folder");
                    Sender(args[3]);
                }else {
                    Require(args.Length==0||args.Length==2&&args[0]=="--nas","usage: NasRaceChecks.exe [--nas <UNC test directory>]");
                    if(args.Length==2)networkRoot=args[1];
                    Run(args.Length>0);
                }
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
