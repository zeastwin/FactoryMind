using EW_Assistant.Settings;
using EW_Assistant.Warnings;
using Newtonsoft.Json;
using System;
using System.IO;
using System.Text;

namespace EW_Assistant.Services
{
    public static class ConfigService
    {
        public static string FilePath => AgentControlPaths.AppConfigFilePath;

        private static AppConfig _current;
        public static AppConfig Current => _current ??= Load();

        public static event EventHandler<AppConfig> ConfigChanged;

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath, new UTF8Encoding(false));
                    var cfg = JsonConvert.DeserializeObject<AppConfig>(json);
                    if (cfg != null)
                    {
                        EnsureMcpFields(cfg);
                        _current = cfg;
                        ConfigChanged?.Invoke(null, _current);
                        return _current;
                    }
                }
            }
            catch
            {
                // 忽略，走默认
            }

            _current = AppConfig.CreateDefault();
            EnsureMcpFields(_current);
            Save(_current);
            ConfigChanged?.Invoke(null, _current);
            return _current;
        }

        public static void Save(AppConfig cfg)
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            EnsureMcpFields(cfg);

            var json = JsonConvert.SerializeObject(cfg, Formatting.Indented);
            File.WriteAllText(FilePath, json, new UTF8Encoding(false));

            if (_current == null)
            {
                _current = cfg;
            }
            else
            {
                _current.CopyFrom(cfg);
            }

            ConfigChanged?.Invoke(null, _current);
        }

        private static void EnsureMcpFields(AppConfig cfg)
        {
            if (cfg == null)
                return;

            if (string.IsNullOrWhiteSpace(cfg.ProductionLogPath))
                cfg.ProductionLogPath = @"D:\";

            if (string.IsNullOrWhiteSpace(cfg.AlarmLogPath))
                cfg.AlarmLogPath = @"D:\";

            if (string.IsNullOrWhiteSpace(cfg.IoMapCsvPath))
                cfg.IoMapCsvPath = @"D:\";
            if (string.IsNullOrWhiteSpace(cfg.MCPServerIP))
                cfg.MCPServerIP = "127.0.0.1:8081";
            else
                cfg.MCPServerIP = cfg.MCPServerIP.Trim();

            cfg.MachineCommandBaseUrl = NormalizeMachineCommandBaseUrl(cfg.MachineCommandBaseUrl);
            cfg.WorkHttpServerPrefix = NormalizeWorkHttpServerPrefix(cfg.WorkHttpServerPrefix);
            if (cfg.ReportKey == null)
                cfg.ReportKey = string.Empty;
            if (cfg.BrainKey == null)
                cfg.BrainKey = string.Empty;
            if (cfg.ExecutorKey == null)
                cfg.ExecutorKey = string.Empty;
            if (cfg.TitleBarText == null)
                cfg.TitleBarText = "T66-TCT Program Powered By EW AI";
            if (string.IsNullOrWhiteSpace(cfg.User))
                cfg.User = Environment.MachineName;
            if (cfg.MachineCode == null)
                cfg.MachineCode = string.Empty;
            if (cfg.PerformanceKey == null)
                cfg.PerformanceKey = string.Empty;
            if (cfg.DiskUsageThresholdPercent <= 0f)
                cfg.DiskUsageThresholdPercent = 90f;
            if (cfg.DiskUsageThresholdPercent > 100f)
                cfg.DiskUsageThresholdPercent = 100f;
            cfg.WarningOptions = WarningRuleOptions.Normalize(cfg.WarningOptions);
        }

        public static bool TryNormalizeHttpAddress(string rawValue, bool ensureTrailingSlash, out string normalized)
        {
            normalized = NormalizeHttpAddress(rawValue, string.Empty, ensureTrailingSlash, fallbackWhenInvalid: false);
            return !string.IsNullOrWhiteSpace(normalized);
        }

        public static string NormalizeMachineCommandBaseUrl(string rawValue)
        {
            return NormalizeHttpAddress(rawValue, "http://127.0.0.1:8081", ensureTrailingSlash: false, fallbackWhenInvalid: true);
        }

        public static string NormalizeWorkHttpServerPrefix(string rawValue)
        {
            return NormalizeHttpAddress(rawValue, "http://127.0.0.1:8091/", ensureTrailingSlash: true, fallbackWhenInvalid: true);
        }

        private static string NormalizeHttpAddress(string rawValue, string fallbackValue, bool ensureTrailingSlash, bool fallbackWhenInvalid)
        {
            var candidate = string.IsNullOrWhiteSpace(rawValue) ? fallbackValue : rawValue.Trim();
            if (string.IsNullOrWhiteSpace(candidate))
                return fallbackWhenInvalid ? fallbackValue : string.Empty;

            if (!candidate.Contains("://"))
                candidate = "http://" + candidate;

            candidate = ensureTrailingSlash
                ? candidate.TrimEnd('/') + "/"
                : candidate.TrimEnd('/');

            if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
                return fallbackWhenInvalid ? fallbackValue : string.Empty;

            var isHttpScheme =
                string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
            if (!isHttpScheme || string.IsNullOrWhiteSpace(uri.Host))
                return fallbackWhenInvalid ? fallbackValue : string.Empty;

            return candidate;
        }

        public static bool IsAgentControlModuleEnabled(AppConfig cfg = null)
        {
            var current = cfg ?? _current;
            if (current == null)
                current = Load();

            return current?.EnableAgentControlModule ?? true;
        }

        public static string ResolveBrainWorkflowApiKey(AppConfig cfg = null)
        {
            var current = cfg ?? _current;
            if (current == null)
                current = Load();

            return (current?.BrainKey ?? string.Empty).Trim();
        }

        public static string ResolveExecutorWorkflowApiKey(AppConfig cfg = null)
        {
            var current = cfg ?? _current;
            if (current == null)
                current = Load();

            return (current?.ExecutorKey ?? string.Empty).Trim();
        }
    }
}
