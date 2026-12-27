using System;
using System.IO;

namespace PartTree {
    // Synthetic adapter with no COM connection. Tests inject saves into
    // their dedicated temporary fixtures. No path is accepted from the UI.
    sealed class SwFixture : ISwSession {
        public string Session {get;set;}
        public string Revision {get{return "32.5.0";}}
        public SwRecovery prefs=new SwRecovery {enabled=true,interval=1,mode=2,directory=""};
        public SwDocument doc;
        public bool busy=false,oldFormat=false,failInterval=false,failEnabled=false;
        public int calls,saves,setters,errors=0,warnings=0;
        public Action onSave=null,beforeSave=null;
        public bool success=true;
        public SwFixture(string file) {
            Session="fixture";
            doc=new SwDocument {type=1,title=Path.GetFileName(file),path=file,dirty=true,reason=""};
        }
        public ISwSession Connect() { calls++;return this; }
        public bool Busy() { return busy; }
        public bool CurrentFormat(string path) { return !oldFormat; }
        public SwDocument Current(string target) {
            return new SwDocument {path=doc.path,title=doc.title,dirty=doc.dirty,reason=doc.reason,type=doc.type};
        }
        public SwRecovery Preferences() {return prefs.Copy();}
        public void SetInterval(int value) {setters++;if(failInterval)throw new IOException();prefs.interval=value;}
        public void SetMode(int value) {setters++;prefs.mode=value;}
        public void SetEnabled(bool value) {setters++;if(!failEnabled)prefs.enabled=value;}
        public bool Save(string path,Action guard,out int err,out int warning) {
            if(beforeSave!=null)beforeSave();
            guard();saves++;
            if(onSave!=null)onSave();
            err=errors;warning=warnings;
            return success;
        }
        public void Dispose() {}
    }
}
