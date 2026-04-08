using EW_Assistant.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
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
            ViewModel.ReloadTemplates();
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

        private void BtnAddTemplate_Click(object sender, RoutedEventArgs e)
        {
            if (!ViewModel.CanManageTemplateContent)
            {
                MessageBox.Show(this, "请先填写现象和人工对策，再加入备选列表。", "异常诊断", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var saved = ExceptionDiagnosisTemplateService.UpsertTemplate(
                null,
                ViewModel.AlarmContentText,
                ViewModel.PhenomenonText,
                ViewModel.ManualCountermeasureText);
            if (saved == null)
            {
                MessageBox.Show(this, "加入备选失败，请稍后重试。", "异常诊断", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ViewModel.ReloadTemplates(saved.Id);
        }

        private void BtnUpdateTemplate_Click(object sender, RoutedEventArgs e)
        {
            if (!ViewModel.CanUpdateTemplate)
            {
                return;
            }

            var saved = ExceptionDiagnosisTemplateService.UpsertTemplate(
                ViewModel.SelectedTemplate?.Id,
                ViewModel.SelectedTemplate?.AlarmContent,
                ViewModel.PhenomenonText,
                ViewModel.ManualCountermeasureText);
            if (saved == null)
            {
                MessageBox.Show(this, "更新备选项失败，请稍后重试。", "异常诊断", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ViewModel.ReloadTemplates(saved.Id);
        }

        private void BtnDeleteTemplate_Click(object sender, RoutedEventArgs e)
        {
            var selected = ViewModel.SelectedTemplate;
            if (selected == null)
            {
                return;
            }

            var result = MessageBox.Show(
                this,
                "确定删除当前备选项吗？删除后不会影响已保存到 CSV 的历史记录。",
                "异常诊断",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes)
            {
                return;
            }

            if (!ExceptionDiagnosisTemplateService.DeleteTemplate(selected.Id))
            {
                MessageBox.Show(this, "删除备选项失败，请稍后重试。", "异常诊断", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ViewModel.ReloadTemplates();
        }

        private void TemplateItemButton_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement element) || !(element.DataContext is DiagnosisTemplateListItem item))
            {
                return;
            }

            ViewModel.SelectTemplate(item);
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
            private DiagnosisTemplateListItem _selectedTemplate;

            public event PropertyChangedEventHandler PropertyChanged;

            public bool CanSave => HasValue(PhenomenonText) && HasValue(ManualCountermeasureText);
            public bool CanManageTemplateContent => CanSave;
            public bool CanUpdateTemplate => CanManageTemplateContent && SelectedTemplate != null;
            public bool CanDeleteTemplate => SelectedTemplate != null;
            public bool HasTemplateItems => TemplateItems.Count > 0;
            public bool HasNoTemplateItems => !HasTemplateItems;
            public string CurrentAlarmScopeTitle => HasValue(AlarmContentText) ? AlarmContentText.Trim() : "未分类报警";

            public ObservableCollection<DiagnosisTemplateListItem> TemplateItems { get; } =
                new ObservableCollection<DiagnosisTemplateListItem>();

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
                set => SetField(ref _alarmContentText, value, affectsCanSave: true, affectsTemplates: true);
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

            public DiagnosisTemplateListItem SelectedTemplate
            {
                get => _selectedTemplate;
                private set
                {
                    if (!SetField(ref _selectedTemplate, value, affectsSelectionState: true))
                    {
                        return;
                    }

                    UpdateTemplateSelectionState(value);
                    if (value == null)
                    {
                        return;
                    }

                    PhenomenonText = value.Phenomenon;
                    ManualCountermeasureText = value.ManualCountermeasure;
                }
            }

            public void ReloadTemplates(string preferredTemplateId = null)
            {
                var templates = ExceptionDiagnosisTemplateService.LoadTemplatesForAlarm(AlarmContentText)
                    .Select(item => new DiagnosisTemplateListItem
                    {
                        Id = item.Id,
                        AlarmContent = item.AlarmContent,
                        Phenomenon = item.Phenomenon,
                        ManualCountermeasure = item.ManualCountermeasure,
                        PhenomenonPreview = BuildPreview(item.Phenomenon, 24),
                        CountermeasurePreview = BuildPreview(item.ManualCountermeasure, 34),
                        LastUsedText = BuildLastUsedText(item),
                        SortTime = ResolveSortTime(item)
                    })
                    .OrderByDescending(item => item.SortTime)
                    .ThenBy(item => item.Phenomenon ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                ReplaceTemplateItems(templates);

                if (!string.IsNullOrWhiteSpace(preferredTemplateId))
                {
                    var preferredItem = FindTemplateItem(preferredTemplateId);
                    if (preferredItem != null)
                    {
                        SelectTemplate(preferredItem);
                        return;
                    }
                }

                ClearTemplateSelection();
            }

            public void SelectTemplate(DiagnosisTemplateListItem item)
            {
                if (item == null)
                {
                    ClearTemplateSelection();
                    return;
                }

                SelectedTemplate = item;
            }

            private void ReplaceTemplateItems(IEnumerable<DiagnosisTemplateListItem> items)
            {
                TemplateItems.Clear();
                foreach (var item in items ?? Enumerable.Empty<DiagnosisTemplateListItem>())
                {
                    TemplateItems.Add(item);
                }

                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasTemplateItems)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoTemplateItems)));
            }

            private DiagnosisTemplateListItem FindTemplateItem(string templateId)
            {
                return TemplateItems.FirstOrDefault(item =>
                    string.Equals(item.Id, templateId, StringComparison.OrdinalIgnoreCase));
            }

            private void UpdateTemplateSelectionState(DiagnosisTemplateListItem selectedItem)
            {
                foreach (var item in TemplateItems)
                {
                    item.IsSelected = selectedItem != null
                                      && string.Equals(item.Id, selectedItem.Id, StringComparison.OrdinalIgnoreCase);
                }
            }

            private void ClearTemplateSelection()
            {
                SelectedTemplate = null;
            }

            private bool SetField<T>(
                ref T field,
                T value,
                bool affectsCanSave = false,
                bool affectsSelectionState = false,
                bool affectsTemplates = false,
                [CallerMemberName] string propertyName = null)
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
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanManageTemplateContent)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanUpdateTemplate)));
                }

                if (affectsSelectionState)
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanUpdateTemplate)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanDeleteTemplate)));
                }

                if (affectsTemplates)
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentAlarmScopeTitle)));
                }

                return true;
            }

            private static bool HasValue(string value)
            {
                return !string.IsNullOrWhiteSpace(value);
            }

            private static string BuildPreview(string text, int maxLength)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    return string.Empty;
                }

                var normalized = text
                    .Replace("\r", " ")
                    .Replace("\n", " / ")
                    .Trim();
                if (normalized.Length <= maxLength)
                {
                    return normalized;
                }

                return normalized.Substring(0, Math.Max(1, maxLength - 3)) + "...";
            }

            private static string BuildLastUsedText(ExceptionDiagnosisTemplateService.DiagnosisTemplateRecord item)
            {
                var referenceTime = ResolveSortTime(item);
                return referenceTime == default
                    ? "经验项"
                    : referenceTime.ToString("MM-dd HH:mm");
            }

            private static DateTime ResolveSortTime(ExceptionDiagnosisTemplateService.DiagnosisTemplateRecord item)
            {
                return item?.LastUsedAt != default
                    ? item.LastUsedAt
                    : (item?.UpdatedAt != default ? item.UpdatedAt : item?.CreatedAt ?? default);
            }

        }

        public sealed class DiagnosisTemplateListItem : INotifyPropertyChanged
        {
            private bool _isSelected;

            public event PropertyChangedEventHandler PropertyChanged;

            public string Id { get; set; } = string.Empty;
            public string AlarmContent { get; set; } = string.Empty;
            public string Phenomenon { get; set; } = string.Empty;
            public string ManualCountermeasure { get; set; } = string.Empty;
            public string PhenomenonPreview { get; set; } = string.Empty;
            public string CountermeasurePreview { get; set; } = string.Empty;
            public string LastUsedText { get; set; } = string.Empty;
            public DateTime SortTime { get; set; }

            public bool IsSelected
            {
                get => _isSelected;
                set
                {
                    if (_isSelected == value)
                    {
                        return;
                    }

                    _isSelected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                }
            }
        }
    }
}
