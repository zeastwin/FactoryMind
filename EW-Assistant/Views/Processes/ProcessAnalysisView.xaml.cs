using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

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

        public string CurrentProcessDescription
        {
            get => _currentProcessDescription;
            private set
            {
                if (_currentProcessDescription == value)
                    return;

                _currentProcessDescription = value ?? string.Empty;
                OnPropertyChanged(nameof(CurrentProcessDescription));
            }
        }
        private string _currentProcessDescription = string.Empty;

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
                Status = "已适配框架",
                Description = "首个适配工艺，用于沉淀设备工艺分析的数据项、管控标准和分析流程。",
                IsAvailable = true
            });
            ProcessOptions.Add(new ProcessDefinition
            {
                Code = "FUTURE-1",
                Name = "预留工艺",
                Status = "待适配",
                Description = "后续新增工艺时复用同一套工艺分析框架。",
                IsAvailable = false
            });
        }

        private void ApplyProcess(ProcessDefinition process)
        {
            if (process == null)
                return;

            CurrentProcessName = process.Name;
            CurrentProcessStatus = process.Status;
            CurrentProcessDescription = process.Description;

            KeyFactors.Clear();
            AnalysisStages.Clear();

            if (process.Code == "B2B")
            {
                LoadB2BFramework();
                return;
            }

            AnalysisStages.Add(new ProcessAnalysisStage
            {
                Title = "待适配",
                Description = "该工艺尚未建立分析字段、规则和数据入口。"
            });
        }

        private void LoadB2BFramework()
        {
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "组装压力",
                ControlStandard = "35、45N（+-1N）自定义"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "组装对位精度",
                ControlStandard = "+-0.05mm"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "校准精度",
                ControlStandard = "+-0.02mm"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "组装水平度",
                ControlStandard = "均匀度标准"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "组装速度",
                ControlStandard = "1-2mm/s"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "吸嘴刚性与底座支持刚性",
                ControlStandard = "待定"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "压力曲线与跳变点",
                ControlStandard = "有跳变点，跳变位置 15-20N，跳变幅度待定"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "压力与模组位置相互监控",
                ControlStandard = "待定"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "BTB 来料尺寸",
                ControlStandard = "长宽尺寸"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "CT",
                ControlStandard = "单个 B2B 工艺 CT"
            });

            AnalysisStages.Add(new ProcessAnalysisStage
            {
                Title = "数据接入",
                Description = "先预留压力、位移、速度、补偿值、尺寸和 CT 的接入口，后续再绑定实际文件或设备接口。"
            });
            AnalysisStages.Add(new ProcessAnalysisStage
            {
                Title = "规则窗口",
                Description = "围绕压力窗口、跳变点、对位精度、水平度和节拍波动建立 B2B 专属判定规则。"
            });
            AnalysisStages.Add(new ProcessAnalysisStage
            {
                Title = "分析输出",
                Description = "输出关键因子异常、参数漂移、工单差异和改善建议，视觉报警相关内容暂不纳入。"
            });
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
    }

    public sealed class ProcessAnalysisStage
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }
}
