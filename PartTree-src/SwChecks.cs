using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form { }

    static class SwChecks {
        static int passed;
        static void Check(bool value,string name) {
            if(!value)throw new InvalidDataException("FAIL "+name);
            passed++;
        }
        static async Task<bool> Refuses(Func<Task> action) {
            try {await action();return false;} catch(IOException){return true;}
        }
        sealed class Rig {
            internal long now;
            internal bool idle=true;
            internal string home,file,work,token;
            internal Store store;
            internal SwFixture sw;
            internal SwProtection system;
            internal SwWorker worker=new SwWorker();
            internal Rig(string root,string name="上壳.SLDPRT",int type=1) {
                var dir=Path.Combine(root,Guid.NewGuid().ToString("N"));
                home=Path.Combine(dir,"home");
                store=new Store(Path.Combine(home,"vault"));
                work=Directory.CreateDirectory(Path.Combine(dir,"work")).FullName;
                file=Path.Combine(work,name);
                File.WriteAllText(file,"initial");
                token=store.Register(work);
                store.Save(Index());
                sw=new SwFixture(file);sw.doc.type=type;
                sw.onSave=()=>{File.WriteAllText(file,"saved "+sw.saves+"!");sw.doc.dirty=false;};
                system=new SwProtection(store,home,worker,sw.Connect,()=>now,()=>idle);
            }
            public string Index(string branch="work") {
                return Store.Json().Serialize(new {current="a",projects=new[]{new {id="a",demo=false,work=branch,branches=new[]{new {id=branch,token=token}}}}});
            }
            public async Task<SwProtection.Report> Arm() {
                var p=await system.Refresh();
                if(p.warn || p.preview.file==null)throw new IOException(p.status+" "+(p.preview==null?"":p.preview.document.reason));
                return await system.Arm(p.preview.ticket,3,sw.doc.type==2);
            }
            public async Task<SwProtection.Report> Next() {
                now+=180000;await system.Tick();return system.State();
            }
        }
        static async Task Test(string dir) {
            Program.Testing=true;
            var r=new Rig(dir);
            Check(SwScope.Read(r.Index().Insert(1,"\"removedProjects\":[\"a\"],"))==null,"removed project cannot arm a document");
            for(int i=0;i<100;i++)await r.Next();
            Check(r.sw.calls==0,"disabled idle calls");
            var first=await r.system.Refresh();
            Check(!first.armed&&first.preview.relative=="上壳.SLDPRT"&&r.sw.setters==0,"read only");
            string key=first.preview.ticket;
            Check(await Refuses(()=>r.system.Arm("invented",3,false)),"unknown ticket");
            Check(await Refuses(()=>r.system.Arm(key,0,false)),"invalid interval");
            Check(await Refuses(()=>r.system.Configure(key,0)),"recovery zero");
            Check(await Refuses(()=>r.system.Configure(key,121)),"recovery over 120");
            r.now+=180001;
            Check(await Refuses(()=>r.system.Arm(key,3,false)),"expired ticket");
            var state=await r.Arm();
            Check(state.armed&&r.sw.saves==0,"explicitly armed without writing");
            int calls=r.sw.calls;
            r.now+=179999;
            Check(!await r.system.Tick()&&calls==r.sw.calls,"before interval no COM");
            r.now++;r.idle=false;
            for(int i=0;i<60;i++){await r.system.Tick();r.now+=15000;}
            Check(r.sw.calls==calls&&r.sw.saves==0,"continuous input no COM");
            r.idle=true;r.sw.busy=true;
            state=await r.Next();
            Check(state.armed&&state.status.Contains("命令")&&r.sw.saves==0,"SW busy");
            r.sw.busy=false;r.sw.doc.reason="草图";
            state=await r.Next();
            Check(state.armed&&r.sw.saves==0,"sketch");
            r.sw.doc.reason="";r.sw.doc.path=Path.Combine(r.work,"另一个.SLDPRT");
            await r.Next();
            Check(r.sw.saves==0,"switched active window");
            r.sw.doc.path=r.file;r.sw.doc.dirty=false;
            await r.Next();
            Check(r.sw.saves==0&&!Directory.Exists(SwFile.BackupRoot(r.home)),"clean documents do not copy");
            r.sw.doc.dirty=true;
            state=await r.Next();
            Check(state.armed&&!state.warn&&state.lastSaved!=""&&r.sw.saves==1,"one save "+state.status);
            var backup=Path.Combine(r.system.BackupDirectory,"上壳.SLDPRT");
            Check(File.ReadAllText(r.file)=="saved 1!"&&File.ReadAllText(backup)=="initial","preserve disk original");
            await r.Next();
            Check(r.sw.saves==1,"no duplicate");
            r.sw.doc.dirty=true;r.sw.onSave=()=>File.WriteAllText(r.file,"another change");
            state=await r.Next();
            Check(state.armed&&File.ReadAllText(backup)=="saved 1!"&&Directory.GetFiles(r.system.BackupDirectory).Length==1,"rolling backup");
            r.sw.doc.dirty=true;
            r.sw.beforeSave=()=>{throw new SwDeferred("drawing not ready");};
            state=await r.Next();
            Check(state.armed&&state.status=="drawing not ready"&&File.ReadAllText(backup)=="saved 1!"&&
                Directory.GetFiles(r.system.BackupDirectory).Length==1,"deferred save cannot replace the last good backup");
            r.system.Stop("stopped");
            calls=r.sw.calls;
            Check(!(await r.Next()).armed&&r.sw.calls==calls,"stop cancels timer");
            r=new Rig(dir);
            var read=(await r.system.Refresh()).preview;
            r.sw.Session="other";
            Check((await r.system.Arm(read.ticket,5,false)).warn&&!r.system.Armed,"PID/restart before consent");
            await r.Arm();r.sw.Session="restarted";
            Check((await r.Next()).warn&&!r.system.Armed&&r.sw.saves==0,"PID/restart after consent");
            await r.Arm();r.store.Save(r.Index("b"));
            Check(!(await r.Next()).armed&&r.sw.saves==0,"branch on disk changed");
            await r.Arm();
            Check(r.system.ContextChanged(SwScope.Read(r.Index("c")))&&!r.system.Armed,"immediate disarm on branch switch");
            r=new Rig(dir);
            await r.Arm();
            DateTime time=File.GetLastWriteTimeUtc(r.file);
            File.WriteAllText(r.file,"changed");File.SetLastWriteTimeUtc(r.file,time);
            Check((await r.Next()).warn&&r.sw.saves==0&&File.ReadAllText(r.file)=="changed","external edit same length and write time");
            await r.Arm();
            r.sw.beforeSave=()=>File.WriteAllText(r.file,"manual save");
            Check((await r.Next()).warn&&r.sw.saves==0&&File.ReadAllText(r.file)=="manual save","file changed during COM checks");
            r.sw.beforeSave=()=>r.idle=false;
            await r.Arm();
            Check((await r.Next()).armed&&r.sw.saves==0,"resume input before write");
            r.idle=true;r.sw.beforeSave=()=>r.system.Stop("stop");
            await r.Next();
            Check(!r.system.Armed&&r.sw.saves==0,"stop during final check");
            r=new Rig(dir);
            r.sw.doc.path=Path.Combine(r.home,"foreign.SLDPRT");
            Check((await r.system.Refresh()).preview.file==null,"outside work");
            r.sw.doc.path=@"\\nas\team\上壳.SLDPRT";
            Check((await r.system.Refresh()).preview.file==null,"UNC before I/O");
            r.sw.doc.path=r.file;r.sw.oldFormat=true;
            Check((await r.system.Refresh()).preview.file==null,"no silent upgrade");
            r.sw.oldFormat=false;File.SetAttributes(r.file,FileAttributes.ReadOnly);
            Check((await r.system.Refresh()).preview.file==null,"filesystem readonly");
            File.SetAttributes(r.file,FileAttributes.Normal);
            r.sw.doc.type=2;
            Check((await r.system.Refresh()).preview.file==null,"extension mismatch");
            r=new Rig(dir,"上壳.SLDASM",2);
            key=(await r.system.Refresh()).preview.ticket;
            Check(await Refuses(()=>r.system.Arm(key,3,false)),"assembly consent");
            await r.Arm();await r.Next();
            Check(r.sw.saves==1,"explicit assembly current doc only");
            r=new Rig(dir,"上壳.SLDDRW",3);
            await r.Arm();await r.Next();
            Check(r.sw.saves==1,"drawing current doc only");
            r=new Rig(dir);
            await r.Arm();r.sw.errors=8192;
            state=await r.Next();await r.Next();
            Check(!state.armed&&state.warn&&state.status.Contains("8192")&&r.sw.saves==1&&state.lastSaved=="","reference-save error does not retry");
            r=new Rig(dir);
            await r.Arm();r.sw.warnings=2;
            state=await r.Next();
            Check(!state.armed&&state.warn&&state.status.Contains("警告")&&state.lastSaved=="","warning needs inspection");
            r=new Rig(dir);r.sw.onSave=null;
            await r.Arm();state=await r.Next();
            Check(!state.armed&&state.warn&&state.lastSaved=="","disk unchanged after claimed success");
            r=new Rig(dir);
            File.WriteAllText(SwFile.BackupRoot(r.home),"blocked");
            await r.Arm();
            Check((await r.Next()).warn&&r.sw.saves==0,"no free backup no write");
            r=new Rig(dir);
            key=(await r.system.Refresh()).preview.ticket;
            state=await r.system.Configure(key,1);
            Check(!state.warn&&r.sw.setters==0,"matching preference no writes");
            r.sw.prefs.interval=10;
            Check((await r.system.Configure(state.preview.ticket,5)).warn&&r.sw.setters==0,"external preferences win");
            r.sw.prefs.enabled=false;r.sw.prefs.mode=1;r.sw.prefs.directory="original";
            var original=r.sw.prefs.Copy();r.sw.failEnabled=true;
            key=(await r.system.Refresh()).preview.ticket;
            Check((await r.system.Configure(key,5)).warn&&r.sw.prefs.Same(original),"unconfirmed toggle rolls back all preferences");
            r.sw.failEnabled=false;r.sw.failInterval=true;
            key=(await r.system.Refresh()).preview.ticket;
            Check((await r.system.Configure(key,5)).warn&&r.sw.prefs.Same(original),"rejected interval rolls back mode");
            r.sw.failInterval=false;key=(await r.system.Refresh()).preview.ticket;
            state=await r.system.Configure(key,5);
            Check(!state.warn&&r.sw.prefs.enabled&&r.sw.prefs.interval==5&&r.sw.prefs.mode==2&&r.sw.prefs.directory=="original","confirmed recovery settings");
            var worker=new SwWorker();
            int writes=0;
            using(var release=new ManualResetEventSlim(false)) {
                Check(await Refuses(()=>worker.Run(g=>{release.Wait(2000);g.EnterWrite();writes++;return true;},60)),"timeout returns");
                Check(worker.Busy&&await Refuses(()=>worker.Run(g=>true)),"single flight while delayed");
                release.Set();
                Check(SpinWait.SpinUntil(()=>!worker.Busy,2000)&&writes==0,"timeout cannot cause delayed save");
            }
            using(var release=new ManualResetEventSlim(false)) {
                Check(await Refuses(()=>worker.Run(g=>{g.EnterWrite();writes++;release.Wait(2000);return true;},150)),"uncertain write time out");
                Check(worker.Writing&&writes==1,"pending write remains owned");
                release.Set();
                Check(SpinWait.SpinUntil(()=>!worker.Busy,2000),"unblocked worker");
            }
            Check(await worker.Run(g=>Thread.CurrentThread.GetApartmentState()==ApartmentState.STA),"STA");
        }
        static void Collaboration(string dir) {
            var share=Directory.CreateDirectory(Path.Combine(dir,"collaboration-share")).FullName;
            var a=new NasCollab(Path.Combine(dir,"client-a"),new NasStore(share));
            var b=new NasCollab(Path.Combine(dir,"client-b"),new NasStore(share));
            Check(a.Read("P1").revision==0&&Directory.GetFileSystemEntries(share).Length==0,"read-only collaboration polling creates no folders");
            var first=a.Save("P1","项目一","lead","alice","R01","{\"tasks\":[]}","[]",0);
            Check(!first.queued&&first.revision==1,"collab initial atomic publish");
            Check(b.Read("P1").revision==1,"collab second client reads state");
            var next=a.Save("P1","项目一","lead","alice","R02","{\"tasks\":[1]}","[{\"id\":\"r1\",\"status\":\"待审核\"}]",1);
            Check(!next.queued&&next.revision==2&&next.head=="R02","collab binds tasks and reviews to head");
            var stale=b.Save("P1","项目一","lead","bob","R03","{\"tasks\":[2]}","[]",1);
            Check(stale.queued&&stale.error.Contains("已被其他成员更新"),"collab rejects stale overwrite");
            var latest=a.Read("P1");Check(latest.revision==2&&latest.tasks.Contains("1"),"collab keeps remote state after conflict");
            // Both users race from the same revision. Exactly one writer
            // may commit; the other remains queued with its own draft.
            var gate=new ManualResetEventSlim();
            var one=Task.Run(()=>{gate.Wait();return a.Save("P2","项目二","lead","alice","R01","{\"tasks\":[1]}","[]",0);});
            var two=Task.Run(()=>{gate.Wait();return b.Save("P2","项目二","lead","bob","R01","{\"tasks\":[2]}","[]",0);});
            gate.Set();Task.WaitAll(one,two);
            Check(one.Result.queued!=two.Result.queued&&a.Read("P2").revision==1,"concurrent collaboration saves admit one writer per revision");
            Check(a.Read("P2").updatedBy==(one.Result.queued?"bob":"alice"),"the losing collaboration draft cannot replace the winner");
            Check(!File.Exists(Path.Combine(share,"PartTree-v1","collaboration","P2",".lock")),"file server released the write claim");
            var disconnect=Directory.CreateDirectory(Path.Combine(dir,"drop-test")).FullName;
            var third=new NasCollab(Path.Combine(dir,"offline-work"),new NasStore(disconnect));
            Check(!third.Save("P3","项目三","lead","user","R01","{}","[]",0).queued,"publish snapshot before interruption");
            Directory.Move(disconnect,disconnect+".offline");
            Check(third.Read("P3").queued&&third.Save("P3","项目三","lead","user","R02","{}","[]",1).queued&&!Directory.Exists(disconnect),
                "offline reads use the cache and queued writes never recreate the share root");
            Directory.Move(disconnect+".offline",disconnect);third.Flush("P3");
            Check(third.Read("P3").revision==2&&third.Read("P3").head=="R02","reconnect safely flushes the offline revision");
            var offline=new NasCollab(Path.Combine(dir,"client-c"),new NasStore(""));
            Check(offline.Save("P1","项目一","lead","carol","R04","{\"tasks\":[]}","[]",0).queued,"collab queues offline edit");
        }
        public static int Main() {
            try {
                string dir=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sw-test-"+Guid.NewGuid().ToString("N"))).FullName;
                Test(dir).GetAwaiter().GetResult();
                Console.WriteLine("PASS "+passed+" SolidWorks protection checks with a synthetic session");
                int swCount=passed;
                Collaboration(dir);
                Console.WriteLine("PASS "+(passed-swCount)+" collaboration checks");
                return 0;
            } catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
        }
    }
}
