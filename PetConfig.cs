using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace HakimiDesktopPet
{
    // Read once, before the first telemetry query. Never serialize overrides into settings.json.
    internal sealed class PetConfig
    {
        public static readonly PetConfig Current = Load(
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.local.json"));

        public readonly bool CodexEnabled, GeminiEnabled, QwenEnabled;
        public readonly string CodexHome, GeminiHome, QwenModel, QwenDevice, QwenStartHint;
        public readonly int CodexPollSeconds, CodexRpcSeconds, GeminiUsageSeconds;
        public readonly int TransitionMs;
        public readonly int QwenPort, QwenContextTokens, LowIdlePercent, QuotaWarningPercent, QwenWarningPercent;
        public string QwenEndpoint { get { return "127.0.0.1:" + QwenPort; } }
        public string Warning { get; private set; }

        private readonly Dictionary<string, object> values;
        private readonly List<string> errors = new List<string>();

        internal static PetConfig Load(string path)
        {
            try
            {
                var file = new FileInfo(path);
                if (file.Length > 65536) throw new InvalidDataException();
                var json = new JavaScriptSerializer { MaxJsonLength = 65536, RecursionLimit = 8 };
                var data = json.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                if (data == null) throw new InvalidDataException();
                return new PetConfig(data);
            }
            catch (FileNotFoundException)
            {
                return new PetConfig(new Dictionary<string, object>());
            }
            catch (Exception)
            {
                // Avoid starting background probes if an unreadable override might have disabled them.
                var offline = new PetConfig(new Dictionary<string, object> {
                    { "CodexEnabled", false }, { "GeminiEnabled", false }, { "QwenEnabled", false }
                });
                offline.Warning = "config.local.json 无法读取，已暂停数据同步";
                return offline;
            }
        }

        private PetConfig(Dictionary<string, object> data)
        {
            values = data;
            CodexHome = Home("CodexHome", "CODEX_HOME", ".codex");
            GeminiHome = Home("GeminiHome", null, ".gemini");
            CodexEnabled = Enabled("CodexEnabled") && CodexHome != null;
            GeminiEnabled = Enabled("GeminiEnabled") && GeminiHome != null;
            CodexPollSeconds = Number("CodexPollSeconds", 1, 1, 60);
            CodexRpcSeconds = Number("CodexRpcSeconds", 45, 15, 3600);
            GeminiUsageSeconds = Number("GeminiUsageSeconds", 60, 30, 3600);
            QwenPort = Number("QwenPort", 8080, 1, 65535);
            QwenEnabled = Enabled("QwenEnabled") && !errors.Contains("QwenPort");
            QwenModel = Label("QwenModel", "Qwen", 32);
            QwenDevice = Label("QwenDevice", "本机", 16);
            QwenStartHint = Label("QwenStartHint", "启动 llama-server 唤醒大小姐", 60);
            QwenContextTokens = Number("QwenContextTokens", 262144, 1, 16777216);
            LowIdlePercent = Number("LowIdlePercent", 10, 1, 99);
            QuotaWarningPercent = Number("QuotaWarningPercent", 25, 1, 99);
            QwenWarningPercent = Number("QwenWarningPercent", 15, 1, 99);
            TransitionMs = Number("TransitionMs", 240, 0, 500);
            if (values.Count > 0) errors.Add("未知字段");
            if (errors.Count > 0) Warning = "请检查本地配置 · " + string.Join("、", errors);
        }

        private bool Take(string key, out object value)
        {
            if (!values.TryGetValue(key, out value)) return false;
            values.Remove(key);
            return true;
        }

        private bool Enabled(string key)
        {
            object value;
            if (!Take(key, out value)) return true;
            if (value is bool) return (bool)value;
            errors.Add(key);
            return false;
        }

        private int Number(string key, int fallback, int min, int max)
        {
            object value;
            if (!Take(key, out value)) return fallback;
            if (value is int && (int)value >= min && (int)value <= max) return (int)value;
            errors.Add(key);
            return fallback;
        }

        private string Label(string key, string fallback, int max)
        {
            object value;
            if (!Take(key, out value)) return fallback;
            string text = value as string;
            if (!string.IsNullOrWhiteSpace(text) && text.Length <= max && !Array.Exists(text.ToCharArray(), char.IsControl))
                return text.Trim();
            errors.Add(key);
            return fallback;
        }

        private string Home(string key, string variable, string folder)
        {
            object value;
            string path = Take(key, out value) ? value as string : "";
            if (path == "" && variable != null) path = Environment.GetEnvironmentVariable(variable) ?? "";
            if (!string.IsNullOrEmpty(path))
            {
                path = Environment.ExpandEnvironmentVariables(path.Trim()).Replace('/', '\\');
                // Do not follow UNC paths or relative paths from a downloaded config.
                if (path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\' &&
                    path.IndexOfAny(Path.GetInvalidPathChars()) < 0) return Path.GetFullPath(path);
            }
            if (path != "")
            {
                errors.Add(key);
                return null;
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), folder);
        }
    }
}
