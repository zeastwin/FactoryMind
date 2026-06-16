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
            RiskItems = (riskItems ?? Enumerable.Empty<ProcessRiskFocusItem>()).ToList();
            if (RiskItems.Count == 0)
            {
                RiskItems.Add(new ProcessRiskFocusItem
                {
                    Title = "当前风险项",
                    Detail = "未形成具体风险项",
                    AccentBrush = CreateBrush("#10B981")
                });
            }

            DimensionChart = new ProcessRiskFocusPieChart("风险维度分布", dimensionItems);
            ObjectChart = new ProcessRiskFocusPieChart("关注对象分布", objectItems);
        }

        public string ScopeText { get; }
        public IList<ProcessRiskFocusItem> RiskItems { get; }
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
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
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
        public ProcessRiskFocusPieChart(string title, IEnumerable<ProcessRiskFocusDistributionItem> items)
        {
            Title = title ?? string.Empty;
            Slices = BuildSlices(items).ToList();
        }

        public string Title { get; }
        public IList<ProcessRiskFocusPieSlice> Slices { get; }

        private static IEnumerable<ProcessRiskFocusPieSlice> BuildSlices(IEnumerable<ProcessRiskFocusDistributionItem> items)
        {
            var sourceItems = (items ?? Enumerable.Empty<ProcessRiskFocusDistributionItem>())
                .Where(x => x != null && IsFinite(x.Value) && x.Value > 0)
                .ToList();
            var total = sourceItems.Sum(x => x.Value);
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

    public sealed class ProcessRiskFocusPieSlice
    {
        public string Label { get; set; } = string.Empty;
        public string ValueText { get; set; } = string.Empty;
        public string PercentText { get; set; } = string.Empty;
        public Brush Fill { get; set; } = Brushes.Transparent;
        public Geometry Geometry { get; set; } = new PathGeometry();
    }
}
