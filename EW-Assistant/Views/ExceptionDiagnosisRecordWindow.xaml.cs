using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EW_Assistant.Views
{
    public partial class ExceptionDiagnosisRecordWindow : Window
    {
        private ScrollViewer _aiReplyScrollViewer;

        public ExceptionDiagnosisRecordWindow(RecordDialogViewModel viewModel)
        {
            InitializeComponent();
            ViewModel = viewModel ?? new RecordDialogViewModel();
            DataContext = ViewModel;
        }

        public RecordDialogViewModel ViewModel { get; }

        private void AiReplyMarkdownViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var innerScroller = GetAiReplyScrollViewer();
            if (innerScroller == null)
            {
                return;
            }

            if (innerScroller.ScrollableHeight > 0)
            {
                var scrollingDown = e.Delta < 0;
                var atTop = innerScroller.VerticalOffset <= 0;
                var atBottom = innerScroller.VerticalOffset >= innerScroller.ScrollableHeight;

                if ((scrollingDown && !atBottom) || (!scrollingDown && !atTop))
                {
                    var delta = -e.Delta * 1.5;
                    innerScroller.ScrollToVerticalOffset(innerScroller.VerticalOffset + delta);
                    e.Handled = true;
                    return;
                }
            }

            if (RootScrollViewer != null)
            {
                var delta = -e.Delta * 1.5;
                RootScrollViewer.ScrollToVerticalOffset(RootScrollViewer.VerticalOffset + delta);
                e.Handled = true;
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (!ViewModel.CanSave)
            {
                MessageBox.Show(this, "请先填写现象和人工对策。", "异常诊断", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            DialogResult = true;
        }

        private ScrollViewer GetAiReplyScrollViewer()
        {
            if (_aiReplyScrollViewer == null)
            {
                _aiReplyScrollViewer = FindChildScrollViewer(AiReplyMarkdownViewer);
            }

            return _aiReplyScrollViewer;
        }

        private static ScrollViewer FindChildScrollViewer(DependencyObject root)
        {
            if (root == null)
            {
                return null;
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is ScrollViewer sv)
                {
                    return sv;
                }

                var result = FindChildScrollViewer(child);
                if (result != null)
                {
                    return result;
                }
            }

            return null;
        }

        public sealed class RecordDialogViewModel : INotifyPropertyChanged
        {
            private string _csvPathText = string.Empty;
            private string _triggerTimeText = string.Empty;
            private string _alarmContentText = string.Empty;
            private string _aiReplyText = string.Empty;
            private string _mcpCallText = string.Empty;
            private string _phenomenonText = string.Empty;
            private string _manualCountermeasureText = string.Empty;

            public event PropertyChangedEventHandler PropertyChanged;

            public bool CanSave => HasValue(PhenomenonText) && HasValue(ManualCountermeasureText);

            public string CsvPathText
            {
                get => _csvPathText;
                set => SetField(ref _csvPathText, value);
            }

            public string TriggerTimeText
            {
                get => _triggerTimeText;
                set => SetField(ref _triggerTimeText, value);
            }

            public string AlarmContentText
            {
                get => _alarmContentText;
                set => SetField(ref _alarmContentText, value);
            }

            public string AiReplyText
            {
                get => _aiReplyText;
                set => SetField(ref _aiReplyText, value);
            }

            public string McpCallText
            {
                get => _mcpCallText;
                set => SetField(ref _mcpCallText, value);
            }

            public string PhenomenonText
            {
                get => _phenomenonText;
                set => SetField(ref _phenomenonText, value, affectsCanSave: true);
            }

            public string ManualCountermeasureText
            {
                get => _manualCountermeasureText;
                set => SetField(ref _manualCountermeasureText, value, affectsCanSave: true);
            }

            private bool SetField<T>(ref T field, T value, bool affectsCanSave = false, [CallerMemberName] string propertyName = null)
            {
                if (Equals(field, value))
                {
                    return false;
                }

                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
                if (affectsCanSave)
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanSave)));
                }

                return true;
            }

            private static bool HasValue(string value)
            {
                return !string.IsNullOrWhiteSpace(value);
            }
        }
    }
}
