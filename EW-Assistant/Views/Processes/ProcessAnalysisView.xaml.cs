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

            if (process.Code == "B2B")
            {
                LoadB2BFramework();
                return;
            }

            AnalysisStages.Add(new ProcessAnalysisStage
            {
                Title = "未启用",
                Description = "数据项 / 规则 / 输出"
            });
        }

        private void LoadB2BFramework()
        {
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "组装压力",
                ControlStandard = "35 / 45 N, ±1 N"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "组装对位精度",
                ControlStandard = "±0.05 mm"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "校准精度",
                ControlStandard = "±0.02 mm"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "组装水平度",
                ControlStandard = "均匀度待确认"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "组装速度",
                ControlStandard = "1-2 mm/s"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "吸嘴刚性与底座支持刚性",
                ControlStandard = "待确认"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "压力曲线与跳变点",
                ControlStandard = "15-20 N 跳变点，幅度待确认"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "压力与模组位置相互监控",
                ControlStandard = "待确认"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "BTB 来料尺寸",
                ControlStandard = "长宽尺寸"
            });
            KeyFactors.Add(new ProcessFactorItem
            {
                Factor = "CT",
                ControlStandard = "单工艺 CT"
            });

            AnalysisStages.Add(new ProcessAnalysisStage
            {
                Title = "数据接入",
                Description = "压力 / 位移 / 速度 / CT"
            });
            AnalysisStages.Add(new ProcessAnalysisStage
            {
                Title = "规则判定",
                Description = "窗口 / 跳变 / 精度 / 水平度"
            });
            AnalysisStages.Add(new ProcessAnalysisStage
            {
                Title = "诊断输出",
                Description = "异常因子 / 参数漂移 / 改善项"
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
