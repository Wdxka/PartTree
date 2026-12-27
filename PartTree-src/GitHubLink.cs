using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace PartTree {
    internal static class GitHubLink {
        const string FileName = "github-links.json";
        static readonly Regex Id = new Regex(@"\A[a-zA-Z0-9_-]{1,80}\z");
        static readonly Regex Owner = new Regex(@"\A[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,37}[a-zA-Z0-9])?\z");
        sealed class Data { public Dictionary<string,string> remotes = new Dictionary<string,string>(); }
        static Data Read(string home) {
            var file=Path.Combine(home,FileName);
            if(!File.Exists(file))return new Data();
            try {
                var data=Store.Json().Deserialize<Data>(File.ReadAllText(file,Program.Utf));
                return data==null||data.remotes==null?new Data():data;
            } catch { return new Data(); }
        }
        public static string Get(string home,string project) {
            if(!Id.IsMatch(project??""))throw new InvalidDataException("项目内部编码无效。");
            string value;
            if(!Read(home).remotes.TryGetValue(project,out value))return "";
            try { return Normalize(value); }
            catch(InvalidDataException) { return ""; } // Never display a legacy URL containing credentials.
        }
        public static void Set(string home,string project,string remote) {
            if(!Id.IsMatch(project??""))throw new InvalidDataException("项目内部编码无效。");
            var normalized=Normalize(remote);
            var data=Read(home);data.remotes[project]=normalized;
            Store.Atomic(Path.Combine(home,FileName),Store.Json().Serialize(data));
        }
        internal static string Account(string value) {
            if(!Owner.IsMatch(value??"")||value.Contains("--"))throw new InvalidDataException("GitHub 用户或组织名称无效。");
            return value;
        }
        internal static string Slug(string value) {
            // Validate the original spelling before any URI parsing can discard
            // credentials, default ports, escaped characters or dot segments.
            var raw=(value??"").Trim(' ');
            if(raw.StartsWith("https://github.com/",StringComparison.OrdinalIgnoreCase)) raw=raw.Substring("https://github.com/".Length);
            else if(raw.StartsWith("git@github.com:",StringComparison.OrdinalIgnoreCase)) raw=raw.Substring("git@github.com:".Length);
            if(raw.EndsWith("/",StringComparison.Ordinal))raw=raw.Substring(0,raw.Length-1);
            if(raw.EndsWith(".git",StringComparison.OrdinalIgnoreCase))raw=raw.Substring(0,raw.Length-4);
            var parts=raw.Split('/');
            if(parts.Length!=2 || !Regex.IsMatch(parts[1],@"\A[a-zA-Z0-9_.-]{1,100}\z") ||
               parts[1]=="." || parts[1]==".." || parts[1].EndsWith(".git",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请输入 owner/repository 或 github.com 上的 HTTPS、SSH 仓库地址。");
            return Account(parts[0])+"/"+parts[1];
        }
        public static string Normalize(string remote) {
            var slug=Slug(remote);
            return (remote.Trim(' ').StartsWith("git@",StringComparison.OrdinalIgnoreCase)?"git@github.com:":"https://github.com/")+slug+".git";
        }
        public static object Info(string home,string project) {
            var remote=Get(home,project);
            return new { remote, configured=!String.IsNullOrEmpty(remote), host=String.IsNullOrEmpty(remote)?"":"github.com" };
        }
    }
}
