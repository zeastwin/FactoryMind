using EW_Assistant.Services;
using EW_Assistant.Services.Processes;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessAnalysisView : UserControl, INotifyPropertyChanged
    {
        private const string DefaultProcessAnalysisTask = "分析当前日期范围内 B2B 工艺数据，输出数据分析、核心结论和建议。";
        private const string InitialAiConclusionText = "点击“生成AI分析”后显示当前日期范围内的工艺数据分析结果。";

        public ObservableCollection<ProcessDefinition> ProcessOptions { get; } =
            new ObservableCollection<ProcessDefinition>();

        public ObservableCollection<ProcessFactorItem> KeyFactors { get; } =
            new ObservableCollection<ProcessFactorItem>();

        public ObservableCollection<ProcessAnalysisVariantOption> AnalysisVariantOptions { get; } =
            new ObservableCollection<ProcessAnalysisVariantOption>();

        public string CurrentProcessName
        {
            get => _currentProcessName;
            private set
            {
                if (_currentProcessName == value)
                    return;

                _currentProcessName = value ?? string.Empty;
                OnPropertyChanged(nameof(CurrentProcessName));
            }
        }
        private string _currentProcessName = string.Empty;

        public string CurrentProcessStatus
        {
            get => _currentProcessStatus;
            private set
            {
                if (_currentProcessStatus == value)
                    return;

                _currentProcessStatus = value ?? string.Empty;
                OnPropertyChanged(nameof(CurrentProcessStatus));
            }
        }
        private string _currentProcessStatus = string.Empty;

        public DateTime? StartDate
        {
            get => _startDate;
            set
            {
                if (_startDate == value)
                    return;

                _startDate = value;
                OnPropertyChanged(nameof(StartDate));
                NormalizeDateRange(startChanged: true);
            }
        }
        private DateTime? _startDate = GetDefaultStartDate();

        public DateTime? EndDate
        {
            get => _endDate;
            set
            {
                if (_endDate == value)
                    return;

                _endDate = value;
                OnPropertyChanged(nameof(EndDate));
                NormalizeDateRange(startChanged: false);
            }
        }
        private DateTime? _endDate = DateTime.Today;

        public string DateRangeText
        {
            get => _dateRangeText;
            private set
            {
                if (_dateRangeText == value)
                    return;

                _dateRangeText = value ?? string.Empty;
                OnPropertyChanged(nameof(DateRangeText));
            }
        }
        private string _dateRangeText = string.Empty;

        public string DateRangeSpanText
        {
            get => _dateRangeSpanText;
            private set
            {
                if (_dateRangeSpanText == value)
                    return;

                _dateRangeSpanText = value ?? string.Empty;
                OnPropertyChanged(nameof(DateRangeSpanText));
            }
        }
        private string _dateRangeSpanText = string.Empty;

        private bool _normalizingDateRange;

        public string AiConclusionSummary
        {
            get => _aiConclusionSummary;
            private set
            {
                if (_aiConclusionSummary == value)
                    return;

                _aiConclusionSummary = value ?? string.Empty;
                OnPropertyChanged(nameof(AiConclusionSummary));
                OnPropertyChanged(nameof(CanExportAiConclusion));
            }
        }
        private string _aiConclusionSummary = string.Empty;

        public bool CanExportAiConclusion =>
            !string.IsNullOrWhiteSpace(AiConclusionSummary)
            && !string.Equals(AiConclusionSummary.Trim(), InitialAiConclusionText, StringComparison.Ordinal)
            && !string.Equals(AiConclusionSummary.Trim(), "待接入 AI Workflow 输出结论。", StringComparison.Ordinal);

        public string SelectedAnalysisVariantCode
        {
            get => _selectedAnalysisVariantCode;
            set
            {
                var normalized = NormalizeVariantCode(value);
                if (_selectedAnalysisVariantCode == normalized)
                    return;

                _selectedAnalysisVariantCode = normalized;
                OnPropertyChanged(nameof(SelectedAnalysisVariantCode));
                OnPropertyChanged(nameof(IsLgAnalysisVariantSelected));
                OnPropertyChanged(nameof(IsSmAnalysisVariantSelected));
            }
        }
        private string _selectedAnalysisVariantCode = "LG";

        public bool IsLgAnalysisVariantSelected
        {
            get => string.Equals(SelectedAnalysisVariantCode, "LG", StringComparison.OrdinalIgnoreCase);
            set
            {
                if (value)
                    SelectedAnalysisVariantCode = "LG";
            }
        }

        public bool IsSmAnalysisVariantSelected
        {
            get => string.Equals(SelectedAnalysisVariantCode, "SM", StringComparison.OrdinalIgnoreCase);
            set
            {
                if (value)
                    SelectedAnalysisVariantCode = "SM";
            }
        }

        public bool IsLgAnalysisVariantAvailable
        {
            get => _isLgAnalysisVariantAvailable;
            private set
            {
                if (_isLgAnalysisVariantAvailable == value)
                    return;

                _isLgAnalysisVariantAvailable = value;
                OnPropertyChanged(nameof(IsLgAnalysisVariantAvailable));
            }
        }
        private bool _isLgAnalysisVariantAvailable = true;

        public bool IsSmAnalysisVariantAvailable
        {
            get => _isSmAnalysisVariantAvailable;
            private set
            {
                if (_isSmAnalysisVariantAvailable == value)
                    return;

                _isSmAnalysisVariantAvailable = value;
                OnPropertyChanged(nameof(IsSmAnalysisVariantAvailable));
            }
        }
        private bool _isSmAnalysisVariantAvailable = true;

        public string ProcessAnalysisStatusText
        {
            get => _processAnalysisStatusText;
            private set
            {
                if (_processAnalysisStatusText == value)
                    return;

                _processAnalysisStatusText = value ?? string.Empty;
                OnPropertyChanged(nameof(ProcessAnalysisStatusText));
            }
        }
        private string _processAnalysisStatusText = "可基于当前日期范围生成 Dify 工艺分析。";

        public bool IsGeneratingProcessAnalysis
        {
            get => _isGeneratingProcessAnalysis;
            private set
            {
                if (_isGeneratingProcessAnalysis == value)
                    return;

                _isGeneratingProcessAnalysis = value;
                OnPropertyChanged(nameof(IsGeneratingProcessAnalysis));
                OnPropertyChanged(nameof(CanGenerateProcessAnalysis));
                OnPropertyChanged(nameof(GenerateProcessAnalysisButtonText));
            }
        }
        private bool _isGeneratingProcessAnalysis;

        public bool CanGenerateProcessAnalysis => !IsGeneratingProcessAnalysis;

        public string GenerateProcessAnalysisButtonText =>
            IsGeneratingProcessAnalysis ? "生成中..." : "生成AI分析";

        private ProcessSnDataWindow _snDataWindow;
        private FixedProcessParameterWindow _fixedParameterWindow;
        private ProcessParameterRecommendationWindow _parameterRecommendationWindow;
        private readonly ProcessDataSourceConfigService _processConfigService = new ProcessDataSourceConfigService();
        private readonly ProcessFactorStandardService _factorStandardService = new ProcessFactorStandardService();
        private readonly ProcessParameterRecommendationService _parameterRecommendationService = new ProcessParameterRecommendationService();
        private readonly ProcessAnalysisWorkflowClient _processAnalysisWorkflowClient = new ProcessAnalysisWorkflowClient();
        private readonly ProcessAnalysisExportService _processAnalysisExportService = new ProcessAnalysisExportService();
        private ProcessDataSourceConfig _currentDataConfig;
        private string _currentProcessCode = string.Empty;

        public string DataSourceStatusText
        {
            get => _dataSourceStatusText;
            private set
            {
                if (_dataSourceStatusText == value)
                    return;

                _dataSourceStatusText = value ?? string.Empty;
                OnPropertyChanged(nameof(DataSourceStatusText));
            }
        }
        private string _dataSourceStatusText = string.Empty;

        public string RuleStatusText
        {
            get => _ruleStatusText;
            private set
            {
                if (_ruleStatusText == value)
                    return;

                _ruleStatusText = value ?? string.Empty;
                OnPropertyChanged(nameof(RuleStatusText));
            }
        }
        private string _ruleStatusText = string.Empty;

        public ProcessAnalysisView()
        {
            InitializeComponent();
            DataContext = this;

            LoadProcessOptions();
            InitializeDateRange();
            ApplyProcess(ProcessOptions.FirstOrDefault(x => x.Code == "B2B"));
        }

        private void SwitchProcessButton_Click(object sender, RoutedEventArgs e)
        {
            var window = new ProcessSwitchWindow(ProcessOptions, CurrentProcessName)
            {
                Owner = Window.GetWindow(this)
            };

            if (window.ShowDialog() == true)
            {
                ApplyProcess(window.SelectedProcess);
            }
        }

        private void LoadProcessOptions()
        {
            ProcessOptions.Clear();
            ProcessOptions.Add(new ProcessDefinition
            {
                Code = "B2B",
                Name = "B2B",
                Status = "已启用",
                Description = "设备组装工艺",
                IsAvailable = true
            });
            ProcessOptions.Add(new ProcessDefinition
            {
                Code = "FUTURE-1",
                Name = "待新增工艺",
                Status = "未启用",
                Description = "待新增",
                IsAvailable = false
            });
        }

        private void InitializeDateRange()
        {
            SetDateRange(GetDefaultStartDate(), DateTime.Today);
        }

        private static DateTime GetDefaultStartDate()
        {
            return DateTime.Today.AddMonths(-3);
        }

        private void ApplyProcess(ProcessDefinition process)
        {
            if (process == null)
                return;

            CurrentProcessName = process.Name;
            CurrentProcessStatus = process.Status;
            _currentProcessCode = process.Code ?? string.Empty;

            KeyFactors.Clear();

            if (process.Code == "B2B")
            {
                LoadB2BFramework();
                LoadCurrentProcessDataConfig();
                return;
            }

            DataSourceStatusText = "未接入";
            RuleStatusText = "未启用";
            LoadEmptyAnalysisFramework();
        }

        private void LoadB2BFramework()
        {
            AddFactor("组装压力", "35 / 45 N, ±1 N", "稳定", "#10B981");
            AddFactor("组装对位精度", "±0.05 mm", "稳定", "#10B981");
            AddFactor("校准精度", "±0.02 mm", "稳定", "#10B981");
            AddFactor("组装水平度", "均匀度待确认", "高关注", "#DC2626");
            AddFactor("组装速度", "1-2 mm/s", "稳定", "#10B981");
            AddFactor("吸嘴刚性与底座支持刚性", "待确认", "高关注", "#DC2626");
            AddFactor("压力曲线与跳变点", "峰值前局部回落点，幅度待确认", "高关注", "#DC2626");
            AddFactor("压力与模组位置相互监控", "待确认", "高关注", "#DC2626");
            AddFactor("BTB 来料尺寸", "长宽尺寸", "待确认", "#F59E0B");
            AddFactor("CT", "单工艺 CT", "待确认", "#F59E0B");
            ApplySavedFactorStandards();

            DataSourceStatusText = "待接入";
            RuleStatusText = "待确认";

            LoadB2BAiConclusion();
        }

        private void LoadEmptyAnalysisFramework()
        {
            AiConclusionSummary = "待接入 AI Workflow 输出结论。";
        }

        private void LoadB2BAiConclusion()
        {
            AiConclusionSummary = InitialAiConclusionText;
        }

        private void LoadCurrentProcessDataConfig()
        {
            _currentDataConfig = _processConfigService.GetOrCreate(_currentProcessCode, CurrentProcessName);
            RefreshProcessDataSourceStatus();
        }

        private void RefreshProcessDataSourceStatus()
        {
            if (_currentDataConfig == null)
            {
                DataSourceStatusText = "待配置";
                RuleStatusText = "待配置";
                RefreshAnalysisVariantOptions();
                return;
            }

            DataSourceStatusText = _currentDataConfig.HasAnyPath ? "已配置" : "待配置";
            RuleStatusText = _currentDataConfig.HasQueryPath ? "3项待验证" : "待配置";
            RefreshAnalysisVariantOptions();
        }

        private void RefreshAnalysisVariantOptions()
        {
            var previous = SelectedAnalysisVariantCode;
            AnalysisVariantOptions.Clear();

            if (_currentDataConfig == null || !_currentDataConfig.HasAnyPath)
            {
                AnalysisVariantOptions.Add(new ProcessAnalysisVariantOption("LG", "LG 数据"));
                AnalysisVariantOptions.Add(new ProcessAnalysisVariantOption("SM", "SM 数据"));
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(_currentDataConfig.LgDataRootPath))
                    AnalysisVariantOptions.Add(new ProcessAnalysisVariantOption("LG", "LG 数据"));
                if (!string.IsNullOrWhiteSpace(_currentDataConfig.SmDataRootPath))
                    AnalysisVariantOptions.Add(new ProcessAnalysisVariantOption("SM", "SM 数据"));
            }

            if (AnalysisVariantOptions.Count == 0)
                AnalysisVariantOptions.Add(new ProcessAnalysisVariantOption("LG", "LG 数据"));

            IsLgAnalysisVariantAvailable = AnalysisVariantOptions.Any(x => string.Equals(x.Code, "LG", StringComparison.OrdinalIgnoreCase));
            IsSmAnalysisVariantAvailable = AnalysisVariantOptions.Any(x => string.Equals(x.Code, "SM", StringComparison.OrdinalIgnoreCase));

            SelectedAnalysisVariantCode = AnalysisVariantOptions.Any(x => string.Equals(x.Code, previous, StringComparison.OrdinalIgnoreCase))
                ? previous
                : AnalysisVariantOptions.First().Code;
        }

        private void OpenProcessDataConfigButton_Click(object sender, RoutedEventArgs e)
        {
            var window = new ProcessDataConfigWindow(ProcessOptions, CurrentProcessName)
            {
                Owner = Window.GetWindow(this)
            };

            if (window.ShowDialog() == true)
            {
                LoadCurrentProcessDataConfig();
                MainWindow.PostProgramInfo("工艺数据源配置已保存。", "ok");
            }
        }

        private void OpenSnDataWindowButton_Click(object sender, RoutedEventArgs e)
        {
            if (_snDataWindow != null)
            {
                _snDataWindow.WindowState = WindowState.Maximized;
                _snDataWindow.Activate();
                return;
            }

            if (_currentDataConfig == null)
                LoadCurrentProcessDataConfig();

            _snDataWindow = new ProcessSnDataWindow(
                _currentDataConfig,
                GetQueryDates())
            {
                Owner = Window.GetWindow(this),
                WindowState = WindowState.Maximized
            };
            _snDataWindow.Closed += (_, __) => _snDataWindow = null;
            _snDataWindow.Show();
        }

        private void OpenFixedProcessParameterWindowButton_Click(object sender, RoutedEventArgs e)
        {
            if (_fixedParameterWindow != null)
            {
                _fixedParameterWindow.WindowState = WindowState.Maximized;
                _fixedParameterWindow.Activate();
                return;
            }

            if (_currentDataConfig == null)
                LoadCurrentProcessDataConfig();

            _fixedParameterWindow = new FixedProcessParameterWindow(_currentDataConfig)
            {
                Owner = Window.GetWindow(this),
                WindowState = WindowState.Maximized
            };
            _fixedParameterWindow.Closed += (_, __) => _fixedParameterWindow = null;
            _fixedParameterWindow.Show();
        }

        private void OpenParameterRecommendationWindowButton_Click(object sender, RoutedEventArgs e)
        {
            if (_parameterRecommendationWindow != null)
            {
                _parameterRecommendationWindow.WindowState = WindowState.Maximized;
                _parameterRecommendationWindow.Activate();
                return;
            }

            LoadCurrentProcessDataConfig();

            _parameterRecommendationWindow = new ProcessParameterRecommendationWindow(
                _currentDataConfig,
                GetQueryDates())
            {
                Owner = Window.GetWindow(this),
                WindowState = WindowState.Maximized
            };
            _parameterRecommendationWindow.Closed += (_, __) => _parameterRecommendationWindow = null;
            _parameterRecommendationWindow.Show();
        }

        private void OpenKeyFactorsPopupButton_Click(object sender, RoutedEventArgs e)
        {
            if (KeyFactorsPopup == null)
                return;

            KeyFactorsPopup.IsOpen = !KeyFactorsPopup.IsOpen;
        }

        private void CloseKeyFactorsPopup_Click(object sender, RoutedEventArgs e)
        {
            if (KeyFactorsPopup != null)
                KeyFactorsPopup.IsOpen = false;
        }

        private void SaveKeyFactorStandardsButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CommitKeyFactorsEdit();
                _factorStandardService.SaveStandards(
                    _currentProcessCode,
                    CurrentProcessName,
                    KeyFactors.Select(x => new ProcessFactorStandardItem
                    {
                        Factor = x.Factor,
                        ControlStandard = x.ControlStandard
                    }));
                MainWindow.PostProgramInfo("关键影响因素管控标准已保存。", "ok");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("关键影响因素管控标准保存失败：" + ex.Message, "error");
            }
        }

        private async void GenerateProcessAnalysisButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsGeneratingProcessAnalysis)
                return;

            LoadCurrentProcessDataConfig();
            if (_currentDataConfig == null || !_currentDataConfig.HasQueryPath)
            {
                ProcessAnalysisStatusText = "请先配置 B2B 的 LG 或 SM 数据根目录、出站数据路径与压力曲线路径。";
                return;
            }

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
            {
                ProcessAnalysisStatusText = "请先在设置页填写 API URL 与 ProcessAnalysis Key。";
                return;
            }

            var dates = GetQueryDates();
            var variantCode = SelectedAnalysisVariantCode;
            IsGeneratingProcessAnalysis = true;
            ProcessAnalysisStatusText = "正在读取 " + variantCode + " 数据并构建 Dify 输入...";

            try
            {
                var report = await Task.Run(() =>
                    _parameterRecommendationService.BuildReport(_currentDataConfig, dates, variantCode));
                var dataJson = BuildProcessAnalysisDataJson(report, dates, variantCode);

                ProcessAnalysisStatusText = "正在调用 B2B 工艺分析 Workflow...";
                var markdown = await _processAnalysisWorkflowClient.GenerateMarkdownAsync(
                    DefaultProcessAnalysisTask,
                    dataJson,
                    CancellationToken.None);

                AiConclusionSummary = string.IsNullOrWhiteSpace(markdown)
                    ? "Workflow 已返回，但未解析到 Markdown 文本。"
                    : markdown.Trim();
                ProcessAnalysisStatusText = "AI 分析已生成：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                MainWindow.PostProgramInfo("B2B 工艺 AI 分析已生成。", "ok");
            }
            catch (Exception ex)
            {
                ProcessAnalysisStatusText = "生成 AI 分析失败：" + ex.Message;
                MainWindow.PostProgramInfo("B2B 工艺 AI 分析失败：" + ex.Message, "error");
            }
            finally
            {
                IsGeneratingProcessAnalysis = false;
            }
        }

        private void CopyAiConclusionButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(AiConclusionSummary))
            {
                MainWindow.PostProgramInfo("当前没有可复制的 AI 分析回答。", "warn");
                return;
            }

            try
            {
                Clipboard.SetText(AiConclusionSummary);
                MainWindow.PostProgramInfo("AI 分析回答已复制。", "ok");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("复制 AI 分析回答失败：" + ex.Message, "error");
            }
        }

        private void ExportAiConclusionTextButton_Click(object sender, RoutedEventArgs e)
        {
            ExportAiConclusion(isPdf: false);
        }

        private void ExportAiConclusionPdfButton_Click(object sender, RoutedEventArgs e)
        {
            ExportAiConclusion(isPdf: true);
        }

        private void ExportAiConclusion(bool isPdf)
        {
            if (!CanExportAiConclusion)
            {
                MainWindow.PostProgramInfo("当前没有可导出的 AI 分析回答。", "warn");
                return;
            }

            var dialog = CreateAiConclusionExportDialog(isPdf);
            if (dialog.ShowDialog() != true)
                return;

            var targetPath = NormalizeExportFilePath(dialog.FileName, isPdf ? ".pdf" : ".txt");
            try
            {
                if (isPdf)
                {
                    _processAnalysisExportService.ExportPdf(
                        AiConclusionSummary,
                        targetPath,
                        CurrentProcessName,
                        SelectedAnalysisVariantCode,
                        DateRangeText);
                }
                else
                {
                    _processAnalysisExportService.ExportText(
                        AiConclusionSummary,
                        targetPath,
                        CurrentProcessName,
                        SelectedAnalysisVariantCode,
                        DateRangeText);
                }

                MainWindow.PostProgramInfo("AI 分析回答已导出：" + targetPath, "ok");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("导出 AI 分析回答失败：" + ex.Message, "error");
            }
        }

        private SaveFileDialog CreateAiConclusionExportDialog(bool isPdf)
        {
            return new SaveFileDialog
            {
                Title = isPdf ? "导出 AI 分析 PDF" : "导出 AI 分析 TXT",
                Filter = isPdf ? "PDF 文件 (*.pdf)|*.pdf" : "纯文本文件 (*.txt)|*.txt",
                DefaultExt = isPdf ? ".pdf" : ".txt",
                AddExtension = true,
                FileName = BuildAiConclusionExportFileName(isPdf ? ".pdf" : ".txt")
            };
        }

        private string BuildAiConclusionExportFileName(string extension)
        {
            var start = StartDate.HasValue ? StartDate.Value.ToString("yyyyMMdd") : "start";
            var end = EndDate.HasValue ? EndDate.Value.ToString("yyyyMMdd") : "end";
            var name = (CurrentProcessName ?? "B2B")
                + "-工艺分析-"
                + NormalizeVariantCode(SelectedAnalysisVariantCode)
                + "-"
                + start
                + "-"
                + end
                + extension;

            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');

            return name;
        }

        private static string NormalizeExportFilePath(string fileName, string extension)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return fileName;

            var ext = Path.GetExtension(fileName);
            return string.Equals(ext, extension, StringComparison.OrdinalIgnoreCase)
                ? fileName
                : Path.ChangeExtension(fileName, extension);
        }

        private string BuildProcessAnalysisDataJson(
            ProcessParameterRecommendationReport report,
            IReadOnlyList<DateTime> queryDates,
            string variantCode)
        {
            var dates = (queryDates ?? Array.Empty<DateTime>())
                .Select(x => x.Date)
                .Distinct()
                .OrderBy(x => x)
                .ToList();
            var startText = dates.Count == 0 ? string.Empty : dates.First().ToString("yyyy-MM-dd");
            var endText = dates.Count == 0 ? string.Empty : dates.Last().ToString("yyyy-MM-dd");

            var data = new JObject
            {
                ["schema_version"] = "b2b_process_v1",
                ["process"] = CurrentProcessName,
                ["task"] = DefaultProcessAnalysisTask,
                ["analysis_scope_note"] = "输入数据已由本地系统筛选为单一数据范围，Workflow 不再比较 LG/SM。",
                ["data_scope"] = new JObject
                {
                    ["variant"] = NormalizeVariantCode(variantCode),
                    ["date_range"] = new JObject
                    {
                        ["start"] = startText,
                        ["end"] = endText,
                        ["label"] = DateRangeText
                    },
                    ["source"] = "local_preprocessed"
                },
                ["data_quality"] = new JObject
                {
                    ["status_text"] = NormalizeProcessMetricStatusText(report?.StatusText),
                    ["date_count"] = dates.Count,
                    ["process_metric_stat_count"] = report?.Items.Count ?? 0,
                    ["fixed_reference_data_count"] = report?.FixedItems.Count ?? 0
                },
                ["local_summary"] = new JObject
                {
                    ["data_source_status"] = DataSourceStatusText,
                    ["rule_status"] = RuleStatusText
                },
                ["process_metric_statistics"] = BuildProcessMetricStatisticsJson(report),
                ["fixed_reference_data"] = BuildFixedReferenceDataJson(report)
            };

            return data.ToString(Formatting.None);
        }

        private static JArray BuildProcessMetricStatisticsJson(ProcessParameterRecommendationReport report)
        {
            var array = new JArray();
            foreach (var item in report?.Items ?? new List<ProcessParameterRecommendationItem>())
            {
                array.Add(new JObject
                {
                    ["category"] = item.Category ?? string.Empty,
                    ["metric"] = item.ParameterName ?? string.Empty,
                    ["source"] = item.Source ?? string.Empty,
                    ["sample_count"] = item.SampleCount,
                    ["median"] = item.MedianText ?? string.Empty,
                    ["observed_range_p10_p90"] = item.SuggestedRange ?? string.Empty,
                    ["basis"] = NormalizeProcessMetricBasisText(item.Reason)
                });
            }

            return array;
        }

        private static JArray BuildFixedReferenceDataJson(ProcessParameterRecommendationReport report)
        {
            var array = new JArray();
            foreach (var item in report?.FixedItems ?? new List<ProcessFixedParameterPromptItem>())
            {
                array.Add(new JObject
                {
                    ["name"] = item.Name ?? string.Empty,
                    ["type"] = item.Type ?? string.Empty,
                    ["summary"] = item.Summary ?? string.Empty,
                    ["path"] = item.Path ?? string.Empty
                });
            }

            return array;
        }

        private static string NormalizeProcessMetricStatusText(string text)
        {
            return (text ?? string.Empty)
                .Replace("参数推荐", "过程指标统计")
                .Replace("推荐参数", "过程指标统计");
        }

        private static string NormalizeProcessMetricBasisText(string text)
        {
            return (text ?? string.Empty)
                .Replace("P10-P90稳定区间", "P10-P90观测区间");
        }

        private IReadOnlyList<DateTime> GetQueryDates()
        {
            if (!StartDate.HasValue || !EndDate.HasValue)
                return new[] { DateTime.Today };

            var start = StartDate.Value.Date;
            var end = EndDate.Value.Date;
            if (start > end)
            {
                var temp = start;
                start = end;
                end = temp;
            }

            var dates = new List<DateTime>();
            for (var day = end; day >= start; day = day.AddDays(-1))
                dates.Add(day);

            return dates;
        }

        private void AddFactor(string factor, string standard, string heatText, string heatColor)
        {
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = factor,
                ControlStandard = standard,
                HeatText = heatText,
                HeatBrush = CreateBrush(heatColor)
            });
        }

        private void ApplySavedFactorStandards()
        {
            var saved = _factorStandardService.LoadStandards(_currentProcessCode);
            foreach (var item in KeyFactors)
            {
                if (saved.TryGetValue(item.Factor ?? string.Empty, out var standard))
                    item.ControlStandard = standard;
            }
        }

        private void CommitKeyFactorsEdit()
        {
            if (KeyFactorsDataGrid == null)
                return;

            KeyFactorsDataGrid.CommitEdit(DataGridEditingUnit.Cell, true);
            KeyFactorsDataGrid.CommitEdit(DataGridEditingUnit.Row, true);
        }

        private static string NormalizeVariantCode(string value)
        {
            var text = (value ?? string.Empty).Trim().ToUpperInvariant();
            return text.IndexOf("SM", StringComparison.OrdinalIgnoreCase) >= 0 ? "SM" : "LG";
        }

        private static Brush CreateBrush(string color)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        }

        private void NormalizeDateRange(bool startChanged)
        {
            if (_normalizingDateRange)
                return;

            _normalizingDateRange = true;
            try
            {
                if (StartDate.HasValue && EndDate.HasValue && StartDate.Value.Date > EndDate.Value.Date)
                {
                    if (startChanged)
                    {
                        _endDate = StartDate.Value.Date;
                        OnPropertyChanged(nameof(EndDate));
                    }
                    else
                    {
                        _startDate = EndDate.Value.Date;
                        OnPropertyChanged(nameof(StartDate));
                    }
                }

                UpdateDateRangeText();
            }
            finally
            {
                _normalizingDateRange = false;
            }
        }

        private void SetDateRange(DateTime start, DateTime end)
        {
            _normalizingDateRange = true;
            try
            {
                _startDate = start.Date;
                _endDate = end.Date;
                OnPropertyChanged(nameof(StartDate));
                OnPropertyChanged(nameof(EndDate));
                UpdateDateRangeText();
            }
            finally
            {
                _normalizingDateRange = false;
            }
        }

        private void UpdateDateRangeText()
        {
            if (!StartDate.HasValue || !EndDate.HasValue)
            {
                DateRangeText = "请选择日期范围";
                DateRangeSpanText = "未完成";
                return;
            }

            var start = StartDate.Value.Date;
            var end = EndDate.Value.Date;
            DateRangeText = start == end
                ? start.ToString("yyyy-MM-dd")
                : $"{start:yyyy-MM-dd} 至 {end:yyyy-MM-dd}";
            DateRangeSpanText = "共 " + Math.Max(1, (end - start).Days + 1) + " 天";
        }

        private void DateRangeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            if (DateRangePopup == null)
                return;

            if (DateRangePopup.IsOpen)
            {
                CloseDateRangePopupWithAnimation();
                return;
            }

            DateRangePopup.IsOpen = true;
        }

        private void DateRangePopup_Opened(object sender, EventArgs e)
        {
            if (DateRangePopupPanel == null || DateRangePopupTransform == null)
                return;

            DateRangePopupPanel.BeginAnimation(UIElement.OpacityProperty, null);
            DateRangePopupTransform.BeginAnimation(TranslateTransform.YProperty, null);
            DateRangePopupPanel.Opacity = 0;
            DateRangePopupTransform.Y = -8;

            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var slide = new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            DateRangePopupPanel.BeginAnimation(UIElement.OpacityProperty, fade);
            DateRangePopupTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        private void CloseDateRangePopup_Click(object sender, RoutedEventArgs e)
        {
            CloseDateRangePopupWithAnimation();
        }

        private void CloseDateRangePopupWithAnimation()
        {
            if (DateRangePopup == null || !DateRangePopup.IsOpen)
                return;

            if (DateRangePopupPanel == null || DateRangePopupTransform == null)
            {
                DateRangePopup.IsOpen = false;
                return;
            }

            var fade = new DoubleAnimation(DateRangePopupPanel.Opacity, 0, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            var slide = new DoubleAnimation(DateRangePopupTransform.Y, -8, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };

            slide.Completed += (_, __) =>
            {
                if (DateRangePopup != null)
                    DateRangePopup.IsOpen = false;
            };

            DateRangePopupPanel.BeginAnimation(UIElement.OpacityProperty, fade);
            DateRangePopupTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        private void DateRangeToday_Click(object sender, RoutedEventArgs e)
        {
            SetDateRange(DateTime.Today, DateTime.Today);
            CloseDateRangePopupWithAnimation();
        }

        private void DateRangeLast7Days_Click(object sender, RoutedEventArgs e)
        {
            SetDateRange(DateTime.Today.AddDays(-6), DateTime.Today);
            CloseDateRangePopupWithAnimation();
        }

        private void DateRangeThisMonth_Click(object sender, RoutedEventArgs e)
        {
            var today = DateTime.Today;
            SetDateRange(new DateTime(today.Year, today.Month, 1), today);
            CloseDateRangePopupWithAnimation();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public sealed class ProcessDefinition
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool IsAvailable { get; set; }
    }

    public sealed class ProcessFactorItem
    {
        public string Factor { get; set; } = string.Empty;
        public string ControlStandard { get; set; } = string.Empty;
        public string HeatText { get; set; } = string.Empty;
        public Brush HeatBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessAnalysisVariantOption
    {
        public ProcessAnalysisVariantOption(string code, string name)
        {
            Code = code ?? string.Empty;
            Name = name ?? string.Empty;
        }

        public string Code { get; }
        public string Name { get; }
    }

}
