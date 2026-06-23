using EW_Assistant.Services;
using EW_Assistant.Services.Processes;
using EW_Assistant.Services.Reports;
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
        private const int DifyProcessDataInputSoftLimit = 15000;
        private const int AiTextFieldSoftLimit = 180;
        private const int KeyFactorModuleAiTextLimit = 620;
        private const string DataBoundaryPromptClause =
            "所有判断必须区分【数据已显示】和【待复核假设】；补偿算法、润滑、材料硬度、影像/声学检测、DOE 等不能写成已确认原因，只有在数据直接支持或作为待复核动作时才能提及。";
        private const string B2BSignalRiskIconData = "M12,3 L20,7 V12 C20,17 16.6,20 12,21 C7.4,20 4,17 4,12 V7 Z M12,8 V13 M12,16 H12.01";
        private const string B2BSignalSampleIconData = "M5,5 H14 V14 H5 Z M10,10 H19 V19 H10 Z";
        private const string B2BSignalFactorIconData = "M12,4 L17,9 L15,15 H9 L7,9 Z M12,15 V20 M8,18 H16";

        public ObservableCollection<ProcessDefinition> ProcessOptions { get; } =
            new ObservableCollection<ProcessDefinition>();

        public ObservableCollection<ProcessAnalysisTaskOption> AnalysisTaskOptions { get; } =
            new ObservableCollection<ProcessAnalysisTaskOption>();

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
            !ShowB2BWorkspaceAsPrimary
            && !ShowB2BMachineComparisonWorkspaceAsPrimary;

        public bool ShowB2BWorkspaceAsPrimary =>
            HasSelectedAnalysisTask
            && IsCurrentProcessB2B
            && _currentAnalysisMode == ProcessAnalysisMode.SingleMachine;

        public bool ShowB2BMachineComparisonWorkspaceAsPrimary =>
            HasSelectedAnalysisTask
            && IsCurrentProcessB2B
            && _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison;

        public bool ShowPendingAnalysisTaskPanel =>
            HasSelectedAnalysisTask
            && !ShowB2BWorkspaceAsPrimary
            && !ShowB2BMachineComparisonWorkspaceAsPrimary;

        public string PendingAnalysisTaskBadgeText =>
            _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison
                ? "对比模式"
                : "暂未启用";

        public string PendingAnalysisTaskTitle =>
            _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison
                ? "多设备对比配置"
                : "当前任务暂未启用真实分析";

        public bool IsB2BSingleMachineTaskActive =>
            HasSelectedAnalysisTask
            && IsCurrentProcessB2B
            && _currentAnalysisMode == ProcessAnalysisMode.SingleMachine;

        public bool IsB2BMachineComparisonTaskActive =>
            HasSelectedAnalysisTask
            && IsCurrentProcessB2B
            && _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison;

        public GridLength B2BToolPanelGapWidth =>
            IsB2BSingleMachineTaskActive ? new GridLength(12) : new GridLength(0);

        public GridLength B2BToolPanelWidth =>
            IsB2BSingleMachineTaskActive ? new GridLength(300) : new GridLength(0);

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
                OnPropertyChanged(nameof(CanGenerateFullAiReport));
                OnPropertyChanged(nameof(FullAiReportButtonText));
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
            IsAiConclusionExpanded ? "收起完整报告" : "查看完整报告";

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
                OnPropertyChanged(nameof(CanGenerateFullAiReport));
                OnPropertyChanged(nameof(FullAiReportButtonText));
            }
        }
        private bool _isGeneratingProcessAnalysis;

        public bool IsGeneratingSmallAiConclusions
        {
            get => _isGeneratingSmallAiConclusions;
            private set
            {
                if (_isGeneratingSmallAiConclusions == value)
                    return;

                _isGeneratingSmallAiConclusions = value;
                OnPropertyChanged(nameof(IsGeneratingSmallAiConclusions));
                OnPropertyChanged(nameof(ShowCornerAnalysisActivity));
                OnPropertyChanged(nameof(AnalysisCornerActivityText));
                OnPropertyChanged(nameof(CanGenerateProcessAnalysis));
                OnPropertyChanged(nameof(GenerateProcessAnalysisButtonText));
                OnPropertyChanged(nameof(CanGenerateFullAiReport));
                OnPropertyChanged(nameof(FullAiReportButtonText));
            }
        }
        private bool _isGeneratingSmallAiConclusions;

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
                OnPropertyChanged(nameof(CanGenerateFullAiReport));
            }
        }
        private bool _isLoadingProcessData;

        public bool ShowCornerAnalysisActivity =>
            IsGeneratingProcessAnalysis || IsGeneratingSmallAiConclusions;

        public bool ShowCentralAnalysisActivity =>
            IsLoadingProcessData;

        public string AnalysisCornerActivityText =>
            IsGeneratingProcessAnalysis
                ? "AI 生成中"
                : IsGeneratingSmallAiConclusions
                    ? "小结论生成中"
                    : string.Empty;

        public string ProcessModelingStageText
        {
            get => _processModelingStageText;
            private set => SetProperty(ref _processModelingStageText, value ?? string.Empty, nameof(ProcessModelingStageText));
        }
        private string _processModelingStageText = "正在读取本地样本、对齐 SN 并生成图表看板";

        public bool CanGenerateProcessAnalysis =>
            !IsLoadingProcessData
            && !IsGeneratingProcessAnalysis
            && !IsGeneratingSmallAiConclusions
            && string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase)
            && (_currentAnalysisMode == ProcessAnalysisMode.SingleMachine
                || _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison)
            && _hasConfirmedAnalysisData;

        public string GenerateProcessAnalysisButtonText =>
            IsLoadingProcessData
                ? "生成看板中..."
                : IsGeneratingProcessAnalysis
                    ? "AI生成中..."
                    : IsGeneratingSmallAiConclusions
                        ? "小结论生成中..."
                        : _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison
                            ? (HasB2BMachineComparisonDashboard ? "重新生成对比" : "生成对比")
                        : string.IsNullOrWhiteSpace(_currentProcessCode)
                            ? "先选择任务"
                            : !_hasConfirmedAnalysisData
                                ? "先确认配置"
                                : HasB2BReportDashboard ? "重新生成看板" : "生成看板";

        public bool CanGenerateFullAiReport =>
            HasB2BReportDashboard
            && _lastB2BPayload != null
            && _currentAnalysisMode == ProcessAnalysisMode.SingleMachine
            && !IsLoadingProcessData
            && !IsGeneratingProcessAnalysis
            && !IsGeneratingSmallAiConclusions;

        public string FullAiReportButtonText =>
            IsGeneratingSmallAiConclusions
                ? "小结论生成中"
                : IsGeneratingProcessAnalysis
                    ? "报告生成中..."
                    : HasAiConclusion ? "查看完整报告" : "生成完整报告";

        public ObservableCollection<ProcessDashboardJumpItem> B2BJumpChartItems { get; } =
            new ObservableCollection<ProcessDashboardJumpItem>();

        public ObservableCollection<ProcessDashboardMetricItem> B2BMetricChartItems { get; } =
            new ObservableCollection<ProcessDashboardMetricItem>();

        public ObservableCollection<ProcessDashboardRecentTrendItem> B2BRecentTrendItems { get; } =
            new ObservableCollection<ProcessDashboardRecentTrendItem>();

        public ObservableCollection<ProcessDashboardRecentAnomalyItem> B2BRecentAnomalyItems { get; } =
            new ObservableCollection<ProcessDashboardRecentAnomalyItem>();

        public ObservableCollection<ProcessDashboardRecentAnomalyItem> B2BTopRecentAnomalyItems { get; } =
            new ObservableCollection<ProcessDashboardRecentAnomalyItem>();

        public ObservableCollection<ProcessDashboardInsightItem> B2BReportInsights { get; } =
            new ObservableCollection<ProcessDashboardInsightItem>();

        public ObservableCollection<ProcessMachineComparisonMachineItem> B2BComparisonMachineItems { get; } =
            new ObservableCollection<ProcessMachineComparisonMachineItem>();

        public ObservableCollection<ProcessMachineComparisonRankingItem> B2BComparisonRankingItems { get; } =
            new ObservableCollection<ProcessMachineComparisonRankingItem>();

        public ObservableCollection<ProcessMachineComparisonDailyTrendItem> B2BComparisonDailyTrendItems { get; } =
            new ObservableCollection<ProcessMachineComparisonDailyTrendItem>();

        public ObservableCollection<ProcessMachineComparisonJumpItem> B2BComparisonJumpItems { get; } =
            new ObservableCollection<ProcessMachineComparisonJumpItem>();

        public ObservableCollection<ProcessMachineComparisonMetricDifferenceItem> B2BComparisonMetricDifferenceItems { get; } =
            new ObservableCollection<ProcessMachineComparisonMetricDifferenceItem>();

        public ObservableCollection<ProcessMachineComparisonDataQualityItem> B2BComparisonDataQualityItems { get; } =
            new ObservableCollection<ProcessMachineComparisonDataQualityItem>();

        public ObservableCollection<ProcessBossSignalItem> B2BBossSignalItems { get; } =
            new ObservableCollection<ProcessBossSignalItem>();

        public ObservableCollection<ProcessBossActionItem> B2BBossActionItems { get; } =
            new ObservableCollection<ProcessBossActionItem>();

        public ObservableCollection<ProcessFactorItem> B2BBossFocusFactors { get; } =
            new ObservableCollection<ProcessFactorItem>();

        public ObservableCollection<ProcessFactorItem> B2BKeyFactorFocusItems { get; } =
            new ObservableCollection<ProcessFactorItem>();

        public bool HasB2BKeyFactorFocusItems =>
            B2BKeyFactorFocusItems.Count > 0;

        public bool HasB2BRecentAnomalyItems =>
            B2BRecentAnomalyItems.Count > 0;

        public bool HasB2BTopRecentAnomalyItems =>
            B2BTopRecentAnomalyItems.Count > 0;

        public bool HasB2BRecentTrendItems =>
            B2BRecentTrendItems.Count > 0;

        public string B2BBossHeadlineText
        {
            get => _b2BBossHeadlineText;
            private set => SetProperty(ref _b2BBossHeadlineText, value ?? string.Empty, nameof(B2BBossHeadlineText));
        }
        private string _b2BBossHeadlineText = "--";

        public string B2BBossSubHeadlineText
        {
            get => _b2BBossSubHeadlineText;
            private set => SetProperty(ref _b2BBossSubHeadlineText, value ?? string.Empty, nameof(B2BBossSubHeadlineText));
        }
        private string _b2BBossSubHeadlineText = string.Empty;

        public string B2BComparisonHeadlineText
        {
            get => _b2BComparisonHeadlineText;
            private set => SetProperty(ref _b2BComparisonHeadlineText, value ?? string.Empty, nameof(B2BComparisonHeadlineText));
        }
        private string _b2BComparisonHeadlineText = "--";

        public string B2BComparisonSubHeadlineText
        {
            get => _b2BComparisonSubHeadlineText;
            private set => SetProperty(ref _b2BComparisonSubHeadlineText, value ?? string.Empty, nameof(B2BComparisonSubHeadlineText));
        }
        private string _b2BComparisonSubHeadlineText = string.Empty;

        public ProcessDashboardModuleAiInsight B2BOverallAiInsight { get; } =
            new ProcessDashboardModuleAiInsight("AI洞察");

        public ProcessDashboardModuleAiInsight B2BComparisonAiInsight { get; } =
            new ProcessDashboardModuleAiInsight("设备对比洞察");

        public ProcessDashboardModuleAiInsight B2BKeyFactorModuleAiInsight { get; } =
            new ProcessDashboardModuleAiInsight("AI关键判断");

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
                {
                    OnPropertyChanged(nameof(GenerateProcessAnalysisButtonText));
                    OnPropertyChanged(nameof(CanGenerateFullAiReport));
                }
            }
        }
        private bool _hasB2BReportDashboard;

        public bool HasB2BMachineComparisonDashboard
        {
            get => _hasB2BMachineComparisonDashboard;
            private set
            {
                if (SetProperty(ref _hasB2BMachineComparisonDashboard, value, nameof(HasB2BMachineComparisonDashboard)))
                {
                    OnPropertyChanged(nameof(GenerateProcessAnalysisButtonText));
                    OnPropertyChanged(nameof(CanGenerateProcessAnalysis));
                }
            }
        }
        private bool _hasB2BMachineComparisonDashboard;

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

        public string B2BRecentStatusText
        {
            get => _b2BRecentStatusText;
            private set => SetProperty(ref _b2BRecentStatusText, value ?? string.Empty, nameof(B2BRecentStatusText));
        }
        private string _b2BRecentStatusText = "--";

        public string B2BRecentStatusDetailText
        {
            get => _b2BRecentStatusDetailText;
            private set => SetProperty(ref _b2BRecentStatusDetailText, value ?? string.Empty, nameof(B2BRecentStatusDetailText));
        }
        private string _b2BRecentStatusDetailText = string.Empty;

        public string B2BRecentWindowText
        {
            get => _b2BRecentWindowText;
            private set => SetProperty(ref _b2BRecentWindowText, value ?? string.Empty, nameof(B2BRecentWindowText));
        }
        private string _b2BRecentWindowText = "--";

        public string B2BRecentConcernRateText
        {
            get => _b2BRecentConcernRateText;
            private set => SetProperty(ref _b2BRecentConcernRateText, value ?? string.Empty, nameof(B2BRecentConcernRateText));
        }
        private string _b2BRecentConcernRateText = "--";

        public string B2BPeriodConcernRateText
        {
            get => _b2BPeriodConcernRateText;
            private set => SetProperty(ref _b2BPeriodConcernRateText, value ?? string.Empty, nameof(B2BPeriodConcernRateText));
        }
        private string _b2BPeriodConcernRateText = "--";

        public Brush B2BRecentStatusBrush
        {
            get => _b2BRecentStatusBrush;
            private set => SetProperty(ref _b2BRecentStatusBrush, value ?? Brushes.Transparent, nameof(B2BRecentStatusBrush));
        }
        private Brush _b2BRecentStatusBrush = Brushes.Transparent;

        private ProcessSnDataWindow _snDataWindow;
        private FixedProcessParameterWindow _fixedParameterWindow;
        private ProcessMetricStatisticsWindow _metricStatisticsWindow;
        private readonly ProcessDataSourceConfigService _processConfigService = new ProcessDataSourceConfigService();
        private readonly ProcessFactorBackgroundService _factorBackgroundService = new ProcessFactorBackgroundService();
        private readonly ProcessAnalysisPayloadService _processAnalysisPayloadService = new ProcessAnalysisPayloadService();
        private readonly ProcessAnalysisWorkflowClient _processAnalysisWorkflowClient = new ProcessAnalysisWorkflowClient();
        private readonly ProcessAnalysisQaLogService _processAnalysisQaLogService = new ProcessAnalysisQaLogService();
        private readonly ProcessAnalysisExportService _processAnalysisExportService = new ProcessAnalysisExportService();
        private readonly Dictionary<string, ProcessAnalysisDetailAiState> _b2BDetailAiStates =
            new Dictionary<string, ProcessAnalysisDetailAiState>(StringComparer.OrdinalIgnoreCase);
        private CancellationTokenSource _b2BDetailAiGenerationCts;
        private ProcessDataSourceConfig _currentDataConfig;
        private ProcessAnalysisPayload _lastB2BPayload;
        private string _currentProcessCode = string.Empty;
        private ProcessDefinition _currentProcessDefinition;
        private ProcessAnalysisMode _currentAnalysisMode = ProcessAnalysisMode.None;
        private ProcessAnalysisRangeMode _currentRangeMode = ProcessAnalysisRangeMode.DateRange;
        private bool _hasConfirmedAnalysisData;
        private int _processAnalysisRunVersion;
        private bool _requiredFactorBackgroundAlertShown;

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
                ConfirmAndApplyAnalysisTask(window.SelectedProcess, window.SelectedMode);
        }

        private void AnalysisTaskTile_Click(object sender, RoutedEventArgs e)
        {
            var option = (sender as FrameworkElement)?.DataContext as ProcessAnalysisTaskOption;
            if (option == null)
                return;

            if (!option.IsSelectable || option.Process == null)
            {
                ProcessAnalysisStatusText = option.Title + "暂未接入。";
                MainWindow.PostProgramInfo(option.Title + "暂未接入。", "warn");
                return;
            }

            ConfirmAndApplyAnalysisTask(option.Process, option.Mode);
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
                IllustrationPath = "/Assets/ProcessAnalysis/task-b2b-single.png",
                IsAvailable = true
            });
            ProcessOptions.Add(new ProcessDefinition
            {
                Code = "DISPENSE",
                Name = "点胶工艺",
                Status = "待接入",
                Description = "预留点胶压力、胶量、轨迹和固化数据分析入口",
                IllustrationPath = "/Assets/ProcessAnalysis/task-dispense.png",
                IsAvailable = false
            });
            ProcessOptions.Add(new ProcessDefinition
            {
                Code = "VISION",
                Name = "视觉检测工艺",
                Status = "待接入",
                Description = "预留视觉尺寸、缺陷、复检和图片数据分析入口",
                IllustrationPath = "/Assets/ProcessAnalysis/task-vision.png",
                IsAvailable = false
            });
            ProcessOptions.Add(new ProcessDefinition
            {
                Code = "FUTURE-1",
                Name = "其他工艺",
                Status = "未启用",
                Description = "后续按现场数据结构扩展",
                IllustrationPath = "/Assets/ProcessAnalysis/task-custom.png",
                IsAvailable = false
            });

            BuildAnalysisTaskOptions();
        }

        private void BuildAnalysisTaskOptions()
        {
            AnalysisTaskOptions.Clear();

            var b2b = ProcessOptions.FirstOrDefault(item =>
                string.Equals(item.Code, "B2B", StringComparison.OrdinalIgnoreCase));
            if (b2b != null)
            {
                AnalysisTaskOptions.Add(CreateAnalysisTaskOption(
                    b2b,
                    ProcessAnalysisMode.SingleMachine,
                    "B2B 单机分析",
                    "LG / SM 数据",
                    "汇总一段时间总体表现，突出近期异常与趋势变化。",
                    "已启用",
                    "配置 LG/SM 数据路径",
                    "析",
                    true,
                    "#2563EB",
                    "#DBEAFE",
                    "#1D4ED8",
                    "/Assets/ProcessAnalysis/task-b2b-single.png"));

                AnalysisTaskOptions.Add(CreateAnalysisTaskOption(
                    b2b,
                    ProcessAnalysisMode.MultiMachineComparison,
                    "B2B 多设备对比",
                    "基准 / 对比设备",
                    "按基准设备和对比设备组织数据，用于后续查看设备间过程差异。",
                    "对比模式",
                    "配置基准与对比设备",
                    "比",
                    true,
                    "#0F766E",
                    "#CCFBF1",
                    "#0F766E",
                    "/Assets/ProcessAnalysis/task-b2b-compare.png"));
            }

            AddProcessPlaceholderTask("DISPENSE", "点胶工艺分析", "压力 / 胶量 / 轨迹", "待接入");
            AddProcessPlaceholderTask("VISION", "视觉检测分析", "尺寸 / 缺陷 / 复检", "待接入");
            AddProcessPlaceholderTask("FUTURE-1", "其他工艺分析", "现场数据结构确认后扩展", "未启用");
        }

        private void AddProcessPlaceholderTask(string processCode, string title, string subtitle, string status)
        {
            var process = ProcessOptions.FirstOrDefault(item =>
                string.Equals(item.Code, processCode, StringComparison.OrdinalIgnoreCase));
            if (process == null)
                return;

            AnalysisTaskOptions.Add(CreateAnalysisTaskOption(
                process,
                ProcessAnalysisMode.SingleMachine,
                title,
                subtitle,
                process.Description,
                status,
                "数据结构待接入",
                "待",
                false,
                "#94A3B8",
                "#F1F5F9",
                "#64748B"));
        }

        private static ProcessAnalysisTaskOption CreateAnalysisTaskOption(
            ProcessDefinition process,
            ProcessAnalysisMode mode,
            string title,
            string subtitle,
            string description,
            string status,
            string footerText,
            string glyph,
            bool isSelectable,
            string accentColor,
            string badgeBackground,
            string badgeForeground,
            string illustrationPath = null)
        {
            return new ProcessAnalysisTaskOption
            {
                Process = process,
                Mode = mode,
                Title = title ?? string.Empty,
                Subtitle = subtitle ?? string.Empty,
                Description = description ?? string.Empty,
                StatusText = footerText ?? string.Empty,
                BadgeText = status ?? string.Empty,
                Glyph = glyph ?? string.Empty,
                IllustrationPath = !string.IsNullOrWhiteSpace(illustrationPath)
                    ? illustrationPath
                    : process?.IllustrationPath ?? string.Empty,
                IsSelectable = isSelectable,
                AccentBrush = CreateBrush(accentColor),
                BadgeBackground = CreateBrush(badgeBackground),
                BadgeForeground = CreateBrush(badgeForeground)
            };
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
                ProcessAnalysisStatusText = "多设备对比：请先确认基准设备与对比设备数据路径。";
                ClearB2BReportDashboard();
            }
            else
            {
                ProcessAnalysisStatusText = IsCurrentProcessB2B
                    ? "B2B 参数待确认。"
                    : "当前工艺暂未启用真实分析。";
            }
        }

        private void RefreshAnalysisTaskBindings()
        {
            OnPropertyChanged(nameof(HasSelectedAnalysisTask));
            OnPropertyChanged(nameof(ShowProcessOverviewPanel));
            OnPropertyChanged(nameof(ShowB2BWorkspaceAsPrimary));
            OnPropertyChanged(nameof(ShowB2BMachineComparisonWorkspaceAsPrimary));
            OnPropertyChanged(nameof(ShowPendingAnalysisTaskPanel));
            OnPropertyChanged(nameof(PendingAnalysisTaskBadgeText));
            OnPropertyChanged(nameof(PendingAnalysisTaskTitle));
            OnPropertyChanged(nameof(IsB2BSingleMachineTaskActive));
            OnPropertyChanged(nameof(IsB2BMachineComparisonTaskActive));
            OnPropertyChanged(nameof(B2BToolPanelGapWidth));
            OnPropertyChanged(nameof(B2BToolPanelWidth));
            OnPropertyChanged(nameof(ShowCornerAnalysisActivity));
            OnPropertyChanged(nameof(ShowCentralAnalysisActivity));
            OnPropertyChanged(nameof(AnalysisCornerActivityText));
            OnPropertyChanged(nameof(CanGenerateProcessAnalysis));
            OnPropertyChanged(nameof(GenerateProcessAnalysisButtonText));
        }

        private static string FormatAnalysisMode(ProcessAnalysisMode mode)
        {
            if (mode == ProcessAnalysisMode.MultiMachineComparison)
                return "多设备对比";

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
            AddFactor("组装压力", "稳定", "#10B981");
            AddFactor("组装对位精度", "稳定", "#10B981");
            AddFactor("校准精度", "稳定", "#10B981");
            AddFactor("组装水平度", "高关注", "#DC2626");
            AddFactor("组装速度", "稳定", "#10B981");
            AddFactor("吸嘴刚性与底座支持刚性", "高关注", "#DC2626");
            AddFactor("压力曲线与跳变点", "高关注", "#DC2626");
            AddFactor("压力与模组位置相互监控", "高关注", "#DC2626");
            AddFactor("BTB 来料尺寸", "待确认", "#F59E0B");
            AddFactor("CT", "待确认", "#F59E0B");
            var hasRequiredBackgrounds = ApplyFactorBackgrounds();

            DataSourceStatusText = "待接入";
            RuleStatusText = hasRequiredBackgrounds ? "待确认" : "配置待维护";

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

            if (_currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison)
            {
                DataSourceStatusText = _currentDataConfig.HasComparisonPath ? "对比已配置" : "待配置";
                RuleStatusText = _currentDataConfig.HasComparisonPath ? "对比待验证" : "待配置";
            }
            else
            {
                DataSourceStatusText = _currentDataConfig.HasAnyPath ? "已配置" : "待配置";
                RuleStatusText = _currentDataConfig.HasQueryPath ? "3项待验证" : "待配置";
            }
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

        private void ConfirmAndApplyAnalysisTask(ProcessDefinition process, ProcessAnalysisMode mode)
        {
            if (!TryShowAnalysisDataConfirmWindow(
                process,
                mode,
                out var selectedVariantCode,
                out var selectedRangeMode,
                out var selectedStartDate,
                out var selectedEndDate))
            {
                return;
            }

            ApplyAnalysisTask(process, mode);
            ApplyConfirmedAnalysisPlan(
                selectedVariantCode,
                selectedRangeMode,
                selectedStartDate,
                selectedEndDate);
        }

        private bool TryShowAnalysisDataConfirmWindow(
            ProcessDefinition process,
            ProcessAnalysisMode mode,
            out string selectedVariantCode,
            out ProcessAnalysisRangeMode selectedRangeMode,
            out DateTime? selectedStartDate,
            out DateTime? selectedEndDate)
        {
            selectedVariantCode = SelectedAnalysisVariantCode;
            selectedRangeMode = _currentRangeMode;
            selectedStartDate = StartDate;
            selectedEndDate = EndDate;

            if (process == null)
                return false;

            var normalizedMode = mode == ProcessAnalysisMode.MultiMachineComparison
                ? ProcessAnalysisMode.MultiMachineComparison
                : ProcessAnalysisMode.SingleMachine;

            var window = new ProcessAnalysisDataConfirmWindow(
                process,
                normalizedMode,
                SelectedAnalysisVariantCode,
                _currentRangeMode,
                StartDate,
                EndDate)
            {
                Owner = Window.GetWindow(this)
            };

            if (window.ShowDialog() != true)
                return false;

            selectedVariantCode = window.SelectedVariantCode;
            selectedRangeMode = window.SelectedRangeMode;
            selectedStartDate = window.SelectedStartDate;
            selectedEndDate = window.SelectedEndDate;
            return true;
        }

        private void ApplyConfirmedAnalysisPlan(
            string selectedVariantCode,
            ProcessAnalysisRangeMode selectedRangeMode,
            DateTime? selectedStartDate,
            DateTime? selectedEndDate)
        {
            LoadCurrentProcessDataConfig();
            SelectedAnalysisVariantCode = selectedVariantCode;
            _currentRangeMode = selectedRangeMode;
            if (_currentRangeMode == ProcessAnalysisRangeMode.DateRange
                && selectedStartDate.HasValue
                && selectedEndDate.HasValue)
            {
                SetDateRange(selectedStartDate.Value, selectedEndDate.Value);
            }
            else
            {
                UpdateDateRangeText();
            }

            _hasConfirmedAnalysisData = true;
            CurrentAnalysisRangeName = FormatConfirmedAnalysisScopeName();
            RefreshAnalysisTaskBindings();

            var message = _currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison
                ? "多设备对比路径已确认。"
                : "单机分析数据路径已确认：" + CurrentAnalysisRangeName + "。";
            ProcessAnalysisStatusText = message;
            MainWindow.PostProgramInfo(message, "ok");

            if (_currentAnalysisMode == ProcessAnalysisMode.SingleMachine
                && string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase))
            {
                _ = RunProcessDataPreviewAndAutoAiAsync();
            }
            else if (_currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison
                && string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase))
            {
                _ = RunB2BMachineComparisonPreviewAndAiAsync();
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
                ProcessAnalysisStatusText = actionName + "当前仅适用于 B2B 单机分析。";
                MainWindow.PostProgramInfo("当前入口仅适用于 B2B 单机分析。", "warn");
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
            CancelB2BDetailAiGeneration();
            _b2BDetailAiStates.Clear();
            _lastB2BPayload = null;
            HasB2BReportDashboard = false;
            HasB2BMachineComparisonDashboard = false;
            B2BReportScopeText = "生成后展示 B2B 分析看板";
            B2BReportGeneratedAtText = string.Empty;
            B2BOutboundRecordText = "--";
            B2BPressureCurveText = "--";
            B2BUniqueSnText = "--";
            B2BActiveDateText = "--";
            B2BMetricCountText = "--";
            B2BRecentStatusText = "--";
            B2BRecentStatusDetailText = string.Empty;
            B2BRecentWindowText = "--";
            B2BRecentConcernRateText = "--";
            B2BPeriodConcernRateText = "--";
            B2BRecentStatusBrush = Brushes.Transparent;
            B2BBossHeadlineText = "--";
            B2BBossSubHeadlineText = string.Empty;
            B2BRecentTrendItems.Clear();
            B2BRecentAnomalyItems.Clear();
            B2BTopRecentAnomalyItems.Clear();
            B2BJumpChartItems.Clear();
            B2BMetricChartItems.Clear();
            B2BReportInsights.Clear();
            B2BComparisonMachineItems.Clear();
            B2BComparisonRankingItems.Clear();
            B2BComparisonDailyTrendItems.Clear();
            B2BComparisonJumpItems.Clear();
            B2BComparisonMetricDifferenceItems.Clear();
            B2BComparisonDataQualityItems.Clear();
            B2BComparisonHeadlineText = "--";
            B2BComparisonSubHeadlineText = string.Empty;
            B2BBossSignalItems.Clear();
            B2BBossActionItems.Clear();
            B2BBossFocusFactors.Clear();
            B2BKeyFactorFocusItems.Clear();
            ClearB2BKeyFactorEvidence();
            OnPropertyChanged(nameof(HasB2BKeyFactorFocusItems));
            OnPropertyChanged(nameof(HasB2BRecentAnomalyItems));
            OnPropertyChanged(nameof(HasB2BTopRecentAnomalyItems));
            OnPropertyChanged(nameof(HasB2BRecentTrendItems));
            ResetB2BDashboardModuleAiInsights(string.Empty);
            B2BOverallAiInsight.Reset(string.Empty);
            B2BComparisonAiInsight.Reset(string.Empty);
            OnPropertyChanged(nameof(CanGenerateFullAiReport));
        }

        private void CancelB2BDetailAiGeneration()
        {
            var cts = _b2BDetailAiGenerationCts;
            _b2BDetailAiGenerationCts = null;
            try
            {
                cts?.Cancel();
            }
            catch
            {
            }
        }

        private IEnumerable<ProcessDashboardModuleAiInsight> B2BDashboardModuleAiInsights
        {
            get
            {
                yield return B2BKeyFactorModuleAiInsight;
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
            var periodSummary = data["period_summary"] as JObject;
            var recentWindow = data["recent_window"] as JObject;

            _lastB2BPayload = payload;
            OnPropertyChanged(nameof(CanGenerateFullAiReport));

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
            ApplyB2BRecentProductionStatus(recentWindow, periodSummary);
            BuildB2BRecentTrendItems(data["daily_trends"] as JArray, recentWindow);
            BuildB2BRecentAnomalyItems(data["recent_anomalies"] as JArray);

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
            BuildB2BReportInsights(payload, uniqueSn, activeDates, requestedDates, normalJump, abnormalJump, missingJump, totalJump, recentWindow);
            BuildB2BBossDashboardItems(uniqueSn, activeDates, requestedDates, normalJump, abnormalJump, missingJump, totalJump);
            PrepareB2BDashboardModuleAiInsights();
            B2BOverallAiInsight.Complete(BuildRuleBasedOverallInsightText());
            HasB2BReportDashboard = true;
            StartB2BDetailAiPreGeneration(_processAnalysisRunVersion);
        }

        private void ApplyB2BRecentProductionStatus(JObject recentWindow, JObject periodSummary)
        {
            if (recentWindow == null)
            {
                B2BRecentStatusText = string.Empty;
                B2BRecentStatusDetailText = string.Empty;
                B2BRecentWindowText = "--";
                B2BRecentConcernRateText = "--";
                B2BPeriodConcernRateText = "--";
                B2BRecentStatusBrush = CreateBrush("#64748B");
                return;
            }

            var windowActiveDateCount = GetInt(recentWindow["window_active_date_count"]);
            if (windowActiveDateCount <= 0)
            {
                B2BRecentStatusText = string.Empty;
                B2BRecentStatusDetailText = string.Empty;
                B2BRecentWindowText = "--";
                B2BRecentConcernRateText = "--";
                B2BPeriodConcernRateText = "--";
                B2BRecentStatusBrush = CreateBrush("#64748B");
                return;
            }

            var statusCode = TokenText(recentWindow["status_code"]);
            var statusText = TokenText(recentWindow["status_text"]);
            var start = TokenText(recentWindow["start"]);
            var end = TokenText(recentWindow["end"]);
            var periodRate = recentWindow["period_concern_curve_rate"] ?? periodSummary?["aligned_concern_curve_rate"];

            B2BRecentStatusText = string.IsNullOrWhiteSpace(statusText) ? "近期状态" : statusText;
            B2BRecentStatusDetailText = TokenText(recentWindow["summary"]);
            B2BRecentWindowText = FormatRecentWindowText(start, end, windowActiveDateCount);
            B2BRecentConcernRateText = FormatPercent(GetDouble(recentWindow["concern_curve_rate"]));
            B2BPeriodConcernRateText = FormatPercent(GetDouble(periodRate));
            B2BRecentStatusBrush = ResolveRecentStatusBrush(statusCode);
        }

        private void BuildB2BRecentTrendItems(JArray dailyTrends, JObject recentWindow)
        {
            B2BRecentTrendItems.Clear();

            var recentStart = TokenText(recentWindow?["start"]);
            var recentEnd = TokenText(recentWindow?["end"]);
            var items = (dailyTrends ?? new JArray()).OfType<JObject>()
                .Where(x => GetInt(x["pressure_curve_files"]) >= 5
                    && GetInt(x["outbound_records"]) >= 5)
                .OrderByDescending(x => TokenText(x["date"]), StringComparer.OrdinalIgnoreCase)
                .Take(9)
                .OrderBy(x => TokenText(x["date"]), StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var item in items)
            {
                var dateText = TokenText(item["date"]);
                var effectiveSamples = GetInt(item["matched_unique_sn"]);
                var pressureCurveCount = GetInt(item["pressure_curve_files"]);
                var concernCurveCount = GetInt(item["concern_curve_count"]);
                var concernRate = GetDouble(item["concern_curve_rate"]);

                B2BRecentTrendItems.Add(new ProcessDashboardRecentTrendItem
                {
                    DateText = dateText,
                    ConcernRateText = FormatPercent(concernRate),
                    ConcernRateValue = concernRate,
                    ConcernPercentValue = Math.Max(0, Math.Min(100, concernRate)),
                    SampleText = "有效样本 " + FormatCount(effectiveSamples),
                    SampleCount = effectiveSamples,
                    PressureCurveCount = pressureCurveCount,
                    ConcernCurveCount = concernCurveCount,
                    IsRecentWindow = IsDateInTextRange(dateText, recentStart, recentEnd),
                    BarBrush = ResolveRecentTrendBrush(concernRate)
                });
            }

            OnPropertyChanged(nameof(HasB2BRecentTrendItems));
        }

        private void BuildB2BRecentAnomalyItems(JArray anomalies)
        {
            B2BRecentAnomalyItems.Clear();
            B2BTopRecentAnomalyItems.Clear();
            foreach (var item in (anomalies ?? new JArray()).OfType<JObject>())
            {
                var severity = TokenText(item["severity"]);
                var anomaly = new ProcessDashboardRecentAnomalyItem
                {
                    DateText = TokenText(item["date"]),
                    Dimension = TokenText(item["dimension"]),
                    Issue = TokenText(item["issue"]),
                    Severity = severity,
                    CurrentValueText = TokenText(item["current_value"]),
                    BaselineText = TokenText(item["baseline"]),
                    SampleText = TokenText(item["sample"]),
                    FocusObjectText = TokenText(item["focus_object"]),
                    Evidence = TokenText(item["evidence"]),
                    ActionHint = TokenText(item["action_hint"]),
                    SeverityBrush = ResolveAnomalySeverityBrush(severity)
                };

                ApplyAnomalyCardPalette(anomaly);

                foreach (var sample in BuildAnomalySampleEvidenceItems(item["sample_evidence"] as JArray))
                    anomaly.SampleEvidenceItems.Add(sample);

                B2BRecentAnomalyItems.Add(anomaly);
            }

            foreach (var item in B2BRecentAnomalyItems.Take(3))
                B2BTopRecentAnomalyItems.Add(item);

            OnPropertyChanged(nameof(HasB2BRecentAnomalyItems));
            OnPropertyChanged(nameof(HasB2BTopRecentAnomalyItems));
        }

        private static IEnumerable<ProcessDashboardAnomalySampleEvidenceItem> BuildAnomalySampleEvidenceItems(JArray samples)
        {
            foreach (var sample in (samples ?? new JArray()).OfType<JObject>())
            {
                var evidence = new ProcessDashboardAnomalySampleEvidenceItem
                {
                    SourceType = TokenText(sample["type"]),
                    Station = TokenText(sample["station"]),
                    Signal = TokenText(sample["signal"]),
                    ValueText = TokenText(sample["value"]),
                    BaselineText = TokenText(sample["baseline"]),
                    Metric = TokenText(sample["metric"]),
                    JumpAxisText = TokenText(sample["jump_axis"]),
                    JumpPressureText = TokenText(sample["jump_pressure"])
                };

                foreach (var point in (sample["curve_points"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    var axis = GetDouble(point["axis"]);
                    var pressure = GetDouble(point["pressure"]);
                    if (double.IsNaN(axis) || double.IsInfinity(axis) || double.IsNaN(pressure) || double.IsInfinity(pressure))
                        continue;

                    evidence.CurvePoints.Add(new ProcessDashboardCurvePoint
                    {
                        Axis = axis,
                        Pressure = pressure
                    });
                }

                if (!string.IsNullOrWhiteSpace(evidence.Station)
                    || !string.IsNullOrWhiteSpace(evidence.Signal)
                    || !string.IsNullOrWhiteSpace(evidence.ValueText)
                    || evidence.CurvePoints.Count > 0)
                {
                    yield return evidence;
                }
            }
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

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (var value in values ?? Array.Empty<string>())
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }

            return string.Empty;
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
                Count = Math.Max(0, count),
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
            int uniqueSn,
            int activeDates,
            int requestedDates,
            int normalJump,
            int abnormalJump,
            int missingJump,
            int totalJump,
            JObject recentWindow)
        {
            B2BReportInsights.Clear();

            if (recentWindow != null && GetInt(recentWindow["window_active_date_count"]) > 0)
            {
                B2BReportInsights.Add(new ProcessDashboardInsightItem
                {
                    Title = "近期状态",
                    Detail = TokenText(recentWindow["summary"]),
                    AccentBrush = ResolveRecentStatusBrush(TokenText(recentWindow["status_code"]))
                });
            }

            B2BReportInsights.Add(new ProcessDashboardInsightItem
            {
                Title = "有效样本",
                Detail = uniqueSn <= 0
                    ? "当前日期范围未形成有效样本，先补齐出站数据与压力曲线。"
                    : "本次使用 " + FormatCount(uniqueSn) + " 个有效样本，覆盖 "
                        + FormatDateCoverage(activeDates, requestedDates)
                        + "。有效样本指同时具备出站记录和压力曲线的 SN。",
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

        private void BuildB2BBossDashboardItems(
            int uniqueSn,
            int activeDates,
            int requestedDates,
            int normalJump,
            int abnormalJump,
            int missingJump,
            int totalJump)
        {
            B2BBossSignalItems.Clear();
            B2BBossActionItems.Clear();
            B2BBossFocusFactors.Clear();

            var concernCount = abnormalJump + missingJump;
            var anomalyCount = B2BRecentAnomalyItems.Count;
            var rawStatus = string.IsNullOrWhiteSpace(B2BRecentStatusText) || B2BRecentStatusText == "--"
                ? "已完成"
                : B2BRecentStatusText;
            var topAnomaly = B2BRecentAnomalyItems.FirstOrDefault();
            var topFactor = B2BKeyFactorFocusItems.FirstOrDefault();

            if (anomalyCount > 0)
            {
                B2BBossHeadlineText = topFactor == null
                    ? "已识别需优先复核的工艺信号"
                    : topFactor.Factor + " 与近期异常需优先复核";
                B2BBossSubHeadlineText = FirstNonEmpty(
                    BuildBossFactorHeadlineDetail(topFactor),
                    topAnomaly?.Evidence,
                    topAnomaly?.ActionHint,
                    B2BRecentStatusDetailText,
                    "AI 已从近期完整样本中聚合出风险优先级和复核路径。");
            }
            else if (concernCount > 0)
            {
                B2BBossHeadlineText = "压力曲线存在关注信号";
                B2BBossSubHeadlineText = "异常跳变和未出现有效跳变共 "
                    + FormatCount(concernCount)
                    + " 条，建议按日期、工位和曲线样本继续复核。";
            }
            else
            {
                B2BBossHeadlineText = TextContains(rawStatus, "平稳") || TextContains(rawStatus, "稳定")
                    ? "当前工艺状态整体平稳"
                    : "AI 已完成本轮工艺判断";
                B2BBossSubHeadlineText = FirstNonEmpty(
                    BuildBossFactorHeadlineDetail(topFactor),
                    B2BRecentStatusDetailText,
                    "本轮已完成有效样本、压力曲线、过程指标和关键因子的联合分析。");
            }

            B2BBossSignalItems.Add(new ProcessBossSignalItem
            {
                Title = "风险关注",
                Value = anomalyCount > 0 ? FormatCount(anomalyCount) + " 项" : "未突出",
                Detail = anomalyCount > 0
                    ? FirstNonEmpty(topAnomaly?.Issue, topAnomaly?.Evidence, "近期存在可展开复核的风险项。")
                    : "近期完整样本未形成高优先级异常榜。",
                DetailTag = "risk_focus",
                AccentBrush = anomalyCount > 0 ? topAnomaly.SeverityBrush : CreateBrush("#10B981"),
                BackgroundBrush = CreateBrush(anomalyCount > 0 ? "#FEF2F2" : "#ECFDF5"),
                BorderBrush = CreateBrush(anomalyCount > 0 ? "#FCA5A5" : "#A7F3D0"),
                IconGeometry = CreateIconGeometry(B2BSignalRiskIconData)
            });

            B2BBossSignalItems.Add(new ProcessBossSignalItem
            {
                Title = "可信样本",
                Value = FormatCount(uniqueSn),
                Detail = "覆盖 " + FormatDateCoverage(activeDates, requestedDates) + "，只统计出站记录和压力曲线均可对齐的 SN。",
                DetailTag = "sample_coverage",
                AccentBrush = CreateBrush("#2563EB"),
                BackgroundBrush = CreateBrush("#EFF6FF"),
                BorderBrush = CreateBrush("#BFDBFE"),
                IconGeometry = CreateIconGeometry(B2BSignalSampleIconData)
            });

            B2BBossSignalItems.Add(new ProcessBossSignalItem
            {
                Title = "关键因子",
                Value = B2BKeyFactorFocusItems.Count > 0
                    ? FormatCount(B2BKeyFactorFocusItems.Count) + " 个关注项"
                    : "待展开",
                Detail = topFactor == null
                    ? "当前未形成可展开的关键因子证据，仍可从曲线结构和过程指标复盘。"
                    : topFactor.Factor + " · " + FirstNonEmpty(topFactor.EvidenceText, topFactor.DataSummaryText),
                DetailTag = "key_factors",
                AccentBrush = topFactor?.HeatBrush ?? CreateBrush("#0F766E"),
                BackgroundBrush = CreateBrush("#F0FDFA"),
                BorderBrush = CreateBrush("#99F6E4"),
                IconGeometry = CreateIconGeometry(B2BSignalFactorIconData)
            });

            foreach (var factor in B2BKeyFactorFocusItems)
                B2BBossFocusFactors.Add(factor);

            var step = 1;
            foreach (var anomaly in B2BTopRecentAnomalyItems.Take(3))
            {
                B2BBossActionItems.Add(new ProcessBossActionItem
                {
                    StepText = step.ToString(CultureInfo.InvariantCulture),
                    Title = anomaly.Issue,
                    Detail = FirstNonEmpty(anomaly.ActionHint, BuildRecentAnomalyFocusText(anomaly), anomaly.Evidence),
                    MetaText = anomaly.DateText + " · " + anomaly.Severity,
                    AccentBrush = anomaly.SeverityBrush,
                    BackgroundBrush = anomaly.CardBackgroundBrush,
                    BorderBrush = anomaly.CardBorderBrush,
                    SourceItem = anomaly
                });
                step++;
            }

            foreach (var factor in B2BKeyFactorFocusItems.Take(Math.Max(0, 3 - B2BBossActionItems.Count)))
            {
                B2BBossActionItems.Add(new ProcessBossActionItem
                {
                    StepText = step.ToString(CultureInfo.InvariantCulture),
                    Title = factor.Factor,
                    Detail = BuildFactorBossActionDetail(factor),
                    MetaText = FirstNonEmpty(factor.DataSummaryText, factor.HeatText),
                    AccentBrush = factor.HeatBrush,
                    BackgroundBrush = CreateBrush("#F8FAFC"),
                    BorderBrush = CreateBrush("#CBD5E1"),
                    SourceItem = factor
                });
                step++;
            }

            if (B2BBossActionItems.Count == 0)
            {
                B2BBossActionItems.Add(new ProcessBossActionItem
                {
                    StepText = "1",
                    Title = "保持当前稳定基线",
                    Detail = "本轮未形成高优先风险项，可把当前周期作为后续异常对比基线。",
                    MetaText = totalJump > 0
                        ? "正常跳变 " + FormatPercent(normalJump * 100.0 / totalJump)
                        : "等待更多曲线样本",
                    AccentBrush = CreateBrush("#10B981"),
                    BackgroundBrush = CreateBrush("#F0FDF4"),
                    BorderBrush = CreateBrush("#86EFAC"),
                    SourceItem = null
                });
            }
        }

        private void OpenB2BDashboardDetail_Click(object sender, MouseButtonEventArgs e)
        {
            var tag = (sender as FrameworkElement)?.Tag as string;
            if (string.Equals(tag, "risk_focus", StringComparison.OrdinalIgnoreCase))
            {
                ShowRiskFocusDetailWindow();
                e.Handled = true;
                return;
            }

            if (string.Equals(tag, "key_factors", StringComparison.OrdinalIgnoreCase))
            {
                ShowKeyFactorsDetailWindow();
                e.Handled = true;
                return;
            }

            if (string.Equals(tag, "sample_coverage", StringComparison.OrdinalIgnoreCase))
            {
                ShowSampleCoverageDetailWindow();
                e.Handled = true;
                return;
            }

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

        private void OpenB2BComparisonDashboardDetail_Click(object sender, MouseButtonEventArgs e)
        {
            var tag = (sender as FrameworkElement)?.Tag as string;
            ShowB2BDashboardDrilldown(BuildB2BComparisonCardDataPoint(tag));
            e.Handled = true;
        }

        private void OpenB2BComparisonItemDetail_Click(object sender, MouseButtonEventArgs e)
        {
            ShowB2BDashboardDrilldown(BuildB2BComparisonItemDataPoint((sender as FrameworkElement)?.DataContext));
            e.Handled = true;
        }

        private ReportChartDataPoint BuildB2BComparisonCardDataPoint(string tag)
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = string.Equals(tag, "data_quality", StringComparison.OrdinalIgnoreCase)
                    ? "多设备数据质量"
                    : "多设备对比总览",
                Summary = B2BComparisonHeadlineText + "。 " + B2BComparisonSubHeadlineText,
                SuppressCoreJudgement = true,
                SuppressAiAnalysis = true,
                Metrics = B2BComparisonMachineItems
                    .Select(x => CreateMetric(x.MachineName, x.ConcernRateText, x.AccentBrush, x.StatusText))
                    .ToList(),
                DetailSections = new List<ReportChartDetailSection>
                {
                    CreateDetailSection(
                        "对比口径",
                        "日期口径采用并集；设备内部按出站记录与压力曲线均存在的 SN 样本建模。",
                        CreateDetailItem("范围", GetEffectiveRangeText(), CreateBrush("#2563EB")),
                        CreateDetailItem("设备数", FormatCount(B2BComparisonMachineItems.Count), CreateBrush("#0F766E")),
                        CreateDetailItem("可读设备", FormatCount(B2BComparisonMachineItems.Count(x => string.Equals(x.StatusCode, "ready", StringComparison.OrdinalIgnoreCase))), CreateBrush("#10B981"))),
                    CreateDetailSection(
                        "数据质量",
                        B2BComparisonDataQualityItems.Count == 0 ? "未形成额外数据质量提示。" : "存在需要先确认的数据质量提示。",
                        CreateDetailItem("提示项", FormatCount(B2BComparisonDataQualityItems.Count), B2BComparisonDataQualityItems.Count == 0 ? CreateBrush("#10B981") : CreateBrush("#F59E0B")))
                },
                DetailTable = BuildB2BComparisonOverviewTable()
            };
        }

        private ReportChartDataPoint BuildB2BComparisonItemDataPoint(object item)
        {
            var machine = item as ProcessMachineComparisonMachineItem;
            if (machine != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "设备概览 · " + machine.MachineName,
                    Summary = machine.MachineName + " 当前状态：" + machine.StatusText + "，关注率 " + machine.ConcernRateText + "。",
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    Metrics = new List<ReportChartMetricItem>
                    {
                        CreateMetric("关注率", machine.ConcernRateText, machine.AccentBrush),
                        CreateMetric("有效SN", machine.UniqueSnText, machine.AccentBrush),
                        CreateMetric("有效日期", machine.ActiveDateText, machine.AccentBrush),
                        CreateMetric("曲线文件", machine.PressureCurveText, machine.AccentBrush)
                    },
                    DetailSections = new List<ReportChartDetailSection>
                    {
                        CreateDetailSection(
                            "设备口径",
                            "该设备槽位直接读取所选日期结构根目录。",
                            CreateDetailItem("角色", machine.RoleText, machine.AccentBrush),
                            CreateDetailItem("路径标识", machine.RootPathLabel, machine.AccentBrush),
                            CreateDetailItem("数据状态", machine.StatusText, machine.AccentBrush))
                    }
                };
            }

            var ranking = item as ProcessMachineComparisonRankingItem;
            if (ranking != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "设备排行 · " + ranking.MachineName,
                    Summary = ranking.MachineName + " 压力曲线关注率 " + ranking.ConcernRateText + "，相对基准 " + ranking.DeltaText + "。",
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    DetailSections = new List<ReportChartDetailSection>
                    {
                        CreateDetailSection(
                            "排行拆解",
                            "排行按设备周期关注率从高到低排列。",
                            CreateDetailItem("排行", ranking.RankText, ranking.AccentBrush),
                            CreateDetailItem("关注率", ranking.ConcernRateText, ranking.AccentBrush),
                            CreateDetailItem("相对基准", ranking.DeltaText, ranking.AccentBrush),
                            CreateDetailItem("曲线数", ranking.PressureCurveText, ranking.AccentBrush))
                    }
                };
            }

            var trend = item as ProcessMachineComparisonDailyTrendItem;
            if (trend != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "日期趋势 · " + trend.DateText + " · " + trend.MachineName,
                    Summary = trend.HasData ? "该日期关注率 " + trend.ConcernRateText + "，样本 " + trend.SampleText + "。" : "该设备在该日期缺少可对比数据。",
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    DetailSections = new List<ReportChartDetailSection>
                    {
                        CreateDetailSection(
                            "日期拆解",
                            "日期并集下逐设备展示，有数据与缺数据分开呈现。",
                            CreateDetailItem("日期", trend.DateText, trend.AccentBrush),
                            CreateDetailItem("设备", trend.MachineName, trend.AccentBrush),
                            CreateDetailItem("关注率", trend.ConcernRateText, trend.AccentBrush),
                            CreateDetailItem("样本", trend.SampleText, trend.AccentBrush))
                    }
                };
            }

            var jump = item as ProcessMachineComparisonJumpItem;
            if (jump != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "跳变结构 · " + jump.MachineName,
                    Summary = jump.MachineName + " 关注曲线 " + jump.ConcernText + "，关注率 " + jump.ConcernRateText + "。",
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    DetailSections = new List<ReportChartDetailSection>
                    {
                        CreateDetailSection(
                            "跳变拆解",
                            "关注曲线包含异常跳变和未出现有效跳变。",
                            CreateDetailItem("正常跳变", jump.NormalText, CreateBrush("#10B981")),
                            CreateDetailItem("关注曲线", jump.ConcernText, jump.AccentBrush),
                            CreateDetailItem("未出现有效跳变", jump.MissingText, CreateBrush("#DC2626")),
                            CreateDetailItem("关注率", jump.ConcernRateText, jump.AccentBrush))
                    }
                };
            }

            var metric = item as ProcessMachineComparisonMetricDifferenceItem;
            if (metric != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "指标差异 · " + metric.Metric,
                    Summary = metric.MachineName + " 的 " + metric.Metric + " 中位数相对基准 " + metric.RelativeDeltaText + "。",
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    DetailSections = new List<ReportChartDetailSection>
                    {
                        CreateDetailSection(
                            "指标拆解",
                            "仅比较基准设备和对比设备共有且样本充足的同名指标。",
                            CreateDetailItem("设备", metric.MachineName, metric.AccentBrush),
                            CreateDetailItem("类别", metric.Category, metric.AccentBrush),
                            CreateDetailItem("基准中位数", metric.BaselineMedianText, CreateBrush("#64748B")),
                            CreateDetailItem("对比中位数", metric.CompareMedianText, metric.AccentBrush),
                            CreateDetailItem("中位差", metric.DeltaText, metric.AccentBrush),
                            CreateDetailItem("相对差异", metric.RelativeDeltaText, metric.AccentBrush))
                    }
                };
            }

            var quality = item as ProcessMachineComparisonDataQualityItem;
            if (quality != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "数据质量 · " + quality.Message,
                    Summary = quality.Detail,
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    DetailSections = new List<ReportChartDetailSection>
                    {
                        CreateDetailSection(
                            "质量提示",
                            "缺数据只作为数据质量问题呈现，不直接判定为设备异常。",
                            CreateDetailItem("设备", quality.MachineName, quality.AccentBrush),
                            CreateDetailItem("提示", quality.Message, quality.AccentBrush),
                            CreateDetailItem("说明", quality.Detail, quality.AccentBrush))
                    }
                };
            }

            return BuildB2BComparisonCardDataPoint("overview");
        }

        private DataTable BuildB2BComparisonOverviewTable()
        {
            var table = new DataTable();
            table.Columns.Add("设备");
            table.Columns.Add("角色");
            table.Columns.Add("状态");
            table.Columns.Add("有效SN");
            table.Columns.Add("有效日期");
            table.Columns.Add("曲线文件");
            table.Columns.Add("关注率");

            foreach (var item in B2BComparisonMachineItems)
            {
                table.Rows.Add(
                    item.MachineName,
                    item.RoleText,
                    item.StatusText,
                    item.UniqueSnText,
                    item.ActiveDateText,
                    item.PressureCurveText,
                    item.ConcernRateText);
            }

            return table;
        }

        private ReportChartDataPoint BuildB2BDashboardCardDataPoint(string tag)
        {
            switch (tag ?? string.Empty)
            {
                case "ai_judgement":
                    return BuildAiJudgementDataPoint();
                case "risk_focus":
                    return BuildRiskFocusDataPoint();
                case "sample_coverage":
                    return BuildSampleCoverageDataPoint();
                case "recent_status":
                    return BuildRecentStatusDataPoint();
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
            var bossAction = item as ProcessBossActionItem;
            if (bossAction != null)
            {
                if (bossAction.SourceItem != null && !ReferenceEquals(bossAction.SourceItem, bossAction))
                    return BuildB2BDashboardItemDataPoint(bossAction.SourceItem);

                return BuildDashboardOverviewDataPoint();
            }

            var recentTrend = item as ProcessDashboardRecentTrendItem;
            if (recentTrend != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "近期趋势 · " + recentTrend.DateText,
                    Summary = string.Empty,
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    DetailSections = new List<ReportChartDetailSection>
                    {
                        CreateDetailSection(
                            "数据拆解",
                            "该日期进入趋势的样本均已完成出站记录和压力曲线对齐。",
                            CreateDetailItem("日期", recentTrend.DateText, recentTrend.BarBrush),
                            CreateDetailItem("压力曲线关注率", recentTrend.ConcernRateText, recentTrend.BarBrush),
                            CreateDetailItem("样本量", recentTrend.SampleText, recentTrend.BarBrush)),
                        CreateDetailSection(
                            "统计口径",
                            "关注率来自异常跳变和未出现有效跳变两类曲线信号，用于观察近期生产趋势。",
                            CreateDetailItem("趋势窗口", recentTrend.IsRecentWindow ? "属于最近完整生产日窗口" : "属于历史对照日期", recentTrend.BarBrush),
                            CreateDetailItem("关注曲线", FormatCount(recentTrend.ConcernCurveCount) + " / " + FormatCount(recentTrend.PressureCurveCount), recentTrend.BarBrush))
                    }
                };
            }

            var recentAnomaly = item as ProcessDashboardRecentAnomalyItem;
            if (recentAnomaly != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "近期异常 · " + recentAnomaly.Issue,
                    Summary = string.Empty,
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    EvidenceItems = BuildRecentAnomalyEvidenceItems(recentAnomaly),
                    DetailSections = BuildRecentAnomalyDetailSections(recentAnomaly)
                };
            }

            var jump = item as ProcessDashboardJumpItem;
            if (jump != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "压力曲线跳变 · " + jump.Name,
                    Summary = string.Empty,
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    EvidenceItems = BuildJumpItemEvidenceItems(jump),
                    DetailSections = BuildJumpItemDetailSections(jump)
                };
            }

            var metric = item as ProcessDashboardMetricItem;
            if (metric != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "过程指标波动 · " + metric.Metric,
                    Summary = string.Empty,
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    EvidenceItems = BuildMetricItemEvidenceItems(metric),
                    DetailSections = BuildMetricItemDetailSections(metric)
                };
            }

            var insight = item as ProcessDashboardInsightItem;
            if (insight != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = insight.Title,
                    Summary = string.Empty,
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    DetailSections = BuildInsightDetailSections(insight)
                };
            }

            var factor = item as ProcessFactorItem;
            if (factor != null)
            {
                return new ReportChartDataPoint
                {
                    Label = B2BReportScopeText,
                    DetailTitle = "AI 关键判断 · " + factor.Factor,
                    Summary = string.Empty,
                    SuppressCoreJudgement = true,
                    SuppressAiAnalysis = true,
                    EvidenceItems = BuildFactorDetailEvidenceItems(factor),
                    DetailSections = BuildFactorDetailSections(factor)
                };
            }

            return BuildDashboardOverviewDataPoint();
        }

        private ReportChartDataPoint BuildKeyFactorsDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "关键因子关注项",
                Summary = B2BKeyFactorFocusItems.Count > 0
                    ? "本轮共形成 "
                        + FormatCount(B2BKeyFactorFocusItems.Count)
                        + " 个关键因子关注项，下面列出每个关注项和对应数据证据。"
                    : "当前未形成可展开的关键因子关注项，仍可从曲线结构和过程指标复盘。",
                SuppressCoreJudgement = true,
                SuppressAiAnalysis = true,
                Metrics = B2BKeyFactorFocusItems
                    .Select(x => CreateMetric(x.Factor, x.DataSummaryText, x.HeatBrush))
                    .ToList(),
                EvidenceItems = BuildKeyFactorsEvidenceItems(),
                DetailSections = BuildKeyFactorsDetailSections(),
                DetailTable = BuildKeyFactorDetailTable()
            };
        }

        private List<ReportChartDetailSection> BuildRecentAnomalyDetailSections(ProcessDashboardRecentAnomalyItem anomaly)
        {
            if (anomaly == null)
                return new List<ReportChartDetailSection>();

            var focusBreakdownText = BuildRecentAnomalyFocusBreakdownText(anomaly);
            var statisticEvidenceText = BuildRecentAnomalyStatisticEvidenceText(anomaly, focusBreakdownText);
            var sections = new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "数据拆解",
                    "这张小卡片来自完整对齐样本的本地统计，重点看发生日期、异常对象、当前值、样本量和全周期基线差异。",
                    CreateDetailItem("发生日期", anomaly.DateText, anomaly.SeverityBrush),
                    CreateDetailItem("异常维度", anomaly.Dimension, anomaly.SeverityBrush),
                    CreateDetailItem("异常项", anomaly.Issue, anomaly.SeverityBrush),
                    CreateDetailItem("风险等级", anomaly.Severity, anomaly.SeverityBrush),
                    CreateDetailItem("当前值", string.IsNullOrWhiteSpace(anomaly.CurrentValueText) ? anomaly.Evidence : anomaly.CurrentValueText, anomaly.SeverityBrush),
                    CreateDetailItem("全周期基线", anomaly.BaselineText, anomaly.SeverityBrush),
                    CreateDetailItem("样本量", anomaly.SampleText, anomaly.SeverityBrush),
                    CreateDetailItem("关注对象", FirstNonEmpty(focusBreakdownText, anomaly.FocusObjectText), anomaly.SeverityBrush),
                    CreateDetailItem("统计依据", statisticEvidenceText, anomaly.SeverityBrush))
            };

            return sections;
        }

        private static string BuildRecentAnomalyFocusBreakdownText(ProcessDashboardRecentAnomalyItem anomaly)
        {
            if (anomaly == null || anomaly.SampleEvidenceItems.Count == 0)
                return string.Empty;

            var pressureSamples = anomaly.SampleEvidenceItems
                .Where(x => string.Equals(x.SourceType, "pressure_curve", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (pressureSamples.Count > 0)
                return BuildStationCountText(pressureSamples.Select(x => x.Station));

            return BuildStationCountText(anomaly.SampleEvidenceItems.Select(x => x.Station));
        }

        private static string BuildRecentAnomalyStatisticEvidenceText(
            ProcessDashboardRecentAnomalyItem anomaly,
            string focusBreakdownText)
        {
            if (anomaly == null)
                return string.Empty;

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(anomaly.Evidence))
                parts.Add(anomaly.Evidence.Trim());
            if (!string.IsNullOrWhiteSpace(focusBreakdownText)
                && (anomaly.Evidence ?? string.Empty).IndexOf(focusBreakdownText, StringComparison.OrdinalIgnoreCase) < 0)
                parts.Add("关注对象分布：" + focusBreakdownText + "。");

            return string.Join(" ", parts);
        }

        private static string BuildStationCountText(IEnumerable<string> stations)
        {
            var groups = (stations ?? Enumerable.Empty<string>())
                .Select(NormalizeEvidenceStationName)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Key + " " + x.Count().ToString(CultureInfo.InvariantCulture) + " 条")
                .ToList();

            return groups.Count == 0 ? string.Empty : string.Join("，", groups);
        }

        private static IList<ReportChartEvidenceItem> BuildRecentAnomalyEvidenceItems(ProcessDashboardRecentAnomalyItem anomaly)
        {
            var result = new List<ReportChartEvidenceItem>();
            if (anomaly == null || anomaly.SampleEvidenceItems.Count == 0)
                return result;

            var pressureSamples = anomaly.SampleEvidenceItems
                .Where(x => string.Equals(x.SourceType, "pressure_curve", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (pressureSamples.Count > 0)
            {
                result.Add(new ReportChartEvidenceItem
                {
                    Kind = "pressure_anomaly_samples",
                    Title = "异常样本清单",
                    Summary = "列出本异常命中的全部压力曲线样本；标记列用于区分异常跳变和未出现有效跳变。",
                    Signal = anomaly.Issue,
                    AccentBrush = anomaly.SeverityBrush,
                    Rows = pressureSamples
                        .Select((x, index) => new ReportChartEvidenceRow
                        {
                            Sample = "样本 " + (index + 1).ToString(CultureInfo.InvariantCulture),
                            Station = FormatEvidenceStation(x.Station),
                            Signal = x.Signal,
                            Value = BuildPressureSampleValueText(x),
                            Baseline = BuildPressureSampleBaselineText(x),
                            MarkerText = string.IsNullOrWhiteSpace(x.Signal) ? "异常样本" : x.Signal,
                            MarkerBrush = anomaly.SeverityBrush,
                            JumpAxis = TryParseNullableDouble(x.JumpAxisText),
                            JumpPressure = TryParseNullableDouble(x.JumpPressureText),
                            CurvePoints = x.CurvePoints
                                .Select(p => new ReportChartEvidencePoint
                                {
                                    Axis = p.Axis,
                                    Pressure = p.Pressure
                                })
                                .ToList()
                        })
                        .ToList()
                });
            }

            var metricSamples = anomaly.SampleEvidenceItems
                .Where(x => string.Equals(x.SourceType, "process_metric", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (metricSamples.Count > 0)
            {
                result.Add(new ReportChartEvidenceItem
                {
                    Kind = "metric_samples",
                    Title = "偏离样本数据",
                    Summary = "列出本异常命中的全部偏离样本，避免把样本数据读成日志字段。",
                    Signal = anomaly.Issue,
                    AccentBrush = anomaly.SeverityBrush,
                    Rows = metricSamples
                        .Select((x, index) => new ReportChartEvidenceRow
                        {
                            Sample = "样本 " + (index + 1).ToString(CultureInfo.InvariantCulture),
                            Station = FormatEvidenceStation(x.Station),
                            Signal = string.IsNullOrWhiteSpace(x.Metric) ? x.Signal : x.Metric,
                            Value = x.ValueText,
                            Baseline = x.BaselineText,
                            MarkerText = "异常偏离",
                            MarkerBrush = anomaly.SeverityBrush
                        })
                        .ToList()
                });
            }

            return result;
        }

        private static string BuildPressureSampleValueText(ProcessDashboardAnomalySampleEvidenceItem sample)
        {
            if (sample == null)
                return string.Empty;

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(sample.ValueText))
                parts.Add(sample.ValueText);
            if (!string.IsNullOrWhiteSpace(sample.JumpAxisText) && !string.IsNullOrWhiteSpace(sample.JumpPressureText))
                parts.Add("跳变点 " + sample.JumpAxisText + " / " + sample.JumpPressureText);

            return string.Join("；", parts.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        private static string BuildPressureSampleBaselineText(ProcessDashboardAnomalySampleEvidenceItem sample)
        {
            if (sample == null)
                return string.Empty;

            if (TextContains(sample.Signal, "未出现有效跳变"))
                return "未识别到有效跳变点";

            return string.IsNullOrWhiteSpace(sample.BaselineText)
                ? "按跳变规则标记"
                : sample.BaselineText;
        }

        private static string FormatEvidenceStation(string station)
        {
            var text = NormalizeEvidenceStationName(station);
            return string.IsNullOrWhiteSpace(text) || string.Equals(text, "未知工位", StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : "工位 " + text;
        }

        private static string NormalizeEvidenceStationName(string station)
        {
            var text = (station ?? string.Empty).Trim();
            return string.IsNullOrWhiteSpace(text) || string.Equals(text, "unknown", StringComparison.OrdinalIgnoreCase)
                ? "未知工位"
                : text;
        }

        private static double? TryParseNullableDouble(string text)
        {
            double value;
            return double.TryParse((text ?? string.Empty).Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                ? (double?)value
                : null;
        }

        private List<ReportChartDetailSection> BuildJumpItemDetailSections(ProcessDashboardJumpItem jump)
        {
            if (jump == null)
                return new List<ReportChartDetailSection>();

            return new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "分类读数",
                    "展示当前周期内该类压力曲线形态的数量和占比。",
                    CreateDetailItem("跳变类型", jump.Name, jump.BarBrush),
                    CreateDetailItem("曲线数量", jump.CountText, jump.BarBrush),
                    CreateDetailItem("周期占比", jump.PercentText, jump.BarBrush)),
                CreateDetailSection(
                    "工程含义",
                    ResolveJumpMeaning(jump.Name),
                    CreateDetailItem("解读口径", BuildJumpReadingHint(jump.Name), jump.BarBrush)),
                BuildRelatedAnomalySection(
                    "关联异常",
                    "列出近期异常中与该跳变类型相关的实际命中项。",
                    TextContains(jump.Name, "正常")
                        ? Enumerable.Empty<ProcessDashboardRecentAnomalyItem>()
                        : B2BRecentAnomalyItems.Where(x => TextContains(x.Issue, jump.Name) || TextContains(x.Dimension, "压力") || TextContains(x.Issue, "跳变")),
                    CreateBrush("#DC2626"))
            };
        }

        private List<ReportChartDetailSection> BuildMetricItemDetailSections(ProcessDashboardMetricItem metric)
        {
            if (metric == null)
                return new List<ReportChartDetailSection>();

            return new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "读数口径",
                    BuildProcessMetricMeaning(metric),
                    CreateDetailItem("指标", metric.Metric, metric.BarBrush),
                    CreateDetailItem("类别", metric.Category, metric.BarBrush),
                    CreateDetailItem("多数样本范围", metric.RangeText, metric.BarBrush),
                    CreateDetailItem("中位数", metric.MedianText, metric.BarBrush),
                    CreateDetailItem("波动对比值", FormatPercent(metric.PercentValue), metric.BarBrush)),
                BuildRelatedAnomalySection(
                    "关联异常",
                    "列出近期异常中与该过程指标同名或同类别相关的实际命中项。",
                    B2BRecentAnomalyItems.Where(x =>
                        TextContains(x.Issue, metric.Metric)
                        || TextContains(x.FocusObjectText, metric.Metric)
                        || TextContains(x.Dimension, metric.Category)),
                    metric.BarBrush)
            };
        }

        private List<ReportChartDetailSection> BuildInsightDetailSections(ProcessDashboardInsightItem insight)
        {
            if (insight == null)
                return new List<ReportChartDetailSection>();

            return new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "数据来源",
                    "这条结论来自当前看板已经计算出的样本覆盖、曲线结构、近期趋势或指标波动。",
                    CreateDetailItem("结论项", insight.Title, insight.AccentBrush),
                    CreateDetailItem("结论内容", insight.Detail, insight.AccentBrush))
            };
        }

        private List<ReportChartDetailSection> BuildFactorDetailSections(ProcessFactorItem factor)
        {
            if (factor == null)
                return new List<ReportChartDetailSection>();

            var sections = new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "数据拆解",
                    string.IsNullOrWhiteSpace(factor.EvidenceText)
                        ? "当前文件暂未形成该关注项的直接数据证据。"
                        : factor.EvidenceText,
                    CreateDetailItem("关注项", factor.Factor, factor.HeatBrush),
                    CreateDetailItem("关注等级", factor.HeatText, factor.HeatBrush),
                    CreateDetailItem("关联信号", factor.DataSummaryText, factor.HeatBrush))
            };

            if (factor.EvidenceItems.Count > 0)
            {
                sections.Add(new ReportChartDetailSection
                {
                    Title = "证据清单",
                    Summary = "列出当前关注项命中的全部直接证据；点击单条证据可进入第三级明细页。",
                    Items = factor.EvidenceItems
                        .Select((x, index) =>
                        {
                            var item = CreateDetailItem(
                                FormatListIndex(index) + " " + BuildFactorEvidenceTitle(x),
                                BuildFactorEvidenceSummary(x),
                                factor.HeatBrush);
                            item.DrilldownDataPoint = BuildFactorEvidenceDataPoint(factor, x, index);
                            return item;
                        })
                        .ToList()
                });
            }

            if (factor.HasBackground)
            {
                sections.Add(CreateDetailSection(
                    "读数口径",
                    "来自关键因子背景表，用来解释该因子的工程含义和正常/异常表现。",
                    CreateDetailItem("管控标准", FirstNonEmpty(factor.BackgroundControlStandard, factor.ControlStandard), factor.HeatBrush),
                    CreateDetailItem("因子含义", factor.BackgroundMeaning, factor.HeatBrush),
                    CreateDetailItem("正常表现", factor.BackgroundNormalReading, factor.HeatBrush),
                    CreateDetailItem("异常表现", factor.BackgroundAbnormalReading, factor.HeatBrush),
                    CreateDetailItem("变化含义", factor.BackgroundDirectionMeaning, factor.HeatBrush)));
            }

            return sections;
        }

        private IList<ReportChartEvidenceItem> BuildFactorDetailEvidenceItems(ProcessFactorItem factor)
        {
            var result = new List<ReportChartEvidenceItem>();
            if (factor == null || factor.EvidenceItems.Count == 0)
                return result;

            var sourceGroups = factor.EvidenceItems
                .GroupBy(x => FirstNonEmpty(x.Source, "未分类"), StringComparer.OrdinalIgnoreCase)
                .Select(x => new
                {
                    Source = x.Key,
                    Count = x.Count()
                })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Source, StringComparer.OrdinalIgnoreCase)
                .ToList();

            result.Add(new ReportChartEvidenceItem
            {
                Kind = "factor_evidence_source_bar",
                Title = "证据来源分布",
                Summary = "按当前关注项命中的数据来源统计数量；柱越高，说明该来源对本因子的解释更集中。",
                Signal = factor.Factor,
                ValueText = FormatCount(factor.EvidenceItems.Count) + " 组证据",
                BaselineText = factor.DataSummaryText,
                AccentBrush = factor.HeatBrush,
                PreferChartOnly = true,
                Bars = sourceGroups
                    .Select(x => new ReportChartEvidenceBar
                    {
                        Label = TrimBarLabel(x.Source),
                        Value = x.Count,
                        ValueText = FormatCount(x.Count) + "组",
                        MetaText = x.Source,
                        BadgeText = "来源",
                        Fill = factor.HeatBrush
                    })
                    .ToList()
            });

            result.Add(new ReportChartEvidenceItem
            {
                Kind = "factor_evidence_rows",
                Title = "证据明细清单",
                Summary = "把当前关注项命中的证据逐条列出，便于继续打开单条证据看读数拆解。",
                Signal = factor.Factor,
                ValueText = FormatCount(factor.EvidenceItems.Count) + " 组证据",
                BaselineText = FirstNonEmpty(factor.EvidenceText, factor.DataSummaryText),
                AccentBrush = factor.HeatBrush,
                Rows = factor.EvidenceItems
                    .Select((x, index) => new ReportChartEvidenceRow
                    {
                        Sample = "证据 " + (index + 1).ToString(CultureInfo.InvariantCulture),
                        Station = FirstNonEmpty(x.Source, "未分类"),
                        Signal = x.Name,
                        Value = x.Value,
                        Baseline = x.Detail,
                        MarkerText = factor.HeatText,
                        MarkerBrush = factor.HeatBrush
                    })
                    .ToList()
            });

            return result;
        }

        private ReportChartDataPoint BuildFactorEvidenceDataPoint(
            ProcessFactorItem factor,
            ProcessFactorEvidenceItem evidence,
            int zeroBasedIndex)
        {
            factor = factor ?? new ProcessFactorItem();
            evidence = evidence ?? new ProcessFactorEvidenceItem();
            var brush = factor.HeatBrush ?? CreateBrush("#2563EB");
            var sections = new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "数据拆解",
                    "这里展开的是上一层证据清单中的单条证据，重点看来源、证据项、读数和值域说明。",
                    CreateDetailItem("所属因子", factor.Factor, brush),
                    CreateDetailItem("证据序号", FormatListIndex(zeroBasedIndex), brush),
                    CreateDetailItem("数据来源", evidence.Source, brush),
                    CreateDetailItem("证据项", evidence.Name, brush),
                    CreateDetailItem("读数", evidence.Value, brush),
                    CreateDetailItem("说明", evidence.Detail, brush))
            };

            if (factor.HasBackground)
            {
                sections.Add(CreateDetailSection(
                    "因子背景",
                    "用背景口径解释这条证据为什么会归到该关键因子下。",
                    CreateDetailItem("工程含义", factor.BackgroundMeaning, brush),
                    CreateDetailItem("重要性", factor.BackgroundImportance, brush),
                    CreateDetailItem("正常表现", factor.BackgroundNormalReading, brush),
                    CreateDetailItem("异常表现", factor.BackgroundAbnormalReading, brush)));
            }

            sections.Add(BuildRelatedAnomalySection(
                "关联近期异常",
                "按因子名称、证据名称、数据来源与近期异常字段做文本匹配，列出可继续展开的异常项。",
                B2BRecentAnomalyItems.Where(x => IsRelatedToFactorEvidence(factor, evidence, x)),
                brush));

            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "证据明细 · " + BuildFactorEvidenceTitle(evidence),
                Summary = string.Empty,
                SuppressCoreJudgement = true,
                SuppressAiAnalysis = true,
                EvidenceItems = BuildSingleFactorEvidenceItems(factor, evidence),
                DetailSections = sections
            };
        }

        private IList<ReportChartEvidenceItem> BuildSingleFactorEvidenceItems(
            ProcessFactorItem factor,
            ProcessFactorEvidenceItem evidence)
        {
            var result = new List<ReportChartEvidenceItem>();
            var brush = factor?.HeatBrush ?? CreateBrush("#2563EB");
            var bars = BuildFactorEvidenceNumericBars(evidence, brush);
            if (bars.Count > 0)
            {
                result.Add(new ReportChartEvidenceItem
                {
                    Kind = "factor_single_evidence_bar",
                    Title = "证据读数拆解",
                    Summary = "从该条证据文本中提取可量化读数，用柱状图展示样本量、曲线量、跳变结构或范围读数。",
                    Signal = evidence?.Name ?? string.Empty,
                    ValueText = evidence?.Value ?? string.Empty,
                    BaselineText = evidence?.Detail ?? string.Empty,
                    AccentBrush = brush,
                    PreferChartOnly = true,
                    Bars = bars
                });
            }

            result.Add(new ReportChartEvidenceItem
            {
                Kind = "factor_single_evidence_row",
                Title = "原始证据文本",
                Summary = "保留该证据的来源、名称、读数和说明，便于和上方图形互相核对。",
                Signal = factor?.Factor ?? string.Empty,
                ValueText = evidence?.Value ?? string.Empty,
                BaselineText = evidence?.Detail ?? string.Empty,
                AccentBrush = brush,
                Rows = new List<ReportChartEvidenceRow>
                {
                    new ReportChartEvidenceRow
                    {
                        Sample = "证据",
                        Station = FirstNonEmpty(evidence?.Source, "未分类"),
                        Signal = evidence?.Name ?? string.Empty,
                        Value = evidence?.Value ?? string.Empty,
                        Baseline = evidence?.Detail ?? string.Empty,
                        MarkerText = factor?.HeatText ?? string.Empty,
                        MarkerBrush = brush
                    }
                }
            });

            return result;
        }

        private static List<ReportChartEvidenceBar> BuildFactorEvidenceNumericBars(
            ProcessFactorEvidenceItem evidence,
            Brush brush)
        {
            var bars = new List<ReportChartEvidenceBar>();
            var value = evidence?.Value ?? string.Empty;
            var detail = evidence?.Detail ?? string.Empty;

            AddMatchedNumberBar(bars, value, @"([\d,]+)\s*项", "指标项", "数量", brush);
            AddMatchedNumberBar(bars, value, @"样本\s*([\d,]+)", "样本", "数量", brush);
            AddMatchedNumberBar(bars, value, @"([\d,]+)\s*条曲线", "曲线", "数量", brush);
            AddMatchedNumberBar(bars, detail, @"样本\s*([\d,]+)", "样本", "数量", brush);
            AddMatchedNumberBar(bars, detail, @"正常\s*([\d,]+)", "正常", "跳变结构", brush);
            AddMatchedNumberBar(bars, detail, @"异常\s*([\d,]+)", "异常", "跳变结构", CreateBrush("#DC2626"));
            AddMatchedNumberBar(bars, detail, @"未跳变\s*([\d,]+)", "未跳变", "跳变结构", CreateBrush("#F59E0B"));
            AddMatchedNumberBar(bars, detail, @"中位\s*([-+]?\d+(?:,\d{3})*(?:\.\d+)?)", "中位", "读数", brush);

            var rangeMatch = Regex.Match(
                detail,
                @"多数样本范围\s*([-+]?\d+(?:,\d{3})*(?:\.\d+)?)\s*[~～]\s*([-+]?\d+(?:,\d{3})*(?:\.\d+)?)",
                RegexOptions.IgnoreCase);
            if (rangeMatch.Success)
            {
                AddNumberBar(bars, "范围下限", TryParseChartNumber(rangeMatch.Groups[1].Value), "多数样本范围", brush);
                AddNumberBar(bars, "范围上限", TryParseChartNumber(rangeMatch.Groups[2].Value), "多数样本范围", brush);
            }

            return bars
                .GroupBy(x => x.Label ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.First())
                .ToList();
        }

        private static void AddMatchedNumberBar(
            ICollection<ReportChartEvidenceBar> bars,
            string text,
            string pattern,
            string label,
            string badge,
            Brush brush)
        {
            if (bars == null || string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(pattern))
                return;

            var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
            if (!match.Success)
                return;

            AddNumberBar(bars, label, TryParseChartNumber(match.Groups[1].Value), badge, brush);
        }

        private static void AddNumberBar(
            ICollection<ReportChartEvidenceBar> bars,
            string label,
            double? value,
            string badge,
            Brush brush)
        {
            if (bars == null || !value.HasValue)
                return;

            bars.Add(new ReportChartEvidenceBar
            {
                Label = label ?? string.Empty,
                Value = Math.Abs(value.Value),
                ValueText = FormatFlexibleNumber(value.Value),
                MetaText = badge ?? string.Empty,
                BadgeText = badge ?? string.Empty,
                Fill = brush ?? Brushes.Transparent
            });
        }

        private static double? TryParseChartNumber(string text)
        {
            double value;
            return double.TryParse(
                (text ?? string.Empty).Replace(",", string.Empty).Trim(),
                NumberStyles.Any,
                CultureInfo.InvariantCulture,
                out value)
                ? (double?)value
                : null;
        }

        private static string FormatFlexibleNumber(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 0.0001
                ? Math.Round(value).ToString("N0", CultureInfo.InvariantCulture)
                : value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string BuildFactorEvidenceTitle(ProcessFactorEvidenceItem evidence)
        {
            if (evidence == null)
                return string.Empty;

            return string.Join(" · ", new[]
            {
                evidence.Source,
                evidence.Name
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        private static string BuildFactorEvidenceSummary(ProcessFactorEvidenceItem evidence)
        {
            if (evidence == null)
                return string.Empty;

            return string.Join("；", new[]
            {
                evidence.Value,
                evidence.Detail
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        private static bool IsRelatedToFactorEvidence(
            ProcessFactorItem factor,
            ProcessFactorEvidenceItem evidence,
            ProcessDashboardRecentAnomalyItem anomaly)
        {
            if (anomaly == null)
                return false;

            var haystack = string.Join(" ", new[]
            {
                anomaly.Dimension,
                anomaly.Issue,
                anomaly.FocusObjectText,
                anomaly.Evidence
            }.Where(x => !string.IsNullOrWhiteSpace(x)));

            return TextContains(haystack, factor?.Factor)
                || TextContains(haystack, evidence?.Name)
                || TextContains(haystack, evidence?.Source);
        }

        private IList<ReportChartEvidenceItem> BuildJumpItemEvidenceItems(ProcessDashboardJumpItem jump)
        {
            var result = new List<ReportChartEvidenceItem>();
            if (jump == null || B2BJumpChartItems.Count == 0)
                return result;

            result.Add(new ReportChartEvidenceItem
            {
                Kind = "jump_item_context_bar",
                Title = "跳变类型对比",
                Summary = "把当前跳变类型放回全周期曲线结构中看占比，突出它在全部压力曲线里的位置。",
                Signal = jump.Name,
                ValueText = jump.CountText,
                BaselineText = jump.PercentText,
                AccentBrush = jump.BarBrush,
                PreferChartOnly = true,
                Bars = B2BJumpChartItems
                    .Select(x => new ReportChartEvidenceBar
                    {
                        Label = TrimBarLabel(x.Name),
                        Value = Math.Max(0, x.Count),
                        ValueText = x.CountText,
                        MetaText = x.PercentText,
                        BadgeText = string.Equals(x.Name, jump.Name, StringComparison.OrdinalIgnoreCase) ? "当前项" : "对照",
                        Fill = string.Equals(x.Name, jump.Name, StringComparison.OrdinalIgnoreCase)
                            ? jump.BarBrush
                            : CreateBrush("#CBD5E1")
                    })
                    .ToList()
            });

            return result;
        }

        private IList<ReportChartEvidenceItem> BuildMetricItemEvidenceItems(ProcessDashboardMetricItem metric)
        {
            var result = new List<ReportChartEvidenceItem>();
            if (metric == null || B2BMetricChartItems.Count == 0)
                return result;

            result.Add(new ReportChartEvidenceItem
            {
                Kind = "metric_item_context_bar",
                Title = "指标波动排序对比",
                Summary = "把当前指标放回本轮关键过程指标波动排序中，查看它相对其它指标的波动位置。",
                Signal = metric.Metric,
                ValueText = FormatPercent(metric.PercentValue),
                BaselineText = metric.RangeText,
                AccentBrush = metric.BarBrush,
                PreferChartOnly = true,
                Bars = B2BMetricChartItems
                    .Select(x => new ReportChartEvidenceBar
                    {
                        Label = TrimBarLabel(x.Metric),
                        Value = Math.Max(0, x.PercentValue),
                        ValueText = FormatPercent(x.PercentValue),
                        MetaText = x.RangeText,
                        BadgeText = string.Equals(x.Metric, metric.Metric, StringComparison.OrdinalIgnoreCase) ? "当前项" : x.Category,
                        Fill = string.Equals(x.Metric, metric.Metric, StringComparison.OrdinalIgnoreCase)
                            ? metric.BarBrush
                            : CreateBrush("#CBD5E1")
                    })
                    .ToList()
            });

            return result;
        }

        private ReportChartDetailSection BuildRelatedAnomalySection(
            string title,
            string summary,
            IEnumerable<ProcessDashboardRecentAnomalyItem> anomalies,
            Brush fallbackBrush)
        {
            var items = (anomalies ?? Enumerable.Empty<ProcessDashboardRecentAnomalyItem>())
                .Distinct()
                .Select((x, index) =>
                {
                    var item = CreateDetailItem(
                        FormatListIndex(index) + " " + x.Issue,
                        x.DateText + " · " + x.Dimension + " · " + BuildRecentStatusAnomalyValue(x),
                        x.SeverityBrush);
                    item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                    return item;
                })
                .ToList();

            if (items.Count == 0)
            {
                items.Add(CreateDetailItem(
                    "关联异常",
                    "当前近期异常清单中未命中该项的直接关联数据。",
                    fallbackBrush));
            }

            return new ReportChartDetailSection
            {
                Title = title ?? "关联异常",
                Summary = summary ?? string.Empty,
                Items = items
            };
        }

        private List<ReportChartDetailSection> BuildKeyFactorsDetailSections()
        {
            var sections = new List<ReportChartDetailSection>();
            var focusItems = B2BKeyFactorFocusItems.ToList();
            if (focusItems.Count == 0)
                return sections;

            sections.Add(new ReportChartDetailSection
            {
                Title = "关注项",
                Summary = "这里只列出当前文件已有数据支持的关注项，点击单项可查看对应证据拆解。",
                Items = focusItems
                    .Select(x =>
                    {
                        var item = CreateDetailItem(x.Factor, x.DataSummaryText, x.HeatBrush);
                        item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                        return item;
                    })
                    .ToList()
            });

            sections.Add(new ReportChartDetailSection
            {
                Title = "数据证据",
                Summary = "列出当前关注项已有的直接证据文本。",
                Items = focusItems
                    .Where(x => !string.IsNullOrWhiteSpace(x.EvidenceText))
                    .Select(x =>
                    {
                        var item = CreateDetailItem(x.Factor, x.EvidenceText, x.HeatBrush);
                        item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                        return item;
                    })
                    .ToList()
            });

            return sections;
        }

        private IList<ReportChartEvidenceItem> BuildKeyFactorsEvidenceItems()
        {
            var result = new List<ReportChartEvidenceItem>();
            var focusItems = B2BKeyFactorFocusItems.ToList();
            if (focusItems.Count == 0)
                return result;

            result.Add(new ReportChartEvidenceItem
            {
                Kind = "key_factor_evidence_count_bar",
                Title = "关键因子证据组数",
                Summary = "按关键因子统计当前实际命中的直接证据数量；点击下方关注项可继续展开到证据明细。",
                Signal = "证据组数",
                ValueText = FormatCount(focusItems.Sum(x => x.EvidenceItems.Count)) + " 组证据",
                BaselineText = FormatCount(focusItems.Count) + " 个关注项",
                AccentBrush = focusItems.FirstOrDefault()?.HeatBrush ?? CreateBrush("#0F766E"),
                PreferChartOnly = true,
                Bars = focusItems
                    .Select(x => new ReportChartEvidenceBar
                    {
                        Label = TrimBarLabel(x.Factor),
                        Value = Math.Max(0, x.EvidenceItems.Count),
                        ValueText = FormatCount(x.EvidenceItems.Count) + "组",
                        MetaText = x.DataSummaryText,
                        BadgeText = x.HeatText,
                        Fill = x.HeatBrush
                    })
                    .ToList()
            });

            var heatGroups = focusItems
                .GroupBy(x => FirstNonEmpty(x.HeatText, "未分级"), StringComparer.OrdinalIgnoreCase)
                .Select(x => new
                {
                    Heat = x.Key,
                    Count = x.Count(),
                    Brush = x.Select(item => item.HeatBrush).FirstOrDefault() ?? CreateBrush("#64748B")
                })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Heat, StringComparer.OrdinalIgnoreCase)
                .ToList();

            result.Add(new ReportChartEvidenceItem
            {
                Kind = "key_factor_heat_bar",
                Title = "关注等级分布",
                Summary = "按稳定、关注等等级统计当前关键因子数量，用于判断本轮关注项是否集中在高关注等级。",
                Signal = "关注等级",
                ValueText = FormatCount(focusItems.Count) + " 个关注项",
                BaselineText = "按当前实际关注项统计",
                AccentBrush = heatGroups.FirstOrDefault()?.Brush ?? CreateBrush("#64748B"),
                PreferChartOnly = true,
                Bars = heatGroups
                    .Select(x => new ReportChartEvidenceBar
                    {
                        Label = TrimBarLabel(x.Heat),
                        Value = x.Count,
                        ValueText = FormatCount(x.Count) + "项",
                        MetaText = x.Heat,
                        BadgeText = "等级",
                        Fill = x.Brush
                    })
                    .ToList()
            });

            return result;
        }

        private static string BuildRecentAnomalyFocusText(ProcessDashboardRecentAnomalyItem anomaly)
        {
            var dimension = anomaly?.Dimension ?? string.Empty;
            var issue = anomaly?.Issue ?? string.Empty;
            if (TextContains(dimension, "压力曲线") || TextContains(issue, "跳变"))
                return "优先复核该日期压力曲线上升段、跳变点位置、平台段和异常集中工位。";

            if (TextContains(dimension, "过程指标") || TextContains(issue, "中位数"))
                return "优先复核该日期对应过程指标的批次分布、工位差异和同周期历史范围。";

            return "优先复核该日期完整样本中的异常集中对象、批次和工位。";
        }

        private static string BuildRecentAnomalyReviewOrder(ProcessDashboardRecentAnomalyItem anomaly)
        {
            var dimension = anomaly?.Dimension ?? string.Empty;
            if (TextContains(dimension, "压力曲线"))
                return "先看当天曲线关注率，再看跳变结构，最后按工位/样本回查原始曲线。";

            if (TextContains(dimension, "过程指标"))
                return "先看该指标当天中位数，再看多数样本范围，最后按工位和批次拆分。";

            return "先看当天趋势，再看异常数据，最后回查相关 SN 样本。";
        }

        private static string ResolveJumpMeaning(string jumpName)
        {
            var name = jumpName ?? string.Empty;
            if (TextContains(name, "正常"))
                return "正常跳变表示曲线在本地识别规则下呈现预期的压力变化特征，可作为当前周期的稳定参考。";

            if (TextContains(name, "异常"))
                return "异常跳变表示曲线上升段或平台段出现需要关注的形态，适合按日期和工位进一步回查。";

            if (TextContains(name, "未出现"))
                return "未出现有效跳变表示曲线没有呈现满足当前定义的有效跳变特征，属于曲线形态关注项。";

            return "该分类用于描述压力曲线形态分布，需结合日期、工位和近期趋势一起判断。";
        }

        private static string BuildJumpReadingHint(string jumpName)
        {
            var name = jumpName ?? string.Empty;
            if (TextContains(name, "正常"))
                return "占比越高，说明当前完整样本中曲线形态越接近预期。";

            if (TextContains(name, "异常") || TextContains(name, "未出现"))
                return "占比升高时，优先看近期异常榜中对应日期和集中工位。";

            return "该占比只描述曲线形态结构，不直接等同产品 OK/NG。";
        }

        private static string BuildJumpReviewHint(string jumpName)
        {
            var name = jumpName ?? string.Empty;
            if (TextContains(name, "正常"))
                return "可作为对照基准，和异常跳变日期的曲线形态做对比。";

            if (TextContains(name, "异常"))
                return "优先回查异常日期的压力曲线上升段、平台段和跳变点位置。";

            if (TextContains(name, "未出现"))
                return "优先确认该日期样本的曲线是否缺少有效跳变特征，再看是否集中在同一工位。";

            return "优先按日期和工位拆分查看。";
        }

        private static string BuildMetricReviewHint(ProcessDashboardMetricItem metric)
        {
            if (metric == null)
                return "按日期、工位和样本拆分查看。";

            if (TextContains(metric.Category, "压力"))
                return "优先和压力曲线跳变结构一起看，确认压力读数变化是否伴随曲线形态变化。";

            if (TextContains(metric.Category, "高度"))
                return "优先按日期和工位查看高度分布，确认是否存在批次或工位偏移。";

            if (TextContains(metric.Category, "补偿"))
                return "优先拆分 X/Y/角度补偿和工位，确认是否存在定位或取放动作漂移。";

            return "优先按日期、工位和样本拆分，确认波动是持续趋势还是个别样本拉动。";
        }

        private static string BuildProcessMetricMeaning(ProcessDashboardMetricItem metric)
        {
            if (metric == null)
                return "过程读数变化，用于辅助判断分布。";

            var name = metric.Metric ?? string.Empty;
            var category = metric.Category ?? string.Empty;

            if (TextContains(category, "压力") || TextContains(name, "压力") || TextContains(name, "峰值") || TextContains(name, "谷值"))
                return "压力类过程读数，用来看受力变化。";

            if (TextContains(category, "高度") || TextContains(name, "高度") || TextContains(name, "水平"))
                return "高度类过程读数，用来看位置或贴合偏移。";

            if (TextContains(category, "补偿") || TextContains(name, "补偿") || TextContains(name, "offset") || TextContains(name, "角度"))
                return "补偿类过程读数，用来看定位修正变化。";

            return "出站记录中的过程读数，用来看分布和波动。";
        }

        private static string BuildInsightReviewHint(ProcessDashboardInsightItem insight)
        {
            var title = insight?.Title ?? string.Empty;
            if (TextContains(title, "近期"))
                return "打开最近生产状态和近期异常榜，查看具体日期、样本量和异常数据。";

            if (TextContains(title, "曲线"))
                return "打开压力曲线跳变结构，查看正常跳变、异常跳变和未有效跳变的占比。";

            if (TextContains(title, "指标"))
                return "打开关键过程指标波动，查看指标范围和排序。";

            return "按最近生产状态、异常榜、曲线结构、指标波动的顺序继续查看。";
        }

        private static string BuildFactorReviewHint(ProcessFactorItem factor)
        {
            if (factor == null)
                return "结合当前看板其它模块继续查看。";

            if (!string.IsNullOrWhiteSpace(factor.BackgroundFirstCheck))
                return factor.BackgroundFirstCheck;

            var name = factor.Factor ?? string.Empty;
            if (TextContains(name, "压力") || TextContains(name, "跳变"))
                return "优先结合压力曲线跳变结构和近期异常榜判断是否存在曲线形态变化。";

            if (TextContains(name, "对位") || TextContains(name, "补偿"))
                return "优先结合关键过程指标波动中的补偿类指标，按工位和日期拆分。";

            if (TextContains(name, "高度") || TextContains(name, "水平"))
                return "优先结合高度类指标范围，查看近期是否出现中位数偏离。";

            return "结合该因子的命中数据，按日期、工位和样本继续拆解。";
        }

        private static string BuildBossFactorHeadlineDetail(ProcessFactorItem factor)
        {
            if (factor == null)
                return string.Empty;

            var evidence = FirstNonEmpty(factor.EvidenceText, factor.DataSummaryText);
            if (string.IsNullOrWhiteSpace(evidence))
                return string.Empty;

            return factor.Factor + " 已形成本轮关注证据：" + evidence;
        }

        private static string BuildFactorBossActionDetail(ProcessFactorItem factor)
        {
            if (factor == null)
                return "结合当前看板其它模块继续查看。";

            var evidence = FirstNonEmpty(factor.EvidenceText, factor.DataSummaryText);
            var review = BuildFactorReviewHint(factor);
            if (string.IsNullOrWhiteSpace(evidence))
                return review;

            return "证据：" + evidence + "；复核：" + review;
        }

        private static string ResolveBossJudgementText(string rawStatus, int anomalyCount, int concernCount)
        {
            if (anomalyCount > 0)
                return "需复核";

            if (concernCount > 0)
                return "曲线关注";

            return string.IsNullOrWhiteSpace(rawStatus) ? "已完成" : rawStatus;
        }

        private static Brush ResolveBossJudgementBrush(
            Brush recentStatusBrush,
            ProcessDashboardRecentAnomalyItem topAnomaly,
            int concernCount)
        {
            if (topAnomaly != null)
                return topAnomaly.SeverityBrush ?? CreateBrush("#DC2626");

            if (concernCount > 0)
                return CreateBrush("#F59E0B");

            return recentStatusBrush ?? CreateBrush("#10B981");
        }

        private static string BuildBossJudgementDetail(
            string rawStatus,
            int anomalyCount,
            int concernCount)
        {
            if (anomalyCount > 0)
            {
                return "近期异常榜已形成 "
                    + FormatCount(anomalyCount)
                    + " 项，优先按风险清单复核；原始近期窗口状态为“"
                    + FirstNonEmpty(rawStatus, "已完成")
                    + "”。";
            }

            if (concernCount > 0)
            {
                return "压力曲线中存在 "
                    + FormatCount(concernCount)
                    + " 条关注曲线，优先查看跳变结构和样本分布。";
            }

            return "聚合近期完整生产日后形成的总体判断，可继续打开样本覆盖查看稳定依据。";
        }

        private ReportChartDataPoint BuildAiJudgementDataPoint()
        {
            var anomalyCount = B2BRecentAnomalyItems.Count;
            var curveConcernCount = GetB2BCurveConcernCount();
            var topAnomaly = B2BRecentAnomalyItems.FirstOrDefault();
            var rawStatus = string.IsNullOrWhiteSpace(B2BRecentStatusText) ? "已完成" : B2BRecentStatusText;
            var judgement = ResolveBossJudgementText(rawStatus, anomalyCount, curveConcernCount);
            var brush = ResolveBossJudgementBrush(B2BRecentStatusBrush, topAnomaly, curveConcernCount);

            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "AI 判断",
                Summary = BuildBossJudgementDetail(rawStatus, anomalyCount, curveConcernCount),
                SuppressCoreJudgement = true,
                Metrics = new List<ReportChartMetricItem>
                {
                    CreateMetric("当前判断", judgement, brush),
                    CreateMetric("近期窗口", B2BRecentWindowText, brush),
                    CreateMetric("风险关注", anomalyCount > 0 ? FormatCount(anomalyCount) + " 项" : "未突出", anomalyCount > 0 ? topAnomaly.SeverityBrush : CreateBrush("#10B981")),
                    CreateMetric("近期关注率", B2BRecentConcernRateText, B2BRecentStatusBrush),
                    CreateMetric("全周期基线", B2BPeriodConcernRateText, CreateBrush("#64748B"))
                },
                DetailSections = BuildAiJudgementDetailSections(judgement, brush, anomalyCount, curveConcernCount),
                DetailTable = anomalyCount > 0 ? BuildRiskFocusDetailTable() : BuildSampleCoverageDetailTable()
            };
        }

        private List<ReportChartDetailSection> BuildAiJudgementDetailSections(
            string judgement,
            Brush brush,
            int anomalyCount,
            int curveConcernCount)
        {
            var sections = new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "判断口径",
                    "右侧 AI 判断优先对齐风险优先级：有异常清单时先提示复核，没有异常清单时再展示近期稳定。",
                    CreateDetailItem("显示判断", judgement, brush),
                    CreateDetailItem("近期窗口状态", B2BRecentStatusText, B2BRecentStatusBrush),
                    CreateDetailItem("近期关注率 / 全周期基线", B2BRecentConcernRateText + " / " + B2BPeriodConcernRateText, brush))
            };

            if (anomalyCount > 0)
            {
                sections.Add(new ReportChartDetailSection
                {
                    Title = "风险优先级",
                    Summary = "左侧结论提到近期异常时，右侧不再单独显示“近期稳定”，而是进入风险复核视角。",
                    Items = B2BRecentAnomalyItems
                        .Select((x, index) =>
                        {
                            var item = CreateDetailItem(
                                FormatListIndex(index) + " " + x.Issue,
                                x.DateText + " · " + x.Severity + " · " + BuildRecentStatusAnomalyValue(x),
                                x.SeverityBrush);
                            item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                            return item;
                        })
                        .ToList()
                });
            }
            else
            {
                sections.Add(CreateDetailSection(
                    "稳定依据",
                    "近期稳定需要同时看关注率、全周期基线和有效样本覆盖。",
                    CreateDetailItem("近期关注率", B2BRecentConcernRateText, B2BRecentStatusBrush),
                    CreateDetailItem("全周期基线", B2BPeriodConcernRateText, CreateBrush("#64748B")),
                    CreateDetailItem("有效趋势日期", FormatCount(B2BRecentTrendItems.Count), CreateBrush("#2563EB"))));
            }

            return sections;
        }

        private ReportChartDataPoint BuildRiskFocusDataPoint()
        {
            var anomalyCount = B2BRecentAnomalyItems.Count;

            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "风险关注",
                Summary = anomalyCount > 0
                    ? string.Empty
                    : "当前未形成具体风险项。",
                SuppressCoreJudgement = true,
                SuppressAiAnalysis = true,
                Metrics = new List<ReportChartMetricItem>(),
                DetailSections = BuildRiskFocusDetailSections()
            };
        }

        private List<ReportChartDetailSection> BuildRiskFocusDetailSections()
        {
            var sections = new List<ReportChartDetailSection>();
            if (B2BRecentAnomalyItems.Count == 0)
            {
                sections.Add(new ReportChartDetailSection
                {
                    Title = "具体风险项",
                    IsWide = true,
                    Items = new List<ReportChartDetailItem>
                    {
                        CreateDetailItem("当前风险项", "未形成具体风险项", CreateBrush("#10B981"))
                    }
                });
                return sections;
            }

            sections.Add(new ReportChartDetailSection
            {
                Title = "具体风险项",
                IsWide = true,
                Items = B2BRecentAnomalyItems
                    .Select((x, index) =>
                    {
                        var item = CreateDetailItem(
                            FormatListIndex(index) + " " + FirstNonEmpty(x.Issue, x.Dimension, "风险项"),
                            BuildRiskFocusCardValue(x),
                            x.SeverityBrush);
                        item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                        return item;
                    })
                    .ToList()
            });

            return sections;
        }

        private string BuildRiskFocusCardValue(ProcessDashboardRecentAnomalyItem anomaly)
        {
            if (anomaly == null)
                return string.Empty;

            var lines = new List<string>
            {
                FirstNonEmpty(anomaly.DateText, "日期未识别")
                    + " · "
                    + FirstNonEmpty(anomaly.Dimension, "未分类")
                    + " · "
                    + FirstNonEmpty(anomaly.Severity, "关注")
            };

            var valueText = BuildRecentStatusAnomalyValue(anomaly);
            if (!string.IsNullOrWhiteSpace(valueText))
                lines.Add(valueText);

            var focusText = FirstNonEmpty(BuildRecentAnomalyFocusBreakdownText(anomaly), anomaly.FocusObjectText);
            if (!string.IsNullOrWhiteSpace(focusText))
                lines.Add("关注对象 " + focusText);

            return string.Join("\n\n", lines);
        }

        private List<RiskFocusObjectDistributionRow> BuildRiskFocusObjectDistributionRows()
        {
            return B2BRecentAnomalyItems
                .SelectMany(anomaly =>
                {
                    var labels = anomaly.SampleEvidenceItems
                        .Select(x => NormalizeEvidenceStationName(x.Station))
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .ToList();

                    if (labels.Count == 0)
                        labels.Add(FirstNonEmpty(anomaly.FocusObjectText, anomaly.Dimension, "未分类"));

                    return labels.Select(label => new RiskFocusObjectDistributionRow
                    {
                        Label = label,
                        Anomaly = anomaly,
                        Brush = anomaly.SeverityBrush
                    });
                })
                .ToList();
        }

        private List<ProcessRiskFocusItem> BuildRiskFocusWindowItems()
        {
            return B2BRecentAnomalyItems
                .Select((x, index) => new ProcessRiskFocusItem
                {
                    Title = FirstNonEmpty(x.Issue, x.Dimension, "风险项"),
                    Detail = BuildRiskFocusCardValue(x),
                    DateText = x.DateText,
                    MetaText = FirstNonEmpty(x.Dimension, "未分类"),
                    SeverityText = FirstNonEmpty(x.Severity, "关注"),
                    SeverityRank = ResolveRiskFocusSeverityRank(x.Severity),
                    SortIndex = index,
                    AccentBrush = x.SeverityBrush
                })
                .ToList();
        }

        private static int ResolveRiskFocusSeverityRank(string severity)
        {
            var text = severity ?? string.Empty;
            if (text.IndexOf("高", StringComparison.OrdinalIgnoreCase) >= 0)
                return 3;

            if (text.IndexOf("中", StringComparison.OrdinalIgnoreCase) >= 0)
                return 2;

            if (text.IndexOf("低", StringComparison.OrdinalIgnoreCase) >= 0)
                return 1;

            return 0;
        }

        private List<ProcessRiskFocusDistributionItem> BuildRiskFocusDimensionDistributionItems()
        {
            return B2BRecentAnomalyItems
                .GroupBy(x => FirstNonEmpty(x.Dimension, "未分类"), StringComparer.OrdinalIgnoreCase)
                .Select(group => new ProcessRiskFocusDistributionItem
                {
                    Label = group.Key,
                    Value = group.Count(),
                    Unit = "项",
                    Fill = group.Select(x => x.SeverityBrush).FirstOrDefault() ?? CreateBrush("#DC2626")
                })
                .OrderByDescending(x => x.Value)
                .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private List<ProcessRiskFocusDistributionItem> BuildRiskFocusObjectDistributionItems()
        {
            return BuildRiskFocusObjectDistributionRows()
                .GroupBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                .Select(group => new ProcessRiskFocusDistributionItem
                {
                    Label = group.Key,
                    Value = group.Count(),
                    Unit = "条",
                    Fill = group.Select(x => x.Brush).FirstOrDefault() ?? CreateBrush("#F59E0B")
                })
                .OrderByDescending(x => x.Value)
                .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                .Take(8)
                .ToList();
        }

        private ReportChartDataPoint BuildSampleCoverageDataPoint()
        {
            var trendCount = B2BRecentTrendItems.Count;
            var totalTrendSamples = B2BRecentTrendItems.Sum(x => Math.Max(0, x.SampleCount));

            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "可信样本",
                Summary = "可信样本只统计出站记录和压力曲线均可对齐的 SN。这里用近期关注率趋势和样本数趋势解释为什么可以说稳定，或者为什么还需要继续观察。",
                SuppressCoreJudgement = true,
                SuppressAiAnalysis = true,
                Metrics = new List<ReportChartMetricItem>
                {
                    CreateMetric("可信样本", B2BUniqueSnText, CreateBrush("#2563EB")),
                    CreateMetric("趋势日期", FormatCount(trendCount) + " 天", CreateBrush("#2563EB")),
                    CreateMetric("趋势样本合计", FormatCount(totalTrendSamples), CreateBrush("#0F766E")),
                    CreateMetric("近期关注率", B2BRecentConcernRateText, B2BRecentStatusBrush),
                    CreateMetric("全周期基线", B2BPeriodConcernRateText, CreateBrush("#64748B"))
                },
                DetailSections = BuildSampleCoverageDetailSections(),
                EvidenceItems = BuildSampleCoverageEvidenceItems(),
                DetailTable = BuildSampleCoverageDetailTable()
            };
        }

        private List<ReportChartDetailSection> BuildSampleCoverageDetailSections()
        {
            var sections = new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "样本口径",
                    "只统计同时具备出站记录和压力曲线的 SN，避免用无法对齐的数据支撑稳定或异常判断。",
                    CreateDetailItem("可信样本", B2BUniqueSnText, CreateBrush("#2563EB")),
                    CreateDetailItem("近期窗口", B2BRecentWindowText, B2BRecentStatusBrush),
                    CreateDetailItem("近期关注率 / 全周期基线", B2BRecentConcernRateText + " / " + B2BPeriodConcernRateText, B2BRecentStatusBrush))
            };

            if (B2BRecentTrendItems.Count > 0)
            {
                sections.Add(new ReportChartDetailSection
                {
                    Title = "每日趋势",
                    Summary = "按有效生产日列出关注率和样本数，近期窗口内的数据是判断“近期稳定”的直接依据。",
                    Items = B2BRecentTrendItems
                        .Select(x => CreateDetailItem(
                            x.DateText,
                            x.SampleText + " · 关注率 " + x.ConcernRateText + " · " + (x.IsRecentWindow ? "近期窗口" : "历史对照"),
                            x.BarBrush))
                        .ToList()
                });
            }

            sections.Add(CreateDetailSection(
                "稳定条件",
                "风险关注清单为空，且近期关注率没有高于全周期基线时，右侧 AI 判断才显示为近期稳定。",
                CreateDetailItem("风险关注清单", B2BRecentAnomalyItems.Count == 0 ? "未形成风险关注项" : FormatCount(B2BRecentAnomalyItems.Count) + " 项", B2BRecentAnomalyItems.Count == 0 ? CreateBrush("#10B981") : CreateBrush("#DC2626")),
                CreateDetailItem("趋势有效性", B2BRecentTrendItems.Count > 0 ? FormatCount(B2BRecentTrendItems.Count) + " 个有效生产日" : "暂无有效趋势日期", CreateBrush("#2563EB"))));

            return sections;
        }

        private IList<ReportChartEvidenceItem> BuildSampleCoverageEvidenceItems()
        {
            var trends = B2BRecentTrendItems.ToList();
            var result = new List<ReportChartEvidenceItem>();
            if (trends.Count < 2)
                return result;

            result.Add(BuildTrendEvidenceItem(
                "近期关注率趋势",
                "折线展示最近有效生产日的压力曲线关注率；数值越低、越接近或低于全周期基线，越能支撑近期稳定判断。",
                "关注率",
                trends,
                x => x.ConcernRateValue,
                x => x.ConcernRateText,
                B2BRecentStatusBrush,
                "全周期基线 " + B2BPeriodConcernRateText));

            result.Add(BuildTrendEvidenceItem(
                "有效样本数量趋势",
                "折线展示每天可用于判断的完整对齐样本数；样本越连续，近期判断越可靠。",
                "样本数",
                trends,
                x => x.SampleCount,
                x => FormatCount(x.SampleCount),
                CreateBrush("#2563EB"),
                "可信样本 " + B2BUniqueSnText));

            return result;
        }

        private static ReportChartEvidenceItem BuildTrendEvidenceItem(
            string title,
            string summary,
            string signal,
            IList<ProcessDashboardRecentTrendItem> trends,
            Func<ProcessDashboardRecentTrendItem, double> valueSelector,
            Func<ProcessDashboardRecentTrendItem, string> valueTextSelector,
            Brush brush,
            string baselineText)
        {
            var safeTrends = trends ?? new List<ProcessDashboardRecentTrendItem>();
            var last = safeTrends.LastOrDefault();
            return new ReportChartEvidenceItem
            {
                Kind = "trend",
                Title = title ?? string.Empty,
                Summary = summary ?? string.Empty,
                Signal = signal ?? string.Empty,
                ValueText = last == null ? string.Empty : valueTextSelector(last),
                BaselineText = baselineText ?? string.Empty,
                AccentBrush = brush ?? Brushes.Transparent,
                CurvePoints = safeTrends
                    .Select((x, index) => new ReportChartEvidencePoint
                    {
                        Axis = index + 1,
                        Pressure = Math.Max(0, valueSelector(x))
                    })
                    .ToList(),
                Rows = safeTrends
                    .Select(x => new ReportChartEvidenceRow
                    {
                        Sample = x.DateText,
                        Station = x.IsRecentWindow ? "近期窗口" : "历史对照",
                        Signal = signal ?? string.Empty,
                        Value = valueTextSelector(x),
                        Baseline = x.SampleText
                    })
                    .ToList()
            };
        }

        private DataTable BuildRiskFocusDetailTable()
        {
            var table = CreateDetailTable("序号", "日期", "等级", "维度", "风险项", "当前值", "基线", "样本", "关注对象", "统计依据");
            foreach (var item in B2BRecentAnomalyItems.Select((x, index) => new { Item = x, Index = index }))
            {
                table.Rows.Add(
                    (item.Index + 1).ToString(CultureInfo.InvariantCulture),
                    item.Item.DateText,
                    item.Item.Severity,
                    item.Item.Dimension,
                    item.Item.Issue,
                    item.Item.CurrentValueText,
                    item.Item.BaselineText,
                    item.Item.SampleText,
                    FirstNonEmpty(BuildRecentAnomalyFocusBreakdownText(item.Item), item.Item.FocusObjectText),
                    item.Item.Evidence);
            }

            return table;
        }

        private DataTable BuildSampleCoverageDetailTable()
        {
            var table = CreateDetailTable("日期", "样本数", "关注率", "窗口属性");
            foreach (var item in B2BRecentTrendItems)
            {
                table.Rows.Add(
                    item.DateText,
                    FormatCount(item.SampleCount),
                    item.ConcernRateText,
                    item.IsRecentWindow ? "近期窗口" : "历史对照");
            }

            return table;
        }

        private DataTable BuildKeyFactorDetailTable()
        {
            var table = CreateDetailTable("序号", "关注项", "关注等级", "数据摘要", "主要证据", "证据明细");
            foreach (var item in B2BKeyFactorFocusItems.Select((x, index) => new { Item = x, Index = index }))
            {
                table.Rows.Add(
                    (item.Index + 1).ToString(CultureInfo.InvariantCulture),
                    item.Item.Factor,
                    item.Item.HeatText,
                    item.Item.DataSummaryText,
                    item.Item.EvidenceText,
                    BuildFactorEvidenceListText(item.Item));
            }

            return table;
        }

        private static DataTable CreateDetailTable(params string[] columns)
        {
            var table = new DataTable();
            foreach (var column in columns ?? Array.Empty<string>())
                table.Columns.Add(column ?? string.Empty);

            return table;
        }

        private static string BuildFactorEvidenceListText(ProcessFactorItem factor)
        {
            if (factor == null || factor.EvidenceItems.Count == 0)
                return string.Empty;

            return string.Join("；", factor.EvidenceItems
                .Select(x => string.Join("，", new[]
                {
                    x.Source,
                    x.Name,
                    x.Value,
                    x.Detail
                }.Where(y => !string.IsNullOrWhiteSpace(y))))
                .Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        private static string FormatListIndex(int zeroBasedIndex)
        {
            return (zeroBasedIndex + 1).ToString("00", CultureInfo.InvariantCulture) + ".";
        }

        private int GetB2BCurveConcernCount()
        {
            return B2BJumpChartItems
                .Where(x => !TextContains(x.Name, "正常"))
                .Sum(x => Math.Max(0, x.Count));
        }

        private ReportChartDataPoint BuildRecentStatusDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "最近生产状态",
                Summary = B2BRecentStatusDetailText,
                SuppressCoreJudgement = true,
                SuppressAiAnalysis = true,
                Metrics = new List<ReportChartMetricItem>
                {
                    CreateMetric("状态", B2BRecentStatusText, B2BRecentStatusBrush),
                    CreateMetric("近期窗口", B2BRecentWindowText, B2BRecentStatusBrush),
                    CreateMetric("近期关注率", B2BRecentConcernRateText, B2BRecentStatusBrush),
                    CreateMetric("全周期基线", B2BPeriodConcernRateText, B2BRecentStatusBrush)
                },
                DetailSections = BuildRecentStatusDetailSections(),
                EvidenceItems = BuildRecentStatusEvidenceItems()
            };
        }

        private ReportChartDataPoint BuildJumpStructureDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "压力曲线跳变结构说明",
                Summary = "压力曲线跳变结构展示正常跳变、异常跳变和未出现有效跳变的分布。这里反映曲线形态识别结果，不代表产品 OKNG 或质量不良率。",
                SuppressCoreJudgement = true,
                SuppressAiAnalysis = true,
                Metrics = B2BJumpChartItems
                    .Select(x => CreateMetric(x.Name, x.CountText, x.BarBrush))
                    .ToList(),
                DetailSections = BuildJumpStructureDetailSections(),
                EvidenceItems = BuildJumpStructureEvidenceItems()
            };
        }

        private ReportChartDataPoint BuildMetricVolatilityDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "关键过程指标波动说明",
                Summary = "关键过程指标波动按多数样本范围做相对比较，帮助快速找出最值得展开批次、日期或样本对比的指标。多数样本范围会避开少量极端值，更适合看整体波动。",
                SuppressCoreJudgement = true,
                SuppressAiAnalysis = true,
                Metrics = B2BMetricChartItems
                    .Select(x => CreateMetric(x.Metric, x.RangeText, x.BarBrush))
                    .ToList(),
                DetailSections = BuildMetricVolatilityDetailSections(),
                EvidenceItems = BuildMetricVolatilityEvidenceItems()
            };
        }

        private ReportChartDataPoint BuildDashboardOverviewDataPoint()
        {
            return new ReportChartDataPoint
            {
                Label = B2BReportScopeText,
                DetailTitle = "B2B 分析看板说明",
                Summary = "当前看板聚焦最近生产状态、近期异常、压力曲线跳变和关键过程指标波动。",
                SuppressCoreJudgement = true,
                SuppressAiAnalysis = true,
                DetailSections = BuildDashboardOverviewDetailSections()
            };
        }

        private List<ReportChartDetailSection> BuildRecentStatusDetailSections()
        {
            var sections = new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "状态结论",
                    "最近生产状态只取最近完整生产日窗口，便于把总体周期和近期表现分开阅读。",
                    CreateDetailItem("状态", B2BRecentStatusText, B2BRecentStatusBrush),
                    CreateDetailItem("近期窗口", B2BRecentWindowText, B2BRecentStatusBrush),
                    CreateDetailItem("结论", B2BRecentStatusDetailText, B2BRecentStatusBrush)),
                CreateDetailSection(
                    "关注率对比",
                    "近期关注率和全周期基线放在一起看，用于判断最近是否出现相对抬升。",
                    CreateDetailItem("近期关注率", B2BRecentConcernRateText, B2BRecentStatusBrush),
                    CreateDetailItem("全周期基线", B2BPeriodConcernRateText, CreateBrush("#64748B")))
            };

            if (B2BRecentAnomalyItems.Count > 0)
            {
                sections.Add(new ReportChartDetailSection
                {
                    Title = "近期异常",
                    Summary = "这些异常只来自完整对齐样本中的不对劲读数。异常跳变表示识别到跳变但形态或位置不符合正常规则；未有效跳变表示该曲线没有识别到满足规则的有效跳变。",
                    IsWide = true,
                    Items = B2BRecentAnomalyItems
                        .Select(x =>
                        {
                            var item = CreateDetailItem(
                                x.DateText + " · " + x.Issue,
                                BuildRecentStatusAnomalyValue(x),
                                x.SeverityBrush);
                            item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                            return item;
                        })
                        .ToList()
                });
            }

            return sections;
        }

        private IList<ReportChartEvidenceItem> BuildRecentStatusEvidenceItems()
        {
            var result = new List<ReportChartEvidenceItem>();
            if (B2BRecentAnomalyItems.Count == 0)
                return result;

            var hasJumpSignal = B2BRecentAnomalyItems.Any(x =>
                TextContains(x.Dimension, "压力")
                || TextContains(x.Dimension, "曲线")
                || TextContains(x.Issue, "跳变")
                || TextContains(x.Issue, "未有效跳变"));
            if (hasJumpSignal && B2BRecentTrendItems.Count >= 2)
            {
                result.Add(BuildRecentConcernRateBarEvidenceItem());
                return result;
            }

            result.Add(BuildRecentAnomalyDistributionBarEvidenceItem());
            return result;
        }

        private ReportChartEvidenceItem BuildRecentConcernRateBarEvidenceItem()
        {
            var trends = B2BRecentTrendItems.ToList();
            var last = trends.LastOrDefault();
            return new ReportChartEvidenceItem
            {
                Kind = "recent_anomaly_rate_bar",
                Title = "异常跳变占比趋势",
                Summary = "按有效生产日展示压力曲线关注率；柱越高，说明当天异常跳变或未有效跳变占比越高。",
                Signal = "压力曲线关注率",
                ValueText = last == null ? B2BRecentConcernRateText : last.ConcernRateText,
                BaselineText = "全周期基线 " + B2BPeriodConcernRateText,
                AccentBrush = B2BRecentStatusBrush,
                PreferChartOnly = true,
                ReferenceValue = ParsePercentValue(B2BPeriodConcernRateText),
                ReferenceText = "全周期基线 " + B2BPeriodConcernRateText,
                Bars = trends
                    .Select(x => new ReportChartEvidenceBar
                    {
                        Label = FormatShortDateLabel(x.DateText),
                        Value = Math.Max(0, x.ConcernRateValue),
                        ValueText = x.ConcernRateText,
                        MetaText = "关注曲线 " + FormatCount(x.ConcernCurveCount) + "/" + FormatCount(x.PressureCurveCount),
                        BadgeText = x.IsRecentWindow ? "近期" : "历史",
                        Fill = x.BarBrush
                    })
                    .ToList(),
                Rows = trends
                    .Select(x => new ReportChartEvidenceRow
                    {
                        Sample = x.DateText,
                        Station = x.IsRecentWindow ? "近期窗口" : "历史对照",
                        Signal = "压力曲线关注率",
                        Value = x.ConcernRateText,
                        Baseline = x.SampleText
                    })
                    .ToList()
            };
        }

        private ReportChartEvidenceItem BuildRecentAnomalyDistributionBarEvidenceItem()
        {
            var groups = B2BRecentAnomalyItems
                .GroupBy(x => string.IsNullOrWhiteSpace(x.Dimension) ? "未分类" : x.Dimension)
                .Select(x => new
                {
                    Dimension = x.Key,
                    Count = x.Count(),
                    Brush = x.Select(item => item.SeverityBrush).FirstOrDefault() ?? B2BRecentStatusBrush
                })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Dimension, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new ReportChartEvidenceItem
            {
                Kind = "recent_anomaly_distribution_bar",
                Title = "近期异常数量分布",
                Summary = "按异常维度统计实际命中的关注项数量；柱越高，说明该维度在近期异常中越集中。",
                Signal = "异常项数量",
                ValueText = FormatCount(B2BRecentAnomalyItems.Count) + " 项",
                BaselineText = "按实际数据命中项统计",
                AccentBrush = B2BRecentStatusBrush,
                PreferChartOnly = true,
                Bars = groups
                    .Select(x => new ReportChartEvidenceBar
                    {
                        Label = TrimBarLabel(x.Dimension),
                        Value = x.Count,
                        ValueText = FormatCount(x.Count) + "项",
                        MetaText = x.Dimension,
                        BadgeText = "异常维度",
                        Fill = x.Brush
                    })
                    .ToList(),
                Rows = B2BRecentAnomalyItems
                    .Select(x => new ReportChartEvidenceRow
                    {
                        Sample = x.DateText,
                        Station = x.Dimension,
                        Signal = x.Issue,
                        Value = BuildRecentStatusAnomalyValue(x),
                        Baseline = x.SampleText
                    })
                    .ToList()
            };
        }

        private List<ReportChartDetailSection> BuildJumpStructureDetailSections()
        {
            var sections = new List<ReportChartDetailSection>();

            if (B2BJumpChartItems.Count > 0)
            {
                sections.Add(new ReportChartDetailSection
                {
                    Title = "结构分布",
                    Summary = "展示当前周期内压力曲线形态的数量和占比。",
                    Items = B2BJumpChartItems
                        .Select(x =>
                        {
                            var item = CreateDetailItem(x.Name, x.CountText + " · " + x.PercentText, x.BarBrush);
                            item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                            return item;
                        })
                        .ToList()
                });

                sections.Add(new ReportChartDetailSection
                {
                    Title = "工程含义",
                    Summary = "这里描述的是压力曲线形态，不直接等同产品 OK/NG 或质量不良率。",
                    Items = B2BJumpChartItems
                        .Select(x =>
                        {
                            var item = CreateDetailItem(x.Name, ResolveJumpMeaning(x.Name), x.BarBrush);
                            item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                            return item;
                        })
                        .ToList()
                });
            }

            return sections;
        }

        private IList<ReportChartEvidenceItem> BuildJumpStructureEvidenceItems()
        {
            var result = new List<ReportChartEvidenceItem>();
            if (B2BJumpChartItems.Count == 0)
                return result;

            result.Add(new ReportChartEvidenceItem
            {
                Kind = "jump_structure_bar",
                Title = "跳变结构数量分布",
                Summary = "按压力曲线形态统计数量；异常跳变和未出现有效跳变用于解释关注曲线来源。",
                Signal = "曲线数量",
                ValueText = FormatCount(B2BJumpChartItems.Sum(x => Math.Max(0, x.Count))) + " 条",
                BaselineText = "按当前周期压力曲线统计",
                AccentBrush = B2BJumpChartItems.FirstOrDefault()?.BarBrush ?? CreateBrush("#14B8A6"),
                PreferChartOnly = true,
                Bars = B2BJumpChartItems
                    .Select(x => new ReportChartEvidenceBar
                    {
                        Label = TrimBarLabel(x.Name),
                        Value = Math.Max(0, x.Count),
                        ValueText = x.CountText,
                        MetaText = x.PercentText,
                        BadgeText = "跳变类型",
                        Fill = x.BarBrush
                    })
                    .ToList()
            });

            return result;
        }

        private List<ReportChartDetailSection> BuildMetricVolatilityDetailSections()
        {
            var sections = new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "阅读口径",
                    "多数样本范围用于看大部分产品集中在哪个数值段；波动对比值用于排序，不等同管控上下限。",
                    CreateDetailItem("指标数量", FormatCount(B2BMetricChartItems.Count), CreateBrush("#2563EB")))
            };

            if (B2BMetricChartItems.Count > 0)
            {
                sections.Add(new ReportChartDetailSection
                {
                    Title = "重点指标",
                    Summary = "按波动对比值排序展示，适合优先展开近期偏离或工位差异。",
                    Items = B2BMetricChartItems
                        .Select(x =>
                        {
                            var item = CreateDetailItem(
                                x.Metric,
                                x.Category + " · " + x.RangeText + " · 波动 " + FormatPercent(x.PercentValue),
                                x.BarBrush);
                            item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                            return item;
                        })
                        .ToList()
                });
            }

            return sections;
        }

        private IList<ReportChartEvidenceItem> BuildMetricVolatilityEvidenceItems()
        {
            var result = new List<ReportChartEvidenceItem>();
            if (B2BMetricChartItems.Count == 0)
                return result;

            result.Add(new ReportChartEvidenceItem
            {
                Kind = "metric_volatility_bar",
                Title = "过程指标波动分布",
                Summary = "按波动对比值展示全部过程指标；柱越高，说明该指标在本周期更值得展开看样本分布。",
                Signal = "波动对比值",
                ValueText = FormatCount(B2BMetricChartItems.Count) + " 项",
                BaselineText = "多数样本范围用于读数，不等同管控上下限",
                AccentBrush = B2BMetricChartItems.FirstOrDefault()?.BarBrush ?? CreateBrush("#F59E0B"),
                PreferChartOnly = true,
                Bars = B2BMetricChartItems
                    .Select(x => new ReportChartEvidenceBar
                    {
                        Label = TrimBarLabel(x.Metric),
                        Value = Math.Max(0, x.PercentValue),
                        ValueText = FormatPercent(x.PercentValue),
                        MetaText = x.RangeText,
                        BadgeText = x.Category,
                        Fill = x.BarBrush
                    })
                    .ToList()
            });

            return result;
        }

        private List<ReportChartDetailSection> BuildDashboardOverviewDetailSections()
        {
            var sections = new List<ReportChartDetailSection>
            {
                CreateDetailSection(
                    "阅读顺序",
                    "看板按先结论、再数据、再原因的顺序组织，适合快速判断最近生产是否需要关注。",
                    CreateDetailItem("1", "最近生产状态：判断近期窗口整体是否稳定。", CreateBrush("#2563EB")),
                    CreateDetailItem("2", "近期异常：查看具体日期、异常维度、当前值和全周期基线。", CreateBrush("#DC2626")),
                    CreateDetailItem("3", "压力曲线跳变结构：解释曲线形态是否出现关注信号。", CreateBrush("#14B8A6")),
                    CreateDetailItem("4", "关键过程指标波动：定位高度、压力、补偿等指标变化。", CreateBrush("#F59E0B"))),
                CreateDetailSection(
                    "异常口径",
                    "近期异常只来自完整对齐样本中的不对劲读数，样本规模只用于解释趋势，不作为异常项展示。",
                    CreateDetailItem("判断对象", "出站记录与压力曲线可按 SN 对齐的样本。", CreateBrush("#2563EB")),
                    CreateDetailItem("判断方式", "近期窗口和全周期基线对比，突出最近是否出现占比抬升或中位数偏离。", CreateBrush("#DC2626"))),
                CreateDetailSection(
                    "数据入口",
                    "各模块都只展示当前实际数据形成的统计和清单，点击对应卡片或清单项继续查看明细。",
                    CreateDetailItem("可钻取对象", "近期异常、跳变结构、过程指标、关键因子关注项。", CreateBrush("#64748B")))
            };

            if (B2BKeyFactorFocusItems.Count > 0)
            {
                sections.Add(new ReportChartDetailSection
                {
                    Title = "AI 关键判断",
                    Summary = "这里用于解释当前数据可能关联的工艺关注点，适合在确认异常后回看。",
                    Items = B2BKeyFactorFocusItems
                        .Select(x =>
                        {
                            var item = CreateDetailItem(x.Factor, x.DataSummaryText, x.HeatBrush);
                            item.DrilldownDataPoint = BuildB2BDashboardItemDataPoint(x);
                            return item;
                        })
                        .ToList()
                });
            }

            return sections;
        }

        private static string BuildRecentStatusAnomalyValue(ProcessDashboardRecentAnomalyItem anomaly)
        {
            if (anomaly == null)
                return string.Empty;

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(anomaly.CurrentValueText))
                parts.Add("当前 " + anomaly.CurrentValueText);
            if (!string.IsNullOrWhiteSpace(anomaly.BaselineText))
                parts.Add("基线 " + anomaly.BaselineText);
            if (!string.IsNullOrWhiteSpace(anomaly.SampleText))
                parts.Add("样本 " + anomaly.SampleText);

            return parts.Count > 0
                ? string.Join(" / ", parts)
                : anomaly.Evidence ?? string.Empty;
        }

        private void ShowB2BDashboardDrilldown(ReportChartDataPoint point)
        {
            if (point == null)
                return;

            var window = new ProcessAnalysisDetailWindow(
                string.Empty,
                point,
                GetOrCreateB2BDetailAiState(point));
            var owner = Window.GetWindow(this);
            if (owner != null)
                window.Owner = owner;

            window.ShowDialog();
        }

        private void ShowRiskFocusDetailWindow()
        {
            var window = new ProcessRiskFocusDetailWindow(new ProcessRiskFocusDetailViewModel(
                B2BReportScopeText,
                BuildRiskFocusWindowItems(),
                BuildRiskFocusDimensionDistributionItems(),
                BuildRiskFocusObjectDistributionItems()));

            var owner = Window.GetWindow(this);
            if (owner != null)
                window.Owner = owner;

            window.ShowDialog();
        }

        private void ShowSampleCoverageDetailWindow()
        {
            var window = new ProcessSampleCoverageDetailWindow(new ProcessSampleCoverageDetailViewModel(
                B2BReportScopeText,
                B2BUniqueSnText,
                B2BActiveDateText,
                B2BRecentStatusText,
                B2BRecentStatusDetailText,
                B2BRecentWindowText,
                B2BRecentConcernRateText,
                B2BPeriodConcernRateText,
                B2BRecentStatusBrush,
                B2BRecentTrendItems,
                B2BJumpChartItems,
                B2BRecentAnomalyItems.Count));

            var owner = Window.GetWindow(this);
            if (owner != null)
                window.Owner = owner;

            window.ShowDialog();
        }

        private void StartB2BDetailAiPreGeneration(int runVersion)
        {
            CancelB2BDetailAiGeneration();
            _b2BDetailAiStates.Clear();

            if (_lastB2BPayload == null || runVersion != _processAnalysisRunVersion)
                return;

            var requests = BuildB2BDetailAiRequests().ToList();
            if (requests.Count == 0)
                return;

            var cts = new CancellationTokenSource();
            _b2BDetailAiGenerationCts = cts;
            _ = RunB2BDetailAiPreGenerationAsync(requests, runVersion, cts.Token);
        }

        private IEnumerable<B2BDetailAiRequest> BuildB2BDetailAiRequests()
        {
            var points = CollectB2BDetailAiDataPoints();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var point in points)
            {
                if (point == null)
                    continue;

                var key = BuildB2BDetailAiKey(point);
                if (string.IsNullOrWhiteSpace(key) || !seen.Add(key))
                    continue;

                var state = GetOrCreateB2BDetailAiState(point);
                state.Queue();
                yield return new B2BDetailAiRequest
                {
                    Key = key,
                    DataPoint = point,
                    State = state
                };
            }
        }

        private IEnumerable<ReportChartDataPoint> CollectB2BDetailAiDataPoints()
        {
            yield return BuildDashboardOverviewDataPoint();
            yield return BuildRecentStatusDataPoint();
            yield return BuildJumpStructureDataPoint();
            yield return BuildMetricVolatilityDataPoint();
            yield return BuildKeyFactorsDataPoint();

            foreach (var signal in B2BBossSignalItems.ToList())
                yield return BuildB2BDashboardCardDataPoint(signal.DetailTag);

            foreach (var action in B2BBossActionItems.ToList())
                yield return BuildB2BDashboardItemDataPoint(action);

            foreach (var trend in B2BRecentTrendItems.ToList())
                yield return BuildB2BDashboardItemDataPoint(trend);

            foreach (var anomaly in B2BRecentAnomalyItems.Take(6).ToList())
                yield return BuildB2BDashboardItemDataPoint(anomaly);

            foreach (var jump in B2BJumpChartItems.ToList())
                yield return BuildB2BDashboardItemDataPoint(jump);

            foreach (var metric in B2BMetricChartItems.Take(8).ToList())
                yield return BuildB2BDashboardItemDataPoint(metric);

            foreach (var insight in B2BReportInsights.ToList())
                yield return BuildB2BDashboardItemDataPoint(insight);

            foreach (var factor in B2BKeyFactorFocusItems.ToList())
                yield return BuildB2BDashboardItemDataPoint(factor);
        }

        private async Task RunB2BDetailAiPreGenerationAsync(
            IList<B2BDetailAiRequest> requests,
            int runVersion,
            CancellationToken token)
        {
            if (requests == null || requests.Count == 0)
                return;

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
            {
                foreach (var request in requests)
                    UpdateB2BDetailAiState(runVersion, request.State, x => x.Unavailable("AI 判断待配置：请先在设置页填写 API URL 与 ProcessAnalysis Key。"));
                return;
            }

            if (!ConfigService.ShouldRunProcessSmallAiRequestsInParallel(cfg))
            {
                foreach (var request in requests)
                {
                    if (token.IsCancellationRequested || runVersion != _processAnalysisRunVersion)
                        return;

                    await RunB2BDetailAiPreGenerationRequestAsync(request, runVersion, token).ConfigureAwait(false);
                }

                return;
            }

            using (var gate = new SemaphoreSlim(2))
            {
                var tasks = requests.Select(async request =>
                {
                    try
                    {
                        await gate.WaitAsync(token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }

                    try
                    {
                        await RunB2BDetailAiPreGenerationRequestAsync(request, runVersion, token).ConfigureAwait(false);
                    }
                    finally
                    {
                        gate.Release();
                    }
                }).ToList();

                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
        }

        private async Task RunB2BDetailAiPreGenerationRequestAsync(
            B2BDetailAiRequest request,
            int runVersion,
            CancellationToken token)
        {
            if (request == null)
                return;

            try
            {
                if (token.IsCancellationRequested || runVersion != _processAnalysisRunVersion)
                    return;

                UpdateB2BDetailAiState(runVersion, request.State, x => x.Start());
                var text = await GenerateB2BDetailAiAnalysisAsync(request.DataPoint, runVersion, token).ConfigureAwait(false);
                if (token.IsCancellationRequested || runVersion != _processAnalysisRunVersion)
                    return;

                UpdateB2BDetailAiState(runVersion, request.State, x => x.Complete(text));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                UpdateB2BDetailAiState(runVersion, request.State, x => x.Fail(ex.Message));
            }
        }

        private void UpdateB2BDetailAiState(
            int runVersion,
            ProcessAnalysisDetailAiState state,
            Action<ProcessAnalysisDetailAiState> update)
        {
            if (state == null || update == null || runVersion != _processAnalysisRunVersion)
                return;

            if (Dispatcher.CheckAccess())
            {
                if (runVersion == _processAnalysisRunVersion)
                    update(state);
                return;
            }

            Dispatcher.Invoke(() =>
            {
                if (runVersion == _processAnalysisRunVersion)
                    update(state);
            });
        }

        private ProcessAnalysisDetailAiState GetOrCreateB2BDetailAiState(ReportChartDataPoint point)
        {
            if (point?.SuppressAiAnalysis == true)
                return ProcessAnalysisDetailAiState.Hidden();

            var key = BuildB2BDetailAiKey(point);
            if (string.IsNullOrWhiteSpace(key))
                key = Guid.NewGuid().ToString("N");

            if (_b2BDetailAiStates.TryGetValue(key, out var state))
                return state;

            state = new ProcessAnalysisDetailAiState();
            state.Queue();
            _b2BDetailAiStates[key] = state;
            return state;
        }

        private static string BuildB2BDetailAiKey(ReportChartDataPoint point)
        {
            if (point == null || point.SuppressAiAnalysis)
                return string.Empty;

            var parts = new List<string>
            {
                point.Label,
                point.DetailTitle,
                point.Summary
            };

            parts.AddRange((point.Metrics ?? new List<ReportChartMetricItem>())
                .Take(6)
                .Select(x => (x?.Name ?? string.Empty) + "=" + (x?.Value ?? string.Empty)));

            var key = Regex.Replace(string.Join("|", parts.Where(x => !string.IsNullOrWhiteSpace(x))), @"\s+", " ").Trim();
            return key.Length > 900 ? key.Substring(0, 900) : key;
        }

        private async Task<string> GenerateB2BDetailAiAnalysisAsync(
            ReportChartDataPoint point,
            int runVersion,
            CancellationToken token)
        {
            if (point == null)
                return "当前详情缺少可分析的数据。";

            if (runVersion != _processAnalysisRunVersion || _lastB2BPayload == null)
                return "当前看板数据已刷新，请重新打开详情后再查看 AI 判断。";

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
                return "AI 判断待配置：请先在设置页填写 API URL 与 ProcessAnalysis Key。";

            var processTask = BuildB2BDetailAiAnalysisTask(point);
            var processDataJson = BuildB2BDetailAiAnalysisDataJson(point);
            var trace = _processAnalysisQaLogService.Start(
                "detail",
                string.IsNullOrWhiteSpace(point.DetailTitle) ? point.Label : point.DetailTitle,
                runVersion,
                processTask,
                processDataJson);

            string markdown;
            try
            {
                markdown = await _processAnalysisWorkflowClient.GenerateInsightTextAsync(
                    processTask,
                    processDataJson,
                    token);
            }
            catch (Exception ex)
            {
                trace.Fail(ex);
                throw;
            }

            if (runVersion != _processAnalysisRunVersion)
                return "当前看板数据已刷新，请重新打开详情后再查看 AI 判断。";

            var cleaned = NormalizeDetailAiAnalysisText(markdown);
            trace.Complete(markdown, cleaned);
            return cleaned;
        }

        private string BuildB2BDetailAiAnalysisTask(ReportChartDataPoint point)
        {
            var title = string.IsNullOrWhiteSpace(point?.DetailTitle) ? "当前详情" : point.DetailTitle.Trim();
            return "你是现场工艺分析专家。请只基于 PROCESS_DATA_JSON.detail_focus 对当前详情块做 AI 判断，不要写完整报告，不要复述所有字段，不要输出置信度，不要新增缺少数据支持的根因。"
                + "factor_decision_matrix 用于识别当前详情可能关联的 B2B 关键因子，但不能替代 detail_focus 中的数据证据。context、related_signals 只用于理解本轮周期背景；factor_context_pack 仅作为内部工艺判断口径。"
                + DataBoundaryPromptClause
                + "最终不要提及输入来源、配置来源或内部上下文来源。输出 Markdown，使用 3 条短 bullet，总字数控制在 180-300 字：第一条给结论，第二条说明关联的 B2B 关键因子和本轮证据，第三条给建议复核动作。"
                + "涉及区间类数据时统一写“多数样本范围”；诊断对象：" + title + "。";
        }

        private string BuildB2BDetailAiAnalysisDataJson(ReportChartDataPoint point)
        {
            var json = new JObject
            {
                ["schema_version"] = "b2b_detail_ai_v1",
                ["context"] = BuildB2BAiContextSummary(),
                ["detail_focus"] = BuildReportChartDataPointForAi(point),
                ["related_signals"] = new JObject
                {
                    ["top_anomalies"] = JToken.FromObject(BuildRecentAnomaliesForAi(3, false).ToList()),
                    ["recent_trend"] = JToken.FromObject(BuildRecentTrendForAi(7).ToList()),
                    ["jump_structure"] = JToken.FromObject(BuildJumpStructureForAi().ToList()),
                    ["metric_volatility"] = JToken.FromObject(BuildMetricVolatilityForAi(5).ToList())
                },
                ["factor_evidence_pack"] = JToken.FromObject(BuildKeyFactorEvidenceForAi(B2BKeyFactorFocusItems, false).ToList()),
                ["factor_context_pack"] = JToken.FromObject(BuildB2BDetailRelatedFactorContextPack(point).Take(8).ToList()),
                ["factor_decision_matrix"] = JToken.FromObject(BuildB2BFactorDecisionMatrixForAi(KeyFactors.Take(10), false).ToList())
            };

            return ToDifyInputJson(json);
        }

        private JObject BuildReportChartDataPointForAi(ReportChartDataPoint point)
        {
            point = point ?? new ReportChartDataPoint();
            var focus = new JObject
            {
                ["title"] = point.DetailTitle ?? string.Empty,
                ["label"] = point.Label ?? string.Empty,
                ["summary"] = TrimForAi(point.Summary, 320),
                ["metrics"] = JToken.FromObject((point.Metrics ?? new List<ReportChartMetricItem>())
                    .Take(8)
                    .Select(x => new
                    {
                        name = TrimForAi(x?.Name, 60),
                        value = TrimForAi(x?.Value, 100),
                        description = TrimForAi(x?.Description, 140)
                    })
                    .ToList()),
                ["detail_sections"] = JToken.FromObject((point.DetailSections ?? new List<ReportChartDetailSection>())
                    .Take(5)
                    .Select(section => new
                    {
                        title = TrimForAi(section?.Title, 80),
                        summary = TrimForAi(section?.Summary, 220),
                        items = (section?.Items ?? new List<ReportChartDetailItem>())
                            .Take(8)
                            .Select(item => new
                            {
                                name = TrimForAi(item?.Name, 70),
                                value = TrimForAi(item?.Value, 160)
                            })
                            .ToList()
                    })
                    .ToList()),
                ["evidence_items"] = JToken.FromObject((point.EvidenceItems ?? new List<ReportChartEvidenceItem>())
                    .Take(4)
                    .Select(BuildDetailEvidenceItemForAi)
                    .ToList())
            };

            var tablePreview = BuildDetailTablePreviewForAi(point.DetailTable);
            if (tablePreview != null)
                focus["detail_table_preview"] = tablePreview;

            return focus;
        }

        private static object BuildDetailEvidenceItemForAi(ReportChartEvidenceItem evidence)
        {
            if (evidence == null)
                return null;

            return new
            {
                kind = TrimForAi(evidence.Kind, 40),
                title = TrimForAi(evidence.Title, 90),
                summary = TrimForAi(evidence.Summary, 220),
                signal = TrimForAi(evidence.Signal, 120),
                station = TrimForAi(evidence.Station, 60),
                value = TrimForAi(evidence.ValueText, 90),
                baseline = TrimForAi(evidence.BaselineText, 120),
                curve = BuildDetailCurveSummaryForAi(evidence),
                bars = (evidence.Bars ?? new List<ReportChartEvidenceBar>())
                    .Select(bar => new
                    {
                        label = TrimForAi(bar?.Label, 40),
                        value = bar == null ? string.Empty : FormatAiNumber(bar.Value),
                        value_text = TrimForAi(bar?.ValueText, 60)
                    })
                    .ToList(),
                rows = (evidence.Rows ?? new List<ReportChartEvidenceRow>())
                    .Take(6)
                    .Select(row => new
                    {
                        sample = TrimForAi(row?.Sample, 60),
                        station = TrimForAi(row?.Station, 60),
                        signal = TrimForAi(row?.Signal, 120),
                        value = TrimForAi(row?.Value, 80),
                        baseline = TrimForAi(row?.Baseline, 100),
                        marker = TrimForAi(row?.MarkerText, 60)
                    })
                    .ToList()
            };
        }

        private static object BuildDetailCurveSummaryForAi(ReportChartEvidenceItem evidence)
        {
            var points = (evidence?.CurvePoints ?? new List<ReportChartEvidencePoint>())
                .Where(x => IsFiniteNumber(x.Axis) && IsFiniteNumber(x.Pressure))
                .ToList();
            if (points.Count == 0)
                return null;

            return new
            {
                point_count = points.Count,
                axis_min = FormatAiNumber(points.Min(x => x.Axis)),
                axis_max = FormatAiNumber(points.Max(x => x.Axis)),
                pressure_min = FormatAiNumber(points.Min(x => x.Pressure)),
                pressure_max = FormatAiNumber(points.Max(x => x.Pressure)),
                jump_axis = evidence.JumpAxis.HasValue ? FormatAiNumber(evidence.JumpAxis.Value) : string.Empty,
                jump_pressure = evidence.JumpPressure.HasValue ? FormatAiNumber(evidence.JumpPressure.Value) : string.Empty
            };
        }

        private static JToken BuildDetailTablePreviewForAi(DataTable table)
        {
            if (table == null || table.Columns.Count == 0 || table.Rows.Count == 0)
                return null;

            var columns = table.Columns
                .Cast<DataColumn>()
                .Take(8)
                .Select(x => x.ColumnName)
                .ToList();
            var rows = new JArray();
            foreach (DataRow row in table.Rows.Cast<DataRow>().Take(8))
            {
                var item = new JObject();
                foreach (var column in columns)
                {
                    var raw = row[column] == DBNull.Value
                        ? string.Empty
                        : Convert.ToString(row[column], CultureInfo.InvariantCulture);
                    item[column] = TrimForAi(raw, 90);
                }

                rows.Add(item);
            }

            return new JObject
            {
                ["total_rows"] = table.Rows.Count,
                ["columns"] = new JArray(columns),
                ["rows"] = rows
            };
        }

        private IEnumerable<object> BuildB2BDetailRelatedFactorContextPack(ReportChartDataPoint point)
        {
            var focusText = BuildReportChartDataPointSearchText(point);
            var matched = KeyFactors
                .Where(x => x != null && TextContains(focusText, x.Factor))
                .Take(6)
                .ToList();

            if (matched.Count > 0)
                return BuildFactorContextPackForAi(matched);

            return BuildModuleRelatedFactorContextPack(focusText);
        }

        private static string BuildReportChartDataPointSearchText(ReportChartDataPoint point)
        {
            if (point == null)
                return string.Empty;

            var parts = new List<string>
            {
                point.DetailTitle,
                point.Label,
                point.Summary
            };

            parts.AddRange((point.Metrics ?? new List<ReportChartMetricItem>())
                .Select(x => (x?.Name ?? string.Empty) + " " + (x?.Value ?? string.Empty) + " " + (x?.Description ?? string.Empty)));
            parts.AddRange((point.DetailSections ?? new List<ReportChartDetailSection>())
                .Select(x => (x?.Title ?? string.Empty) + " " + (x?.Summary ?? string.Empty)));

            return string.Join(" ", parts.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        private static string NormalizeDetailAiAnalysisText(string markdown)
        {
            var text = DifyOutputSanitizer.Clean(markdown ?? string.Empty).Trim();
            text = RemoveLeadingAiMarkdownTitles(text);
            text = SanitizeCustomerVisibleAiText(text);
            if (string.IsNullOrWhiteSpace(text))
                return "AI 未形成额外判断，当前以本块数据证据为准。";

            return TrimMarkdownPreview(text, 720);
        }

        private static bool IsFiniteNumber(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string FormatAiNumber(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 0.0001
                ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
                : value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static ReportChartMetricItem CreateMetric(string name, string value, Brush brush, string description = null)
        {
            var safeName = name ?? string.Empty;
            return new ReportChartMetricItem
            {
                Name = safeName,
                Value = value ?? string.Empty,
                Description = string.IsNullOrWhiteSpace(description)
                    ? ResolveMetricDescription(safeName)
                    : description,
                AccentBrush = brush ?? Brushes.Transparent
            };
        }

        private static string ResolveMetricDescription(string name)
        {
            var text = name ?? string.Empty;

            if (TextContains(text, "状态"))
                return "近期窗口的总体判断。";

            if (TextContains(text, "近期窗口"))
                return "用于判断最近状态的完整生产日。";

            if (TextContains(text, "近期关注率") || TextContains(text, "关注率"))
                return "关注曲线占完整曲线的比例。";

            if (TextContains(text, "全周期基线"))
                return "用于对照近期表现的周期均值。";

            if (TextContains(text, "样本"))
                return "参与计算的完整对齐样本数。";

            if (TextContains(text, "日期"))
                return "对应的生产日期。";

            if (TextContains(text, "维度"))
                return "说明信号来源类型。";

            if (TextContains(text, "等级"))
                return "按偏离和样本表现排序的关注级别。";

            if (TextContains(text, "曲线数"))
                return "落入当前分类的曲线数量。";

            if (TextContains(text, "占比"))
                return "当前分类在全部曲线中的比例。";

            if (TextContains(text, "正常跳变"))
                return "符合预期压力变化的曲线。";

            if (TextContains(text, "异常跳变"))
                return "曲线形态需要进一步复核。";

            if (TextContains(text, "未出现有效跳变"))
                return "未识别到有效压力跳变特征。";

            if (TextContains(text, "类别"))
                return "指标所属的过程信号类型。";

            if (TextContains(text, "多数样本范围"))
                return "多数样本集中的数值区间。";

            if (TextContains(text, "波动对比值"))
                return "用于比较不同指标的波动强弱。";

            if (TextContains(text, "结论项"))
                return "当前结论所属主题。";

            if (TextContains(text, "影响因子"))
                return "可能关联的工艺关注点。";

            if (TextContains(text, "命中数据"))
                return "当前文件中匹配到的数据摘要。";

            if (TextContains(text, "压力") || TextContains(text, "峰值") || TextContains(text, "谷值"))
                return "观察扣合或贴合过程的受力变化。";

            if (TextContains(text, "高度"))
                return "观察装配位置或贴合结果的偏移。";

            if (TextContains(text, "补偿") || TextContains(text, "offset") || TextContains(text, "角度"))
                return "观察定位或动作修正的方向变化。";

            return "辅助理解当前看板信号。";
        }

        private static ReportChartDetailSection CreateDetailSection(
            string title,
            string summary,
            params ReportChartDetailItem[] items)
        {
            return new ReportChartDetailSection
            {
                Title = title ?? string.Empty,
                Summary = summary ?? string.Empty,
                Items = (items ?? Array.Empty<ReportChartDetailItem>())
                    .Where(x => x != null && (!string.IsNullOrWhiteSpace(x.Name) || !string.IsNullOrWhiteSpace(x.Value)))
                    .ToList()
            };
        }

        private static ReportChartDetailItem CreateDetailItem(string name, string value, Brush brush)
        {
            return new ReportChartDetailItem
            {
                Name = name ?? string.Empty,
                Value = value ?? string.Empty,
                AccentBrush = brush ?? Brushes.Transparent
            };
        }

        private void OpenKeyFactorsDashboardButton_Click(object sender, RoutedEventArgs e)
        {
            ShowKeyFactorsDetailWindow();
            e.Handled = true;
        }

        private void ShowKeyFactorsDetailWindow()
        {
            var window = new ProcessKeyFactorsDetailWindow(new ProcessKeyFactorsDetailViewModel(
                B2BReportScopeText,
                B2BKeyFactorFocusItems));

            var owner = Window.GetWindow(this);
            if (owner != null)
                window.Owner = owner;

            window.ShowDialog();
        }

        private async Task RunProcessDataPreviewAndAutoAiAsync()
        {
            var runVersion = ++_processAnalysisRunVersion;
            IsLoadingProcessData = false;
            IsGeneratingProcessAnalysis = false;
            IsGeneratingSmallAiConclusions = false;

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

                await AdvanceProcessModelingStageAsync(runVersion, 650, "正在对齐有效样本与压力曲线特征");
                await AdvanceProcessModelingStageAsync(runVersion, 760, "正在计算跳变结构与过程指标波动");
                payload = await payloadTask;

                if (runVersion != _processAnalysisRunVersion)
                    return;

                ProcessModelingStageText = "正在生成关键因子与可交互图表看板";
                await EnsureMinimumDashboardBuildDurationAsync(runVersion, buildStartedAt, MinimumDashboardBuildMilliseconds);
                if (runVersion != _processAnalysisRunVersion)
                    return;

                ApplyB2BReportDashboard(payload, variantCode);
                ProcessAnalysisStatusText = "图表已生成：有效样本 "
                    + B2BUniqueSnText
                    + " 个，覆盖 "
                    + B2BActiveDateText
                    + "。";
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
                _ = RunProcessAiInsightsThenFullReportAsync(payload, runVersion);
        }

        private async Task RunB2BMachineComparisonPreviewAndAiAsync()
        {
            var runVersion = ++_processAnalysisRunVersion;
            IsLoadingProcessData = false;
            IsGeneratingProcessAnalysis = false;
            IsGeneratingSmallAiConclusions = false;

            IReadOnlyList<DateTime> dates;
            IReadOnlyList<ProcessMachineComparisonSlot> slots;
            try
            {
                if (!TryPrepareB2BMachineComparisonRun(out dates, out slots))
                    return;
            }
            catch (Exception ex)
            {
                if (runVersion == _processAnalysisRunVersion)
                {
                    ProcessAnalysisStatusText = "准备多设备对比失败：" + ex.Message;
                    MainWindow.PostProgramInfo("准备多设备对比失败：" + ex.Message, "error");
                }
                return;
            }

            var dataConfig = _currentDataConfig;
            var processName = CurrentProcessName;
            var rangeText = GetEffectiveRangeText();
            ProcessAnalysisPayload payload = null;

            AiConclusionSummary = string.Empty;
            ClearB2BReportDashboard();
            ProcessModelingStageText = "正在读取多设备样本、准备日期并集";
            IsLoadingProcessData = true;
            ProcessAnalysisStatusText = "正在生成 B2B 多设备对比看板...";

            try
            {
                var buildStartedAt = DateTime.UtcNow;
                var payloadTask = Task.Run(() =>
                    _processAnalysisPayloadService.BuildMachineComparisonPayload(
                        dataConfig,
                        dates,
                        slots,
                        processName,
                        rangeText));

                await AdvanceProcessModelingStageAsync(runVersion, 650, "正在按设备对齐 SN 与压力曲线特征");
                await AdvanceProcessModelingStageAsync(runVersion, 760, "正在计算设备间关注率和指标差异");
                payload = await payloadTask;

                if (runVersion != _processAnalysisRunVersion)
                    return;

                ProcessModelingStageText = "正在生成多设备对比看板";
                await EnsureMinimumDashboardBuildDurationAsync(runVersion, buildStartedAt, MinimumDashboardBuildMilliseconds);
                if (runVersion != _processAnalysisRunVersion)
                    return;

                ApplyB2BMachineComparisonDashboard(payload);
                var readableCount = CountReadableComparisonMachines(payload);
                ProcessAnalysisStatusText = readableCount >= 2
                    ? "多设备对比图表已生成：可读设备 " + FormatCount(readableCount) + " 台。"
                    : "无法形成有效多设备对比：当前可读设备 " + FormatCount(readableCount) + " 台，请检查路径或日期范围。";
                MainWindow.PostProgramInfo("B2B 多设备对比图表已生成。", readableCount >= 2 ? "ok" : "warn");
            }
            catch (Exception ex)
            {
                if (runVersion == _processAnalysisRunVersion)
                {
                    ProcessAnalysisStatusText = "生成多设备对比失败：" + ex.Message;
                    MainWindow.PostProgramInfo("B2B 多设备对比生成失败：" + ex.Message, "error");
                }
                return;
            }
            finally
            {
                if (runVersion == _processAnalysisRunVersion)
                    IsLoadingProcessData = false;
            }

            if (payload != null && runVersion == _processAnalysisRunVersion && CountReadableComparisonMachines(payload) >= 2)
                _ = RunB2BMachineComparisonAiInsightAsync(payload, runVersion);
        }

        private bool TryPrepareB2BMachineComparisonRun(
            out IReadOnlyList<DateTime> dates,
            out IReadOnlyList<ProcessMachineComparisonSlot> slots)
        {
            dates = Array.Empty<DateTime>();
            slots = Array.Empty<ProcessMachineComparisonSlot>();

            if (string.IsNullOrWhiteSpace(_currentProcessCode))
            {
                ProcessAnalysisStatusText = "未选择分析任务。";
                return false;
            }

            if (_currentAnalysisMode != ProcessAnalysisMode.MultiMachineComparison)
            {
                ProcessAnalysisStatusText = "当前不是多设备对比任务。";
                return false;
            }

            if (!string.Equals(_currentProcessCode, "B2B", StringComparison.OrdinalIgnoreCase))
            {
                ProcessAnalysisStatusText = "当前工艺暂未接入多设备对比。";
                return false;
            }

            if (!_hasConfirmedAnalysisData)
            {
                ProcessAnalysisStatusText = "请先确认多设备对比路径。";
                return false;
            }

            LoadCurrentProcessDataConfig();
            slots = BuildCurrentMachineComparisonSlots().ToList();
            if (slots.Count < 2)
            {
                ProcessAnalysisStatusText = "请至少配置基准设备和 1 台对比设备。";
                return false;
            }

            dates = GetComparisonQueryDatesForCurrentRange(slots);
            if (dates.Count == 0)
                dates = GetQueryDates();

            return true;
        }

        private IEnumerable<ProcessMachineComparisonSlot> BuildCurrentMachineComparisonSlots()
        {
            if (_currentDataConfig == null)
                yield break;

            if (!string.IsNullOrWhiteSpace(_currentDataConfig.ComparisonBaseMachineRootPath))
            {
                yield return new ProcessMachineComparisonSlot
                {
                    SlotCode = "baseline",
                    DisplayName = "基准设备",
                    RootPath = _currentDataConfig.ComparisonBaseMachineRootPath,
                    IsBaseline = true
                };
            }

            if (!string.IsNullOrWhiteSpace(_currentDataConfig.ComparisonMachineARootPath))
            {
                yield return new ProcessMachineComparisonSlot
                {
                    SlotCode = "compare_a",
                    DisplayName = "对比设备 A",
                    RootPath = _currentDataConfig.ComparisonMachineARootPath
                };
            }

            if (!string.IsNullOrWhiteSpace(_currentDataConfig.ComparisonMachineBRootPath))
            {
                yield return new ProcessMachineComparisonSlot
                {
                    SlotCode = "compare_b",
                    DisplayName = "对比设备 B",
                    RootPath = _currentDataConfig.ComparisonMachineBRootPath
                };
            }
        }

        private IReadOnlyList<DateTime> GetComparisonQueryDatesForCurrentRange(IEnumerable<ProcessMachineComparisonSlot> slots)
        {
            if (_currentRangeMode != ProcessAnalysisRangeMode.FullRange)
                return GetQueryDates();

            var dates = new SortedSet<DateTime>();
            foreach (var slot in slots ?? Enumerable.Empty<ProcessMachineComparisonSlot>())
            {
                foreach (var date in DiscoverFullRangeDates(slot?.RootPath, _currentDataConfig?.DateDirectoryPattern))
                    dates.Add(date.Date);
            }

            return dates.Count > 0 ? dates.Reverse().ToList() : GetQueryDates();
        }

        private void ApplyB2BMachineComparisonDashboard(ProcessAnalysisPayload payload)
        {
            var data = ResolveProcessData(payload);
            if (payload == null || data == null)
            {
                ClearB2BReportDashboard();
                return;
            }

            _lastB2BPayload = payload;
            B2BReportScopeText = (CurrentProcessName ?? "B2B") + " 多设备对比 · " + GetEffectiveRangeText();
            B2BReportGeneratedAtText = "生成时间 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

            BuildB2BComparisonMachineItems(data["machines"] as JArray);
            BuildB2BComparisonRankingItems(data["comparison_overview"]?["ranking"] as JArray);
            BuildB2BComparisonDailyTrendItems(data["daily_comparison"] as JArray);
            BuildB2BComparisonJumpItems(data["machine_summaries"] as JArray);
            BuildB2BComparisonMetricDifferenceItems(data["metric_differences"] as JArray);
            BuildB2BComparisonDataQualityItems(data["data_quality_notes"] as JArray);

            var topRanking = B2BComparisonRankingItems.FirstOrDefault();
            var readableCount = B2BComparisonMachineItems.Count(x => string.Equals(x.StatusCode, "ready", StringComparison.OrdinalIgnoreCase));
            if (readableCount < 2)
            {
                B2BComparisonHeadlineText = "可读设备不足";
                B2BComparisonSubHeadlineText = "当前只有 " + FormatCount(readableCount) + " 台设备形成对齐样本，请优先检查路径、日期范围和数据完整性。";
            }
            else if (topRanking != null)
            {
                B2BComparisonHeadlineText = topRanking.MachineName + " 关注率最高";
                B2BComparisonSubHeadlineText = "压力曲线关注率 "
                    + topRanking.ConcernRateText
                    + "，相对基准 "
                    + topRanking.DeltaText
                    + "。";
            }
            else
            {
                B2BComparisonHeadlineText = "多设备对比已完成";
                B2BComparisonSubHeadlineText = "当前未形成明显排序差异，可继续查看设备卡片和指标差异。";
            }

            B2BComparisonAiInsight.Complete(BuildB2BMachineComparisonRuleInsightText(data));
            HasB2BMachineComparisonDashboard = true;
            OnPropertyChanged(nameof(CanGenerateProcessAnalysis));
        }

        private void BuildB2BComparisonMachineItems(JArray machines)
        {
            B2BComparisonMachineItems.Clear();
            foreach (var item in (machines ?? new JArray()).OfType<JObject>())
            {
                var status = TokenText(item["data_status"]);
                var concernRate = GetDouble(item["concern_curve_rate"]);
                var brush = ResolveComparisonBrush(status, concernRate);
                B2BComparisonMachineItems.Add(new ProcessMachineComparisonMachineItem
                {
                    SlotCode = TokenText(item["slot"]),
                    MachineName = TokenText(item["display_name"]),
                    RoleText = GetBool(item["is_baseline"]) ? "基准" : "对比",
                    RootPathLabel = TokenText(item["root_path_label"]),
                    StatusCode = status,
                    StatusText = TokenText(item["data_status_text"]),
                    UniqueSnText = FormatCount(GetInt(item["aligned_unique_sn"])),
                    ActiveDateText = FormatCount(GetInt(item["active_date_count"])) + " 天",
                    PressureCurveText = FormatCount(GetInt(item["pressure_curve_files"])),
                    ConcernRateText = FormatPercent(concernRate),
                    ConcernPercentValue = Math.Max(0, Math.Min(100, concernRate)),
                    AccentBrush = brush,
                    BackgroundBrush = string.Equals(status, "ready", StringComparison.OrdinalIgnoreCase) ? CreateBrush("#F8FAFC") : CreateBrush("#FFF7ED"),
                    BorderBrush = string.Equals(status, "ready", StringComparison.OrdinalIgnoreCase) ? CreateBrush("#DDE5EE") : CreateBrush("#FDBA74")
                });
            }
        }

        private void BuildB2BComparisonRankingItems(JArray ranking)
        {
            B2BComparisonRankingItems.Clear();
            var index = 1;
            foreach (var item in (ranking ?? new JArray()).OfType<JObject>())
            {
                var rate = GetDouble(item["concern_curve_rate"]);
                var delta = GetDouble(item["concern_rate_delta_to_baseline"]);
                var status = TokenText(item["data_status"]);
                B2BComparisonRankingItems.Add(new ProcessMachineComparisonRankingItem
                {
                    RankText = index.ToString(CultureInfo.InvariantCulture),
                    SlotCode = TokenText(item["slot"]),
                    MachineName = TokenText(item["display_name"]),
                    ConcernRateText = FormatPercent(rate),
                    DeltaText = FormatSignedPercent(delta),
                    PressureCurveText = FormatCount(GetInt(item["pressure_curve_files"])),
                    IsBaseline = GetBool(item["is_baseline"]),
                    StatusText = status,
                    BarValue = Math.Max(0, Math.Min(100, rate)),
                    AccentBrush = ResolveComparisonBrush(status, rate)
                });
                index++;
            }
        }

        private void BuildB2BComparisonDailyTrendItems(JArray dailyComparison)
        {
            B2BComparisonDailyTrendItems.Clear();
            var rows = (dailyComparison ?? new JArray()).OfType<JObject>()
                .OrderByDescending(x => TokenText(x["date"]), StringComparer.OrdinalIgnoreCase)
                .Take(9)
                .OrderBy(x => TokenText(x["date"]), StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var row in rows)
            {
                var dateText = TokenText(row["date"]);
                foreach (var machine in (row["machines"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    var hasData = GetBool(machine["has_data"]);
                    var rate = GetDouble(machine["concern_curve_rate"]);
                    B2BComparisonDailyTrendItems.Add(new ProcessMachineComparisonDailyTrendItem
                    {
                        DateText = dateText,
                        MachineName = TokenText(machine["display_name"]),
                        HasData = hasData,
                        ConcernRateText = hasData ? FormatPercent(rate) : "缺数据",
                        ConcernPercentValue = hasData ? Math.Max(0, Math.Min(100, rate)) : 0,
                        SampleText = hasData
                            ? FormatCount(GetInt(machine["matched_unique_sn"])) + " SN / " + FormatCount(GetInt(machine["pressure_curve_files"])) + " 曲线"
                            : "该日期无样本",
                        AccentBrush = hasData ? ResolveRecentTrendBrush(rate) : CreateBrush("#94A3B8")
                    });
                }
            }
        }

        private void BuildB2BComparisonJumpItems(JArray summaries)
        {
            B2BComparisonJumpItems.Clear();
            foreach (var summary in (summaries ?? new JArray()).OfType<JObject>())
            {
                var jumps = summary["jump_type_counts"] as JObject;
                var normal = GetObjectCount(jumps, "正常跳变");
                var abnormal = GetObjectCount(jumps, "异常跳变");
                var missing = GetObjectCount(jumps, "未出现有效跳变");
                var total = Math.Max(0, normal + abnormal + missing);
                var concern = abnormal + missing;
                B2BComparisonJumpItems.Add(new ProcessMachineComparisonJumpItem
                {
                    MachineName = TokenText(summary["display_name"]),
                    NormalText = FormatCount(normal),
                    ConcernText = FormatCount(concern),
                    MissingText = FormatCount(missing),
                    ConcernRateText = FormatPercent(CalculatePercent(concern, total)),
                    ConcernPercentValue = CalculatePercent(concern, total),
                    AccentBrush = ResolveRecentTrendBrush(CalculatePercent(concern, total))
                });
            }
        }

        private void BuildB2BComparisonMetricDifferenceItems(JArray differences)
        {
            B2BComparisonMetricDifferenceItems.Clear();
            foreach (var item in (differences ?? new JArray()).OfType<JObject>().Take(12))
            {
                var relative = GetDouble(item["relative_delta_percent"]);
                B2BComparisonMetricDifferenceItems.Add(new ProcessMachineComparisonMetricDifferenceItem
                {
                    MachineName = TokenText(item["machine_name"]),
                    Metric = ShortMetricName(TokenText(item["metric"])),
                    Category = TokenText(item["category"]),
                    BaselineMedianText = FormatCompactNumber(GetDouble(item["baseline_median"])),
                    CompareMedianText = FormatCompactNumber(GetDouble(item["compare_median"])),
                    DeltaText = FormatSignedNumber(GetDouble(item["median_delta"])),
                    RelativeDeltaText = FormatSignedPercent(relative),
                    SeverityValue = Math.Min(100, Math.Abs(relative)),
                    AccentBrush = Math.Abs(relative) >= 10 ? CreateBrush("#DC2626") : Math.Abs(relative) >= 5 ? CreateBrush("#F59E0B") : CreateBrush("#10B981")
                });
            }
        }

        private void BuildB2BComparisonDataQualityItems(JArray notes)
        {
            B2BComparisonDataQualityItems.Clear();
            foreach (var item in (notes ?? new JArray()).OfType<JObject>())
            {
                B2BComparisonDataQualityItems.Add(new ProcessMachineComparisonDataQualityItem
                {
                    MachineName = TokenText(item["display_name"]),
                    Message = TokenText(item["message"]),
                    Detail = TokenText(item["detail"]),
                    AccentBrush = CreateBrush("#F59E0B")
                });
            }
        }

        private async Task RunB2BMachineComparisonAiInsightAsync(ProcessAnalysisPayload payload, int runVersion)
        {
            if (payload == null || runVersion != _processAnalysisRunVersion)
                return;

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
            {
                UpdateModuleAiInsight(runVersion, B2BComparisonAiInsight, x => x.Complete(
                    BuildB2BMachineComparisonRuleInsightText(ResolveProcessData(payload))
                    + Environment.NewLine
                    + Environment.NewLine
                    + "AI待配置：请先在设置页填写 API URL 与 ProcessAnalysis Key。"));
                return;
            }

            UpdateModuleAiInsight(runVersion, B2BComparisonAiInsight, x => x.Start());
            try
            {
                var processTask = BuildB2BMachineComparisonAiTask();
                var processDataJson = BuildB2BMachineComparisonAiDataJson(payload);
                var trace = _processAnalysisQaLogService.Start(
                    "comparison_insight",
                    "B2B 多设备对比洞察",
                    runVersion,
                    processTask,
                    processDataJson);

                string markdown;
                try
                {
                    markdown = await _processAnalysisWorkflowClient.GenerateInsightTextAsync(
                        processTask,
                        processDataJson);
                }
                catch (Exception ex)
                {
                    trace.Fail(ex);
                    throw;
                }

                if (runVersion != _processAnalysisRunVersion)
                    return;

                var cleaned = NormalizeOverallAiInsightText(markdown);
                trace.Complete(markdown, cleaned);
                UpdateModuleAiInsight(runVersion, B2BComparisonAiInsight, x => x.Complete(cleaned));
            }
            catch (Exception ex)
            {
                var fallback = BuildB2BMachineComparisonRuleInsightText(ResolveProcessData(payload))
                    + Environment.NewLine
                    + Environment.NewLine
                    + "AI分析失败：" + TrimExceptionMessage(ex.Message);
                UpdateModuleAiInsight(runVersion, B2BComparisonAiInsight, x => x.Complete(fallback));
            }
        }

        private static string BuildB2BMachineComparisonAiTask()
        {
            return "你是现场工艺分析专家。请只基于 PROCESS_DATA_JSON 的 B2B 多设备对比事实包输出短洞察，不要写完整报告，不要输出标题，不要新增缺少数据支持的根因。"
                + "优先比较设备间差异、相对基准的压力曲线关注率变化、关键过程指标差异和数据质量缺口。"
                + "缺数据只能作为数据质量问题，不要写成设备异常。"
                + DataBoundaryPromptClause
                + "输出 3-5 条短 bullet，总字数控制在 260 字以内。";
        }

        private string BuildB2BMachineComparisonAiDataJson(ProcessAnalysisPayload payload)
        {
            var data = ResolveProcessData(payload);
            var json = new JObject
            {
                ["schema_version"] = "b2b_machine_comparison_ai_v1",
                ["context"] = new JObject
                {
                    ["scope"] = B2BReportScopeText,
                    ["date_range"] = GetEffectiveRangeText(),
                    ["date_policy"] = "union"
                },
                ["machines"] = CloneToken(data?["machines"]),
                ["comparison_overview"] = CloneToken(data?["comparison_overview"]),
                ["daily_comparison"] = new JArray((data?["daily_comparison"] as JArray ?? new JArray())
                    .OfType<JObject>()
                    .OrderByDescending(x => TokenText(x["date"]), StringComparer.OrdinalIgnoreCase)
                    .Take(9)
                    .OrderBy(x => TokenText(x["date"]), StringComparer.OrdinalIgnoreCase)
                    .Select(x => x.DeepClone())),
                ["metric_differences"] = new JArray((data?["metric_differences"] as JArray ?? new JArray())
                    .OfType<JObject>()
                    .Take(10)
                    .Select(x => x.DeepClone())),
                ["data_quality_notes"] = CloneToken(data?["data_quality_notes"])
            };

            return ToDifyInputJson(json);
        }

        private static JToken CloneToken(JToken token)
        {
            return token == null ? new JArray() : token.DeepClone();
        }

        private string BuildB2BMachineComparisonRuleInsightText(JObject data)
        {
            var lines = new List<string>();
            var top = B2BComparisonRankingItems.FirstOrDefault();
            var readableCount = B2BComparisonMachineItems.Count(x => string.Equals(x.StatusCode, "ready", StringComparison.OrdinalIgnoreCase));
            if (readableCount < 2)
            {
                lines.Add("- 当前可读设备不足 2 台，先检查路径、日期范围和出站/压力曲线文件完整性。");
            }
            else if (top != null)
            {
                lines.Add("- " + top.MachineName + " 当前压力曲线关注率最高，为 " + top.ConcernRateText + "，相对基准 " + top.DeltaText + "。");
            }

            var metric = B2BComparisonMetricDifferenceItems.FirstOrDefault();
            if (metric != null)
            {
                lines.Add("- 共有指标差异优先看 " + metric.MachineName + " 的 " + metric.Metric + "，中位数相对基准 " + metric.RelativeDeltaText + "。");
            }
            else
            {
                lines.Add("- 当前未形成样本充足的共有过程指标差异，指标层面对比需要更多同名字段有效样本。");
            }

            if (B2BComparisonDataQualityItems.Count > 0)
                lines.Add("- 数据质量提示 " + FormatCount(B2BComparisonDataQualityItems.Count) + " 项，缺数据只作为口径提醒，不直接判定设备异常。");

            if (lines.Count == 0)
                lines.Add("- 多设备对比已完成，当前未形成突出差异，可把本轮结果作为后续基线。");

            return string.Join(Environment.NewLine, lines);
        }

        private int CountReadableComparisonMachines(ProcessAnalysisPayload payload)
        {
            var data = ResolveProcessData(payload);
            return (data?["machines"] as JArray ?? new JArray())
                .OfType<JObject>()
                .Count(x => string.Equals(TokenText(x["data_status"]), "ready", StringComparison.OrdinalIgnoreCase));
        }

        private static Brush ResolveComparisonBrush(string statusCode, double concernRate)
        {
            if (!string.Equals(statusCode, "ready", StringComparison.OrdinalIgnoreCase))
                return CreateBrush("#F59E0B");

            if (concernRate >= 20)
                return CreateBrush("#DC2626");

            if (concernRate >= 10)
                return CreateBrush("#F59E0B");

            return CreateBrush("#10B981");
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
                ProcessAnalysisStatusText = "多设备对比当前仅支持数据路径配置。";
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

            if (!ApplyFactorBackgrounds())
            {
                ProcessAnalysisStatusText = "B2B 内部工艺知识配置缺失或无有效匹配，已停止本次分析。";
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

        private string BuildRuleBasedOverallInsightText()
        {
            var lines = new List<string>();
            var status = string.IsNullOrWhiteSpace(B2BRecentStatusText) || B2BRecentStatusText == "--"
                ? "近期状态已由规则完成计算。"
                : "规则判断：" + B2BRecentStatusText + "，近期关注率 " + B2BRecentConcernRateText + "，全周期基线 " + B2BPeriodConcernRateText + "。";
            lines.Add(status);

            var top = B2BRecentAnomalyItems.FirstOrDefault();
            if (top != null)
            {
                lines.Add("优先查看：" + top.DateText + " 的 " + top.Issue + "，" + BuildRecentStatusAnomalyValue(top) + "。");
                lines.Add(string.IsNullOrWhiteSpace(top.ActionHint)
                    ? "建议先按日期、工位和样本回查数据，再决定是否进入现场复核。"
                    : top.ActionHint);
            }
            else
            {
                lines.Add("最近 7 个有效生产日未形成需要置顶的异常卡。");
                lines.Add("建议继续观察近期关注率是否持续高于全周期基线。");
            }

            return string.Join(Environment.NewLine, lines.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        private static string BuildOverallAiInsightTask()
        {
            return "你是现场工艺分析专家。请只基于 PROCESS_DATA_JSON 中的 rule_fact_pack 输出洞察内容，不要输出标题，不要重新判定异常，不要新增缺少数据支持的根因，不要输出置信度，不要写长报告。"
                + "factor_decision_matrix 是 10 个 B2B 关键因子的本轮关注矩阵；factor_context_pack 仅作为内部工艺判断口径，factor_evidence_pack 是本轮数据证据。"
                + "输出必须结论优先，至少点名 1-2 个 B2B 关键因子原名，并说明 AI 关注项、本轮证据和建议复核；不要写“组装水平度/组装压力/对位精度”等泛化分组来替代具体关键因子。"
                + DataBoundaryPromptClause
                + "最终只输出判断、关联信号和建议，不提及任何输入来源、配置来源或内部上下文来源。输出 3-5 条短 bullet，总字数控制在 260 字以内。";
        }

        private IEnumerable<object> BuildKeyFactorEvidenceForAi(IEnumerable<ProcessFactorItem> factors, bool includeEvidenceItems)
        {
            foreach (var factor in factors ?? Enumerable.Empty<ProcessFactorItem>())
            {
                if (factor == null)
                    continue;

                yield return new
                {
                    factor = factor.Factor,
                    focus_level = factor.HeatText,
                    ai_attention_item = BuildFactorAttentionItem(factor),
                    why_attention = BuildFactorConcernReason(factor),
                    data_summary = TrimForAi(factor.DataSummaryText, 140),
                    primary_evidence = TrimForAi(factor.EvidenceText, 140),
                    current_evidence = BuildFactorCurrentEvidenceText(factor, 220),
                    review_action = TrimForAi(BuildFactorReviewHint(factor), 180),
                    evidence_boundary = BuildFactorEvidenceBoundaryText(factor),
                    control_standard = TrimForAi(factor.ControlStandard, 120),
                    factor_context = BuildFactorContextForAi(factor),
                    evidence = includeEvidenceItems
                        ? factor.EvidenceItems.Take(4).Select(e => new
                        {
                            source = TrimForAi(e.Source, 40),
                            name = TrimForAi(e.Name, 60),
                            value = TrimForAi(e.Value, 80),
                            detail = TrimForAi(e.Detail, 120)
                        }).ToList()
                        : null
                };
            }
        }

        private IEnumerable<object> BuildB2BFactorDecisionMatrixForAi(IEnumerable<ProcessFactorItem> factors, bool includeEvidenceItems)
        {
            foreach (var factor in factors ?? Enumerable.Empty<ProcessFactorItem>())
            {
                if (factor == null)
                    continue;

                var hasEvidence = factor.EvidenceItems.Count > 0
                    || !string.IsNullOrWhiteSpace(factor.EvidenceText)
                    || !string.IsNullOrWhiteSpace(factor.DataSummaryText);

                yield return new
                {
                    factor = factor.Factor,
                    focus_level = factor.HeatText,
                    has_current_evidence = hasEvidence,
                    ai_attention_item = BuildFactorAttentionItem(factor),
                    why_attention = BuildFactorConcernReason(factor),
                    current_evidence = BuildFactorCurrentEvidenceText(factor, 240),
                    review_action = TrimForAi(BuildFactorReviewHint(factor), 180),
                    evidence_boundary = BuildFactorEvidenceBoundaryText(factor),
                    factor_context = BuildFactorContextForAi(factor),
                    evidence_items = includeEvidenceItems
                        ? factor.EvidenceItems.Take(4).Select(e => new
                        {
                            source = TrimForAi(e.Source, 40),
                            name = TrimForAi(e.Name, 60),
                            value = TrimForAi(e.Value, 80),
                            detail = TrimForAi(e.Detail, 120)
                        }).ToList()
                        : null
                };
            }
        }

        private static string BuildFactorAttentionItem(ProcessFactorItem factor)
        {
            if (factor == null)
                return string.Empty;

            var evidence = FirstNonEmpty(factor.EvidenceText, factor.DataSummaryText);
            if (!string.IsNullOrWhiteSpace(evidence))
                return factor.Factor + " 出现本轮可复核信号";

            return factor.Factor + " 本轮未形成高优先证据";
        }

        private static string BuildFactorConcernReason(ProcessFactorItem factor)
        {
            if (factor == null)
                return string.Empty;

            return TrimForAi(FirstNonEmpty(
                factor.BackgroundImportance,
                factor.BackgroundAbnormalReading,
                factor.BackgroundDirectionMeaning,
                factor.ControlStandard,
                factor.HeatText), 220);
        }

        private static string BuildFactorCurrentEvidenceText(ProcessFactorItem factor, int maxLength)
        {
            if (factor == null)
                return string.Empty;

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(factor.EvidenceText))
                parts.Add(factor.EvidenceText.Trim());
            if (!string.IsNullOrWhiteSpace(factor.DataSummaryText))
                parts.Add(factor.DataSummaryText.Trim());

            foreach (var evidence in factor.EvidenceItems.Take(3))
            {
                var text = string.Join("，", new[]
                    {
                        evidence.Name,
                        evidence.Value,
                        evidence.Detail
                    }
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim()));
                if (!string.IsNullOrWhiteSpace(text))
                    parts.Add(text);
            }

            return TrimForAi(string.Join("；", parts.Distinct(StringComparer.OrdinalIgnoreCase)), maxLength);
        }

        private static string BuildFactorEvidenceBoundaryText(ProcessFactorItem factor)
        {
            if (factor == null)
                return "只能作为待复核方向，不能写成已确认原因。";

            var hasEvidence = factor.EvidenceItems.Count > 0
                || !string.IsNullOrWhiteSpace(factor.EvidenceText)
                || !string.IsNullOrWhiteSpace(factor.DataSummaryText);
            return hasEvidence
                ? "本轮证据只能说明该因子相关信号值得关注，不能直接推出设备、材料或算法根因。"
                : "本轮未形成直接证据，不应写成异常，只能作为后续观察项。";
        }

        private IEnumerable<object> BuildFactorContextPackForAi(IEnumerable<ProcessFactorItem> factors = null)
        {
            var selectedFactors = ResolveFactorBackgroundCandidates(factors);
            foreach (var factor in selectedFactors)
            {
                var context = BuildFactorContextForAi(factor);
                if (context != null)
                    yield return context;
            }
        }

        private IReadOnlyList<ProcessFactorItem> ResolveFactorBackgroundCandidates(IEnumerable<ProcessFactorItem> factors)
        {
            return CollectFactorBackgroundCandidates(factors ?? KeyFactors);
        }

        private static List<ProcessFactorItem> CollectFactorBackgroundCandidates(IEnumerable<ProcessFactorItem> factors)
        {
            var selected = new List<ProcessFactorItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var factor in factors ?? Enumerable.Empty<ProcessFactorItem>())
            {
                if (factor == null || !factor.HasBackground)
                    continue;

                var key = factor.Factor ?? string.Empty;
                if (!seen.Add(key))
                    continue;

                selected.Add(factor);
            }

            return selected;
        }

        private string BuildFactorBackgroundPromptGuide(int maxCount)
        {
            var factors = CollectFactorBackgroundCandidates(KeyFactors)
                .Take(Math.Max(0, maxCount))
                .Select(x => x.Factor)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();

            if (factors.Count == 0)
                return "\n内部工艺判断口径不可用时，应停止分析并提示维护配置。";

            return "\nfactor_context_pack 已提供关键关注项的内部判断口径，回答涉及这些关注项时优先参考其异常信号和复核路径："
                + string.Join("、", factors)
                + "。最终输出不要提及输入来源、配置来源或内部上下文来源。";
        }

        private IEnumerable<object> BuildModuleRelatedFactorContextPack(string moduleName)
        {
            var name = moduleName ?? string.Empty;
            IEnumerable<ProcessFactorItem> factors = KeyFactors;

            if (TextContains(name, "压力曲线") || TextContains(name, "跳变"))
            {
                factors = KeyFactors.Where(x =>
                    TextContains(x?.Factor, "压力")
                    || TextContains(x?.Factor, "跳变")
                    || TextContains(x?.Factor, "模组位置"));
            }
            else if (TextContains(name, "关键过程指标"))
            {
                factors = KeyFactors.Where(x =>
                    !TextContains(x?.Factor, "压力曲线")
                    && !TextContains(x?.Factor, "跳变"));
            }

            return BuildFactorContextPackForAi(factors);
        }

        private static object BuildFactorContextForAi(ProcessFactorItem factor)
        {
            if (factor == null || !factor.HasBackground)
                return null;

            return new
            {
                factor = factor.Factor,
                control_standard = TrimForAi(factor.BackgroundControlStandard, 80),
                meaning = TrimForAi(factor.BackgroundMeaning, AiTextFieldSoftLimit),
                importance = TrimForAi(factor.BackgroundImportance, AiTextFieldSoftLimit),
                normal_signal = TrimForAi(factor.BackgroundNormalReading, AiTextFieldSoftLimit),
                abnormal_signal = TrimForAi(factor.BackgroundAbnormalReading, AiTextFieldSoftLimit),
                direction_hint = TrimForAi(factor.BackgroundDirectionMeaning, AiTextFieldSoftLimit),
                review_hint = TrimForAi(factor.BackgroundFirstCheck, AiTextFieldSoftLimit)
            };
        }

        private JObject BuildDisplaySampleSummaryForAi()
        {
            return new JObject
            {
                ["effective_samples"] = B2BUniqueSnText,
                ["active_dates"] = B2BActiveDateText,
                ["metric_count"] = B2BMetricCountText,
                ["sample_definition"] = "有效样本指同时具备出站记录和压力曲线的 SN。",
                ["source_breakdown"] = new JObject
                {
                    ["aligned_outbound_records"] = B2BOutboundRecordText,
                    ["aligned_pressure_curve_files"] = B2BPressureCurveText
                }
            };
        }

        private JObject BuildB2BAiContextSummary()
        {
            return new JObject
            {
                ["scope"] = B2BReportScopeText ?? string.Empty,
                ["sample_summary"] = BuildDisplaySampleSummaryForAi(),
                ["rule_status"] = B2BRecentStatusText ?? string.Empty,
                ["recent_window"] = B2BRecentWindowText ?? string.Empty,
                ["recent_concern_rate"] = B2BRecentConcernRateText ?? string.Empty,
                ["period_baseline"] = B2BPeriodConcernRateText ?? string.Empty,
                ["rule_summary"] = TrimForAi(B2BRecentStatusDetailText, 260)
            };
        }

        private IEnumerable<object> BuildRecentAnomaliesForAi(int maxCount, bool includeSampleEvidence)
        {
            return B2BRecentAnomalyItems
                .Take(Math.Max(0, maxCount))
                .Select(x => BuildAnomalyForAi(x, includeSampleEvidence));
        }

        private static object BuildAnomalyForAi(ProcessDashboardRecentAnomalyItem anomaly, bool includeSampleEvidence)
        {
            if (anomaly == null)
                return null;

            return new
            {
                date = anomaly.DateText,
                dimension = anomaly.Dimension,
                issue = anomaly.Issue,
                severity = anomaly.Severity,
                current_value = anomaly.CurrentValueText,
                baseline = anomaly.BaselineText,
                sample = anomaly.SampleText,
                focus_object = anomaly.FocusObjectText,
                evidence = TrimForAi(anomaly.Evidence, 220),
                action_hint = TrimForAi(anomaly.ActionHint, 180),
                sample_evidence = includeSampleEvidence
                    ? anomaly.SampleEvidenceItems.Take(3).Select(BuildSampleEvidenceForAi).ToList()
                    : null
            };
        }

        private static object BuildSampleEvidenceForAi(ProcessDashboardAnomalySampleEvidenceItem sample)
        {
            if (sample == null)
                return null;

            return new
            {
                type = sample.SourceType,
                station = sample.Station,
                signal = TrimForAi(sample.Signal, 120),
                value = sample.ValueText,
                baseline = sample.BaselineText,
                metric = sample.Metric,
                jump_axis = sample.JumpAxisText,
                jump_pressure = sample.JumpPressureText,
                curve_point_count = sample.CurvePoints.Count
            };
        }

        private IEnumerable<object> BuildRecentTrendForAi(int maxCount)
        {
            return B2BRecentTrendItems.Take(Math.Max(0, maxCount)).Select(x => new
            {
                date = x.DateText,
                concern_rate = x.ConcernRateText,
                sample = x.SampleText,
                in_recent_window = x.IsRecentWindow
            });
        }

        private IEnumerable<object> BuildJumpStructureForAi()
        {
            return B2BJumpChartItems.Select(x => new
            {
                type = x.Name,
                count = x.CountText,
                percent = x.PercentText
            });
        }

        private IEnumerable<object> BuildMetricVolatilityForAi(int maxCount)
        {
            return B2BMetricChartItems.Take(Math.Max(0, maxCount)).Select(x => new
            {
                metric = x.Metric,
                category = x.Category,
                typical_range = x.RangeText,
                relative_fluctuation = FormatPercent(x.PercentValue)
            });
        }

        private static string ToDifyInputJson(JObject json)
        {
            var compact = (json == null ? new JObject() : (JObject)json.DeepClone());
            CompactDifyToken(compact, 220, 8);
            var text = compact.ToString(Formatting.None);
            if (text.Length <= DifyProcessDataInputSoftLimit)
                return text;

            RemoveDifyProperties(compact, "raw_recent_window", "sample_evidence", "source_breakdown");
            CompactDifyToken(compact, 140, 6);
            text = compact.ToString(Formatting.None);
            if (text.Length <= DifyProcessDataInputSoftLimit)
                return text;

            RemoveDifyProperties(compact, "evidence");
            CompactDifyToken(compact, 90, 4);
            text = compact.ToString(Formatting.None);
            if (text.Length <= DifyProcessDataInputSoftLimit)
                return text;

            RemoveDifyProperties(compact, "metric_volatility", "recent_trend");
            CompactDifyToken(compact, 64, 3);
            text = compact.ToString(Formatting.None);
            if (text.Length <= DifyProcessDataInputSoftLimit)
                return text;

            return BuildMinimalDifyInputJson(compact);
        }

        private static string BuildMinimalDifyInputJson(JObject compact)
        {
            var minimal = new JObject
            {
                ["schema_version"] = "b2b_process_analysis_minimal_v1"
            };

            var ruleFactPack = compact?["rule_fact_pack"] as JObject;
            if (ruleFactPack != null)
            {
                minimal["rule_fact_pack"] = new JObject
                {
                    ["context"] = CloneTokenOrEmpty(ruleFactPack["context"]),
                    ["top_anomalies"] = CloneTokenOrEmpty(ruleFactPack["top_anomalies"])
                };
            }

            var anomalyFact = compact?["anomaly_fact"] as JObject;
            if (anomalyFact != null)
            {
                minimal["anomaly_fact"] = new JObject
                {
                    ["context"] = CloneTokenOrEmpty(anomalyFact["context"]),
                    ["target_anomaly"] = CloneTokenOrEmpty(anomalyFact["target_anomaly"]),
                    ["same_date_related_signals"] = CloneTokenOrEmpty(anomalyFact["same_date_related_signals"])
                };
            }

            var context = compact?["context"];
            if (context != null)
                minimal["context"] = context.DeepClone();

            var moduleFocus = compact?["module_focus"] as JObject;
            if (moduleFocus != null)
            {
                minimal["module_focus"] = new JObject
                {
                    ["module"] = CloneTokenOrEmpty(moduleFocus["module"]),
                    ["overview"] = CloneTokenOrEmpty(moduleFocus["overview"]),
                    ["chart_items"] = CloneTokenOrEmpty(moduleFocus["chart_items"])
                };
            }

            var detailFocus = compact?["detail_focus"] as JObject;
            if (detailFocus != null)
            {
                minimal["detail_focus"] = new JObject
                {
                    ["title"] = CloneTokenOrEmpty(detailFocus["title"]),
                    ["label"] = CloneTokenOrEmpty(detailFocus["label"]),
                    ["summary"] = CloneTokenOrEmpty(detailFocus["summary"]),
                    ["metrics"] = CloneTokenOrEmpty(detailFocus["metrics"]),
                    ["detail_sections"] = CloneTokenOrEmpty(detailFocus["detail_sections"]),
                    ["evidence_items"] = CloneTokenOrEmpty(detailFocus["evidence_items"])
                };
            }

            var factorContextPack = FindFirstPropertyValue(compact, "factor_context_pack");
            if (factorContextPack != null)
                minimal["factor_context_pack"] = factorContextPack.DeepClone();

            var factorEvidencePack = FindFirstPropertyValue(compact, "factor_evidence_pack");
            if (factorEvidencePack != null)
                minimal["factor_evidence_pack"] = factorEvidencePack.DeepClone();

            if (minimal.Count == 1)
            {
                minimal["context"] = new JObject
                {
                    ["note"] = "原始事实包超过 Dify 输入限制，已退化为最小上下文。"
                };
            }

            CompactDifyToken(minimal, 48, 2);
            return minimal.ToString(Formatting.None);
        }

        private static JToken CloneTokenOrEmpty(JToken token)
        {
            return token == null ? new JObject() : token.DeepClone();
        }

        private static JToken FindFirstPropertyValue(JToken token, string propertyName)
        {
            if (token == null || string.IsNullOrWhiteSpace(propertyName))
                return null;

            var obj = token as JObject;
            if (obj != null)
            {
                if (obj.TryGetValue(propertyName, StringComparison.OrdinalIgnoreCase, out var value))
                    return value;

                foreach (var property in obj.Properties())
                {
                    var found = FindFirstPropertyValue(property.Value, propertyName);
                    if (found != null)
                        return found;
                }
            }

            var array = token as JArray;
            if (array != null)
            {
                foreach (var item in array)
                {
                    var found = FindFirstPropertyValue(item, propertyName);
                    if (found != null)
                        return found;
                }
            }

            return null;
        }

        private static void CompactDifyToken(JToken token, int maxStringLength, int maxArrayItems)
        {
            if (token == null)
                return;

            var obj = token as JObject;
            if (obj != null)
            {
                foreach (var property in obj.Properties().ToList())
                    CompactDifyToken(property.Value, maxStringLength, maxArrayItems);
                return;
            }

            var array = token as JArray;
            if (array != null)
            {
                while (array.Count > Math.Max(0, maxArrayItems))
                    array.RemoveAt(array.Count - 1);

                foreach (var item in array.ToList())
                    CompactDifyToken(item, maxStringLength, maxArrayItems);
                return;
            }

            var value = token as JValue;
            if (value?.Type == JTokenType.String)
                value.Value = TrimForAi(value.Value as string, maxStringLength);
        }

        private static void RemoveDifyProperties(JToken token, params string[] propertyNames)
        {
            if (token == null || propertyNames == null || propertyNames.Length == 0)
                return;

            var removeSet = new HashSet<string>(propertyNames, StringComparer.OrdinalIgnoreCase);
            var obj = token as JObject;
            if (obj != null)
            {
                foreach (var property in obj.Properties().ToList())
                {
                    if (removeSet.Contains(property.Name))
                        property.Remove();
                    else
                        RemoveDifyProperties(property.Value, propertyNames);
                }
                return;
            }

            var array = token as JArray;
            if (array != null)
            {
                foreach (var item in array.ToList())
                    RemoveDifyProperties(item, propertyNames);
            }
        }

        private static string TrimForAi(string text, int maxLength)
        {
            var value = Regex.Replace(text ?? string.Empty, @"\s+", " ").Trim();
            if (maxLength <= 0 || value.Length <= maxLength)
                return value;

            return value.Substring(0, maxLength).TrimEnd() + "...";
        }

        private string BuildOverallAiInsightDataJson(ProcessAnalysisPayload payload)
        {
            var json = new JObject
            {
                ["rule_fact_pack"] = new JObject
                {
                    ["context"] = BuildB2BAiContextSummary(),
                    ["top_anomalies"] = JToken.FromObject(BuildRecentAnomaliesForAi(4, true).ToList()),
                    ["recent_trend"] = JToken.FromObject(BuildRecentTrendForAi(7).ToList()),
                    ["jump_structure"] = JToken.FromObject(BuildJumpStructureForAi().ToList()),
                    ["metric_volatility"] = JToken.FromObject(BuildMetricVolatilityForAi(6).ToList()),
                    ["factor_evidence_pack"] = JToken.FromObject(BuildKeyFactorEvidenceForAi(B2BKeyFactorFocusItems, false).ToList()),
                    ["factor_context_pack"] = JToken.FromObject(BuildFactorContextPackForAi(KeyFactors.Take(10)).ToList()),
                    ["factor_decision_matrix"] = JToken.FromObject(BuildB2BFactorDecisionMatrixForAi(KeyFactors.Take(10), false).ToList())
                }
            };

            return ToDifyInputJson(json);
        }

        private static string BuildAnomalyDiagnosisTask(ProcessDashboardRecentAnomalyItem anomaly)
        {
            return "你是现场工艺分析专家。请只基于 PROCESS_DATA_JSON 中的 anomaly_fact 输出【AI诊断】，不要新增缺少数据支持的根因，不要把待复核原因写成已确认原因。"
                + "factor_decision_matrix 是 10 个 B2B 关键因子的本轮关注矩阵；factor_context_pack 仅作为内部工艺判断口径，不能替代 anomaly_fact 中的规则数据。诊断要优先点名相关 B2B 关键因子原名，并说明本轮证据。"
                + DataBoundaryPromptClause
                + "最终不要提及输入来源、配置来源或内部上下文来源。输出 300-500 字 Markdown，固定四段：现象判断、关联关键因子、优先排查、待复核假设。"
                + "诊断对象：" + ((anomaly?.Issue) ?? "近期异常") + "。";
        }

        private string BuildAnomalyDiagnosisDataJson(ProcessAnalysisPayload payload, ProcessDashboardRecentAnomalyItem anomaly)
        {
            var sameDateAnomalies = B2BRecentAnomalyItems
                .Where(x => anomaly != null && string.Equals(x.DateText, anomaly.DateText, StringComparison.OrdinalIgnoreCase))
                .Take(4)
                .Select(x => BuildAnomalyForAi(x, true))
                .ToList();
            var sameDateTrend = B2BRecentTrendItems.FirstOrDefault(x =>
                anomaly != null && string.Equals(x.DateText, anomaly.DateText, StringComparison.OrdinalIgnoreCase));

            var json = new JObject
            {
                ["anomaly_fact"] = new JObject
                {
                    ["context"] = BuildB2BAiContextSummary(),
                    ["target_anomaly"] = anomaly == null ? new JObject() : JObject.FromObject(BuildAnomalyForAi(anomaly, true)),
                    ["same_date_related_signals"] = JToken.FromObject(sameDateAnomalies),
                    ["same_date_trend"] = sameDateTrend == null ? new JObject() : JObject.FromObject(new
                    {
                        date = sameDateTrend.DateText,
                        concern_rate = sameDateTrend.ConcernRateText,
                        sample = sameDateTrend.SampleText,
                        in_recent_window = sameDateTrend.IsRecentWindow
                    }),
                    ["top_metric_volatility"] = JToken.FromObject(BuildMetricVolatilityForAi(5).ToList()),
                    ["factor_evidence_pack"] = JToken.FromObject(BuildKeyFactorEvidenceForAi(B2BKeyFactorFocusItems, false).ToList()),
                    ["factor_context_pack"] = JToken.FromObject(BuildFactorContextPackForAi(KeyFactors.Take(10)).ToList()),
                    ["factor_decision_matrix"] = JToken.FromObject(BuildB2BFactorDecisionMatrixForAi(KeyFactors.Take(10), false).ToList())
                }
            };

            return ToDifyInputJson(json);
        }

        private static string NormalizeOverallAiInsightText(string markdown)
        {
            var text = DifyOutputSanitizer.Clean(markdown ?? string.Empty).Trim();
            text = RemoveLeadingAiMarkdownTitles(text);
            text = SanitizeCustomerVisibleAiText(text);
            if (string.IsNullOrWhiteSpace(text))
                return "AI未生成额外洞察，当前以规则结论为准。";

            return TrimMarkdownPreview(text, 420);
        }

        private static string NormalizeAnomalyDiagnosisText(string markdown)
        {
            var text = DifyOutputSanitizer.Clean(markdown ?? string.Empty).Trim();
            text = RemoveLeadingAiMarkdownTitles(text);
            text = SanitizeCustomerVisibleAiText(text);
            if (string.IsNullOrWhiteSpace(text))
                return "AI诊断未形成额外解释，请以规则数据为准。";

            return TrimMarkdownPreview(text, 900);
        }

        private static string SanitizeCustomerVisibleAiText(string text)
        {
            var value = (text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            value = Regex.Replace(value, @"根据\s*(?:关键因子)?(?:背景信息|表格|资料)\s*[，,：:\s]*", string.Empty);
            value = Regex.Replace(value, @"(?:来自|来源于)\s*.{0,16}?(?:背景|表格|采集)\s*[，,：:\s]*", string.Empty);
            value = Regex.Replace(value, @"补偿算法(?:已|已经)?有效吸收偏差", "补偿策略对偏差的吸收情况待复核");
            value = Regex.Replace(value, @"导向柱润滑状态(?:发生)?变化", "导向柱润滑状态待复核");
            value = Regex.Replace(value, @"材料硬度波动", "材料硬度状态待复核");
            value = Regex.Replace(value, @"高速影像或声学检测", "必要时补充现场检测");
            value = Regex.Replace(value, @"DOE\s*验证", "小范围验证");

            var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["B2B工艺关键因子背景信息采集表"] = "B2B 工艺分析",
                ["关键因子背景信息采集表"] = "工艺分析",
                ["背景信息采集表"] = "工艺分析",
                ["背景表"] = "工艺判断口径",
                ["采集表"] = "工艺分析",
                ["表内"] = "当前",
                ["人工引导"] = "分析提示",
                ["规则模板"] = "分析口径",
                ["知识库来源"] = "分析依据",
                ["背景信息"] = "工艺判断",
                ["表格"] = "数据"
            };

            foreach (var pair in replacements)
                value = value.Replace(pair.Key, pair.Value);

            return value.Trim();
        }

        private async Task RunProcessAiInsightsAsync(
            ProcessAnalysisPayload payload,
            int runVersion)
        {
            if (payload == null || runVersion != _processAnalysisRunVersion)
                return;

            IsGeneratingSmallAiConclusions = true;
            try
            {
                if (ConfigService.ShouldRunProcessSmallAiRequestsInParallel())
                {
                    var overallTask = RunB2BOverallAiInsightAsync(payload, runVersion);
                    var moduleTask = RunB2BDashboardModuleAiAnalysesAsync(payload, runVersion);
                    var diagnosisTask = RunB2BRecentAnomalyDiagnosesAsync(payload, runVersion);
                    await Task.WhenAll(overallTask, moduleTask, diagnosisTask);
                }
                else
                {
                    await RunB2BOverallAiInsightAsync(payload, runVersion);
                    if (runVersion != _processAnalysisRunVersion)
                        return;

                    await RunB2BDashboardModuleAiAnalysesAsync(payload, runVersion);
                    if (runVersion != _processAnalysisRunVersion)
                        return;

                    await RunB2BRecentAnomalyDiagnosesAsync(payload, runVersion);
                }

                if (runVersion == _processAnalysisRunVersion)
                    MainWindow.PostProgramInfo("B2B 工艺 AI 小结论已完成。", "ok");
            }
            finally
            {
                if (runVersion == _processAnalysisRunVersion)
                    IsGeneratingSmallAiConclusions = false;
            }
        }

        private async Task RunProcessAiInsightsThenFullReportAsync(
            ProcessAnalysisPayload payload,
            int runVersion)
        {
            await RunProcessAiInsightsAsync(payload, runVersion);

            if (payload == null || runVersion != _processAnalysisRunVersion || HasAiConclusion)
                return;

            await RunProcessAiAnalysisAsync(
                payload,
                runVersion,
                openOverlayWhenReady: false,
                autoGenerated: true);
        }

        private async Task RunB2BOverallAiInsightAsync(
            ProcessAnalysisPayload payload,
            int runVersion)
        {
            if (payload == null || runVersion != _processAnalysisRunVersion)
                return;

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
                return;

            UpdateModuleAiInsight(runVersion, B2BOverallAiInsight, x => x.Start());
            IsGeneratingProcessAnalysis = true;
            try
            {
                var processTask = BuildOverallAiInsightTask();
                var processDataJson = BuildOverallAiInsightDataJson(payload);
                var trace = _processAnalysisQaLogService.Start(
                    "overall_insight",
                    "总体洞察",
                    runVersion,
                    processTask,
                    processDataJson);

                string text;
                try
                {
                    text = await _processAnalysisWorkflowClient.GenerateInsightTextAsync(
                        processTask,
                        processDataJson,
                        CancellationToken.None);
                }
                catch (Exception ex)
                {
                    trace.Fail(ex);
                    throw;
                }

                var cleaned = NormalizeOverallAiInsightText(text);
                trace.Complete(text, cleaned);
                UpdateModuleAiInsight(runVersion, B2BOverallAiInsight, x => x.Complete(cleaned));
                MainWindow.PostProgramInfo("B2B 工艺 AI 洞察已生成。", "ok");
            }
            catch (Exception ex)
            {
                var fallback = BuildRuleBasedOverallInsightText()
                    + Environment.NewLine
                    + "AI洞察暂不可用，已保留规则结论：" + TrimExceptionMessage(ex.Message);
                UpdateModuleAiInsight(runVersion, B2BOverallAiInsight, x => x.Complete(fallback));
            }
            finally
            {
                if (runVersion == _processAnalysisRunVersion)
                    IsGeneratingProcessAnalysis = false;
            }
        }

        private async Task RunB2BRecentAnomalyDiagnosesAsync(
            ProcessAnalysisPayload payload,
            int runVersion)
        {
            if (payload == null || runVersion != _processAnalysisRunVersion || B2BRecentAnomalyItems.Count == 0)
                return;

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
                return;

            foreach (var anomaly in B2BRecentAnomalyItems.Take(3))
                anomaly.AiDiagnosisText = "AI诊断生成中，请稍后重新打开该异常。";

            foreach (var anomaly in B2BRecentAnomalyItems.Take(3).ToList())
            {
                if (runVersion != _processAnalysisRunVersion)
                    return;

                try
                {
                    var processTask = BuildAnomalyDiagnosisTask(anomaly);
                    var processDataJson = BuildAnomalyDiagnosisDataJson(payload, anomaly);
                    var trace = _processAnalysisQaLogService.Start(
                        "recent_anomaly",
                        anomaly?.Issue ?? "近期异常",
                        runVersion,
                        processTask,
                        processDataJson);

                    string text;
                    try
                    {
                        text = await _processAnalysisWorkflowClient.GenerateAnomalyDiagnosisAsync(
                            processTask,
                            processDataJson,
                            CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        trace.Fail(ex);
                        throw;
                    }

                    var cleaned = NormalizeAnomalyDiagnosisText(text);
                    trace.Complete(text, cleaned);
                    anomaly.AiDiagnosisText = cleaned;
                }
                catch (Exception ex)
                {
                    anomaly.AiDiagnosisText = "AI诊断暂不可用：" + TrimExceptionMessage(ex.Message);
                }
            }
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

            if (!ConfigService.ShouldRunProcessSmallAiRequestsInParallel(cfg))
            {
                foreach (var request in requests)
                {
                    if (runVersion != _processAnalysisRunVersion)
                        return;

                    await RunB2BDashboardModuleAiRequestAsync(request, runVersion);
                }

                return;
            }

            using (var gate = new SemaphoreSlim(2))
            {
                var tasks = requests.Select(async request =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        await RunB2BDashboardModuleAiRequestAsync(request, runVersion);
                    }
                    finally
                    {
                        gate.Release();
                    }
                }).ToList();

                await Task.WhenAll(tasks);
            }
        }

        private async Task RunB2BDashboardModuleAiRequestAsync(
            DashboardModuleAiRequest request,
            int runVersion)
        {
            if (request == null)
                return;

            try
            {
                if (runVersion != _processAnalysisRunVersion)
                    return;

                var trace = _processAnalysisQaLogService.Start(
                    "dashboard_module",
                    request.ModuleName,
                    runVersion,
                    request.ProcessTask,
                    request.ProcessDataJson);

                string markdown;
                try
                {
                    markdown = await _processAnalysisWorkflowClient.GenerateMarkdownAsync(
                        request.ProcessTask,
                        request.ProcessDataJson,
                        CancellationToken.None);
                }
                catch (Exception ex)
                {
                    trace.Fail(ex);
                    throw;
                }

                var text = NormalizeModuleAiText(markdown, request.OutputMaxLength);
                trace.Complete(markdown, text);
                UpdateModuleAiInsight(runVersion, request.Target, x => x.Complete(text));
            }
            catch (Exception ex)
            {
                UpdateModuleAiInsight(runVersion, request.Target, x => x.Fail("AI分析失败：" + TrimExceptionMessage(ex.Message)));
            }
        }

        private IEnumerable<DashboardModuleAiRequest> BuildB2BDashboardModuleAiRequests(ProcessAnalysisPayload payload)
        {
            if (HasB2BKeyFactorFocusItems)
            {
	                yield return CreateDashboardModuleAiRequest(
	                    payload,
	                    B2BKeyFactorModuleAiInsight,
	                    "AI关键判断",
		                    BuildB2BFactorDecisionMatrixForAi(B2BKeyFactorFocusItems, true),
                        KeyFactorModuleAiTextLimit);
            }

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
                B2BMetricChartItems.Take(8).Select(x => new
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
            IEnumerable<object> chartItems,
            int outputMaxLength = 260)
        {
            var isKeyFactorModule = IsKeyFactorModuleName(moduleName);
            var chartItemLimit = isKeyFactorModule ? int.MaxValue : 8;
            var json = new JObject
            {
                ["schema_version"] = "b2b_dashboard_module_ai_v1",
                ["context"] = BuildB2BAiContextSummary(),
                ["top_anomalies"] = JToken.FromObject(BuildRecentAnomaliesForAi(3, false).ToList()),
                ["recent_trend"] = JToken.FromObject(BuildRecentTrendForAi(7).ToList()),
                ["module_focus"] = new JObject
                {
                    ["module"] = moduleName ?? string.Empty,
                    ["overview"] = BuildDisplaySampleSummaryForAi(),
                    ["chart_items"] = JToken.FromObject((chartItems ?? Enumerable.Empty<object>()).Take(chartItemLimit).ToList()),
                    ["related_factor_context_pack"] = JToken.FromObject(BuildModuleRelatedFactorContextPack(moduleName).Take(isKeyFactorModule ? 10 : 6).ToList()),
                    ["factor_decision_matrix"] = JToken.FromObject(BuildB2BFactorDecisionMatrixForAi(KeyFactors.Take(10), isKeyFactorModule).ToList())
                }
            };

            return new DashboardModuleAiRequest
            {
                Target = target,
                ModuleName = moduleName ?? string.Empty,
                ProcessTask = BuildDashboardModuleAiTask(moduleName),
                ProcessDataJson = ToDifyInputJson(json),
                OutputMaxLength = outputMaxLength
            };
        }

        private static string BuildDashboardModuleAiTask(string moduleName)
        {
            if (IsKeyFactorModuleName(moduleName))
            {
                return "请只基于 PROCESS_DATA_JSON 中的【AI关键判断】模块做短分析。module_focus.factor_decision_matrix 包含 10 个 B2B 关键因子的关注项、关注原因、本轮证据和复核动作，module_focus.chart_items 是本轮已命中的优先因子。"
                    + "输出 2-3 条 Markdown bullet，每条必须使用格式：**关键因子原名**：关注项；证据；复核。"
                    + "优先写 has_current_evidence=true 的因子；没有本轮证据的因子不能写成异常。不要把 10 个关键因子合并成“组装水平度、组装对位精度、组装压力与曲线极值”这类泛化分组。"
                    + DataBoundaryPromptClause
                    + "最终不要提及输入来源、配置来源或内部上下文来源，总字数控制在 360 字以内。";
            }

            return "请只基于 PROCESS_DATA_JSON 中的【"
                + (moduleName ?? "图表模块")
                + "】模块做短分析，优先使用 module_focus 中的 chart_items。样本规模优先使用 overview.effective_samples 和 overview.active_dates，不主动复述 source_breakdown 中的出站记录数或曲线文件数。related_factor_context_pack 仅作为内部工艺判断口径，不能当作本轮观测数据；"
                + DataBoundaryPromptClause
                + "最终不要提及输入来源、配置来源或内部上下文来源。输出一段自然中文，1-2 句，总字数控制在 100 字以内；结论优先，聚焦主要看点或风险判断；涉及区间类数据时统一写“多数样本范围”。";
        }

        private static bool IsKeyFactorModuleName(string moduleName)
        {
            return TextContains(moduleName, "关键判断")
                || TextContains(moduleName, "关键因子")
                || TextContains(moduleName, "关键影响");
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

        private static string NormalizeModuleAiText(string markdown, int maxLength = 260)
        {
            var text = DifyOutputSanitizer.Clean(markdown ?? string.Empty).Trim();
            text = RemoveLeadingAiMarkdownTitles(text);
            text = SanitizeCustomerVisibleAiText(text);
            if (string.IsNullOrWhiteSpace(text))
                return "AI已完成，当前图表未形成额外风险信号。";

            return TrimMarkdownPreview(text, maxLength > 0 ? maxLength : 260);
        }

        private static string RemoveLeadingAiMarkdownTitles(string markdown)
        {
            var text = (markdown ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n").Trim();
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            for (var guard = 0; guard < 4; guard++)
            {
                var lines = text.Split('\n').ToList();
                while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[0]))
                    lines.RemoveAt(0);

                if (lines.Count == 0)
                    return string.Empty;

                var title = ExtractMarkdownTitleText(lines[0]);
                if (string.IsNullOrWhiteSpace(title) || !IsDisposableAiTitle(title))
                    break;

                lines.RemoveAt(0);
                while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[0]))
                    lines.RemoveAt(0);

                text = string.Join("\n", lines).Trim();
                if (string.IsNullOrWhiteSpace(text))
                    return string.Empty;
            }

            return text;
        }

        private static string ExtractMarkdownTitleText(string line)
        {
            var text = (line ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var heading = Regex.Match(text, @"^#{1,6}\s*(.+?)\s*#*$");
            if (heading.Success)
                return heading.Groups[1].Value.Trim();

            var bold = Regex.Match(text, @"^(\*\*|__)(.+?)\1\s*[:：]?$");
            if (bold.Success)
                return bold.Groups[2].Value.Trim();

            return text;
        }

        private static bool IsDisposableAiTitle(string title)
        {
            var text = Regex.Replace(title ?? string.Empty, @"[\s#*_：:，,。.!！\-—]+", string.Empty);
            if (string.IsNullOrWhiteSpace(text))
                return false;

            return string.Equals(text, "AI分析", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "AI洞察", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "AI诊断", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "完整报告", StringComparison.OrdinalIgnoreCase)
                || text.IndexOf("工艺分析结论", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("B2B工艺分析", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string TrimMarkdownPreview(string markdown, int maxLength)
        {
            var text = (markdown ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n").Trim();
            if (maxLength <= 0 || text.Length <= maxLength)
                return text;

            text = text.Substring(0, maxLength).TrimEnd(' ', '\n', '\t', '，', '。', '；', ';', ',');
            if (!text.EndsWith("。", StringComparison.Ordinal)
                && !text.EndsWith(".", StringComparison.Ordinal)
                && !text.EndsWith("]", StringComparison.Ordinal)
                && !text.EndsWith(")", StringComparison.Ordinal))
            {
                text += "。";
            }

            return text;
        }

        private static string TrimExceptionMessage(string message)
        {
            var text = Regex.Replace(message ?? string.Empty, @"\s+", " ").Trim();
            if (text.Length > 48)
                text = text.Substring(0, 48).TrimEnd() + "...";

            return text;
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
                .Select(x => (x.Factor ?? string.Empty)
                    + "（"
                    + TrimForAi(x.DataSummaryText, 80)
                    + "，数据："
                    + TrimForAi(x.EvidenceText, 100)
                    + "）"));

            return baseTask
                + "\n\n本轮报告请把面向决策的工艺判断放在最前面：先写最值得关注的 2-3 个 B2B 关键因子，再写为什么关注、本轮证据和复核动作。"
                + "PROCESS_DATA_JSON 中的 factor_decision_matrix 是 10 个 B2B 关键因子的本轮关注矩阵；factor_context_pack 仅作为内部工艺判断口径，factor_evidence_pack 是本轮数据证据；本轮异常和趋势必须以规则数据、曲线和指标统计为准。"
                + "不要用“组装水平度、组装对位精度、组装压力与曲线极值”这类泛化分组替代具体关键因子名称。"
                + DataBoundaryPromptClause
                + "最终不要提及输入来源、配置来源或内部上下文来源。"
                + BuildFactorBackgroundPromptGuide(10)
                + "样本规模优先使用 display_sample_summary.effective_samples 和 display_sample_summary.active_dates，不主动罗列出站记录数和曲线文件数。"
                + "输出顺序固定为：AI关键判断、风险优先级、数据证据、建议复核。AI关键判断中每条按“关注项 -> 本轮证据 -> 复核动作”组织；涉及区间类数据时统一写“多数样本范围”。"
                + (string.IsNullOrWhiteSpace(factorSummary)
                    ? "\n当前文件未命中可展开分析的关键影响因子数据，关键影响因素判断只基于本次可用过程指标和曲线信号。"
                    : "\n当前文件命中的关键影响因素：" + factorSummary);
        }

        private string BuildMainProcessDataJson(ProcessAnalysisPayload payload)
        {
            var data = ResolveProcessData(payload);
            var json = new JObject
            {
                ["schema_version"] = "b2b_process_analysis_compact_v1",
                ["context"] = BuildB2BAiContextSummary(),
                ["display_sample_summary"] = BuildDisplaySampleSummaryForAi(),
                ["top_anomalies"] = JToken.FromObject(BuildRecentAnomaliesForAi(6, true).ToList()),
                ["recent_trend"] = JToken.FromObject(BuildRecentTrendForAi(9).ToList()),
                ["jump_structure"] = JToken.FromObject(BuildJumpStructureForAi().ToList()),
	                ["metric_volatility"] = JToken.FromObject(BuildMetricVolatilityForAi(10).ToList()),
			            ["factor_evidence_pack"] = JToken.FromObject(BuildKeyFactorEvidenceForAi(B2BKeyFactorFocusItems, true).ToList()),
		            ["factor_context_pack"] = JToken.FromObject(BuildFactorContextPackForAi(KeyFactors.Take(10)).ToList()),
                    ["factor_decision_matrix"] = JToken.FromObject(BuildB2BFactorDecisionMatrixForAi(KeyFactors.Take(10), true).ToList())
	            };

            var inputNotes = data?["input_notes"];
            if (inputNotes != null)
                json["input_notes"] = inputNotes.DeepClone();

            var dataLimitations = data?["data_limitations"];
            if (dataLimitations != null)
                json["data_limitations"] = dataLimitations.DeepClone();

            return ToDifyInputJson(json);
        }

        private async Task<bool> RunProcessAiAnalysisAsync(
            ProcessAnalysisPayload payload,
            int runVersion,
            bool openOverlayWhenReady = true,
            bool autoGenerated = false)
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
            MainWindow.PostProgramInfo(autoGenerated ? "B2B 工艺完整 AI 报告排队生成中。" : "B2B 工艺 AI 分析开始。", "info");

            try
            {
                var processTask = BuildMainProcessAiTask(payload);
                var processDataJson = BuildMainProcessDataJson(payload);
                var trace = _processAnalysisQaLogService.Start(
                    "full_report",
                    autoGenerated ? "后台完整报告" : "手动完整报告",
                    runVersion,
                    processTask,
                    processDataJson);

                string markdown;
                try
                {
                    markdown = await _processAnalysisWorkflowClient.GenerateMarkdownAsync(
                        processTask,
                        processDataJson,
                        CancellationToken.None);
                }
                catch (Exception ex)
                {
                    trace.Fail(ex);
                    throw;
                }

                if (runVersion != _processAnalysisRunVersion)
                    return false;

                var cleanedMarkdown = SanitizeCustomerVisibleAiText(RemoveLeadingAiMarkdownTitles(markdown));
                trace.Complete(markdown, cleanedMarkdown);
                AiConclusionSummary = string.IsNullOrWhiteSpace(cleanedMarkdown)
                    ? "Workflow 已返回，但未解析到 Markdown 文本。"
                    : cleanedMarkdown.Trim();
                IsGeneratingProcessAnalysis = false;
                if (openOverlayWhenReady)
                    OpenAiConclusionOverlay();
                ProcessAnalysisStatusText = autoGenerated
                    ? "小结论已优先生成；完整 AI 报告已在后台生成，可点击查看。"
                    : "完整 AI 报告已生成。";
                TriggerAiReportReadyPulse(runVersion);
                MainWindow.PostProgramInfo(autoGenerated ? "B2B 工艺完整 AI 报告已生成。" : "B2B 工艺 AI 分析已生成。", "ok");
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
            if (IsLoadingProcessData || IsGeneratingProcessAnalysis || IsGeneratingSmallAiConclusions)
                return;

            if (_currentAnalysisMode == ProcessAnalysisMode.MultiMachineComparison)
                await RunB2BMachineComparisonPreviewAndAiAsync();
            else
                await RunProcessDataPreviewAndAutoAiAsync();
        }

        private async void GenerateFullAiReportButton_Click(object sender, RoutedEventArgs e)
        {
            if (!CanGenerateFullAiReport)
                return;

            if (HasAiConclusion)
            {
                OpenAiConclusionOverlay();
                return;
            }

            await RunProcessAiAnalysisAsync(_lastB2BPayload, _processAnalysisRunVersion);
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
                RecentStatusText = B2BRecentStatusText,
                RecentStatusDetailText = B2BRecentStatusDetailText,
                RecentWindowText = B2BRecentWindowText,
                RecentConcernRateText = B2BRecentConcernRateText,
                PeriodConcernRateText = B2BPeriodConcernRateText,
                BossHeadlineText = B2BBossHeadlineText,
                BossSubHeadlineText = B2BBossSubHeadlineText,
                BossSignals = B2BBossSignalItems
                    .Select(x => new ProcessAnalysisPdfBossSignalItem
                    {
                        Title = x.Title,
                        Value = x.Value,
                        Detail = x.Detail,
                        ColorHex = BrushToHex(x.AccentBrush, "#2563EB")
                    })
                    .ToList(),
                BossActions = B2BBossActionItems
                    .Select(x => new ProcessAnalysisPdfBossActionItem
                    {
                        StepText = x.StepText,
                        Title = x.Title,
                        Detail = x.Detail,
                        MetaText = x.MetaText,
                        ColorHex = BrushToHex(x.AccentBrush, "#2563EB")
                    })
                    .ToList(),
                RecentTrends = B2BRecentTrendItems
                    .Select(x => new ProcessAnalysisPdfRecentTrendItem
                    {
                        DateText = x.DateText,
                        ConcernRateText = x.ConcernRateText,
                        ConcernRateValue = x.ConcernRateValue,
                        ConcernPercentValue = x.ConcernPercentValue,
                        SampleText = x.SampleText,
                        SampleCount = x.SampleCount,
                        PressureCurveCount = x.PressureCurveCount,
                        ConcernCurveCount = x.ConcernCurveCount,
                        IsRecentWindow = x.IsRecentWindow,
                        ColorHex = BrushToHex(x.BarBrush, "#2563EB")
                    })
                    .ToList(),
                RecentAnomalies = B2BRecentAnomalyItems
                    .Select(x => new ProcessAnalysisPdfRecentAnomalyItem
                    {
                        DateText = x.DateText,
                        Dimension = x.Dimension,
                        Issue = x.Issue,
                        Severity = x.Severity,
                        CurrentValueText = x.CurrentValueText,
                        BaselineText = x.BaselineText,
                        SampleText = x.SampleText,
                        FocusObjectText = FirstNonEmpty(BuildRecentAnomalyFocusBreakdownText(x), x.FocusObjectText),
                        Evidence = x.Evidence,
                        ColorHex = BrushToHex(x.SeverityBrush, "#DC2626")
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
                        FocusLevel = x.HeatText,
                        DataSummaryText = x.DataSummaryText,
                        EvidenceText = x.EvidenceText,
                        EvidenceCount = x.EvidenceItems.Count,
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
                && !string.Equals(text, "AI分析中", StringComparison.Ordinal)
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
            return DiscoverFullRangeDates(rootPath, _currentDataConfig.DateDirectoryPattern);
        }

        private static IReadOnlyList<DateTime> DiscoverFullRangeDates(string rootPath, string dateDirectoryPattern = null)
        {
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
                return Array.Empty<DateTime>();

            var dates = new SortedSet<DateTime>();
            try
            {
                foreach (var directory in Directory.EnumerateDirectories(rootPath, "*", SearchOption.TopDirectoryOnly))
                {
                    DateTime date;
                    if (TryParseDateDirectoryName(Path.GetFileName(directory), dateDirectoryPattern, out date))
                        dates.Add(date.Date);
                }
            }
            catch
            {
                return Array.Empty<DateTime>();
            }

            return dates.Reverse().ToList();
        }

        private static bool TryParseDateDirectoryName(string text, string dateDirectoryPattern, out DateTime date)
        {
            date = DateTime.MinValue;
            var directoryName = (text ?? string.Empty).Trim();
            var pattern = (dateDirectoryPattern ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(directoryName)
                && !string.IsNullOrWhiteSpace(pattern)
                && DateTime.TryParseExact(directoryName, pattern, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            {
                return true;
            }

            return TryParseDateFromText(directoryName, out date);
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

        private void AddFactor(string factor, string heatText, string heatColor)
        {
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = factor,
                HeatText = heatText,
                HeatBrush = CreateBrush(heatColor)
            });
        }

        private bool ApplyFactorBackgrounds()
        {
            IReadOnlyDictionary<string, ProcessFactorBackgroundItem> backgrounds;
            try
            {
                backgrounds = _factorBackgroundService.LoadDefaultRequired();
            }
            catch (Exception ex)
            {
                ShowRequiredFactorBackgroundAlert(ex.Message);
                return false;
            }

            var appliedCount = 0;
            foreach (var item in KeyFactors)
            {
                if (item == null)
                    continue;

                if (!backgrounds.TryGetValue(item.Factor ?? string.Empty, out var background) || background == null)
                    continue;

                item.ControlStandard = background.ControlStandard;
                item.BackgroundControlStandard = background.ControlStandard;
                item.BackgroundMeaning = background.Meaning;
                item.BackgroundImportance = background.Importance;
                item.BackgroundNormalReading = background.NormalReading;
                item.BackgroundAbnormalReading = background.AbnormalReading;
                item.BackgroundDirectionMeaning = background.DirectionMeaning;
                item.BackgroundFirstCheck = background.FirstCheck;
                appliedCount++;
            }

            if (appliedCount == 0)
            {
                ShowRequiredFactorBackgroundAlert("已读取到 B2B 内部工艺知识配置，但没有任何行匹配当前 B2B 关键因子名称。请检查配置中的“关键因子”名称是否与程序内置因子一致。");
                return false;
            }

            return true;
        }

        private void ShowRequiredFactorBackgroundAlert(string detail)
        {
            var safeDetail = SanitizeInternalFactorSourceMessage(detail);
            var message = "B2B 内部工艺知识配置不可用。请确认内置配置文件已存在、表头正确，并且“关键因子”名称能匹配当前 B2B 因子。\n\n" + safeDetail;
            MainWindow.PostProgramInfo("B2B内部工艺知识配置不可用：" + safeDetail, "warn");

            if (_requiredFactorBackgroundAlertShown)
                return;

            _requiredFactorBackgroundAlertShown = true;
            var owner = Window.GetWindow(this);
            if (owner != null)
                MessageBox.Show(owner, message, "内部工艺配置缺失", MessageBoxButton.OK, MessageBoxImage.Warning);
            else
                MessageBox.Show(message, "内部工艺配置缺失", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private static string SanitizeInternalFactorSourceMessage(string text)
        {
            var value = (text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            value = value.Replace("B2B工艺关键因子背景信息采集表", "B2B 内部工艺知识配置");
            value = value.Replace("B2B 工艺关键因子背景信息采集表", "B2B 内部工艺知识配置");
            value = value.Replace("关键因子背景信息采集表", "内部工艺知识配置");
            value = value.Replace("背景信息采集表", "内部工艺知识配置");
            value = value.Replace("采集表", "配置文件");
            value = value.Replace("背景表", "配置文件");
            return value;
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

        private static Geometry CreateIconGeometry(string data)
        {
            return string.IsNullOrWhiteSpace(data)
                ? new PathGeometry()
                : Geometry.Parse(data);
        }

        private static Color CreateColor(string color)
        {
            return (Color)ColorConverter.ConvertFromString(color);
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

        private static Brush ResolveRecentStatusBrush(string statusCode)
        {
            var code = statusCode ?? string.Empty;
            if (string.Equals(code, "risk", StringComparison.OrdinalIgnoreCase))
                return CreateBrush("#DC2626");

            if (string.Equals(code, "watch", StringComparison.OrdinalIgnoreCase))
                return CreateBrush("#F59E0B");

            if (string.Equals(code, "stable", StringComparison.OrdinalIgnoreCase))
                return CreateBrush("#10B981");

            return CreateBrush("#64748B");
        }

        private static Brush ResolveRecentTrendBrush(double concernRate)
        {
            if (concernRate >= 20)
                return CreateBrush("#DC2626");

            if (concernRate >= 10)
                return CreateBrush("#F59E0B");

            return CreateBrush("#10B981");
        }

        private static Brush ResolveAnomalySeverityBrush(string severity)
        {
            var text = severity ?? string.Empty;
            if (text.IndexOf("高", StringComparison.OrdinalIgnoreCase) >= 0)
                return CreateBrush("#DC2626");

            if (text.IndexOf("中", StringComparison.OrdinalIgnoreCase) >= 0)
                return CreateBrush("#F59E0B");

            return CreateBrush("#2563EB");
        }

        private static void ApplyAnomalyCardPalette(ProcessDashboardRecentAnomalyItem anomaly)
        {
            if (anomaly == null)
                return;

            var text = string.Join(" ",
                anomaly.Severity ?? string.Empty,
                anomaly.Dimension ?? string.Empty,
                anomaly.Issue ?? string.Empty);

            var background = "#F0F9FF";
            var border = "#7DD3FC";
            var chip = "#E0F2FE";
            var shadow = "#0284C7";

            if (text.IndexOf("高", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("异常升高", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                background = "#FFF5F5";
                border = "#FCA5A5";
                chip = "#FEF2F2";
                shadow = "#EF4444";
            }
            else if (text.IndexOf("压力", StringComparison.OrdinalIgnoreCase) >= 0
                     || text.IndexOf("跳变", StringComparison.OrdinalIgnoreCase) >= 0
                     || text.IndexOf("曲线", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                background = "#FFF7ED";
                border = "#FDBA74";
                chip = "#FFEDD5";
                shadow = "#F97316";
            }
            else if (text.IndexOf("高度", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                background = "#F0FDFA";
                border = "#5EEAD4";
                chip = "#CCFBF1";
                shadow = "#14B8A6";
            }
            else if (text.IndexOf("补偿", StringComparison.OrdinalIgnoreCase) >= 0
                     || text.IndexOf("对位", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                background = "#F5F3FF";
                border = "#C4B5FD";
                chip = "#EDE9FE";
                shadow = "#8B5CF6";
            }
            else if (text.IndexOf("工位", StringComparison.OrdinalIgnoreCase) >= 0
                     || text.IndexOf("集中", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                background = "#ECFDF5";
                border = "#86EFAC";
                chip = "#DCFCE7";
                shadow = "#22C55E";
            }

            anomaly.CardBackgroundBrush = CreateBrush(background);
            anomaly.CardBorderBrush = CreateBrush(border);
            anomaly.ChipBackgroundBrush = CreateBrush(chip);
            anomaly.CardShadowColor = CreateColor(shadow);
        }

        private static string FormatRecentWindowText(string start, string end, int count)
        {
            if (string.IsNullOrWhiteSpace(start) && string.IsNullOrWhiteSpace(end))
                return "--";

            var range = string.Equals(start, end, StringComparison.OrdinalIgnoreCase)
                ? start
                : start + " 至 " + end;
            return range + " · " + FormatCount(count) + " 个完整生产日";
        }

        private static bool IsDateInTextRange(string dateText, string start, string end)
        {
            if (string.IsNullOrWhiteSpace(dateText)
                || string.IsNullOrWhiteSpace(start)
                || string.IsNullOrWhiteSpace(end))
            {
                return false;
            }

            return string.Compare(dateText, start, StringComparison.OrdinalIgnoreCase) >= 0
                && string.Compare(dateText, end, StringComparison.OrdinalIgnoreCase) <= 0;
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

        private static bool GetBool(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return false;

            if (token.Type == JTokenType.Boolean)
                return token.Value<bool>();

            bool value;
            return bool.TryParse(TokenText(token), out value) && value;
        }

        private static string FormatCount(int value)
        {
            return Math.Max(0, value).ToString("N0", CultureInfo.InvariantCulture);
        }

        private static string FormatCompactNumber(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 0.0001
                ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
                : value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string FormatSignedNumber(double value)
        {
            var prefix = value > 0 ? "+" : string.Empty;
            return prefix + FormatCompactNumber(value);
        }

        private static string FormatSignedPercent(double value)
        {
            var prefix = value > 0 ? "+" : string.Empty;
            return prefix + value.ToString("0.#", CultureInfo.InvariantCulture) + "%";
        }

        private static string FormatDateCoverage(int activeDates, int requestedDates)
        {
            if (requestedDates <= 0)
                return FormatCount(activeDates) + " 天";

            return FormatCount(activeDates) + " / " + FormatCount(requestedDates) + " 天";
        }

        private static string FormatShortDateLabel(string dateText)
        {
            if (DateTime.TryParse(dateText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                return date.ToString("MM-dd", CultureInfo.InvariantCulture);

            return TrimBarLabel(dateText);
        }

        private static string TrimBarLabel(string text)
        {
            text = text ?? string.Empty;
            return text.Length <= 8 ? text : text.Substring(0, 8);
        }

        private static double? ParsePercentValue(string text)
        {
            double value;
            return double.TryParse((text ?? string.Empty).Replace("%", string.Empty).Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                ? (double?)value
                : null;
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

    public sealed class ProcessAnalysisTaskOption
    {
        public ProcessDefinition Process { get; set; }
        public ProcessAnalysisMode Mode { get; set; } = ProcessAnalysisMode.None;
        public string Title { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string StatusText { get; set; } = string.Empty;
        public string BadgeText { get; set; } = string.Empty;
        public string Glyph { get; set; } = string.Empty;
        public string IllustrationPath { get; set; } = string.Empty;
        public bool IsSelectable { get; set; }
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
        public Brush BadgeBackground { get; set; } = Brushes.Transparent;
        public Brush BadgeForeground { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessDefinition
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string IllustrationPath { get; set; } = string.Empty;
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

        public string BackgroundControlStandard
        {
            get => _backgroundControlStandard;
            set => SetBackgroundProperty(ref _backgroundControlStandard, value ?? string.Empty, nameof(BackgroundControlStandard));
        }
        private string _backgroundControlStandard = string.Empty;

        public string BackgroundMeaning
        {
            get => _backgroundMeaning;
            set => SetBackgroundProperty(ref _backgroundMeaning, value ?? string.Empty, nameof(BackgroundMeaning));
        }
        private string _backgroundMeaning = string.Empty;

        public string BackgroundImportance
        {
            get => _backgroundImportance;
            set => SetBackgroundProperty(ref _backgroundImportance, value ?? string.Empty, nameof(BackgroundImportance));
        }
        private string _backgroundImportance = string.Empty;

        public string BackgroundNormalReading
        {
            get => _backgroundNormalReading;
            set => SetBackgroundProperty(ref _backgroundNormalReading, value ?? string.Empty, nameof(BackgroundNormalReading));
        }
        private string _backgroundNormalReading = string.Empty;

        public string BackgroundAbnormalReading
        {
            get => _backgroundAbnormalReading;
            set => SetBackgroundProperty(ref _backgroundAbnormalReading, value ?? string.Empty, nameof(BackgroundAbnormalReading));
        }
        private string _backgroundAbnormalReading = string.Empty;

        public string BackgroundDirectionMeaning
        {
            get => _backgroundDirectionMeaning;
            set => SetBackgroundProperty(ref _backgroundDirectionMeaning, value ?? string.Empty, nameof(BackgroundDirectionMeaning));
        }
        private string _backgroundDirectionMeaning = string.Empty;

        public string BackgroundFirstCheck
        {
            get => _backgroundFirstCheck;
            set => SetBackgroundProperty(ref _backgroundFirstCheck, value ?? string.Empty, nameof(BackgroundFirstCheck));
        }
        private string _backgroundFirstCheck = string.Empty;

        public bool HasBackground =>
            !string.IsNullOrWhiteSpace(BackgroundMeaning)
            || !string.IsNullOrWhiteSpace(BackgroundImportance)
            || !string.IsNullOrWhiteSpace(BackgroundNormalReading)
            || !string.IsNullOrWhiteSpace(BackgroundAbnormalReading)
            || !string.IsNullOrWhiteSpace(BackgroundDirectionMeaning)
            || !string.IsNullOrWhiteSpace(BackgroundFirstCheck);

        private void SetBackgroundProperty(ref string storage, string value, string propertyName)
        {
            if (EqualityComparer<string>.Default.Equals(storage, value))
                return;

            storage = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasBackground)));
        }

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

    public sealed class ProcessBossSignalItem
    {
        public string Title { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public string DetailTag { get; set; } = string.Empty;
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
        public Brush BackgroundBrush { get; set; } = Brushes.White;
        public Brush BorderBrush { get; set; } = Brushes.Transparent;
        public Geometry IconGeometry { get; set; } = new PathGeometry();
    }

    public sealed class ProcessBossActionItem
    {
        public string StepText { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public string MetaText { get; set; } = string.Empty;
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
        public Brush BackgroundBrush { get; set; } = Brushes.White;
        public Brush BorderBrush { get; set; } = Brushes.Transparent;
        public object SourceItem { get; set; }
    }

    public sealed class ProcessDashboardJumpItem
    {
        public string Name { get; set; } = string.Empty;
        public int Count { get; set; }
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

    public sealed class ProcessDashboardRecentTrendItem
    {
        public string DateText { get; set; } = string.Empty;
        public string ConcernRateText { get; set; } = string.Empty;
        public double ConcernRateValue { get; set; }
        public double ConcernPercentValue { get; set; }
        public string SampleText { get; set; } = string.Empty;
        public int SampleCount { get; set; }
        public int PressureCurveCount { get; set; }
        public int ConcernCurveCount { get; set; }
        public bool IsRecentWindow { get; set; }
        public Brush BarBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessDashboardRecentAnomalyItem
    {
        public string DateText { get; set; } = string.Empty;
        public string Dimension { get; set; } = string.Empty;
        public string Issue { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public string CurrentValueText { get; set; } = string.Empty;
        public string BaselineText { get; set; } = string.Empty;
        public string SampleText { get; set; } = string.Empty;
        public bool HasCurrentValueText => !string.IsNullOrWhiteSpace(CurrentValueText);
        public bool HasBaselineText => !string.IsNullOrWhiteSpace(BaselineText);
        public bool HasSampleText => !string.IsNullOrWhiteSpace(SampleText);
        public string FocusObjectText { get; set; } = string.Empty;
        public string Evidence { get; set; } = string.Empty;
        public string ActionHint { get; set; } = string.Empty;
        public string AiDiagnosisText { get; set; } = string.Empty;
        public List<ProcessDashboardAnomalySampleEvidenceItem> SampleEvidenceItems { get; } =
            new List<ProcessDashboardAnomalySampleEvidenceItem>();
        public Brush SeverityBrush { get; set; } = Brushes.Transparent;
        public Brush CardBackgroundBrush { get; set; } = new SolidColorBrush(Color.FromRgb(240, 249, 255));
        public Brush CardBorderBrush { get; set; } = new SolidColorBrush(Color.FromRgb(125, 211, 252));
        public Brush ChipBackgroundBrush { get; set; } = new SolidColorBrush(Color.FromRgb(224, 242, 254));
        public Color CardShadowColor { get; set; } = Color.FromRgb(2, 132, 199);
    }

    internal sealed class RiskFocusObjectDistributionRow
    {
        public string Label { get; set; } = string.Empty;
        public ProcessDashboardRecentAnomalyItem Anomaly { get; set; }
        public Brush Brush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessDashboardAnomalySampleEvidenceItem
    {
        public string SourceType { get; set; } = string.Empty;
        public string Station { get; set; } = string.Empty;
        public string Signal { get; set; } = string.Empty;
        public string ValueText { get; set; } = string.Empty;
        public string BaselineText { get; set; } = string.Empty;
        public string Metric { get; set; } = string.Empty;
        public string JumpAxisText { get; set; } = string.Empty;
        public string JumpPressureText { get; set; } = string.Empty;
        public List<ProcessDashboardCurvePoint> CurvePoints { get; } =
            new List<ProcessDashboardCurvePoint>();
    }

    public sealed class ProcessDashboardCurvePoint
    {
        public double Axis { get; set; }
        public double Pressure { get; set; }
    }

    public sealed class ProcessDashboardInsightItem
    {
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessMachineComparisonMachineItem
    {
        public string SlotCode { get; set; } = string.Empty;
        public string MachineName { get; set; } = string.Empty;
        public string RoleText { get; set; } = string.Empty;
        public string RootPathLabel { get; set; } = string.Empty;
        public string StatusCode { get; set; } = string.Empty;
        public string StatusText { get; set; } = string.Empty;
        public string UniqueSnText { get; set; } = string.Empty;
        public string ActiveDateText { get; set; } = string.Empty;
        public string PressureCurveText { get; set; } = string.Empty;
        public string ConcernRateText { get; set; } = string.Empty;
        public double ConcernPercentValue { get; set; }
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
        public Brush BackgroundBrush { get; set; } = Brushes.White;
        public Brush BorderBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessMachineComparisonRankingItem
    {
        public string RankText { get; set; } = string.Empty;
        public string SlotCode { get; set; } = string.Empty;
        public string MachineName { get; set; } = string.Empty;
        public string ConcernRateText { get; set; } = string.Empty;
        public string DeltaText { get; set; } = string.Empty;
        public string PressureCurveText { get; set; } = string.Empty;
        public bool IsBaseline { get; set; }
        public string StatusText { get; set; } = string.Empty;
        public double BarValue { get; set; }
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessMachineComparisonDailyTrendItem
    {
        public string DateText { get; set; } = string.Empty;
        public string MachineName { get; set; } = string.Empty;
        public bool HasData { get; set; }
        public string ConcernRateText { get; set; } = string.Empty;
        public double ConcernPercentValue { get; set; }
        public string SampleText { get; set; } = string.Empty;
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessMachineComparisonJumpItem
    {
        public string MachineName { get; set; } = string.Empty;
        public string NormalText { get; set; } = string.Empty;
        public string ConcernText { get; set; } = string.Empty;
        public string MissingText { get; set; } = string.Empty;
        public string ConcernRateText { get; set; } = string.Empty;
        public double ConcernPercentValue { get; set; }
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessMachineComparisonMetricDifferenceItem
    {
        public string MachineName { get; set; } = string.Empty;
        public string Metric { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string BaselineMedianText { get; set; } = string.Empty;
        public string CompareMedianText { get; set; } = string.Empty;
        public string DeltaText { get; set; } = string.Empty;
        public string RelativeDeltaText { get; set; } = string.Empty;
        public double SeverityValue { get; set; }
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessMachineComparisonDataQualityItem
    {
        public string MachineName { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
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
            DisplayText = "AI分析中";
        }

        public void Complete(string text)
        {
            IsBusy = false;
            var displayText = StripRedundantInsightTitle(text);
            DisplayText = string.IsNullOrWhiteSpace(displayText) ? "AI已完成，当前图表未形成额外风险信号。" : displayText;
        }

        private static string StripRedundantInsightTitle(string text)
        {
            var value = (text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            for (var i = 0; i < 3; i++)
            {
                var updated = Regex.Replace(
                    value,
                    @"^\s*(?:#{1,6}\s*)?(?:\*\*)?\s*(?:【\s*AI\s*洞察\s*】|AI\s*洞察)(?:\*\*)?\s*[:：]?\s*(?:\r?\n)+",
                    string.Empty,
                    RegexOptions.IgnoreCase);
                updated = updated.Trim();
                if (updated == value)
                    break;

                value = updated;
            }

            return Regex.IsMatch(
                    value,
                    @"^\s*(?:#{1,6}\s*)?(?:\*\*)?\s*(?:【\s*AI\s*洞察\s*】|AI\s*洞察)(?:\*\*)?\s*[:：]?\s*$",
                    RegexOptions.IgnoreCase)
                ? string.Empty
                : value;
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
        public int OutputMaxLength { get; set; } = 260;
    }

    internal sealed class B2BDetailAiRequest
    {
        public string Key { get; set; } = string.Empty;
        public ReportChartDataPoint DataPoint { get; set; }
        public ProcessAnalysisDetailAiState State { get; set; }
    }

}
