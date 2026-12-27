using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace PartTree {
    sealed class Desktop : Form { }

    static class NasListChecks {
        public sealed class Listing {
            public object[] rows { get; set; }
            public int rejected { get; set; }
        }

        sealed class Fixture {
            public readonly string Root, Records, RecordPath, Id, Target;
            public readonly NasStore Share;
            public readonly Store Recipient;
            public readonly byte[] Original;

            public Fixture(string home, string name) {
                string folder = Path.Combine(home, name);
                Root = Path.Combine(folder, "share");
                string area = Path.Combine(Root, "PartTree-v1");
                Records = Path.Combine(area, "versions");
                var manifests = Path.Combine(area, "manifests");
                var objects = Path.Combine(area, "objects");
                Directory.CreateDirectory(Records);
                Directory.CreateDirectory(manifests);

                byte[] content = Program.Utf.GetBytes("synthetic part");
                string hash = Program.Hash(content);
                string prefix = Path.Combine(objects, hash.Substring(0, 2));
                Directory.CreateDirectory(prefix);
                File.WriteAllBytes(Path.Combine(prefix, hash), content);
                string key = WriteRecord(manifests, Store.Json().Serialize(new[] {
                    new Store.Entry { p = "fixture.SLDPRT", size = content.Length, h = hash }
                }));
                Id = WriteRecord(Records, Store.Json().Serialize(new NasStore.Record {
                    projectId = "fixture", project = "Synthetic", branch = "Main", version = "R01",
                    title = "Fixture", time = "2026-12-27T00:00:00Z", author = "Test",
                    oid = new string('a', 40), key = key, count = 1, bytes = content.Length
                }));
                RecordPath = Path.Combine(Records, Id + ".json");
                Original = File.ReadAllBytes(RecordPath);
                Recipient = new Store(Path.Combine(folder, "recipient"));
                Target = Path.Combine(folder, "copies");
                Directory.CreateDirectory(Target);
                Share = new NasStore(Root);
                Require(List(Share).rows.Length == 1, "Expected valid record before injection.");
            }

            public bool TakeRejected() {
                try { Share.Take(Recipient, Id, Target); }
                catch (Exception error) {
                    if (!(error is IOException || error is InvalidDataException || error is ArgumentException ||
                        error is InvalidOperationException)) throw;
                    Require(!Directory.EnumerateFileSystemEntries(Target).Any(), "Rejected record created a copy.");
                    return true;
                }
                return false;
            }
        }

        static string WriteRecord(string dir, string data) {
            byte[] bytes = Program.Utf.GetBytes(data);
            string id = Program.Hash(bytes);
            File.WriteAllBytes(Path.Combine(dir, id + ".json"), bytes);
            return id;
        }

        static Listing List(NasStore share,bool verifyAll=true) {
            var json = Store.Json();
            return json.Deserialize<Listing>(json.Serialize(share.List(verifyAll)));
        }

        static void Require(bool condition, string message) {
            if (!condition) throw new InvalidOperationException(message);
        }

        static int Observe(Fixture fixture, string label) {
            var same = List(fixture.Share);
            var fresh = List(new NasStore(fixture.Root));
            bool rejectsTake = fixture.TakeRejected();
            Require(fresh.rows.Length == 0 && fresh.rejected == 1, "Fresh list did not reject " + label);
            Console.WriteLine("{0}: same rows/rejected={1}/{2}; fresh={3}/{4}; take rejected={5}",
                label, same.rows.Length, same.rejected, fresh.rows.Length, fresh.rejected, rejectsTake);
            return same.rows.Length != 0 || same.rejected != 1 || !rejectsTake ? 1 : 0;
        }

        static int Test(string home) {
            var timed = new Fixture(home, "polling");
            var previous = File.GetLastWriteTimeUtc(timed.RecordPath);
            Require(List(timed.Share,false).rows.Length==1,"Polling missed an unchanged record.");
            var tmp = (byte[])timed.Original.Clone();
            tmp[3]^=1;
            File.WriteAllBytes(timed.RecordPath,tmp);
            File.SetLastWriteTimeUtc(timed.RecordPath,previous.AddSeconds(5));
            Require(List(timed.Share,false).rejected==1,"Polling missed a changed timestamp.");
            File.WriteAllBytes(timed.RecordPath,timed.Original);
            Require(List(timed.Share,false).rows.Length==1,"Polling did not restore a repaired record.");
            var restoredTime=File.GetLastWriteTimeUtc(timed.RecordPath);
            File.WriteAllBytes(timed.RecordPath,tmp);
            File.SetLastWriteTimeUtc(timed.RecordPath,restoredTime);
            Require(List(timed.Share).rejected==1,"Manual refresh did not verify content with unchanged timestamp.");
            Console.WriteLine("PASS polling: unchanged, changed and repaired records, manual recheck of equal length and timestamp.");
            var corrupt = new Fixture(home, "corrupt");
            var payload = (byte[])corrupt.Original.Clone();
            payload[0] ^= 1;
            File.WriteAllBytes(corrupt.RecordPath, payload);
            int failures = Observe(corrupt, "same-length corruption");

            var replacement = new Fixture(home, "replace");
            string incoming = replacement.RecordPath + ".incoming";
            var metadata = Store.Json().Deserialize<NasStore.Record>(Program.Utf.GetString(replacement.Original));
            metadata.title = "Unrelated payload";
            File.WriteAllText(incoming, Store.Json().Serialize(metadata), Program.Utf);
            File.Replace(incoming, replacement.RecordPath, null);
            failures += Observe(replacement, "same-name replacement");

            var missing = new Fixture(home, "missing");
            File.Move(missing.RecordPath, missing.RecordPath + ".moved");
            Require(List(missing.Share).rows.Length == 0 && missing.TakeRejected(), "Missing file stayed visible or readable.");
            File.WriteAllText(missing.RecordPath, "null", Program.Utf);
            failures += Observe(missing, "missing then same-name malformed recreation");

            var malformed = new Fixture(home, "malformed");
            WriteRecord(malformed.Records, "{broken");
            WriteRecord(malformed.Records, "null");
            var syntax = List(malformed.Share);
            Require(syntax.rows.Length == 1 && syntax.rejected == 2, "Correctly hashed malformed records were not rejected.");
            Console.WriteLine("correctly hashed invalid JSON or schema: {0} rejected", syntax.rejected);

            var noDirectory = new Fixture(home, "missing-directory");
            string moved = noDirectory.Records + ".moved";
            Directory.Move(noDirectory.Records, moved);
            Require(List(noDirectory.Share).rows.Length == 0 && noDirectory.TakeRejected(), "Missing record directory stayed visible or readable.");
            File.WriteAllText(Path.Combine(moved, Path.GetFileName(noDirectory.RecordPath)), "null", Program.Utf);
            Directory.Move(moved, noDirectory.Records);
            failures += Observe(noDirectory, "directory disappears then returns damaged");

            var offline = new Fixture(home, "offline");
            string offlineRoot = offline.Root + ".offline";
            Directory.Move(offline.Root, offlineRoot);
            bool unavailable = false;
            try { List(offline.Share); } catch (IOException) { unavailable = true; }
            Require(unavailable && offline.TakeRejected(), "Offline share did not report unavailable.");
            var movedRecord = Path.Combine(offlineRoot, "PartTree-v1", "versions", Path.GetFileName(offline.RecordPath));
            File.WriteAllBytes(movedRecord, new byte[0]);
            Directory.Move(offlineRoot, offline.Root);
            failures += Observe(offline, "offline then reconnect to truncated record");
            Console.WriteLine("Cache regression failures: " + failures);
            return failures == 0 ? 0 : 1;
        }

        public static int Main() {
            try {
                var home = Path.Combine(Path.GetDirectoryName(typeof(NasListChecks).Assembly.Location),
                    "run-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(home);
                Program.Home = home;
                Console.WriteLine(home);
                return Test(home);
            } catch (Exception error) {
                Console.Error.WriteLine(error);
                return 2;
            }
        }
    }
}
