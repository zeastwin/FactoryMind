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

        public ObservableCollection<ProcessAnalysisStage> AnalysisStages { get; } =
            new ObservableCollection<ProcessAnalysisStage>();

        public ObservableCollection<ProcessRiskHighlight> RiskHighlights { get; } =
            new ObservableCollection<ProcessRiskHighlight>();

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

        private void ApplyProcess(ProcessDefinition process)
        {
            if (process == null)
                return;

            CurrentProcessName = process.Name;
            CurrentProcessStatus = process.Status;

            KeyFactors.Clear();
            AnalysisStages.Clear();
            RiskHighlights.Clear();
            HighAttentionCount = 0;

            if (process.Code == "B2B")
            {
                LoadB2BFramework();
                return;
            }

            AnalysisStages.Add(new ProcessAnalysisStage
            {
                StepIndex = "1",
                Title = "未启用",
                Description = "数据项 / 规则 / 输出"
            });
            DataSourceStatusText = "未接入";
            RuleStatusText = "未启用";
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

            AnalysisStages.Add(new ProcessAnalysisStage
            {
                StepIndex = "1",
                Title = "数据接入",
                Description = "压力 / 位移 / 速度 / CT"
            });
            AnalysisStages.Add(new ProcessAnalysisStage
            {
                StepIndex = "2",
                Title = "规则判定",
                Description = "窗口 / 跳变 / 精度 / 水平度"
            });
            AnalysisStages.Add(new ProcessAnalysisStage
            {
                StepIndex = "3",
                Title = "诊断输出",
                Description = "异常因子 / 参数漂移 / 改善项"
            });
            AnalysisStages.Add(new ProcessAnalysisStage
            {
                StepIndex = "4",
                Title = "改善闭环",
                Description = "参数复核 / 标准固化"
            });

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

    public sealed class ProcessAnalysisStage
    {
        public string StepIndex { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }

    public sealed class ProcessRiskHighlight
    {
        public string Title { get; set; } = string.Empty;
        public string CountText { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
    }
}
