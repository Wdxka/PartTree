using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;

namespace PartTree {
    internal static class NasSettings {
        const string FileName = "nas-settings.json";

        sealed class Data { public string address; }

        public static string Load(string home) {
            var file = Path.Combine(home, FileName);
            if (!File.Exists(file)) return NasStore.DefaultAddress;
            try {
                var data = Store.Json().Deserialize<Data>(File.ReadAllText(file, Program.Utf));
                return Normalize(data == null ? null : data.address);
            } catch { return NasStore.DefaultAddress; }
        }

        public static void Save(string home, string address) {
            var normalized = Normalize(address);
            Store.Atomic(Path.Combine(home, FileName), Store.Json().Serialize(new Data { address = normalized }));
        }

        public static string Normalize(string input) {
            if (String.IsNullOrWhiteSpace(input)) throw new InvalidDataException("NAS 地址不能为空。");
            var value = input.Trim();
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                value = value.Substring(1, value.Length - 2).Trim();
            if (value.Length == 0 || value.IndexOfAny(new[] { '*', '?' }) >= 0)
                throw new InvalidDataException("NAS 地址格式无效。");
            if (!Path.IsPathRooted(value)||!(value.StartsWith(@"\\",StringComparison.Ordinal)||
                (value.Length>=3&&Char.IsLetter(value[0])&&value[1]==':'&&(value[2]=='\\'||value[2]=='/'))))
                throw new InvalidDataException("NAS 地址必须是绝对路径。");
            if (value.StartsWith(@"\\?\", StringComparison.Ordinal) || value.StartsWith(@"\\.\", StringComparison.Ordinal))
                throw new InvalidDataException("不支持设备路径，请输入 UNC 共享路径或映射盘路径。");
            try {
                var full = Path.GetFullPath(value);
                if (!Path.IsPathRooted(full)) throw new InvalidDataException("NAS 地址必须是绝对路径。");
                full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (full.StartsWith(@"\\",StringComparison.Ordinal)&&full.Substring(2).Split('\\').Length<2)
                    throw new InvalidDataException("请填写完整的 UNC 共享路径。");
                if (full.Length == 0) throw new InvalidDataException("NAS 地址格式无效。");
                var pieces = full.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (pieces.Any(x => String.Equals(x, "PartTree-v1", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("请填写共享根目录，不要填写 PartTree-v1 或其内部目录。");
                if (full.Length <= 3 && full.EndsWith(":", StringComparison.Ordinal))
                    throw new InvalidDataException("请填写共享文件夹，不能使用整个磁盘根目录。");
                return full;
            } catch (InvalidDataException) { throw; }
            catch (Exception error) { throw new InvalidDataException("NAS 地址格式无效。" + error.Message); }
        }

        public static string Name(string address) {
            var value = address == null ? "NAS 共享" : address.TrimEnd('\\', '/');
            var slash = Math.Max(value.LastIndexOf('\\'), value.LastIndexOf('/'));
            return slash >= 0 && slash + 1 < value.Length ? value.Substring(slash + 1) : value;
        }
    }
}
