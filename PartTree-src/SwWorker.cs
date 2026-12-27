using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace PartTree {
    // The gate is closed on timeout/stop. A slow COM read must never turn into
    // a write after the caller has been told that the operation has stopped.
    sealed class SwGate {
        int state; // 0 checking, 1 cancelled, 2 inside a non-interruptible write
        internal bool Writing { get { return Volatile.Read(ref state)==2; } }
        internal void Stop() { Interlocked.CompareExchange(ref state,1,0); }
        internal void Check() {
            if(Volatile.Read(ref state)==1)throw new OperationCanceledException("SW 请求已取消。");
        }
        internal void EnterWrite() {
            if(Interlocked.CompareExchange(ref state,2,0)!=0)throw new OperationCanceledException("SW 请求已取消。");
        }
    }
    sealed class SwWorker {
        [StructLayout(LayoutKind.Sequential)]
        struct Input { internal uint size,tick; }
        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref Input info);
        public static bool Idle() {
            var last=new Input { size=(uint)Marshal.SizeOf(typeof(Input)) };
            return GetLastInputInfo(ref last) && unchecked((uint)Environment.TickCount-last.tick)>=45000;
        }
        internal static long Milliseconds() { return (long)(Stopwatch.GetTimestamp()*(1000.0/Stopwatch.Frequency)); }
        sealed class Outcome<T> { internal T value;internal Exception error; }
        SwGate active;
        internal bool Busy { get {return Volatile.Read(ref active)!=null;} }
        internal bool Writing { get {var op=Volatile.Read(ref active);return op!=null&&op.Writing;} }
        internal void Stop() { var op=Volatile.Read(ref active);if(op!=null)op.Stop(); }
        internal async Task<T> Run<T>(Func<SwGate,T> work,int timeout=6000) {
            var gate=new SwGate();
            if(Interlocked.CompareExchange(ref active,gate,null)!=null)throw new IOException("上次 SW 操作尚未返回，未排队重复请求。");
            var done=new TaskCompletionSource<Outcome<T>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread=new Thread(()=>{
                var result=new Outcome<T>();
                try { result.value=work(gate); }
                catch(COMException ex) {
                    string reason=ex.ErrorCode==unchecked((int)0x800401E3)?"请确认 SW 已启动，且与 PartTree 使用相同的 Windows 用户和权限。":"请完成当前 SW 命令或关闭对话框后再试。";
                    result.error=new IOException("SW 未响应请求（0x"+ex.ErrorCode.ToString("X8")+"）。"+reason);
                }
                catch(Exception ex) { result.error=ex; }
                finally { Interlocked.CompareExchange(ref active,null,gate);done.TrySetResult(result); }
            });
            try {
                thread.Name="PartTree SW";
                thread.IsBackground=true;
                thread.Priority=ThreadPriority.BelowNormal;
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
            } catch { Interlocked.CompareExchange(ref active,null,gate);throw; }
            if(await Task.WhenAny(done.Task,Task.Delay(timeout))!=done.Task) {
                gate.Stop();
                throw new IOException(gate.Writing?"SW 写入超时，结果暂不确定。请回到 SW 核对，PartTree 不会重试。":"SW 响应超时，本次请求已停止。请检查 SW 窗口。");
            }
            var outcome=await done.Task;
            if(outcome.error!=null)throw outcome.error;
            gate.Check();
            return outcome.value;
        }
    }
}
