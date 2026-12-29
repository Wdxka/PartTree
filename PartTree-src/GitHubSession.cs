using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PartTree {
    internal sealed class GitHubOfflineException : IOException {
        public GitHubOfflineException(string message) : base(message) {}
    }
    internal sealed class GitHubUnknownException : IOException {
        public GitHubUnknownException(string message) : base(message) {}
    }

    // One operation, one cancellation boundary. Once a verified identity is
    // being persisted, cancellation cannot report a misleading "signed out".
    internal sealed class LoginAttempt : IDisposable {
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly Action<string,int> report;
        int state;
        public LoginAttempt(Action<string,int> progress) { report=progress; }
        public CancellationToken Token { get {return stop.Token;} }
        public bool Cancel() {
            if(Interlocked.CompareExchange(ref state,1,0)!=0)return false;
            stop.Cancel();
            return true;
        }
        public void Check() {
            if(Volatile.Read(ref state)==1)throw new OperationCanceledException("已取消登录。");
        }
        public void Complete() {
            if(Interlocked.CompareExchange(ref state,2,0)!=0)Check();
        }
        public void Stage(string name,int seconds) { Check();report(name,seconds); }
        public void Dispose() { stop.Dispose(); }
    }

    // Called serially on the desktop worker. Only identity metadata survives a restart.
    internal sealed class GitHubSession {
        const string OfflineMessage = "暂时无法连接 GitHub，请检查网络后重试。";
        const string AuthMessage = "无法确认 GitHub 身份，请重新登录并核对账号。";
        const string UnknownMessage = "无法确认反馈是否已提交，请先查看 GitHub Issues，避免重复提交。";
        const string DeniedMessage = "GitHub 未接受反馈，请检查账号权限、提交内容或请求限制。";
        const string UserUrl = "https://api.github.com/user";
        const string IssueUrl = "https://api.github.com/repos/"+FeedbackStore.Repo+"/issues";
        static readonly byte[] Purpose = Encoding.UTF8.GetBytes("PartTree.github.identity.v1");
        readonly bool testing;
        readonly string cache;
        string token;
        DateTime verifiedUntil;
        public string Login { get; private set; }
        public long UserId { get; private set; }
        public bool Offline { get; private set; }
        public string Remembered { get; private set; }
        internal string TestMode = "";
        internal int TestPosts;
        internal string TestBody, TestTitle;
        long rememberedId;

        public GitHubSession(string home, bool testing) {
            this.testing = testing;
            cache = Path.Combine(home, testing ? "github-session.test" : "github-session.dpapi");
            Login = Remembered = "";
            try {
                if (!File.Exists(cache) || new FileInfo(cache).Length > 16384) return;
                var bytes = Convert.FromBase64String(File.ReadAllText(cache));
                if (!testing) bytes = ProtectedData.Unprotect(bytes, Purpose, DataProtectionScope.CurrentUser);
                var fields = Encoding.UTF8.GetString(bytes).Split('\n');
                long id;
                if (fields.Length != 2 || !Int64.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out id) || id <= 0) return;
                Remembered = GitHubLink.Account(fields[0]);
                rememberedId = id;
            } catch (Exception) { /* Unreadable cache cannot establish an identity. */ }
        }

        void Reset() {
            token = null;
            Login = "";
            UserId = 0;
            Offline = false;
        }
        public void SignOut() {
            Reset();
            Remembered = "";
            rememberedId = 0;
            try { File.Delete(cache); File.Delete(cache + ".bak"); }
            catch (Exception) { throw new IOException("无法清除本机登录记录，请检查目录权限。"); }
        }
        public void Resume(LoginAttempt attempt=null) {
            Reset();
            if (Remembered == "") return;
            Login = Remembered;
            UserId = rememberedId;
            try { Verify(attempt); }
            catch (GitHubOfflineException) { /* Only a previously verified identity may work offline. */ }
            catch (IOException) { Reset(); }
            catch (InvalidDataException) { Reset(); }
            catch(OperationCanceledException) { Reset();throw; }
            finally { token = null; }
            if(attempt!=null)try {attempt.Complete();}catch { Reset();throw; }
        }
        public void SignIn(string login,LoginAttempt attempt=null,bool browser=false) {
            login = GitHubLink.Account((login ?? "").Trim());
            Reset();
            try {
                // A Git for Windows login may already be available. It still
                // has to match GitHub /user, including the remembered numeric ID.
                if(testing && TestMode=="pending" && attempt!=null) {
                    attempt.Stage("browser",120);attempt.Token.WaitHandle.WaitOne(10000);attempt.Check();
                }
                if(testing && TestMode=="timeout")throw new IOException("浏览器授权超时，请重试。");
                bool verified=false;
                if(!browser) {
                    try { VerifyLogin(login,attempt);verified=true; }
                    catch(GitHubOfflineException) { throw; }
                    catch(IOException) { if(testing)throw; }
                }
                if(!verified) {
                    if(!testing)Gcm(login,true,attempt,browser);
                    VerifyLogin(login,attempt);
                }
                if(attempt!=null)attempt.Complete();
                var bytes = Encoding.UTF8.GetBytes(Login + "\n" + UserId.ToString(CultureInfo.InvariantCulture));
                try {
                    if (!testing) bytes = ProtectedData.Protect(bytes, Purpose, DataProtectionScope.CurrentUser);
                    Store.Atomic(cache, Convert.ToBase64String(bytes));
                } catch (Exception) { throw new IOException("本机登录记录保存失败，请检查目录权限。"); }
                Remembered = Login;
                rememberedId = UserId;
            } catch { Reset(); throw; }
            finally { token = null; }
        }

        void VerifyLogin(string login,LoginAttempt attempt) {
            Login=login;
            UserId=String.Equals(login,Remembered,StringComparison.OrdinalIgnoreCase)?rememberedId:0;
            Verify(attempt);
        }
        static string Gcm(string login,bool browser,LoginAttempt attempt=null,bool force=false) {
            if(attempt!=null)attempt.Stage(browser?"browser":"stored",browser?120:15);
            var exe = new [] {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs")
            }.Where(p => Path.IsPathRooted(p)).SelectMany(p => new [] {
                Path.Combine(p, @"Git\mingw64\bin\git-credential-manager.exe"),
                Path.Combine(p, @"Git\mingw64\libexec\git-core\git-credential-manager.exe")
            }).FirstOrDefault(File.Exists);
            if (exe == null) throw new IOException("未找到 Git Credential Manager，请安装 Git for Windows。");
            try {
                var start = new ProcessStartInfo(exe, browser ? "github login --browser " + (force?"--force ":"") + "--username " + login : "get") {
                    WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
                };
                var env = start.EnvironmentVariables;
                foreach (string k in env.Keys.Cast<string>().Where(x => x.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
                    || x.StartsWith("GCM_", StringComparison.OrdinalIgnoreCase)).ToArray()) env.Remove(k);
                if (!browser) { env["GIT_TERMINAL_PROMPT"]="0"; env["GCM_INTERACTIVE"] = "never"; env["GCM_GUI_PROMPT"] = "false"; }
                using (var proc = Process.Start(start)) {
                    var output = proc.StandardOutput.ReadToEndAsync();
                    var errors = proc.StandardError.BaseStream.CopyToAsync(Stream.Null);
                    using (var input = proc.StandardInput) {
                        if (!browser) input.Write("protocol=https\nhost=github.com\nusername=" + login + "\n\n");
                    }
                    // Only cancel the helper this attempt started. Do not
                    // terminate the user's browser or another Git operation.
                    var clock=Stopwatch.StartNew();
                    int limit=browser?120000:15000;
                    try {
                        while(!proc.WaitForExit(150)) {
                            if(attempt!=null)attempt.Check();
                            if(clock.ElapsedMilliseconds>=limit)throw new TimeoutException();
                        }
                        if(attempt!=null)attempt.Check();
                    } catch {
                        try { if(!proc.HasExited){proc.Kill();proc.WaitForExit(1500);} } catch(Exception) {}
                        throw;
                    }
                    if (proc.ExitCode != 0 || !output.Wait(2000) || !errors.Wait(2000)) throw new InvalidOperationException();
                    if (browser) return "";
                    foreach (string line in output.Result.Split('\n')) {
                        if (line.StartsWith("password=", StringComparison.Ordinal)) {
                            string value = line.Substring(9).TrimEnd('\r');
                            if (value.Length > 0 && value.All(c => c > 32 && c < 127)) return value;
                        }
                    }
                }
            } catch(OperationCanceledException) { throw; }
            catch(TimeoutException) {
                throw new IOException(browser?"浏览器授权超时。请关闭过期的授权页，再重试登录。":"读取本机 GitHub 授权超时。");
            } catch (Exception) { /* Never propagate helper output or credential data. */ }
            throw new IOException(browser ? "GitHub 登录未完成，请重试浏览器授权。" : AuthMessage);
        }

        internal GitHubManifest.Connect ManifestReader() {
            var login=GitHubLink.Account(Login);
            bool isolated=testing;
            return (progress,stop)=>{
                if(isolated)throw new IOException("隔离测试不会连接真实 GitHub。");
                string secret=Gcm(login,false);
                return (path,limit)=>GitHubManifest.Get(secret,path,limit,progress,stop);
            };
        }

        public void Verify(LoginAttempt attempt=null) {
            token = null;
            if (Login == "") throw new IOException(AuthMessage);
            try {
                string name;
                long id;
                string secret = null;
                if (testing) {
                    if (TestMode == "offline") throw new GitHubOfflineException(OfflineMessage);
                    if (TestMode == "unauthorized") throw new IOException(AuthMessage);
                    name = Login;
                    secret = "synthetic";
                    using (var h = SHA256.Create())
                        id = 1L + BitConverter.ToUInt32(h.ComputeHash(Encoding.ASCII.GetBytes(name.ToLowerInvariant())), 0);
                } else {
                    secret = Gcm(Login,false,attempt);
                    if(attempt!=null)attempt.Stage("verify",15);
                    var user = Request(secret,null,attempt);
                    if(attempt!=null)attempt.Check();
                    object account;
                    name = GitHubLink.Account(user.TryGetValue("login", out account) ? account as string : null);
                    id = Positive(user, "id");
                }
                if (id <= 0 || (UserId != 0 && id != UserId) || !String.Equals(name, Login, StringComparison.OrdinalIgnoreCase))
                    throw new IOException(AuthMessage);
                Login = name;
                UserId = id;
                Offline = false;
                token = secret;
                verifiedUntil = DateTime.UtcNow.AddSeconds(60);
            } catch (GitHubOfflineException) { Offline = true; throw; }
            catch { Reset(); throw; }
        }
        static long Positive(Dictionary<string,object> result, string key) {
            object value;
            if (result == null || !result.TryGetValue(key, out value) || !(value is int || value is long)) return 0;
            return Convert.ToInt64(value);
        }
        public int CreateIssue(string title, string body) {
            var secret = token;
            token = null;
            if (Offline) throw new GitHubOfflineException(OfflineMessage);
            if (Login == "" || UserId <= 0 || secret == null || DateTime.UtcNow > verifiedUntil)
                throw new IOException(AuthMessage);
            verifiedUntil = DateTime.MinValue;
            if (testing) {
                TestPosts++;
                TestBody = body;
                TestTitle = title;
                if (TestMode == "forbidden") throw new IOException(DeniedMessage);
                if (TestMode == "unknown") throw new GitHubUnknownException(UnknownMessage);
                return 1000 + TestPosts;
            }
            var payload = Encoding.UTF8.GetBytes(Store.Json().Serialize(new { title, body }));
            long number = Positive(Request(secret, payload), "number");
            if (number <= 0 || number > Int32.MaxValue) throw new GitHubUnknownException(UnknownMessage);
            return (int)number;
        }

        static Dictionary<string,object> Request(string secret, byte[] payload,LoginAttempt attempt=null) {
            bool post = payload != null;
            try {
                // Preserve system defaults, but enable TLS 1.2 on legacy Framework targets.
                if ((int)ServicePointManager.SecurityProtocol != 0)
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var request = (HttpWebRequest)WebRequest.Create(post ? IssueUrl : UserUrl);
                request.Method = post ? "POST" : "GET";
                request.AllowAutoRedirect = false;
                request.KeepAlive = false;
                request.Timeout = request.ReadWriteTimeout = 15000;
                request.UserAgent = "PartTree-Desktop";
                request.Accept = "application/vnd.github+json";
                request.Headers["X-GitHub-Api-Version"] = "2022-11-28";
                request.Headers[HttpRequestHeader.Authorization] = "Bearer " + secret;
                if (post) {
                    request.ContentType = "application/json; charset=utf-8";
                    request.ContentLength = payload.Length;
                    request.AllowWriteStreamBuffering = false;
                    using (var stream = request.GetRequestStream()) stream.Write(payload, 0, payload.Length);
                }
                using(var cancel=attempt==null?default(CancellationTokenRegistration):attempt.Token.Register(request.Abort))
                using (var response = (HttpWebResponse)request.GetResponse()) {
                    if ((int)response.StatusCode != (post ? 201 : 200)) throw new InvalidDataException();
                    using (var stream = response.GetResponseStream())
                    using (var data = new MemoryStream()) {
                        var buffer = new byte[8192];
                        int count;
                        while ((count = stream.Read(buffer, 0, buffer.Length)) > 0) {
                            if (data.Length + count > 1048576) throw new InvalidDataException();
                            data.Write(buffer, 0, count);
                        }
                        var result = Store.Json().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(data.ToArray()));
                        if (result == null) throw new InvalidDataException();
                        return result;
                    }
                }
            } catch (WebException ex) {
                if(attempt!=null)attempt.Check();
                using (var response = ex.Response as HttpWebResponse) {
                    int status = response == null ? 0 : (int)response.StatusCode;
                    if (status >= 400 && status < 500) throw new IOException(post ? DeniedMessage : AuthMessage);
                    if (post) throw new GitHubUnknownException(UnknownMessage);
                    if (status >= 500 || ex.Status == WebExceptionStatus.Timeout || ex.Status == WebExceptionStatus.ConnectFailure ||
                        ex.Status == WebExceptionStatus.NameResolutionFailure || ex.Status == WebExceptionStatus.ProxyNameResolutionFailure ||
                        ex.Status == WebExceptionStatus.SendFailure || ex.Status == WebExceptionStatus.ReceiveFailure ||
                        ex.Status == WebExceptionStatus.ConnectionClosed) throw new GitHubOfflineException(OfflineMessage);
                    throw new IOException(AuthMessage);
                }
            } catch (Exception ex) {
                if(attempt!=null)attempt.Check();
                if (post) throw new GitHubUnknownException(UnknownMessage);
                if (ex is IOException) throw new GitHubOfflineException(OfflineMessage);
                throw new IOException(AuthMessage);
            }
        }
    }
}
