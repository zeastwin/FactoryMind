using EW_Assistant.Services;
using EW_Assistant.Services.Processes;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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

        public string CurrentAnalysisModeName
        {
            get => _currentAnalysisModeName;
            private set
            {
                if (_currentAnalysisModeName == value)
                    return;

                _currentAnalysisModeName = value ?? string.Empty;
                OnPropertyChanged(nameof(CurrentAnalysisModeName));
            }
        }
        private string _currentAnalysisModeName = "未选择";

        public string CurrentAnalysisRangeName
        {
            get => _currentAnalysisRangeName;
            private set
            {
                if (_currentAnalysisRangeName == value)
                    return;

                _currentAnalysisRangeName = value ?? string.Empty;
                OnPropertyChanged(nameof(CurrentAnalysisRangeName));
            }
        }
        private string _currentAnalysisRangeName = "参数待配置";

        public bool HasSelectedAnalysisTask =>
            !string.IsNullOrWhiteSpace(_currentProcessCode);

        public bool ShowProcessOverviewPanel =>
            !HasSelectedAnalysisTask || !IsCurrentProcessB2B;

        public bool ShowB2BWorkspaceAsPrimary =>
            HasSelectedAnalysisTask && IsCurrentProcessB2B;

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

        public bool IsAiConclusionExpanded
        {
            get => _isAiConclusionExpanded;
            private set
            {
                if (_isAiConclusionExpanded == value)
                    return;

                _isAiConclusionExpanded = value;
                OnPropertyChanged(nameof(IsAiConclusionExpanded));
                OnPropertyChanged(nameof(AiConclusionToggleButtonText));
            }
        }
        private bool _isAiConclusionExpanded;

        public string AiConclusionToggleButtonText =>
            IsAiConclusionExpanded ? "收起AI原文" : "查看AI原文";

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

        public bool CanGenerateProcessAnalysis =>
            !IsGeneratingProcessAnalysis
            && string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase)
            && _currentAnalysisMode == ProcessAnalysisMode.SingleMachine
            && _hasConfirmedAnalysisData;

        public string GenerateProcessAnalysisButtonText =>
            IsGeneratingProcessAnalysis
                ? "生成中..."
                : _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison
                    ? "多机对比待接入"
                    : string.IsNullOrWhiteSpace(_currentProcessCode)
                        ? "先选择任务"
                        : !_hasConfirmedAnalysisData
                            ? "先确认配置"
                            : "生成AI分析";

        public ObservableCollection<ProcessDashboardJumpItem> B2BJumpChartItems { get; } =
            new ObservableCollection<ProcessDashboardJumpItem>();

        public ObservableCollection<ProcessDashboardMetricItem> B2BMetricChartItems { get; } =
            new ObservableCollection<ProcessDashboardMetricItem>();

        public ObservableCollection<ProcessDashboardInsightItem> B2BReportInsights { get; } =
            new ObservableCollection<ProcessDashboardInsightItem>();

        public bool HasB2BReportDashboard
        {
            get => _hasB2BReportDashboard;
            private set => SetProperty(ref _hasB2BReportDashboard, value, nameof(HasB2BReportDashboard));
        }
        private bool _hasB2BReportDashboard;

        public string B2BReportScopeText
        {
            get => _b2BReportScopeText;
            private set => SetProperty(ref _b2BReportScopeText, value ?? string.Empty, nameof(B2BReportScopeText));
        }
        private string _b2BReportScopeText = "生成后展示 B2B 图表汇报";

        public string B2BReportGeneratedAtText
        {
            get => _b2BReportGeneratedAtText;
            private set => SetProperty(ref _b2BReportGeneratedAtText, value ?? string.Empty, nameof(B2BReportGeneratedAtText));
        }
        private string _b2BReportGeneratedAtText = string.Empty;

        public string B2BOutboundRecordText
        {
            get => _b2BOutboundRecordText;
            private set => SetProperty(ref _b2BOutboundRecordText, value ?? string.Empty, nameof(B2BOutboundRecordText));
        }
        private string _b2BOutboundRecordText = "--";

        public string B2BPressureCurveText
        {
            get => _b2BPressureCurveText;
            private set => SetProperty(ref _b2BPressureCurveText, value ?? string.Empty, nameof(B2BPressureCurveText));
        }
        private string _b2BPressureCurveText = "--";

        public string B2BUniqueSnText
        {
            get => _b2BUniqueSnText;
            private set => SetProperty(ref _b2BUniqueSnText, value ?? string.Empty, nameof(B2BUniqueSnText));
        }
        private string _b2BUniqueSnText = "--";

        public string B2BActiveDateText
        {
            get => _b2BActiveDateText;
            private set => SetProperty(ref _b2BActiveDateText, value ?? string.Empty, nameof(B2BActiveDateText));
        }
        private string _b2BActiveDateText = "--";

        public string B2BMetricCountText
        {
            get => _b2BMetricCountText;
            private set => SetProperty(ref _b2BMetricCountText, value ?? string.Empty, nameof(B2BMetricCountText));
        }
        private string _b2BMetricCountText = "--";

        private ProcessSnDataWindow _snDataWindow;
        private FixedProcessParameterWindow _fixedParameterWindow;
        private ProcessMetricStatisticsWindow _metricStatisticsWindow;
        private readonly ProcessDataSourceConfigService _processConfigService = new ProcessDataSourceConfigService();
        private readonly ProcessFactorStandardService _factorStandardService = new ProcessFactorStandardService();
        private readonly ProcessAnalysisPayloadService _processAnalysisPayloadService = new ProcessAnalysisPayloadService();
        private readonly ProcessAnalysisWorkflowClient _processAnalysisWorkflowClient = new ProcessAnalysisWorkflowClient();
        private readonly ProcessAnalysisExportService _processAnalysisExportService = new ProcessAnalysisExportService();
        private ProcessDataSourceConfig _currentDataConfig;
        private string _currentProcessCode = string.Empty;
        private ProcessDefinition _currentProcessDefinition;
        private ProcessAnalysisMode _currentAnalysisMode = ProcessAnalysisMode.None;
        private ProcessAnalysisRangeMode _currentRangeMode = ProcessAnalysisRangeMode.DateRange;
        private bool _hasConfirmedAnalysisData;

        private bool IsCurrentProcessB2B =>
            string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase);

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
            InitializeEmptyAnalysisTask();
        }

        private void SelectAnalysisTaskButton_Click(object sender, RoutedEventArgs e)
        {
            var window = new ProcessAnalysisTaskSetupWindow(
                ProcessOptions,
                _currentProcessDefinition,
                _currentAnalysisMode)
            {
                Owner = Window.GetWindow(this)
            };

            if (window.ShowDialog() == true)
            {
                ApplyAnalysisTask(window.SelectedProcess, window.SelectedMode);
                OpenAnalysisDataConfirmWindow();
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
                Code = "DISPENSE",
                Name = "点胶工艺",
                Status = "待接入",
                Description = "预留点胶压力、胶量、轨迹和固化数据分析入口",
                IsAvailable = false
            });
            ProcessOptions.Add(new ProcessDefinition
            {
                Code = "VISION",
                Name = "视觉检测工艺",
                Status = "待接入",
                Description = "预留视觉尺寸、缺陷、复检和图片数据分析入口",
                IsAvailable = false
            });
            ProcessOptions.Add(new ProcessDefinition
            {
                Code = "FUTURE-1",
                Name = "其他工艺",
                Status = "未启用",
                Description = "后续按现场数据结构扩展",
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

        private void InitializeEmptyAnalysisTask()
        {
            _currentProcessDefinition = null;
            _currentProcessCode = string.Empty;
            _currentAnalysisMode = ProcessAnalysisMode.None;
            _currentRangeMode = ProcessAnalysisRangeMode.DateRange;
            _hasConfirmedAnalysisData = false;
            CurrentProcessName = "请选择工艺";
            CurrentProcessStatus = "待选择任务";
            CurrentAnalysisModeName = "未选择";
            CurrentAnalysisRangeName = "参数待配置";
            DataSourceStatusText = "待选择";
            RuleStatusText = "待选择";
            ProcessAnalysisStatusText = "等待选择分析任务。";
            KeyFactors.Clear();
            LoadEmptyAnalysisFramework();
            RefreshAnalysisTaskBindings();
        }

        private void ApplyAnalysisTask(ProcessDefinition process, ProcessAnalysisMode mode)
        {
            if (process == null)
                return;

            _currentProcessDefinition = process;
            _currentAnalysisMode = mode == ProcessAnalysisMode.MultiMachineComparison
                ? ProcessAnalysisMode.MultiMachineComparison
                : ProcessAnalysisMode.SingleMachine;
            _hasConfirmedAnalysisData = false;
            CurrentAnalysisModeName = FormatAnalysisMode(_currentAnalysisMode);
            CurrentAnalysisRangeName = FormatPendingAnalysisScopeName(process);
            ApplyProcess(process);
            RefreshAnalysisTaskBindings();

            if (_currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison)
            {
                ProcessAnalysisStatusText = "多机台对比待接入。";
                ClearB2BReportDashboard();
            }
            else
            {
                ProcessAnalysisStatusText = "B2B 参数待确认。";
            }
        }

        private void RefreshAnalysisTaskBindings()
        {
            OnPropertyChanged(nameof(HasSelectedAnalysisTask));
            OnPropertyChanged(nameof(ShowProcessOverviewPanel));
            OnPropertyChanged(nameof(ShowB2BWorkspaceAsPrimary));
            OnPropertyChanged(nameof(CanGenerateProcessAnalysis));
            OnPropertyChanged(nameof(GenerateProcessAnalysisButtonText));
        }

        private static string FormatAnalysisMode(ProcessAnalysisMode mode)
        {
            if (mode == ProcessAnalysisMode.MultiMachineComparison)
                return "多机台对比";

            if (mode == ProcessAnalysisMode.SingleMachine)
                return "单机分析";

            return "未选择";
        }

        private static string FormatAnalysisRange(ProcessAnalysisRangeMode mode)
        {
            return mode == ProcessAnalysisRangeMode.FullRange ? "全量分析" : "按日期范围";
        }

        private static string FormatPendingAnalysisScopeName(ProcessDefinition process)
        {
            if (process == null)
                return "参数待配置";

            if (string.Equals(process.Code, "B2B", StringComparison.OrdinalIgnoreCase))
                return "B2B参数待确认";

            return "参数待配置";
        }

        private string FormatConfirmedAnalysisScopeName()
        {
            if (_currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison)
                return "路径已确认";

            if (string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase))
                return NormalizeVariantCode(SelectedAnalysisVariantCode) + " / " + FormatAnalysisRange(_currentRangeMode);

            return "参数已确认";
        }

        private void ApplyProcess(ProcessDefinition process)
        {
            if (process == null)
                return;

            CurrentProcessName = process.Name;
            CurrentProcessStatus = process.Status;
            _currentProcessCode = process.Code ?? string.Empty;
            _currentProcessDefinition = process;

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
            ClearB2BReportDashboard();
        }

        private void LoadB2BAiConclusion()
        {
            AiConclusionSummary = InitialAiConclusionText;
            ClearB2BReportDashboard();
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

        private void OpenAnalysisDataConfirmWindow()
        {
            if (_currentProcessDefinition == null || string.IsNullOrWhiteSpace(_currentProcessCode))
                return;

            var window = new ProcessAnalysisDataConfirmWindow(
                _currentProcessDefinition,
                _currentAnalysisMode,
                SelectedAnalysisVariantCode,
                _currentRangeMode,
                StartDate,
                EndDate)
            {
                Owner = Window.GetWindow(this)
            };

            if (window.ShowDialog() != true)
                return;

            LoadCurrentProcessDataConfig();
            SelectedAnalysisVariantCode = window.SelectedVariantCode;
            _currentRangeMode = window.SelectedRangeMode;
            if (_currentRangeMode == ProcessAnalysisRangeMode.DateRange
                && window.SelectedStartDate.HasValue
                && window.SelectedEndDate.HasValue)
            {
                SetDateRange(window.SelectedStartDate.Value, window.SelectedEndDate.Value);
            }
            else
            {
                UpdateDateRangeText();
            }

            _hasConfirmedAnalysisData = true;
            CurrentAnalysisRangeName = FormatConfirmedAnalysisScopeName();
            RefreshAnalysisTaskBindings();

            var message = _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison
                ? "多机台对比路径已确认，真实对比分析待接入。"
                : "单机分析数据路径已确认：" + CurrentAnalysisRangeName + "。";
            ProcessAnalysisStatusText = message;
            MainWindow.PostProgramInfo(message, "ok");
        }

        private void OpenSnDataWindowButton_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureB2BSingleMachineTask("查看 SN 工艺数据"))
                return;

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
                GetQueryDatesForCurrentRange(),
                SelectedAnalysisVariantCode)
            {
                Owner = Window.GetWindow(this),
                WindowState = WindowState.Maximized
            };
            _snDataWindow.Closed += (_, __) => _snDataWindow = null;
            _snDataWindow.Show();
        }

        private void OpenFixedProcessParameterWindowButton_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureB2BSingleMachineTask("查看固定工艺参数"))
                return;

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

        private void OpenMetricStatisticsWindowButton_Click(object sender, RoutedEventArgs e)
        {
            if (!EnsureB2BSingleMachineTask("查看过程指标统计"))
                return;

            if (_metricStatisticsWindow != null)
            {
                _metricStatisticsWindow.WindowState = WindowState.Maximized;
                _metricStatisticsWindow.Activate();
                return;
            }

            LoadCurrentProcessDataConfig();

            _metricStatisticsWindow = new ProcessMetricStatisticsWindow(
                _currentDataConfig,
                GetQueryDatesForCurrentRange(),
                SelectedAnalysisVariantCode)
            {
                Owner = Window.GetWindow(this),
                WindowState = WindowState.Maximized
            };
            _metricStatisticsWindow.Closed += (_, __) => _metricStatisticsWindow = null;
            _metricStatisticsWindow.Show();
        }

        private bool EnsureB2BSingleMachineTask(string actionName)
        {
            if (string.IsNullOrWhiteSpace(_currentProcessCode))
            {
                ProcessAnalysisStatusText = "请先选择分析任务，再" + actionName + "。";
                MainWindow.PostProgramInfo("请先选择分析任务。", "warn");
                return false;
            }

            if (_currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison)
            {
                ProcessAnalysisStatusText = actionName + "当前仅适用于 B2B 单机分析；多机台对比入口待接入。";
                MainWindow.PostProgramInfo("多机台对比暂未接入该入口。", "warn");
                return false;
            }

            if (!string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase))
            {
                ProcessAnalysisStatusText = actionName + "当前仅适用于已接入的 B2B 工艺。";
                MainWindow.PostProgramInfo("当前工艺暂未接入该入口。", "warn");
                return false;
            }

            if (!_hasConfirmedAnalysisData)
            {
                ProcessAnalysisStatusText = "B2B 参数待确认。";
                MainWindow.PostProgramInfo("请先确认 B2B 分析参数。", "warn");
                return false;
            }

            return true;
        }

        private void OpenCrossProcessAnalysisButton_Click(object sender, RoutedEventArgs e)
        {
            PostCrossProcessAnalysisPlaceholder("跨设备工艺分析");
        }

        private void ImportExternalProcessDataButton_Click(object sender, RoutedEventArgs e)
        {
            PostCrossProcessAnalysisPlaceholder("外部数据导入");
        }

        private void OpenProcessTemplateLibraryButton_Click(object sender, RoutedEventArgs e)
        {
            PostCrossProcessAnalysisPlaceholder("工艺模板管理");
        }

        private static void PostCrossProcessAnalysisPlaceholder(string entryName)
        {
            MainWindow.PostProgramInfo(entryName + "入口已预留，待外部设备数据结构确认后接入。", "info");
        }

        private void ToggleAiConclusionButton_Click(object sender, RoutedEventArgs e)
        {
            IsAiConclusionExpanded = !IsAiConclusionExpanded;
        }

        private void ClearB2BReportDashboard()
        {
            HasB2BReportDashboard = false;
            B2BReportScopeText = "生成后展示 B2B 图表汇报";
            B2BReportGeneratedAtText = string.Empty;
            B2BOutboundRecordText = "--";
            B2BPressureCurveText = "--";
            B2BUniqueSnText = "--";
            B2BActiveDateText = "--";
            B2BMetricCountText = "--";
            B2BJumpChartItems.Clear();
            B2BMetricChartItems.Clear();
            B2BReportInsights.Clear();
        }

        private void ApplyB2BReportDashboard(ProcessAnalysisPayload payload, string variantCode)
        {
            var data = ResolveProcessData(payload);
            if (payload == null || data == null)
            {
                ClearB2BReportDashboard();
                return;
            }

            var sample = data["data_overview"]?["sample_situation"] as JObject;
            var range = data["data_overview"]?["data_range"] as JObject;
            var pressure = data["pressure_curve_statistics"] as JObject;
            var jumpCounts = pressure?["jump_type_counts"] as JObject;

            var uniqueSn = GetInt(sample?["aligned_unique_sn"]);
            var activeDates = GetInt(range?["active_date_count"]);
            var requestedDates = GetInt(range?["requested_date_count"]);

            B2BReportScopeText = (CurrentProcessName ?? "B2B")
                + " "
                + NormalizeVariantCode(variantCode)
                + " · "
                + GetEffectiveRangeText();
            B2BReportGeneratedAtText = "生成时间 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            B2BOutboundRecordText = FormatCount(payload.OutboundRecordCount);
            B2BPressureCurveText = FormatCount(payload.PressureCurveFileCount);
            B2BUniqueSnText = FormatCount(uniqueSn);
            B2BActiveDateText = FormatDateCoverage(activeDates, requestedDates);
            B2BMetricCountText = FormatCount(payload.ProcessMetricStatCount);

            var normalJump = GetObjectCount(jumpCounts, "正常跳变");
            var abnormalJump = GetObjectCount(jumpCounts, "异常跳变");
            var missingJump = GetObjectCount(jumpCounts, "未出现有效跳变");
            var totalJump = SumObjectCounts(jumpCounts);
            if (totalJump <= 0)
                totalJump = payload.PressureCurveFileCount;

            B2BJumpChartItems.Clear();
            AddJumpDashboardItem("正常跳变", normalJump, totalJump, "#10B981");
            AddJumpDashboardItem("异常跳变", abnormalJump, totalJump, "#F59E0B");
            AddJumpDashboardItem("未出现有效跳变", missingJump, totalJump, "#DC2626");

            BuildMetricDashboardItems(data["process_metric_statistics"] as JArray);
            BuildB2BReportInsights(payload, activeDates, requestedDates, normalJump, abnormalJump, missingJump, totalJump);
            HasB2BReportDashboard = true;
        }

        private static JObject ResolveProcessData(ProcessAnalysisPayload payload)
        {
            if (payload?.ProcessData != null)
                return payload.ProcessData;

            if (string.IsNullOrWhiteSpace(payload?.ProcessDataJson))
                return null;

            try
            {
                return JObject.Parse(payload.ProcessDataJson);
            }
            catch
            {
                return null;
            }
        }

        private void AddJumpDashboardItem(string name, int count, int total, string color)
        {
            var percent = total <= 0 ? 0 : Math.Round(count * 100.0 / total, 1);
            B2BJumpChartItems.Add(new ProcessDashboardJumpItem
            {
                Name = name,
                CountText = FormatCount(count),
                PercentText = FormatPercent(percent),
                PercentValue = percent,
                BarBrush = CreateBrush(color)
            });
        }

        private void BuildMetricDashboardItems(JArray metrics)
        {
            B2BMetricChartItems.Clear();
            var selected = SelectMetricDashboardItems(metrics).ToList();
            var maxWidth = selected
                .Select(GetMetricObservedRangeWidth)
                .DefaultIfEmpty(0)
                .Max();

            foreach (var item in selected)
            {
                var category = TokenText(item["category"]);
                var width = GetMetricObservedRangeWidth(item);
                var score = maxWidth <= 0 ? 35 : Math.Max(12, Math.Min(100, width * 100 / maxWidth));
                B2BMetricChartItems.Add(new ProcessDashboardMetricItem
                {
                    Category = category,
                    Metric = ShortMetricName(TokenText(item["metric"])),
                    RangeText = FormatRange(item["observed_range_p10_p90"]),
                    MedianText = "中位 " + TokenText(item["median"]),
                    PercentValue = Math.Round(score, 1),
                    BarBrush = ResolveMetricBrush(category)
                });
            }

            if (B2BMetricChartItems.Count == 0)
            {
                B2BMetricChartItems.Add(new ProcessDashboardMetricItem
                {
                    Category = "过程指标",
                    Metric = "生成后展示关键指标波动",
                    RangeText = "暂无可展示统计",
                    MedianText = string.Empty,
                    PercentValue = 18,
                    BarBrush = CreateBrush("#94A3B8")
                });
            }
        }

        private static IEnumerable<JObject> SelectMetricDashboardItems(JArray metrics)
        {
            var list = (metrics ?? new JArray())
                .OfType<JObject>()
                .ToList();
            var selected = new List<JObject>();

            AddBestMetricByCategory(selected, list, "组装压力");
            AddBestMetricByCategory(selected, list, "组装高度");
            AddBestMetricByCategory(selected, list, "组装对位补偿");

            foreach (var item in list
                .OrderByDescending(GetMetricObservedRangeWidth)
                .Where(x => !selected.Any(y => string.Equals(TokenText(y["metric"]), TokenText(x["metric"]), StringComparison.OrdinalIgnoreCase)))
                .Take(4 - selected.Count))
            {
                selected.Add(item);
            }

            return selected.Take(4);
        }

        private static void AddBestMetricByCategory(ICollection<JObject> selected, IEnumerable<JObject> list, string category)
        {
            var item = (list ?? Enumerable.Empty<JObject>())
                .Where(x => string.Equals(TokenText(x["category"]), category, StringComparison.Ordinal))
                .OrderByDescending(GetMetricObservedRangeWidth)
                .FirstOrDefault();
            if (item != null)
                selected.Add(item);
        }

        private void BuildB2BReportInsights(
            ProcessAnalysisPayload payload,
            int activeDates,
            int requestedDates,
            int normalJump,
            int abnormalJump,
            int missingJump,
            int totalJump)
        {
            B2BReportInsights.Clear();

            B2BReportInsights.Add(new ProcessDashboardInsightItem
            {
                Title = "样本覆盖",
                Detail = payload.OutboundRecordCount <= 0
                    ? "当前日期范围未形成可汇报样本，先补齐出站数据与压力曲线。"
                    : "已对齐 " + FormatCount(payload.OutboundRecordCount) + " 条出站记录、"
                        + FormatCount(payload.PressureCurveFileCount) + " 条压力曲线，覆盖 "
                        + FormatDateCoverage(activeDates, requestedDates) + "。",
                AccentBrush = CreateBrush("#2563EB")
            });

            var concernCount = abnormalJump + missingJump;
            B2BReportInsights.Add(new ProcessDashboardInsightItem
            {
                Title = concernCount > 0 ? "曲线关注" : "曲线稳定",
                Detail = concernCount > 0
                    ? "异常跳变/未出现有效跳变共 " + FormatCount(concernCount) + " 条，占 "
                        + FormatPercent(totalJump <= 0 ? 0 : concernCount * 100.0 / totalJump) + "，建议优先看日期与工位分布。"
                    : "当前样本未识别到异常跳变和未出现有效跳变，压力曲线状态整体可作为稳定基准。",
                AccentBrush = CreateBrush(concernCount > 0 ? "#DC2626" : "#10B981")
            });

            var topMetric = B2BMetricChartItems
                .Where(x => !string.Equals(x.Category, "过程指标", StringComparison.Ordinal))
                .OrderByDescending(x => x.PercentValue)
                .FirstOrDefault();
            B2BReportInsights.Add(new ProcessDashboardInsightItem
            {
                Title = "指标抓手",
                Detail = topMetric == null
                    ? "过程指标统计待生成。"
                    : "优先关注 " + topMetric.Metric + "，P10-P90 观测区间为 " + topMetric.RangeText + "，适合展开做批次/工位对比。",
                AccentBrush = CreateBrush("#F59E0B")
            });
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

            if (string.IsNullOrWhiteSpace(_currentProcessCode))
            {
                ProcessAnalysisStatusText = "未选择分析任务。";
                return;
            }

            if (_currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison)
            {
                ProcessAnalysisStatusText = "多机台对比已预留配置入口，真实对比分析待后续数据结构接入。";
                return;
            }

            if (!string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase))
            {
                ProcessAnalysisStatusText = "当前工艺暂未接入 AI 分析 Workflow。";
                return;
            }

            if (!_hasConfirmedAnalysisData)
            {
                ProcessAnalysisStatusText = "B2B 参数待确认。";
                return;
            }

            LoadCurrentProcessDataConfig();
            if (_currentDataConfig == null || !_currentDataConfig.HasQueryPath)
            {
                ProcessAnalysisStatusText = "请先配置 B2B 的 LG 或 SM 数据根目录、出站数据路径与压力曲线路径。";
                return;
            }

            if (string.IsNullOrWhiteSpace(GetSelectedVariantRootPath()))
            {
                ProcessAnalysisStatusText = "请先在配置页面填写 " + NormalizeVariantCode(SelectedAnalysisVariantCode) + " 日期结构根目录。";
                return;
            }

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
            {
                ProcessAnalysisStatusText = "请先在设置页填写 API URL 与 ProcessAnalysis Key。";
                return;
            }

            var dates = GetQueryDatesForCurrentRange();
            var variantCode = SelectedAnalysisVariantCode;
            IsGeneratingProcessAnalysis = true;
            ProcessAnalysisStatusText = "正在读取 " + CurrentAnalysisRangeName + " 数据并构建 Dify 输入...";

            try
            {
                var payload = await Task.Run(() =>
                    _processAnalysisPayloadService.BuildPayload(
                        _currentDataConfig,
                        dates,
                        variantCode,
                        CurrentProcessName,
                        GetEffectiveRangeText()));

                ProcessAnalysisStatusText = "正在调用 B2B 工艺分析 Workflow...";
                var markdown = await _processAnalysisWorkflowClient.GenerateMarkdownAsync(
                    payload.ProcessTask,
                    payload.ProcessDataJson,
                    CancellationToken.None);

                AiConclusionSummary = string.IsNullOrWhiteSpace(markdown)
                    ? "Workflow 已返回，但未解析到 Markdown 文本。"
                    : markdown.Trim();
                ApplyB2BReportDashboard(payload, variantCode);
                IsAiConclusionExpanded = false;
                ProcessAnalysisStatusText = "AI 分析已生成：出站 "
                    + payload.OutboundRecordCount
                    + " 条，曲线 "
                    + payload.PressureCurveFileCount
                    + " 条，"
                    + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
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
                        GetEffectiveRangeText());
                }
                else
                {
                    _processAnalysisExportService.ExportText(
                        AiConclusionSummary,
                        targetPath,
                        CurrentProcessName,
                        SelectedAnalysisVariantCode,
                        GetEffectiveRangeText());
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
            var range = _currentRangeMode == ProcessAnalysisRangeMode.FullRange
                ? "full"
                : (StartDate.HasValue ? StartDate.Value.ToString("yyyyMMdd") : "start")
                    + "-"
                    + (EndDate.HasValue ? EndDate.Value.ToString("yyyyMMdd") : "end");
            var name = (CurrentProcessName ?? "B2B")
                + "-工艺分析-"
                + NormalizeVariantCode(SelectedAnalysisVariantCode)
                + "-"
                + range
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

        private IReadOnlyList<DateTime> GetQueryDatesForCurrentRange()
        {
            if (_currentRangeMode != ProcessAnalysisRangeMode.FullRange)
                return GetQueryDates();

            var dates = DiscoverFullRangeDates();
            return dates.Count > 0 ? dates : GetQueryDates();
        }

        private IReadOnlyList<DateTime> DiscoverFullRangeDates()
        {
            if (_currentDataConfig == null)
                return Array.Empty<DateTime>();

            var rootPath = GetSelectedVariantRootPath();
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
                return Array.Empty<DateTime>();

            var dates = new SortedSet<DateTime>();
            try
            {
                foreach (var directory in Directory.EnumerateDirectories(rootPath, "*", SearchOption.TopDirectoryOnly))
                {
                    DateTime date;
                    if (TryParseDateFromText(Path.GetFileName(directory), out date))
                        dates.Add(date.Date);
                }
            }
            catch
            {
                return Array.Empty<DateTime>();
            }

            return dates.Reverse().ToList();
        }

        private static bool TryParseDateFromText(string text, out DateTime date)
        {
            date = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            foreach (var format in new[] { "yyyy-MM-dd", "yyyyMMdd", "yyyy_MM_dd", "yyyy.MM.dd" })
            {
                if (DateTime.TryParseExact(text.Trim(), format, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                    return true;
            }

            var match = Regex.Match(text, @"(?<y>20\d{2})[-_.]?(?<m>\d{2})[-_.]?(?<d>\d{2})");
            if (!match.Success)
                return false;

            return DateTime.TryParseExact(
                match.Groups["y"].Value + match.Groups["m"].Value + match.Groups["d"].Value,
                "yyyyMMdd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date);
        }

        private string GetEffectiveRangeText()
        {
            return _currentRangeMode == ProcessAnalysisRangeMode.FullRange
                ? "全量分析"
                : DateRangeText;
        }

        private string GetSelectedVariantRootPath()
        {
            if (_currentDataConfig == null)
                return string.Empty;

            return string.Equals(SelectedAnalysisVariantCode, "SM", StringComparison.OrdinalIgnoreCase)
                ? _currentDataConfig.SmDataRootPath
                : _currentDataConfig.LgDataRootPath;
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

        private static Brush ResolveMetricBrush(string category)
        {
            if (string.Equals(category, "组装压力", StringComparison.Ordinal))
                return CreateBrush("#2563EB");

            if (string.Equals(category, "组装高度", StringComparison.Ordinal))
                return CreateBrush("#0F766E");

            if (string.Equals(category, "组装对位补偿", StringComparison.Ordinal))
                return CreateBrush("#F59E0B");

            return CreateBrush("#64748B");
        }

        private static int GetObjectCount(JObject obj, string propertyName)
        {
            if (obj == null || string.IsNullOrWhiteSpace(propertyName))
                return 0;

            var property = obj.Properties()
                .FirstOrDefault(x => string.Equals(x.Name, propertyName, StringComparison.OrdinalIgnoreCase));
            return GetInt(property?.Value);
        }

        private static int SumObjectCounts(JObject obj)
        {
            if (obj == null)
                return 0;

            var sum = 0;
            foreach (var property in obj.Properties())
                sum += Math.Max(0, GetInt(property.Value));

            return sum;
        }

        private static int GetInt(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return 0;

            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
                return Convert.ToInt32(Math.Round(token.Value<double>()));

            int value;
            return int.TryParse(TokenText(token), NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                ? value
                : 0;
        }

        private static double GetMetricObservedRangeWidth(JObject item)
        {
            var range = item?["observed_range_p10_p90"] as JArray;
            if (range == null || range.Count < 2)
                return 0;

            return Math.Abs(GetDouble(range[1]) - GetDouble(range[0]));
        }

        private static double GetDouble(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return 0;

            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
                return token.Value<double>();

            double value;
            return double.TryParse(TokenText(token), NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                ? value
                : 0;
        }

        private static string FormatCount(int value)
        {
            return Math.Max(0, value).ToString("N0", CultureInfo.InvariantCulture);
        }

        private static string FormatDateCoverage(int activeDates, int requestedDates)
        {
            if (requestedDates <= 0)
                return FormatCount(activeDates) + " 天";

            return FormatCount(activeDates) + " / " + FormatCount(requestedDates) + " 天";
        }

        private static string FormatPercent(double value)
        {
            return Math.Max(0, value).ToString("0.#", CultureInfo.InvariantCulture) + "%";
        }

        private static string FormatRange(JToken token)
        {
            var array = token as JArray;
            if (array == null || array.Count < 2)
                return "--";

            return TokenText(array[0]) + " ~ " + TokenText(array[1]);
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

        private static string ShortMetricName(string metric)
        {
            var text = (metric ?? string.Empty)
                .Replace("S2_", string.Empty)
                .Replace("B2B", string.Empty)
                .Trim('_', ' ', '-');
            if (string.IsNullOrWhiteSpace(text))
                return "过程指标";

            return text.Length <= 18 ? text : text.Substring(0, 18) + "...";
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
            if (_currentRangeMode == ProcessAnalysisRangeMode.FullRange)
            {
                DateRangeText = "全量分析";
                DateRangeSpanText = "全部数据";
                return;
            }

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

        private bool SetProperty<T>(ref T storage, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(storage, value))
                return false;

            storage = value;
            OnPropertyChanged(propertyName);
            return true;
        }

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

    public enum ProcessAnalysisMode
    {
        None = 0,
        SingleMachine = 1,
        MultiMachineComparison = 2
    }

    public enum ProcessAnalysisRangeMode
    {
        DateRange = 0,
        FullRange = 1
    }

    public sealed class ProcessDashboardJumpItem
    {
        public string Name { get; set; } = string.Empty;
        public string CountText { get; set; } = string.Empty;
        public string PercentText { get; set; } = string.Empty;
        public double PercentValue { get; set; }
        public Brush BarBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessDashboardMetricItem
    {
        public string Category { get; set; } = string.Empty;
        public string Metric { get; set; } = string.Empty;
        public string MedianText { get; set; } = string.Empty;
        public string RangeText { get; set; } = string.Empty;
        public double PercentValue { get; set; }
        public Brush BarBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessDashboardInsightItem
    {
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }

}
