using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PartTree {
    static class LegacyImport {
        public static string Stage(string sourceVault, string targetVault) {
            try {
                return StageLocal(sourceVault, targetVault);
            } catch (UnauthorizedAccessException error) {
                throw new IOException("无法访问旧库或新库。请检查目录权限。 " + error.Message, error);
            } catch (ArgumentException error) {
                throw new InvalidDataException("库路径或旧库数据无效。 " + error.Message, error);
            } catch (InvalidOperationException error) {
                throw new InvalidDataException("无法解析旧库或新库登记数据。 " + error.Message, error);
            }
        }

        static string StageLocal(string sourceVault, string targetVault) {
            string source = LocalVault(sourceVault);
            string target = LocalVault(targetVault);
            if (Inside(source, target) || Inside(target, source))
                throw new IOException("旧库与新库必须位于相互独立的目录。");

            CheckDirectory(source, false);
            string sourceIndex = Path.Combine(source, "projects.json");
            byte[] original = Read(sourceIndex);
            string index = Decode(original);
            var manifests = ManifestKeys(index);
            string sourceFolders = Path.Combine(source, "folders.json");
            byte[] originalFolders = ReadOptional(sourceFolders);
            var registrations = ReadRegistrations(originalFolders);

            CheckDirectory(target, true);
            string targetFolders = Path.Combine(target, "folders.json");
            byte[] previousFolders = ReadOptional(targetFolders);
            var merged = ReadRegistrations(previousFolders);
            bool changed = false;
            foreach (var registration in registrations) {
                string current;
                if (merged.TryGetValue(registration.Key, out current)) {
                    if (!String.Equals(current, registration.Value, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("新库已有同一目录令牌的不同登记，无法导入。");
                } else {
                    merged.Add(registration.Key, registration.Value);
                    changed = true;
                }
            }

            var checkedObjects = new HashSet<string>(StringComparer.Ordinal);
            foreach (string hash in manifests) {
                string name = hash + ".json";
                byte[] body = Read(Path.Combine(source, "manifests", name));
                if (Digest(body) != hash)
                    throw new InvalidDataException("旧库版本清单 SHA-256 校验失败：" + hash);

                var entries = Store.Json().Deserialize<List<Store.Entry>>(Decode(body));
                if (entries == null) throw new InvalidDataException("旧库版本清单格式无效：" + hash);
                foreach (var entry in entries) {
                    string objectHash = CheckHash(entry == null ? null : entry.h);
                    if (!checkedObjects.Add(objectHash)) continue;
                    string prefix = objectHash.Substring(0, 2);
                    string oldObject = Path.Combine(source, "objects", prefix, objectHash);
                    string newObject = Path.Combine(target, "objects", prefix, objectHash);
                    using (var input = OpenRead(oldObject)) {
                        CopyVerified(input, newObject, objectHash);
                    }
                }
                using (var input = new MemoryStream(body, false)) {
                    CopyVerified(input, Path.Combine(target, "manifests", name), hash);
                }
            }

            if (!Same(original, Read(sourceIndex)) || !Same(originalFolders, ReadOptional(sourceFolders)))
                throw new IOException("导入期间旧库索引发生变化。请关闭旧版 PartTree 后重试。");

            if (changed || (previousFolders == null && originalFolders != null)) {
                byte[] body = previousFolders == null ? originalFolders : Program.Utf.GetBytes(Store.Json().Serialize(merged));
                SaveRegistrations(targetFolders, previousFolders, body);
            }
            return index;
        }

        static SortedSet<string> ManifestKeys(string index) {
            var root = Store.Json().DeserializeObject(index) as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("旧库项目索引格式无效。");
            var keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (object value in GetArray(root, "projects")) {
                var project = value as Dictionary<string, object>;
                if (project == null) throw new InvalidDataException("旧库包含无效项目。");
                object demo;
                if (project.TryGetValue("demo", out demo) && Object.Equals(demo, true)) continue;
                foreach (object item in GetArray(project, "commits")) {
                    var commit = item as Dictionary<string, object>;
                    object key;
                    if (commit == null || !commit.TryGetValue("key", out key))
                        throw new InvalidDataException("旧库版本缺少清单标识。");
                    keys.Add(CheckHash(key as string));
                }
            }
            return keys;
        }

        static object[] GetArray(Dictionary<string, object> value, string name) {
            object item;
            var array = value.TryGetValue(name, out item) ? item as object[] : null;
            if (array == null) throw new InvalidDataException("旧库项目索引缺少有效的 " + name + " 数据。");
            return array;
        }

        static Dictionary<string, string> ReadRegistrations(byte[] bytes) {
            if (bytes == null) return new Dictionary<string, string>(StringComparer.Ordinal);
            var entries = Store.Json().Deserialize<Dictionary<string, string>>(Decode(bytes));
            if (entries == null || entries.Any(entry => String.IsNullOrEmpty(entry.Key) || String.IsNullOrEmpty(entry.Value)))
                throw new InvalidDataException("工作目录登记格式无效。");
            return entries;
        }

        static string CheckHash(string hash) {
            if (hash == null || !Regex.IsMatch(hash, @"\A[0-9a-f]{64}\z"))
                throw new InvalidDataException("旧库包含无效的 SHA-256 标识。");
            return hash;
        }

        static string LocalVault(string path) {
            if (String.IsNullOrWhiteSpace(path) || path.Length < 3 || path[1] != ':' ||
                (path[2] != Path.DirectorySeparatorChar && path[2] != Path.AltDirectorySeparatorChar))
                throw new IOException("请选择完整的本地库路径。");
            var full = Path.GetFullPath(path);
            string volume = Path.GetPathRoot(full);
            if (full.StartsWith(@"\\", StringComparison.Ordinal) ||
                String.Equals(full, volume, StringComparison.OrdinalIgnoreCase) ||
                new DriveInfo(volume).DriveType == DriveType.Network)
                throw new IOException("请选择本机上的普通库目录。");
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        static bool Inside(string path, string parent) {
            return (path + Path.DirectorySeparatorChar).StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        static FileAttributes? Attributes(string path) {
            try { return File.GetAttributes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        static void CheckDirectory(string path, bool create) {
            var parent = Directory.GetParent(path);
            if (parent != null) CheckDirectory(parent.FullName, create);
            var attributes = Attributes(path);
            if (attributes == null && create) {
                Directory.CreateDirectory(path);
                attributes = Attributes(path);
            }
            if (attributes == null)
                throw new DirectoryNotFoundException("找不到库目录：" + path);
            if ((attributes.Value & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("库路径包含链接或非常规目录：" + path);
        }

        static bool RegularFileExists(string path) {
            var attributes = Attributes(path);
            if (attributes == null) return false;
            if ((attributes.Value & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) != 0)
                throw new IOException("库中存在链接或非常规文件：" + path);
            return true;
        }

        static FileStream OpenRead(string path) {
            CheckDirectory(Path.GetDirectoryName(path), false);
            if (!RegularFileExists(path)) throw new FileNotFoundException("库文件缺失：" + path, path);
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.SequentialScan);
        }

        static byte[] Read(string path) {
            using (var input = OpenRead(path))
            using (var bytes = new MemoryStream()) {
                input.CopyTo(bytes);
                return bytes.ToArray();
            }
        }

        static byte[] ReadOptional(string path) {
            CheckDirectory(Path.GetDirectoryName(path), false);
            return RegularFileExists(path) ? Read(path) : null;
        }

        static string Decode(byte[] bytes) {
            string text = Program.Utf.GetString(bytes);
            return text.Length != 0 && text[0] == '\ufeff' ? text.Substring(1) : text;
        }

        static bool Same(byte[] a, byte[] b) {
            return a == null || b == null ? a == b : a.SequenceEqual(b);
        }

        static string Digest(byte[] bytes) {
            using (var stream = new MemoryStream(bytes, false)) return Digest(stream);
        }

        static string Digest(Stream stream) {
            using (var sha = SHA256.Create()) {
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            }
        }

        static bool VerifyExisting(string path, string expected) {
            if (!RegularFileExists(path)) return false;
            using (var existing = OpenRead(path)) {
                if (Digest(existing) != expected) throw new IOException("新库存在不同内容的文件，原文件已保留：" + path);
            }
            return true;
        }

        static void CopyVerified(Stream input, string target, string expected) {
            CheckDirectory(Path.GetDirectoryName(target), true);
            if (VerifyExisting(target, expected)) {
                if (Digest(input) != expected) throw new InvalidDataException("旧库对象 SHA-256 校验失败：" + expected);
                return;
            }

            string temp = target + ".import-" + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                WriteTemp(temp, input);
                using (var check = OpenRead(temp)) {
                    if (Digest(check) != expected) throw new InvalidDataException("复制内容 SHA-256 校验失败：" + expected);
                }
                try { File.Move(temp, target); }
                catch (IOException) {
                    if (!VerifyExisting(target, expected)) throw;
                }
            } finally {
                if (RegularFileExists(temp)) File.Delete(temp);
            }
        }

        static void WriteTemp(string path, Stream input) {
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                input.CopyTo(output);
                output.Flush(true);
            }
        }

        static void SaveRegistrations(string path, byte[] previous, byte[] body) {
            string temp = path + ".import-" + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var input = new MemoryStream(body, false)) WriteTemp(temp, input);
                if (!Same(previous, ReadOptional(path)))
                    throw new IOException("导入期间新库目录登记发生变化，请重试。");
                if (previous == null) File.Move(temp, path);
                else File.Replace(temp, path, null);
            } finally {
                if (RegularFileExists(temp)) File.Delete(temp);
            }
        }
    }
}
