using EW_Assistant.Services.Processes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessDataConfigWindow : Window, INotifyPropertyChanged
    {
        private readonly ProcessDataSourceConfigService _configService = new ProcessDataSourceConfigService();

        public ObservableCollection<ProcessDataSourceConfig> ConfigItems { get; } =
            new ObservableCollection<ProcessDataSourceConfig>();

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

        private void BrowseLgDataRoot_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(
                SelectedConfig?.LgDataRootPath,
                path => SelectedConfig.LgDataRootPath = path);
        }

        private void BrowseSmDataRoot_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(
                SelectedConfig?.SmDataRootPath,
                path => SelectedConfig.SmDataRootPath = path);
        }

        private void BrowseFixedParameterLg_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedFilePath(
                SelectedConfig?.FixedParameterLgFilePath,
                path => SelectedConfig.FixedParameterLgFilePath = path);
        }

        private void BrowseFixedParameterSm_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedFilePath(
                SelectedConfig?.FixedParameterSmFilePath,
                path => SelectedConfig.FixedParameterSmFilePath = path);
        }

        private void BrowseFixedParameterLgRecheck_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedFilePath(
                SelectedConfig?.FixedParameterLgRecheckFilePath,
                path => SelectedConfig.FixedParameterLgRecheckFilePath = path);
        }

        private void BrowseFixedParameterLgImprintImage_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(
                SelectedConfig?.FixedParameterLgImprintImagePath,
                path => SelectedConfig.FixedParameterLgImprintImagePath = path);
        }

        private void BrowseFixedParameterSmRecheck_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedFilePath(
                SelectedConfig?.FixedParameterSmRecheckFilePath,
                path => SelectedConfig.FixedParameterSmRecheckFilePath = path);
        }

        private void BrowseFixedParameterSmImprintImage_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(
                SelectedConfig?.FixedParameterSmImprintImagePath,
                path => SelectedConfig.FixedParameterSmImprintImagePath = path);
        }

        private void SetSelectedPath(string currentPath, Action<string> setter)
        {
            if (SelectedConfig == null || setter == null)
                return;

            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择数据目录";
                dialog.ShowNewFolderButton = true;

                var current = GetPreferredDialogPath(currentPath);
                if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
                    dialog.SelectedPath = current;

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    setter(dialog.SelectedPath);
                }
            }
        }

        private string GetPreferredDialogPath(string currentPath)
        {
            if (SelectedConfig == null)
                return string.Empty;

            foreach (var path in new[]
            {
                currentPath,
                SelectedConfig.LgDataRootPath,
                SelectedConfig.SmDataRootPath,
                SelectedConfig.FixedParameterLgImprintImagePath,
                SelectedConfig.FixedParameterSmImprintImagePath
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

        private void SetSelectedFilePath(string currentPath, Action<string> setter)
        {
            if (SelectedConfig == null || setter == null)
                return;

            var dialog = new OpenFileDialog
            {
                Title = "选择刚性精度文件",
                Filter = "Excel 文件 (*.xlsx;*.xls)|*.xlsx;*.xls|所有文件 (*.*)|*.*",
                CheckFileExists = true
            };

            if (!string.IsNullOrWhiteSpace(currentPath))
            {
                var directory = Path.GetDirectoryName(currentPath);
                if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
                    dialog.InitialDirectory = directory;

                var fileName = Path.GetFileName(currentPath);
                if (!string.IsNullOrWhiteSpace(fileName))
                    dialog.FileName = fileName;
            }

            if (dialog.ShowDialog(this) == true)
                setter(dialog.FileName);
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

        private void CloseWindowButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void DialogHeader_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left)
                return;

            try
            {
                DragMove();
            }
            catch
            {
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
