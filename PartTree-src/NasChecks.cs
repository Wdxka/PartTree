using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PartTree {
    // Build this test entry point separately, without Desktop.cs.
    sealed class Desktop : Form { }

    static class NasChecks {
        static string SyntheticVault() {
            var source=NewDirectory(Program.Home,"vault");
            var work=NewDirectory(Program.Home,"fixture");
            Directory.CreateDirectory(Path.Combine(work,"零件"));
            File.WriteAllText(Path.Combine(work,"测试.SLDASM"),"test assembly",Program.Utf);
            File.WriteAllText(Path.Combine(work,@"零件\上壳.SLDPRT"),"test part",Program.Utf);
            var store=new Store(source);
            var key=store.Snapshot(store.Register(work));
            var version=new GitVault.Commit {id="R01",b="main",key=key,title="Synthetic",user="PartTree Test",
                time="2026-01-01T00:00:00Z",parents=new string[0]};
            var project=new GitVault.Project {id="fixture",name="fixture",commits=new[]{version},
                branches=new[]{new GitVault.Branch{id="main",name="Main",head="R01"}},releases=new GitVault.Release[0]};
            new GitVault(source,store).Save(Store.Json().Serialize(new GitVault.State{projects=new[]{project}}));
            return source;
        }
        const string InitialKey = "430994d42c4b9220e3ef492529f3fe60336dbbc263db17182a317dca17a2b221";

        public class Row {
            public string id { get; set; }
            public NasStore.Record record { get; set; }
        }

        public class Listing {
            public Row[] rows { get; set; }
            public int rejected { get; set; }
        }

        static void Require(bool condition, string message) {
            if (!condition) throw new InvalidOperationException(message);
        }

        static void ExpectInvalid(Action action, string label) {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Accepted invalid data: " + label);
        }

        static Listing List(NasStore share) {
            var json = Store.Json();
            return json.Deserialize<Listing>(json.Serialize(share.List()));
        }

        static void EnsureEmpty(string path) {
            Require(Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 &&
                !Directory.EnumerateFileSystemEntries(path).Any(), "Choose an existing empty, isolated test directory: " + path);
        }

        static string NewDirectory(string parent, string name) {
            string path = Path.Combine(parent, name);
            Require(!Directory.Exists(path) && !File.Exists(path), "Test directory already exists: " + path);
            Directory.CreateDirectory(path);
            EnsureEmpty(path);
            return path;
        }

        static Dictionary<string,string> Digests(string root) {
            return Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .ToDictionary(path => path, path => Program.Hash(File.ReadAllBytes(path)));
        }

        static bool Unchanged(string root, Dictionary<string,string> before) {
            var after = Digests(root);
            return after.Count == before.Count && before.All(item => after.ContainsKey(item.Key) && after[item.Key] == item.Value);
        }

        static string AddRecord(string area, object data, string category) {
            byte[] bytes = Program.Utf.GetBytes(Store.Json().Serialize(data));
            string id = Program.Hash(bytes);
            string path = Path.Combine(area, category, id + ".json");
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                stream.Write(bytes, 0, bytes.Length);
            }
            return id;
        }

        static void RejectInvalidPaths(NasStore share, Store receiver, string area, string dest, NasStore.Record record, Store.Entry valid) {
            string[] cases = {
                @"..\escape.SLDPRT", @"C:\escape.SLDPRT", @"\\host\share\escape.SLDPRT",
                @"NUL.SLDPRT", @"CON\part.SLDPRT", @"part:stream.SLDPRT",
                @"folder.\part.SLDPRT", @"folder \part.SLDPRT", @"a/b.SLDPRT", "part.exe"
            };
            foreach (string path in cases) {
                var item = new Store.Entry { p = path, h = valid.h, size = valid.size };
                ExpectInvalid(() => NasStore.CheckFiles(new List<Store.Entry> { item }), path);
            }
            var duplicate = new Store.Entry { p = valid.p.ToLowerInvariant(), h = valid.h, size = valid.size };
            ExpectInvalid(() => NasStore.CheckFiles(new List<Store.Entry> { valid, duplicate }), "duplicate Windows name");

            // Give both documents valid content hashes. Take must still reject the path before writing any file.
            var malicious = new[] { new Store.Entry { p = cases[0], h = valid.h, size = valid.size } };
            record.key = AddRecord(area, malicious, "manifests");
            record.count = 1;
            record.bytes = valid.size;
            string maliciousId = AddRecord(area, record, "versions");
            ExpectInvalid(() => share.Take(receiver, maliciousId, dest), "traversal manifest");
            EnsureEmpty(dest);
            Console.WriteLine("PASS invalid paths: 10 cases, duplicate names, and a correctly hashed traversal manifest.");
        }

        static void Run(string[] args) {
            bool custom=args.Length>=2&&args[0]=="--fixture";
            int offset=custom?2:0;
            Require(args.Length<=offset+1 && (args.Length==offset||!args[offset].StartsWith("--")),
                "Usage: NasChecks.exe [--fixture <synthetic self-test vault>] [empty dedicated test directory]");
            bool external=args.Length>offset;
            string outputs=AppDomain.CurrentDomain.BaseDirectory;
            Require(!outputs.StartsWith(@"\\") && new DriveInfo(Path.GetPathRoot(outputs)).DriveType != DriveType.Network,
                "Run from the local test workspace.");
            Program.Home=NewDirectory(outputs,"nas-check-"+Guid.NewGuid().ToString("N").Substring(0,12));
            string source=custom?Path.GetFullPath(args[1]).TrimEnd('\\'):SyntheticVault();
            Require(!source.StartsWith(@"\\")&&new DriveInfo(Path.GetPathRoot(source)).DriveType!=DriveType.Network,
                "Use a local synthetic test fixture.");
            var old = Digests(source);
            var json = Store.Json();
            var state = json.Deserialize<GitVault.State>(File.ReadAllText(Path.Combine(source, "projects.json"), Program.Utf));
            var project = state.projects.Single(p => !p.demo);
            var version = project.commits.Single(c => c.id == "R01");
            Require(project.name == "fixture" && version.key == InitialKey, "Expected the built-in synthetic fixture.");
            string root=external?Path.GetFullPath(args[offset]):NewDirectory(Program.Home,"share");
            EnsureEmpty(root);
            string area = Path.Combine(root, "PartTree-v1");
            Console.WriteLine("Output: " + Program.Home);
            Console.WriteLine("Test share: " + root);

            // Store and GitVault initialize their own folders. Give them a private copy.
            string local = NewDirectory(Program.Home, "sender");
            foreach (string file in old.Keys) {
                string destinationFile = Path.Combine(local, file.Substring(source.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(destinationFile));
                File.Copy(file, destinationFile, false);
            }
            var sender = new Store(local);
            // Use a synthetic author as well as synthetic CAD data for share tests.
            sender.Save(sender.Load().Replace("\"user\":"+json.Serialize(version.user),"\"user\":\"PartTree Test\""));
            Require(json.Deserialize<GitVault.State>(sender.Load()).projects.Single(p=>!p.demo).commits.Single(c=>c.id=="R01").user=="PartTree Test","Fixture author not anonymised.");
            var git = new GitVault(local, sender);
            var receiver = new Store(NewDirectory(Program.Home, "recipient"));
            var share = new NasStore(root);
            Require(List(share).rows.Length == 0 && !Directory.Exists(area), "Read-only listing wrote storage.");
            string id = share.Publish(sender, git, project.id, version.id, version.key);
            var first = Digests(root);
            var other = new NasStore(root);
            Require(other.Publish(sender, git, project.id, version.id, version.key) == id && Unchanged(root, first),
                "Repeat upload changed storage.");
            var result = List(other);
            var row = result.rows.Single();
            var files = git.Files(project.id, version.id, version.key);
            Require(result.rejected == 0 && row.id == id && row.record.key == version.key &&
                row.record.oid == state.git[project.id][version.id] && row.record.projectId == project.id &&
                row.record.version == version.id && row.record.count == 2 && row.record.bytes == 22, "Published metadata differs.");
            Require(first.Count == 4 && Directory.GetFiles(Path.Combine(area,"objects"), "*", SearchOption.AllDirectories).Length == 2,
                "Unexpected shared content.");
            Console.WriteLine("PASS single-version publish and duplicate upload: one R01, two CAD objects, one manifest, one record.");

            string destination = NewDirectory(Program.Home, "copies");
            string copy = other.Take(receiver, id, destination);
            Require(Directory.GetFiles(copy, "*", SearchOption.AllDirectories).Length == files.Count, "Incomplete copy.");
            foreach (var file in files) {
                byte[] bytes = File.ReadAllBytes(Path.Combine(copy, file.p));
                Require(bytes.LongLength == file.size && Program.Hash(bytes) == file.h, "Wrong contents: " + file.p);
            }
            Require(Unchanged(root, first), "Listing or taking a copy modified the test share.");
            Console.WriteLine("PASS fresh receiver: both file sizes, SHA-256 digests and relative paths verified.");
            if(external) {
                string[] own=new[]{Path.Combine(area,"versions",id+".json"),Path.Combine(area,"manifests",version.key+".json")}
                    .Concat(files.Select(f=>Path.Combine(area,"objects",f.h.Substring(0,2),f.h))).ToArray();
                Require(own.Length==first.Count&&own.All(f=>first.ContainsKey(f)),"Unexpected test contents.");
                foreach (var file in own) {
                    Require(Program.Hash(File.ReadAllBytes(file))==first[file],"Unexpected file change.");
                    File.Delete(file);
                }
                foreach(var folder in own.Select(f=>Path.GetDirectoryName(f)).Distinct())Directory.Delete(folder,false);
                Directory.Delete(Path.Combine(area,"objects"),false);
                Directory.Delete(area,false);
                EnsureEmpty(root);
                Console.WriteLine("PASS removed the four known synthetic files and empty test subdirectories.");
            }

            // All destructive fixtures live in the test's own local output, including during optional share tests.
            string brokenRoot = NewDirectory(Program.Home, "negative");
            var broken = new NasStore(brokenRoot);
            Require(broken.Publish(sender, git, project.id, version.id, version.key) == id, "Local negative-test setup failed.");
            string brokenArea = Path.Combine(brokenRoot, "PartTree-v1");
            RejectInvalidPaths(broken, receiver, brokenArea, NewDirectory(Program.Home, "bad-path"), row.record, files.First());

            var deltaRoot=NewDirectory(Program.Home,"delta");
            var deltaShare=new NasStore(deltaRoot);
            var changes=new List<TransferProgress.Update>();
            var meter=new TransferProgress(changes.Add,0);
            deltaShare.Publish(sender,git,project.id,version.id,version.key,meter);
            Require(changes.Any(x=>x.unit=="nasDelta"&&x.total==22&&x.count==2),"First upload size");
            var workCopy=deltaShare.Take(receiver,id,NewDirectory(Program.Home,"delta-work"));
            File.WriteAllText(Path.Combine(workCopy,@"零件\上壳.SLDPRT"),"edit part",Program.Utf);
            var nextKey=sender.Snapshot(sender.Register(workCopy));
            var next=new GitVault.Commit{id="R02",b="main",key=nextKey,title="One edit",user=version.user,time=version.time,parents=new[]{"R01"}};
            var plan=json.Deserialize<GitVault.Project>(json.Serialize(project));
            plan.commits=new[]{version,next};
            var ids=new Dictionary<string,string>(state.git[project.id]);
            ids["R02"]=new string('a',40);
            changes.Clear();
            var assembly=files.Single(f=>f.p.EndsWith(".SLDASM",StringComparison.OrdinalIgnoreCase));
            var locked=Path.Combine(deltaRoot,"PartTree-v1","objects",assembly.h.Substring(0,2),assembly.h);
            using(File.Open(locked,FileMode.Open,FileAccess.Read,FileShare.None)){
                new NasStore(deltaRoot).PublishPrepared(sender,plan,next,ids,sender.Files(nextKey),meter);
            }
            Require(changes.Any(x=>x.unit=="nasDelta"&&x.count==1&&x.total==9&&x.index==1)&&
                !changes.Any(x=>x.action=="核对 NAS 已有内容"),"Expected 9 bytes uploaded, no full read of unchanged assembly");
            var actual=Directory.GetFiles(Path.Combine(deltaRoot,"PartTree-v1","objects"),"*",SearchOption.AllDirectories);
            Require(actual.Length==3&&actual.Sum(x=>new FileInfo(x).Length)==31,"Unexpected physical object growth");
            changes.Clear();
            using(File.Open(locked,FileMode.Open,FileAccess.Read,FileShare.None)){
                new NasStore(deltaRoot).PublishPrepared(sender,plan,next,ids,sender.Files(nextKey),meter);
            }
            Require(changes.Any(x=>x.unit=="nasDelta"&&x.count==0&&x.total==0&&x.index==2)&&
                !changes.Any(x=>x.action=="核对 NAS 已有内容"),"Cold repeat should skip all objects");
            Console.WriteLine("PASS cold JSON delta with unchanged assembly locked: first 22 B, same-size edit 9 B, repeat 0 B; 31 B stored across 2 snapshots.");
            var chosen = files.First();
            string path = Path.Combine(brokenArea, "objects", chosen.h.Substring(0,2), chosen.h);
            var payload = File.ReadAllBytes(path);
            payload[0] ^= 1;
            File.WriteAllBytes(path, payload);
            string denied = NewDirectory(Program.Home, "bad-hash");
            bool failed = false;
            try { broken.Take(receiver, id, denied); }
            catch (IOException error) {
                Require(error.Message.Contains("校验失败"), "Unexpected restore error: " + error.Message);
                failed = true;
            }
            Require(failed && Directory.GetDirectories(denied).All(folder => folder.EndsWith(".partial")),
                "Damaged data produced a completed copy.");
            ExpectInvalid(() => broken.Publish(sender, git, project.id, version.id, version.key,null,true), "conflicting object");
            Require(File.ReadAllBytes(path).SequenceEqual(payload), "Publish overwrote a conflicting object.");
            Require(Unchanged(source, old), "Source fixture changed.");
            Console.WriteLine("PASS same-length corruption: no completed copy, manual verification rejected, source digests unchanged.");
        }

        public static int Main(string[] args) {
            try { Run(args); return 0; }
            catch (Exception error) {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
    }
}
