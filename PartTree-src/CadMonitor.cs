using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;

namespace PartTree {
    // Automatic checks reuse hashes in memory. No pending file is copied to
    // the archive. Keep just one watcher for the active working directory.
    sealed class CadMonitor : IDisposable {
        sealed class Cached {
            internal string hash,stamp;
            internal long size;
        }
        readonly object sync=new object();
        readonly Stopwatch time=Stopwatch.StartNew();
        readonly HashSet<string> dirty=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        FileSystemWatcher watcher;
        Store owner;
        string token,baseline;
        object lastResult;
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
        internal bool Ready {
            get { lock(sync) return watcher!=null&&(lost||revision!=0)&&time.ElapsedMilliseconds-changed>=QuietMs; }
        }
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
                    if(file.StartsWith("~$")||path.Split('\\').Any(part=>!Store.ProjectFolder(part)))continue;
                    any=true;
                    if(Store.ProjectFile(path))dirty.Add(path);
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
            // NTFS can emit a late parent-directory LastWrite when its last
            // enumeration handle closes. It must not invalidate the file pass
            // itself. Directory creates, removals and renames are separate.
            w.Changed+=(s,e)=>{if(Store.ProjectFile(e.Name)&&!Directory.Exists(e.FullPath))Mark(s,e.Name);};
            w.Created+=(s,e)=>Mark(s,e.Name);
            w.Deleted+=(s,e)=>Mark(s,e.Name);
            w.Renamed+=(s,e)=>Mark(s,e.Name,e.OldName);
            w.Error+=(s,e)=>{lock(sync)if(s==watcher){lost=true;++revision;}};
            lock(sync) { owner=store;token=key;watcher=w;changed=-3000;lost=false; }
            try { w.EnableRaisingEvents=true; }
            catch {Dispose();throw;}
        }
        internal object Recheck(Store store,string key,string previous,TransferProgress progress=null) {
            // A full manual check also replaces the watcher's cached answer.
            // Otherwise a missed notification could hide a just-discovered
            // edit again on the next timer tick.
            bool active;
            lock(sync)active=watcher!=null&&owner==store&&token==key;
            return active?Poll(store,key,previous,true,progress):store.Inspect(key,previous,progress:progress);
        }
        internal object Poll(Store store,string key,string previous,bool full=false,TransferProgress progress=null) {
            string folder=store.Folder(key);
            bool attach;
            lock(sync)attach=watcher==null||owner!=store||key!=token||watcher.Path!=folder||lost;
            if(attach) {
                try {Attach(store,key,folder);}
                catch(IOException){return store.Inspect(key,previous,progress:progress);}
                catch(UnauthorizedAccessException){return store.Inspect(key,previous,progress:progress);}
                catch(System.ComponentModel.Win32Exception){return store.Inspect(key,previous,progress:progress);}
            }
            long start;
            bool audit;
            HashSet<string> modified;
            Dictionary<string,Cached> existing;
            lock(sync) {
                long now=time.ElapsedMilliseconds;
                if(!full&&now-changed<QuietMs)return new {deferred=true};
                start=revision;
                audit=full||lost||cache==null;
                if(!audit&&baseline==previous&&revision==0&&now-verified<AuditMs)return lastResult;
                modified=new HashSet<string>(dirty,StringComparer.OrdinalIgnoreCase);
                existing=cache;
            }
            var next=new Dictionary<string,Cached>(StringComparer.Ordinal);
            object result=store.Inspect(key,previous,entry=>{
                Cached known;
                if(audit||modified.Contains(entry.p)||!existing.TryGetValue(entry.p,out known)||
                    known.stamp!=entry.h||known.size!=entry.size)return null;
                next[entry.p]=known;return known.hash;
            },(entry,hash)=>{
                if(!next.ContainsKey(entry.p))
                    next[entry.p]=new Cached {size=entry.size,stamp=entry.h,hash=hash};
            },progress);
            lock(sync) {
                if(lost||revision!=start||owner!=store||key!=token){
                    // Manual checks have already compared pre/post metadata.
                    // Keep the watcher dirty for a stable follow-up.
                    if(full)return result;
                    return new {deferred=true};
                }
                cache=next;baseline=previous;lastResult=result;
                verified=time.ElapsedMilliseconds;
                dirty.Clear();revision=0;
            }
            return result;
        }
        public void Dispose() {
            FileSystemWatcher w;
            lock(sync) {
                w=watcher;watcher=null;owner=null;token=baseline=null;cache=null;lastResult=null;
                dirty.Clear();lost=false;revision=0;
            }
            if(w!=null)w.Dispose();
        }
    }
}
