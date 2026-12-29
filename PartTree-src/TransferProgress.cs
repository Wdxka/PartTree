using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading;

namespace PartTree {
    // One reporter per RPC. Content, absolute paths and credentials never go
    // into progress messages. Only the native caller chooses the stage labels.
    internal sealed class TransferProgress {
        internal sealed class Update {
            public string stage,action,file,unit;
            public int index,count;
            public long bytes,length,total;
            public double done;
            public bool complete;
        }

        readonly Action<Update> send;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly int interval;
        long next;
        internal TransferProgress(Action<Update> send,int milliseconds=125) {
            this.send=send;interval=milliseconds;
        }
        internal static void Status(TransferProgress progress,string stage) {
            if(progress!=null)progress.Report(new Update{stage=stage});
        }
        internal void Received(string stage,long bytes,long size,bool complete=false) {
            if(bytes>0&&!complete&&!Due())return;
            Report(new Update{stage=stage,unit="bytes",done=bytes,total=Math.Max(0,size),complete=complete});
        }
        bool Due(){return clock.ElapsedMilliseconds>=next;}
        internal void Report(Update data) {
            next=clock.ElapsedMilliseconds+interval;
            send(data);
        }

        // Each distinct file contributes its logical size once to its batch.
        // A copy and its read-back share that weight. The secondary counter
        // always describes real bytes of the current pass, never a synthetic
        // network byte count. Empty batches fall back to counting files.
        internal sealed class Batch {
            readonly TransferProgress owner;
            readonly string stage;
            readonly long total;
            readonly int count;
            int index;
            long before,length;
            string file;
            internal string Version="";
            internal Batch(TransferProgress owner,string stage,long total,int count) {
                this.owner=owner;this.stage=stage;this.total=total;this.count=count;
            }
            internal Batch(TransferProgress owner,string stage,List<Store.Entry> files)
                :this(owner,stage,owner==null?0:files.Sum(x=>x.size),files.Count) {}
            internal void Start(string relative,long bytes) {
                before+=length;length=bytes;index++;file=relative;
            }
            internal void Start(Store.Entry entry) { Start(entry.p,entry.size); }
            internal Action<long> Pass(string action,double from=0,double to=1) {
                if(owner==null)return null;
                Action<long> update=n=>{
                    if(!owner.Due()&&!(index==1&&n==0&&from==0))return;
                    long read=Math.Max(0,Math.Min(n,length));
                    double share=length==0?0:read/(double)length;
                    double fraction=from+(to-from)*share;
                    owner.Report(new Update{
                        stage=stage,action=Version+action,file=file,index=index,count=count,bytes=read,length=length,
                        total=total,done=total>0?before+length*fraction:index-1+fraction
                    });
                };
                update(0);
                return update;
            }
            internal void Finish() {
                if(owner!=null&&count>0)owner.Report(new Update{
                    stage=stage,action=Version+"阶段完成",complete=true,file=file,index=count,count=count,bytes=length,length=length,
                    total=total,done=total>0?total:count
                });
            }
        }

        // Keep the ordinary path for unattended checks, and report at chunk
        // boundaries for a single large assembly as well as many small parts.
        internal static void Copy(Stream input,Stream output,Action<long> report,CancellationToken stop=default(CancellationToken)) {
            if(report==null&&!stop.CanBeCanceled){input.CopyTo(output,131072);return;}
            var buffer=new byte[65536];long done=0;
            while(true) {
                stop.ThrowIfCancellationRequested();
                int n=input.Read(buffer,0,buffer.Length);
                if(n==0)break;
                output.Write(buffer,0,n);done+=n;
                if(report!=null)report(done);
            }
        }
        internal static string Digest(Stream stream,Action<long> report=null,CancellationToken stop=default(CancellationToken)) {
            using(var sha=SHA256.Create()){
                if(report==null&&!stop.CanBeCanceled)return Hex(sha.ComputeHash(stream));
                var buffer=new byte[65536];long done=0;
                while(true) {
                    stop.ThrowIfCancellationRequested();
                    int n=stream.Read(buffer,0,buffer.Length);
                    if(n==0)break;
                    sha.TransformBlock(buffer,0,n,buffer,0);done+=n;
                    if(report!=null)report(done);
                }
                sha.TransformFinalBlock(buffer,0,0);
                return Hex(sha.Hash);
            }
        }
        static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();}
    }
}
