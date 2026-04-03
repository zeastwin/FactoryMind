using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EW_Assistant.Services.Reports;
using EW_Assistant.Domain.Reports;
using EW_Assistant.ViewModels;
using Microsoft.Win32;
using SkiaSharp.Views.Desktop;

namespace EW_Assistant.Views.Reports
{
    /// <summary>
    /// 报表中心视图，支持本地报表生成、预览与导出。
    /// </summary>
    public partial class ReportsCenterView : UserControl
    {
        private readonly ReportsCenterViewModel _viewModel;

        public ReportsCenterView()
        {
            InitializeComponent();
            _viewModel = new ReportsCenterViewModel();
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            DataContext = _viewModel;
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e == null)
            {
                return;
            }

            if (e.PropertyName == nameof(ReportsCenterViewModel.PrimaryChart) ||
                e.PropertyName == nameof(ReportsCenterViewModel.SecondaryChart) ||
                e.PropertyName == nameof(ReportsCenterViewModel.TertiaryChart) ||
                e.PropertyName == nameof(ReportsCenterViewModel.SelectedReport))
            {
                InvalidateCharts();
            }
        }

        private void DailyProdButton_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.SwitchReportType(ReportType.DailyProd);
        }

        private void WeeklyProdButton_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.SwitchReportType(ReportType.WeeklyProd);
        }

        private void DailyAlarmButton_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.SwitchReportType(ReportType.DailyAlarm);
        }

        private void WeeklyAlarmButton_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.SwitchReportType(ReportType.WeeklyAlarm);
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var info = _viewModel.SelectedReport;
            if (info == null || string.IsNullOrWhiteSpace(info.FilePath))
            {
                MessageBox.Show("请选择有效的报表文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!File.Exists(info.FilePath))
            {
                MessageBox.Show("报表文件不存在，可能已被移动或删除。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var args = "/select,\"" + info.FilePath + "\"";
                Process.Start("explorer.exe", args);
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开资源管理器失败：" + ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            var info = _viewModel.SelectedReport;
            if (info == null)
            {
                MessageBox.Show("请选择要导出的报表。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new SaveFileDialog
            {
                Filter = "图文报表包 (*.zip)|*.zip|HTML 文件 (*.html)|*.html|PDF 文件 (*.pdf)|*.pdf|Markdown 文件 (*.md)|*.md",
                FilterIndex = 1,
                FileName = BuildDefaultExportFileName(info),
                AddExtension = true,
                Title = "导出报表"
            };

            var result = dialog.ShowDialog();
            if (result != true || string.IsNullOrWhiteSpace(dialog.FileName))
            {
                return;
            }

            var format = ResolveExportFormat(dialog.FilterIndex, dialog.FileName);
            string error;
            if (_viewModel.TryExportReport(info, format, dialog.FileName, out error))
            {
                MainWindow.PostProgramInfo("报表已导出：" + dialog.FileName, "ok");
            }
            else
            {
                MainWindow.PostProgramInfo("导出失败：" + error, "error");
                MessageBox.Show("导出失败：" + error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void RegenerateButton_Click(object sender, RoutedEventArgs e)
        {
            var info = _viewModel.SelectedReport;
            if (info == null)
            {
                return;
            }

            try
            {
                MainWindow.PostProgramInfo("开始重新生成报表：" + info.Title, "info");
                var outcome = await _viewModel.RegenerateAsync(info);
                if (outcome == ReportRegenerateOutcome.Generated)
                {
                    MainWindow.PostProgramInfo("报表重新生成完成：" + info.Title, "ok");
                }
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("重新生成失败：" + ex.Message, "error");
            }
        }

        private void ReportList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var sv = FindScrollViewer(sender as DependencyObject);
            if (sv == null) return;

            double factor = 1.5;
            double delta = -e.Delta * factor;
            sv.ScrollToVerticalOffset(sv.VerticalOffset + delta);
            e.Handled = true;
        }

        private void ReportList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var container = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject);
            if (container == null || _viewModel.SelectedReport == null)
            {
                return;
            }

            OpenDetailWindow(_viewModel.SelectedReport);
            e.Handled = true;
        }

        private void SummaryPreviewCard_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount < 2 || _viewModel.SelectedReport == null)
            {
                return;
            }

            OpenDetailWindow(_viewModel.SelectedReport);
            e.Handled = true;
        }

        private void PrimaryChart_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            ReportChartDrawingHelper.DrawChart(_viewModel.PrimaryChart, e.Surface.Canvas, e.Info);
        }

        private void InvalidateCharts()
        {
            try
            {
                PrimaryChartCanvas?.InvalidateVisual();
            }
            catch
            {
                // 忽略 UI 刷新异常
            }
        }

        private void OpenDetailWindow(ReportInfo info)
        {
            if (info == null)
            {
                return;
            }

            try
            {
                var preview = _viewModel.BuildPreviewSnapshot(info);
                var window = new ReportDetailWindow(info, preview)
                {
                    Owner = Window.GetWindow(this)
                };
                window.ShowDialog();
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开报表详情失败：" + ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
        {
            while (source != null)
            {
                if (source is T typed)
                {
                    return typed;
                }

                source = VisualTreeHelper.GetParent(source);
            }

            return null;
        }

        private static ScrollViewer FindScrollViewer(DependencyObject source)
        {
            if (source == null) return null;
            if (source is ScrollViewer sv) return sv;
            int count = VisualTreeHelper.GetChildrenCount(source);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(source, i);
                var result = FindScrollViewer(child);
                if (result != null) return result;
            }
            return null;
        }

        private static ReportExportFormat ResolveExportFormat(int filterIndex, string fileName)
        {
            switch (filterIndex)
            {
                case 1:
                    return ReportExportFormat.Package;
                case 2:
                    return ReportExportFormat.Html;
                case 3:
                    return ReportExportFormat.Pdf;
                case 4:
                    return ReportExportFormat.Markdown;
            }

            var extension = Path.GetExtension(fileName) ?? string.Empty;
            if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return ReportExportFormat.Package;
            }
            if (extension.Equals(".html", StringComparison.OrdinalIgnoreCase) || extension.Equals(".htm", StringComparison.OrdinalIgnoreCase))
            {
                return ReportExportFormat.Html;
            }
            if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return ReportExportFormat.Pdf;
            }
            return ReportExportFormat.Markdown;
        }

        private static string BuildDefaultExportFileName(ReportInfo info)
        {
            var baseName = Path.GetFileNameWithoutExtension(info?.FileName);
            if (string.IsNullOrWhiteSpace(baseName))
            {
                baseName = "report";
            }

            return baseName + ".zip";
        }
    }
}
