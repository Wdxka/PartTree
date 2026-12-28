using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PartTree {
    sealed partial class Desktop {
        RemoteSources remotes;
        RemoteFixture remoteFixture;
        int remoteTransfers;
        string remoteTipProject;
        CancellationTokenSource readingRemote;

        void StopRemotes() {
            if(readingRemote!=null)readingRemote.Cancel();
            readingRemote=null;
            remotes=null;
            remoteTipProject=null;
        }
        void OpenRemotes() {
            StopRemotes();
            var read=account.ManifestReader();
            if(Program.Testing){
                if(remoteFixture==null)remoteFixture=new RemoteFixture();
                read=()=>remoteFixture.Get;
            }
            remotes=new RemoteSources(store,new GitHubManifest(read));
            gitVault.VerifiedImport=remotes.VerifiedImport;
        }
        async void FinishRemote(Task<object> job,CancellationTokenSource stop) {
            try { await job; } catch(Exception) { /* A discarded read cannot apply a version. */ }
            finally {
                if(readingRemote==stop)readingRemote=null;
                stop.Dispose();
            }
        }
        static async Task<bool> InTime(Task job,CancellationToken stop,Stopwatch heartbeat,int limit) {
            while(!job.IsCompleted) {
                int waitMs=Math.Max(1,limit-(int)heartbeat.ElapsedMilliseconds);
                if(await Task.WhenAny(job,Task.Delay(waitMs,stop))==job)return true;
                if(stop.IsCancellationRequested||heartbeat.ElapsedMilliseconds>=limit)return false;
            }
            return true;
        }
        async Task<object> RemoteCommand(string cmd,Dictionary<string,object> msg) {
            var service=remotes;
            var local=store;
            if(service==null)throw new IOException("请重新登录。");
            if(Program.Testing&&cmd=="remoteFixtureTest")return remoteFixture.Change(Str(msg,"step"),local,Str(msg,"token"));
            if(cmd=="remotePick"||cmd=="remotePickCad") {
                if(Program.Testing){string selected=remoteFixture.selection;remoteFixture.selection=null;return selected;}
                var purpose=cmd=="remotePickCad"?ExplorerPicker.Purpose.Cad:
                    Str(msg,"kind")=="share"?ExplorerPicker.Purpose.Shared:ExplorerPicker.Purpose.Project;
                return await Pick(purpose,Str(msg,"root"));
            }
            if(cmd=="remoteNotify") {
                string message=Str(msg,"message");
                if(!Program.Testing&&(!Visible||WindowState==FormWindowState.Minimized||Form.ActiveForm!=this)&&tray!=null&&message.Length>0){
                    remoteTipProject=Str(msg,"project");
                    tray.ShowBalloonTip(5000,"PartTree · 远端仓库",message.Substring(0,Math.Min(220,message.Length)),ToolTipIcon.Info);
                }
                return true;
            }
            if(cmd=="remoteCancel") {
                if(readingRemote!=null)readingRemote.Cancel();
                return true;
            }
            if(cmd!="remoteBrowse"&&cmd!="remoteInspect"&&cmd!="remoteBranches"&&cmd!="remoteCheck"&&cmd!="remotePull")throw new IOException("未知的远端操作。");
            if(readingRemote!=null)throw new IOException("上次远端读取仍在进行，请稍后重试。");
            var stop=readingRemote=new CancellationTokenSource();
            bool draining=false;
            var heartbeat=Stopwatch.StartNew();
            var throttle=Stopwatch.StartNew();
            string last="";
            var request=Str(msg,"request");
            Action<string,long,long> report=(stage,done,total)=>{
                if(throttle.ElapsedMilliseconds<220&&last!=""&&total>0)return;
                throttle.Restart();last=stage;
                if(exiting||IsDisposed||stop.IsCancellationRequested||!IsHandleCreated)return;
                BeginInvoke((Action)(()=>{
                    if(stop!=readingRemote||exiting||IsDisposed||web.CoreWebView2==null)return;
                    heartbeat.Restart();
                    web.CoreWebView2.PostWebMessageAsJson(Store.Json().Serialize(new {remoteProgress=new {request,stage,done,total}}));
                }));
            };
            service.Progress=report;
            try {
                string previous=Str(msg,"previous");
                if(cmd=="remotePull") {
                    string dest=null;
                    if(previous=="") {
                        dest=Program.Testing?Path.Combine(Program.Home,"remote-downloads"):await Pick(ExplorerPicker.Purpose.Copy);
                        if(dest==null)return null;
                        if(Program.Testing)Directory.CreateDirectory(dest);
                        dest=local.OutputFolder(dest);
                    }
                    RemoteSources.Result view;
                    ++remoteTransfers;
                    try {
                        var transfer=Task.Run<object>(()=>service.Pull(Str(msg,"ticket"),previous,dest,stop.Token));
                        heartbeat.Restart();
                        if(!await InTime(transfer,stop.Token,heartbeat,120000)) {
                            bool cancelled=stop.IsCancellationRequested;
                            stop.Cancel();draining=true;
                            FinishRemote(transfer,stop);
                            if(cancelled)throw new OperationCanceledException();
                            throw new IOException("下载长时间没有响应，未更新本机版本。请检查网络后重新对比。");
                        }
                        view=(RemoteSources.Result)await transfer;
                    } finally {--remoteTransfers;}
                    if(service!=remotes)throw new IOException("登录账号已切换，请重新对比。");
                    stop.Token.ThrowIfCancellationRequested();
                    if(dest==null)return new {view};
                    report("创建本机工作副本",0,0);
                    return await Disk(()=>{
                        stop.Token.ThrowIfCancellationRequested();
                        string path=local.Restore(view.key,dest,null,null,stop.Token);
                        return new {view,path,token=local.Register(path)};
                    });
                }
                var history=cmd=="remoteCheck"&&Str(msg,"history")=="yes";
                if(history)CheckNasGeneration(msg);
                var address=nas.Root;
                var job=Task.Run<object>(()=>{
                    if(cmd=="remoteInspect")return LocationPreview.Read(local,Str(msg,"root"),stop.Token);
                    if(cmd=="remoteBrowse")return service.Browse(Str(msg,"root"));
                    if(cmd=="remoteBranches")return service.Branches(Str(msg,"repo"),stop.Token);
                    var source=Store.Json().Deserialize<RemoteSources.Source>(Str(msg,"source"));
                    if(history&&(source.kind!="share"||!String.Equals(NasSettings.Normalize(source.root),address,StringComparison.OrdinalIgnoreCase)||
                        String.IsNullOrEmpty(Str(msg,"picked"))||String.IsNullOrEmpty(Str(msg,"project"))))
                        throw new IOException("请从当前 NAS 列表选择要收取的版本。");
                    return service.Check(source,previous,Str(msg,"poll")=="yes",stop.Token,Str(msg,"project"),Str(msg,"picked"),history);
                });
                var limit=cmd=="remoteInspect"?10000:cmd=="remoteBrowse"?30000:120000;
                if(!await InTime(job,stop.Token,heartbeat,limit)) {
                    bool cancelled=stop.IsCancellationRequested;
                    stop.Cancel();
                    draining=true;
                    FinishRemote(job,stop);
                    throw new IOException(cancelled?"已取消远端检查。":"远端读取超时，请检查网络、访问权限或缩小目录范围。");
                }
                var result=await job;
                if(history)CheckNasGeneration(msg);
                if(service!=remotes)throw new IOException("登录账号已切换，请重新对比。");
                return result;
            } catch(OperationCanceledException) { throw new IOException("已取消远端操作，已保存的版本保持不变。"); }
            finally {
                if(!draining) {
                    service.Progress=delegate {};
                    if(readingRemote==stop)readingRemote=null;
                    stop.Cancel();stop.Dispose();
                }
            }
        }
    }
}
