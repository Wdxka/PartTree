using System;
using System.IO;

namespace PartTree {
    // Used solely by --self-test. No real credential or network access.
    sealed class RemoteFixture {
        readonly string root=Path.Combine(Program.Home,"连接测试","手持终端");
        string version,manifest,oid;
        bool offline,delay;
        internal string selection;
        // Let the WebView capture a real mid-stream frame, even on a fast SSD.
        // Only enabled by --self-test. A failed assertion cannot hang a worker.
        internal sealed class Observation {
            internal string action;
            internal readonly System.Threading.Tasks.TaskCompletionSource<bool> release=new System.Threading.Tasks.TaskCompletionSource<bool>();
            internal void Observe(TransferProgress.Update data) {
                if(data.action==action&&data.length>=1048576&&data.bytes>=data.length*3/5&&data.bytes<data.length)
                    release.Task.Wait(6000);
            }
        }
        internal Observation observation;
        public object Change(string step,Store local,string token) {
            if(!Program.Testing)throw new InvalidOperationException();
            if(step=="pick-folder"||step=="pick-cad") {
                var project=Path.Combine(Program.Home,"选目录","悬挂底盘");
                foreach(string sub in new[]{"摆臂","减震组件","钣金支架","紧固件","轮毂组件","车架及总装零件","工艺与检验图纸","尺寸核对","后悬挂组件"})
                    Directory.CreateDirectory(Path.Combine(project,sub));
                foreach(string name in new[]{"悬挂底盘总装.SLDASM","转向节.SLDPRT","悬挂底盘总装.SLDDRW","摇臂.SLDPRT","~$转向节.SLDPRT","摆臂\\左摆臂.SLDPRT"})
                    File.WriteAllText(Path.Combine(project,name),"sample");
                selection=step=="pick-cad"?Path.Combine(project,"悬挂底盘总装.SLDASM"):project;
                return selection;
            }
            if(step=="delay"){delay=true;return true;}
            if(step=="observe"||step=="resume"){
                if(observation!=null)observation.release.TrySetResult(true);
                observation=step=="observe"?new Observation{action=token}:null;
                return true;
            }
            if(step=="offline"||step=="online"){offline=step=="offline";return true;}
            if(step=="edit"||step=="read") {
                var dir=local.Folder(token);
                if(!dir.StartsWith(Path.Combine(Program.Home,"remote-downloads")+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException();
                string path=Path.Combine(dir,@"外壳\上壳.SLDPRT");
                if(step=="edit")File.WriteAllText(path,"local changes");
                return new {text=File.ReadAllText(path),drawing=File.Exists(Path.Combine(dir,"旧版工程图.SLDDRW"))};
            }
            if(Program.TestPreview&&(step=="cad-first"||step=="cad-next")) {
                var examples=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-fixtures");
                var cad=Path.Combine(Program.Home,"连接测试","机械爪");
                Directory.CreateDirectory(cad);
                if(step=="cad-first"){
                    File.Copy(Path.Combine(examples,"assembly.sldasm"),Path.Combine(cad,"机械爪.SLDASM"));
                    File.Copy(Path.Combine(examples,"sheets.slddrw"),Path.Combine(cad,"教学图纸.SLDDRW"));
                }
                File.Copy(Path.Combine(examples,step=="cad-first"?"part.sldprt":"revision.sldprt"),Path.Combine(cad,"压板.SLDPRT"),true);
                Publish(cad,step=="cad-first"?1:2,"机械爪装配");
                return cad;
            }
            int n=Int32.Parse(step);
            if(n<1||n>6)throw new IOException();
            Directory.CreateDirectory(Path.Combine(root,"外壳"));
            File.WriteAllText(Path.Combine(root,"终端.SLDASM"),"assembly");
            File.WriteAllText(Path.Combine(root,@"外壳\上壳.SLDPRT"),"upper part "+n);
            File.WriteAllText(Path.Combine(root,"~$终端.SLDASM"),"SW lock");
            string drawing=Path.Combine(root,"旧版工程图.SLDDRW");
            if(n==1)File.WriteAllText(drawing,"drawing");
            else {
                if(File.Exists(drawing))File.Move(drawing,drawing+".bak");
                File.WriteAllText(Path.Combine(root,"新装配图.SLDDRW"),"new drawing");
            }
            string pending=Path.Combine(root,"同步中.SLDPRT");
            if(n==4&&File.Exists(pending))File.Move(pending,pending+".bak");
            if(n!=3)Publish(root,n,n==1?"初版装配":"更新上壳与装配图");
            else File.WriteAllText(pending,"in progress");
            return root;
        }
        void Publish(string folder,int n,string title) {
            var source=new Store(Path.Combine(Program.Home,"连接测试","模拟版本库"));
            string key=source.Snapshot(source.Register(folder));
            manifest=source.Manifest(key);
            version=Store.Json().Serialize(new GitVault.Commit{id="R0"+n,title=title,user="designer",
                    time="2026-12-1"+n+"T01:20:00Z",key=key,b="main",parents=new string[0]});
            oid=Program.Hash(Program.Utf.GetBytes(version)).Substring(0,40);
        }
        public byte[] Get(string path,int limit) {
            if(!Program.Testing||offline||oid==null)throw new IOException("模拟 GitHub 离线");
            if(delay){delay=false;System.Threading.Thread.Sleep(450);}
            const string repo="/repos/team/handheld/";
            if(path==repo+"branches?per_page=100&page=1")return Program.Utf.GetBytes(Store.Json().Serialize(new[]{
                new {name="main",commit=new {sha=oid}},new {name="work/a",commit=new {sha=new string('a',40)}}}));
            if(path==repo+"git/ref/heads/main")return Program.Utf.GetBytes(Store.Json().Serialize(new {@object=new {type="commit",sha=oid}}));
            if(path==repo+"contents/version.json?ref="+oid)return Program.Utf.GetBytes(version);
            if(path==repo+"contents/manifest.json?ref="+oid)return Program.Utf.GetBytes(manifest);
            throw new IOException("模拟仓库或分支不存在。");
        }
    }
}
