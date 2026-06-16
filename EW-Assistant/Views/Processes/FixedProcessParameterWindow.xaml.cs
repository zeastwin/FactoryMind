using EW_Assistant.Services;
using EW_Assistant.Services.Processes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EW_Assistant.Views.Processes
{
    public partial class FixedProcessParameterWindow : Window, INotifyPropertyChanged
    {
        private readonly FixedProcessParameterDataService _dataService = new FixedProcessParameterDataService();
        private readonly ProcessDataSourceConfigService _configService = new ProcessDataSourceConfigService();
        private readonly ProcessDataSourceConfig _config;
        private bool _isLoadingSheets;
        private FixedChartViewRange _chartAutoRange;
        private FixedChartViewRange _chartViewRange;
        private FixedChartHoverPoint _hoveredChartPoint;
        private Rect _chartPlot = Rect.Empty;

        public ObservableCollection<FixedProcessParameterSheet> Sheets { get; } =
            new ObservableCollection<FixedProcessParameterSheet>();

        public FixedProcessParameterSheet SelectedSheet
        {
            get => _selectedSheet;
            set
            {
                if (_selectedSheet == value)
                    return;

                _selectedSheet = value;
                OnPropertyChanged(nameof(SelectedSheet));
                OnPropertyChanged(nameof(SelectedTableView));
                OnPropertyChanged(nameof(SelectedTitle));
                OnPropertyChanged(nameof(SelectedPathText));
                OnPropertyChanged(nameof(SelectedStatusText));
                OnPropertyChanged(nameof(SelectedIsImage));
                OnPropertyChanged(nameof(SelectedImagePath));
                OnPropertyChanged(nameof(SelectedPreviewTitle));
                OnPropertyChanged(nameof(SelectedChartSummaryText));
                ResetChartInteractionState();
                RenderChart();
            }
        }
        private FixedProcessParameterSheet _selectedSheet;

        public DataView SelectedTableView => SelectedSheet?.Table?.DefaultView;

        public string SelectedTitle => SelectedSheet == null ? "请选择查看项" : SelectedSheet.DisplayName;

        public string SelectedPathText => SelectedSheet == null ? string.Empty : SelectedSheet.FilePath;

        public string SelectedStatusText => SelectedSheet == null ? string.Empty : SelectedSheet.StatusText;

        public bool SelectedIsImage => SelectedSheet?.IsImage == true;

        public string SelectedImagePath => SelectedSheet?.ImagePath ?? string.Empty;

        public string SelectedPreviewTitle => SelectedIsImage ? "压印均匀度图片" : "刚性图表";

        public string SelectedChartSummaryText
        {
            get
            {
                if (SelectedIsImage)
                    return "图片预览";

                var count = SelectedSheet?.ChartSeries?.Count ?? 0;
                return count == 0 ? "无曲线数据" : count + " 条曲线";
            }
        }

        public FixedProcessParameterWindow(ProcessDataSourceConfig config = null)
        {
            _config = config?.Clone();
            InitializeComponent();
            DataContext = this;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            LoadSheets();
        }

        private void ReloadButton_Click(object sender, RoutedEventArgs e)
        {
            LoadSheets();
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

        private void FixedParameterChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            RenderChart();
        }

        private void LoadSheets()
        {
            var previousKey = SelectedSheet == null
                ? string.Empty
                : SelectedSheet.SourceName + "|" + SelectedSheet.SheetName;

            _isLoadingSheets = true;
            try
            {
                Sheets.Clear();
                foreach (var sheet in _dataService.LoadSheets(_config))
                {
                    ApplyPromptSelection(sheet);
                    Sheets.Add(sheet);
                }
            }
            finally
            {
                _isLoadingSheets = false;
            }

            SelectedSheet = Sheets.FirstOrDefault(x =>
                string.Equals(x.SourceName + "|" + x.SheetName, previousKey, StringComparison.OrdinalIgnoreCase))
                ?? Sheets.FirstOrDefault();
        }

        private void PromptIncludeCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (_isLoadingSheets || _config == null)
                return;

            var checkBox = sender as CheckBox;
            var sheet = checkBox?.DataContext as FixedProcessParameterSheet;
            if (sheet == null || !sheet.CanIncludeInPrompt || string.IsNullOrWhiteSpace(sheet.PromptKey))
                return;

            sheet.IsIncludedInPrompt = checkBox.IsChecked == true;
            var excludedKeys = new HashSet<string>(
                _config.FixedParameterPromptExcludedKeys ?? new List<string>(),
                StringComparer.OrdinalIgnoreCase);

            if (sheet.IsIncludedInPrompt)
                excludedKeys.Remove(sheet.PromptKey);
            else
                excludedKeys.Add(sheet.PromptKey);

            _config.FixedParameterPromptExcludedKeys = excludedKeys
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();

            try
            {
                _configService.SaveConfig(_config);
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存固定参数 LLM 选择失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ApplyPromptSelection(FixedProcessParameterSheet sheet)
        {
            if (sheet == null)
                return;

            if (!sheet.CanIncludeInPrompt || string.IsNullOrWhiteSpace(sheet.PromptKey))
            {
                sheet.IsIncludedInPrompt = false;
                return;
            }

            var excludedKeys = _config?.FixedParameterPromptExcludedKeys ?? new List<string>();
            sheet.IsIncludedInPrompt = !excludedKeys.Any(x =>
                string.Equals(x, sheet.PromptKey, StringComparison.OrdinalIgnoreCase));
        }

        private void ResetChartInteractionState()
        {
            _chartAutoRange = null;
            _chartViewRange = null;
            _hoveredChartPoint = null;
            _chartPlot = Rect.Empty;
        }

        private void FixedParameterChartCanvas_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_chartViewRange == null || _chartAutoRange == null || _chartPlot.IsEmpty)
                return;

            var canvas = sender as Canvas;
            if (canvas == null)
                return;

            var mouse = e.GetPosition(canvas);
            if (!_chartPlot.Contains(mouse))
                return;

            var xFocus = UnmapX(mouse.X, _chartPlot, _chartViewRange.XMin, _chartViewRange.XMax);
            var primaryFocus = UnmapY(mouse.Y, _chartPlot, _chartViewRange.PrimaryMin, _chartViewRange.PrimaryMax);
            var secondaryFocus = _chartViewRange.HasSecondary
                ? UnmapY(mouse.Y, _chartPlot, _chartViewRange.SecondaryMin, _chartViewRange.SecondaryMax)
                : primaryFocus;
            var scale = e.Delta > 0 ? 0.8 : 1.25;
            _chartViewRange = ZoomFixedChartRange(_chartViewRange, _chartAutoRange, xFocus, primaryFocus, secondaryFocus, scale);
            UpdateChartHover(mouse, false);
            RenderChart();
            e.Handled = true;
        }

        private void FixedParameterChartCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            var canvas = sender as Canvas;
            if (canvas == null)
                return;

            UpdateChartHover(e.GetPosition(canvas));
        }

        private void FixedParameterChartCanvas_MouseLeave(object sender, MouseEventArgs e)
        {
            if (_hoveredChartPoint == null)
                return;

            _hoveredChartPoint = null;
            RenderChart();
        }

        private void FixedParameterChartCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount < 2 || _chartAutoRange == null)
                return;

            _chartViewRange = _chartAutoRange.Clone();
            _hoveredChartPoint = null;
            RenderChart();
            e.Handled = true;
        }

        private void RenderChart()
        {
            var canvas = FixedParameterChartCanvas;
            if (canvas == null)
                return;

            canvas.Children.Clear();
            _chartPlot = Rect.Empty;
            if (SelectedIsImage)
            {
                _chartAutoRange = null;
                _chartViewRange = null;
                _hoveredChartPoint = null;
                return;
            }

            var series = SelectedSheet?.ChartSeries?
                .Where(x => x?.Points != null && x.Points.Count > 1)
                .Take(2)
                .ToList();
            var width = canvas.ActualWidth;
            var height = canvas.ActualHeight;
            if (width < 220 || height < 180)
                return;

            if (series == null || series.Count == 0)
            {
                _chartAutoRange = null;
                _chartViewRange = null;
                _hoveredChartPoint = null;
                AddChartText(canvas, "未读取到可绘制的曲线数据", width / 2 - 84, height / 2 - 10, 180, TextAlignment.Center, BrushFromRgb(100, 116, 139), 13, FontWeights.Normal);
                return;
            }

            var plot = new Rect(58, 58, Math.Max(20, width - 124), Math.Max(20, height - 112));
            _chartPlot = plot;
            _chartAutoRange = CreateFixedChartAutoRange(series);
            _chartViewRange = NormalizeFixedChartViewRange(_chartViewRange, _chartAutoRange);
            var view = _chartViewRange;
            if (view == null)
                return;

            var xStep = SelectStep(view.XMax - view.XMin);
            var primaryRange = new ChartAxisRange { Min = view.PrimaryMin, Max = view.PrimaryMax };
            var secondaryRange = view.HasSecondary
                ? new ChartAxisRange { Min = view.SecondaryMin, Max = view.SecondaryMax }
                : null;
            var colors = new[] { BrushFromRgb(37, 99, 235), BrushFromRgb(234, 88, 12) };

            DrawChartGrid(canvas, plot, view, xStep, primaryRange);
            DrawChartSeries(canvas, series[0], colors[0], plot, view.XMin, view.XMax, primaryRange);
            if (series.Count > 1)
                DrawChartSeries(canvas, series[1], colors[1], plot, view.XMin, view.XMax, secondaryRange);

            DrawChartAxes(canvas, plot, primaryRange, secondaryRange);
            DrawLegend(canvas, plot.Left + 8, 10, series, colors);
            DrawChartHover(canvas, _hoveredChartPoint, plot, view, colors);
        }

        private void UpdateChartHover(Point mouse, bool renderWhenChanged = true)
        {
            var series = SelectedSheet?.ChartSeries?
                .Where(x => x?.Points != null && x.Points.Count > 1)
                .Take(2)
                .ToList();
            if (series == null || series.Count == 0 || _chartViewRange == null || _chartPlot.IsEmpty || !_chartPlot.Contains(mouse))
            {
                SetHoveredChartPoint(null, renderWhenChanged);
                return;
            }

            var bestPoint = FindNearestChartPoint(series, mouse, _chartPlot, _chartViewRange);
            SetHoveredChartPoint(bestPoint, renderWhenChanged);
        }

        private void SetHoveredChartPoint(FixedChartHoverPoint point, bool renderWhenChanged)
        {
            if (IsSameChartHoverPoint(_hoveredChartPoint, point))
                return;

            _hoveredChartPoint = point;
            if (renderWhenChanged)
                RenderChart();
        }

        private static FixedChartHoverPoint FindNearestChartPoint(
            IReadOnlyList<FixedProcessChartSeries> series,
            Point mouse,
            Rect plot,
            FixedChartViewRange view)
        {
            const double MaxHoverDistance = 18.0;
            var bestDistanceSquared = MaxHoverDistance * MaxHoverDistance;
            FixedChartHoverPoint bestPoint = null;

            for (var index = 0; index < series.Count; index++)
            {
                var range = GetSeriesRange(view, index);
                foreach (var point in series[index].Points ?? new List<FixedProcessChartPoint>())
                {
                    if (!IsValueVisible(point.X, point.Y, view.XMin, view.XMax, range.Min, range.Max))
                        continue;

                    var mapped = MapPoint(point.X, point.Y, plot, view.XMin, view.XMax, range.Min, range.Max);
                    var dx = mapped.X - mouse.X;
                    var dy = mapped.Y - mouse.Y;
                    var distanceSquared = dx * dx + dy * dy;
                    if (distanceSquared > bestDistanceSquared)
                        continue;

                    bestDistanceSquared = distanceSquared;
                    bestPoint = new FixedChartHoverPoint
                    {
                        Series = series[index],
                        Point = point,
                        SeriesIndex = index
                    };
                }
            }

            return bestPoint;
        }

        private static bool IsSameChartHoverPoint(FixedChartHoverPoint left, FixedChartHoverPoint right)
        {
            if (ReferenceEquals(left, right))
                return true;

            if (left == null || right == null || left.SeriesIndex != right.SeriesIndex)
                return false;

            return string.Equals(left.Series?.Name, right.Series?.Name, StringComparison.Ordinal)
                && Math.Abs(left.Point.X - right.Point.X) < 0.000001
                && Math.Abs(left.Point.Y - right.Point.Y) < 0.000001;
        }

        private static void DrawChartGrid(
            Canvas canvas,
            Rect plot,
            FixedChartViewRange view,
            double xStep,
            ChartAxisRange primaryRange)
        {
            var gridBrush = BrushFromRgb(203, 213, 225);
            for (var x = NiceFloor(view.XMin, xStep); x <= view.XMax + xStep * 0.5; x += xStep)
            {
                if (x < view.XMin - xStep * 0.5)
                    continue;

                var mappedX = MapX(x, plot, view.XMin, view.XMax);
                AddLine(canvas, mappedX, plot.Top, mappedX, plot.Bottom, gridBrush, 0.8, new DoubleCollection { 1, 3 });
            }

            var yStep = SelectStep(primaryRange.Max - primaryRange.Min);
            for (var y = NiceFloor(primaryRange.Min, yStep); y <= primaryRange.Max + yStep * 0.5; y += yStep)
            {
                if (y < primaryRange.Min - yStep * 0.5)
                    continue;

                var mappedY = MapY(y, plot, primaryRange.Min, primaryRange.Max);
                AddLine(canvas, plot.Left, mappedY, plot.Right, mappedY, gridBrush, 0.8, new DoubleCollection { 1, 3 });
            }
        }

        private static void DrawChartAxes(
            Canvas canvas,
            Rect plot,
            ChartAxisRange primaryRange,
            ChartAxisRange secondaryRange)
        {
            var axisBrush = BrushFromRgb(71, 85, 105);
            var textBrush = BrushFromRgb(71, 85, 105);
            AddLine(canvas, plot.Left, plot.Bottom, plot.Right, plot.Bottom, axisBrush, 1.2, null);
            AddLine(canvas, plot.Left, plot.Top, plot.Left, plot.Bottom, axisBrush, 1.2, null);
            AddLine(canvas, plot.Right, plot.Top, plot.Right, plot.Bottom, axisBrush, 1.2, null);

            DrawYAxisLabels(canvas, plot, primaryRange, plot.Left - 52, TextAlignment.Right, textBrush);
            if (secondaryRange != null)
                DrawYAxisLabels(canvas, plot, secondaryRange, plot.Right + 10, TextAlignment.Left, textBrush);
        }

        private static void DrawYAxisLabels(Canvas canvas, Rect plot, ChartAxisRange range, double left, TextAlignment alignment, Brush brush)
        {
            var yStep = SelectStep(range.Max - range.Min);
            var yMin = NiceFloor(range.Min, yStep);
            var yMax = NiceCeiling(range.Max, yStep);
            if (yMax <= yMin)
                yMax = yMin + yStep;

            for (var y = yMin; y <= range.Max + yStep * 0.5; y += yStep)
            {
                if (y < range.Min - yStep * 0.5)
                    continue;

                AddChartText(canvas, FormatChartNumber(y), left, MapY(y, plot, range.Min, range.Max) - 8, 42, alignment, brush, 11, FontWeights.Normal);
            }
        }

        private static void DrawChartSeries(
            Canvas canvas,
            FixedProcessChartSeries series,
            Brush brush,
            Rect plot,
            double xMin,
            double xMax,
            ChartAxisRange range)
        {
            if (range == null)
                return;

            var points = series.Points
                .Where(x => IsValueVisible(x.X, x.Y, xMin, xMax, range.Min, range.Max))
                .Select(x => MapPoint(x.X, x.Y, plot, xMin, xMax, range.Min, range.Max))
                .ToList();
            if (points.Count < 2)
                return;

            var line = new Polyline
            {
                Stroke = brush,
                StrokeThickness = 2.2,
                StrokeLineJoin = PenLineJoin.Round,
                Clip = new RectangleGeometry(plot),
                Points = new PointCollection(points)
            };
            canvas.Children.Add(line);
        }

        private static void DrawLegend(
            Canvas canvas,
            double left,
            double top,
            IReadOnlyList<FixedProcessChartSeries> series,
            IReadOnlyList<Brush> colors)
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Background = BrushFromRgb(248, 250, 252)
            };

            for (var i = 0; i < series.Count; i++)
            {
                var item = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(i == 0 ? 0 : 12, 0, 0, 0)
                };
                item.Children.Add(new Border
                {
                    Width = 18,
                    Height = 3,
                    Margin = new Thickness(0, 8, 6, 0),
                    Background = colors[i]
                });
                item.Children.Add(CreateTextBlock(series[i].Name, BrushFromRgb(15, 23, 42), 12, FontWeights.SemiBold));
                panel.Children.Add(item);
            }

            var host = new Border
            {
                Padding = new Thickness(8, 4, 8, 4),
                Background = BrushFromRgb(248, 250, 252),
                BorderBrush = BrushFromRgb(226, 232, 240),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Child = panel
            };
            canvas.Children.Add(host);
            Canvas.SetLeft(host, left);
            Canvas.SetTop(host, top);
        }

        private static void DrawChartHover(
            Canvas canvas,
            FixedChartHoverPoint hover,
            Rect plot,
            FixedChartViewRange view,
            IReadOnlyList<Brush> colors)
        {
            if (hover?.Point == null || view == null)
                return;

            var range = GetSeriesRange(view, hover.SeriesIndex);
            if (!IsValueVisible(hover.Point.X, hover.Point.Y, view.XMin, view.XMax, range.Min, range.Max))
                return;

            var marker = MapPoint(hover.Point.X, hover.Point.Y, plot, view.XMin, view.XMax, range.Min, range.Max);
            var color = colors[Math.Min(hover.SeriesIndex, colors.Count - 1)];
            AddGuideLines(canvas, marker, plot, color);
            AddMarker(canvas, marker, 8, color, Brushes.White);
            AddTag(
                canvas,
                hover.Series.Name + "\n" + FormatChartNumber(hover.Point.Y),
                marker.X + 12,
                marker.Y - 42,
                plot,
                BrushFromRgb(248, 250, 252),
                BrushFromRgb(15, 23, 42),
                color);
        }

        private static ChartAxisRange CreateSeriesRange(FixedProcessChartSeries series)
        {
            var min = series.Points.Min(x => x.Y);
            var max = series.Points.Max(x => x.Y);
            if (Math.Abs(max - min) < 0.000001)
            {
                min -= 1;
                max += 1;
            }

            var padding = (max - min) * 0.12;
            return new ChartAxisRange { Min = min - padding, Max = max + padding };
        }

        private static FixedChartViewRange CreateFixedChartAutoRange(IReadOnlyList<FixedProcessChartSeries> series)
        {
            var allPoints = series.SelectMany(x => x.Points).ToList();
            var xMin = allPoints.Min(x => x.X);
            var xMax = allPoints.Max(x => x.X);
            if (Math.Abs(xMax - xMin) < 0.000001)
                xMax = xMin + 1;

            var xStep = SelectStep(xMax - xMin);
            xMin = NiceFloor(xMin, xStep);
            xMax = NiceCeiling(xMax, xStep);
            if (xMax <= xMin)
                xMax = xMin + xStep;

            var primary = CreateSeriesRange(series[0]);
            var secondary = series.Count > 1 ? CreateSeriesRange(series[1]) : primary;
            return new FixedChartViewRange
            {
                XMin = xMin,
                XMax = xMax,
                PrimaryMin = primary.Min,
                PrimaryMax = primary.Max,
                SecondaryMin = secondary.Min,
                SecondaryMax = secondary.Max,
                HasSecondary = series.Count > 1
            };
        }

        private static FixedChartViewRange NormalizeFixedChartViewRange(
            FixedChartViewRange view,
            FixedChartViewRange autoRange)
        {
            if (autoRange == null || !autoRange.IsValid)
                return null;

            if (view == null || !view.IsValid)
                return autoRange.Clone();

            var x = ClampRangeToBounds(
                view.XMin,
                view.XMax,
                autoRange.XMin,
                autoRange.XMax,
                GetMinimumXRange(autoRange));
            var primary = ClampRangeToBounds(
                view.PrimaryMin,
                view.PrimaryMax,
                autoRange.PrimaryMin,
                autoRange.PrimaryMax,
                GetMinimumYRange(autoRange.PrimaryMin, autoRange.PrimaryMax));
            var secondary = ClampRangeToBounds(
                view.SecondaryMin,
                view.SecondaryMax,
                autoRange.SecondaryMin,
                autoRange.SecondaryMax,
                GetMinimumYRange(autoRange.SecondaryMin, autoRange.SecondaryMax));

            return new FixedChartViewRange
            {
                XMin = x.Item1,
                XMax = x.Item2,
                PrimaryMin = primary.Item1,
                PrimaryMax = primary.Item2,
                SecondaryMin = secondary.Item1,
                SecondaryMax = secondary.Item2,
                HasSecondary = autoRange.HasSecondary
            };
        }

        private static FixedChartViewRange ZoomFixedChartRange(
            FixedChartViewRange view,
            FixedChartViewRange autoRange,
            double xFocus,
            double primaryFocus,
            double secondaryFocus,
            double scale)
        {
            if (view == null || autoRange == null)
                return view;

            var x = ZoomRange(
                view.XMin,
                view.XMax,
                autoRange.XMin,
                autoRange.XMax,
                xFocus,
                scale,
                GetMinimumXRange(autoRange));
            var primary = ZoomRange(
                view.PrimaryMin,
                view.PrimaryMax,
                autoRange.PrimaryMin,
                autoRange.PrimaryMax,
                primaryFocus,
                scale,
                GetMinimumYRange(autoRange.PrimaryMin, autoRange.PrimaryMax));
            var secondary = ZoomRange(
                view.SecondaryMin,
                view.SecondaryMax,
                autoRange.SecondaryMin,
                autoRange.SecondaryMax,
                secondaryFocus,
                scale,
                GetMinimumYRange(autoRange.SecondaryMin, autoRange.SecondaryMax));

            return new FixedChartViewRange
            {
                XMin = x.Item1,
                XMax = x.Item2,
                PrimaryMin = primary.Item1,
                PrimaryMax = primary.Item2,
                SecondaryMin = secondary.Item1,
                SecondaryMax = secondary.Item2,
                HasSecondary = autoRange.HasSecondary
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

        private static double GetMinimumXRange(FixedChartViewRange autoRange)
        {
            return Math.Max((autoRange.XMax - autoRange.XMin) / 120.0, 0.02);
        }

        private static double GetMinimumYRange(double min, double max)
        {
            return Math.Max((max - min) / 120.0, 0.0001);
        }

        private static ChartAxisRange GetSeriesRange(FixedChartViewRange view, int seriesIndex)
        {
            return seriesIndex == 1 && view.HasSecondary
                ? new ChartAxisRange { Min = view.SecondaryMin, Max = view.SecondaryMax }
                : new ChartAxisRange { Min = view.PrimaryMin, Max = view.PrimaryMax };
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

        private static void AddLine(Canvas canvas, double x1, double y1, double x2, double y2, Brush stroke, double thickness, DoubleCollection dash)
        {
            canvas.Children.Add(new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeDashArray = dash
            });
        }

        private static void AddCenteredText(Canvas canvas, string text, double centerX, double top, Brush foreground)
        {
            var block = CreateTextBlock(text, foreground, 11, FontWeights.Normal);
            block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            canvas.Children.Add(block);
            Canvas.SetLeft(block, centerX - block.DesiredSize.Width / 2);
            Canvas.SetTop(block, top);
        }

        private static void AddChartText(
            Canvas canvas,
            string text,
            double left,
            double top,
            double width,
            TextAlignment alignment,
            Brush foreground,
            double fontSize,
            FontWeight fontWeight)
        {
            var block = CreateTextBlock(text, foreground, fontSize, fontWeight);
            block.Width = width;
            block.TextAlignment = alignment;
            canvas.Children.Add(block);
            Canvas.SetLeft(block, left);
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

        private static double MapX(double value, Rect plot, double min, double max)
        {
            return plot.Left + (value - min) / (max - min) * plot.Width;
        }

        private static double MapY(double value, Rect plot, double min, double max)
        {
            return plot.Bottom - (value - min) / (max - min) * plot.Height;
        }

        private static Point MapPoint(double x, double y, Rect plot, double xMin, double xMax, double yMin, double yMax)
        {
            return new Point(
                MapX(x, plot, xMin, xMax),
                MapY(y, plot, yMin, yMax));
        }

        private static double UnmapX(double x, Rect plot, double min, double max)
        {
            return min + (x - plot.Left) / plot.Width * (max - min);
        }

        private static double UnmapY(double y, Rect plot, double min, double max)
        {
            return min + (plot.Bottom - y) / plot.Height * (max - min);
        }

        private static bool IsValueVisible(
            double x,
            double y,
            double xMin,
            double xMax,
            double yMin,
            double yMax)
        {
            return x >= xMin
                && x <= xMax
                && y >= yMin
                && y <= yMax;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min)
                return min;

            if (value > max)
                return max;

            return value;
        }

        private static double SelectStep(double range)
        {
            if (range <= 0.001)
                return 0.0001;

            var magnitude = Math.Pow(10, Math.Floor(Math.Log10(range)));
            var normalized = range / magnitude;
            if (normalized <= 2)
                return magnitude / 5;

            if (normalized <= 5)
                return magnitude / 2;

            return magnitude;
        }

        private static double NiceCeiling(double value, double step)
        {
            return Math.Ceiling(value / step) * step;
        }

        private static double NiceFloor(double value, double step)
        {
            return Math.Floor(value / step) * step;
        }

        private static string FormatChartNumber(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 0.0001
                ? Math.Round(value).ToString("0", CultureInfo.InvariantCulture)
                : value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static SolidColorBrush BrushFromRgb(byte r, byte g, byte b)
        {
            return new SolidColorBrush(Color.FromRgb(r, g, b));
        }

        private sealed class ChartAxisRange
        {
            public double Min { get; set; }

            public double Max { get; set; }
        }

        private sealed class FixedChartViewRange
        {
            public double XMin { get; set; }

            public double XMax { get; set; }

            public double PrimaryMin { get; set; }

            public double PrimaryMax { get; set; }

            public double SecondaryMin { get; set; }

            public double SecondaryMax { get; set; }

            public bool HasSecondary { get; set; }

            public bool IsValid =>
                XMax > XMin
                && PrimaryMax > PrimaryMin
                && (!HasSecondary || SecondaryMax > SecondaryMin);

            public FixedChartViewRange Clone()
            {
                return new FixedChartViewRange
                {
                    XMin = XMin,
                    XMax = XMax,
                    PrimaryMin = PrimaryMin,
                    PrimaryMax = PrimaryMax,
                    SecondaryMin = SecondaryMin,
                    SecondaryMax = SecondaryMax,
                    HasSecondary = HasSecondary
                };
            }
        }

        private sealed class FixedChartHoverPoint
        {
            public FixedProcessChartSeries Series { get; set; }

            public FixedProcessChartPoint Point { get; set; }

            public int SeriesIndex { get; set; }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
