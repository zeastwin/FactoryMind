using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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

        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (IsInsideSecondaryRiskCard(e.OriginalSource as DependencyObject))
                return;

            CloseSecondaryRiskDropdowns(null);
        }

        private void SecondaryCardButton_Checked(object sender, RoutedEventArgs e)
        {
            var button = sender as ToggleButton;
            CloseSecondaryRiskDropdowns(button);
            SetSecondaryRiskCardZIndex(button, 100);
        }

        private void SecondaryCardButton_Unchecked(object sender, RoutedEventArgs e)
        {
            SetSecondaryRiskCardZIndex(sender as ToggleButton, 0);
        }

        private void CloseSecondaryRiskDropdowns(ToggleButton except)
        {
            foreach (var button in FindVisualChildren<ToggleButton>(this))
            {
                if (button == except)
                    continue;

                if (button.Name == "SecondaryCardButton")
                {
                    button.IsChecked = false;
                    SetSecondaryRiskCardZIndex(button, 0);
                }
            }
        }

        private static void SetSecondaryRiskCardZIndex(DependencyObject source, int zIndex)
        {
            var root = FindTaggedAncestor(source, "SecondaryRiskCard");
            if (root != null)
                Panel.SetZIndex(root, zIndex);

            var presenter = FindVisualAncestor<ContentPresenter>(root ?? source);
            if (presenter != null)
                Panel.SetZIndex(presenter, zIndex);
        }

        private static bool IsInsideSecondaryRiskCard(DependencyObject source)
        {
            return FindTaggedAncestor(source, "SecondaryRiskCard") != null;
        }

        private static FrameworkElement FindTaggedAncestor(DependencyObject source, string tag)
        {
            var current = source;
            while (current != null)
            {
                var element = current as FrameworkElement;
                if (string.Equals(element?.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
                    return element;

                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        private static T FindVisualAncestor<T>(DependencyObject source)
            where T : DependencyObject
        {
            var current = source;
            while (current != null)
            {
                var typed = current as T;
                if (typed != null)
                    return typed;

                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root)
            where T : DependencyObject
        {
            if (root == null)
                yield break;

            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(root, index);
                var typed = child as T;
                if (typed != null)
                    yield return typed;

                foreach (var nested in FindVisualChildren<T>(child))
                    yield return nested;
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
                dimensionItems,
                ProcessRiskFocusChartKind.Dimension);
            ObjectChart = new ProcessRiskFocusPieChart(
                "关注对象分布",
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

        public IList<ProcessRiskFocusMiniBar> MetricBars
        {
            get
            {
                var line = MetricLine;
                if (string.IsNullOrWhiteSpace(line))
                    return new List<ProcessRiskFocusMiniBar>();

                var bars = new List<ProcessRiskFocusMiniBar>();
                string sampleLabel;
                double sampleHit;
                double sampleTotal;
                if (TryExtractSample(line, out sampleLabel, out sampleHit, out sampleTotal) && sampleTotal > 0)
                {
                    bars.Add(new ProcessRiskFocusMiniBar
                    {
                        Label = string.IsNullOrWhiteSpace(sampleLabel) ? "样本命中" : sampleLabel,
                        ValueText = FormatNumber(sampleHit) + " / " + FormatNumber(sampleTotal),
                        BarValue = ClampPercent(sampleHit / sampleTotal * 100d),
                        BarBrush = CreateBrush("#0EA5A4")
                    });
                }

                return bars;
            }
        }

        public bool HasMetricBars => MetricBars.Count > 0;
        public bool HasRiskReading => HasMetricComparison || HasDeviationReading || HasMetricBars;

        public ProcessRiskFocusMetricComparison MetricComparison
        {
            get
            {
                var line = MetricLine;
                if (string.IsNullOrWhiteSpace(line))
                    return null;

                double current;
                double baseline;
                if (!TryExtractPercent(line, "当前", out current) || !TryExtractPercent(line, "基线", out baseline))
                    return null;

                var diff = current - baseline;
                return new ProcessRiskFocusMetricComparison
                {
                    CurrentText = FormatPercentText(current),
                    BaselineText = FormatPercentText(baseline),
                    DeltaText = BuildDeltaText(diff),
                    DeltaBrush = ResolveDeltaBrush(diff),
                    CurrentValue = ClampPercent(current),
                    BaselineBeforeWidth = ClampPercent(baseline).ToString("0.###", CultureInfo.InvariantCulture) + "*",
                    BaselineAfterWidth = (100d - ClampPercent(baseline)).ToString("0.###", CultureInfo.InvariantCulture) + "*",
                    CurrentBrush = AccentBrush,
                    BaselineBrush = CreateBrush("#0F172A")
                };
            }
        }

        public bool HasMetricComparison => MetricComparison != null;

        public ProcessRiskFocusDeviationReading DeviationReading
        {
            get
            {
                var line = MetricLine;
                if (string.IsNullOrWhiteSpace(line) || HasMetricComparison)
                    return null;

                var currentSegment = ExtractSegment(line, "当前", "基线");
                var baselineSegment = ExtractSegment(line, "基线", "样本");
                var sampleSegment = ExtractSegment(line, "样本", null);
                double current;
                if (!TryExtractLastNumber(currentSegment, out current))
                    return null;

                var baselineNumbers = ExtractBaselineNumbers(baselineSegment);
                if (baselineNumbers.Count == 0)
                    return null;

                var baselineLow = baselineNumbers.Min();
                var baselineHigh = baselineNumbers.Max();
                if (Math.Abs(baselineHigh - baselineLow) < 0.000001)
                {
                    baselineLow = baselineNumbers[0];
                    baselineHigh = baselineNumbers[0];
                }

                var axisMin = Math.Min(current, baselineLow);
                var axisMax = Math.Max(current, baselineHigh);
                var span = axisMax - axisMin;
                if (span <= 0)
                    span = Math.Max(1d, Math.Abs(axisMax) * 0.1d);

                axisMin -= span * 0.12d;
                axisMax += span * 0.12d;

                var currentPercent = ScaleToPercent(current, axisMin, axisMax);
                var baselineLowPercent = ScaleToPercent(baselineLow, axisMin, axisMax);
                var baselineHighPercent = ScaleToPercent(baselineHigh, axisMin, axisMax);
                var rangeWidth = Math.Max(2d, baselineHighPercent - baselineLowPercent);
                var rangeBefore = Math.Max(0d, baselineLowPercent);
                var rangeAfter = Math.Max(0d, 100d - rangeBefore - rangeWidth);

                var deviation = CalculateDeviation(current, baselineLow, baselineHigh);
                return new ProcessRiskFocusDeviationReading
                {
                    CurrentText = string.IsNullOrWhiteSpace(currentSegment) ? FormatNumber(current) : currentSegment,
                    BaselineText = string.IsNullOrWhiteSpace(baselineSegment) ? FormatNumber(baselineLow) : baselineSegment,
                    DeltaText = BuildNumericDeviationText(deviation, baselineLow, baselineHigh),
                    DeltaBrush = ResolveDeltaBrush(deviation),
                    SampleText = sampleSegment,
                    HasSampleText = !string.IsNullOrWhiteSpace(sampleSegment),
                    AxisMinText = FormatNumber(axisMin),
                    AxisMaxText = FormatNumber(axisMax),
                    CurrentBeforeWidth = currentPercent.ToString("0.###", CultureInfo.InvariantCulture) + "*",
                    CurrentAfterWidth = (100d - currentPercent).ToString("0.###", CultureInfo.InvariantCulture) + "*",
                    BaselineBeforeWidth = rangeBefore.ToString("0.###", CultureInfo.InvariantCulture) + "*",
                    BaselineWidth = rangeWidth.ToString("0.###", CultureInfo.InvariantCulture) + "*",
                    BaselineAfterWidth = rangeAfter.ToString("0.###", CultureInfo.InvariantCulture) + "*",
                    CurrentBrush = AccentBrush,
                    BaselineBrush = CreateBrush("#CBD5E1")
                };
            }
        }

        public bool HasDeviationReading => DeviationReading != null;

        public IList<ProcessRiskFocusObjectBar> ObjectBars
        {
            get
            {
                var line = VisualDetailLines.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && x.StartsWith("关注对象", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrWhiteSpace(line))
                    return new List<ProcessRiskFocusObjectBar>();

                var matches = Regex.Matches(line, @"(?<label>[^\s，,]+)\s+(?<value>\d+(?:\.\d+)?)\s*条");
                var rows = matches.Cast<Match>()
                    .Select(x => new
                    {
                        Label = x.Groups["label"].Value.Trim(),
                        Value = ParseDoubleOrZero(x.Groups["value"].Value)
                    })
                    .Where(x => !string.IsNullOrWhiteSpace(x.Label) && x.Value > 0)
                    .ToList();
                if (rows.Count == 0)
                    return new List<ProcessRiskFocusObjectBar>();

                var max = rows.Max(x => x.Value);
                var total = rows.Sum(x => x.Value);
                return rows
                    .Select((x, index) => new ProcessRiskFocusObjectBar
                    {
                        Label = x.Label,
                        ValueText = FormatNumber(x.Value) + "条",
                        PercentText = total > 0 ? FormatPercentText(x.Value / total * 100d) : string.Empty,
                        BarValue = max > 0 ? ClampPercent(x.Value / max * 100d) : 0,
                        BarBrush = ResolveObjectBarBrush(index)
                    })
                    .ToList();
            }
        }

        public bool HasObjectBars => ObjectBars.Count > 0;

        public IList<string> ResidualDetailLines
        {
            get
            {
                return VisualDetailLines
                    .Where(x => !(LooksLikeMetricLine(x) && HasRiskReading) && !LooksLikeObjectLine(x))
                    .ToList();
            }
        }

        public bool HasResidualDetailLines => ResidualDetailLines.Count > 0;

        private string MetricLine
        {
            get
            {
                return VisualDetailLines.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && x.IndexOf("当前", StringComparison.OrdinalIgnoreCase) >= 0);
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

        private static bool LooksLikeMetricLine(string text)
        {
            return !string.IsNullOrWhiteSpace(text)
                && text.IndexOf("当前", StringComparison.OrdinalIgnoreCase) >= 0
                && text.IndexOf("基线", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool LooksLikeObjectLine(string text)
        {
            return !string.IsNullOrWhiteSpace(text)
                && text.StartsWith("关注对象", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryExtractPercent(string text, string key, out double value)
        {
            value = 0;
            var match = Regex.Match(text ?? string.Empty, Regex.Escape(key) + @"\s*(?<value>-?\d+(?:\.\d+)?)\s*%");
            return match.Success && double.TryParse(match.Groups["value"].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
        }

        private static string ExtractSegment(string text, string startKey, string endKey)
        {
            if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(startKey))
                return string.Empty;

            var start = text.IndexOf(startKey, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
                return string.Empty;

            start += startKey.Length;
            var end = string.IsNullOrWhiteSpace(endKey)
                ? -1
                : text.IndexOf(endKey, start, StringComparison.OrdinalIgnoreCase);
            var segment = end >= 0 ? text.Substring(start, end - start) : text.Substring(start);
            return segment.Trim().Trim('/', '，', ',', '；', ';').Trim();
        }

        private static bool TryExtractLastNumber(string text, out double value)
        {
            value = 0;
            var matches = Regex.Matches(text ?? string.Empty, @"-?\d+(?:\.\d+)?");
            if (matches.Count == 0)
                return false;

            return double.TryParse(matches[matches.Count - 1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
        }

        private static List<double> ExtractBaselineNumbers(string text)
        {
            var source = text ?? string.Empty;
            var rangeIndex = source.IndexOf("范围", StringComparison.OrdinalIgnoreCase);
            if (rangeIndex >= 0)
                source = source.Substring(rangeIndex + "范围".Length);

            return Regex.Matches(source, @"-?\d+(?:\.\d+)?")
                .Cast<Match>()
                .Select(x => ParseDoubleOrZero(x.Value))
                .ToList();
        }

        private static bool TryExtractSample(string text, out string label, out double hit, out double total)
        {
            label = string.Empty;
            hit = 0;
            total = 0;
            var match = Regex.Match(text ?? string.Empty, @"样本\s*(?<label>.*?)(?<hit>\d+(?:\.\d+)?)\s*/\s*(?<total>\d+(?:\.\d+)?)");
            if (!match.Success)
                return false;

            label = (match.Groups["label"].Value ?? string.Empty).Trim();
            return double.TryParse(match.Groups["hit"].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out hit)
                && double.TryParse(match.Groups["total"].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out total);
        }

        private static double ParseDoubleOrZero(string text)
        {
            double value;
            return double.TryParse(text ?? string.Empty, NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                ? value
                : 0;
        }

        private static double ClampPercent(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return 0;

            return Math.Max(0, Math.Min(100, value));
        }

        private static string FormatNumber(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 0.0001
                ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
                : value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string FormatPercentText(double value)
        {
            return value.ToString(value >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + "%";
        }

        private static string BuildDeltaText(double diff)
        {
            var prefix = diff >= 0 ? "高出 " : "低于 ";
            return prefix + FormatNumber(Math.Abs(diff)) + " 个百分点";
        }

        private static double CalculateDeviation(double current, double baselineLow, double baselineHigh)
        {
            if (current > baselineHigh)
                return current - baselineHigh;

            if (current < baselineLow)
                return current - baselineLow;

            return 0;
        }

        private static string BuildNumericDeviationText(double deviation, double baselineLow, double baselineHigh)
        {
            if (Math.Abs(deviation) < 0.000001)
                return "在基线内";

            if (Math.Abs(baselineHigh - baselineLow) < 0.000001)
                return (deviation >= 0 ? "高出 " : "低于 ") + FormatNumber(Math.Abs(deviation));

            return (deviation >= 0 ? "高出范围 " : "低于范围 ") + FormatNumber(Math.Abs(deviation));
        }

        private static double ScaleToPercent(double value, double min, double max)
        {
            if (max <= min)
                return 50;

            return ClampPercent((value - min) / (max - min) * 100d);
        }

        private static Brush ResolveDeltaBrush(double diff)
        {
            return diff >= 0
                ? CreateBrush("#DC2626")
                : CreateBrush("#10B981");
        }

        private static Brush ResolveObjectBarBrush(int index)
        {
            switch (index)
            {
                case 0:
                    return CreateBrush("#2563EB");
                case 1:
                    return CreateBrush("#14B8A6");
                case 2:
                    return CreateBrush("#F59E0B");
                default:
                    return CreateBrush("#64748B");
            }
        }

        private static Brush CreateBrush(string hex)
        {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        }
    }

    public sealed class ProcessRiskFocusMiniBar
    {
        public string Label { get; set; } = string.Empty;
        public string ValueText { get; set; } = string.Empty;
        public double BarValue { get; set; }
        public Brush BarBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessRiskFocusMetricComparison
    {
        public string CurrentText { get; set; } = string.Empty;
        public string BaselineText { get; set; } = string.Empty;
        public string DeltaText { get; set; } = string.Empty;
        public Brush DeltaBrush { get; set; } = Brushes.Transparent;
        public double CurrentValue { get; set; }
        public string BaselineBeforeWidth { get; set; } = "0*";
        public string BaselineAfterWidth { get; set; } = "100*";
        public Brush CurrentBrush { get; set; } = Brushes.Transparent;
        public Brush BaselineBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessRiskFocusDeviationReading
    {
        public string CurrentText { get; set; } = string.Empty;
        public string BaselineText { get; set; } = string.Empty;
        public string DeltaText { get; set; } = string.Empty;
        public Brush DeltaBrush { get; set; } = Brushes.Transparent;
        public string SampleText { get; set; } = string.Empty;
        public bool HasSampleText { get; set; }
        public string AxisMinText { get; set; } = string.Empty;
        public string AxisMaxText { get; set; } = string.Empty;
        public string CurrentBeforeWidth { get; set; } = "50*";
        public string CurrentAfterWidth { get; set; } = "50*";
        public string BaselineBeforeWidth { get; set; } = "25*";
        public string BaselineWidth { get; set; } = "50*";
        public string BaselineAfterWidth { get; set; } = "25*";
        public Brush CurrentBrush { get; set; } = Brushes.Transparent;
        public Brush BaselineBrush { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessRiskFocusObjectBar
    {
        public string Label { get; set; } = string.Empty;
        public string ValueText { get; set; } = string.Empty;
        public string PercentText { get; set; } = string.Empty;
        public double BarValue { get; set; }
        public Brush BarBrush { get; set; } = Brushes.Transparent;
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
            IEnumerable<ProcessRiskFocusDistributionItem> items,
            ProcessRiskFocusChartKind chartKind)
        {
            Title = title ?? string.Empty;

            var sourceItems = (items ?? Enumerable.Empty<ProcessRiskFocusDistributionItem>())
                .Where(x => x != null && IsFinite(x.Value) && x.Value > 0)
                .OrderByDescending(x => x.Value)
                .ToList();
            var total = sourceItems.Sum(x => x.Value);
            var unit = sourceItems.Select(x => x.Unit).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty;
            TotalText = total > 0
                ? "共 " + FormatNumber(total) + unit
                : "暂无分布";
            Slices = BuildSlices(sourceItems, total, chartKind).ToList();
        }

        public string Title { get; }
        public string TotalText { get; }
        public IList<ProcessRiskFocusPieSlice> Slices { get; }

        private static IEnumerable<ProcessRiskFocusPieSlice> BuildSlices(
            IList<ProcessRiskFocusDistributionItem> sourceItems,
            double total,
            ProcessRiskFocusChartKind chartKind)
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
                    BadgeText = BuildSliceBadge(index),
                    DescriptionText = BuildSliceDescription(chartKind, item, index),
                    Fill = item.Fill ?? Brushes.Transparent,
                    Geometry = CreatePieGeometry(104d, 104d, 92d, startAngle, sweep)
                };

                startAngle += sweep;
            }
        }

        private static string BuildSliceBadge(int index)
        {
            if (index == 0)
                return "主导";

            if (index == 1)
                return "次高";

            return "补充";
        }

        private static string BuildSliceDescription(ProcessRiskFocusChartKind chartKind, ProcessRiskFocusDistributionItem item, int index)
        {
            if (item == null)
                return string.Empty;

            if (chartKind == ProcessRiskFocusChartKind.Object)
            {
                if (index == 0)
                    return "证据最集中，是本轮主要关注对象。";

                if (index == 1)
                    return "次高集中对象，反映风险并非单点出现。";

                return "补充关注对象，用于观察风险覆盖面。";
            }

            var label = item.Label ?? string.Empty;
            if (label.IndexOf("过程", StringComparison.OrdinalIgnoreCase) >= 0
                || label.IndexOf("指标", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "高度、补偿、时间等过程数值波动。";
            }

            if (label.IndexOf("压力", StringComparison.OrdinalIgnoreCase) >= 0
                || label.IndexOf("曲线", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "上升段、跳变点、平台段等曲线形态异常。";
            }

            return index == 0
                ? "本轮占比最高的风险类别。"
                : "本轮需要保留观察的风险类别。";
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
        public string BadgeText { get; set; } = string.Empty;
        public string DescriptionText { get; set; } = string.Empty;
        public Brush Fill { get; set; } = Brushes.Transparent;
        public Geometry Geometry { get; set; } = new PathGeometry();
    }
}
