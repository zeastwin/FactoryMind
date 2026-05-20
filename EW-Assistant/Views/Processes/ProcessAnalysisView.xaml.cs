using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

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

        public ObservableCollection<string> LineOptions { get; } =
            new ObservableCollection<string>();

        public ObservableCollection<string> MachineOptions { get; } =
            new ObservableCollection<string>();

        public ObservableCollection<string> ProductOptions { get; } =
            new ObservableCollection<string>();

        public ObservableCollection<string> BatchOptions { get; } =
            new ObservableCollection<string>();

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

        public DateTime? SelectedAnalysisDate
        {
            get => _selectedAnalysisDate;
            set
            {
                if (_selectedAnalysisDate == value)
                    return;

                _selectedAnalysisDate = value;
                OnPropertyChanged(nameof(SelectedAnalysisDate));
                UpdateScopeSummary();
            }
        }
        private DateTime? _selectedAnalysisDate = DateTime.Today;

        public string SelectedLine
        {
            get => _selectedLine;
            set
            {
                if (SetString(ref _selectedLine, value, nameof(SelectedLine)))
                    UpdateScopeSummary();
            }
        }
        private string _selectedLine = string.Empty;

        public string SelectedMachine
        {
            get => _selectedMachine;
            set
            {
                if (SetString(ref _selectedMachine, value, nameof(SelectedMachine)))
                    UpdateScopeSummary();
            }
        }
        private string _selectedMachine = string.Empty;

        public string SelectedProduct
        {
            get => _selectedProduct;
            set
            {
                if (SetString(ref _selectedProduct, value, nameof(SelectedProduct)))
                    UpdateScopeSummary();
            }
        }
        private string _selectedProduct = string.Empty;

        public string SelectedBatch
        {
            get => _selectedBatch;
            set
            {
                if (SetString(ref _selectedBatch, value, nameof(SelectedBatch)))
                    UpdateScopeSummary();
            }
        }
        private string _selectedBatch = string.Empty;

        public string ScopeSummaryText
        {
            get => _scopeSummaryText;
            private set
            {
                if (_scopeSummaryText == value)
                    return;

                _scopeSummaryText = value ?? string.Empty;
                OnPropertyChanged(nameof(ScopeSummaryText));
            }
        }
        private string _scopeSummaryText = string.Empty;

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
            LoadFilterOptions();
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

        private void LoadFilterOptions()
        {
            LineOptions.Clear();
            LineOptions.Add("全部产线");
            LineOptions.Add("Line 1");
            LineOptions.Add("Line 2");

            MachineOptions.Clear();
            MachineOptions.Add("全部机台");
            MachineOptions.Add("当前机台");

            ProductOptions.Clear();
            ProductOptions.Add("全部产品");
            ProductOptions.Add("B2B");

            BatchOptions.Clear();
            BatchOptions.Add("全部批次");
            BatchOptions.Add("未指定批次");

            SelectedAnalysisDate = DateTime.Today;
            SelectedLine = LineOptions.FirstOrDefault();
            SelectedMachine = MachineOptions.FirstOrDefault();
            SelectedProduct = ProductOptions.FirstOrDefault();
            SelectedBatch = BatchOptions.FirstOrDefault();
            UpdateScopeSummary();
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

        private void UpdateScopeSummary()
        {
            var dateText = SelectedAnalysisDate.HasValue
                ? SelectedAnalysisDate.Value.ToString("yyyy-MM-dd")
                : "未选日期";
            ScopeSummaryText = string.Join(" / ", new[]
            {
                dateText,
                SelectedLine,
                SelectedMachine,
                SelectedProduct,
                SelectedBatch
            }.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        private bool SetString(ref string field, string value, string propertyName)
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
                return false;

            field = next;
            OnPropertyChanged(propertyName);
            return true;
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
