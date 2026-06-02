using EW_Assistant.Services.Processes;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessMetricStatisticsWindow : Window, INotifyPropertyChanged
    {
        private readonly ProcessDataSourceConfig _config;
        private readonly IReadOnlyList<DateTime> _queryDates;
        private readonly ProcessAnalysisPayloadService _payloadService = new ProcessAnalysisPayloadService();
        private bool _hasLoaded;

        public ObservableCollection<ProcessMetricStatisticViewItem> MetricItems { get; } =
            new ObservableCollection<ProcessMetricStatisticViewItem>();

        public ObservableCollection<ProcessPressureStatisticViewItem> PressureItems { get; } =
            new ObservableCollection<ProcessPressureStatisticViewItem>();

        public ObservableCollection<ProcessFixedReferenceViewItem> FixedReferenceItems { get; } =
            new ObservableCollection<ProcessFixedReferenceViewItem>();

        public ObservableCollection<ProcessVariantOption> VariantOptions { get; } =
            new ObservableCollection<ProcessVariantOption>
            {
                new ProcessVariantOption("LG", "LG"),
                new ProcessVariantOption("SM", "SM")
            };

        public string SelectedVariantCode
        {
            get => _selectedVariantCode;
            set
            {
                var normalized = NormalizeVariantCode(value);
                if (string.Equals(_selectedVariantCode, normalized, StringComparison.OrdinalIgnoreCase))
                    return;

                _selectedVariantCode = normalized;
                OnPropertyChanged(nameof(SelectedVariantCode));
                OnPropertyChanged(nameof(SelectedVariantName));
            }
        }
        private string _selectedVariantCode = "LG";

        public string SelectedVariantName => string.IsNullOrWhiteSpace(SelectedVariantCode) ? "LG" : SelectedVariantCode;

        public string StatusText
        {
            get => _statusText;
            private set
            {
                if (_statusText == value)
                    return;

                _statusText = value ?? string.Empty;
                OnPropertyChanged(nameof(StatusText));
            }
        }
        private string _statusText = "等待统计过程指标。";

        public string SummaryText
        {
            get => _summaryText;
            private set
            {
                if (_summaryText == value)
                    return;

                _summaryText = value ?? string.Empty;
                OnPropertyChanged(nameof(SummaryText));
            }
        }
        private string _summaryText = string.Empty;

        public string ProcessTaskText
        {
            get => _processTaskText;
            private set
            {
                if (_processTaskText == value)
                    return;

                _processTaskText = value ?? string.Empty;
                OnPropertyChanged(nameof(ProcessTaskText));
            }
        }
        private string _processTaskText = string.Empty;

        public string PayloadJsonText
        {
            get => _payloadJsonText;
            private set
            {
                if (_payloadJsonText == value)
                    return;

                _payloadJsonText = value ?? string.Empty;
                OnPropertyChanged(nameof(PayloadJsonText));
            }
        }
        private string _payloadJsonText = string.Empty;

        public string DataLimitationText
        {
            get => _dataLimitationText;
            private set
            {
                if (_dataLimitationText == value)
                    return;

                _dataLimitationText = value ?? string.Empty;
                OnPropertyChanged(nameof(DataLimitationText));
            }
        }
        private string _dataLimitationText = string.Empty;

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (_isBusy == value)
                    return;

                _isBusy = value;
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsVariantSelectionEnabled));
            }
        }
        private bool _isBusy;

        public bool IsVariantSelectionEnabled => !IsBusy;

        public ProcessMetricStatisticsWindow(
            ProcessDataSourceConfig config,
            IEnumerable<DateTime> queryDates)
        {
            _config = config?.Clone();
            _selectedVariantCode = ResolveInitialVariantCode(_config);
            _queryDates = (queryDates ?? Enumerable.Empty<DateTime>())
                .Select(x => x.Date)
                .Distinct()
                .OrderByDescending(x => x)
                .ToList();

            InitializeComponent();
            DataContext = this;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_hasLoaded)
                return;

            _hasLoaded = true;
            await GenerateAsync();
        }

        private async void RegenerateButton_Click(object sender, RoutedEventArgs e)
        {
            await GenerateAsync();
        }

        private async void VariantComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_hasLoaded || IsBusy)
                return;

            await GenerateAsync();
        }

        private void CopyTaskButton_Click(object sender, RoutedEventArgs e)
        {
            CopyText(ProcessTaskText, "PROCESS_TASK 已复制。");
        }

        private void CopyJsonButton_Click(object sender, RoutedEventArgs e)
        {
            CopyText(PayloadJsonText, "PROCESS_DATA_JSON 已复制。");
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private async Task GenerateAsync()
        {
            if (IsBusy)
                return;

            IsBusy = true;
            StatusText = "正在读取 " + SelectedVariantName + " 数据并统计过程指标...";
            SummaryText = string.Empty;
            ProcessTaskText = string.Empty;
            PayloadJsonText = string.Empty;
            DataLimitationText = string.Empty;
            MetricItems.Clear();
            PressureItems.Clear();
            FixedReferenceItems.Clear();

            try
            {
                var selectedVariantCode = SelectedVariantCode;
                var payload = await Task.Run(() => _payloadService.BuildPayload(
                    _config,
                    _queryDates,
                    selectedVariantCode,
                    "B2B",
                    string.Empty));

                ProcessTaskText = payload.ProcessTask;
                PayloadJsonText = FormatJson(payload.ProcessDataJson);
                ApplyPayload(payload);

                StatusText = "统计完成：出站 "
                    + payload.OutboundRecordCount.ToString(CultureInfo.InvariantCulture)
                    + " 条，曲线 "
                    + payload.PressureCurveFileCount.ToString(CultureInfo.InvariantCulture)
                    + " 条，指标 "
                    + payload.ProcessMetricStatCount.ToString(CultureInfo.InvariantCulture)
                    + " 项。";
                SummaryText = "类型：" + SelectedVariantName
                    + "；生成时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    + "；该统计用于观察过程指标分布和数据质量。";
            }
            catch (Exception ex)
            {
                StatusText = "统计过程指标失败：" + ex.Message;
                PayloadJsonText = string.Empty;
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void ApplyPayload(ProcessAnalysisPayload payload)
        {
            var data = payload?.ProcessData;
            if (data == null && !string.IsNullOrWhiteSpace(payload?.ProcessDataJson))
                data = JObject.Parse(payload.ProcessDataJson);
            if (data == null)
                return;

            foreach (var item in data["process_metric_statistics"] as JArray ?? new JArray())
            {
                if (item is JObject obj)
                    MetricItems.Add(CreateMetricItem(obj));
            }

            AddPressureItems(data["pressure_curve_statistics"] as JObject);

            foreach (var item in data["fixed_reference_data"] as JArray ?? new JArray())
            {
                if (item is JObject obj)
                    FixedReferenceItems.Add(CreateFixedReferenceItem(obj));
            }

            DataLimitationText = string.Join(Environment.NewLine,
                (data["data_limitations"] as JArray ?? new JArray())
                .Select((x, i) => (i + 1).ToString(CultureInfo.InvariantCulture) + ". " + TokenText(x))
                .Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        private static ProcessMetricStatisticViewItem CreateMetricItem(JObject obj)
        {
            var nonzero = obj["nonzero_statistics"] as JObject;
            return new ProcessMetricStatisticViewItem
            {
                Category = TokenText(obj["category"]),
                Metric = TokenText(obj["metric"]),
                Source = TokenText(obj["source"]),
                FieldRole = TokenText(obj["field_role"]),
                SampleCount = TokenText(obj["sample_count"]),
                Median = TokenText(obj["median"]),
                ObservedRange = FormatRange(obj["observed_range_p10_p90"]),
                NonZeroSampleCount = nonzero == null ? string.Empty : TokenText(nonzero["sample_count"]),
                NonZeroMedian = nonzero == null ? string.Empty : TokenText(nonzero["median"]),
                NonZeroObservedRange = nonzero == null ? string.Empty : FormatRange(nonzero["observed_range_p10_p90"]),
                ZeroText = FormatZeroText(obj),
                InterpretationHint = TokenText(obj["interpretation_hint"])
            };
        }

        private static ProcessFixedReferenceViewItem CreateFixedReferenceItem(JObject obj)
        {
            var extraParts = new List<string>();
            if (obj["image_count"] != null)
                extraParts.Add("图片 " + TokenText(obj["image_count"]) + " 张");
            if (obj["file_size_bytes"] != null)
                extraParts.Add("大小 " + TokenText(obj["file_size_bytes"]) + " bytes");

            return new ProcessFixedReferenceViewItem
            {
                Name = TokenText(obj["name"]),
                Type = TokenText(obj["type"]),
                Status = TokenText(obj["status"]),
                Extra = string.Join("；", extraParts),
                Path = TokenText(obj["path"])
            };
        }

        private void AddPressureItems(JObject obj)
        {
            if (obj == null)
                return;

            AddPressureGroupItems("全部曲线", obj);

            AddCountItems("曲线关联类型", obj["curve_linkage_counts"] as JObject, "曲线文件按SN关联状态计数");

            AddPressureGroupItems("SN关联曲线", obj["sn_linked_curves"] as JObject);
            AddPressureGroupItems("空SN曲线", obj["blank_sn_curves"] as JObject);
            AddPressureGroupItems("未匹配SN曲线", obj["unlinked_sn_curves"] as JObject);

            var byStation = obj["by_station"] as JObject;
            if (byStation != null)
            {
                foreach (var property in byStation.Properties())
                    AddPressureGroupItems("工位" + property.Name, property.Value as JObject);
            }
        }

        private void AddPressureGroupItems(string groupName, JObject obj)
        {
            if (obj == null)
                return;

            PressureItems.Add(new ProcessPressureStatisticViewItem
            {
                Group = groupName,
                Metric = "曲线文件数",
                SampleCount = TokenText(obj["curve_file_count"]),
                Note = "当前分组样本数"
            });
            if (!string.IsNullOrWhiteSpace(TokenText(obj["unique_sn_count"])))
            {
                PressureItems.Add(new ProcessPressureStatisticViewItem
                {
                    Group = groupName,
                    Metric = "关联SN数",
                    SampleCount = TokenText(obj["unique_sn_count"]),
                    Note = "非空SN去重数量"
                });
            }

            AddNumericPressureItem(groupName, "曲线点数", obj["point_count"] as JObject, string.Empty);
            AddNumericPressureItem(groupName, "最大压力", obj["max_pressure"] as JObject, string.Empty);
            AddNumericPressureItem(groupName, "最小压力", obj["min_pressure"] as JObject, string.Empty);
            AddCountItems(groupName + "/跳变类型", obj["jump_type_counts"] as JObject, "本地算法状态计数");
            AddCountItems(groupName + "/工位", obj["station_counts"] as JObject, "曲线文件名工位计数");
            AddJumpFeatureItems(groupName + "/正常跳变", obj["normal_jump_feature_statistics"] as JObject);
            AddJumpFeatureItems(groupName + "/异常跳变", obj["abnormal_jump_feature_statistics"] as JObject);
            var missingStats = obj["missing_effective_jump_statistics"] as JObject;
            if (missingStats != null)
                AddCountItem(groupName + "/未出现有效跳变", "样本数", missingStats["sample_count"], "压力曲线关注状态计数");
        }

        private void AddCountItems(string groupName, JObject counts, string note)
        {
            if (counts == null)
                return;

            foreach (var property in counts.Properties())
                AddCountItem(groupName, property.Name, property.Value, note);
        }

        private void AddCountItem(string groupName, string metric, JToken value, string note)
        {
            if (value == null)
                return;

            PressureItems.Add(new ProcessPressureStatisticViewItem
            {
                Group = groupName,
                Metric = metric,
                SampleCount = TokenText(value),
                Note = note
            });
        }

        private void AddJumpFeatureItems(string groupName, JObject obj)
        {
            if (obj == null)
                return;

            AddNumericPressureItem(groupName, "跳变前峰值/平台起点压力", obj["jump_peak_pressure"] as JObject ?? obj["platform_start_pressure"] as JObject, string.Empty);
            AddNumericPressureItem(groupName, "跳变谷底/平台终点压力", obj["jump_valley_pressure"] as JObject ?? obj["platform_end_pressure"] as JObject, string.Empty);
            AddNumericPressureItem(groupName, "跳变幅度/平台压差", obj["jump_delta"] as JObject ?? obj["platform_delta"] as JObject, string.Empty);
            AddNumericPressureItem(groupName, "跳变位置/平台终点位置", obj["jump_axis"] as JObject ?? obj["platform_end_axis"] as JObject, string.Empty);
        }

        private void AddNumericPressureItem(string group, string metric, JObject stat, string note)
        {
            if (stat == null)
                return;

            PressureItems.Add(new ProcessPressureStatisticViewItem
            {
                Group = group,
                Metric = metric,
                SampleCount = TokenText(stat["sample_count"]),
                Median = TokenText(stat["median"]),
                ObservedRange = FormatRange(stat["observed_range_p10_p90"]),
                Min = TokenText(stat["min"]),
                Max = TokenText(stat["max"]),
                Note = note
            });
        }

        private void CopyText(string text, string successMessage)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;

            try
            {
                Clipboard.SetText(text);
                StatusText = successMessage;
            }
            catch (Exception ex)
            {
                StatusText = "复制失败：" + ex.Message;
            }
        }

        private static string FormatJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return string.Empty;

            try
            {
                return JToken.Parse(json).ToString(Formatting.Indented);
            }
            catch
            {
                return json;
            }
        }

        private static string FormatRange(JToken token)
        {
            var array = token as JArray;
            if (array == null || array.Count < 2)
                return string.Empty;

            return TokenText(array[0]) + " ~ " + TokenText(array[1]);
        }

        private static string FormatZeroText(JObject obj)
        {
            var count = TokenText(obj?["zero_count"]);
            var ratio = TokenText(obj?["zero_ratio"]);
            if (string.IsNullOrWhiteSpace(count) && string.IsNullOrWhiteSpace(ratio))
                return string.Empty;

            return count + " / " + ratio;
        }

        private static string TokenText(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return string.Empty;

            if (token.Type == JTokenType.Float)
                return token.Value<double>().ToString("0.###", CultureInfo.InvariantCulture);

            return token.Type == JTokenType.String
                ? token.Value<string>() ?? string.Empty
                : token.ToString(Formatting.None);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private static string ResolveInitialVariantCode(ProcessDataSourceConfig config)
        {
            if (config != null && string.IsNullOrWhiteSpace(config.LgDataRootPath) && !string.IsNullOrWhiteSpace(config.SmDataRootPath))
                return "SM";

            return "LG";
        }

        private static string NormalizeVariantCode(string value)
        {
            var text = (value ?? string.Empty).Trim().ToUpperInvariant();
            return string.Equals(text, "SM", StringComparison.OrdinalIgnoreCase) ? "SM" : "LG";
        }
    }

    public sealed class ProcessMetricStatisticViewItem
    {
        public string Category { get; set; } = string.Empty;
        public string Metric { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public string FieldRole { get; set; } = string.Empty;
        public string SampleCount { get; set; } = string.Empty;
        public string Median { get; set; } = string.Empty;
        public string ObservedRange { get; set; } = string.Empty;
        public string NonZeroSampleCount { get; set; } = string.Empty;
        public string NonZeroMedian { get; set; } = string.Empty;
        public string NonZeroObservedRange { get; set; } = string.Empty;
        public string ZeroText { get; set; } = string.Empty;
        public string InterpretationHint { get; set; } = string.Empty;
    }

    public sealed class ProcessPressureStatisticViewItem
    {
        public string Group { get; set; } = string.Empty;
        public string Metric { get; set; } = string.Empty;
        public string SampleCount { get; set; } = string.Empty;
        public string Median { get; set; } = string.Empty;
        public string ObservedRange { get; set; } = string.Empty;
        public string Min { get; set; } = string.Empty;
        public string Max { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
    }

    public sealed class ProcessFixedReferenceViewItem
    {
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Extra { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
    }

    public sealed class ProcessVariantOption
    {
        public ProcessVariantOption(string code, string name)
        {
            Code = code ?? string.Empty;
            Name = name ?? string.Empty;
        }

        public string Code { get; }

        public string Name { get; }
    }
}
