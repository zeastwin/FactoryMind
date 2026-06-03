using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessSwitchWindow : Window
    {
        public ObservableCollection<ProcessDefinition> ProcessItems { get; } =
            new ObservableCollection<ProcessDefinition>();

        public ProcessDefinition SelectedProcess { get; private set; }

        public ProcessSwitchWindow(IEnumerable<ProcessDefinition> processes, string currentProcessName)
        {
            InitializeComponent();
            DataContext = this;

            foreach (var process in processes ?? Enumerable.Empty<ProcessDefinition>())
            {
                ProcessItems.Add(process);
            }

            var current = ProcessItems.FirstOrDefault(x => x.IsAvailable && x.Name == currentProcessName)
                ?? ProcessItems.FirstOrDefault(x => x.IsAvailable);
            ProcessList.SelectedItem = current;
        }

        private void ProcessList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ConfirmButton.IsEnabled = ProcessList.SelectedItem is ProcessDefinition process && process.IsAvailable;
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
    }
}
