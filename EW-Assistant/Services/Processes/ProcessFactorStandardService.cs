using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessFactorStandardService
    {
        public string ConfigDirectory => Path.Combine(@"D:\", "DataAI", "ProcessConfigs");

        public string ConfigFilePath => Path.Combine(ConfigDirectory, "process-factor-standards.json");

        public Dictionary<string, string> LoadStandards(string processCode)
        {
            var settings = LoadSettings();
            var code = NormalizeProcessCode(processCode);
            var process = settings.Processes.FirstOrDefault(x =>
                string.Equals(x.ProcessCode, code, StringComparison.OrdinalIgnoreCase));

            return (process?.Factors ?? new List<ProcessFactorStandardItem>())
                .Where(x => !string.IsNullOrWhiteSpace(x?.Factor))
                .GroupBy(x => x.Factor.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    x => x.Key,
                    x => (x.Last().ControlStandard ?? string.Empty).Trim(),
                    StringComparer.OrdinalIgnoreCase);
        }

        public void SaveStandards(
            string processCode,
            string processName,
            IEnumerable<ProcessFactorStandardItem> factors)
        {
            var settings = LoadSettings();
            var code = NormalizeProcessCode(processCode);
            settings.Processes.RemoveAll(x =>
                string.Equals(x?.ProcessCode, code, StringComparison.OrdinalIgnoreCase));

            var process = new ProcessFactorStandardSet
            {
                ProcessCode = code,
                ProcessName = string.IsNullOrWhiteSpace(processName) ? code : processName.Trim(),
                UpdatedAt = DateTime.Now,
                Factors = NormalizeFactors(factors).ToList()
            };
            settings.Processes.Add(process);
            Normalize(settings);

            Directory.CreateDirectory(ConfigDirectory);
            var json = JsonConvert.SerializeObject(settings, Formatting.Indented);
            File.WriteAllText(ConfigFilePath, json);
        }

        private ProcessFactorStandardSettings LoadSettings()
        {
            try
            {
                if (!File.Exists(ConfigFilePath))
                    return CreateDefaultSettings();

                var json = File.ReadAllText(ConfigFilePath);
                var settings = JsonConvert.DeserializeObject<ProcessFactorStandardSettings>(json)
                    ?? CreateDefaultSettings();
                Normalize(settings);
                return settings;
            }
            catch
            {
                return CreateDefaultSettings();
            }
        }

        private static ProcessFactorStandardSettings CreateDefaultSettings()
        {
            return new ProcessFactorStandardSettings();
        }

        private static void Normalize(ProcessFactorStandardSettings settings)
        {
            if (settings.Processes == null)
                settings.Processes = new List<ProcessFactorStandardSet>();

            var merged = new Dictionary<string, ProcessFactorStandardSet>(StringComparer.OrdinalIgnoreCase);
            foreach (var process in settings.Processes)
            {
                if (process == null)
                    continue;

                var code = NormalizeProcessCode(process.ProcessCode);
                process.ProcessCode = code;
                process.ProcessName = string.IsNullOrWhiteSpace(process.ProcessName)
                    ? code
                    : process.ProcessName.Trim();
                process.Factors = NormalizeFactors(process.Factors).ToList();
                merged[code] = process;
            }

            settings.Processes = merged.Values
                .OrderBy(x => x.ProcessCode, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static IEnumerable<ProcessFactorStandardItem> NormalizeFactors(IEnumerable<ProcessFactorStandardItem> factors)
        {
            var merged = new Dictionary<string, ProcessFactorStandardItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var factor in factors ?? Enumerable.Empty<ProcessFactorStandardItem>())
            {
                if (factor == null || string.IsNullOrWhiteSpace(factor.Factor))
                    continue;

                var name = factor.Factor.Trim();
                merged[name] = new ProcessFactorStandardItem
                {
                    Factor = name,
                    ControlStandard = (factor.ControlStandard ?? string.Empty).Trim()
                };
            }

            return merged.Values.OrderBy(x => x.Factor, StringComparer.OrdinalIgnoreCase);
        }

        private static string NormalizeProcessCode(string processCode)
        {
            return string.IsNullOrWhiteSpace(processCode) ? "B2B" : processCode.Trim();
        }
    }

    public sealed class ProcessFactorStandardSettings
    {
        public List<ProcessFactorStandardSet> Processes { get; set; } = new List<ProcessFactorStandardSet>();
    }

    public sealed class ProcessFactorStandardSet
    {
        public string ProcessCode { get; set; } = string.Empty;
        public string ProcessName { get; set; } = string.Empty;
        public List<ProcessFactorStandardItem> Factors { get; set; } = new List<ProcessFactorStandardItem>();
        public DateTime UpdatedAt { get; set; } = DateTime.MinValue;
    }

    public sealed class ProcessFactorStandardItem
    {
        public string Factor { get; set; } = string.Empty;
        public string ControlStandard { get; set; } = string.Empty;
    }
}
