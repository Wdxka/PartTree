using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Globalization;

namespace PartTree {
    // Git commands never run in a CAD work folder. Only fixed plumbing commands,
    // dates, and validated object IDs are passed as arguments. Free text uses stdin.
    internal sealed class GitRunner {
        readonly string exe;
        public readonly string Version;
        public GitRunner() {
            exe = new [] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Git","cmd","git.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Git","cmd","git.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Git","cmd","git.exe")
            }.FirstOrDefault(File.Exists);
            Version = exe == null ? "" : Run(Program.Home,"--version");
        }
        public static string Oid(string value) {
            if (value==null || !Regex.IsMatch(value,@"\A[0-9a-f]{40}\z")) throw new InvalidDataException("Git 对象标识无效。");
            return value;
        }
        public static string Stamp(string value) {
            DateTimeOffset t;
            if(!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out t))
                throw new InvalidDataException("版本时间无效。");
            return t.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + " +0000";
        }
        public string Run(string dir,string args,string input=null,string author=null,string time=null,string scratch=null) {
            return RunCore(dir,args,input,author,time,true,scratch);
        }
        // Direct URL, no upstream or tracking refs. A wildcard matching no
        // branches/tags is allowed. Atomic push rejects a conflicting batch.
        public string RunRemote(string dir,string remote,string user,bool push,TransferProgress progress=null) {
            var url=GitHubLink.Normalize(remote);
            var options="";
            if(url.StartsWith("https://",StringComparison.Ordinal)) {
                options="-c credential.helper= -c credential.helper=manager -c http.sslBackend=schannel -c http.followRedirects=false ";
                if(!String.IsNullOrEmpty(user))options+="-c credential.username="+GitHubLink.Account(user)+" ";
            }
            var command=push ? "push --progress --atomic --no-follow-tags -- "+url+
                " refs/heads/main:refs/heads/main refs/heads/work/*:refs/heads/work/* refs/tags/release/*:refs/tags/release/*"
                : "ls-remote --refs --heads --tags -- "+url;
            return RunCore(dir,options+command,null,null,null,false,null,progress);
        }
        // Parse only known Git counters under LC_ALL=C. Server text and URLs
        // stay out of the WebView, even if a remote prints progress-like lines.
        static readonly Regex GitCounter=new Regex(@"^(Counting|Compressing|Writing) objects:\s+\d+%\s+\((\d{1,9})/(\d{1,9})\)");
        static async Task<string> ReadPush(StreamReader reader,TransferProgress progress) {
            string line,last=null;bool rejected=false;
            var clock=Stopwatch.StartNew();
            while((line=await reader.ReadLineAsync().ConfigureAwait(false))!=null) {
                if(line.Contains("[rejected]")||line.Contains("[remote rejected]"))rejected=true;
                var counter=GitCounter.Match(line);
                if(!counter.Success)continue;
                var key=counter.Groups[1].Value;
                int done=Int32.Parse(counter.Groups[2].Value),total=Int32.Parse(counter.Groups[3].Value);
                if(total<1||done>total||last==key&&clock.ElapsedMilliseconds<125&&done!=total)continue;
                last=key;clock.Restart();
                string title=key=="Counting"?"统计 Git 对象":key=="Compressing"?"压缩 Git 对象":"推送 Git 对象";
                progress.Report(new TransferProgress.Update{stage=title,unit="objects",done=done,total=total});
                if(key=="Writing"&&done==total)TransferProgress.Status(progress,"等待 GitHub 确认分支和标签");
            }
            return rejected?"[rejected]":"";
        }
        string RunCore(string dir,string args,string input,string author,string time,bool local,string scratch=null,TransferProgress progress=null) {
            if (exe==null) throw new IOException("未找到 Git for Windows。请安装到标准目录后重启客户端。");
            var si = new ProcessStartInfo(exe,"-c core.hooksPath=NUL -c gc.auto=0 -c commit.gpgSign=false -c core.autocrlf=false -c i18n.commitEncoding=UTF-8 "+args) {
                WorkingDirectory=dir, UseShellExecute=false, CreateNoWindow=true,
                RedirectStandardError=true,RedirectStandardOutput=true,RedirectStandardInput=true,
                StandardOutputEncoding=Program.Utf,StandardErrorEncoding=Encoding.UTF8
            };
            var env=si.EnvironmentVariables;
            foreach (var name in env.Keys.Cast<string>().Where(k=>k.StartsWith("GIT_",StringComparison.OrdinalIgnoreCase)).ToArray()) env.Remove(name);
            // Ignore user-level URL rewrites and push defaults for network calls too.
            env["GIT_CONFIG_NOSYSTEM"]="1";
            env["GIT_CONFIG_GLOBAL"]="NUL";
            env["GIT_TERMINAL_PROMPT"]="0";
            env["GIT_NO_REPLACE_OBJECTS"]="1";
            env["LC_ALL"]="C";
            if(args!="--version" && !args.StartsWith("init ")) env["GIT_DIR"]=".";
            if(scratch!=null) {
                // Quarantine new loose objects until the transfer is verified.
                // The real repository is read-only for this process's objects.
                env["GIT_OBJECT_DIRECTORY"]=scratch;
                env["GIT_ALTERNATE_OBJECT_DIRECTORIES"]="\""+Path.Combine(dir,"objects").Replace('\\','/')+"\"";
            }
            if(time!=null) {
                var who=Regex.Replace(author??"",@"[<>\x00-\x1f]"," ").Trim(' ','.',',',';',':','"','\\','\'');
                env["GIT_AUTHOR_NAME"]=String.IsNullOrEmpty(who)?"PartTree":who;
                env["GIT_COMMITTER_NAME"]="PartTree";
                env["GIT_AUTHOR_EMAIL"]=env["GIT_COMMITTER_EMAIL"]="parttree@local.invalid";
                env["GIT_AUTHOR_DATE"]=env["GIT_COMMITTER_DATE"]=Stamp(time);
            }
            using (var child=Process.Start(si)) {
                var output=child.StandardOutput.ReadToEndAsync();
                var errors=progress==null?child.StandardError.ReadToEndAsync():ReadPush(child.StandardError,progress);
                var feed=Task.Run(delegate {
                    try {
                        if(input!=null) {
                            var bytes=Program.Utf.GetBytes(input);
                            child.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
                        }
                    } finally { child.StandardInput.Close(); }
                });
                if(!child.WaitForExit(local?30000:120000)) {
                    try { child.Kill(); } catch(InvalidOperationException) {}
                    throw new IOException(local?"Git 操作超时，已停止本次写入。":"GitHub 操作超时，请重新检查远端状态。");
                }
                var error=errors.GetAwaiter().GetResult().Trim();
                if(!local && child.ExitCode!=0) {
                    if(error.Contains("[rejected]")||error.Contains("[remote rejected]"))
                        throw new IOException("GitHub 拒绝推送，请检查远端历史、标签或分支保护规则。");
                    throw new IOException("GitHub 操作失败，请检查仓库地址、网络、登录身份及访问权限。");
                }
                if(child.ExitCode!=0) throw new IOException("Git "+args.Split(' ')[0]+" 失败。"+error.Substring(0,Math.Min(450,error.Length)));
                feed.GetAwaiter().GetResult();
                return output.GetAwaiter().GetResult().TrimEnd('\n','\r');
            }
        }
    }
}
