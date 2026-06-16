using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Text.RegularExpressions;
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
            TryDragWindow(e, ignoreInteractiveSource: true);
        }

        private void DialogSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            TryDragWindow(e, ignoreInteractiveSource: true);
        }

        private void TryDragWindow(MouseButtonEventArgs e, bool ignoreInteractiveSource)
        {
            if (e == null || e.ChangedButton != MouseButton.Left)
                return;

            if (ignoreInteractiveSource && IsDragBlockedSource(e.OriginalSource as DependencyObject))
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

        private static bool IsDragBlockedSource(DependencyObject source)
        {
            if (source == null)
                return false;

            return FindAncestor<Button>(source) != null
                || FindAncestor<DataGrid>(source) != null
                || FindAncestor<ScrollViewer>(source) != null
                || FindAncestor<TextBox>(source) != null
                || FindAncestor<ComboBox>(source) != null
                || FindAncestor<ListBox>(source) != null;
        }

        private void DetailScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (DetailScrollViewer == null)
                return;

            var original = e.OriginalSource as DependencyObject;
            var dataGrid = FindAncestor<DataGrid>(original);
            if (dataGrid != null && CanScrollDataGrid(dataGrid, e.Delta))
                return;

            DetailScrollViewer.ScrollToVerticalOffset(DetailScrollViewer.VerticalOffset - e.Delta);
            e.Handled = true;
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
                || header.IndexOf("数据", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return 240;

            if (header.IndexOf("范围", System.StringComparison.OrdinalIgnoreCase) >= 0
                || header.IndexOf("区间", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return 180;

            if (header.IndexOf("指标", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return 160;

            return 110;
        }

        private static bool CanScrollDataGrid(DataGrid dataGrid, int wheelDelta)
        {
            if (dataGrid == null)
                return false;

            var innerScrollViewer = FindDescendant<ScrollViewer>(dataGrid);
            if (innerScrollViewer == null || innerScrollViewer.ScrollableHeight <= 0d)
                return false;

            return wheelDelta > 0
                ? innerScrollViewer.VerticalOffset > 0d
                : innerScrollViewer.VerticalOffset < innerScrollViewer.ScrollableHeight;
        }

        private static T FindAncestor<T>(DependencyObject source) where T : DependencyObject
        {
            var current = source;
            while (current != null)
            {
                if (current is T typed)
                    return typed;

                current = GetParentObject(current);
            }

            return null;
        }

        private static DependencyObject GetParentObject(DependencyObject source)
        {
            if (source == null)
                return null;

            if (source is ContentElement contentElement)
            {
                var contentParent = ContentOperations.GetParent(contentElement);
                if (contentParent != null)
                    return contentParent;

                return (source as FrameworkContentElement)?.Parent;
            }

            if (source is Visual || source is System.Windows.Media.Media3D.Visual3D)
                return VisualTreeHelper.GetParent(source) ?? (source as FrameworkElement)?.Parent;

            return (source as FrameworkElement)?.Parent;
        }

        private static T FindDescendant<T>(DependencyObject source) where T : DependencyObject
        {
            if (source == null)
                return null;

            var count = VisualTreeHelper.GetChildrenCount(source);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(source, i);
                if (child is T typed)
                    return typed;

                var nested = FindDescendant<T>(child);
                if (nested != null)
                    return nested;
            }

            return null;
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
                EvidenceItems = (safePoint.EvidenceItems ?? new List<ReportChartEvidenceItem>())
                    .Select(x => new ReportChartEvidenceViewItem(x))
                    .ToList();
                DetailSections = (safePoint.DetailSections ?? new List<ReportChartDetailSection>())
                    .Select(x => new ReportChartDetailSectionViewItem(x))
                    .ToList();
                DetailTableView = safePoint.DetailTable != null ? safePoint.DetailTable.DefaultView : null;
            }

            public string WindowTitle { get; }
            public string Subtitle { get; }
            public string Summary { get; }
            public IList<ReportChartMetricItem> Metrics { get; }
            public IList<ReportChartEvidenceViewItem> EvidenceItems { get; }
            public IList<ReportChartDetailSectionViewItem> DetailSections { get; }
            public DataView DetailTableView { get; }

            public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
            public bool HasMetrics => Metrics != null && Metrics.Count > 0;
            public bool HasEvidenceItems => EvidenceItems != null && EvidenceItems.Count > 0;
            public bool HasDetailSections => DetailSections != null && DetailSections.Count > 0;
            public bool HasDetailTable => DetailTableView != null && DetailTableView.Count > 0;
        }

        public sealed class ReportChartDetailSectionViewItem
        {
            public ReportChartDetailSectionViewItem(ReportChartDetailSection source)
            {
                source = source ?? new ReportChartDetailSection();
                Title = source.Title ?? string.Empty;
                Summary = source.Summary ?? string.Empty;
                IsWide = source.IsWide;
                Items = (source.Items ?? new List<ReportChartDetailItem>())
                    .Select(x => new ReportChartDetailItemViewItem(x))
                    .ToList();
            }

            public string Title { get; }
            public string Summary { get; }
            public bool IsWide { get; }
            public IList<ReportChartDetailItemViewItem> Items { get; }
            public bool HasItems => Items != null && Items.Count > 0;
        }

        public sealed class ReportChartDetailItemViewItem
        {
            public ReportChartDetailItemViewItem(ReportChartDetailItem source)
            {
                source = source ?? new ReportChartDetailItem();
                Name = source.Name ?? string.Empty;
                Value = source.Value ?? string.Empty;
                CategoryText = ResolveCategoryText(Name, Value);
                IconText = ResolveIconText(Name, Value);
                AccentBrush = ResolveAccentBrush(Name, Value, source.AccentBrush);
                AccentSoftBrush = MakeSoftBrush(AccentBrush, 0.11);
                BorderBrush = MakeSoftBrush(AccentBrush, 0.28);
                ProgressTrackBrush = MakeSoftBrush(AccentBrush, 0.16);
                PercentValue = ResolvePercentValue(Value);
                HasPercentValue = PercentValue.HasValue;
                IsNarrative = ResolveIsNarrative(Name, Value);
                ValueFontSize = IsNarrative ? 13 : 15;
                MiniBars = BuildMiniBars(Name + "|" + Value, AccentBrush, HasPercentValue).ToList();
            }

            public string Name { get; }
            public string Value { get; }
            public string CategoryText { get; }
            public string IconText { get; }
            public Brush AccentBrush { get; }
            public Brush AccentSoftBrush { get; }
            public Brush BorderBrush { get; }
            public Brush ProgressTrackBrush { get; }
            public double? PercentValue { get; }
            public bool HasPercentValue { get; }
            public bool HasMiniBars => !HasPercentValue && MiniBars.Count > 0;
            public bool IsNarrative { get; }
            public double ValueFontSize { get; }
            public IList<ReportChartMiniBar> MiniBars { get; }

            private static string ResolveCategoryText(string name, string value)
            {
                var text = (name ?? string.Empty) + " " + (value ?? string.Empty);
                if (ContainsAny(text, "日期", "时间", "窗口"))
                    return "时间";
                if (ContainsAny(text, "率", "占比", "%", "百分"))
                    return "占比";
                if (ContainsAny(text, "样本", "数量", "曲线"))
                    return "样本";
                if (ContainsAny(text, "基线", "全周期"))
                    return "基线";
                if (ContainsAny(text, "风险", "异常", "等级"))
                    return "风险";
                if (ContainsAny(text, "建议", "排查", "复核", "下一步", "查看顺序", "优先查看"))
                    return "行动";
                if (ContainsAny(text, "工位", "对象", "维度", "类别"))
                    return "定位";
                if (ContainsAny(text, "压力", "跳变", "曲线"))
                    return "曲线";

                return "数据";
            }

            private static string ResolveIconText(string name, string value)
            {
                var text = (name ?? string.Empty) + " " + (value ?? string.Empty);
                if (ContainsAny(text, "日期", "时间", "窗口"))
                    return "日";
                if (ContainsAny(text, "率", "占比", "%", "百分"))
                    return "%";
                if (ContainsAny(text, "样本", "数量", "曲线"))
                    return "样";
                if (ContainsAny(text, "基线", "全周期"))
                    return "基";
                if (ContainsAny(text, "风险", "异常", "等级"))
                    return "!";
                if (ContainsAny(text, "建议", "排查", "复核", "下一步", "查看顺序", "优先查看"))
                    return "查";
                if (ContainsAny(text, "工位", "对象", "维度", "类别"))
                    return "位";
                if (ContainsAny(text, "压力", "跳变", "曲线"))
                    return "曲";
                if (ContainsAny(text, "指标", "因子"))
                    return "因";

                return "值";
            }

            private static bool ResolveIsNarrative(string name, string value)
            {
                var text = (name ?? string.Empty) + " " + (value ?? string.Empty);
                return (value ?? string.Empty).Length > 42
                    || ContainsAny(text, "建议", "排查", "复核", "下一步", "查看顺序", "优先查看", "统计依据", "结论", "说明", "为什么重要", "异常表现", "正常表现", "变化含义");
            }

            private static Brush ResolveAccentBrush(string name, string value, Brush sourceBrush)
            {
                var solid = sourceBrush as SolidColorBrush;
                if (solid != null && solid.Color.A > 0)
                    return sourceBrush;

                var text = (name ?? string.Empty) + " " + (value ?? string.Empty);
                if (ContainsAny(text, "异常", "风险", "升高", "高关注", "失败"))
                    return CreateSolidBrush("#DC2626");
                if (ContainsAny(text, "建议", "排查", "复核", "下一步", "查看"))
                    return CreateSolidBrush("#F59E0B");
                if (ContainsAny(text, "基线", "全周期"))
                    return CreateSolidBrush("#64748B");
                if (ContainsAny(text, "压力", "跳变", "曲线"))
                    return CreateSolidBrush("#14B8A6");
                if (ContainsAny(text, "样本", "数量", "日期", "窗口"))
                    return CreateSolidBrush("#2563EB");
                if (ContainsAny(text, "稳定", "正常"))
                    return CreateSolidBrush("#10B981");

                return CreateSolidBrush("#6366F1");
            }

            private static double? ResolvePercentValue(string value)
            {
                var match = Regex.Match(value ?? string.Empty, @"(-?\d+(?:\.\d+)?)\s*%");
                if (!match.Success)
                    return null;

                if (!double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
                    return null;

                if (double.IsNaN(percent) || double.IsInfinity(percent))
                    return null;

                return Math.Max(0, Math.Min(100, percent));
            }

            private static IEnumerable<ReportChartMiniBar> BuildMiniBars(string seedText, Brush accentBrush, bool skip)
            {
                if (skip)
                    yield break;

                var seed = Math.Abs((seedText ?? string.Empty).GetHashCode());
                var heights = new[] { 14d, 22d, 18d, 30d, 24d };
                for (var i = 0; i < heights.Length; i++)
                {
                    var offset = ((seed >> (i * 3)) & 7) - 3;
                    yield return new ReportChartMiniBar
                    {
                        Height = Math.Max(10, heights[i] + offset),
                        Fill = i == heights.Length - 1 ? accentBrush : MakeSoftBrush(accentBrush, 0.34 + i * 0.08)
                    };
                }
            }

            private static bool ContainsAny(string text, params string[] keys)
            {
                text = text ?? string.Empty;
                foreach (var key in keys ?? Array.Empty<string>())
                {
                    if (!string.IsNullOrWhiteSpace(key)
                        && text.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }

                return false;
            }

            private static Brush CreateSolidBrush(string hex)
            {
                return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            }

            private static Brush MakeSoftBrush(Brush brush, double opacity)
            {
                var solid = brush as SolidColorBrush;
                var color = solid?.Color ?? Color.FromRgb(99, 102, 241);
                var alpha = (byte)Math.Max(0, Math.Min(255, opacity * 255));
                return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
            }
        }

        public sealed class ReportChartMiniBar
        {
            public double Height { get; set; }
            public Brush Fill { get; set; }
        }

        public sealed class ReportChartPieSlice
        {
            public string Label { get; set; }
            public string ValueText { get; set; }
            public string PercentText { get; set; }
            public string BadgeText { get; set; }
            public Brush Fill { get; set; }
            public Geometry Geometry { get; set; }
        }

        public sealed class ReportChartEvidenceViewItem
        {
            private const double PlotLeft = 54;
            private const double PlotTop = 24;
            private const double PlotRight = 500;
            private const double PlotBottom = 178;

            public ReportChartEvidenceViewItem(ReportChartEvidenceItem source)
            {
                source = source ?? new ReportChartEvidenceItem();
                Kind = source.Kind ?? string.Empty;
                Title = source.Title ?? string.Empty;
                Summary = source.Summary ?? string.Empty;
                Signal = source.Signal ?? string.Empty;
                Station = source.Station ?? string.Empty;
                ValueText = source.ValueText ?? string.Empty;
                BaselineText = source.BaselineText ?? string.Empty;
                AccentBrush = source.AccentBrush ?? Brushes.DodgerBlue;
                Rows = (source.Rows ?? new List<ReportChartEvidenceRow>()).ToList();
                PieSlices = BuildPieSlices(source.Bars).ToList();
                BuildCurve(source);
            }

            public string Kind { get; }
            public string Title { get; }
            public string Summary { get; }
            public string Signal { get; }
            public string Station { get; }
            public string ValueText { get; }
            public string BaselineText { get; }
            public Brush AccentBrush { get; }
            public IList<ReportChartEvidenceRow> Rows { get; }
            public IList<ReportChartPieSlice> PieSlices { get; }
            public PointCollection CurvePointCollection { get; private set; } = new PointCollection();
            public bool HasPieDistribution => PieSlices != null && PieSlices.Count > 0;
            public bool HasCurve => CurvePointCollection != null && CurvePointCollection.Count >= 2;
            public bool HasRows => Rows != null && Rows.Count > 0;
            public bool HasSignal => !string.IsNullOrWhiteSpace(Signal);
            public bool HasValueText => !string.IsNullOrWhiteSpace(ValueText);
            public bool HasJumpText => !string.IsNullOrWhiteSpace(JumpText);
            public bool HasMaxMarker { get; private set; }
            public bool HasJumpMarker { get; private set; }
            public double MaxMarkerLeft { get; private set; }
            public double MaxMarkerTop { get; private set; }
            public double JumpMarkerLeft { get; private set; }
            public double JumpMarkerTop { get; private set; }
            public string AxisMinLabel { get; private set; } = string.Empty;
            public string AxisMaxLabel { get; private set; } = string.Empty;
            public string PressureMinLabel { get; private set; } = string.Empty;
            public string PressureMaxLabel { get; private set; } = string.Empty;
            public string JumpText { get; private set; } = string.Empty;

            private static IEnumerable<ReportChartPieSlice> BuildPieSlices(IList<ReportChartEvidenceBar> bars)
            {
                var sourceBars = (bars ?? new List<ReportChartEvidenceBar>())
                    .Where(x => x != null && IsFinite(x.Value) && x.Value > 0)
                    .ToList();
                var total = sourceBars.Sum(x => x.Value);
                if (total <= 0)
                    yield break;

                var palette = new[]
                {
                    CreateSolidBrush("#DC2626"),
                    CreateSolidBrush("#F59E0B"),
                    CreateSolidBrush("#2563EB"),
                    CreateSolidBrush("#10B981"),
                    CreateSolidBrush("#7C3AED"),
                    CreateSolidBrush("#0891B2"),
                    CreateSolidBrush("#DB2777"),
                    CreateSolidBrush("#64748B")
                };

                var startAngle = -90d;
                for (var index = 0; index < sourceBars.Count; index++)
                {
                    var bar = sourceBars[index];
                    var sweep = bar.Value / total * 360d;
                    if (index == sourceBars.Count - 1)
                        sweep = Math.Max(0d, 270d - startAngle);
                    if (sweep >= 360d)
                        sweep = 359.99d;

                    var fill = ResolvePieFill(bar.Fill, palette[index % palette.Length]);
                    yield return new ReportChartPieSlice
                    {
                        Label = string.IsNullOrWhiteSpace(bar.MetaText) ? bar.Label ?? string.Empty : bar.MetaText,
                        ValueText = string.IsNullOrWhiteSpace(bar.ValueText)
                            ? FormatChartNumber(bar.Value)
                            : bar.ValueText,
                        PercentText = FormatPercent(bar.Value / total * 100d),
                        BadgeText = bar.BadgeText ?? string.Empty,
                        Fill = fill,
                        Geometry = CreatePieGeometry(92d, 92d, 82d, startAngle, sweep)
                    };

                    startAngle += sweep;
                }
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

            private static Brush ResolvePieFill(Brush source, Brush fallback)
            {
                var solid = source as SolidColorBrush;
                if (solid != null && solid.Color.A > 0)
                    return source;

                return fallback ?? Brushes.SlateGray;
            }

            private static Brush CreateSolidBrush(string hex)
            {
                return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            }

            private static string FormatPercent(double value)
            {
                if (!IsFinite(value))
                    return "0%";

                return value.ToString(value >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + "%";
            }

            private void BuildCurve(ReportChartEvidenceItem source)
            {
                var points = (source.CurvePoints ?? new List<ReportChartEvidencePoint>())
                    .Where(x => IsFinite(x.Axis) && IsFinite(x.Pressure))
                    .OrderBy(x => x.Axis)
                    .ToList();
                if (points.Count < 2)
                    return;

                var axisMin = points.Min(x => x.Axis);
                var axisMax = points.Max(x => x.Axis);
                var pressureMin = Math.Min(0, points.Min(x => x.Pressure));
                var pressureMax = points.Max(x => x.Pressure);
                if (axisMax <= axisMin)
                    axisMax = axisMin + 1;
                if (pressureMax <= pressureMin)
                    pressureMax = pressureMin + 1;

                var pressurePadding = Math.Max((pressureMax - pressureMin) * 0.08, 0.5);
                pressureMax += pressurePadding;

                AxisMinLabel = FormatChartNumber(axisMin);
                AxisMaxLabel = FormatChartNumber(axisMax);
                PressureMinLabel = FormatChartNumber(pressureMin);
                PressureMaxLabel = FormatChartNumber(pressureMax);

                CurvePointCollection = new PointCollection(points.Select(x =>
                    MapPoint(x.Axis, x.Pressure, axisMin, axisMax, pressureMin, pressureMax)));

                var maxPoint = points.OrderByDescending(x => x.Pressure).FirstOrDefault();
                if (maxPoint != null)
                {
                    var marker = MapPoint(maxPoint.Axis, maxPoint.Pressure, axisMin, axisMax, pressureMin, pressureMax);
                    MaxMarkerLeft = marker.X - 5;
                    MaxMarkerTop = marker.Y - 5;
                    HasMaxMarker = true;
                }

                if (source.JumpAxis.HasValue && source.JumpPressure.HasValue)
                {
                    var jump = MapPoint(source.JumpAxis.Value, source.JumpPressure.Value, axisMin, axisMax, pressureMin, pressureMax);
                    JumpMarkerLeft = jump.X - 5;
                    JumpMarkerTop = jump.Y - 5;
                    HasJumpMarker = true;
                    JumpText = "跳变点 " + FormatChartNumber(source.JumpAxis.Value) + " / " + FormatChartNumber(source.JumpPressure.Value);
                }
            }

            private static Point MapPoint(
                double axis,
                double pressure,
                double axisMin,
                double axisMax,
                double pressureMin,
                double pressureMax)
            {
                var x = PlotLeft + (axis - axisMin) / (axisMax - axisMin) * (PlotRight - PlotLeft);
                var y = PlotBottom - (pressure - pressureMin) / (pressureMax - pressureMin) * (PlotBottom - PlotTop);
                return new Point(x, y);
            }

            private static bool IsFinite(double value)
            {
                return !double.IsNaN(value) && !double.IsInfinity(value);
            }

            private static string FormatChartNumber(double value)
            {
                return Math.Abs(value - Math.Round(value)) < 0.0001
                    ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
                    : value.ToString("0.###", CultureInfo.InvariantCulture);
            }
        }
    }

    public sealed class DetailSectionWidthConverter : IMultiValueConverter
    {
        private const double DefaultWidth = 580;
        private const double MinWidth = 420;
        private const double ItemRightMargin = 12;
        private const int PreferredColumnCount = 2;

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            var availableWidth = values != null && values.Length > 0 && values[0] is double width
                ? width
                : 0;
            var isWide = values != null && values.Length > 1 && values[1] is bool wide && wide;

            if (availableWidth <= 0)
                return DefaultWidth;

            var singleColumnWidth = Math.Max(MinWidth, availableWidth - ItemRightMargin);
            if (isWide)
                return singleColumnWidth;

            var twoColumnWidth = (availableWidth - ItemRightMargin * PreferredColumnCount) / PreferredColumnCount;
            if (twoColumnWidth >= MinWidth)
                return Math.Min(DefaultWidth, twoColumnWidth);

            return Math.Min(DefaultWidth, singleColumnWidth);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    public sealed class DetailItemWidthConverter : IMultiValueConverter
    {
        private const double CompactWidth = 258;
        private const double WideWidth = 534;
        private const double MinCompactWidth = 180;
        private const double MinWideWidth = 260;
        private const double ItemRightMargin = 10;

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            var availableWidth = values != null && values.Length > 0 && values[0] is double width
                ? width
                : 0;
            var isNarrative = values != null && values.Length > 1 && values[1] is bool narrative && narrative;

            if (availableWidth <= 0)
                return isNarrative ? WideWidth : CompactWidth;

            var singleColumnWidth = Math.Max(isNarrative ? MinWideWidth : MinCompactWidth, availableWidth - ItemRightMargin);
            if (isNarrative)
                return Math.Min(WideWidth, singleColumnWidth);

            var twoColumnWidth = (availableWidth - ItemRightMargin * 2) / 2;
            if (twoColumnWidth >= MinCompactWidth)
                return Math.Min(CompactWidth, twoColumnWidth);

            return Math.Min(CompactWidth, singleColumnWidth);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
