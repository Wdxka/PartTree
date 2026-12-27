using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;

namespace PartTree {
    // Only automatic checks use this cache. Manual checks, commits and exports
    // keep the full content checks. Never keep a watcher per part or per branch.
    sealed class CadMonitor : IDisposable {
        sealed class Cached {
            internal string hash,stamp;
            internal long size,objectStamp;
        }
        readonly object sync=new object();
        readonly Stopwatch time=Stopwatch.StartNew();
        readonly HashSet<string> dirty=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        FileSystemWatcher watcher;
        Store owner;
        string token,baseline;
        bool lost;
        long revision,changed=-3000,verified;
        Dictionary<string,Cached> cache;
        const int QuietMs=1500;
        // A periodic metadata pass catches a missed directory event without
        // re-reading entire assemblies. A lost buffer forces a full rescan.
        const int AuditMs=5*60*1000;
        internal void CheckScope(SwScope context) {
            if(watcher==null)return;
            if(context==null || !context.automatic || context.token!=token)Dispose();
        }
        internal long Events { get {lock(sync)return revision;} }
        internal void Invalidate() {
            lock(sync){lost=true;++revision;}
        }
        void Mark(object source,string name,string previous=null) {
            lock(sync) {
                if(source!=watcher||lost)return;
                // SW lock files and temporary output are never eligible CAD.
                // Folder events must be observed, even for dotted names.
                bool any=false;
                foreach(var path in new[]{name,previous}) {
                    if(String.IsNullOrEmpty(path))continue;
                    string file=Path.GetFileName(path);
                    if(file.StartsWith("~$") && Store.Cad("x"+file))continue;
                    any=true;
                    if(Store.Cad(path))dirty.Add(path);
                }
                if(!any)return;
                if(dirty.Count>4096)lost=true;
                ++revision;changed=time.ElapsedMilliseconds;
            }
        }
        void Attach(Store store,string key,string folder) {
            Dispose();
            var w=new FileSystemWatcher(folder) {
                IncludeSubdirectories=true,InternalBufferSize=32768,
                NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size|NotifyFilters.CreationTime|NotifyFilters.Attributes
            };
            w.Changed+=(s,e)=>{if(Store.Cad(e.Name))Mark(s,e.Name);};
            w.Created+=(s,e)=>Mark(s,e.Name);
            w.Deleted+=(s,e)=>Mark(s,e.Name);
            w.Renamed+=(s,e)=>Mark(s,e.Name,e.OldName);
            w.Error+=(s,e)=>{lock(sync)if(s==watcher){lost=true;++revision;}};
            lock(sync) { owner=store;token=key;watcher=w;changed=-3000;lost=false; }
            try { w.EnableRaisingEvents=true; }
            catch {Dispose();throw;}
        }
        internal object Poll(Store store,string key,string previous) {
            string folder=store.Folder(key);
            bool attach;
            lock(sync)attach=watcher==null||owner!=store||key!=token||watcher.Path!=folder||lost;
            if(attach) {
                try {Attach(store,key,folder);}
                catch(IOException){return store.Capture(key,previous);}
                catch(UnauthorizedAccessException){return store.Capture(key,previous);}
                catch(System.ComponentModel.Win32Exception){return store.Capture(key,previous);}
            }
            long start;
            bool audit;
            HashSet<string> modified;
            Dictionary<string,Cached> existing;
            lock(sync) {
                long now=time.ElapsedMilliseconds;
                if(now-changed<QuietMs)return new {deferred=true};
                start=revision;
                audit=lost||cache==null||baseline!=previous;
                if(!audit&&revision==0&&now-verified<AuditMs)return new {key=previous,unchanged=true};
                modified=new HashSet<string>(dirty,StringComparer.OrdinalIgnoreCase);
                existing=cache;
            }
            var next=new Dictionary<string,Cached>(StringComparer.Ordinal);
            string actual=store.Snapshot(key,entry=>{
                Cached known;
                if(audit||modified.Contains(entry.p)||!existing.TryGetValue(entry.p,out known)||
                    known.stamp!=entry.h||known.size!=entry.size)return null;
                var obj=new FileInfo(store.ObjectPath(known.hash));
                if(!obj.Exists||obj.Length!=entry.size||obj.LastWriteTimeUtc.Ticks!=known.objectStamp)return null;
                next[entry.p]=known;return known.hash;
            },(entry,hash)=>{
                if(!next.ContainsKey(entry.p))
                    next[entry.p]=new Cached {size=entry.size,stamp=entry.h,hash=hash,objectStamp=File.GetLastWriteTimeUtc(store.ObjectPath(hash)).Ticks};
            });
            lock(sync) {
                if(lost||revision!=start||owner!=store||key!=token)return new {deferred=true};
                cache=next;baseline=actual;
                verified=time.ElapsedMilliseconds;
                dirty.Clear();revision=0;
            }
            if(actual==previous)return new {key=previous,unchanged=true};
            return store.Changes(previous,actual);
        }
        public void Dispose() {
            FileSystemWatcher w;
            lock(sync) {
                w=watcher;watcher=null;owner=null;token=baseline=null;cache=null;
                dirty.Clear();lost=false;revision=0;
            }
            if(w!=null)w.Dispose();
        }
    }
}
