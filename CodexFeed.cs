using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Web.Script.Serialization;
using System.Threading;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        // Local session metrics plus account/rateLimits/read via the installed Codex CLI.
        private sealed class CodexData
        {
            public string Model = "", Plan = "";
            public int Five = -1, Week = -1;
            public DateTime FiveReset, WeekReset, Stamp, EventTime;
            public long Context, Limit, Output, Input, Cached;
            public bool Running;

            public static int Remaining(int n, DateTime reset)
            {
                return reset != DateTime.MinValue && reset <= DateTime.UtcNow ? -1 : n;
            }
            public bool Busy { get { return Running && (DateTime.UtcNow - EventTime).TotalSeconds < 180; } }
        }

        private CodexData _codex = new CodexData();
        private CodexData _codexRpc;
        private bool _rpcCodexInFlight;
        private DateTime _lastCodexRpc = DateTime.MinValue;
        private readonly Dictionary<string, CodexData> _fileCache = new Dictionary<string, CodexData>();
        private readonly Dictionary<string, long> _fileVersions = new Dictionary<string, long>();
        private readonly Dictionary<string, long> _lengths = new Dictionary<string, long>();
        private readonly JavaScriptSerializer _meterJson = new JavaScriptSerializer { MaxJsonLength = 131072 };
        private bool _readingCodex;
        private string _feedError = "";
        private DateTime _lastScan;
        private List<FileInfo> _logs = new List<FileInfo>();

        private static void ReadWindow(CodexData data, Dictionary<string,object> w)
        {
            if (w == null) return;
            object percent = GetObj(w, "used_percent") ?? GetObj(w, "usedPercent");
            double used;
            if (percent == null || !double.TryParse(Convert.ToString(percent,CultureInfo.InvariantCulture),
                NumberStyles.Float,CultureInfo.InvariantCulture,out used) ||
                double.IsNaN(used) || used < 0 || used > 100) return;
            long span = ToLong(GetObj(w,"window_minutes") ?? GetObj(w,"windowDurationMins"));
            int left = Math.Max(0, Math.Min(100, (int)Math.Ceiling(100 - used)));
            long seconds = ToLong(GetObj(w,"resets_at") ?? GetObj(w,"resetsAt"));
            DateTime reset = seconds > 0 && seconds < 253402300799L ?
                new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds) : DateTime.MinValue;
            if (span == 300) { data.Five = left; data.FiveReset = reset; }
            if (span == 10080) { data.Week = left; data.WeekReset = reset; }
        }

        private static readonly Regex MeterRecord = new Regex(
            @"^\{.{0,160}?""type""\s*:\s*""(turn_context|event_msg)""\s*,\s*""payload""\s*:\s*\{\s*(?:""type""\s*:\s*""(token_count|task_started|task_complete|turn_aborted)"")?",
            RegexOptions.Compiled);
        private CodexData ParseMeter(string[] lines)
        {
            CodexData result = new CodexData();
            bool endSeen = false;
            for (int i = lines.Length-1; i >= 0; i--)
            {
                string line = lines[i];
                if (line.Length > 131072) continue;
                Match m = MeterRecord.Match(line);
                if (!m.Success) continue;
                bool model = m.Groups[1].Value == "turn_context";
                string kind = m.Groups[2].Value;
                if (model ? result.Model.Length > 0 : kind.Length == 0) continue;
                if (kind == "token_count" && result.Stamp != DateTime.MinValue) continue;
                if (!model && kind != "token_count" && endSeen) continue;
                Dictionary<string,object> obj;
                try { obj = _meterJson.Deserialize<Dictionary<string,object>>(line); } catch { continue; }
                var p = AsDict(GetObj(obj,"payload"));
                if (model)
                {
                    string label = Convert.ToString(GetObj(p,"model"));
                    if (Regex.IsMatch(label,@"^[a-zA-Z0-9._\-]{1,48}$"))
                        result.Model = label.ToUpperInvariant().Replace("-ASTRA"," ASTRA").Replace("-CODEX"," CODEX");
                    if (result.Stamp != DateTime.MinValue && endSeen) break;
                    continue;
                }
                DateTime time;
                if (!DateTime.TryParse(Convert.ToString(GetObj(obj,"timestamp")),CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,out time)) continue;
                if (!endSeen)
                {
                    result.Running = kind == "task_started" || kind == "token_count";
                    result.EventTime = time;
                    endSeen = true;
                }
                if (kind != "token_count") continue;
                var rate = AsDict(GetObj(p,"rate_limits"));
                string id = Convert.ToString(GetObj(rate,"limit_id"));
                if (rate == null || (id != "" && id != "codex")) continue;
                ReadWindow(result,AsDict(GetObj(rate,"primary")));
                ReadWindow(result,AsDict(GetObj(rate,"secondary")));
                if (result.Five < 0 && result.Week < 0) continue;
                result.Stamp = time;
                result.Plan = Convert.ToString(GetObj(rate,"plan_type"));
                var info = AsDict(GetObj(p,"info"));
                var last = AsDict(GetObj(info,"last_token_usage"));
                result.Limit = ToLong(GetObj(info,"model_context_window"));
                result.Context = ToLong(GetObj(last,"total_tokens"));
                result.Cached = ToLong(GetObj(last,"cached_input_tokens"));
                result.Input = ToLong(GetObj(last,"input_tokens"));
                result.Output = ToLong(GetObj(last,"output_tokens"));
            }

            return result;
        }

        // A long turn may put the model declaration far before the small usage events.
        // Search backwards once on cold start; decode only the matching metadata line.
        private string FindModel(string path)
        {
            using (var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            {
                const int chunk=256*1024, extra=128*1024;
                byte[] bytes=new byte[chunk+extra];
                byte[] marker=Encoding.ASCII.GetBytes("\"type\":\"turn_context\"");
                long floor=Math.Max(0,fs.Length-64L*1024*1024);
                for(long end=fs.Length;end>floor;end-=chunk)
                {
                    long start=Math.Max(0,end-chunk);
                    fs.Position=start;
                    int count=fs.Read(bytes,0,bytes.Length);
                    for(int j=Math.Min(count-1,chunk-1);j>=0;j--)
                    {
                        if(bytes[j]!=10 && (j!=0 || start!=0)) continue;
                        int first=bytes[j]==10?j+1:0;
                        if(first>=count || bytes[first]!=123) continue;
                        int last=Math.Min(count-marker.Length,first+160);
                        for(int k=first;k<=last;k++)
                        {
                            if(bytes[k]!=34) continue;
                            int n=1;
                            while(n<marker.Length && marker[n]==bytes[k+n]) n++;
                            if(n!=marker.Length) continue;
                            int stop=Array.IndexOf(bytes,(byte)10,k,count-k);
                            if(stop<0) stop=count;
                            if(stop-first>extra) break;
                            var found=ParseMeter(new[]{Encoding.UTF8.GetString(bytes,first,stop-first)});
                            if(found.Model!="") return found.Model;
                            break;
                        }
                    }
                }
            }
            return "";
        }

        private CodexData LatestCodex(bool force)
        {
            var folder = new DirectoryInfo(System.IO.Path.Combine(Config.CodexHome, "sessions"));
            if (!folder.Exists) return new CodexData();
            if (force || (DateTime.UtcNow-_lastScan).TotalSeconds >= 3)
            {
                _logs = folder.EnumerateFiles("rollout-*.jsonl",SearchOption.AllDirectories)
                        .OrderByDescending(f=>f.LastWriteTimeUtc).Take(12).ToList();
                _lastScan = DateTime.UtcNow;
                foreach (string key in _fileCache.Keys.Where(k=>!_logs.Any(f=>f.FullName==k)).ToList())
                { _fileCache.Remove(key); _fileVersions.Remove(key); _lengths.Remove(key); }
            }
            CodexData best = new CodexData();
            foreach (var file in _logs)
            {
                try
                {
                    file.Refresh();
                    if (!file.Exists) continue;
                    long version = file.LastWriteTimeUtc.Ticks ^ file.Length;
                    CodexData data;
                    _fileCache.TryGetValue(file.FullName,out data);
                    // An open writer can grow a log before Windows updates its modification time.
                    if (data == null && best.Stamp!=DateTime.MinValue && file.LastWriteTimeUtc < best.Stamp.AddSeconds(-2)) continue;
                    if (force || data == null || version != _fileVersions[file.FullName])
                    {
                        long delta=data==null?0:file.Length-_lengths[file.FullName];
                        int take=(int)Math.Min(2048*1024,Math.Max(128*1024,delta+8192));
                        var read = ParseMeter(ReadTailLines(file.FullName,take));
                        // Large tool/image records can push the most recent meter outside the tail.
                        if (read.Stamp == DateTime.MinValue && (data == null || force || delta > take) && file.Length > take)
                            read = ParseMeter(ReadTailLines(file.FullName,8*1024*1024));
                        if (read.Model=="" && read.Stamp>best.Stamp && (data==null || force || delta>take) && file.Length>take)
                        {
                            read.Model=FindModel(file.FullName);
                        }
                        if (data!=null && read.Model=="") read.Model=data.Model;
                        if (data!=null && read.Stamp==DateTime.MinValue && read.EventTime>data.EventTime)
                        {
                            data.Running=read.Running;
                            data.EventTime=read.EventTime;
                            data.Model=read.Model;
                        }
                        if (read.Stamp != DateTime.MinValue || data == null) data = read;
                        _fileCache[file.FullName] = data;
                        _fileVersions[file.FullName] = version;
                        _lengths[file.FullName]=file.Length;
                    }
                    if (data.Stamp > best.Stamp) best = data;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return best;
        }

        private static string FindCodexExe()
        {
            string local = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "OpenAI", "Codex", "bin", "codex.exe");
            if (File.Exists(local)) return local;
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string p = System.IO.Path.Combine(dir.Trim(), "codex.exe");
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        private CodexData QueryCodexRateLimitsRpc()
        {
            string exe = FindCodexExe();
            if (string.IsNullOrEmpty(exe)) return null;
            Process proc = null;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "app-server",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                psi.EnvironmentVariables["CODEX_HOME"] = Config.CodexHome;
                proc = Process.Start(psi);
                if (proc == null) return null;

                var sw = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false));
                sw.AutoFlush = true;
                sw.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"HakimiPet\",\"version\":\"1.0\"}}}");
                sw.WriteLine("{\"jsonrpc\":\"2.0\",\"method\":\"initialized\",\"params\":{}}");
                sw.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{}}");

                string resultLine = null;
                var done = new ManualResetEventSlim(false);
                Thread reader = new Thread(() =>
                {
                    try
                    {
                        string line;
                        while ((line = proc.StandardOutput.ReadLine()) != null)
                        {
                            if (line.IndexOf("\"id\":2", StringComparison.Ordinal) >= 0 &&
                                line.IndexOf("\"rateLimits\"", StringComparison.Ordinal) >= 0)
                            {
                                resultLine = line;
                                done.Set();
                                break;
                            }
                        }
                    }
                    catch { }
                    finally { done.Set(); }
                });
                reader.IsBackground = true;
                reader.Start();
                done.Wait(12000);
                try { if (!proc.HasExited) proc.Kill(); } catch { }
                if (string.IsNullOrEmpty(resultLine)) return null;

                var js = new JavaScriptSerializer { MaxJsonLength = 262144 };
                var root = js.Deserialize<Dictionary<string, object>>(resultLine);
                var res = AsDict(GetObj(root, "result"));
                if (res == null) return null;
                var rl = AsDict(GetObj(res, "rateLimits"));
                var byId = AsDict(GetObj(res, "rateLimitsByLimitId"));
                if (byId != null && GetObj(byId, "codex") != null)
                    rl = AsDict(GetObj(byId, "codex"));
                if (rl == null) return null;

                var parsed = new CodexData();
                ReadWindow(parsed, AsDict(GetObj(rl, "primary")));
                ReadWindow(parsed, AsDict(GetObj(rl, "secondary")));
                if (parsed.Five < 0 && parsed.Week < 0) return null;
                parsed.Plan = Convert.ToString(GetObj(rl, "planType") ?? GetObj(rl, "plan_type") ?? "");
                parsed.Stamp = DateTime.UtcNow;
                return parsed;
            }
            catch { return null; }
            finally
            {
                if (proc != null)
                {
                    try { if (!proc.HasExited) proc.Kill(); } catch { }
                    try { proc.Dispose(); } catch { }
                }
            }
        }

        private void TriggerCodexRpc(bool force)
        {
            if (_rpcCodexInFlight) return;
            if (!force && (DateTime.UtcNow - _lastCodexRpc).TotalSeconds < Config.CodexRpcSeconds) return;
            _rpcCodexInFlight = true;
            _lastCodexRpc = DateTime.UtcNow;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                CodexData rpc = QueryCodexRateLimitsRpc();
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    _rpcCodexInFlight = false;
                    if (rpc != null)
                    {
                        _codexRpc = rpc;
                        if (_codex.Stamp <= rpc.Stamp)
                        {
                            _codex.Five = rpc.Five;
                            _codex.FiveReset = rpc.FiveReset;
                            _codex.Week = rpc.Week;
                            _codex.WeekReset = rpc.WeekReset;
                            if (!string.IsNullOrEmpty(rpc.Plan)) _codex.Plan = rpc.Plan;
                            _codex.Stamp = rpc.Stamp;
                        }
                        RefreshUiFromState();
                    }
                }));
            });
        }

        private bool _forcePending;
        private void TriggerCodex(bool force)
        {
            if (!Config.CodexEnabled) return;
            TriggerCodexRpc(force);
            if (_readingCodex) { _forcePending |= force; return; }
            _readingCodex = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                CodexData data = null;
                try { data = LatestCodex(force); } catch { }
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    _readingCodex = false;
                    bool retry = _forcePending;
                    _forcePending = false;
                    if (retry) TriggerCodex(true);
                    string error = data == null ? "日志不可读" : "";
                    if (data != null && _codexRpc != null && _codexRpc.Stamp > data.Stamp)
                    {
                        data.Five = _codexRpc.Five;
                        data.FiveReset = _codexRpc.FiveReset;
                        data.Week = _codexRpc.Week;
                        data.WeekReset = _codexRpc.WeekReset;
                        if (!string.IsNullOrEmpty(_codexRpc.Plan)) data.Plan = _codexRpc.Plan;
                        data.Stamp = _codexRpc.Stamp;
                    }
                    if (!force && data == _codex && _feedError == error) return;
                    if (data != null && data.Stamp >= _codex.Stamp) _codex = data;
                    _feedError = error;
                    RefreshUiFromState();
                }));
            });
        }

        private void RefreshBoth()
        {
            TriggerCodex(true);
            TriggerAgyRefresh(true);
            TriggerTranscriptRefresh();
        }
    }
}
