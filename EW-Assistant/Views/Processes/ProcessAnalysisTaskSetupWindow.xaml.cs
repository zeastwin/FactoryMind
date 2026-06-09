using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessAnalysisTaskSetupWindow : Window
    {
        public ObservableCollection<ProcessDefinition> ProcessItems { get; } =
            new ObservableCollection<ProcessDefinition>();

        public ProcessDefinition SelectedProcess { get; private set; }

        public ProcessAnalysisMode SelectedMode { get; private set; } =
            ProcessAnalysisMode.SingleMachine;

        public ProcessAnalysisTaskSetupWindow(
            IEnumerable<ProcessDefinition> processes,
            ProcessDefinition currentProcess,
            ProcessAnalysisMode currentMode)
        {
            InitializeComponent();
            DataContext = this;

            foreach (var process in processes ?? Enumerable.Empty<ProcessDefinition>())
                ProcessItems.Add(process);

            var selected = currentProcess != null && currentProcess.IsAvailable
                ? currentProcess
                : ProcessItems.FirstOrDefault(x => x.IsAvailable);
            ProcessList.SelectedItem = selected;

            SelectedMode = currentMode == ProcessAnalysisMode.MultiMachineComparison
                ? ProcessAnalysisMode.MultiMachineComparison
                : ProcessAnalysisMode.SingleMachine;
            SingleMachineRadio.IsChecked = SelectedMode == ProcessAnalysisMode.SingleMachine;
            MultiMachineRadio.IsChecked = SelectedMode == ProcessAnalysisMode.MultiMachineComparison;

            RefreshSelectionState();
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

        private void ProcessList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            RefreshSelectionState();
        }

        private void AnalysisModeRadio_Checked(object sender, RoutedEventArgs e)
        {
            SelectedMode = MultiMachineRadio != null && MultiMachineRadio.IsChecked == true
                ? ProcessAnalysisMode.MultiMachineComparison
                : ProcessAnalysisMode.SingleMachine;
            RefreshSelectionState();
        }

        private void RefreshSelectionState()
        {
            var process = ProcessList?.SelectedItem as ProcessDefinition;
            var valid = process != null && process.IsAvailable;
            if (ConfirmButton != null)
                ConfirmButton.IsEnabled = valid;

            if (SelectionHintText != null)
            {
                SelectionHintText.Text = valid
                    ? "已选择：" + process.Name + " / " + FormatMode(SelectedMode)
                    : "请选择一个已启用的工艺。";
            }
        }

        private void ConfirmButton_Click(object sender, RoutedEventArgs e)
        {
            SelectedProcess = ProcessList.SelectedItem as ProcessDefinition;
            if (SelectedProcess == null || !SelectedProcess.IsAvailable)
                return;

            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void CloseWindowButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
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

        private static string FormatMode(ProcessAnalysisMode mode)
        {
            return mode == ProcessAnalysisMode.MultiMachineComparison
                ? "多设备对比"
                : "单机分析";
        }
    }
}
