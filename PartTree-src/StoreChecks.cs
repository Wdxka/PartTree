using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form { }

    static class StoreChecks {
        sealed class Fixture {
            public readonly string Home, Work, Target, Token;
            public readonly Store Store;
            public Fixture(string root) {
                Home = Path.Combine(root, "home");
                Work = Path.Combine(root, "work");
                Target = Path.Combine(root, "target");
                Directory.CreateDirectory(Work);
                Directory.CreateDirectory(Target);
                Program.Home = Home;
                Store = new Store(Home);
                Token = Store.Register(Work);
            }
            public void Write(string relativePath, string contents) {
                string path = Path.Combine(Work, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, contents, Program.Utf);
            }
            public string ObjectPath(string hash) {
                return Path.Combine(Home, "objects", hash.Substring(0, 2), hash);
            }
        }

        sealed class Change {
            public string p { get; set; }
            public string op { get; set; }
        }
        sealed class CaptureResult {
            public string key { get; set; }
            public int count { get; set; }
            public long bytes { get; set; }
            public List<Change> changes { get; set; }
        }

        static void Check(bool condition, string detail) {
            if (!condition) throw new Exception(detail);
        }

        static void Reject<T>(Action operation, string message) where T : Exception {
            try { operation(); }
            catch (T error) {
                Check(error.Message.Contains(message), "Unexpected rejection: " + error.Message);
                return;
            }
            throw new Exception("Operation should have been rejected: " + message);
        }

        static CaptureResult Capture(Fixture f, string previous) {
            var json = Store.Json();
            return json.Deserialize<CaptureResult>(json.Serialize(f.Store.Capture(f.Token, previous)));
        }

        static void ChangesAndDeduplication(Fixture f) {
            f.Write(@"组件\上壳.SLDPRT", "same");
            f.Write("装配.sldasm", "same");
            f.Write("删除.slddrw", "drop");
            f.Write("~$readme.txt", "ignored");
            f.Write("~temp.sldprt", "ignored");
            f.Write(".scratch.sldasm", "ignored");
            f.Write(@"组件\上壳.SLDPRT.tmp", "ignored");
            var initial = Capture(f, "");
            Check(initial.count == 3 && initial.bytes == 12, "CAD filter or counters failed");
            Check(initial.changes.All(change => change.op == "新增"), "Initial changes should be additions");
            string objects = Path.Combine(f.Home, "objects");
            Check(Directory.GetFiles(objects, "*", SearchOption.AllDirectories).Length == 2, "Equal contents were stored twice");
            f.Write("~temp.sldprt", "changed, still ignored");
            var unchanged = Capture(f, initial.key);
            Check(unchanged.key == initial.key && unchanged.changes.Count == 0, "Unchanged snapshot acquired a new version");

            f.Write(@"组件\上壳.SLDPRT", "edit");
            File.Delete(Path.Combine(f.Work, "删除.slddrw"));
            f.Write("新增.slddrw", "same");
            var next = Capture(f, initial.key);
            Check(next.key != initial.key && next.count == 3, "Changed snapshot has wrong identity or file count");
            var changes = next.changes.ToDictionary(change => change.p, change => change.op);
            Check(changes.Count == 3 && changes[@"组件\上壳.SLDPRT"] == "修改" &&
                changes["删除.slddrw"] == "移除" && changes["新增.slddrw"] == "新增", "Change list is incorrect");
            Check(Directory.GetFiles(objects, "*", SearchOption.AllDirectories).Length == 3, "Unexpected object count after edit");
            Check(f.Store.Files(initial.key).Any(entry => entry.p == "删除.slddrw"), "Old manifest changed");
        }

        static void ExchangeChanges(Fixture f) {
            f.Write("模型.SLDPRT","sw");
            var original=Capture(f,"");
            const string step=@"导出\模型.StEp";
            f.Write(step,"ISO-10303-21;A");
            var added=Capture(f,original.key);
            Check(added.key!=original.key&&added.changes.Count==1&&added.changes[0].p==step&&added.changes[0].op=="新增",
                "Adding only a STEP file must advance the working snapshot");
            f.Write("~$模型.step","lock");
            f.Write(".part.stp","temporary");
            f.Write("模型.step.tmp","temporary");
            f.Write("模型.step.exe","not CAD");
            Check(Capture(f,added.key).key==added.key,"Temporary files or program files recorded");
            using(var watcher=new CadMonitor()) {
                var json=Store.Json();
                Func<string,CaptureResult> poll=key=>json.Deserialize<CaptureResult>(json.Serialize(watcher.Poll(f.Store,f.Token,key)));
                Check(poll(added.key).key==added.key,"Initial STEP watch");
                var reads=f.Store.FilesHashed;
                f.Write(@"导出\备用.STP","part-B");
                Check(System.Threading.SpinWait.SpinUntil(()=>watcher.Ready,4000),"STP event not observed");
                var second=poll(added.key);
                Check(second.key!=null&&second.key!=added.key&&second.changes.Single().op=="新增"&&f.Store.FilesHashed==reads+1,
                    "Automatic STP addition should read only the new object; reads="+(f.Store.FilesHashed-reads)+" result="+json.Serialize(second));
                Check(!File.Exists(Path.Combine(f.Home,"manifests",second.key+".json")),"Scan wrote a STEP manifest");
                Check(poll(added.key).key==second.key&&f.Store.FilesHashed==reads+1,"Pending files vanished or were read twice");
                Check(Capture(f,added.key).key==second.key,"STEP upload differs from preview");
                reads=f.Store.FilesHashed;
                var stamp=File.GetLastWriteTimeUtc(Path.Combine(f.Work,step));
                f.Write(step,"ISO-10303-21;B");
                File.SetLastWriteTimeUtc(Path.Combine(f.Work,step),stamp);
                Check(System.Threading.SpinWait.SpinUntil(()=>watcher.Ready,4000),"STEP modification not observed");
                var changed=poll(second.key);
                Check(changed.key!=null&&changed.changes.Single().op=="修改"&&f.Store.FilesHashed==reads+1,"Same size STEP edit was missed");
                Check(poll(second.key).key==changed.key&&f.Store.FilesHashed==reads+1,"Unchanged STEP files were rescanned");
                Check(Capture(f,second.key).key==changed.key,"Revision upload differs from preview");
                File.Delete(Path.Combine(f.Work,step));
                var removed=Capture(f,changed.key);
                Check(removed.changes.Single().op=="移除"&&removed.changes[0].p==step,"STEP removal not detected");
                var copy=f.Store.Restore(added.key,f.Target);
                Check(File.ReadAllText(Path.Combine(copy,step))=="ISO-10303-21;A","Old STEP revision was not restored correctly");
            }
        }

        static void InspectWithoutWriting(Fixture f) {
            f.Write("零件.sldprt","A");
            var initial=Capture(f,"");
            File.Delete(Path.Combine(f.Work,"零件.sldprt"));
            var json=Store.Json();
            Func<CaptureResult> inspect=()=>json.Deserialize<CaptureResult>(json.Serialize(f.Store.Inspect(f.Token,initial.key)));
            var empty=inspect();
            Check(empty.count==0&&empty.changes.Single().op=="移除","Last removal was hidden");
            f.Write("零件.sldprt","A");
            f.Write("~$材料表.xlsx","skip");f.Write(@".git\config","skip");f.Write(@"PartTree-v1\objects\ab","skip");
            f.Write("Desktop.ini","skip");f.Write("icon.lnk","skip");f.Write("~$part.step","skip");
            Check(inspect().key==initial.key,"Revert did not clear changes or picked up noise");
            foreach(var file in new[]{"材料表.xlsx","说明.pdf","供应商.custom","README","零件.step.txt",@"子目录\尺寸.txt","空.txt"})
                f.Write(file,file=="空.txt"?"":"contents"+file);
            var staged=inspect();
            Check(staged.count==8&&staged.changes.Count==7&&staged.changes.All(c=>c.op=="新增"),"Project attachment detection");
            Check(!f.Store.Matches(f.Token,initial.key)&&f.Store.Matches(f.Token,staged.key),"Check before merging");
            using(var watcher=new CadMonitor()) {
                Func<CaptureResult> poll=()=>json.Deserialize<CaptureResult>(json.Serialize(watcher.Poll(f.Store,f.Token,initial.key)));
                Check(poll().key==staged.key,"Attachment detection differs when polling");
                var reads=f.Store.FilesHashed;
                f.Write("说明.pdf","contents说明.PDF");
                Check(System.Threading.SpinWait.SpinUntil(()=>watcher.Ready,4000),"PDF change not noticed");
                Check(poll().key!=staged.key&&f.Store.FilesHashed==reads+1,"Only the modified PDF should be read");
                f.Write("说明.pdf","contents说明.pdf");
            }
            Check(Directory.GetFiles(Path.Combine(f.Home,"manifests")).Length==1&&
                Directory.GetFiles(Path.Combine(f.Home,"objects"),"*",SearchOption.AllDirectories).Length==1&&
                !File.Exists(Path.Combine(f.Home,"projects.json")),"Inspect must not write pending changes anywhere");
            var next=Capture(f,initial.key);
            var copied=f.Store.Restore(next.key,f.Target);
            Check(next.key==staged.key&&File.ReadAllText(Path.Combine(copied,"供应商.custom"))=="contents供应商.custom"&&
                new FileInfo(Path.Combine(copied,"空.txt")).Length==0,"Manual upload / restore attachments");
        }

        static void RestoreAndPersistence(Fixture f) {
            string nestedFile = @"零件\上壳.SLDPRT";
            f.Write(nestedFile, "original");
            string key = f.Store.Snapshot(f.Token);
            f.Write(nestedFile, "current");
            File.WriteAllText(Path.Combine(f.Target, "现有.SLDPRT"), "keep", Program.Utf);
            f.Store.Save("{\"name\":\"旧项目\"}");
            const string updatedIndex = "{\"name\":\"当前项目\"}";
            f.Store.Save(updatedIndex);
            var reopened = new Store(f.Home);
            Check(reopened.Load() == updatedIndex, "Metadata did not survive reopening");
            Check(reopened.Register(f.Work) == f.Token && reopened.Folder(f.Token) == f.Work, "Folder registry did not survive reopening");
            Check(reopened.Files(key).Single().p == nestedFile, "Version manifest did not survive reopening");
            string first = reopened.Restore(key, f.Target);
            string second = reopened.Restore(key, f.Target);
            Check(first != second && Path.GetDirectoryName(first) == f.Target && Path.GetDirectoryName(second) == f.Target, "Restore did not allocate independent child folders");
            Check(File.ReadAllText(Path.Combine(first, nestedFile)) == "original" &&
                File.ReadAllText(Path.Combine(second, nestedFile)) == "original", "Historical contents were not restored");
            Check(File.ReadAllText(Path.Combine(f.Work, nestedFile)) == "current" &&
                File.ReadAllText(Path.Combine(f.Target, "现有.SLDPRT")) == "keep", "Restore modified existing files");
        }

        static void AtomicContention(Fixture f) {
            var file=Path.Combine(f.Home,"queue.ptf");
            Store.Atomic(file,"first");
            Store.Atomic(file,"second");
            // Hold the old backup, then the primary file, exactly as a
            // short-lived Windows reader that does not share delete access.
            foreach(var target in new[]{file+".bak",file}) {
                var before=File.ReadAllText(file);
                using(var reader=File.OpenRead(target)) {
                    var release=new System.Threading.Thread(()=>{System.Threading.Thread.Sleep(70);reader.Dispose();});
                    release.Start();
                    try { Store.Atomic(file,before+"-next"); }
                    finally { release.Join(); }
                }
                Check(File.ReadAllText(file)==before+"-next"&&File.ReadAllText(file+".bak")==before,
                    "Transient contention lost the primary or previous data");
            }
            using(var reader=File.OpenRead(file)) {
                bool stopped=false;
                try { Store.Atomic(file,"blocked"); }
                catch(IOException) { stopped=true; }
                catch(UnauthorizedAccessException) { stopped=true; }
                Check(stopped&&File.ReadAllText(file)=="second-next-next","Persistent contention overwrote existing data");
            }
            Check(!Directory.EnumerateFiles(f.Home,"*.tmp").Any(),"Temporary metadata left behind");
        }

        static void NestedRestore(Fixture f) {
            f.Write("part.sldprt", "original");
            string key = f.Store.Snapshot(f.Token);
            string child = Path.Combine(f.Work, "nested");
            Directory.CreateDirectory(child);
            Reject<IOException>(() => f.Store.Restore(key, f.Work), "以免副本被重复收录");
            Reject<IOException>(() => f.Store.Restore(key, child), "以免副本被重复收录");
            Reject<IOException>(() => f.Store.Register(f.Home), "PartTree 数据目录之外");
            Check(Directory.GetFileSystemEntries(child).Length == 0, "Rejected restore left files in the source tree");
        }

        static void Integrity(Fixture f) {
            const string path = "part.sldprt";
            f.Write(path, "before");
            string key = f.Store.Snapshot(f.Token);
            string hash = f.Store.Files(key).Single().h;
            File.WriteAllText(f.ObjectPath(hash), "broken", Program.Utf);
            Reject<InvalidDataException>(() => f.Store.Snapshot(f.Token), "存档校验失败");
            Reject<IOException>(() => f.Store.Restore(key, f.Target), "副本校验失败");
            Check(Directory.GetDirectories(f.Target).All(dir => dir.EndsWith(".partial", StringComparison.Ordinal)), "Invalid snapshot was published as a completed restore");
            Check(File.ReadAllText(Path.Combine(f.Work, path)) == "before", "Failed restore modified the workspace");

            string manifest = Path.Combine(f.Home, "manifests", key + ".json");
            File.AppendAllText(manifest, " ", Program.Utf);
            Reject<IOException>(() => f.Store.Files(key), "版本清单校验失败");
            Reject<InvalidDataException>(() => f.Store.Files("..\\outside"), "版本标识无效");
        }

        static void EmptyAndLocked(Fixture f) {
            f.Write("part.sldprt", "");
            Reject<IOException>(() => f.Store.Snapshot(f.Token), "正在保存或为空");
            f.Write("part.sldprt", "ready");
            string key = f.Store.Snapshot(f.Token);
            using (var handle = File.Open(Path.Combine(f.Work, "part.sldprt"), FileMode.Open, FileAccess.Write, FileShare.None)) {
                bool blocked = false;
                try { f.Store.Snapshot(f.Token); }
                catch (IOException) { blocked = true; }
                Check(blocked, "Snapshot read an exclusively opened file");
            }
            Check(f.Store.Snapshot(f.Token) == key, "Snapshot did not recover when the writer released the file");
        }

        static void MidSaveProtection(Fixture f) {
            string name="part.SLDPRT",path=Path.Combine(f.Work,name);
            f.Write(name,"before");
            string key=f.Store.Snapshot(f.Token);
            var time=File.GetLastWriteTimeUtc(path);
            Reject<IOException>(()=>f.Store.Snapshot(f.Token,null,(entry,hash)=>{
                System.Threading.Thread.Sleep(25);
                f.Write(name,"second");
                File.SetLastWriteTimeUtc(path,time);
            }),"保存期间工作目录发生了变化");
            Check(f.Store.Snapshot(f.Token)!=key,"changes after a rejected snapshot were lost");
        }

        static void WatchAndSharedRead(Fixture f) {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<96;i++)f.Write(@"组件\part"+i+".SLDPRT",i.ToString("000")+new String('A',131069));
            f.Write("主装配.SLDASM","asm");f.Write("工程图.SLDDRW","drw");
            string file=Path.Combine(f.Work,@"组件\part0.SLDPRT");
            string initial;
            // Imitate SW holding a read/write handle after Ctrl+S.
            using(var open=File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite))
                initial=f.Store.Snapshot(f.Token);
            using(var watcher=new CadMonitor()) {
                var json=Store.Json();
                Func<string,CaptureResult> poll=key=>json.Deserialize<CaptureResult>(json.Serialize(watcher.Poll(f.Store,f.Token,key)));
                Check(poll(initial).key==initial,"initial scan");
                long first=f.Store.FilesHashed;
                clock.Restart();
                for(int n=0;n<100;n++)Check(poll(initial).key==initial,"unchanged check");
                Console.WriteLine("98 CAD files, 100 unchanged polls, content reads "+(f.Store.FilesHashed-first)+", ms "+clock.ElapsedMilliseconds);
                Check(f.Store.FilesHashed==first,"unchanged CAD was re-read");
                f.Write("~$主装配.SLDASM","SW lock");
                var time=File.GetLastWriteTimeUtc(file);
                f.Write(@"组件\part0.SLDPRT","000"+new String('B',131069));File.SetLastWriteTimeUtc(file,time);
                Check(System.Threading.SpinWait.SpinUntil(()=>watcher.Events>0,2000),"missed notification");
                Check(poll(initial).key==null,"saved while writer still active");
                System.Threading.Thread.Sleep(1750);
                var changed=poll(initial);
                Check(changed.key!=null&&changed.key!=initial&&changed.changes.Count==1,"missed same-size timestamp-preserving edit");
                Check(f.Store.FilesHashed-first==1,"unrelated files hashed");
                Console.WriteLine("1 changed file, content reads "+(f.Store.FilesHashed-first));
                Check(poll(initial).key==changed.key&&f.Store.FilesHashed-first==1,"pending edit swallowed or rehashed");
                Check(f.Store.Snapshot(f.Token)==changed.key,"explicit upload must match preview");
                Check(poll(changed.key).key==changed.key,"switch to uploaded baseline");
                Directory.Move(Path.Combine(f.Work,"组件"),Path.Combine(f.Work,"部件"));
                System.Threading.Thread.Sleep(1750);
                var renamed=poll(changed.key);
                Check(renamed.key!=null&&renamed.changes.Count==192,"folder rename");
                Check(f.Store.Snapshot(f.Token)==renamed.key,"explicit rename upload");
                long prior=f.Store.FilesHashed;
                watcher.Invalidate();
                Check(poll(renamed.key).key==renamed.key&&f.Store.FilesHashed-prior==98,"overflow should rescan");
                prior=f.Store.FilesHashed;
                Check(f.Store.Snapshot(f.Token)==renamed.key&&f.Store.FilesHashed-prior==98,"manual check must rehash");
                watcher.CheckScope(null);
                prior=f.Store.FilesHashed;
                Check(poll(renamed.key).key==renamed.key&&f.Store.FilesHashed-prior==98,"switch should release stale cache");
            }
        }

        public static int Main(string[] args) {
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data-" + Guid.NewGuid().ToString("N"));
            var cases = new Action<Fixture>[] { ChangesAndDeduplication, ExchangeChanges, InspectWithoutWriting, RestoreAndPersistence, AtomicContention, NestedRestore, Integrity, EmptyAndLocked, MidSaveProtection, WatchAndSharedRead };
            Console.WriteLine("Test data: " + root);
            int failures = 0;
            foreach (var test in cases) {
                try {
                    test(new Fixture(Path.Combine(root, test.Method.Name)));
                    Console.WriteLine("PASS " + test.Method.Name);
                } catch (Exception error) {
                    ++failures;
                    Console.Error.WriteLine("FAIL " + test.Method.Name + ": " + error);
                }
            }
            return failures == 0 ? 0 : 1;
        }
    }
}
