using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using EW_Assistant.Domain.Reports;
using EW_Assistant.Services.Reports;
using SkiaSharp.Views.Desktop;

namespace EW_Assistant.Views.Reports
{
    public partial class ReportDetailWindow : Window
    {
        public ReportDetailWindow(ReportInfo info, StructuredReportPreview preview)
        {
            InitializeComponent();
            ViewModel = new ReportDetailWindowViewModel(info, preview);
            DataContext = ViewModel;
            Title = string.IsNullOrWhiteSpace(ViewModel.ReportTitle) ? "报表详情" : ViewModel.ReportTitle;
            Loaded += ReportDetailWindow_Loaded;
        }

        public ReportDetailWindowViewModel ViewModel { get; }

        private void ReportDetailWindow_Loaded(object sender, RoutedEventArgs e)
        {
            InvalidateCharts();
        }

        private void PrimaryChart_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            ReportChartDrawingHelper.DrawChart(ViewModel.PrimaryChart, e.Surface.Canvas, e.Info);
        }

        private void SecondaryChart_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            ReportChartDrawingHelper.DrawChart(ViewModel.SecondaryChart, e.Surface.Canvas, e.Info);
        }

        private void TertiaryChart_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            ReportChartDrawingHelper.DrawChart(ViewModel.TertiaryChart, e.Surface.Canvas, e.Info);
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(ViewModel.FilePath) || !File.Exists(ViewModel.FilePath))
            {
                MessageBox.Show(this, "报表文件不存在，可能已被移动或删除。", "报表详情", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + ViewModel.FilePath + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开资源管理器失败：" + ex.Message, "报表详情", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void InvalidateCharts()
        {
            try
            {
                PrimaryChartCanvas?.InvalidateVisual();
                SecondaryChartCanvas?.InvalidateVisual();
                CompactTertiaryChartCanvas?.InvalidateVisual();
                StandaloneTertiaryChartCanvas?.InvalidateVisual();
            }
            catch
            {
                // 忽略图表刷新异常
            }
        }

        private void NestedScrollRegion_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (ContentScrollViewer == null)
            {
                return;
            }

            ContentScrollViewer.ScrollToVerticalOffset(ContentScrollViewer.VerticalOffset - e.Delta);
            e.Handled = true;
        }

        private void DetailTableGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var dataGrid = sender as DataGrid;
            if (dataGrid == null)
            {
                return;
            }

            var innerScrollViewer = FindDescendant<ScrollViewer>(dataGrid);
            if (innerScrollViewer == null)
            {
                NestedScrollRegion_PreviewMouseWheel(sender, e);
                return;
            }

            var scrollingUp = e.Delta > 0;
            var atTop = innerScrollViewer.VerticalOffset <= 0;
            var atBottom = innerScrollViewer.VerticalOffset >= innerScrollViewer.ScrollableHeight;
            var cannotScrollInternally = innerScrollViewer.ScrollableHeight <= 0;
            if (cannotScrollInternally || (scrollingUp && atTop) || (!scrollingUp && atBottom))
            {
                NestedScrollRegion_PreviewMouseWheel(sender, e);
            }
        }

        private static T FindDescendant<T>(DependencyObject source) where T : DependencyObject
        {
            if (source == null)
            {
                return null;
            }

            var count = VisualTreeHelper.GetChildrenCount(source);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(source, i);
                if (child is T typed)
                {
                    return typed;
                }

                var nested = FindDescendant<T>(child);
                if (nested != null)
                {
                    return nested;
                }
            }

            return null;
        }

        public sealed class ReportDetailWindowViewModel
        {
            public ReportDetailWindowViewModel(ReportInfo info, StructuredReportPreview preview)
            {
                var safePreview = preview ?? new StructuredReportPreview();

                ReportTitle = string.IsNullOrWhiteSpace(info?.Title) ? "报表详情" : info.Title;
                ReportMetaText = BuildMetaText(info);
                FilePath = info?.FilePath ?? string.Empty;

                PreviewKpis = (safePreview.Kpis ?? new List<ReportPreviewKpi>()).ToList();
                PrimaryChart = safePreview.PrimaryChart;
                SecondaryChart = safePreview.SecondaryChart;
                TertiaryChart = safePreview.TertiaryChart;
                PreviewMarkdown = !string.IsNullOrWhiteSpace(safePreview.AnalysisMarkdown)
                    ? safePreview.AnalysisMarkdown
                    : "> 当前报表暂无 AI 分析正文。";
                DetailTitle = !string.IsNullOrWhiteSpace(safePreview.DetailTitle) ? safePreview.DetailTitle : "明细数据";
                DetailTableView = safePreview.DetailTable != null ? safePreview.DetailTable.DefaultView : null;
                PreviewNotes = (safePreview.Notes ?? new List<string>())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToList();
            }

            public string ReportTitle { get; }
            public string ReportMetaText { get; }
            public string FilePath { get; }
            public IList<ReportPreviewKpi> PreviewKpis { get; }
            public ReportChartDefinition PrimaryChart { get; }
            public ReportChartDefinition SecondaryChart { get; }
            public ReportChartDefinition TertiaryChart { get; }
            public string PreviewMarkdown { get; }
            public string DetailTitle { get; }
            public DataView DetailTableView { get; }
            public IList<string> PreviewNotes { get; }

            public bool HasPrimaryChart => PrimaryChart != null;
            public bool HasSecondaryChart => SecondaryChart != null;
            public bool HasTertiaryChart => TertiaryChart != null;
            public bool HasCompactTertiaryChart => TertiaryChart != null && TertiaryChart.Kind == ReportChartKind.Donut;
            public bool HasStandaloneTertiaryChart => TertiaryChart != null && TertiaryChart.Kind != ReportChartKind.Donut;
            public bool HasDetailTable => DetailTableView != null && DetailTableView.Count > 0;
            public bool HasPreviewNotes => PreviewNotes != null && PreviewNotes.Count > 0;

            private static string BuildMetaText(ReportInfo info)
            {
                if (info == null)
                {
                    return "未找到报表元数据";
                }

                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(info.DateLabel))
                {
                    parts.Add(info.DateLabel);
                }

                if (info.GeneratedAt != default)
                {
                    parts.Add("更新：" + info.GeneratedAt.ToString("yyyy-MM-dd HH:mm"));
                }

                if (!string.IsNullOrWhiteSpace(info.FileName))
                {
                    parts.Add("文件：" + info.FileName);
                }

                return parts.Count > 0 ? string.Join("  ·  ", parts) : "未解析日期";
            }
        }
    }
}
