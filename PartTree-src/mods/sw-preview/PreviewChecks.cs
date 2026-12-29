using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form {}
    static class PreviewChecks {
        static int passed;
        static void Check(bool ok,string label){
            if(!ok)throw new Exception(label);
            Console.WriteLine("PASS "+label);
            passed++;
        }
        static void Deny(Action act,string label){
            try {act();}
            catch(IOException){Check(true,label);return;}
            catch(InvalidDataException){Check(true,label);return;}
            throw new Exception("Unexpected success: "+label);
        }
        static void Main(){
            string home=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-"+Guid.NewGuid().ToString("N").Substring(0,8))).FullName;
            const string settings="{\"current\":\"proj\",\"removedProjects\":[\"archived\"]}";
            var store=new Store(Path.Combine(home,"vault"));
            store.Save(settings);
            PreviewService.Authorize(settings,"proj");
            PreviewService.Authorize(settings,null);
            Deny(()=>PreviewService.Authorize("",null),"missing login state");
            Deny(()=>PreviewService.Authorize("{\"swPreview\":false}",null),"disabled by this user");
            Deny(()=>PreviewService.Authorize(settings,"other"),"different project");
            Deny(()=>PreviewService.Authorize("{\"current\":\"p\",\"removedProjects\":[\"p\"]}","p"),"removed project");
            foreach(var name in new[]{@"..\bad.sldasm","a.txt","x.step","x.stp","~$lock.sldprt","x.slddrw.exe",".hidden.SLDPRT","x.sldasm:extra.SLDPRT"})
                Deny(()=>PreviewService.CheckName(name),"reject "+name);
            foreach(var name in new[]{"上壳.SLDPRT","gear.SldAsm","平面图.slddrw"})PreviewService.CheckName(name);
            var data=Enumerable.Range(0,310000).Select(i=>(byte)(i%193)).ToArray();
            string hash=Program.Hash(data),temp=Path.Combine(home,"sw-preview-tmp");
            string input=Path.Combine(home,"螺母.SLDPRT");
            File.WriteAllBytes(input,data);
            var timestamp=File.GetLastWriteTimeUtc(input);
            var model=new PreviewService.Source{path=input,name="螺母.SLDPRT",hash=hash,size=data.Length};
            string id=Guid.NewGuid().ToString("N");
            var cancel=CancellationToken.None;
            string file=PreviewService.Stage(temp,id,model,cancel);
            Check(file==Path.Combine(temp,id,"model.sldprt")&&new FileInfo(file).IsReadOnly&&Program.Hash(File.ReadAllBytes(file))==hash,
                "byte-identical read-only CAD copy under an opaque name");
            Deny(()=>PreviewService.Stage(temp,id,model,cancel),"unique directory, no overwrite");
            Deny(()=>PreviewService.Stage(temp,"..",model,cancel),"invalid ticket");
            PreviewService.RemoveCopy(file);
            Check(!Directory.Exists(Path.GetDirectoryName(file))&&Program.Hash(File.ReadAllBytes(input))==hash&&File.GetLastWriteTimeUtc(input)==timestamp&&
                !new FileInfo(input).IsReadOnly,"release removes only the staged file");
            model.size++;
            Deny(()=>PreviewService.Stage(temp,id,model,cancel),"wrong object length");
            model.size--;
            data[180000]^=1;
            File.WriteAllBytes(input,data);
            Deny(()=>PreviewService.Stage(temp,id,model,cancel),"same-length object corruption");
            bool canceled=false;
            try{PreviewService.Stage(temp,id,model,new CancellationToken(true));}catch(OperationCanceledException){canceled=true;}
            Check(canceled&&!Directory.EnumerateFileSystemEntries(temp).Any(),"cancel and error paths leave no staged files");
            using(var service=new PreviewService(home,store,null)){
                Deny(()=>service.Local(@"\\example.invalid\share\model.sldprt"),"UNC rejected before accessing the network");
                var local=service.Local(input);
                Check(local.path==input&&local.size==data.Length&&local.hash==null,"local file selected by host");
                Deny(()=>service.View(id,false).GetAwaiter().GetResult(),"unknown interactive ticket");
                using(var started=new ManualResetEventSlim())using(var resume=new ManualResetEventSlim()){
                    var pending=service.Prepare(()=>{started.Set();resume.Wait(5000);return local;});
                    Check(started.Wait(5000),"background copy started");
                    var clear=service.Clear();
                    resume.Set();
                    canceled=false;
                    try{pending.GetAwaiter().GetResult();}catch(OperationCanceledException){canceled=true;}
                    clear.GetAwaiter().GetResult();
                    Check(canceled&&!Directory.EnumerateFileSystemEntries(temp).Any(),"closing cancels a pending selection and waits for cleanup");
                }
                store.Save("{\"swPreview\":false}");
                Deny(()=>service.Local(input),"disabled local preview");
            }
            var spoof=Directory.CreateDirectory(Path.Combine(ModuleStore.Directory(home),ModuleStore.PreviewId));
            File.WriteAllText(Path.Combine(spoof.FullName,"manifest.json"),"{\"id\":\"sw-preview\",\"name\":\"copy\",\"version\":\"9\",\"entry\":\"index.html\"}");
            File.WriteAllText(Path.Combine(spoof.FullName,"index.html"),"external");
            var listed=ModuleStore.List(home).Single();
            Check(listed.bundled&&listed.id==ModuleStore.PreviewId&&listed.name!="copy"&&ModuleStore.Read(home,listed.id)==Program.Text("sw-preview.index.html"),
                "local HTML cannot replace bundled SW preview");
            Console.WriteLine("PASS "+passed+" isolated preview checks");
        }
    }
}
