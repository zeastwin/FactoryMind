using System;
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

        public ObservableCollection<ProcessFocusItem> FocusItems { get; } =
            new ObservableCollection<ProcessFocusItem>();

        public string ProcessConfigSourceText { get; } = "配置源 独立工艺配置";

        public string ProcessConfigPathText { get; } = @"D:\DataAI\ProcessConfigs";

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

            KeyFactors.Clear();
            RiskHighlights.Clear();
            FocusItems.Clear();
            HighAttentionCount = 0;

            if (process.Code == "B2B")
            {
                LoadB2BFramework();
                return;
            }

            DataSourceStatusText = "未接入";
            RuleStatusText = "未启用";
            RefreshFocusItems();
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
            RefreshFocusItems();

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
        }

        private void RefreshFocusItems()
        {
            FocusItems.Clear();
            FocusItems.Add(new ProcessFocusItem
            {
                Title = "优先复核",
                ValueText = HighAttentionCount > 0 ? "水平度 / 刚性 / 压力曲线" : "暂无高关注项",
                AccentBrush = HighAttentionCount > 0 ? CreateBrush("#DC2626") : CreateBrush("#10B981")
            });
            FocusItems.Add(new ProcessFocusItem
            {
                Title = "待接入",
                ValueText = string.Equals(DataSourceStatusText, "待接入", StringComparison.Ordinal)
                    ? "压力曲线 / CT 原始数据"
                    : DataSourceStatusText,
                AccentBrush = CreateBrush("#F59E0B")
            });
            FocusItems.Add(new ProcessFocusItem
            {
                Title = "待固化",
                ValueText = string.Equals(RuleStatusText, "待确认", StringComparison.Ordinal)
                    ? "判定窗口 / 规则版本"
                    : RuleStatusText,
                AccentBrush = CreateBrush("#2563EB")
            });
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

    public sealed class ProcessFocusItem
    {
        public string Title { get; set; } = string.Empty;
        public string ValueText { get; set; } = string.Empty;
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }
}
