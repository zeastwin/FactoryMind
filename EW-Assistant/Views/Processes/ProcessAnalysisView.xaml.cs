using EW_Assistant.Services.Processes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessAnalysisView : UserControl, INotifyPropertyChanged
    {
        public ObservableCollection<ProcessDefinition> ProcessOptions { get; } =
            new ObservableCollection<ProcessDefinition>();

        public ObservableCollection<ProcessFactorItem> KeyFactors { get; } =
            new ObservableCollection<ProcessFactorItem>();

        public ObservableCollection<ProcessRiskHighlight> RiskHighlights { get; } =
            new ObservableCollection<ProcessRiskHighlight>();

        public PointCollection PressureCurvePoints { get; } = new PointCollection();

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
        private DateTime? _startDate = DateTime.Today.AddDays(-6);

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
            }
        }
        private string _aiConclusionSummary = string.Empty;

        public string PressureCurveWindowText
        {
            get => _pressureCurveWindowText;
            private set
            {
                if (_pressureCurveWindowText == value)
                    return;

                _pressureCurveWindowText = value ?? string.Empty;
                OnPropertyChanged(nameof(PressureCurveWindowText));
            }
        }
        private string _pressureCurveWindowText = string.Empty;

        public string PressureJumpPointText
        {
            get => _pressureJumpPointText;
            private set
            {
                if (_pressureJumpPointText == value)
                    return;

                _pressureJumpPointText = value ?? string.Empty;
                OnPropertyChanged(nameof(PressureJumpPointText));
            }
        }
        private string _pressureJumpPointText = string.Empty;

        public string PressureJumpPointLabel
        {
            get => _pressureJumpPointLabel;
            private set
            {
                if (_pressureJumpPointLabel == value)
                    return;

                _pressureJumpPointLabel = value ?? string.Empty;
                OnPropertyChanged(nameof(PressureJumpPointLabel));
            }
        }
        private string _pressureJumpPointLabel = string.Empty;

        public double PressureJumpPointX { get; private set; }
        public double PressureJumpPointMarkerLeft { get; private set; }
        public double PressureJumpPointMarkerTop { get; private set; }
        public double PressureJumpLabelLeft { get; private set; }

        private ProcessPressureCurveWindow _pressureCurveWindow;
        private ProcessSnDataWindow _snDataWindow;
        private readonly ProcessDataSourceConfigService _processConfigService = new ProcessDataSourceConfigService();
        private ProcessDataSourceConfig _currentDataConfig;
        private string _currentProcessCode = string.Empty;

        public int HighAttentionCount
        {
            get => _highAttentionCount;
            private set
            {
                if (_highAttentionCount == value)
                    return;

                _highAttentionCount = value;
                OnPropertyChanged(nameof(HighAttentionCount));
            }
        }
        private int _highAttentionCount;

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

        public string ProcessDataConfigSummaryText
        {
            get => _processDataConfigSummaryText;
            private set
            {
                if (_processDataConfigSummaryText == value)
                    return;

                _processDataConfigSummaryText = value ?? string.Empty;
                OnPropertyChanged(nameof(ProcessDataConfigSummaryText));
            }
        }
        private string _processDataConfigSummaryText = string.Empty;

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
            SetDateRange(DateTime.Today.AddDays(-6), DateTime.Today);
        }

        private void ApplyProcess(ProcessDefinition process)
        {
            if (process == null)
                return;

            CurrentProcessName = process.Name;
            CurrentProcessStatus = process.Status;
            _currentProcessCode = process.Code ?? string.Empty;

            KeyFactors.Clear();
            RiskHighlights.Clear();
            PressureCurvePoints.Clear();
            HighAttentionCount = 0;

            if (process.Code == "B2B")
            {
                LoadB2BFramework();
                LoadCurrentProcessDataConfig();
                return;
            }

            DataSourceStatusText = "未接入";
            RuleStatusText = "未启用";
            ProcessDataConfigSummaryText = "当前工艺未启用数据配置。";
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
            AddFactor("压力曲线与跳变点", "15-20 N 跳变点，幅度待确认", "高关注", "#DC2626");
            AddFactor("压力与模组位置相互监控", "待确认", "高关注", "#DC2626");
            AddFactor("BTB 来料尺寸", "长宽尺寸", "待确认", "#F59E0B");
            AddFactor("CT", "单工艺 CT", "待确认", "#F59E0B");

            HighAttentionCount = KeyFactors.Count(x => string.Equals(x.HeatText, "高关注", System.StringComparison.Ordinal));
            DataSourceStatusText = "待接入";
            RuleStatusText = "待确认";

            RiskHighlights.Add(new ProcessRiskHighlight
            {
                Title = "高关注",
                CountText = HighAttentionCount + " 项",
                Description = "水平度、刚性、压力曲线、压力-位置监控",
                AccentBrush = CreateBrush("#DC2626")
            });
            RiskHighlights.Add(new ProcessRiskHighlight
            {
                Title = "待确认",
                CountText = "2 项",
                Description = "BTB 来料尺寸、CT",
                AccentBrush = CreateBrush("#F59E0B")
            });
            RiskHighlights.Add(new ProcessRiskHighlight
            {
                Title = "稳定窗口",
                CountText = "4 项",
                Description = "压力、对位、校准、速度",
                AccentBrush = CreateBrush("#10B981")
            });

            LoadB2BAiConclusion();
            LoadB2BPressureCurve();
        }

        private void LoadEmptyAnalysisFramework()
        {
            AiConclusionSummary = "待接入 AI Workflow 输出结论。";
            PressureCurveWindowText = "无曲线";
            PressureJumpPointText = "无跳变点";
            PressureJumpPointLabel = "未接入";
            SetPressureJumpPoint(0, 0);
        }

        private void LoadB2BAiConclusion()
        {
            AiConclusionSummary = "当前样例数据指向压力曲线在 15-20 N 区间存在跳变关注点，建议优先复核压力窗口、组装水平度与吸嘴/底座刚性。";
        }

        private void LoadB2BPressureCurve()
        {
            PressureCurveWindowText = "监控窗口 15-20 N";
            PressureJumpPointText = "跳变点待确认";
            PressureJumpPointLabel = "跳变点";

            PressureCurvePoints.Add(new Point(64, 188));
            PressureCurvePoints.Add(new Point(120, 180));
            PressureCurvePoints.Add(new Point(176, 166));
            PressureCurvePoints.Add(new Point(232, 146));
            PressureCurvePoints.Add(new Point(288, 124));
            PressureCurvePoints.Add(new Point(344, 101));
            PressureCurvePoints.Add(new Point(388, 63));
            PressureCurvePoints.Add(new Point(428, 88));
            PressureCurvePoints.Add(new Point(488, 78));
            PressureCurvePoints.Add(new Point(552, 70));
            PressureCurvePoints.Add(new Point(608, 64));
            PressureCurvePoints.Add(new Point(664, 60));
            SetPressureJumpPoint(388, 63);
            OnPropertyChanged(nameof(PressureCurvePoints));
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
                ProcessDataConfigSummaryText = "未读取到当前工艺配置。";
                return;
            }

            ProcessDataConfigSummaryText = _currentDataConfig.Summary;
            DataSourceStatusText = _currentDataConfig.HasAnyPath ? "已配置" : "待配置";
            RuleStatusText = _currentDataConfig.HasQueryPath ? "3项待验证" : "待配置";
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
                _snDataWindow.Activate();
                return;
            }

            if (_currentDataConfig == null)
                LoadCurrentProcessDataConfig();

            _snDataWindow = new ProcessSnDataWindow(
                _currentDataConfig,
                GetQueryDates(),
                CurrentProcessName,
                DateRangeText)
            {
                Owner = Window.GetWindow(this)
            };
            _snDataWindow.Closed += (_, __) => _snDataWindow = null;
            _snDataWindow.Show();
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

        private void ApplyPressureCurveFeature(PressureCurveFeature feature)
        {
            if (feature == null || feature.Points == null || feature.Points.Count == 0)
                return;

            PressureCurveWindowText = "监控窗口 15-20 N";
            PressureJumpPointText = feature.HasJump
                ? $"跳变 {feature.JumpPressure:0.###} N，Δ={feature.JumpDelta:0.###}"
                : "跳变点未识别";
            PressureJumpPointLabel = "条码曲线";

            PressureCurvePoints.Clear();
            var points = NormalizePressureCurvePoints(feature.Points, 64, 664, 60, 188, 120);
            foreach (var point in points)
                PressureCurvePoints.Add(point);

            if (feature.HasJump)
            {
                var jumpPoint = FindNearestNormalizedPoint(feature, points);
                SetPressureJumpPoint(jumpPoint.X, jumpPoint.Y);
            }
            else if (PressureCurvePoints.Count > 0)
            {
                SetPressureJumpPoint(PressureCurvePoints[0].X, PressureCurvePoints[0].Y);
            }

            OnPropertyChanged(nameof(PressureCurvePoints));
        }

        private static List<Point> NormalizePressureCurvePoints(
            IReadOnlyList<PressureCurvePoint> source,
            double left,
            double right,
            double top,
            double bottom,
            int maxPoints)
        {
            var result = new List<Point>();
            if (source == null || source.Count == 0)
                return result;

            var minX = source.Min(x => x.Axis);
            var maxX = source.Max(x => x.Axis);
            var minY = source.Min(x => x.Pressure);
            var maxY = source.Max(x => x.Pressure);
            var xRange = Math.Max(0.0001, maxX - minX);
            var yRange = Math.Max(0.0001, maxY - minY);
            var step = Math.Max(1, source.Count / Math.Max(1, maxPoints));

            for (var i = 0; i < source.Count; i += step)
            {
                var item = source[i];
                var x = left + (item.Axis - minX) / xRange * (right - left);
                var y = bottom - (item.Pressure - minY) / yRange * (bottom - top);
                result.Add(new Point(x, y));
            }

            if (result.Count == 0 || !Equals(source[source.Count - 1], source[Math.Min(source.Count - 1, (result.Count - 1) * step)]))
            {
                var item = source[source.Count - 1];
                var x = left + (item.Axis - minX) / xRange * (right - left);
                var y = bottom - (item.Pressure - minY) / yRange * (bottom - top);
                result.Add(new Point(x, y));
            }

            return result;
        }

        private static Point FindNearestNormalizedPoint(PressureCurveFeature feature, IReadOnlyList<Point> normalized)
        {
            if (feature == null || feature.Points == null || feature.Points.Count == 0 || normalized == null || normalized.Count == 0)
                return new Point(388, 63);

            var index = 0;
            var bestDistance = double.MaxValue;
            for (var i = 0; i < feature.Points.Count; i++)
            {
                var distance = Math.Abs(feature.Points[i].Axis - feature.JumpAxis)
                    + Math.Abs(feature.Points[i].Pressure - feature.JumpPressure);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    index = i;
                }
            }

            var normalizedIndex = Math.Min(normalized.Count - 1, (int)Math.Round(index * (normalized.Count - 1) / Math.Max(1.0, feature.Points.Count - 1.0)));
            return normalized[normalizedIndex];
        }

        private void SetPressureJumpPoint(double x, double y)
        {
            PressureJumpPointX = x;
            PressureJumpPointMarkerLeft = x - 6;
            PressureJumpPointMarkerTop = y - 6;
            PressureJumpLabelLeft = x + 12;
            OnPropertyChanged(nameof(PressureJumpPointX));
            OnPropertyChanged(nameof(PressureJumpPointMarkerLeft));
            OnPropertyChanged(nameof(PressureJumpPointMarkerTop));
            OnPropertyChanged(nameof(PressureJumpLabelLeft));
        }

        private void OpenPressureCurveButton_Click(object sender, RoutedEventArgs e)
        {
            if (_pressureCurveWindow != null)
            {
                _pressureCurveWindow.Activate();
                return;
            }

            _pressureCurveWindow = new ProcessPressureCurveWindow
            {
                Owner = Window.GetWindow(this),
                DataContext = this
            };
            _pressureCurveWindow.Closed += (_, __) => _pressureCurveWindow = null;
            _pressureCurveWindow.Show();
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

    public sealed class ProcessRiskHighlight
    {
        public string Title { get; set; } = string.Empty;
        public string CountText { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }

}
