// Standalone console test. Compile with Store, TransferProgress, GitHubLink, GitVault and GitRunner
// plus System.Web.Extensions.dll in a new directory, without Bootstrap.cs.
using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Security.Cryptography;
namespace PartTree {
    static class Program {
        public static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
        public static readonly string Home=AppDomain.CurrentDomain.BaseDirectory;
        public static string Hash(byte[] bytes) {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        static void Assert(bool ok,string msg){if(!ok)throw new Exception(msg);}
        static int Main() {
            try { Check(); return 0; }
            catch(Exception e){Console.Error.WriteLine(e); return 1;}
        }
        static void Check() {
            const string url="https://github.com/example/synthetic.git";
            const string ssh="git@github.com:example/synthetic.git";
            foreach(var input in new[]{url,ssh,"example/synthetic",url+"/","git@github.com:example/synthetic"}) {
                Assert(GitHubLink.Slug(input)=="example/synthetic",input);
                Assert(GitHubLink.Normalize(input)==(input.StartsWith("git@")?ssh:url),input);
            }
            foreach(var input in new[]{"https://user:password@github.com/a/b","https://github.com:443/a/b","https://github.com/a/../b/c",
                "https://github.com.example/a/b","http://github.com/a/b","a/b?x","a/b#head","a/b%20","a/b.git.git","a/b\n","a/..","../b","a/b -c x","a//b","a/b/c","git@github.com:22/a/b","-a/b","a_b/c","a/中文"}) {
                try {GitHubLink.Slug(input);throw new Exception("Unexpected URL accepted: "+input);}
                catch(InvalidDataException){}
            }
            Console.WriteLine("PASS GitHub address checks");
            var root=Path.Combine(Home,Guid.NewGuid().ToString("N"));
            var store=new Store(root);
            var vault=new GitVault(root,store){GitHubUser="synthetic"};
            var git=new GitRunner();
            var local=vault.DirectoryOf("p");
            var remote=Path.Combine(root,"repos","mirror.git");
            Directory.CreateDirectory(remote);
            git.Run(remote,"init -q --bare --template= --initial-branch=main .");
            var key=Hash(Utf.GetBytes("[]"));
            File.WriteAllText(Path.Combine(root,"manifests",key+".json"),"[]",Utf);
            const string date="2020-08-10T16:00:00Z";
            var p=new GitVault.Project {id="p",commits=new[]{new GitVault.Commit{id="R01",key=key,b="main",title="test",user="test",time=date,parents=new string[0]}},
                branches=new[]{new GitVault.Branch{id="main",head="R01"}}, releases=new GitVault.Release[0]};
            Func<string> save=()=>Store.Json().Serialize(new GitVault.State{projects=new[]{p}});
            vault.Save(save());
            // In the new synthetic bare repo prohibit all network transports
            // and map the normalized URL to the adjacent synthetic receiver.
            foreach(var proto in new[]{"https","http","ssh","git"})git.Run(local,"config --local protocol."+proto+".allow never");
            git.Run(local,"config --local url.../mirror.git.insteadOf "+url);
            Assert(git.Run(local,"ls-remote --get-url "+url)=="../mirror.git","No local rewrite");
            var cfg=Path.Combine(local,"config");
            var before=File.ReadAllText(cfg);
            vault.SetRemote("p",url);
            GitHubLink.Set(root,"p",url);
            Assert(GitHubLink.Get(root,"p")==url,"link not saved");
            Assert(Store.Json().Serialize(vault.CheckRemote("p",url)).Contains("\"heads\":0"),"empty");
            var updates=new List<TransferProgress.Update>();
            var meter=new TransferProgress(updates.Add);
            vault.PushRemote("p",url,meter);
            Assert(updates.Exists(x=>x.unit=="objects"&&x.total>0&&x.done<=x.total)&&
                   updates.TrueForAll(x=>!x.stage.Contains("https:")&&!x.stage.Contains("synthetic")&&x.file==null),
                   "Expected Git object counters without URLs or raw server text");
            Console.WriteLine("PASS Git push reports real object counts");
            Assert(git.Run(local,"show-ref")==git.Run(remote,"show-ref"),"main only");
            Console.WriteLine("PASS empty remote, initial main");
            p.branches=new[]{p.branches[0],new GitVault.Branch{id="dev",head="R01"}};
            p.releases=new[]{new GitVault.Release{name="test",@ref="R01",time=date,publishedBy="synthetic",
                codes=new GitVault.Code[0],checklist=new Dictionary<string,bool>{{"model",true},{"drawing",true},{"references",true},{"owner",true},{"bom",true}}}};
            vault.Save(save());
            var refs=git.Run(local,"show-ref");
            vault.PushRemote("p",url);
            vault.PushRemote("p",url);
            var counts=Store.Json().Serialize(vault.CheckRemote("p",url));
            Assert(counts.Contains("\"heads\":2")&&counts.Contains("\"tags\":1"),counts);
            Assert(git.Run(remote,"show-ref")==refs,"remote mismatch");
            git.Run(remote,"update-ref refs/tags/release/0001 refs/heads/main");
            git.Run(remote,"update-ref -d refs/heads/work/dev");
            var conflict=git.Run(remote,"show-ref");
            try {vault.PushRemote("p",url,meter);throw new Exception("tag replaced");}
            catch(IOException ex){Assert(ex.Message.Contains("拒绝"),ex.Message);}
            Assert(git.Run(remote,"show-ref")==conflict,"non-atomic push");
            git.Run(remote,"update-ref refs/tags/release/0001 "+git.Run(local,"rev-parse refs/tags/release/0001"));
            var child=git.Run(remote,"commit-tree "+git.Run(remote,"rev-parse main^{tree}")+" -p "+git.Run(remote,"rev-parse main"),"remote-only","test",date);
            git.Run(remote,"update-ref refs/heads/main "+child);
            conflict=git.Run(remote,"show-ref");
            try {vault.PushRemote("p",url);throw new Exception("remote main replaced");}
            catch(IOException ex){Assert(ex.Message.Contains("拒绝"),ex.Message);}
            Assert(git.Run(remote,"show-ref")==conflict,"non-fast-forward update");
            Assert(git.Run(local,"show-ref")==refs && File.ReadAllText(cfg)==before,"local drift");
            vault.ReadLog("p");
            Console.WriteLine("PASS branch/tag push, repeat, counts, atomic rejection, refs, config, ReadLog");
        }
    }
}
