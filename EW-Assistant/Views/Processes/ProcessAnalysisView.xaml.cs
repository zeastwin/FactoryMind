using EW_Assistant.Services;
using EW_Assistant.Services.Processes;
using EW_Assistant.Services.Reports;
using EW_Assistant.Views.Reports;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessAnalysisView : UserControl, INotifyPropertyChanged
    {
        private const string InitialAiConclusionText = "";
        private const int MinimumDashboardBuildMilliseconds = 2800;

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
                OnPropertyChanged(nameof(HasAiConclusion));
                if (!HasAiConclusion)
                    CloseAiConclusionOverlay(immediate: true);
            }
        }
        private string _aiConclusionSummary = string.Empty;

        public bool CanExportAiConclusion =>
            !string.IsNullOrWhiteSpace(AiConclusionSummary)
            && !string.Equals(AiConclusionSummary.Trim(), InitialAiConclusionText, StringComparison.Ordinal)
            && !string.Equals(AiConclusionSummary.Trim(), "待接入 AI Workflow 输出结论。", StringComparison.Ordinal);

        public bool HasAiConclusion => CanExportAiConclusion;

        public bool IsAiConclusionExpanded
        {
            get => _isAiConclusionExpanded;
            private set
            {
                if (SetProperty(ref _isAiConclusionExpanded, value, nameof(IsAiConclusionExpanded)))
                    OnPropertyChanged(nameof(AiConclusionButtonText));
            }
        }
        private bool _isAiConclusionExpanded;

        public string AiConclusionButtonText =>
            IsAiConclusionExpanded ? "收起AI报告" : "查看AI报告";

        public bool IsAiReportOverlayVisible
        {
            get => _isAiReportOverlayVisible;
            private set => SetProperty(ref _isAiReportOverlayVisible, value, nameof(IsAiReportOverlayVisible));
        }
        private bool _isAiReportOverlayVisible;
        private int _aiReportOverlayTransitionVersion;

        public bool IsAiReportReadyPulseActive
        {
            get => _isAiReportReadyPulseActive;
            private set => SetProperty(ref _isAiReportReadyPulseActive, value, nameof(IsAiReportReadyPulseActive));
        }
        private bool _isAiReportReadyPulseActive;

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
                OnPropertyChanged(nameof(ShowCornerAnalysisActivity));
                OnPropertyChanged(nameof(ShowCentralAnalysisActivity));
                OnPropertyChanged(nameof(AnalysisCornerActivityText));
                OnPropertyChanged(nameof(CanGenerateProcessAnalysis));
                OnPropertyChanged(nameof(GenerateProcessAnalysisButtonText));
            }
        }
        private bool _isGeneratingProcessAnalysis;

        public bool IsLoadingProcessData
        {
            get => _isLoadingProcessData;
            private set
            {
                if (_isLoadingProcessData == value)
                    return;

                _isLoadingProcessData = value;
                OnPropertyChanged(nameof(IsLoadingProcessData));
                OnPropertyChanged(nameof(ShowCornerAnalysisActivity));
                OnPropertyChanged(nameof(ShowCentralAnalysisActivity));
                OnPropertyChanged(nameof(AnalysisCornerActivityText));
                OnPropertyChanged(nameof(CanGenerateProcessAnalysis));
                OnPropertyChanged(nameof(GenerateProcessAnalysisButtonText));
            }
        }
        private bool _isLoadingProcessData;

        public bool ShowCornerAnalysisActivity =>
            IsGeneratingProcessAnalysis;

        public bool ShowCentralAnalysisActivity =>
            IsLoadingProcessData;

        public string AnalysisCornerActivityText =>
            IsGeneratingProcessAnalysis ? "AI 报告生成中" : string.Empty;

        public string ProcessModelingStageText
        {
            get => _processModelingStageText;
            private set => SetProperty(ref _processModelingStageText, value ?? string.Empty, nameof(ProcessModelingStageText));
        }
        private string _processModelingStageText = "正在读取本地样本、对齐 SN 并生成图表看板";

        public bool CanGenerateProcessAnalysis =>
            !IsLoadingProcessData
            && !IsGeneratingProcessAnalysis
            && string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase)
            && _currentAnalysisMode == ProcessAnalysisMode.SingleMachine
            && _hasConfirmedAnalysisData;

        public string GenerateProcessAnalysisButtonText =>
            IsLoadingProcessData
                ? "生成看板中..."
                : IsGeneratingProcessAnalysis
                    ? "生成报告中..."
                    : _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison
                        ? "多机对比待接入"
                        : string.IsNullOrWhiteSpace(_currentProcessCode)
                            ? "先选择任务"
                            : !_hasConfirmedAnalysisData
                                ? "先确认配置"
                                : HasB2BReportDashboard ? "重新分析" : "生成AI分析";

        public ObservableCollection<ProcessDashboardJumpItem> B2BJumpChartItems { get; } =
            new ObservableCollection<ProcessDashboardJumpItem>();

        public ObservableCollection<ProcessDashboardMetricItem> B2BMetricChartItems { get; } =
            new ObservableCollection<ProcessDashboardMetricItem>();

        public ObservableCollection<ProcessDashboardDateItem> B2BDateCoverageChartItems { get; } =
            new ObservableCollection<ProcessDashboardDateItem>();

        public ObservableCollection<ProcessDashboardInsightItem> B2BReportInsights { get; } =
            new ObservableCollection<ProcessDashboardInsightItem>();

        public ObservableCollection<ProcessFactorItem> B2BKeyFactorFocusItems { get; } =
            new ObservableCollection<ProcessFactorItem>();

        public bool HasB2BKeyFactorFocusItems =>
            B2BKeyFactorFocusItems.Count > 0;

        public ProcessDashboardModuleAiInsight B2BKeyFactorModuleAiInsight { get; } =
            new ProcessDashboardModuleAiInsight("关键影响因素");

        public ProcessDashboardModuleAiInsight B2BDateCoverageModuleAiInsight { get; } =
            new ProcessDashboardModuleAiInsight("日期覆盖趋势");

        public ProcessDashboardModuleAiInsight B2BJumpStructureModuleAiInsight { get; } =
            new ProcessDashboardModuleAiInsight("压力曲线跳变结构");

        public ProcessDashboardModuleAiInsight B2BMetricVolatilityModuleAiInsight { get; } =
            new ProcessDashboardModuleAiInsight("关键过程指标波动");

        public bool HasB2BReportDashboard
        {
            get => _hasB2BReportDashboard;
            private set
            {
                if (SetProperty(ref _hasB2BReportDashboard, value, nameof(HasB2BReportDashboard)))
                    OnPropertyChanged(nameof(GenerateProcessAnalysisButtonText));
            }
        }
        private bool _hasB2BReportDashboard;

        public string B2BReportScopeText
        {
            get => _b2BReportScopeText;
            private set => SetProperty(ref _b2BReportScopeText, value ?? string.Empty, nameof(B2BReportScopeText));
        }
        private string _b2BReportScopeText = "生成后展示 B2B 分析看板";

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
        private int _processAnalysisRunVersion;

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

            _processAnalysisRunVersion++;
            IsLoadingProcessData = false;
            IsGeneratingProcessAnalysis = false;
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
            OnPropertyChanged(nameof(ShowCornerAnalysisActivity));
            OnPropertyChanged(nameof(ShowCentralAnalysisActivity));
            OnPropertyChanged(nameof(AnalysisCornerActivityText));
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

            if (_currentAnalysisMode == ProcessAnalysisMode.SingleMachine
                && string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase))
            {
                _ = RunProcessDataPreviewAndAutoAiAsync();
            }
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

        private void ClearB2BReportDashboard()
        {
            HasB2BReportDashboard = false;
            B2BReportScopeText = "生成后展示 B2B 分析看板";
            B2BReportGeneratedAtText = string.Empty;
            B2BOutboundRecordText = "--";
            B2BPressureCurveText = "--";
            B2BUniqueSnText = "--";
            B2BActiveDateText = "--";
            B2BMetricCountText = "--";
            B2BJumpChartItems.Clear();
            B2BMetricChartItems.Clear();
            B2BDateCoverageChartItems.Clear();
            B2BReportInsights.Clear();
            B2BKeyFactorFocusItems.Clear();
            ClearB2BKeyFactorEvidence();
            OnPropertyChanged(nameof(HasB2BKeyFactorFocusItems));
            ResetB2BDashboardModuleAiInsights(string.Empty);
        }

        private IEnumerable<ProcessDashboardModuleAiInsight> B2BDashboardModuleAiInsights
        {
            get
            {
                yield return B2BKeyFactorModuleAiInsight;
                yield return B2BDateCoverageModuleAiInsight;
                yield return B2BJumpStructureModuleAiInsight;
                yield return B2BMetricVolatilityModuleAiInsight;
            }
        }

        private void ResetB2BDashboardModuleAiInsights(string text)
        {
            foreach (var insight in B2BDashboardModuleAiInsights)
                insight.Reset(text);
        }

        private void PrepareB2BDashboardModuleAiInsights()
        {
            foreach (var insight in B2BDashboardModuleAiInsights)
                insight.Queue();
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
            RefreshB2BKeyFactorFocusItems(data["process_metric_statistics"] as JArray, pressure);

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

            BuildB2BDateCoverageItems(range?["active_dates"] as JArray);
            BuildMetricDashboardItems(data["process_metric_statistics"] as JArray);
            BuildB2BReportInsights(payload, activeDates, requestedDates, normalJump, abnormalJump, missingJump, totalJump);
            PrepareB2BDashboardModuleAiInsights();
            HasB2BReportDashboard = true;
        }

        private void RefreshB2BKeyFactorFocusItems(JArray metrics, JObject pressure)
        {
            B2BKeyFactorFocusItems.Clear();
            ClearB2BKeyFactorEvidence();
            foreach (var item in KeyFactors
                .Select((factor, index) => new { Factor = factor, Index = index })
                .OrderBy(x => GetFactorFocusRank(x.Factor?.HeatText))
                .ThenBy(x => x.Index)
                .Select(x => x.Factor))
            {
                if (TryPopulateB2BKeyFactorEvidence(item, metrics, pressure))
                    B2BKeyFactorFocusItems.Add(item);
            }

            OnPropertyChanged(nameof(HasB2BKeyFactorFocusItems));
        }

        private void ClearB2BKeyFactorEvidence()
        {
            foreach (var item in KeyFactors)
            {
                item.DataSummaryText = string.Empty;
                item.EvidenceText = string.Empty;
                item.EvidenceItems.Clear();
            }
        }

        private bool TryPopulateB2BKeyFactorEvidence(
            ProcessFactorItem factor,
            JArray metrics,
            JObject pressure)
        {
            if (factor == null)
                return false;

            var evidence = new List<ProcessFactorEvidenceItem>();
            var factorName = factor.Factor ?? string.Empty;

            if (TextContains(factorName, "组装压力"))
            {
                AddMetricCategoryEvidence(evidence, metrics, "组装压力", "压力指标");
                AddPressureNumericEvidence(evidence, pressure?["max_pressure"] as JObject, "压力曲线最大压力", "压力曲线");
            }
            else if (TextContains(factorName, "组装对位"))
            {
                AddMetricCategoryEvidence(evidence, metrics, "组装对位补偿", "对位补偿指标");
            }
            else if (TextContains(factorName, "校准"))
            {
                AddMetricNameEvidence(evidence, metrics, "校准指标", name => TextContains(name, "校准"));
            }
            else if (TextContains(factorName, "水平度"))
            {
                AddMetricCategoryEvidence(evidence, metrics, "组装高度", "高度点指标");
                AddMetricCategoryEvidence(evidence, metrics, "组装水平度", "水平度指标");
            }
            else if (TextContains(factorName, "组装速度"))
            {
                AddMetricCategoryEvidence(evidence, metrics, "组装速度", "速度指标");
                AddMetricNameEvidence(evidence, metrics, "速度指标", name => TextContains(name, "速度") || TextContains(name, "speed"));
            }
            else if (TextContains(factorName, "吸嘴刚性") || TextContains(factorName, "底座支持刚性"))
            {
                AddMetricNameEvidence(evidence, metrics, "刚性相关指标", name => TextContains(name, "刚性") || TextContains(name, "吸嘴") || TextContains(name, "底座"));
            }
            else if (TextContains(factorName, "压力曲线") || TextContains(factorName, "跳变点"))
            {
                AddPressureJumpEvidence(evidence, pressure);
            }
            else if (TextContains(factorName, "模组位置") || TextContains(factorName, "位置相互监控"))
            {
                AddPressurePositionEvidence(evidence, pressure);
            }
            else if (TextContains(factorName, "来料尺寸"))
            {
                AddMetricNameEvidence(evidence, metrics, "来料尺寸指标", name =>
                    TextContains(name, "来料尺寸")
                    || (TextContains(name, "尺寸") && (TextContains(name, "BTB") || TextContains(name, "B2B"))));
            }

            if (evidence.Count == 0)
                return false;

            foreach (var item in evidence)
                factor.EvidenceItems.Add(item);

            factor.EvidenceText = evidence[0].Detail;
            factor.DataSummaryText = "命中 "
                + evidence.Count.ToString(CultureInfo.InvariantCulture)
                + " 组数据 · "
                + string.Join(" / ", evidence.Select(x => x.Name).Take(2));
            return true;
        }

        private static int GetFactorFocusRank(string heatText)
        {
            var text = heatText ?? string.Empty;
            if (text.IndexOf("高", StringComparison.OrdinalIgnoreCase) >= 0)
                return 0;

            if (text.IndexOf("待", StringComparison.OrdinalIgnoreCase) >= 0)
                return 1;

            return 2;
        }

        private static void AddMetricCategoryEvidence(
            ICollection<ProcessFactorEvidenceItem> evidence,
            JArray metrics,
            string category,
            string evidenceName)
        {
            AddMetricEvidence(
                evidence,
                metrics,
                evidenceName,
                item => string.Equals(TokenText(item["category"]), category, StringComparison.Ordinal));
        }

        private static void AddMetricNameEvidence(
            ICollection<ProcessFactorEvidenceItem> evidence,
            JArray metrics,
            string evidenceName,
            Func<string, bool> metricNamePredicate)
        {
            if (metricNamePredicate == null)
                return;

            AddMetricEvidence(
                evidence,
                metrics,
                evidenceName,
                item => metricNamePredicate(TokenText(item["metric"])));
        }

        private static void AddMetricEvidence(
            ICollection<ProcessFactorEvidenceItem> evidence,
            JArray metrics,
            string evidenceName,
            Func<JObject, bool> predicate)
        {
            if (evidence == null || predicate == null)
                return;

            if (evidence.Any(x => string.Equals(x.Name, evidenceName, StringComparison.OrdinalIgnoreCase)))
                return;

            var matched = (metrics ?? new JArray())
                .OfType<JObject>()
                .Where(predicate)
                .Where(x => GetInt(x["sample_count"]) > 0)
                .ToList();
            if (matched.Count == 0)
                return;

            var top = matched
                .OrderByDescending(GetMetricObservedRangeWidth)
                .First();
            var metricNames = string.Join("、", matched
                .Select(x => ShortMetricName(TokenText(x["metric"])))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(3));

            evidence.Add(new ProcessFactorEvidenceItem
            {
                Source = "出站数据",
                Name = evidenceName ?? "过程指标",
                Value = FormatCount(matched.Count) + " 项指标",
                Detail = metricNames
                    + "；样本 "
                    + FormatCount(GetInt(top["sample_count"]))
                    + "；多数样本范围 "
                    + FormatRange(top["observed_range_p10_p90"])
            });
        }

        private static void AddPressureNumericEvidence(
            ICollection<ProcessFactorEvidenceItem> evidence,
            JObject stat,
            string name,
            string source)
        {
            if (evidence == null || stat == null)
                return;

            var sampleCount = GetInt(stat["sample_count"]);
            if (sampleCount <= 0)
                return;

            evidence.Add(new ProcessFactorEvidenceItem
            {
                Source = source ?? "压力曲线",
                Name = name ?? "压力曲线统计",
                Value = "样本 " + FormatCount(sampleCount),
                Detail = "中位 "
                    + TokenText(stat["median"])
                    + "；多数样本范围 "
                    + FormatRange(stat["observed_range_p10_p90"])
            });
        }

        private static void AddPressureJumpEvidence(
            ICollection<ProcessFactorEvidenceItem> evidence,
            JObject pressure)
        {
            if (evidence == null || pressure == null)
                return;

            var curveCount = GetInt(pressure["curve_file_count"]);
            if (curveCount <= 0)
                return;

            var jumpCounts = pressure["jump_type_counts"] as JObject;
            var normal = GetObjectCount(jumpCounts, "正常跳变");
            var abnormal = GetObjectCount(jumpCounts, "异常跳变");
            var missing = GetObjectCount(jumpCounts, "未出现有效跳变");
            evidence.Add(new ProcessFactorEvidenceItem
            {
                Source = "压力曲线",
                Name = "跳变识别",
                Value = FormatCount(curveCount) + " 条曲线",
                Detail = "正常 "
                    + FormatCount(normal)
                    + " / 异常 "
                    + FormatCount(abnormal)
                    + " / 未跳变 "
                    + FormatCount(missing)
            });

            AddPressureNumericEvidence(
                evidence,
                pressure["normal_jump_feature_statistics"]?["jump_delta"] as JObject,
                "正常跳变幅度",
                "压力曲线");
            AddPressureNumericEvidence(
                evidence,
                pressure["abnormal_jump_feature_statistics"]?["platform_delta"] as JObject,
                "异常平台压差",
                "压力曲线");
        }

        private static void AddPressurePositionEvidence(
            ICollection<ProcessFactorEvidenceItem> evidence,
            JObject pressure)
        {
            if (evidence == null || pressure == null)
                return;

            AddPressureNumericEvidence(
                evidence,
                pressure["normal_jump_feature_statistics"]?["jump_axis"] as JObject,
                "正常跳变位置",
                "压力曲线");
            AddPressureNumericEvidence(
                evidence,
                pressure["abnormal_jump_feature_statistics"]?["platform_end_axis"] as JObject,
                "异常平台终点位置",
                "压力曲线");
        }

        private static bool TextContains(string text, string value)
        {
            return !string.IsNullOrWhiteSpace(text)
                && !string.IsNullOrWhiteSpace(value)
                && text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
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

        private void BuildB2BDateCoverageItems(JArray activeDates)
        {
            B2BDateCoverageChartItems.Clear();
            var items = (activeDates ?? new JArray())
                .OfType<JObject>()
                .ToList();
            if (items.Count == 0)
            {
                B2BDateCoverageChartItems.Add(new ProcessDashboardDateItem
                {
                    DateText = "暂无数据",
                    OutboundText = "--",
                    PressureText = "--",
                    OutboundPercentValue = 0,
                    PressurePercentValue = 0
                });
                return;
            }

            var selected = items
                .Skip(Math.Max(0, items.Count - 8))
                .ToList();
            var maxCount = selected
                .Select(x => Math.Max(GetInt(x["outbound_records"]), GetInt(x["pressure_curve_files"])))
                .DefaultIfEmpty(0)
                .Max();

            foreach (var item in selected)
            {
                var outbound = GetInt(item["outbound_records"]);
                var pressure = GetInt(item["pressure_curve_files"]);
                B2BDateCoverageChartItems.Add(new ProcessDashboardDateItem
                {
                    DateText = TokenText(item["date"]),
                    OutboundText = FormatCount(outbound),
                    PressureText = FormatCount(pressure),
                    OutboundPercentValue = CalculatePercent(outbound, maxCount),
                    PressurePercentValue = CalculatePercent(pressure, maxCount)
                });
            }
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
                    ? "当前日期范围未形成有效样本，先补齐出站数据与压力曲线。"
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
                        + FormatPercent(totalJump <= 0 ? 0 : concernCount * 100.0 / totalJump) + "，建议优先看日期与曲线样本分布。"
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
                    : "优先关注 " + topMetric.Metric + "，多数样本范围为 " + topMetric.RangeText + "，适合展开做批次/样本对比。",
                AccentBrush = CreateBrush("#F59E0B")
            });
        }

        private void OpenB2BDashboardDetail_Click(object sender, MouseButtonEventArgs e)
        {
            var tag = (sender as FrameworkElement)?.Tag as string;
            var point = BuildB2BDashboardCardDataPoint(tag);
            ShowB2BDashboardDrilldown(point);
            e.Handled = true;
        }

        private void OpenB2BDashboardItemDetail_Click(object sender, MouseButtonEventArgs e)
        {
            var point = BuildB2BDashboardItemDataPoint((sender as FrameworkElement)?.DataContext);
            ShowB2BDashboardDrilldown(point);
            e.Handled = true;
        }

        private ReportChartDataPoint BuildB2BDashboardCardDataPoint(string tag)
        {
            switch (tag ?? string.Empty)
            {
                case "date_coverage":
                    return BuildDateCoverageDataPoint();
                case "jump_structure":
                    return BuildJumpStructureDataPoint();
                case "metric_volatility":
                    return BuildMetricVolatilityDataPoint();
                case "key_factors":
                    return BuildKeyFactorsDataPoint();
                default:
                    return BuildDashboardOverviewDataPoint();
            }
        }

        private ReportChartDataPoint BuildB2BDashboardItemDataPoint(object item)
        {
            var date = item as ProcessDashboardDateItem;
            if (date != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "日期覆盖 · " + date.DateText,
                    Summary = "对比该日期内进入核心统计的出站记录和压力曲线数量，主要用于发现某天数据是否缺失、偏少或曲线与出站记录不同步。",
                    Metrics = new List<ReportChartMetricItem>
                    {
                        CreateMetric("出站记录", date.OutboundText, CreateBrush("#2563EB")),
                        CreateMetric("压力曲线", date.PressureText, CreateBrush("#14B8A6"))
                    },
                    DetailTable = BuildTable(
                        new[] { "日期", "出站记录", "压力曲线", "出站相对高度", "曲线相对高度" },
                        new[] { new[] { date.DateText, date.OutboundText, date.PressureText, FormatPercent(date.OutboundPercentValue), FormatPercent(date.PressurePercentValue) } })
                };
            }

            var jump = item as ProcessDashboardJumpItem;
            if (jump != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "压力曲线跳变 · " + jump.Name,
                    Summary = "展示压力曲线按当前识别规则归类后的数量占比。异常跳变和未出现有效跳变用于判断日期与曲线形态的关注程度。",
                    Metrics = new List<ReportChartMetricItem>
                    {
                        CreateMetric("曲线数", jump.CountText, jump.BarBrush),
                        CreateMetric("占比", jump.PercentText, jump.BarBrush)
                    },
                    DetailTable = BuildTable(
                        new[] { "跳变类型", "曲线数", "占比" },
                        new[] { new[] { jump.Name, jump.CountText, jump.PercentText } })
                };
            }

            var metric = item as ProcessDashboardMetricItem;
            if (metric != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "过程指标波动 · " + metric.Metric,
                    Summary = "展示该过程指标在当前对齐样本中的多数样本范围。这个范围会避开少量极端值，用来判断大多数样本主要落在哪个数值段；条形长度只用于比较不同指标谁的波动更大，不等同管控上下限。",
                    Metrics = new List<ReportChartMetricItem>
                    {
                        CreateMetric("类别", metric.Category, metric.BarBrush),
                        CreateMetric("多数样本范围", metric.RangeText, metric.BarBrush),
                        CreateMetric("波动对比值", FormatPercent(metric.PercentValue), metric.BarBrush)
                    },
                    DetailTable = BuildTable(
                        new[] { "指标", "类别", "多数样本范围", "波动对比值" },
                        new[] { new[] { metric.Metric, metric.Category, metric.RangeText, FormatPercent(metric.PercentValue) } })
                };
            }

            var insight = item as ProcessDashboardInsightItem;
            if (insight != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = insight.Title,
                    Summary = insight.Detail,
                    Metrics = new List<ReportChartMetricItem>
                    {
                        CreateMetric("结论项", insight.Title, insight.AccentBrush)
                    }
                };
            }

            var factor = item as ProcessFactorItem;
            if (factor != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "关键影响因素 · " + factor.Factor,
                    Summary = string.IsNullOrWhiteSpace(factor.EvidenceText)
                        ? "当前文件未命中该因子的可分析数据。"
                        : factor.EvidenceText,
                    Metrics = new List<ReportChartMetricItem>
                    {
                        CreateMetric("影响因子", factor.Factor, factor.HeatBrush),
                        CreateMetric("命中数据", factor.DataSummaryText, factor.HeatBrush),
                        CreateMetric("管控标准", factor.ControlStandard, factor.HeatBrush)
                    },
                    DetailTable = BuildTable(
                        new[] { "数据来源", "命中项", "摘要" },
                        factor.EvidenceItems.Select(x => new[] { x.Source, x.Name, x.Detail }))
                };
            }

            return BuildDashboardOverviewDataPoint();
        }

        private ReportChartDataPoint BuildKeyFactorsDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "关键影响因素说明",
                Summary = "这里只展示当前文件已命中的关键影响因素数据，未命中数据的工艺库因子不进入本轮图表和 AI 分析。",
                Metrics = B2BKeyFactorFocusItems
                    .Take(6)
                    .Select(x => CreateMetric(x.Factor, x.DataSummaryText, x.HeatBrush))
                    .ToList(),
                DetailTable = BuildTable(
                    new[] { "影响因子", "命中数据", "主要证据", "管控标准" },
                    B2BKeyFactorFocusItems.Select(x => new[] { x.Factor, x.DataSummaryText, x.EvidenceText, x.ControlStandard }))
            };
        }

        private ReportChartDataPoint BuildDateCoverageDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "日期覆盖趋势说明",
                Summary = "日期覆盖趋势展示最近有数据日期的出站记录和压力曲线数量，用于看数据连续性、日期缺口以及两类数据是否同步。",
                Metrics = new List<ReportChartMetricItem>
                {
                    CreateMetric("有效日期", B2BActiveDateText, CreateBrush("#2563EB")),
                    CreateMetric("出站记录", B2BOutboundRecordText, CreateBrush("#2563EB")),
                    CreateMetric("压力曲线", B2BPressureCurveText, CreateBrush("#14B8A6"))
                },
                DetailTable = BuildTable(
                    new[] { "日期", "出站记录", "压力曲线", "出站相对高度", "曲线相对高度" },
                    B2BDateCoverageChartItems.Select(x => new[]
                    {
                        x.DateText,
                        x.OutboundText,
                        x.PressureText,
                        FormatPercent(x.OutboundPercentValue),
                        FormatPercent(x.PressurePercentValue)
                    }))
            };
        }

        private ReportChartDataPoint BuildJumpStructureDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "压力曲线跳变结构说明",
                Summary = "压力曲线跳变结构展示正常跳变、异常跳变和未出现有效跳变的分布。这里反映曲线形态识别结果，不代表产品 OKNG 或质量不良率。",
                Metrics = B2BJumpChartItems
                    .Select(x => CreateMetric(x.Name, x.CountText, x.BarBrush))
                    .ToList(),
                DetailTable = BuildTable(
                    new[] { "跳变类型", "曲线数", "占比" },
                    B2BJumpChartItems.Select(x => new[] { x.Name, x.CountText, x.PercentText }))
            };
        }

        private ReportChartDataPoint BuildMetricVolatilityDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "关键过程指标波动说明",
                Summary = "关键过程指标波动按多数样本范围做相对比较，帮助快速找出最值得展开批次、日期或样本对比的指标。多数样本范围会避开少量极端值，更适合看整体波动。",
                Metrics = B2BMetricChartItems
                    .Select(x => CreateMetric(x.Metric, x.RangeText, x.BarBrush))
                    .ToList(),
                DetailTable = BuildTable(
                    new[] { "指标", "类别", "多数样本范围", "波动对比值" },
                    B2BMetricChartItems.Select(x => new[] { x.Metric, x.Category, x.RangeText, FormatPercent(x.PercentValue) }))
            };
        }

        private ReportChartDataPoint BuildDashboardOverviewDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "B2B 分析看板说明",
                Summary = "当前看板聚焦关键影响因素、压力曲线跳变和关键过程指标波动，日期覆盖只作为数据背景辅助判断可信度。"
            };
        }

        private void ShowB2BDashboardDrilldown(ReportChartDataPoint point)
        {
            if (point == null)
                return;

            var window = new ReportChartDrilldownWindow("B2B分析看板", point);
            var owner = Window.GetWindow(this);
            if (owner != null)
                window.Owner = owner;

            window.ShowDialog();
        }

        private static ReportChartMetricItem CreateMetric(string name, string value, Brush brush)
        {
            return new ReportChartMetricItem
            {
                Name = name ?? string.Empty,
                Value = value ?? string.Empty,
                AccentBrush = brush ?? Brushes.Transparent
            };
        }

        private static DataTable BuildTable(string[] columns, IEnumerable<string[]> rows)
        {
            var table = new DataTable();
            foreach (var column in columns ?? Array.Empty<string>())
                table.Columns.Add(column);

            foreach (var row in rows ?? Enumerable.Empty<string[]>())
            {
                var safeRow = row ?? Array.Empty<string>();
                var values = new object[table.Columns.Count];
                for (var i = 0; i < values.Length; i++)
                    values[i] = i < safeRow.Length ? safeRow[i] ?? string.Empty : string.Empty;
                table.Rows.Add(values);
            }

            return table;
        }

        private void OpenKeyFactorsPopupButton_Click(object sender, RoutedEventArgs e)
        {
            if (KeyFactorsPopup == null)
            {
                e.Handled = true;
                return;
            }

            KeyFactorsPopup.IsOpen = !KeyFactorsPopup.IsOpen;
            e.Handled = true;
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

        private async Task RunProcessDataPreviewAndAutoAiAsync()
        {
            var runVersion = ++_processAnalysisRunVersion;
            IsLoadingProcessData = false;
            IsGeneratingProcessAnalysis = false;

            IReadOnlyList<DateTime> dates;
            string variantCode;
            try
            {
                if (!TryPrepareB2BProcessDataRun(out dates, out variantCode))
                    return;
            }
            catch (Exception ex)
            {
                if (runVersion == _processAnalysisRunVersion)
                {
                    ProcessAnalysisStatusText = "准备工艺数据失败：" + ex.Message;
                    MainWindow.PostProgramInfo("准备工艺数据失败：" + ex.Message, "error");
                }
                return;
            }

            var dataConfig = _currentDataConfig;
            var processName = CurrentProcessName;
            var rangeText = GetEffectiveRangeText();
            ProcessAnalysisPayload payload = null;

            IsAiReportReadyPulseActive = false;
            AiConclusionSummary = string.Empty;
            ClearB2BReportDashboard();
            ProcessModelingStageText = "正在读取本地样本、准备数据索引";
            IsLoadingProcessData = true;
            ProcessAnalysisStatusText = "正在建模 " + CurrentAnalysisRangeName + " 数据并生成图表...";

            try
            {
                var buildStartedAt = DateTime.UtcNow;
                var payloadTask = Task.Run(() =>
                    _processAnalysisPayloadService.BuildPayload(
                        dataConfig,
                        dates,
                        variantCode,
                        processName,
                        rangeText));

                await AdvanceProcessModelingStageAsync(runVersion, 650, "正在对齐出站记录、压力曲线与 SN 交集");
                await AdvanceProcessModelingStageAsync(runVersion, 760, "正在计算跳变结构、日期覆盖与过程指标波动");
                payload = await payloadTask;

                if (runVersion != _processAnalysisRunVersion)
                    return;

                ProcessModelingStageText = "正在生成关键因子与可交互图表看板";
                await EnsureMinimumDashboardBuildDurationAsync(runVersion, buildStartedAt, MinimumDashboardBuildMilliseconds);
                if (runVersion != _processAnalysisRunVersion)
                    return;

                ApplyB2BReportDashboard(payload, variantCode);
                ProcessAnalysisStatusText = "图表已生成：出站 "
                    + payload.OutboundRecordCount
                    + " 条，曲线 "
                    + payload.PressureCurveFileCount
                    + " 条。";
                MainWindow.PostProgramInfo("B2B 工艺图表已生成。", "ok");
            }
            catch (Exception ex)
            {
                if (runVersion == _processAnalysisRunVersion)
                {
                    ProcessAnalysisStatusText = "生成图表失败：" + ex.Message;
                    MainWindow.PostProgramInfo("B2B 工艺图表生成失败：" + ex.Message, "error");
                }
                return;
            }
            finally
            {
                if (runVersion == _processAnalysisRunVersion)
                    IsLoadingProcessData = false;
            }

            if (payload != null && runVersion == _processAnalysisRunVersion)
                _ = RunProcessAiReportThenModuleAnalysesAsync(payload, runVersion);
        }

        private async Task AdvanceProcessModelingStageAsync(int runVersion, int delayMilliseconds, string stageText)
        {
            await Task.Delay(Math.Max(0, delayMilliseconds));
            if (runVersion == _processAnalysisRunVersion)
                ProcessModelingStageText = stageText;
        }

        private async Task EnsureMinimumDashboardBuildDurationAsync(int runVersion, DateTime startedAt, int minimumMilliseconds)
        {
            var elapsed = DateTime.UtcNow - startedAt;
            var remaining = minimumMilliseconds - (int)elapsed.TotalMilliseconds;
            if (remaining <= 0)
                return;

            await Task.Delay(remaining);
            if (runVersion == _processAnalysisRunVersion)
                ProcessModelingStageText = "图表看板即将就绪";
        }

        private bool TryPrepareB2BProcessDataRun(out IReadOnlyList<DateTime> dates, out string variantCode)
        {
            dates = Array.Empty<DateTime>();
            variantCode = NormalizeVariantCode(SelectedAnalysisVariantCode);

            if (string.IsNullOrWhiteSpace(_currentProcessCode))
            {
                ProcessAnalysisStatusText = "未选择分析任务。";
                return false;
            }

            if (_currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison)
            {
                ProcessAnalysisStatusText = "多机台对比已预留配置入口，真实对比分析待后续数据结构接入。";
                return false;
            }

            if (!string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase))
            {
                ProcessAnalysisStatusText = "当前工艺暂未接入 AI 分析 Workflow。";
                return false;
            }

            if (!_hasConfirmedAnalysisData)
            {
                ProcessAnalysisStatusText = "B2B 参数待确认。";
                return false;
            }

            LoadCurrentProcessDataConfig();
            if (_currentDataConfig == null || !_currentDataConfig.HasQueryPath)
            {
                ProcessAnalysisStatusText = "请先配置 B2B 的 LG 或 SM 数据根目录、出站数据路径与压力曲线路径。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(GetSelectedVariantRootPath()))
            {
                ProcessAnalysisStatusText = "请先在配置页面填写 " + NormalizeVariantCode(SelectedAnalysisVariantCode) + " 日期结构根目录。";
                return false;
            }

            dates = GetQueryDatesForCurrentRange();
            return true;
        }

        private async Task RunB2BDashboardModuleAiAnalysesAsync(
            ProcessAnalysisPayload payload,
            int runVersion)
        {
            if (payload == null || runVersion != _processAnalysisRunVersion)
                return;

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
            {
                UpdateAllModuleAiInsights(runVersion, x => x.Unavailable("AI待配置"));
                return;
            }

            var requests = BuildB2BDashboardModuleAiRequests(payload).ToList();
            if (!HasB2BKeyFactorFocusItems)
                UpdateModuleAiInsight(runVersion, B2BKeyFactorModuleAiInsight, x => x.Complete("当前文件未命中可展开分析的关键影响因子数据。"));

            foreach (var request in requests)
                UpdateModuleAiInsight(runVersion, request.Target, x => x.Start());

            using (var gate = new SemaphoreSlim(2))
            {
                var tasks = requests.Select(async request =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        if (runVersion != _processAnalysisRunVersion)
                            return;

                        var markdown = await _processAnalysisWorkflowClient.GenerateMarkdownAsync(
                            request.ProcessTask,
                            request.ProcessDataJson,
                            CancellationToken.None);

                        var text = NormalizeModuleAiText(markdown);
                        UpdateModuleAiInsight(runVersion, request.Target, x => x.Complete(text));
                    }
                    catch (Exception ex)
                    {
                        UpdateModuleAiInsight(runVersion, request.Target, x => x.Fail("AI分析失败：" + TrimExceptionMessage(ex.Message)));
                    }
                    finally
                    {
                        gate.Release();
                    }
                }).ToList();

                await Task.WhenAll(tasks);
            }
        }

        private IEnumerable<DashboardModuleAiRequest> BuildB2BDashboardModuleAiRequests(ProcessAnalysisPayload payload)
        {
            if (HasB2BKeyFactorFocusItems)
            {
                yield return CreateDashboardModuleAiRequest(
                    payload,
                    B2BKeyFactorModuleAiInsight,
                    "关键影响因素",
                    B2BKeyFactorFocusItems.Select(x => new
                    {
                        factor = x.Factor,
                        data_summary = x.DataSummaryText,
                        primary_evidence = x.EvidenceText,
                        control_standard = x.ControlStandard,
                        focus_level = x.HeatText,
                        evidence = x.EvidenceItems.Select(e => new
                        {
                            source = e.Source,
                            name = e.Name,
                            value = e.Value,
                            detail = e.Detail
                        }).ToList()
                    }));
            }

            yield return CreateDashboardModuleAiRequest(
                payload,
                B2BDateCoverageModuleAiInsight,
                "日期覆盖趋势",
                B2BDateCoverageChartItems.Select(x => new
                {
                    date = x.DateText,
                    outbound = x.OutboundText,
                    pressure_curve = x.PressureText,
                    outbound_percent = FormatPercent(x.OutboundPercentValue),
                    pressure_percent = FormatPercent(x.PressurePercentValue)
                }));

            yield return CreateDashboardModuleAiRequest(
                payload,
                B2BJumpStructureModuleAiInsight,
                "压力曲线跳变结构",
                B2BJumpChartItems.Select(x => new
                {
                    type = x.Name,
                    count = x.CountText,
                    percent = x.PercentText
                }));

            yield return CreateDashboardModuleAiRequest(
                payload,
                B2BMetricVolatilityModuleAiInsight,
                "关键过程指标波动",
                B2BMetricChartItems.Select(x => new
                {
                    metric = x.Metric,
                    category = x.Category,
                    typical_sample_range = x.RangeText,
                    relative_fluctuation = FormatPercent(x.PercentValue)
                }));
        }

        private DashboardModuleAiRequest CreateDashboardModuleAiRequest(
            ProcessAnalysisPayload payload,
            ProcessDashboardModuleAiInsight target,
            string moduleName,
            IEnumerable<object> chartItems)
        {
            var json = ResolveProcessData(payload)?.DeepClone() as JObject ?? new JObject();
            json["module_focus"] = new JObject
            {
                ["module"] = moduleName ?? string.Empty,
                ["scope"] = B2BReportScopeText ?? string.Empty,
                ["overview"] = new JObject
                {
                    ["aligned_sn"] = B2BUniqueSnText,
                    ["outbound_records"] = B2BOutboundRecordText,
                    ["pressure_curves"] = B2BPressureCurveText,
                    ["active_dates"] = B2BActiveDateText,
                    ["metric_count"] = B2BMetricCountText
                },
                ["chart_items"] = JToken.FromObject((chartItems ?? Enumerable.Empty<object>()).ToList())
            };

            return new DashboardModuleAiRequest
            {
                Target = target,
                ModuleName = moduleName ?? string.Empty,
                ProcessTask = BuildDashboardModuleAiTask(moduleName),
                ProcessDataJson = json.ToString(Formatting.None)
            };
        }

        private static string BuildDashboardModuleAiTask(string moduleName)
        {
            return "请只基于 PROCESS_DATA_JSON 中的【"
                + (moduleName ?? "图表模块")
                + "】模块做短分析，优先使用 module_focus 中的 chart_items。输出一段自然中文，1-2 句，总字数控制在 80 字以内；结论优先，聚焦主要看点或风险判断；涉及区间类数据时统一写“多数样本范围”。";
        }

        private void UpdateAllModuleAiInsights(int runVersion, Action<ProcessDashboardModuleAiInsight> update)
        {
            foreach (var insight in B2BDashboardModuleAiInsights)
                UpdateModuleAiInsight(runVersion, insight, update);
        }

        private void UpdateModuleAiInsight(
            int runVersion,
            ProcessDashboardModuleAiInsight insight,
            Action<ProcessDashboardModuleAiInsight> update)
        {
            if (insight == null || update == null || runVersion != _processAnalysisRunVersion)
                return;

            if (Dispatcher.CheckAccess())
            {
                if (runVersion == _processAnalysisRunVersion)
                    update(insight);
                return;
            }

            Dispatcher.Invoke(() =>
            {
                if (runVersion == _processAnalysisRunVersion)
                    update(insight);
            });
        }

        private static string NormalizeModuleAiText(string markdown)
        {
            var text = (markdown ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
                return "AI已完成，当前图表未形成额外风险信号。";

            text = Regex.Replace(text, @"^\s*#+\s*", string.Empty, RegexOptions.Multiline);
            text = Regex.Replace(text, @"^\s*[-*]\s+", string.Empty, RegexOptions.Multiline);
            text = text.Replace("\r", " ").Replace("\n", " ");
            text = Regex.Replace(text, @"\s+", " ").Trim();
            if (text.Length > 120)
                text = text.Substring(0, 120).TrimEnd(' ', '，', '。', '；', ';', ',') + "。";

            return text;
        }

        private static string TrimExceptionMessage(string message)
        {
            var text = Regex.Replace(message ?? string.Empty, @"\s+", " ").Trim();
            if (text.Length > 48)
                text = text.Substring(0, 48).TrimEnd() + "...";

            return text;
        }

        private async Task RunProcessAiReportThenModuleAnalysesAsync(
            ProcessAnalysisPayload payload,
            int runVersion)
        {
            var reportGenerated = await RunProcessAiAnalysisAsync(payload, runVersion);
            if (!reportGenerated || runVersion != _processAnalysisRunVersion)
                return;

            await Task.Delay(450);
            if (runVersion != _processAnalysisRunVersion)
                return;

            MainWindow.PostProgramInfo("B2B 工艺 AI 报告已生成，开始补充图表短分析。", "info");
            await RunB2BDashboardModuleAiAnalysesAsync(payload, runVersion);
            if (runVersion == _processAnalysisRunVersion)
                MainWindow.PostProgramInfo("B2B 工艺图表短分析已完成。", "ok");
        }

        private async void TriggerAiReportReadyPulse(int runVersion)
        {
            IsAiReportReadyPulseActive = false;
            await Task.Delay(40);

            if (runVersion != _processAnalysisRunVersion || !HasAiConclusion)
                return;

            IsAiReportReadyPulseActive = true;
            await Task.Delay(2200);

            if (runVersion == _processAnalysisRunVersion)
                IsAiReportReadyPulseActive = false;
        }

        private string BuildMainProcessAiTask(ProcessAnalysisPayload payload)
        {
            var baseTask = payload?.ProcessTask ?? string.Empty;
            var factorSummary = string.Join("；", B2BKeyFactorFocusItems
                .Take(8)
                .Select(x => (x.Factor ?? string.Empty)
                    + "（"
                    + (x.DataSummaryText ?? string.Empty)
                    + "，证据："
                    + (x.EvidenceText ?? string.Empty)
                    + "）"));

            return baseTask
                + "\n\n本轮报告请把工艺分析放在最前面，优先围绕关键影响因素、压力曲线跳变和关键过程指标波动展开。"
                + "日期覆盖、记录数量只作为数据背景，用于说明可信度或限制，不作为主要结论。"
                + "输出顺序固定为：关键影响因素判断、过程信号解读、风险优先级。涉及区间类数据时统一写“多数样本范围”。"
                + (string.IsNullOrWhiteSpace(factorSummary)
                    ? "\n当前文件未命中可展开分析的关键影响因子数据，关键影响因素判断只基于本次可用过程指标和曲线信号。"
                    : "\n当前文件命中的关键影响因素：" + factorSummary);
        }

        private string BuildMainProcessDataJson(ProcessAnalysisPayload payload)
        {
            var json = ResolveProcessData(payload)?.DeepClone() as JObject ?? new JObject();
            json["key_factor_evidence"] = JToken.FromObject(B2BKeyFactorFocusItems.Select(x => new
            {
                factor = x.Factor,
                data_summary = x.DataSummaryText,
                primary_evidence = x.EvidenceText,
                control_standard = x.ControlStandard,
                focus_level = x.HeatText,
                evidence = x.EvidenceItems.Select(e => new
                {
                    source = e.Source,
                    name = e.Name,
                    value = e.Value,
                    detail = e.Detail
                }).ToList()
            }).ToList());

            return json.ToString(Formatting.None);
        }

        private async Task<bool> RunProcessAiAnalysisAsync(
            ProcessAnalysisPayload payload,
            int runVersion)
        {
            if (payload == null || runVersion != _processAnalysisRunVersion)
                return false;

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
            {
                ProcessAnalysisStatusText = "图表已生成；请先在设置页填写 API URL 与 ProcessAnalysis Key。";
                return false;
            }

            IsGeneratingProcessAnalysis = true;
            MainWindow.PostProgramInfo("B2B 工艺 AI 分析开始。", "info");

            try
            {
                var markdown = await _processAnalysisWorkflowClient.GenerateMarkdownAsync(
                    BuildMainProcessAiTask(payload),
                    BuildMainProcessDataJson(payload),
                    CancellationToken.None);

                if (runVersion != _processAnalysisRunVersion)
                    return false;

                AiConclusionSummary = string.IsNullOrWhiteSpace(markdown)
                    ? "Workflow 已返回，但未解析到 Markdown 文本。"
                    : markdown.Trim();
                IsGeneratingProcessAnalysis = false;
                OpenAiConclusionOverlay();
                TriggerAiReportReadyPulse(runVersion);
                MainWindow.PostProgramInfo("B2B 工艺 AI 分析已生成。", "ok");
                return true;
            }
            catch (Exception ex)
            {
                if (runVersion == _processAnalysisRunVersion)
                {
                    MainWindow.PostProgramInfo("B2B 工艺 AI 分析失败：" + ex.Message, "error");
                }

                return false;
            }
            finally
            {
                if (runVersion == _processAnalysisRunVersion)
                    IsGeneratingProcessAnalysis = false;
            }
        }

        private async void GenerateProcessAnalysisButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsLoadingProcessData || IsGeneratingProcessAnalysis)
                return;

            await RunProcessDataPreviewAndAutoAiAsync();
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

        private void ToggleAiConclusionButton_Click(object sender, RoutedEventArgs e)
        {
            if (!HasAiConclusion)
            {
                MainWindow.PostProgramInfo("当前没有可查看的 AI 分析回答。", "warn");
                return;
            }

            if (IsAiConclusionExpanded || IsAiReportOverlayVisible)
                CloseAiConclusionOverlay(immediate: false);
            else
                OpenAiConclusionOverlay();
        }

        private async void OpenAiConclusionOverlay()
        {
            if (!HasAiConclusion)
                return;

            var version = ++_aiReportOverlayTransitionVersion;
            IsAiReportOverlayVisible = true;
            IsAiConclusionExpanded = false;
            await Task.Delay(24);

            if (version == _aiReportOverlayTransitionVersion && HasAiConclusion)
                IsAiConclusionExpanded = true;
        }

        private async void CloseAiConclusionOverlay(bool immediate)
        {
            var version = ++_aiReportOverlayTransitionVersion;
            IsAiConclusionExpanded = false;

            if (immediate)
            {
                IsAiReportOverlayVisible = false;
                return;
            }

            await Task.Delay(180);
            if (version == _aiReportOverlayTransitionVersion)
                IsAiReportOverlayVisible = false;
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
                        GetEffectiveRangeText(),
                        BuildB2BPdfReportSnapshot());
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

        private ProcessAnalysisPdfReportSnapshot BuildB2BPdfReportSnapshot()
        {
            return new ProcessAnalysisPdfReportSnapshot
            {
                ScopeText = B2BReportScopeText,
                OutboundRecordText = B2BOutboundRecordText,
                PressureCurveText = B2BPressureCurveText,
                UniqueSnText = B2BUniqueSnText,
                ActiveDateText = B2BActiveDateText,
                MetricCountText = B2BMetricCountText,
                DateCoverageItems = B2BDateCoverageChartItems
                    .Select(x => new ProcessAnalysisPdfDateCoverageItem
                    {
                        DateText = x.DateText,
                        OutboundText = x.OutboundText,
                        PressureText = x.PressureText
                    })
                    .ToList(),
                JumpItems = B2BJumpChartItems
                    .Select(x => new ProcessAnalysisPdfJumpItem
                    {
                        Name = x.Name,
                        CountText = x.CountText,
                        PercentText = x.PercentText,
                        ColorHex = BrushToHex(x.BarBrush, "#94A3B8")
                    })
                    .ToList(),
                MetricItems = B2BMetricChartItems
                    .Select(x => new ProcessAnalysisPdfMetricItem
                    {
                        Category = x.Category,
                        Metric = x.Metric,
                        MedianText = x.MedianText,
                        RangeText = x.RangeText,
                        PercentValue = x.PercentValue,
                        ColorHex = BrushToHex(x.BarBrush, "#F59E0B")
                    })
                    .ToList(),
                Insights = B2BReportInsights
                    .Select(x => new ProcessAnalysisPdfInsightItem
                    {
                        Title = x.Title,
                        Detail = x.Detail,
                        ColorHex = BrushToHex(x.AccentBrush, "#2563EB")
                    })
                    .ToList(),
                KeyFactors = B2BKeyFactorFocusItems
                    .Select(x => new ProcessAnalysisPdfKeyFactorItem
                    {
                        Factor = x.Factor,
                        DataSummaryText = x.DataSummaryText,
                        EvidenceText = x.EvidenceText,
                        ColorHex = BrushToHex(x.HeatBrush, "#64748B")
                    })
                    .ToList(),
                ModuleInsights = B2BDashboardModuleAiInsights
                    .Where(IsUsefulB2BModuleInsight)
                    .Select(x => new ProcessAnalysisPdfModuleInsightItem
                    {
                        ModuleName = x.ModuleName,
                        Text = x.DisplayText
                    })
                    .ToList()
            };
        }

        private static bool IsUsefulB2BModuleInsight(ProcessDashboardModuleAiInsight insight)
        {
            if (insight == null || insight.IsBusy || string.IsNullOrWhiteSpace(insight.DisplayText))
                return false;

            var text = insight.DisplayText.Trim();
            return !string.Equals(text, "AI分析排队中", StringComparison.Ordinal)
                && !string.Equals(text, "AI正在分析这张图表", StringComparison.Ordinal)
                && !string.Equals(text, "AI分析失败", StringComparison.Ordinal);
        }

        private static string BrushToHex(Brush brush, string fallback)
        {
            var solid = brush as SolidColorBrush;
            if (solid == null)
                return fallback;

            return string.Format(
                CultureInfo.InvariantCulture,
                "#{0:X2}{1:X2}{2:X2}",
                solid.Color.R,
                solid.Color.G,
                solid.Color.B);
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

        private static Brush ResolveSignalBrush(double score)
        {
            if (score >= 85)
                return CreateBrush("#0F766E");

            if (score >= 70)
                return CreateBrush("#2563EB");

            if (score >= 45)
                return CreateBrush("#F59E0B");

            return CreateBrush("#DC2626");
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

        private static double CalculatePercent(int count, int total)
        {
            if (total <= 0)
                return 0;

            return Math.Round(Math.Max(0, count) * 100.0 / total, 1);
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

    public sealed class ProcessFactorItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<ProcessFactorEvidenceItem> EvidenceItems { get; } =
            new ObservableCollection<ProcessFactorEvidenceItem>();

        public string Factor
        {
            get => _factor;
            set => SetProperty(ref _factor, value ?? string.Empty, nameof(Factor));
        }
        private string _factor = string.Empty;

        public string ControlStandard
        {
            get => _controlStandard;
            set => SetProperty(ref _controlStandard, value ?? string.Empty, nameof(ControlStandard));
        }
        private string _controlStandard = string.Empty;

        public string HeatText
        {
            get => _heatText;
            set => SetProperty(ref _heatText, value ?? string.Empty, nameof(HeatText));
        }
        private string _heatText = string.Empty;

        public Brush HeatBrush
        {
            get => _heatBrush;
            set => SetProperty(ref _heatBrush, value ?? Brushes.Transparent, nameof(HeatBrush));
        }
        private Brush _heatBrush = Brushes.Transparent;

        public string EvidenceText
        {
            get => _evidenceText;
            set => SetProperty(ref _evidenceText, value ?? string.Empty, nameof(EvidenceText));
        }
        private string _evidenceText = string.Empty;

        public string DataSummaryText
        {
            get => _dataSummaryText;
            set => SetProperty(ref _dataSummaryText, value ?? string.Empty, nameof(DataSummaryText));
        }
        private string _dataSummaryText = string.Empty;

        private void SetProperty<T>(ref T storage, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(storage, value))
                return;

            storage = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public sealed class ProcessFactorEvidenceItem
    {
        public string Source { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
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

    public sealed class ProcessDashboardDateItem
    {
        public string DateText { get; set; } = string.Empty;
        public string OutboundText { get; set; } = string.Empty;
        public string PressureText { get; set; } = string.Empty;
        public double OutboundPercentValue { get; set; }
        public double PressurePercentValue { get; set; }
    }

    public sealed class ProcessDashboardInsightItem
    {
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessDashboardModuleAiInsight : INotifyPropertyChanged
    {
        public ProcessDashboardModuleAiInsight(string moduleName)
        {
            ModuleName = moduleName ?? string.Empty;
            Reset(string.Empty);
        }

        public string ModuleName { get; }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (_isBusy == value)
                    return;

                _isBusy = value;
                OnPropertyChanged(nameof(IsBusy));
            }
        }
        private bool _isBusy;

        public string DisplayText
        {
            get => _displayText;
            private set
            {
                if (_displayText == value)
                    return;

                _displayText = value ?? string.Empty;
                OnPropertyChanged(nameof(DisplayText));
            }
        }
        private string _displayText = string.Empty;

        public void Reset(string text)
        {
            IsBusy = false;
            DisplayText = text ?? string.Empty;
        }

        public void Queue()
        {
            IsBusy = false;
            DisplayText = "AI分析排队中";
        }

        public void Start()
        {
            IsBusy = true;
            DisplayText = "AI正在分析这张图表";
        }

        public void Complete(string text)
        {
            IsBusy = false;
            DisplayText = string.IsNullOrWhiteSpace(text) ? "AI已完成，当前图表未形成额外风险信号。" : text.Trim();
        }

        public void Fail(string text)
        {
            IsBusy = false;
            DisplayText = string.IsNullOrWhiteSpace(text) ? "AI分析失败" : text.Trim();
        }

        public void Unavailable(string text)
        {
            IsBusy = false;
            DisplayText = string.IsNullOrWhiteSpace(text) ? "AI待配置" : text.Trim();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    internal sealed class DashboardModuleAiRequest
    {
        public ProcessDashboardModuleAiInsight Target { get; set; }
        public string ModuleName { get; set; } = string.Empty;
        public string ProcessTask { get; set; } = string.Empty;
        public string ProcessDataJson { get; set; } = string.Empty;
    }

}
