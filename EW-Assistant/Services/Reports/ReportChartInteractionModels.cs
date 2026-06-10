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
            EvidenceItems = new List<ReportChartEvidenceItem>();
        }

        public string Label { get; set; }
        public string DetailTitle { get; set; }
        public string Summary { get; set; }
        public IList<ReportChartMetricItem> Metrics { get; set; }
        public IList<ReportChartDetailSection> DetailSections { get; set; }
        public IList<ReportChartEvidenceItem> EvidenceItems { get; set; }
        public DataTable DetailTable { get; set; }
        public bool SuppressCoreJudgement { get; set; }
        public bool SuppressAiAnalysis { get; set; }

        public bool HasMetrics => Metrics != null && Metrics.Count > 0;
        public bool HasDetailSections => DetailSections != null && DetailSections.Count > 0;
        public bool HasEvidenceItems => EvidenceItems != null && EvidenceItems.Count > 0;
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
        public bool IsWide { get; set; }
        public IList<ReportChartDetailItem> Items { get; set; }
    }

    public class ReportChartDetailItem
    {
        public string Name { get; set; }
        public string Value { get; set; }
        public Brush AccentBrush { get; set; }
        public ReportChartDataPoint DrilldownDataPoint { get; set; }
    }

    public class ReportChartEvidenceItem
    {
        public ReportChartEvidenceItem()
        {
            CurvePoints = new List<ReportChartEvidencePoint>();
            Bars = new List<ReportChartEvidenceBar>();
            Rows = new List<ReportChartEvidenceRow>();
        }

        public string Kind { get; set; }
        public string Title { get; set; }
        public string Summary { get; set; }
        public string Signal { get; set; }
        public string Station { get; set; }
        public string ValueText { get; set; }
        public string BaselineText { get; set; }
        public double? JumpAxis { get; set; }
        public double? JumpPressure { get; set; }
        public Brush AccentBrush { get; set; }
        public IList<ReportChartEvidencePoint> CurvePoints { get; set; }
        public IList<ReportChartEvidenceBar> Bars { get; set; }
        public IList<ReportChartEvidenceRow> Rows { get; set; }
        public bool PreferChartOnly { get; set; }
        public double? ReferenceValue { get; set; }
        public string ReferenceText { get; set; }
    }

    public class ReportChartEvidencePoint
    {
        public double Axis { get; set; }
        public double Pressure { get; set; }
    }

    public class ReportChartEvidenceBar
    {
        public string Label { get; set; }
        public double Value { get; set; }
        public string ValueText { get; set; }
        public string MetaText { get; set; }
        public string BadgeText { get; set; }
        public Brush Fill { get; set; }
    }

    public class ReportChartEvidenceRow
    {
        public ReportChartEvidenceRow()
        {
            CurvePoints = new List<ReportChartEvidencePoint>();
        }

        public string Sample { get; set; }
        public string Station { get; set; }
        public string Signal { get; set; }
        public string Value { get; set; }
        public string Baseline { get; set; }
        public string MarkerText { get; set; }
        public Brush MarkerBrush { get; set; }
        public double? JumpAxis { get; set; }
        public double? JumpPressure { get; set; }
        public IList<ReportChartEvidencePoint> CurvePoints { get; set; }
        public bool HasMarkerText => !string.IsNullOrWhiteSpace(MarkerText);
    }
}
