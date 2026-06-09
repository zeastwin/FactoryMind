using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using EW_Assistant.Services.Reports;

namespace EW_Assistant.Views.Reports
{
    public partial class ReportChartDrilldownWindow : Window
    {
        public ReportChartDrilldownWindow(string reportTitle, ReportChartDataPoint dataPoint)
        {
            InitializeComponent();
            ViewModel = new ReportChartDrilldownViewModel(reportTitle, dataPoint);
            DataContext = ViewModel;
            Title = string.IsNullOrWhiteSpace(ViewModel.WindowTitle) ? "图表详情" : ViewModel.WindowTitle;
        }

        public ReportChartDrilldownViewModel ViewModel { get; }

        private void ReportChartDrilldownWindow_Loaded(object sender, RoutedEventArgs e)
        {
            var workArea = SystemParameters.WorkArea;
            MaxWidth = Math.Max(MinWidth, workArea.Width * 0.96);
            MaxHeight = Math.Max(MinHeight, workArea.Height * 0.94);

            Width = Math.Min(Width, MaxWidth);
            Height = Math.Min(Height, MaxHeight);

            Left = workArea.Left + Math.Max(0, (workArea.Width - Width) / 2);
            Top = workArea.Top + Math.Max(0, (workArea.Height - Height) / 2);
        }

        private void CloseWindowButton_Click(object sender, RoutedEventArgs e)
        {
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

        private void DetailTable_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
        {
            var header = (e.Column.Header as string) ?? string.Empty;
            e.Column.Header = ToReadableHeader(header);
            e.Column.MinWidth = ResolveColumnMinWidth(header);

            var textColumn = e.Column as DataGridTextColumn;
            if (textColumn != null)
            {
                var elementStyle = new Style(typeof(TextBlock));
                elementStyle.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                elementStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.None));
                textColumn.ElementStyle = elementStyle;
            }
        }

        private static string ToReadableHeader(string header)
        {
            var text = header ?? string.Empty;
            if (text.IndexOf("非零", System.StringComparison.OrdinalIgnoreCase) >= 0
                && (text.IndexOf("范围", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || text.IndexOf("区间", System.StringComparison.OrdinalIgnoreCase) >= 0))
                return "非零样本范围";

            if (text.IndexOf("观测", System.StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("区间", System.StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("range", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "多数样本范围";

            if (text.IndexOf("波动", System.StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("relative", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "波动对比值";

            return text;
        }

        private static double ResolveColumnMinWidth(string header)
        {
            if (string.IsNullOrWhiteSpace(header))
                return 110;

            if (header.IndexOf("摘要", System.StringComparison.OrdinalIgnoreCase) >= 0
                || header.IndexOf("说明", System.StringComparison.OrdinalIgnoreCase) >= 0
                || header.IndexOf("证据", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return 240;

            if (header.IndexOf("范围", System.StringComparison.OrdinalIgnoreCase) >= 0
                || header.IndexOf("区间", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return 180;

            if (header.IndexOf("指标", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return 160;

            return 110;
        }

        public sealed class ReportChartDrilldownViewModel
        {
            public ReportChartDrilldownViewModel(string reportTitle, ReportChartDataPoint dataPoint)
            {
                var safePoint = dataPoint ?? new ReportChartDataPoint();
                WindowTitle = !string.IsNullOrWhiteSpace(safePoint.DetailTitle) ? safePoint.DetailTitle : "图表详情";
                Subtitle = string.IsNullOrWhiteSpace(reportTitle)
                    ? safePoint.Label ?? string.Empty
                    : reportTitle + (string.IsNullOrWhiteSpace(safePoint.Label) ? string.Empty : " · " + safePoint.Label);
                Summary = safePoint.Summary ?? string.Empty;
                Metrics = (safePoint.Metrics ?? new List<ReportChartMetricItem>()).ToList();
                DetailSections = (safePoint.DetailSections ?? new List<ReportChartDetailSection>()).ToList();
                DetailTableView = safePoint.DetailTable != null ? safePoint.DetailTable.DefaultView : null;
            }

            public string WindowTitle { get; }
            public string Subtitle { get; }
            public string Summary { get; }
            public IList<ReportChartMetricItem> Metrics { get; }
            public IList<ReportChartDetailSection> DetailSections { get; }
            public DataView DetailTableView { get; }

            public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
            public bool HasMetrics => Metrics != null && Metrics.Count > 0;
            public bool HasDetailSections => DetailSections != null && DetailSections.Count > 0;
            public bool HasDetailTable => DetailTableView != null && DetailTableView.Count > 0;
        }
    }
}
