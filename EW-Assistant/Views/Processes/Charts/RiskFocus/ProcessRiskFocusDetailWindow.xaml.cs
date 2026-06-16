using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessRiskFocusDetailWindow : Window
    {
        public ProcessRiskFocusDetailWindow(ProcessRiskFocusDetailViewModel viewModel)
        {
            InitializeComponent();
            ViewModel = viewModel ?? new ProcessRiskFocusDetailViewModel();
            DataContext = ViewModel;
        }

        public ProcessRiskFocusDetailViewModel ViewModel { get; }

        private void Window_Loaded(object sender, RoutedEventArgs e)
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

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e == null || e.ChangedButton != MouseButton.Left)
                return;

            try
            {
                DragMove();
                e.Handled = true;
            }
            catch
            {
            }
        }
    }

    public sealed class ProcessRiskFocusDetailViewModel
    {
        public ProcessRiskFocusDetailViewModel()
            : this(string.Empty, Enumerable.Empty<ProcessRiskFocusItem>(), Enumerable.Empty<ProcessRiskFocusDistributionItem>(), Enumerable.Empty<ProcessRiskFocusDistributionItem>())
        {
        }

        public ProcessRiskFocusDetailViewModel(
            string scopeText,
            IEnumerable<ProcessRiskFocusItem> riskItems,
            IEnumerable<ProcessRiskFocusDistributionItem> dimensionItems,
            IEnumerable<ProcessRiskFocusDistributionItem> objectItems)
        {
            ScopeText = scopeText ?? string.Empty;
            var orderedRiskItems = (riskItems ?? Enumerable.Empty<ProcessRiskFocusItem>())
                .Where(x => x != null)
                .OrderByDescending(x => x.SeverityRank)
                .ThenBy(x => x.SortIndex)
                .ToList();
            if (orderedRiskItems.Count == 0)
            {
                orderedRiskItems.Add(new ProcessRiskFocusItem
                {
                    Title = "当前风险项",
                    Detail = "未形成具体风险项",
                    SeverityText = "暂无等级",
                    AccentBrush = CreateBrush("#10B981")
                });
            }

            RiskItems = orderedRiskItems;
            PriorityRiskItems = orderedRiskItems.Take(3).ToList();
            for (var index = 0; index < PriorityRiskItems.Count; index++)
            {
                PriorityRiskItems[index].PriorityLabel = "TOP " + (index + 1).ToString(CultureInfo.InvariantCulture);
            }

            SecondaryRiskItems = orderedRiskItems.Skip(3).ToList();
            HasSecondaryRiskItems = SecondaryRiskItems.Count > 0;
            RiskSummaryText = "共 " + orderedRiskItems.Count.ToString(CultureInfo.InvariantCulture) + " 项";
            SecondaryRiskSummaryText = SecondaryRiskItems.Count.ToString(CultureInfo.InvariantCulture) + " 项";
            DimensionChart = new ProcessRiskFocusPieChart(
                "风险维度分布",
                "按具体风险项所属的数据维度归类，用来看本轮关注主要落在过程指标、压力曲线还是其它数据域。",
                "每个具体风险项计 1 项，并归入最主要的风险维度；同一风险项不会在多个维度重复计数。",
                "先看占比最高的维度，再回到上方具体风险项核对 SN、日期段和异常描述；占比较低的维度用于做交叉确认，避免漏掉伴随风险。",
                dimensionItems,
                ProcessRiskFocusChartKind.Dimension);
            ObjectChart = new ProcessRiskFocusPieChart(
                "关注对象分布",
                "按风险证据中出现的对象或工位聚合，用来看风险更集中在哪些现场对象上。",
                "优先使用样本证据中的对象/工位信息计数；同一风险项如果命中多个对象，会按对象分别计入，因此总条数可能大于风险项数量。",
                "先复核占比最高对象的 SN 明细、现场记录和相邻对象差异；若多个对象占比接近，说明风险可能不是单点问题，需要并行比较。",
                objectItems,
                ProcessRiskFocusChartKind.Object);
        }

        public string ScopeText { get; }
        public IList<ProcessRiskFocusItem> RiskItems { get; }
        public IList<ProcessRiskFocusItem> PriorityRiskItems { get; }
        public IList<ProcessRiskFocusItem> SecondaryRiskItems { get; }
        public bool HasSecondaryRiskItems { get; }
        public string RiskSummaryText { get; }
        public string SecondaryRiskSummaryText { get; }
        public ProcessRiskFocusPieChart DimensionChart { get; }
        public ProcessRiskFocusPieChart ObjectChart { get; }

        private static Brush CreateBrush(string hex)
        {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        }
    }

    public sealed class ProcessRiskFocusItem
    {
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
        public string DateText { get; set; } = string.Empty;
        public string MetaText { get; set; } = string.Empty;
        public string SeverityText { get; set; } = string.Empty;
        public string PriorityLabel { get; set; } = string.Empty;
        public int SeverityRank { get; set; }
        public int SortIndex { get; set; }
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
        public IList<string> DetailLines
        {
            get
            {
                return (Detail ?? string.Empty)
                    .Split(new[] { "\r\n\r\n", "\n\n", "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToList();
            }
        }

        public IList<string> VisualDetailLines
        {
            get
            {
                var lines = DetailLines
                    .Where(x => !LooksLikeMetaLine(x))
                    .ToList();

                return lines.Count == 0 ? DetailLines : lines;
            }
        }

        private bool LooksLikeMetaLine(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return false;

            return !string.IsNullOrWhiteSpace(DateText)
                && text.IndexOf(DateText, StringComparison.OrdinalIgnoreCase) >= 0
                && !string.IsNullOrWhiteSpace(SeverityText)
                && text.IndexOf(SeverityText, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public sealed class ProcessRiskFocusDistributionItem
    {
        public string Label { get; set; } = string.Empty;
        public double Value { get; set; }
        public string Unit { get; set; } = string.Empty;
        public Brush Fill { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessRiskFocusPieChart
    {
        public ProcessRiskFocusPieChart(
            string title,
            string description,
            string basisText,
            string readingText,
            IEnumerable<ProcessRiskFocusDistributionItem> items,
            ProcessRiskFocusChartKind chartKind)
        {
            Title = title ?? string.Empty;
            Description = description ?? string.Empty;
            BasisText = basisText ?? string.Empty;
            ReadingText = readingText ?? string.Empty;

            var sourceItems = (items ?? Enumerable.Empty<ProcessRiskFocusDistributionItem>())
                .Where(x => x != null && IsFinite(x.Value) && x.Value > 0)
                .OrderByDescending(x => x.Value)
                .ToList();
            var total = sourceItems.Sum(x => x.Value);
            var unit = sourceItems.Select(x => x.Unit).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty;
            TotalText = total > 0
                ? "共 " + FormatNumber(total) + unit
                : "暂无分布";
            Slices = BuildSlices(sourceItems, total).ToList();
            InsightText = BuildInsightText(chartKind, sourceItems, total);
        }

        public string Title { get; }
        public string Description { get; }
        public string TotalText { get; }
        public string InsightText { get; }
        public string BasisText { get; }
        public string ReadingText { get; }
        public IList<ProcessRiskFocusPieSlice> Slices { get; }

        private static IEnumerable<ProcessRiskFocusPieSlice> BuildSlices(IList<ProcessRiskFocusDistributionItem> sourceItems, double total)
        {
            if (total <= 0)
                yield break;

            var startAngle = -90d;
            for (var index = 0; index < sourceItems.Count; index++)
            {
                var item = sourceItems[index];
                var sweep = item.Value / total * 360d;
                if (index == sourceItems.Count - 1)
                    sweep = Math.Max(0d, 270d - startAngle);
                if (sweep >= 360d)
                    sweep = 359.99d;

                yield return new ProcessRiskFocusPieSlice
                {
                    Label = item.Label ?? string.Empty,
                    ValueText = FormatNumber(item.Value) + item.Unit,
                    PercentText = FormatPercent(item.Value / total * 100d),
                    Fill = item.Fill ?? Brushes.Transparent,
                    Geometry = CreatePieGeometry(104d, 104d, 92d, startAngle, sweep)
                };

                startAngle += sweep;
            }
        }

        private static string BuildInsightText(ProcessRiskFocusChartKind chartKind, IList<ProcessRiskFocusDistributionItem> items, double total)
        {
            if (items == null || items.Count == 0 || total <= 0)
                return "当前还没有形成有效分布，需先确认具体风险项是否已经生成。";

            var top = items[0];
            var topPercent = FormatPercent(top.Value / total * 100d);
            var topText = "「" + (top.Label ?? string.Empty) + "」" + FormatNumber(top.Value) + top.Unit + "，占 " + topPercent;
            var second = items.Count > 1 ? items[1] : null;
            var closeText = string.Empty;
            if (second != null)
            {
                var topRatio = top.Value / total;
                var secondRatio = second.Value / total;
                if (topRatio - secondRatio < 0.08d)
                {
                    closeText = "；同时「" + (second.Label ?? string.Empty) + "」占 " + FormatPercent(secondRatio * 100d) + "，与最高项差距不大，需要一起复核";
                }
            }

            if (chartKind == ProcessRiskFocusChartKind.Object)
            {
                return "当前关注对象中 " + topText + "，说明风险证据更集中出现在该对象上" + closeText + "。建议先从该对象关联的 SN、现场工位记录和相邻对象差异入手确认。";
            }

            return "当前风险维度中 " + topText + "，说明本轮风险主要集中在该类数据表现上" + closeText + "。建议先查看该维度对应的具体风险项，再结合其它维度做交叉验证。";
        }

        private static Geometry CreatePieGeometry(double centerX, double centerY, double radius, double startAngle, double sweepAngle)
        {
            var start = PointOnCircle(centerX, centerY, radius, startAngle);
            var end = PointOnCircle(centerX, centerY, radius, startAngle + sweepAngle);
            var figure = new PathFigure
            {
                StartPoint = new Point(centerX, centerY),
                IsClosed = true,
                IsFilled = true
            };
            figure.Segments.Add(new LineSegment(start, true));
            figure.Segments.Add(new ArcSegment(
                end,
                new Size(radius, radius),
                0d,
                sweepAngle > 180d,
                SweepDirection.Clockwise,
                true));
            figure.Segments.Add(new LineSegment(new Point(centerX, centerY), true));

            return new PathGeometry(new[] { figure });
        }

        private static Point PointOnCircle(double centerX, double centerY, double radius, double angle)
        {
            var radians = angle * Math.PI / 180d;
            return new Point(
                centerX + Math.Cos(radians) * radius,
                centerY + Math.Sin(radians) * radius);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string FormatNumber(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 0.0001
                ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
                : value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string FormatPercent(double value)
        {
            if (!IsFinite(value))
                return "0%";

            return value.ToString(value >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + "%";
        }
    }

    public enum ProcessRiskFocusChartKind
    {
        Dimension,
        Object
    }

    public sealed class ProcessRiskFocusPieSlice
    {
        public string Label { get; set; } = string.Empty;
        public string ValueText { get; set; } = string.Empty;
        public string PercentText { get; set; } = string.Empty;
        public Brush Fill { get; set; } = Brushes.Transparent;
        public Geometry Geometry { get; set; } = new PathGeometry();
    }
}
