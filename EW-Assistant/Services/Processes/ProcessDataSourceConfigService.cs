using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessDataSourceConfigService
    {
        public string ConfigDirectory => Path.Combine(@"D:\", "DataAI", "ProcessConfigs");

        public string ConfigFilePath => Path.Combine(ConfigDirectory, "process-data-sources.json");

        public ProcessDataSourceSettings LoadSettings()
        {
            try
            {
                if (!File.Exists(ConfigFilePath))
                    return CreateDefaultSettings();

                var json = File.ReadAllText(ConfigFilePath);
                var settings = JsonConvert.DeserializeObject<ProcessDataSourceSettings>(json)
                    ?? CreateDefaultSettings();
                Normalize(settings);
                return settings;
            }
            catch
            {
                return CreateDefaultSettings();
            }
        }

        public ProcessDataSourceConfig GetOrCreate(string processCode, string processName)
        {
            var settings = LoadSettings();
            return GetOrCreate(settings, processCode, processName).Clone();
        }

        public List<ProcessDataSourceConfig> BuildEditableConfigs(IEnumerable<Tuple<string, string>> processDefinitions)
        {
            var settings = LoadSettings();
            foreach (var item in processDefinitions ?? Enumerable.Empty<Tuple<string, string>>())
            {
                GetOrCreate(settings, item.Item1, item.Item2);
            }

            return settings.Processes
                .OrderBy(x => x.ProcessCode, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Clone())
                .ToList();
        }

        public void SaveConfigs(IEnumerable<ProcessDataSourceConfig> configs)
        {
            var settings = new ProcessDataSourceSettings();
            foreach (var config in configs ?? Enumerable.Empty<ProcessDataSourceConfig>())
            {
                if (config == null || string.IsNullOrWhiteSpace(config.ProcessCode))
                    continue;

                var copy = config.Clone();
                copy.ProcessCode = copy.ProcessCode.Trim();
                copy.ProcessName = string.IsNullOrWhiteSpace(copy.ProcessName) ? copy.ProcessCode : copy.ProcessName.Trim();
                copy.DataRootPath = (copy.DataRootPath ?? string.Empty).Trim();
                copy.LgDataRootPath = (copy.LgDataRootPath ?? string.Empty).Trim();
                copy.SmDataRootPath = (copy.SmDataRootPath ?? string.Empty).Trim();
                copy.ComparisonBaseMachineRootPath = (copy.ComparisonBaseMachineRootPath ?? string.Empty).Trim();
                copy.ComparisonMachineARootPath = (copy.ComparisonMachineARootPath ?? string.Empty).Trim();
                copy.ComparisonMachineBRootPath = (copy.ComparisonMachineBRootPath ?? string.Empty).Trim();
                copy.DateDirectoryPattern = NormalizeDateDirectoryPattern(copy.DateDirectoryPattern);
                copy.OutputDataRelativePath = NormalizeOutputDataRelativePath(copy.OutputDataRelativePath);
                copy.PressureCurveDataRelativePath = NormalizePressureCurveDataRelativePath(copy.PressureCurveDataRelativePath);
                copy.FixedParameterLgFilePath = NormalizeFixedParameterLgFilePath(copy.FixedParameterLgFilePath);
                copy.FixedParameterSmFilePath = NormalizeFixedParameterSmFilePath(copy.FixedParameterSmFilePath);
                copy.FixedParameterLgRecheckFilePath = NormalizeFixedParameterLgRecheckFilePath(copy.FixedParameterLgRecheckFilePath);
                copy.FixedParameterSmRecheckFilePath = NormalizeFixedParameterSmRecheckFilePath(copy.FixedParameterSmRecheckFilePath);
                copy.FixedParameterLgImprintImagePath = NormalizeFixedParameterLgImprintImagePath(copy.FixedParameterLgImprintImagePath);
                copy.FixedParameterSmImprintImagePath = NormalizeFixedParameterSmImprintImagePath(copy.FixedParameterSmImprintImagePath);
                copy.FixedParameterPromptExcludedKeys = NormalizeFixedParameterPromptExcludedKeys(copy.FixedParameterPromptExcludedKeys);
                copy.UpdatedAt = DateTime.Now;
                settings.Processes.Add(copy);
            }

            Normalize(settings);
            Directory.CreateDirectory(ConfigDirectory);
            var json = JsonConvert.SerializeObject(settings, Formatting.Indented);
            File.WriteAllText(ConfigFilePath, json);
        }

        public void SaveConfig(ProcessDataSourceConfig config)
        {
            if (config == null || string.IsNullOrWhiteSpace(config.ProcessCode))
                return;

            var settings = LoadSettings();
            var code = config.ProcessCode.Trim();
            settings.Processes.RemoveAll(x =>
                string.Equals(x?.ProcessCode, code, StringComparison.OrdinalIgnoreCase));
            settings.Processes.Add(config.Clone());
            SaveConfigs(settings.Processes);
        }

        private static ProcessDataSourceConfig GetOrCreate(ProcessDataSourceSettings settings, string processCode, string processName)
        {
            var normalizedCode = string.IsNullOrWhiteSpace(processCode) ? "B2B" : processCode.Trim();
            var existing = settings.Processes.FirstOrDefault(x =>
                string.Equals(x.ProcessCode, normalizedCode, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                if (string.IsNullOrWhiteSpace(existing.ProcessName))
                    existing.ProcessName = string.IsNullOrWhiteSpace(processName) ? normalizedCode : processName.Trim();
                return existing;
            }

            var created = new ProcessDataSourceConfig
            {
                ProcessCode = normalizedCode,
                ProcessName = string.IsNullOrWhiteSpace(processName) ? normalizedCode : processName.Trim()
            };
            settings.Processes.Add(created);
            return created;
        }

        private static ProcessDataSourceSettings CreateDefaultSettings()
        {
            var settings = new ProcessDataSourceSettings();
            settings.Processes.Add(new ProcessDataSourceConfig
            {
                ProcessCode = "B2B",
                ProcessName = "B2B"
            });
            return settings;
        }

        private static void Normalize(ProcessDataSourceSettings settings)
        {
            if (settings.Processes == null)
                settings.Processes = new List<ProcessDataSourceConfig>();

            var merged = new Dictionary<string, ProcessDataSourceConfig>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in settings.Processes)
            {
                if (item == null)
                    continue;

                var code = string.IsNullOrWhiteSpace(item.ProcessCode) ? "B2B" : item.ProcessCode.Trim();
                if (merged.ContainsKey(code))
                    continue;

                item.ProcessCode = code;
                item.ProcessName = string.IsNullOrWhiteSpace(item.ProcessName) ? code : item.ProcessName.Trim();
                item.DataRootPath = (item.DataRootPath ?? string.Empty).Trim();
                item.LgDataRootPath = (item.LgDataRootPath ?? string.Empty).Trim();
                item.SmDataRootPath = (item.SmDataRootPath ?? string.Empty).Trim();
                item.ComparisonBaseMachineRootPath = (item.ComparisonBaseMachineRootPath ?? string.Empty).Trim();
                item.ComparisonMachineARootPath = (item.ComparisonMachineARootPath ?? string.Empty).Trim();
                item.ComparisonMachineBRootPath = (item.ComparisonMachineBRootPath ?? string.Empty).Trim();
                item.DateDirectoryPattern = NormalizeDateDirectoryPattern(item.DateDirectoryPattern);
                item.OutputDataRelativePath = NormalizeOutputDataRelativePath(item.OutputDataRelativePath);
                item.PressureCurveDataRelativePath = NormalizePressureCurveDataRelativePath(item.PressureCurveDataRelativePath);
                item.FixedParameterLgFilePath = NormalizeFixedParameterLgFilePath(item.FixedParameterLgFilePath);
                item.FixedParameterSmFilePath = NormalizeFixedParameterSmFilePath(item.FixedParameterSmFilePath);
                item.FixedParameterLgRecheckFilePath = NormalizeFixedParameterLgRecheckFilePath(item.FixedParameterLgRecheckFilePath);
                item.FixedParameterSmRecheckFilePath = NormalizeFixedParameterSmRecheckFilePath(item.FixedParameterSmRecheckFilePath);
                item.FixedParameterLgImprintImagePath = NormalizeFixedParameterLgImprintImagePath(item.FixedParameterLgImprintImagePath);
                item.FixedParameterSmImprintImagePath = NormalizeFixedParameterSmImprintImagePath(item.FixedParameterSmImprintImagePath);
                item.FixedParameterPromptExcludedKeys = NormalizeFixedParameterPromptExcludedKeys(item.FixedParameterPromptExcludedKeys);
                merged[code] = item;
            }

            settings.Processes = merged.Values.ToList();
            GetOrCreate(settings, "B2B", "B2B");
        }

        private static string NormalizeDateDirectoryPattern(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "yyyy-MM-dd" : value.Trim();
        }

        private static string NormalizeOutputDataRelativePath(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? @"Log\出站数据信息.csv" : value.Trim();
        }

        private static string NormalizePressureCurveDataRelativePath(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "PressureData" : value.Trim();
        }

        private static string NormalizeFixedParameterLgFilePath(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? @"C:\EW-FactoryMind\Doc\视觉数据-523\吸头刚性精度-LG.xlsx"
                : value.Trim();
        }

        private static string NormalizeFixedParameterSmFilePath(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? @"C:\EW-FactoryMind\Doc\视觉数据-523\吸头刚性精度-SM.xlsx"
                : value.Trim();
        }

        private static string NormalizeFixedParameterLgRecheckFilePath(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? @"C:\EW-FactoryMind\Doc\视觉数据-523\LG\校验块复检-LG-523.xls"
                : value.Trim();
        }

        private static string NormalizeFixedParameterSmRecheckFilePath(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? @"C:\EW-FactoryMind\Doc\视觉数据-523\SM\SM小铁片数据.xlsx"
                : value.Trim();
        }

        private static string NormalizeFixedParameterLgImprintImagePath(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? @"C:\EW-FactoryMind\Doc\视觉数据-523\LG"
                : value.Trim();
        }

        private static string NormalizeFixedParameterSmImprintImagePath(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? @"C:\EW-FactoryMind\Doc\视觉数据-523\SM"
                : value.Trim();
        }

        private static List<string> NormalizeFixedParameterPromptExcludedKeys(IEnumerable<string> values)
        {
            return (values ?? Enumerable.Empty<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public sealed class ProcessDataSourceSettings
    {
        public List<ProcessDataSourceConfig> Processes { get; set; } = new List<ProcessDataSourceConfig>();
    }
}
