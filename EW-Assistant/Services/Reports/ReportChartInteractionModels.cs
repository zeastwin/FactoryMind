using System.Collections.Generic;
using System.Data;
using System.Windows.Media;

namespace EW_Assistant.Services.Reports
{
    public class ReportChartMetricItem
    {
        public string Name { get; set; }
        public string Value { get; set; }
        public string Description { get; set; }
        public Brush AccentBrush { get; set; }
    }

    public class ReportChartDataPoint
    {
        public ReportChartDataPoint()
        {
            Metrics = new List<ReportChartMetricItem>();
            DetailSections = new List<ReportChartDetailSection>();
        }

        public string Label { get; set; }
        public string DetailTitle { get; set; }
        public string Summary { get; set; }
        public IList<ReportChartMetricItem> Metrics { get; set; }
        public IList<ReportChartDetailSection> DetailSections { get; set; }
        public DataTable DetailTable { get; set; }

        public bool HasMetrics => Metrics != null && Metrics.Count > 0;
        public bool HasDetailSections => DetailSections != null && DetailSections.Count > 0;
        public bool HasDetailTable => DetailTable != null && DetailTable.Rows.Count > 0;
    }

    public class ReportChartDetailSection
    {
        public ReportChartDetailSection()
        {
            Items = new List<ReportChartDetailItem>();
        }

        public string Title { get; set; }
        public string Summary { get; set; }
        public IList<ReportChartDetailItem> Items { get; set; }
    }

    public class ReportChartDetailItem
    {
        public string Name { get; set; }
        public string Value { get; set; }
        public Brush AccentBrush { get; set; }
    }
}
