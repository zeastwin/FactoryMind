using EW_Assistant.Services.Processes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessDataConfigWindow : Window, INotifyPropertyChanged
    {
        private readonly ProcessDataSourceConfigService _configService = new ProcessDataSourceConfigService();

        public ObservableCollection<ProcessDataSourceConfig> ConfigItems { get; } =
            new ObservableCollection<ProcessDataSourceConfig>();

        public string ConfigFilePath => _configService.ConfigFilePath;

        public ProcessDataSourceConfig SelectedConfig
        {
            get => _selectedConfig;
            set
            {
                if (_selectedConfig == value)
                    return;

                _selectedConfig = value;
                OnPropertyChanged(nameof(SelectedConfig));
            }
        }
        private ProcessDataSourceConfig _selectedConfig;

        public ProcessDataConfigWindow(IEnumerable<ProcessDefinition> processes, string currentProcessName)
        {
            InitializeComponent();
            DataContext = this;
            LoadConfigs(processes, currentProcessName);
        }

        private void LoadConfigs(IEnumerable<ProcessDefinition> processes, string currentProcessName)
        {
            ConfigItems.Clear();
            var defs = (processes ?? Enumerable.Empty<ProcessDefinition>())
                .Select(x => Tuple.Create(x.Code, x.Name))
                .ToList();

            foreach (var item in _configService.BuildEditableConfigs(defs))
                ConfigItems.Add(item);

            SelectedConfig = ConfigItems.FirstOrDefault(x =>
                string.Equals(x.ProcessName, currentProcessName, StringComparison.OrdinalIgnoreCase))
                ?? ConfigItems.FirstOrDefault();
        }

        private void BrowseOutputData_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(path => SelectedConfig.OutputDataPath = path);
        }

        private void BrowseDataRoot_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(path => SelectedConfig.DataRootPath = path);
        }

        private void BrowsePressureData_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(path => SelectedConfig.PressureCurveDataPath = path);
        }

        private void BrowsePressureImage_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(path => SelectedConfig.PressureCurveImagePath = path);
        }

        private void SetSelectedPath(Action<string> setter)
        {
            if (SelectedConfig == null || setter == null)
                return;

            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择数据目录";
                dialog.ShowNewFolderButton = true;

                var current = GetPreferredDialogPath();
                if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
                    dialog.SelectedPath = current;

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    setter(dialog.SelectedPath);
                }
            }
        }

        private string GetPreferredDialogPath()
        {
            if (SelectedConfig == null)
                return string.Empty;

            foreach (var path in new[]
            {
                SelectedConfig.DataRootPath,
                SelectedConfig.OutputDataPath,
                SelectedConfig.PressureCurveDataPath,
                SelectedConfig.PressureCurveImagePath
            })
            {
                if (string.IsNullOrWhiteSpace(path))
                    continue;

                if (Directory.Exists(path))
                    return path;

                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
                    return directory;
            }

            return string.Empty;
        }

        private void OpenConfigDirectory_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(_configService.ConfigDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", _configService.ConfigDirectory)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开配置目录失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _configService.SaveConfigs(ConfigItems);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存工艺配置失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
