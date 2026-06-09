using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using EW_Assistant.Services.Reports;

namespace EW_Assistant.Views.Reports
{
    public partial class ReportChartDrilldownWindow : Window
    {
        public ReportChartDrilldownWindow(string reportTitle, ReportChartDataPoint dataPoint)
            : this(reportTitle, dataPoint, (Rect?)null)
        {
        }

        public ReportChartDrilldownWindow(string reportTitle, ReportChartDataPoint dataPoint, Point? originScreenPoint)
            : this(reportTitle, dataPoint, originScreenPoint.HasValue
                ? new Rect(originScreenPoint.Value, new Size(1, 1))
                : (Rect?)null)
        {
        }

        public ReportChartDrilldownWindow(string reportTitle, ReportChartDataPoint dataPoint, Rect? originScreenBounds)
        {
            _originScreenBounds = NormalizeOriginBounds(originScreenBounds);
            InitializeComponent();
            ViewModel = new ReportChartDrilldownViewModel(reportTitle, dataPoint);
            DataContext = ViewModel;
            Title = string.IsNullOrWhiteSpace(ViewModel.WindowTitle) ? "图表详情" : ViewModel.WindowTitle;
        }

        public ReportChartDrilldownViewModel ViewModel { get; }
        private readonly Rect? _originScreenBounds;
        private System.Windows.Media.Effects.Effect _dialogShellEffect;
        private bool _closeAnimationStarted;
        private bool _allowClose;

        private void ReportChartDrilldownWindow_Loaded(object sender, RoutedEventArgs e)
        {
            var workArea = SystemParameters.WorkArea;
            MaxWidth = Math.Max(MinWidth, workArea.Width * 0.96);
            MaxHeight = Math.Max(MinHeight, workArea.Height * 0.94);

            Width = Math.Min(Width, MaxWidth);
            Height = Math.Min(Height, MaxHeight);

            Left = workArea.Left + Math.Max(0, (workArea.Width - Width) / 2);
            Top = workArea.Top + Math.Max(0, (workArea.Height - Height) / 2);
            StartDialogEntranceAnimation();
        }

        private void CloseWindowButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_allowClose)
            {
                base.OnClosing(e);
                return;
            }

            if (_closeAnimationStarted)
            {
                e.Cancel = true;
                return;
            }

            e.Cancel = true;
            StartDialogExitAnimation();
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

        private void StartDialogEntranceAnimation()
        {
            var duration = TimeSpan.FromMilliseconds(180);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ResolveOriginMotion(out var offset, out var startScale);

            if (DialogShell != null)
            {
                PrepareDialogForMotion();
                DialogShell.Opacity = 0.96;
                DialogShell.BeginAnimation(
                    OpacityProperty,
                    new DoubleAnimation(0.96, 1, duration) { EasingFunction = ease });
            }

            DialogScaleTransform?.BeginAnimation(
                ScaleTransform.ScaleXProperty,
                new DoubleAnimation(startScale, 1, duration) { EasingFunction = ease });
            DialogScaleTransform?.BeginAnimation(
                ScaleTransform.ScaleYProperty,
                new DoubleAnimation(startScale, 1, duration) { EasingFunction = ease });
            DialogTranslateTransform?.BeginAnimation(
                TranslateTransform.XProperty,
                new DoubleAnimation(offset.X, 0, duration) { EasingFunction = ease });

            var yAnimation = new DoubleAnimation(offset.Y, 0, duration) { EasingFunction = ease };
            yAnimation.Completed += (_, __) =>
            {
                if (!_closeAnimationStarted)
                    FinishDialogMotion();
            };

            DialogTranslateTransform?.BeginAnimation(
                TranslateTransform.YProperty,
                yAnimation);
        }

        private void StartDialogExitAnimation()
        {
            _closeAnimationStarted = true;

            var duration = TimeSpan.FromMilliseconds(140);
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            ResolveOriginMotion(out var offset, out var targetScale);

            if (DialogShell == null)
            {
                _allowClose = true;
                Close();
                return;
            }

            PrepareDialogForMotion();
            DialogShell.BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(DialogShell.Opacity, 0.96, duration) { EasingFunction = ease });
            DialogScaleTransform?.BeginAnimation(
                ScaleTransform.ScaleXProperty,
                new DoubleAnimation(1, targetScale, duration) { EasingFunction = ease });
            DialogScaleTransform?.BeginAnimation(
                ScaleTransform.ScaleYProperty,
                new DoubleAnimation(1, targetScale, duration) { EasingFunction = ease });
            DialogTranslateTransform?.BeginAnimation(
                TranslateTransform.XProperty,
                new DoubleAnimation(0, offset.X, duration) { EasingFunction = ease });

