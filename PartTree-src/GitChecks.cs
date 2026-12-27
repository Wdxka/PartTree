using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form { }

    static class GitChecks {
        sealed class Log {
            public Dictionary<string, string[]> parents { get; set; }
            public Dictionary<string, string> heads { get; set; }
            public Dictionary<string, string> refs { get; set; }
        }

        static void Check(bool condition, string message) {
            if (!condition) throw new InvalidOperationException(message);
        }

        static void Drift(Action action, string operation) {
            try {
                action();
            } catch (IOException error) {
                Check(error.Message.Contains("索引不一致"), operation + " returned an unexpected error: " + error.Message);
                return;
            }
            throw new InvalidOperationException(operation + " accepted external ref drift.");
        }

        static Dictionary<string, string> Fingerprint(string root) {
            return Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .ToDictionary(path => path, path => Program.Hash(File.ReadAllBytes(path)));
        }

        static void CheckSameFiles(Dictionary<string, string> before, string root) {
            var after = Fingerprint(root);
            Check(before.Count == after.Count && before.All(file => after.ContainsKey(file.Key) && file.Value == after[file.Key]),
                "Migration changed the source vault.");
        }

        static string ProposedTag(string index, string projectId, string version) {
            var serializer = Store.Json();
            var state = serializer.Deserialize<Dictionary<string, object>>(index);
            var projects = ((IEnumerable)state["projects"]).Cast<Dictionary<string, object>>();
            var project = projects.Single(item => (string)item["id"] == projectId);
            var releases = ((IEnumerable)project["releases"]).Cast<object>().ToList();
            releases.Add(new { name = "Git check", @ref = version, time = "2026-12-27T00:00:00Z" });
            project["releases"] = releases;
            return serializer.Serialize(state);
        }

        // A fresh checkout does not contain a historical desktop run.
        static void SyntheticMigration() {
            var home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"git-check-"+Guid.NewGuid().ToString("N"));
            var source=Path.Combine(home,"legacy");
            var work=Path.Combine(home,"work");
            var output=Path.Combine(home,"output");
            Directory.CreateDirectory(work);
            Directory.CreateDirectory(output);
            var store=new Store(source);
            string token=store.Register(work);
            string file=Path.Combine(work,"fixture.SLDPRT");
            File.WriteAllText(file,"version one");
            string first=store.Snapshot(token);
            File.WriteAllText(file,"version two");
            string second=store.Snapshot(token);
            const string date="2026-01-01T00:00:00Z";
            var project=new GitVault.Project {id="fixture",name="fixture",
                branches=new[]{new GitVault.Branch{id="main",head="R02"},new GitVault.Branch{id="dev",head="S01"}},
                commits=new[]{
                    new GitVault.Commit{id="R01",b="main",key=first,title="first",user="Test",time=date,parents=new string[0]},
                    new GitVault.Commit{id="S01",b="dev",key=second,title="work",user="Test",time=date,parents=new[]{"R01"}},
                    new GitVault.Commit{id="R02",b="main",key=second,title="merge",user="Test",time=date,parents=new[]{"R01","S01"}}},
                releases=new[]{new GitVault.Release{name="release",@ref="R02",time=date}}};
            store.Save(Store.Json().Serialize(new {projects=new[]{project,new GitVault.Project{id="demo",demo=true}}}));
            Console.WriteLine("Output: "+output);
            Run(source,output);
        }
        public static int Main(string[] args) {
            if (args.Length != 0 && args.Length != 2) {
                Console.Error.WriteLine("Usage: GitChecks.exe [<0.1 test vault> <empty isolated output directory>]");
                return 2;
            }
            try {
                if(args.Length==0)SyntheticMigration();
                else Run(Path.GetFullPath(args[0]), Path.GetFullPath(args[1]));
                return 0;
            } catch (Exception error) {
                Console.Error.WriteLine(error);
                return 1;
            }
        }

        static void Run(string source, string output) {
            Check(Directory.Exists(output) && !Directory.EnumerateFileSystemEntries(output).Any(),
                "Choose an empty isolated output directory.");
            string sourcePrefix = source.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string outputPrefix = output.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            Check(!sourcePrefix.StartsWith(outputPrefix, StringComparison.OrdinalIgnoreCase) &&
                !outputPrefix.StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase), "Source and output must be separate.");
            Program.Home = output;
            string target = Path.Combine(output, "vault");
            string restores = Path.Combine(output, "restores");
            Directory.CreateDirectory(restores);
            var sourceFiles = Fingerprint(source);
            var serializer = Store.Json();

            string oldJson = LegacyImport.Stage(source, target);
            Check(oldJson == File.ReadAllText(Path.Combine(source, "projects.json"), Program.Utf), "Staged index differs from source.");
            var store = new Store(target);
            var vault = new GitVault(target, store);
            Check(vault.Empty && store.Load() == "", "Staging must leave the target project index empty.");
            var legacy = serializer.Deserialize<GitVault.State>(oldJson);
            var project = legacy.projects.Single(item => !item.demo);
            var gitIds = vault.Save(oldJson)[project.id];
            Check(!vault.Empty && !File.Exists(Path.Combine(target, "git-pending.json")), "Migration did not finish.");
            Check(Directory.GetDirectories(Path.Combine(target, "repos")).Length == 1, "The demo generated a Git repo.");
            var log = serializer.Deserialize<Log>(serializer.Serialize(vault.ReadLog(project.id)));
            foreach (var commit in project.commits) {
                Check(log.parents[commit.id].SequenceEqual(commit.parents), "Git parents differ for " + commit.id);
            }
            foreach (var branch in project.branches) {
                Check(log.heads[branch.id] == branch.head, "Git branch differs for " + branch.id);
            }
            var runner = new GitRunner();
            string repo = vault.DirectoryOf(project.id);
            for (int i = 0; i < project.releases.Length; i++) {
                string tag = "release/" + (i + 1).ToString("D4");
                Check(log.refs["refs/tags/" + tag] == gitIds[tag], "Tag ref differs for " + tag);
                Check(runner.Run(repo, "rev-parse refs/tags/" + tag + "^{}") == gitIds[project.releases[i].@ref],
                    "Tag target differs for " + tag);
            }
            Console.WriteLine("PASS migration: " + vault.Version + "; " + project.commits.Length + " commits, " +
                project.branches.Length + " branches, " + project.releases.Length + " tags.");

            string expectedMain = project.branches.Single(branch => branch.id == "main").head;
            var latest = project.commits.Single(commit => commit.id == expectedMain);
            var manifest = store.Files(latest.key);
            Directory.Move(Path.Combine(target, "manifests"), Path.Combine(output, "staged-manifests"));
            var fromGit = vault.Files(project.id, latest.id, latest.key);
            Check(serializer.Serialize(fromGit) == serializer.Serialize(manifest), "Git manifest differs from the staged manifest.");
            string restored = store.Restore(latest.key, restores, fromGit);
            foreach (var entry in fromGit) {
                byte[] contents = File.ReadAllBytes(Path.Combine(restored, entry.p));
                Check(contents.LongLength == entry.size && Program.Hash(contents) == entry.h, "Restored CAD bytes differ: " + entry.p);
            }
            try {
                vault.Files(project.id, latest.id, project.commits.First().key);
                throw new InvalidOperationException("Git accepted a manifest key from a different version.");
            } catch (InvalidDataException) { }
            Console.WriteLine("PASS Git manifest restore: " + fromGit.Count + " files verified without the staged manifests.");

            string current = store.Load();
            string older = gitIds[project.commits.First().id];
            runner.Run(repo, "update-ref refs/heads/main " + older + " " + gitIds[expectedMain]);
            Drift(() => vault.ReadLog(project.id), "ReadLog");
            Drift(() => vault.Save(ProposedTag(current, project.id, latest.id)), "Save with a new release");
            Check(store.Load() == current && runner.Run(repo, "rev-parse refs/heads/main") == older,
                "Drift rejection changed the UI index or external ref.");
            runner.Run(repo, "update-ref refs/heads/main " + gitIds[expectedMain] + " " + older);
            vault.ReadLog(project.id);
            CheckSameFiles(sourceFiles, source);
            Console.WriteLine("PASS external drift: log and release save rejected the moved main ref; old vault bytes unchanged.");
            string journal=Path.Combine(target,"git-pending.json");
            var before=new Dictionary<string,string>(log.refs);
            before.Remove("refs/tags/release/0001");
            var plan=new GitVault.Intent {oldHash=Program.Hash(Program.Utf.GetBytes(current)),newData=current+" ",
                changes=new List<GitVault.Change>{new GitVault.Change{project=project.id,before=before,after=log.refs}}};
            Store.Atomic(journal,serializer.Serialize(plan));
            var reopened=new GitVault(target,new Store(target));
            Check(reopened.Load()==plan.newData&&!File.Exists(journal),"Could not recover a published Git update.");
            plan.oldHash=Program.Hash(Program.Utf.GetBytes(plan.newData));
            plan.newData=current;
            plan.changes[0].before=log.refs;
            plan.changes[0].after=before;
            Store.Atomic(journal,serializer.Serialize(plan));
            Check(reopened.Load()==current+" "&&!File.Exists(journal),"Unpublished Git update changed the index.");
            Console.WriteLine("PASS interrupted update: recover a published Git change and keep the old index when no reference moved.");
        }
    }
}
