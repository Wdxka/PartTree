using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace PartTree {
    internal static class NasProbe {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateDirectory(string path, IntPtr securityAttributes);

        private static void WriteAndFlush(string path, byte value, HashSet<string> created) {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                created.Add(path);
                stream.WriteByte(value);
                stream.Flush(true);
            }
        }

        private static void VerifyByte(string path, byte expected) {
            using (var stream = File.OpenRead(path)) {
                if (stream.ReadByte() != expected || stream.ReadByte() != -1)
                    throw new InvalidDataException("读回数据与写入内容不符。");
            }
        }

        private static bool HasError(IOException error, int code) {
            return error.HResult == unchecked((int)(0x80070000u | (uint)code));
        }

        private static bool RejectsCreateNew(string path) {
            try {
                using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                return false;
            } catch (IOException error) {
                if (!HasError(error, 80) && !HasError(error, 183)) throw;
                return true;
            }
        }

        private static bool RejectsSecondOpen(string path) {
            using (var owner = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
                try {
                    using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) { }
                    return false;
                } catch (IOException error) {
                    if (!HasError(error, 32)) throw;
                    return true;
                }
            }
        }

        public static object Check(string root) {
            var detail = new List<string>();
            var created = new HashSet<string>();
            bool write = false, rename = false, exclusive = false, createNew = false, replace = false, cleaned = false;
            string directory = Path.Combine(root, ".parttree-probe-" + Guid.NewGuid().ToString("N"));
            string source = Path.Combine(directory, "source.bin");
            string destination = Path.Combine(directory, "renamed.bin");
            string replacement = Path.Combine(directory, "replacement.bin");
            var stage = "创建隔离探测目录";
            bool owned = false;
            try {
                // The native call claims the directory exclusively. An existing directory is never adopted.
                if (!CreateDirectory(directory, IntPtr.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                owned = true;

                stage = "写入、刷盘和读回";
                WriteAndFlush(source, 0x31, created);
                VerifyByte(source, 0x31);
                write = true;

                stage = "验证 CreateNew 冲突";
                createNew = RejectsCreateNew(source);
                VerifyByte(source, 0x31);
                if (!createNew) detail.Add("CreateNew 未阻止同名创建。");

                stage = "验证 FileShare.None 互斥";
                exclusive = RejectsSecondOpen(source);
                if (!exclusive) detail.Add("FileShare.None 未阻止第二次打开。");

                stage = "同目录重命名和读回";
                File.Move(source, destination);
                created.Remove(source);
                created.Add(destination);
                VerifyByte(destination, 0x31);
                rename = !File.Exists(source);
                if (!rename) detail.Add("重命名后仍可看到源文件。");

                stage = "验证 File.Replace（可选）";
                WriteAndFlush(replacement, 0x32, created);
                File.Replace(replacement, destination, null);
                created.Remove(replacement);
                VerifyByte(destination, 0x32);
                replace = !File.Exists(replacement);
                if (!replace) detail.Add("File.Replace 后仍可看到替换文件。");
            } catch (Exception error) {
                detail.Add(stage + "失败：" + error.Message);
            } finally {
                if (owned) {
                    foreach (string path in created) {
                        try { File.Delete(path); }
                        catch (Exception error) { detail.Add("清理探测文件失败：" + error.Message); }
                    }
                    try {
                        Directory.Delete(directory, false);
                        cleaned = true;
                    } catch (Exception error) {
                        detail.Add("清理探测目录失败：" + error.Message);
                    }
                }
            }
            bool ok = write && rename && exclusive && createNew && cleaned;
            if (ok) detail.Insert(0, "写入、同目录重命名、独占打开及同名创建保护均通过。");
            if (replace) detail.Add("File.Replace 验证通过。");
            return new { ok, write, rename, exclusive, createNew, replace, cleaned, detail = String.Join(" ", detail) };
        }
    }
}