            var yAnimation = new DoubleAnimation(0, offset.Y, duration) { EasingFunction = ease };
            yAnimation.Completed += (_, __) =>
            {
                if (DialogShell != null)
                    DialogShell.CacheMode = null;

                _allowClose = true;
                Close();
            };
            DialogTranslateTransform?.BeginAnimation(
                TranslateTransform.YProperty,
                yAnimation);
        }

        private void PrepareDialogForMotion()
        {
            if (DialogShell == null)
                return;

            if (_dialogShellEffect == null && DialogShell.Effect != null)
                _dialogShellEffect = DialogShell.Effect;

            DialogShell.Effect = null;
            DialogShell.CacheMode = new BitmapCache();
            RenderOptions.SetBitmapScalingMode(DialogShell, BitmapScalingMode.LowQuality);
        }

        private void FinishDialogMotion()
        {
            if (DialogShell == null)
                return;

            DialogShell.CacheMode = null;
            DialogShell.Effect = _dialogShellEffect;
            RenderOptions.SetBitmapScalingMode(DialogShell, BitmapScalingMode.HighQuality);
        }

        private void ResolveOriginMotion(out Vector offset, out double scale)
        {
            offset = new Vector(0, 10);
            scale = 0.98;
            if (!_originScreenBounds.HasValue || DialogShell == null)
                return;

            var originBounds = _originScreenBounds.Value;
            var originCenter = PointFromScreen(new Point(
                originBounds.Left + originBounds.Width / 2,
                originBounds.Top + originBounds.Height / 2));
            var shellWidth = DialogShell.ActualWidth > 0 ? DialogShell.ActualWidth : Math.Max(0, ActualWidth - 32);
            var shellHeight = DialogShell.ActualHeight > 0 ? DialogShell.ActualHeight : Math.Max(0, ActualHeight - 32);
            if (shellWidth <= 0 || shellHeight <= 0)
                return;

            var shellCenter = DialogShell.TranslatePoint(new Point(shellWidth / 2, shellHeight / 2), this);
            var rawOffset = originCenter - shellCenter;

            var maxX = Math.Max(260, ActualWidth * 0.55);
            var maxY = Math.Max(200, ActualHeight * 0.55);
            offset = new Vector(
                Clamp(rawOffset.X, -maxX, maxX),
                Clamp(rawOffset.Y, -maxY, maxY));

            var widthRatio = originBounds.Width / shellWidth;
            var heightRatio = originBounds.Height / shellHeight;
            scale = Clamp(Math.Sqrt(Math.Max(0.01, widthRatio * heightRatio)), 0.24, 0.74);
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        private static Rect? NormalizeOriginBounds(Rect? bounds)
        {
            if (!bounds.HasValue)
                return null;

            var rect = bounds.Value;
            if (!IsFinite(rect.Left) || !IsFinite(rect.Top) || !IsFinite(rect.Width) || !IsFinite(rect.Height)
                || rect.Width <= 0 || rect.Height <= 0)
                return null;

            return new Rect(rect.Left, rect.Top, Math.Max(1, rect.Width), Math.Max(1, rect.Height));
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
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
                DetailSections = (safePoint.DetailSections ?? new List<ReportChartDetailSection>()).ToList();
                DetailTableView = safePoint.DetailTable != null ? safePoint.DetailTable.DefaultView : null;
            }

            public string WindowTitle { get; }
            public string Subtitle { get; }
            public string Summary { get; }
            public IList<ReportChartMetricItem> Metrics { get; }
            public IList<ReportChartEvidenceViewItem> EvidenceItems { get; }
            public IList<ReportChartDetailSection> DetailSections { get; }
            public DataView DetailTableView { get; }

            public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
            public bool HasMetrics => Metrics != null && Metrics.Count > 0;
            public bool HasEvidenceItems => EvidenceItems != null && EvidenceItems.Count > 0;
            public bool HasDetailSections => DetailSections != null && DetailSections.Count > 0;
            public bool HasDetailTable => DetailTableView != null && DetailTableView.Count > 0;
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
            public PointCollection CurvePointCollection { get; private set; } = new PointCollection();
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
}
