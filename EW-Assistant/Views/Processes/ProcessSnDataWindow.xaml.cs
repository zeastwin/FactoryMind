using EW_Assistant.Services;
using EW_Assistant.Services.Processes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessSnDataWindow : Window, INotifyPropertyChanged
    {
        private readonly ProcessDataSourceConfig _config;
        private readonly IReadOnlyList<DateTime> _queryDates;
        private readonly string _variantCode;
        private readonly ProcessBarcodeDataService _dataService = new ProcessBarcodeDataService();
        private readonly List<ProcessBarcodeListItem> _allBarcodeItems = new List<ProcessBarcodeListItem>();
        private PressureCurveFeature _currentPressureCurve;
        private PressureCurveViewRange _pressureCurveAutoRange;
        private PressureCurveViewRange _pressureCurveViewRange;
        private PressureCurvePoint _hoveredPressurePoint;
        private Rect _pressureCurvePlot = Rect.Empty;

        public ObservableCollection<ProcessBarcodeListItem> BarcodeItems { get; } =
            new ObservableCollection<ProcessBarcodeListItem>();

        public ObservableCollection<ProcessDataValue> DataValues { get; } =
            new ObservableCollection<ProcessDataValue>();

        public string SnFilterText
        {
            get => _snFilterText;
            set
            {
                if (_snFilterText == value)
                    return;

                _snFilterText = value ?? string.Empty;
                OnPropertyChanged(nameof(SnFilterText));
            }
        }
        private string _snFilterText = string.Empty;

        public string BarcodeCountText
        {
            get => _barcodeCountText;
            private set
            {
                if (_barcodeCountText == value)
                    return;

                _barcodeCountText = value ?? string.Empty;
                OnPropertyChanged(nameof(BarcodeCountText));
            }
        }
        private string _barcodeCountText = "0 条";

        public string DetailTitle
        {
            get => _detailTitle;
            private set
            {
                if (_detailTitle == value)
                    return;

                _detailTitle = value ?? string.Empty;
                OnPropertyChanged(nameof(DetailTitle));
            }
        }
        private string _detailTitle = "请选择 SN";

        public string DetailStatusText
        {
            get => _detailStatusText;
            private set
            {
                if (_detailStatusText == value)
                    return;

                _detailStatusText = value ?? string.Empty;
                OnPropertyChanged(nameof(DetailStatusText));
            }
        }
        private string _detailStatusText = "从左侧选择 SN 后显示详细工艺数据。";

        public string DetailSummaryText
        {
            get => _detailSummaryText;
            private set
            {
                if (_detailSummaryText == value)
                    return;

                _detailSummaryText = value ?? string.Empty;
                OnPropertyChanged(nameof(DetailSummaryText));
            }
        }
        private string _detailSummaryText = string.Empty;

        public bool HasPressureCurve => _currentPressureCurve?.Points != null && _currentPressureCurve.Points.Count > 1;

        public string PressureCurveFileName
        {
            get => _pressureCurveFileName;
            private set
            {
                if (_pressureCurveFileName == value)
                    return;

                _pressureCurveFileName = value ?? string.Empty;
                OnPropertyChanged(nameof(PressureCurveFileName));
            }
        }
        private string _pressureCurveFileName = string.Empty;

        public string PressureCurveStatusText
        {
            get => _pressureCurveStatusText;
            private set
            {
                if (_pressureCurveStatusText == value)
                    return;

                _pressureCurveStatusText = value ?? string.Empty;
                OnPropertyChanged(nameof(PressureCurveStatusText));
            }
        }
        private string _pressureCurveStatusText = "选择 SN 后绘制压力曲线。";

        public string PressureJumpAnnotationText
        {
            get => _pressureJumpAnnotationText;
            private set
            {
                if (_pressureJumpAnnotationText == value)
                    return;

                _pressureJumpAnnotationText = value ?? string.Empty;
                OnPropertyChanged(nameof(PressureJumpAnnotationText));
                OnPropertyChanged(nameof(HasPressureJumpAnnotation));
            }
        }
        private string _pressureJumpAnnotationText = string.Empty;

        public bool HasPressureJumpAnnotation => !string.IsNullOrWhiteSpace(PressureJumpAnnotationText);

        public ProcessBarcodeListItem SelectedBarcodeItem
        {
            get => _selectedBarcodeItem;
            set
            {
                if (_selectedBarcodeItem == value)
                    return;

                _selectedBarcodeItem = value;
                OnPropertyChanged(nameof(SelectedBarcodeItem));
                LoadSelectedBarcode();
            }
        }
        private ProcessBarcodeListItem _selectedBarcodeItem;

        public ProcessSnDataWindow(
            ProcessDataSourceConfig config,
            IEnumerable<DateTime> queryDates,
            string variantCode = null)
        {
            _config = config?.Clone();
            _variantCode = (variantCode ?? string.Empty).Trim();
            _queryDates = (queryDates ?? Enumerable.Empty<DateTime>())
                .Select(x => x.Date)
                .Distinct()
                .OrderByDescending(x => x)
                .ToList();

            InitializeComponent();
            DataContext = this;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            LoadBarcodeList();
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

        private void FilterTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            ApplyFilter();
        }

        private void LoadBarcodeList()
        {
            _allBarcodeItems.Clear();
            BarcodeItems.Clear();
            DataValues.Clear();
            ClearPressureCurvePreview();
            SelectedBarcodeItem = null;
            DetailTitle = "请选择 SN";
            DetailStatusText = "正在加载 SN 列表...";
            DetailSummaryText = string.Empty;

            var items = _dataService.ListBarcodes(_config, _queryDates, _variantCode);
            _allBarcodeItems.AddRange(items);
            ApplyFilter();

            DetailStatusText = items.Count == 0
                ? "当前日期范围没有读取到 SN 数据。"
                : "从左侧选择 SN 后显示详细工艺数据。";
        }

        private void ApplyFilter()
        {
            var keyword = (SnFilterText ?? string.Empty).Trim();
            BarcodeItems.Clear();
            foreach (var item in _allBarcodeItems.Where(x => MatchesFilter(x, keyword)))
                BarcodeItems.Add(item);

            BarcodeCountText = BarcodeItems.Count + " / " + _allBarcodeItems.Count + " 条";
        }

        private static bool MatchesFilter(ProcessBarcodeListItem item, string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return true;

            return (item?.Barcode ?? string.Empty).IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0
                || (item?.VariantName ?? string.Empty).IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0
                || (item?.VariantCode ?? string.Empty).IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void LoadSelectedBarcode()
        {
            DataValues.Clear();
            ClearPressureCurvePreview();

            if (SelectedBarcodeItem == null)
                return;

            DetailTitle = string.IsNullOrWhiteSpace(SelectedBarcodeItem.VariantName)
                ? "SN " + SelectedBarcodeItem.Barcode
                : SelectedBarcodeItem.VariantName + " / SN " + SelectedBarcodeItem.Barcode;
            DetailStatusText = "正在读取详细数据...";
            DetailSummaryText = string.Empty;

            var queryKey = string.IsNullOrWhiteSpace(SelectedBarcodeItem.QueryKey)
                ? SelectedBarcodeItem.Barcode
                : SelectedBarcodeItem.QueryKey;
            var result = _dataService.QueryByBarcode(_config, queryKey, _queryDates, SelectedBarcodeItem.VariantCode);
            foreach (var item in result.Values)
                DataValues.Add(item);

            ApplyPressureCurvePreview(result);

            DetailStatusText = result.StatusText;
            DetailSummaryText = result.Summary;
        }

        private void ApplyPressureCurvePreview(ProcessBarcodeQueryResult result)
        {
            _currentPressureCurve = result?.PressureCurve;
            ResetPressureCurveInteractionState();
            OnPropertyChanged(nameof(HasPressureCurve));

            PressureJumpAnnotationText = FormatJumpAnnotation(_currentPressureCurve);
            PressureCurveFileName = string.IsNullOrWhiteSpace(_currentPressureCurve?.FilePath)
                ? string.Empty
                : System.IO.Path.GetFileName(_currentPressureCurve.FilePath);
            PressureCurveStatusText = HasPressureCurve ? string.Empty : "未找到该 SN 的压力曲线点位。";
            RenderPressureCurveChart();
        }

        private void ClearPressureCurvePreview()
        {
            _currentPressureCurve = null;
            ResetPressureCurveInteractionState();
            OnPropertyChanged(nameof(HasPressureCurve));
            PressureCurveFileName = string.Empty;
            PressureCurveStatusText = "选择 SN 后绘制压力曲线。";
            PressureJumpAnnotationText = string.Empty;
            PressureCurveCanvas?.Children.Clear();
        }

        private void ResetPressureCurveInteractionState()
        {
            _pressureCurveAutoRange = null;
            _pressureCurveViewRange = null;
            _hoveredPressurePoint = null;
            _pressureCurvePlot = Rect.Empty;
        }

        private static string FormatJumpAnnotation(PressureCurveFeature feature)
        {
            if (feature == null)
                return string.Empty;

            if (feature.IsMissingEffectiveJump)
                return "未出现有效跳变";

            if (!feature.HasJump)
                return string.Empty;

            if (feature.IsAbnormalJump)
                return $"异常跳变 {FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}，平台Δ={FormatNumber(feature.JumpDelta)}";

            return $"{FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}，Δ={FormatNumber(feature.JumpDelta)}";
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private void PressureCurveCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            RenderPressureCurveChart();
        }

        private void PressureCurveCanvas_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_pressureCurveViewRange == null || _pressureCurveAutoRange == null || _pressureCurvePlot.IsEmpty)
                return;

            var canvas = sender as Canvas;
            if (canvas == null)
                return;

            var mouse = e.GetPosition(canvas);
            if (!_pressureCurvePlot.Contains(mouse))
                return;

            var axisFocus = UnmapX(mouse.X, _pressureCurvePlot, _pressureCurveViewRange.AxisMin, _pressureCurveViewRange.AxisMax);
            var pressureFocus = UnmapY(mouse.Y, _pressureCurvePlot, _pressureCurveViewRange.PressureMin, _pressureCurveViewRange.PressureMax);
            var scale = e.Delta > 0 ? 0.8 : 1.25;
            _pressureCurveViewRange = ZoomPressureCurveRange(_pressureCurveViewRange, _pressureCurveAutoRange, axisFocus, pressureFocus, scale);
            UpdatePressureCurveHover(mouse, false);
            RenderPressureCurveChart();
            e.Handled = true;
        }

        private void PressureCurveCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            var canvas = sender as Canvas;
            if (canvas == null)
                return;

            UpdatePressureCurveHover(e.GetPosition(canvas));
        }

        private void PressureCurveCanvas_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_hoveredPressurePoint == null)
                return;

            _hoveredPressurePoint = null;
            RenderPressureCurveChart();
        }

        private void PressureCurveCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount < 2 || _pressureCurveAutoRange == null)
                return;

            _pressureCurveViewRange = _pressureCurveAutoRange.Clone();
            _hoveredPressurePoint = null;
            RenderPressureCurveChart();
            e.Handled = true;
        }

        private void RenderPressureCurveChart()
        {
            var canvas = PressureCurveCanvas;
            if (canvas == null)
                return;

            canvas.Children.Clear();
            _pressureCurvePlot = Rect.Empty;
            var feature = _currentPressureCurve;
            var points = feature?.Points?
                .Where(x => IsFinite(x.Axis) && IsFinite(x.Pressure))
                .ToList();
            if (points == null || points.Count < 2)
                return;

            var width = canvas.ActualWidth;
            var height = canvas.ActualHeight;
            if (width < 180 || height < 160)
                return;

            var maxPressurePoint = points.OrderByDescending(x => x.Pressure).First();
            _pressureCurveAutoRange = CreatePressureCurveAutoRange(feature, points, maxPressurePoint);
            _pressureCurveViewRange = NormalizePressureCurveViewRange(_pressureCurveViewRange, _pressureCurveAutoRange);
            var view = _pressureCurveViewRange;
            if (view == null)
                return;

            var axisStep = SelectAxisStep(view.AxisMax - view.AxisMin);
            var pressureStep = SelectPressureStep(view.PressureMax - view.PressureMin, feature.MaxPressure);

            var plot = new Rect(58, 28, Math.Max(20, width - 86), Math.Max(20, height - 72));
            _pressureCurvePlot = plot;
            DrawGrid(canvas, plot, view.AxisMin, view.AxisMax, axisStep, view.PressureMin, view.PressureMax, pressureStep);
            DrawCurve(canvas, points, plot, view.AxisMin, view.AxisMax, view.PressureMin, view.PressureMax);
            if (IsPointVisible(maxPressurePoint, view))
                DrawMaxAnnotation(canvas, maxPressurePoint, plot, view.AxisMin, view.AxisMax, view.PressureMin, view.PressureMax);

            DrawJumpAnnotation(canvas, feature, plot, view.AxisMin, view.AxisMax, view.PressureMin, view.PressureMax);
            DrawPressureCurveHover(canvas, _hoveredPressurePoint, plot, view);
        }

        private void UpdatePressureCurveHover(Point mouse, bool renderWhenChanged = true)
        {
            var feature = _currentPressureCurve;
            if (feature?.Points == null
                || _pressureCurveViewRange == null
                || _pressureCurvePlot.IsEmpty
                || !_pressureCurvePlot.Contains(mouse))
            {
                SetHoveredPressurePoint(null, renderWhenChanged);
                return;
            }

            var bestPoint = FindNearestPressureCurvePoint(feature.Points, mouse, _pressureCurvePlot, _pressureCurveViewRange);
            SetHoveredPressurePoint(bestPoint, renderWhenChanged);
        }

        private void SetHoveredPressurePoint(PressureCurvePoint point, bool renderWhenChanged)
        {
            if (IsSamePressurePoint(_hoveredPressurePoint, point))
                return;

            _hoveredPressurePoint = point;
            if (renderWhenChanged)
                RenderPressureCurveChart();
        }

        private static PressureCurvePoint FindNearestPressureCurvePoint(
            IReadOnlyList<PressureCurvePoint> points,
            Point mouse,
            Rect plot,
            PressureCurveViewRange view)
        {
            const double MaxHoverDistance = 18.0;
            var bestDistanceSquared = MaxHoverDistance * MaxHoverDistance;
            PressureCurvePoint bestPoint = null;

            foreach (var point in points ?? Array.Empty<PressureCurvePoint>())
            {
                if (!IsFinite(point.Axis) || !IsFinite(point.Pressure) || !IsPointVisible(point, view))
                    continue;

                var mapped = MapPoint(point.Axis, point.Pressure, plot, view.AxisMin, view.AxisMax, view.PressureMin, view.PressureMax);
                var dx = mapped.X - mouse.X;
                var dy = mapped.Y - mouse.Y;
                var distanceSquared = dx * dx + dy * dy;
                if (distanceSquared > bestDistanceSquared)
                    continue;

                bestDistanceSquared = distanceSquared;
                bestPoint = point;
            }

            return bestPoint;
        }

        private static bool IsSamePressurePoint(PressureCurvePoint left, PressureCurvePoint right)
        {
            if (ReferenceEquals(left, right))
                return true;

            if (left == null || right == null)
                return false;

            return Math.Abs(left.Axis - right.Axis) < 0.000001
                && Math.Abs(left.Pressure - right.Pressure) < 0.000001;
        }

        private static PressureCurveViewRange CreatePressureCurveAutoRange(
            PressureCurveFeature feature,
            IReadOnlyList<PressureCurvePoint> points,
            PressureCurvePoint maxPressurePoint)
        {
            var axisMin = Math.Min(0, points.Min(x => x.Axis));
            var axisMaxValue = points.Max(x => x.Axis);
            var axisStep = SelectAxisStep(axisMaxValue - axisMin);
            var axisMax = Math.Max(4.0, NiceCeiling(axisMaxValue, axisStep));
            axisMin = NiceFloor(axisMin, axisStep);
            if (axisMax <= axisMin)
                axisMax = axisMin + axisStep;

            var pressureStep = SelectPressureStep(feature.MaxPressure - points.Min(x => x.Pressure), feature.MaxPressure);
            var pressureMin = Math.Min(0, NiceFloor(points.Min(x => x.Pressure), pressureStep));
            var pressureMax = NiceCeiling(Math.Max(feature.MaxPressure, maxPressurePoint.Pressure) + pressureStep, pressureStep);
            if (pressureMax <= pressureMin)
                pressureMax = pressureMin + pressureStep;

            return new PressureCurveViewRange
            {
                AxisMin = axisMin,
                AxisMax = axisMax,
                PressureMin = pressureMin,
                PressureMax = pressureMax
            };
        }

        private static PressureCurveViewRange NormalizePressureCurveViewRange(
            PressureCurveViewRange view,
            PressureCurveViewRange autoRange)
        {
            if (autoRange == null || !autoRange.IsValid)
                return null;

            if (view == null || !view.IsValid)
                return autoRange.Clone();

            var axis = ClampRangeToBounds(
                view.AxisMin,
                view.AxisMax,
                autoRange.AxisMin,
                autoRange.AxisMax,
                GetMinimumAxisRange(autoRange));
            var pressure = ClampRangeToBounds(
                view.PressureMin,
                view.PressureMax,
                autoRange.PressureMin,
                autoRange.PressureMax,
                GetMinimumPressureRange(autoRange));
            return new PressureCurveViewRange
            {
                AxisMin = axis.Item1,
                AxisMax = axis.Item2,
                PressureMin = pressure.Item1,
                PressureMax = pressure.Item2
            };
        }

        private static PressureCurveViewRange ZoomPressureCurveRange(
            PressureCurveViewRange view,
            PressureCurveViewRange autoRange,
            double axisFocus,
            double pressureFocus,
            double scale)
        {
            if (view == null || autoRange == null)
                return view;

            var axis = ZoomRange(
                view.AxisMin,
                view.AxisMax,
                autoRange.AxisMin,
                autoRange.AxisMax,
                axisFocus,
                scale,
                GetMinimumAxisRange(autoRange));
            var pressure = ZoomRange(
                view.PressureMin,
                view.PressureMax,
                autoRange.PressureMin,
                autoRange.PressureMax,
                pressureFocus,
                scale,
                GetMinimumPressureRange(autoRange));
            return new PressureCurveViewRange
            {
                AxisMin = axis.Item1,
                AxisMax = axis.Item2,
                PressureMin = pressure.Item1,
                PressureMax = pressure.Item2
            };
        }

        private static Tuple<double, double> ZoomRange(
            double currentMin,
            double currentMax,
            double autoMin,
            double autoMax,
            double focus,
            double scale,
            double minRange)
        {
            var autoRange = Math.Max(autoMax - autoMin, minRange);
            var currentRange = Math.Max(currentMax - currentMin, minRange);
            var nextRange = Clamp(currentRange * scale, minRange, autoRange);
            var ratio = currentRange <= 0 ? 0.5 : (focus - currentMin) / currentRange;
            ratio = Clamp(ratio, 0, 1);

            var nextMin = focus - nextRange * ratio;
            var nextMax = nextMin + nextRange;
            return ClampRangeToBounds(nextMin, nextMax, autoMin, autoMax, minRange);
        }

        private static Tuple<double, double> ClampRangeToBounds(
            double rangeMin,
            double rangeMax,
            double boundMin,
            double boundMax,
            double minRange)
        {
            var boundRange = Math.Max(boundMax - boundMin, minRange);
            var range = Clamp(rangeMax - rangeMin, minRange, boundRange);
            var nextMin = rangeMin;
            var nextMax = nextMin + range;

            if (nextMin < boundMin)
            {
                nextMin = boundMin;
                nextMax = nextMin + range;
            }

            if (nextMax > boundMax)
            {
                nextMax = boundMax;
                nextMin = nextMax - range;
            }

            if (nextMin < boundMin)
                nextMin = boundMin;

            return Tuple.Create(nextMin, nextMin + range);
        }

        private static double GetMinimumAxisRange(PressureCurveViewRange autoRange)
        {
            return Math.Max((autoRange.AxisMax - autoRange.AxisMin) / 120.0, 0.02);
        }

        private static double GetMinimumPressureRange(PressureCurveViewRange autoRange)
        {
            return Math.Max((autoRange.PressureMax - autoRange.PressureMin) / 120.0, 0.05);
        }

        private static void DrawGrid(
            Canvas canvas,
            Rect plot,
            double axisMin,
            double axisMax,
            double axisStep,
            double pressureMin,
            double pressureMax,
            double pressureStep)
        {
            var gridBrush = BrushFromRgb(203, 213, 225);
            var axisBrush = BrushFromRgb(71, 85, 105);
            var textBrush = BrushFromRgb(71, 85, 105);

            for (var pressure = pressureMin; pressure <= pressureMax + pressureStep * 0.5; pressure += pressureStep)
            {
                var y = MapY(pressure, plot, pressureMin, pressureMax);
                AddLine(canvas, plot.Left, y, plot.Right, y, gridBrush, 0.8, new DoubleCollection { 1, 3 });
                AddAxisText(canvas, FormatAxisNumber(pressure), plot.Left - 50, y - 8, 42, TextAlignment.Right, textBrush);
            }

            for (var axis = axisMin; axis <= axisMax + axisStep * 0.5; axis += axisStep)
            {
                var x = MapX(axis, plot, axisMin, axisMax);
                AddLine(canvas, x, plot.Top, x, plot.Bottom, gridBrush, 0.8, new DoubleCollection { 1, 3 });
                AddCenteredText(canvas, FormatAxisNumber(axis), x, plot.Bottom + 8, textBrush);
            }

            AddLine(canvas, plot.Left, plot.Bottom, plot.Right, plot.Bottom, axisBrush, 1.2, null);
            AddLine(canvas, plot.Left, plot.Top, plot.Left, plot.Bottom, axisBrush, 1.2, null);

            AddCenteredText(canvas, "位移/mm", plot.Right - 26, plot.Bottom + 28, textBrush);
            var pressureTitle = CreateTextBlock("压力/N", textBrush, 12, FontWeights.SemiBold);
            pressureTitle.RenderTransform = new RotateTransform(-90);
            canvas.Children.Add(pressureTitle);
            Canvas.SetLeft(pressureTitle, 14);
            Canvas.SetTop(pressureTitle, plot.Top + plot.Height / 2 + 24);
        }

        private static void DrawCurve(
            Canvas canvas,
            IReadOnlyList<PressureCurvePoint> points,
            Rect plot,
            double axisMin,
            double axisMax,
            double pressureMin,
            double pressureMax)
        {
            var line = new Polyline
            {
                Stroke = BrushFromRgb(37, 99, 235),
                StrokeThickness = 2,
                StrokeLineJoin = PenLineJoin.Round,
                Points = new PointCollection(points.Select(x => MapPoint(x.Axis, x.Pressure, plot, axisMin, axisMax, pressureMin, pressureMax)))
            };
            canvas.Children.Add(line);
        }

        private static void DrawMaxAnnotation(
            Canvas canvas,
            PressureCurvePoint point,
            Rect plot,
            double axisMin,
            double axisMax,
            double pressureMin,
            double pressureMax)
        {
            var marker = MapPoint(point.Axis, point.Pressure, plot, axisMin, axisMax, pressureMin, pressureMax);
            var color = BrushFromRgb(220, 38, 38);
            AddGuideLines(canvas, marker, plot, color);
            AddMarker(canvas, marker, 8, color, Brushes.White);
            AddTag(
                canvas,
                $"最大 {FormatNumber(point.Pressure)} N @ {FormatNumber(point.Axis)}",
                marker.X + 10,
                marker.Y - 34,
                plot,
                BrushFromRgb(254, 242, 242),
                BrushFromRgb(127, 29, 29),
                BrushFromRgb(248, 113, 113));
        }

        private static void DrawJumpAnnotation(
            Canvas canvas,
            PressureCurveFeature feature,
            Rect plot,
            double axisMin,
            double axisMax,
            double pressureMin,
            double pressureMax)
        {
            if (feature == null || !feature.HasJump)
                return;

            if (!IsValueVisible(feature.JumpPeakAxis, feature.JumpPeakPressure, axisMin, axisMax, pressureMin, pressureMax)
                || !IsValueVisible(feature.JumpAxis, feature.JumpPressure, axisMin, axisMax, pressureMin, pressureMax))
            {
                return;
            }

            var peak = MapPoint(feature.JumpPeakAxis, feature.JumpPeakPressure, plot, axisMin, axisMax, pressureMin, pressureMax);
            var valley = MapPoint(feature.JumpAxis, feature.JumpPressure, plot, axisMin, axisMax, pressureMin, pressureMax);
            var peakBrush = feature.IsAbnormalJump ? BrushFromRgb(234, 88, 12) : BrushFromRgb(245, 158, 11);
            var valleyBrush = feature.IsAbnormalJump ? BrushFromRgb(194, 65, 12) : BrushFromRgb(220, 38, 38);

            AddLine(canvas, peak.X, peak.Y, valley.X, valley.Y, valleyBrush, 2.2, new DoubleCollection { 4, 2 });
            AddGuideLines(canvas, peak, plot, peakBrush);
            AddGuideLines(canvas, valley, plot, valleyBrush);
            AddMarker(canvas, peak, 7, peakBrush, Brushes.White);
            AddMarker(canvas, valley, 7, valleyBrush, Brushes.White);

            if (feature.IsAbnormalJump)
            {
                AddTag(
                    canvas,
                    $"平台起点 {FormatNumber(feature.JumpPeakPressure)} N @ {FormatNumber(feature.JumpPeakAxis)}",
                    peak.X - 112,
                    peak.Y - 36,
                    plot,
                    BrushFromRgb(255, 247, 237),
                    BrushFromRgb(124, 45, 18),
                    BrushFromRgb(251, 146, 60));
                AddTag(
                    canvas,
                    $"平台终点 {FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}",
                    valley.X + 10,
                    valley.Y + 8,
                    plot,
                    BrushFromRgb(255, 247, 237),
                    BrushFromRgb(124, 45, 18),
                    BrushFromRgb(251, 146, 60));
                AddTag(
                    canvas,
                    $"异常跳变 平台Δ={FormatNumber(feature.JumpDelta)}",
                    (peak.X + valley.X) / 2 + 10,
                    (peak.Y + valley.Y) / 2 - 16,
                    plot,
                    BrushFromRgb(154, 52, 18),
                    Brushes.White,
                    BrushFromRgb(234, 88, 12));
                return;
            }

            AddTag(
                canvas,
                $"峰值 {FormatNumber(feature.JumpPeakPressure)} N @ {FormatNumber(feature.JumpPeakAxis)}",
                peak.X - 106,
                peak.Y - 36,
                plot,
                BrushFromRgb(255, 251, 235),
                BrushFromRgb(120, 53, 15),
                BrushFromRgb(251, 191, 36));
            AddTag(
                canvas,
                $"谷值 {FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}",
                valley.X + 10,
                valley.Y + 8,
                plot,
                BrushFromRgb(254, 242, 242),
                BrushFromRgb(127, 29, 29),
                BrushFromRgb(248, 113, 113));
            AddTag(
                canvas,
                $"Δ={FormatNumber(feature.JumpDelta)}",
                (peak.X + valley.X) / 2 + 10,
                (peak.Y + valley.Y) / 2 - 16,
                plot,
                BrushFromRgb(127, 29, 29),
                Brushes.White,
                BrushFromRgb(220, 38, 38));
        }

        private static void DrawPressureCurveHover(
            Canvas canvas,
            PressureCurvePoint point,
            Rect plot,
            PressureCurveViewRange view)
        {
            if (point == null || view == null || !IsPointVisible(point, view))
                return;

            var marker = MapPoint(point.Axis, point.Pressure, plot, view.AxisMin, view.AxisMax, view.PressureMin, view.PressureMax);
            var color = BrushFromRgb(14, 165, 233);
            AddGuideLines(canvas, marker, plot, color);
            AddMarker(canvas, marker, 9, color, Brushes.White);
            AddTag(
                canvas,
                $"位移 {FormatNumber(point.Axis)} mm\n压力 {FormatNumber(point.Pressure)} N",
                marker.X + 12,
                marker.Y - 48,
                plot,
                BrushFromRgb(240, 249, 255),
                BrushFromRgb(12, 74, 110),
                color);
        }

        private static void AddGuideLines(Canvas canvas, Point point, Rect plot, Brush brush)
        {
            AddLine(canvas, point.X, point.Y, point.X, plot.Bottom, brush, 0.8, new DoubleCollection { 3, 3 });
            AddLine(canvas, plot.Left, point.Y, point.X, point.Y, brush, 0.8, new DoubleCollection { 3, 3 });
        }

        private static void AddMarker(Canvas canvas, Point point, double size, Brush fill, Brush stroke)
        {
            var ellipse = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = fill,
                Stroke = stroke,
                StrokeThickness = 1.2
            };
            canvas.Children.Add(ellipse);
            Canvas.SetLeft(ellipse, point.X - size / 2);
            Canvas.SetTop(ellipse, point.Y - size / 2);
        }

        private static void AddTag(
            Canvas canvas,
            string text,
            double x,
            double y,
            Rect bounds,
            Brush background,
            Brush foreground,
            Brush borderBrush)
        {
            var tag = new Border
            {
                Background = background,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                MaxWidth = Math.Max(120, bounds.Width - 8),
                Padding = new Thickness(6, 3, 6, 3),
                Child = CreateTextBlock(text, foreground, 11, FontWeights.SemiBold)
            };
            tag.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var left = Clamp(x, bounds.Left + 4, bounds.Right - tag.DesiredSize.Width - 4);
            var top = Clamp(y, bounds.Top + 4, bounds.Bottom - tag.DesiredSize.Height - 4);
            canvas.Children.Add(tag);
            Canvas.SetLeft(tag, left);
            Canvas.SetTop(tag, top);
        }

        private static void AddLine(
            Canvas canvas,
            double x1,
            double y1,
            double x2,
            double y2,
            Brush stroke,
            double thickness,
            DoubleCollection dash)
        {
            var line = new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeDashArray = dash
            };
            canvas.Children.Add(line);
        }

        private static void AddAxisText(
            Canvas canvas,
            string text,
            double left,
            double top,
            double width,
            TextAlignment alignment,
            Brush foreground)
        {
            var block = CreateTextBlock(text, foreground, 11, FontWeights.Normal);
            block.Width = width;
            block.TextAlignment = alignment;
            canvas.Children.Add(block);
            Canvas.SetLeft(block, left);
            Canvas.SetTop(block, top);
        }

        private static void AddCenteredText(Canvas canvas, string text, double centerX, double top, Brush foreground)
        {
            var block = CreateTextBlock(text, foreground, 11, FontWeights.Normal);
            block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            canvas.Children.Add(block);
            Canvas.SetLeft(block, centerX - block.DesiredSize.Width / 2);
            Canvas.SetTop(block, top);
        }

        private static TextBlock CreateTextBlock(string text, Brush foreground, double fontSize, FontWeight fontWeight)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = foreground,
                FontSize = fontSize,
                FontWeight = fontWeight,
                FontFamily = new FontFamily(UiFontService.AppFontFamily),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
        }

        private static Point MapPoint(
            double axis,
            double pressure,
            Rect plot,
            double axisMin,
            double axisMax,
            double pressureMin,
            double pressureMax)
        {
            return new Point(
                MapX(axis, plot, axisMin, axisMax),
                MapY(pressure, plot, pressureMin, pressureMax));
        }

        private static bool IsPointVisible(PressureCurvePoint point, PressureCurveViewRange view)
        {
            return point != null
                && view != null
                && IsValueVisible(point.Axis, point.Pressure, view.AxisMin, view.AxisMax, view.PressureMin, view.PressureMax);
        }

        private static bool IsValueVisible(
            double axis,
            double pressure,
            double axisMin,
            double axisMax,
            double pressureMin,
            double pressureMax)
        {
            return axis >= axisMin
                && axis <= axisMax
                && pressure >= pressureMin
                && pressure <= pressureMax;
        }

        private static double MapX(double axis, Rect plot, double axisMin, double axisMax)
        {
            return plot.Left + (axis - axisMin) / (axisMax - axisMin) * plot.Width;
        }

        private static double MapY(double pressure, Rect plot, double pressureMin, double pressureMax)
        {
            return plot.Bottom - (pressure - pressureMin) / (pressureMax - pressureMin) * plot.Height;
        }

        private static double UnmapX(double x, Rect plot, double axisMin, double axisMax)
        {
            return axisMin + (x - plot.Left) / plot.Width * (axisMax - axisMin);
        }

        private static double UnmapY(double y, Rect plot, double pressureMin, double pressureMax)
        {
            return pressureMin + (plot.Bottom - y) / plot.Height * (pressureMax - pressureMin);
        }

        private static double SelectAxisStep(double range)
        {
            if (range <= 0.2)
                return 0.02;

            if (range <= 0.6)
                return 0.05;

            if (range <= 1.2)
                return 0.1;

            if (range <= 2.4)
                return 0.2;

            if (range <= 4.8)
                return 0.4;

            if (range <= 8)
                return 0.8;

            if (range <= 12)
                return 1.0;

            return 2.0;
        }

        private static double SelectPressureStep(double range, double maxPressure)
        {
            if (range <= 0.6)
                return 0.05;

            if (range <= 1.5)
                return 0.1;

            if (range <= 3)
                return 0.3;

            if (range <= 8)
                return 1.0;

            if (range <= 24)
                return 3.0;

            return maxPressure > 60 ? 10.0 : 5.0;
        }

        private static double NiceCeiling(double value, double step)
        {
            return Math.Ceiling(value / step) * step;
        }

        private static double NiceFloor(double value, double step)
        {
            return Math.Floor(value / step) * step;
        }

        private static string FormatAxisNumber(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 0.0001
                ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
                : value.ToString("0.#", CultureInfo.InvariantCulture);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static double Clamp(double value, double min, double max)
        {
            if (max < min)
                return min;

            if (value < min)
                return min;

            return value > max ? max : value;
        }

        private static SolidColorBrush BrushFromRgb(byte r, byte g, byte b)
        {
            return new SolidColorBrush(Color.FromRgb(r, g, b));
        }

        private sealed class PressureCurveViewRange
        {
            public double AxisMin { get; set; }

            public double AxisMax { get; set; }

            public double PressureMin { get; set; }

            public double PressureMax { get; set; }

            public bool IsValid =>
                IsFinite(AxisMin)
                && IsFinite(AxisMax)
                && IsFinite(PressureMin)
                && IsFinite(PressureMax)
                && AxisMax > AxisMin
                && PressureMax > PressureMin;

            public PressureCurveViewRange Clone()
            {
                return new PressureCurveViewRange
                {
                    AxisMin = AxisMin,
                    AxisMax = AxisMax,
                    PressureMin = PressureMin,
                    PressureMax = PressureMax
                };
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
