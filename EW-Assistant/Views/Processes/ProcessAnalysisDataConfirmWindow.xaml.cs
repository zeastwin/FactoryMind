using EW_Assistant.Services.Processes;
using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessAnalysisDataConfirmWindow : Window, INotifyPropertyChanged
    {
        private readonly ProcessDataSourceConfigService _configService = new ProcessDataSourceConfigService();
        private readonly ProcessDefinition _process;
        private readonly ProcessAnalysisMode _mode;

        public ProcessDataSourceConfig SelectedConfig
        {
            get => _selectedConfig;
            private set
            {
                if (_selectedConfig == value)
                    return;

                _selectedConfig = value;
                OnPropertyChanged(nameof(SelectedConfig));
            }
        }
        private ProcessDataSourceConfig _selectedConfig;

        public string ProcessName => _process?.Name ?? "未选择工艺";

        public string ModeName =>
            _mode == ProcessAnalysisMode.MultiMachineComparison ? "多设备对比" : "单机分析";

        public string WindowHeading =>
            _mode == ProcessAnalysisMode.MultiMachineComparison ? "确认多设备对比路径" : "确认单机分析路径";

        public string SelectedVariantCode { get; private set; } = "LG";

        public ProcessAnalysisRangeMode SelectedRangeMode { get; private set; } =
            ProcessAnalysisRangeMode.DateRange;

        public DateTime? SelectedStartDate { get; private set; }

        public DateTime? SelectedEndDate { get; private set; }

        public ProcessAnalysisDataConfirmWindow(
            ProcessDefinition process,
            ProcessAnalysisMode mode,
            string currentVariantCode,
            ProcessAnalysisRangeMode currentRangeMode,
            DateTime? currentStartDate,
            DateTime? currentEndDate)
        {
            _process = process;
            _mode = mode;

            InitializeComponent();
            DataContext = this;

            SelectedConfig = _configService.GetOrCreate(_process?.Code ?? string.Empty, _process?.Name ?? string.Empty);
            InitializeB2BOptions(currentVariantCode, currentRangeMode, currentStartDate, currentEndDate);
            ApplyModeLayout();
            SeedMultiMachineDefaults();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            RootPanel.BeginAnimation(OpacityProperty, new DoubleAnimation
            {
                From = 0,
                To = 1,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = ease
            });
            RootTranslate.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation
            {
                From = 12,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(260),
                EasingFunction = ease
            });
        }

        private void InitializeB2BOptions(
            string currentVariantCode,
            ProcessAnalysisRangeMode currentRangeMode,
            DateTime? currentStartDate,
            DateTime? currentEndDate)
        {
            var variant = string.Equals((currentVariantCode ?? string.Empty).Trim(), "SM", StringComparison.OrdinalIgnoreCase)
                ? "SM"
                : "LG";
            LgVariantRadio.IsChecked = string.Equals(variant, "LG", StringComparison.OrdinalIgnoreCase);
            SmVariantRadio.IsChecked = string.Equals(variant, "SM", StringComparison.OrdinalIgnoreCase);

            var rangeMode = currentRangeMode == ProcessAnalysisRangeMode.FullRange
                ? ProcessAnalysisRangeMode.FullRange
                : ProcessAnalysisRangeMode.DateRange;
            DateRangeModeRadio.IsChecked = rangeMode == ProcessAnalysisRangeMode.DateRange;
            FullRangeModeRadio.IsChecked = rangeMode == ProcessAnalysisRangeMode.FullRange;
            StartDatePicker.SelectedDate = currentStartDate ?? DateTime.Today.AddMonths(-3);
            EndDatePicker.SelectedDate = currentEndDate ?? DateTime.Today;
            if (MultiDateRangeModeRadio != null)
                MultiDateRangeModeRadio.IsChecked = rangeMode == ProcessAnalysisRangeMode.DateRange;
            if (MultiFullRangeModeRadio != null)
                MultiFullRangeModeRadio.IsChecked = rangeMode == ProcessAnalysisRangeMode.FullRange;
            if (MultiStartDatePicker != null)
                MultiStartDatePicker.SelectedDate = currentStartDate ?? DateTime.Today.AddMonths(-3);
            if (MultiEndDatePicker != null)
                MultiEndDatePicker.SelectedDate = currentEndDate ?? DateTime.Today;
            RefreshRangeModeLayout();
        }

        private void ApplyModeLayout()
        {
            var isMulti = _mode == ProcessAnalysisMode.MultiMachineComparison;
            SingleMachinePanel.Visibility = isMulti ? Visibility.Collapsed : Visibility.Visible;
            MultiMachinePanel.Visibility = isMulti ? Visibility.Visible : Visibility.Collapsed;
            B2BOptionsPanel.Visibility = !isMulti && IsB2BProcess()
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void SeedMultiMachineDefaults()
        {
            if (_mode != ProcessAnalysisMode.MultiMachineComparison || SelectedConfig == null)
                return;

            if (string.IsNullOrWhiteSpace(SelectedConfig.ComparisonBaseMachineRootPath))
            {
                SelectedConfig.ComparisonBaseMachineRootPath = !string.IsNullOrWhiteSpace(SelectedConfig.LgDataRootPath)
                    ? SelectedConfig.LgDataRootPath
                    : SelectedConfig.SmDataRootPath;
            }
        }

        private void BrowseLgDataRoot_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(SelectedConfig?.LgDataRootPath, path => SelectedConfig.LgDataRootPath = path);
        }

        private void BrowseSmDataRoot_Click(object sender, RoutedEventArgs e)
        {
            SetSelectedPath(SelectedConfig?.SmDataRootPath, path => SelectedConfig.SmDataRootPath = path);
        }

        private void BrowseBaseMachineRoot_Click(object sender, RoutedEventArgs e)
        {
            SetTextBoxPath(BaseMachineRootBox);
        }

        private void BrowseCompareMachineA_Click(object sender, RoutedEventArgs e)
        {
            SetTextBoxPath(CompareMachineARootBox);
        }

        private void BrowseCompareMachineB_Click(object sender, RoutedEventArgs e)
        {
            SetTextBoxPath(CompareMachineBRootBox);
        }

        private void RangeModeRadio_Checked(object sender, RoutedEventArgs e)
        {
            RefreshRangeModeLayout();
        }

        private void RefreshRangeModeLayout()
        {
            if (DateRangePanel != null)
            {
                DateRangePanel.Visibility = FullRangeModeRadio != null && FullRangeModeRadio.IsChecked == true
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }

            if (MultiDateRangePanel != null)
            {
                MultiDateRangePanel.Visibility = MultiFullRangeModeRadio != null && MultiFullRangeModeRadio.IsChecked == true
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }
        }

        private void SetSelectedPath(string currentPath, Action<string> setter)
        {
            if (SelectedConfig == null || setter == null)
                return;

            var path = SelectFolder(currentPath);
            if (!string.IsNullOrWhiteSpace(path))
                setter(path);
        }

        private void SetTextBoxPath(System.Windows.Controls.TextBox textBox)
        {
            if (textBox == null)
                return;

            var path = SelectFolder(textBox.Text);
            if (!string.IsNullOrWhiteSpace(path))
                textBox.Text = path;
        }

        private string SelectFolder(string currentPath)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择数据目录";
                dialog.ShowNewFolderButton = true;

                var preferred = GetPreferredDialogPath(currentPath);
                if (!string.IsNullOrWhiteSpace(preferred))
                    dialog.SelectedPath = preferred;

                return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK
                    ? dialog.SelectedPath
                    : string.Empty;
            }
        }

        private string GetPreferredDialogPath(string currentPath)
        {
            foreach (var path in new[]
            {
                currentPath,
                SelectedConfig?.LgDataRootPath,
                SelectedConfig?.SmDataRootPath,
                BaseMachineRootBox?.Text,
                CompareMachineARootBox?.Text,
                CompareMachineBRootBox?.Text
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

        private void Confirm_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                CaptureB2BOptions();
                CaptureMultiMachinePaths();
                ValidateMultiMachineConfig();
                SaveCurrentConfig();

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("确认数据路径失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveCurrentConfig()
        {
            _configService.SaveConfig(SelectedConfig);
        }

        private void CaptureB2BOptions()
        {
            SelectedVariantCode = SmVariantRadio != null && SmVariantRadio.IsChecked == true ? "SM" : "LG";
            var useMultiControls = _mode == ProcessAnalysisMode.MultiMachineComparison
                && MultiFullRangeModeRadio != null;
            SelectedRangeMode = (useMultiControls
                    ? MultiFullRangeModeRadio.IsChecked == true
                    : FullRangeModeRadio != null && FullRangeModeRadio.IsChecked == true)
                ? ProcessAnalysisRangeMode.FullRange
                : ProcessAnalysisRangeMode.DateRange;

            SelectedStartDate = useMultiControls ? MultiStartDatePicker?.SelectedDate : StartDatePicker?.SelectedDate;
            SelectedEndDate = useMultiControls ? MultiEndDatePicker?.SelectedDate : EndDatePicker?.SelectedDate;
        }

        private void CaptureMultiMachinePaths()
        {
            if (_mode != ProcessAnalysisMode.MultiMachineComparison || SelectedConfig == null)
                return;

            SelectedConfig.ComparisonBaseMachineRootPath = (BaseMachineRootBox?.Text ?? string.Empty).Trim();
            SelectedConfig.ComparisonMachineARootPath = (CompareMachineARootBox?.Text ?? string.Empty).Trim();
            SelectedConfig.ComparisonMachineBRootPath = (CompareMachineBRootBox?.Text ?? string.Empty).Trim();
        }

        private void ValidateMultiMachineConfig()
        {
            if (_mode != ProcessAnalysisMode.MultiMachineComparison || SelectedConfig == null)
                return;

            if (string.IsNullOrWhiteSpace(SelectedConfig.ComparisonBaseMachineRootPath))
                throw new InvalidOperationException("请先填写基准机台数据根目录。");

            if (string.IsNullOrWhiteSpace(SelectedConfig.ComparisonMachineARootPath)
                && string.IsNullOrWhiteSpace(SelectedConfig.ComparisonMachineBRootPath))
            {
                throw new InvalidOperationException("请至少填写一个对比机台数据根目录。");
            }
        }

        private bool IsB2BProcess()
        {
            return string.Equals(_process?.Code, "B2B", StringComparison.OrdinalIgnoreCase)
                || string.Equals(_process?.Name, "B2B", StringComparison.OrdinalIgnoreCase);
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
