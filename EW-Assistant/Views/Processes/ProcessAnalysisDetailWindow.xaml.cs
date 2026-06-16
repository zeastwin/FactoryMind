using EW_Assistant.Services.Reports;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessAnalysisDetailWindow : Window
    {
        public ProcessAnalysisDetailWindow(string reportTitle, ReportChartDataPoint dataPoint)
            : this(reportTitle, dataPoint, null)
        {
        }

        public ProcessAnalysisDetailWindow(
            string reportTitle,
            ReportChartDataPoint dataPoint,
            ProcessAnalysisDetailAiState aiAnalysisState)
        {
            InitializeComponent();
            ViewModel = new ProcessAnalysisDetailViewModel(reportTitle, dataPoint, aiAnalysisState);
            DataContext = ViewModel;
            Title = string.IsNullOrWhiteSpace(ViewModel.WindowTitle) ? "工艺分析详情" : ViewModel.WindowTitle;
        }

        public ProcessAnalysisDetailViewModel ViewModel { get; }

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

        protected override void OnClosed(EventArgs e)
        {
            ViewModel?.Dispose();
            base.OnClosed(e);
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

        private void ContentScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (ContentScrollViewer == null)
                return;

            var dataGrid = FindAncestor<DataGrid>(e.OriginalSource as DependencyObject);
            if (dataGrid != null && CanScrollDataGrid(dataGrid, e.Delta))
                return;

            ContentScrollViewer.ScrollToVerticalOffset(ContentScrollViewer.VerticalOffset - e.Delta);
            e.Handled = true;
        }

        private void DetailItemCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            var item = (sender as FrameworkElement)?.DataContext as ProcessAnalysisDetailItemViewItem;
            if (item?.DrilldownDataPoint == null)
                return;

            var window = new ProcessAnalysisDetailWindow(Title, item.DrilldownDataPoint)
            {
                Owner = this
            };
            window.Show();
            e.Handled = true;
        }

        private void EvidenceRowsDataGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            var row = e.Row?.Item as ProcessAnalysisEvidenceRowViewItem;
            if (row?.HasCurve != true)
            {
                if (e.Row != null)
                {
                    e.Row.ToolTip = null;
                    ToolTipService.SetIsEnabled(e.Row, false);
                }

                return;
            }

            e.Row.ToolTip = BuildCurvePreviewToolTip(row, e.Row);
            ToolTipService.SetIsEnabled(e.Row, true);
            ToolTipService.SetInitialShowDelay(e.Row, 0);
            ToolTipService.SetBetweenShowDelay(e.Row, 0);
            ToolTipService.SetShowDuration(e.Row, 60000);
            ToolTipService.SetPlacement(e.Row, PlacementMode.Custom);
        }

        private static ToolTip BuildCurvePreviewToolTip(ProcessAnalysisEvidenceRowViewItem row, UIElement placementTarget)
        {
            return new ToolTip
            {
                Placement = PlacementMode.Custom,
                PlacementTarget = placementTarget,
                CustomPopupPlacementCallback = CenterCurvePreviewAboveRow,
                HasDropShadow = true,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Content = BuildCurvePreviewContent(row)
            };
        }

        private static CustomPopupPlacement[] CenterCurvePreviewAboveRow(
            Size popupSize,
            Size targetSize,
            Point offset)
        {
            var left = Math.Max(0, (targetSize.Width - popupSize.Width) / 2.0);
            var top = -popupSize.Height - 8;
            return new[]
            {
                new CustomPopupPlacement(new Point(left, top), PopupPrimaryAxis.Horizontal)
            };
        }

        private static UIElement BuildCurvePreviewContent(ProcessAnalysisEvidenceRowViewItem row)
        {
            var panel = new StackPanel();
            var header = new DockPanel();
            header.Children.Add(new Border
            {
                Width = 4,
                Margin = new Thickness(0, 1, 10, 1),
                Background = row.AccentBrush,
                CornerRadius = new CornerRadius(2)
            });

            var titlePanel = new StackPanel();
            titlePanel.Children.Add(new TextBlock
            {
                Text = row.CurveTitle,
                Foreground = CreateBrush("#0F172A"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold
            });
            titlePanel.Children.Add(new TextBlock
            {
                Text = row.CurveSummary,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = CreateBrush("#64748B"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            });
            header.Children.Add(titlePanel);
            panel.Children.Add(header);
            panel.Children.Add(BuildCurvePreviewCanvas(row));

            if (row.HasJumpText)
            {
                panel.Children.Add(new Border
                {
                    Margin = new Thickness(0, 8, 0, 0),
                    Padding = new Thickness(8, 4, 8, 4),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = CreateBrush("#F8FAFC"),
                    CornerRadius = new CornerRadius(8),
                    Child = new TextBlock
                    {
                        Text = row.JumpText,
                        Foreground = CreateBrush("#334155"),
                        FontSize = 12,
                        FontWeight = FontWeights.SemiBold
                    }
                });
            }

            return new Border
            {
                Padding = new Thickness(10),
                Background = CreateBrush("#FAFBFD"),
                BorderBrush = CreateBrush("#CBD5E1"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = panel
            };
        }

        private static Canvas BuildCurvePreviewCanvas(ProcessAnalysisEvidenceRowViewItem row)
        {
            var canvas = new Canvas
            {
                Width = 520,
                Height = 230,
                Margin = new Thickness(0, 10, 0, 0),
                ClipToBounds = true
            };

            canvas.Children.Add(new Rectangle
            {
                Width = 520,
                Height = 230,
                Fill = Brushes.White,
                RadiusX = 6,
                RadiusY = 6
            });
            canvas.Children.Add(new Line { X1 = 54, Y1 = 24, X2 = 54, Y2 = 178, Stroke = CreateBrush("#94A3B8"), StrokeThickness = 1 });
            canvas.Children.Add(new Line { X1 = 54, Y1 = 178, X2 = 500, Y2 = 178, Stroke = CreateBrush("#94A3B8"), StrokeThickness = 1 });
            canvas.Children.Add(new Line { X1 = 54, Y1 = 126, X2 = 500, Y2 = 126, Stroke = CreateBrush("#E2E8F0"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 2, 3 } });
            canvas.Children.Add(new Line { X1 = 54, Y1 = 75, X2 = 500, Y2 = 75, Stroke = CreateBrush("#E2E8F0"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 2, 3 } });
            canvas.Children.Add(new Polyline
            {
                Points = row.CurvePointCollection,
                Stroke = row.AccentBrush,
                StrokeThickness = 2.2,
                StrokeLineJoin = PenLineJoin.Round
            });

            if (row.HasMaxMarker)
                AddCanvasChild(canvas, BuildMarkerEllipse("#DC2626"), row.MaxMarkerLeft, row.MaxMarkerTop);
            if (row.HasJumpMarker)
                AddCanvasChild(canvas, BuildMarkerEllipse("#F59E0B"), row.JumpMarkerLeft, row.JumpMarkerTop);

            AddCanvasChild(canvas, CreateCanvasText(row.PressureMaxLabel, 46, TextAlignment.Right), 4, 16);
            AddCanvasChild(canvas, CreateCanvasText(row.PressureMinLabel, 46, TextAlignment.Right), 4, 168);
            AddCanvasChild(canvas, CreateCanvasText(row.AxisMinLabel, double.NaN, TextAlignment.Left), 48, 188);
            AddCanvasChild(canvas, CreateCanvasText(row.AxisMaxLabel, double.NaN, TextAlignment.Left), 466, 188);
            return canvas;
        }

        private static Ellipse BuildMarkerEllipse(string color)
        {
            return new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = CreateBrush(color),
                Stroke = Brushes.White,
                StrokeThickness = 1.5
            };
        }

        private static TextBlock CreateCanvasText(string text, double width, TextAlignment alignment)
        {
            var block = new TextBlock
            {
                Text = text ?? string.Empty,
                Foreground = CreateBrush("#64748B"),
                FontSize = 11,
                TextAlignment = alignment
            };
            if (!double.IsNaN(width))
                block.Width = width;
            return block;
        }

        private static void AddCanvasChild(Canvas canvas, UIElement child, double left, double top)
        {
            Canvas.SetLeft(child, left);
            Canvas.SetTop(child, top);
            canvas.Children.Add(child);
        }

        private static Brush CreateBrush(string color)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        }

        private static bool CanScrollDataGrid(DataGrid dataGrid, int wheelDelta)
        {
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
    }

    public sealed class ProcessAnalysisDetailViewModel : INotifyPropertyChanged, IDisposable
    {
        private readonly ProcessAnalysisDetailAiState _aiAnalysisState;

        public ProcessAnalysisDetailViewModel(
            string reportTitle,
            ReportChartDataPoint dataPoint,
            ProcessAnalysisDetailAiState aiAnalysisState)
        {
            _aiAnalysisState = aiAnalysisState ?? ProcessAnalysisDetailAiState.Hidden();
            var safePoint = dataPoint ?? new ReportChartDataPoint();
            WindowTitle = !string.IsNullOrWhiteSpace(safePoint.DetailTitle) ? safePoint.DetailTitle : "工艺分析详情";
            Subtitle = string.IsNullOrWhiteSpace(reportTitle)
                ? safePoint.Label ?? string.Empty
                : reportTitle + (string.IsNullOrWhiteSpace(safePoint.Label) ? string.Empty : " · " + safePoint.Label);
            Summary = safePoint.Summary ?? string.Empty;
            SuppressCoreJudgement = safePoint.SuppressCoreJudgement;
            Metrics = (safePoint.Metrics ?? new List<ReportChartMetricItem>())
                .Select(x => new ProcessAnalysisMetricViewItem(x))
                .ToList();
            DetailSections = (safePoint.DetailSections ?? new List<ReportChartDetailSection>())
                .Where(x => !ShouldHideRepeatedSection(x))
                .Select(x => new ProcessAnalysisDetailSectionViewItem(x))
                .ToList();
            EvidenceItems = (safePoint.EvidenceItems ?? new List<ReportChartEvidenceItem>())
                .Select(x => new ProcessAnalysisEvidenceViewItem(x))
                .ToList();
            DetailTableView = safePoint.DetailTable != null ? safePoint.DetailTable.DefaultView : null;
            _aiAnalysisState.PropertyChanged += OnAiAnalysisStateChanged;
        }

        public string WindowTitle { get; }
        public string Subtitle { get; }
        public string Summary { get; }
        public bool SuppressCoreJudgement { get; }
        public IList<ProcessAnalysisMetricViewItem> Metrics { get; }
        public IList<ProcessAnalysisDetailSectionViewItem> DetailSections { get; }
        public IList<ProcessAnalysisEvidenceViewItem> EvidenceItems { get; }
        public DataView DetailTableView { get; }

        public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
        public bool HasMetrics => Metrics != null && Metrics.Count > 0;
        public bool ShowCoreJudgementSection => !SuppressCoreJudgement && !ShowAiAnalysisSection && (HasSummary || HasMetrics);
        public bool HasDetailSections => DetailSections != null && DetailSections.Count > 0;
        public bool HasEvidenceItems => EvidenceItems != null && EvidenceItems.Count > 0;
        public bool HasDetailTable => DetailTableView != null && DetailTableView.Count > 0;
        public bool ShowAiAnalysisSection => _aiAnalysisState != null && _aiAnalysisState.IsVisible;
        public bool HasAiAnalysisText => !string.IsNullOrWhiteSpace(AiAnalysisText);
        public bool HasAiAnalysisStatus => !string.IsNullOrWhiteSpace(AiAnalysisStatusText);
        public bool IsAiAnalysisLoading => _aiAnalysisState != null && _aiAnalysisState.IsBusy;
        public string AiAnalysisText => _aiAnalysisState?.DisplayText ?? string.Empty;
        public string AiAnalysisStatusText => _aiAnalysisState?.StatusText ?? string.Empty;

        public event PropertyChangedEventHandler PropertyChanged;

        private static bool ShouldHideRepeatedSection(ReportChartDetailSection section)
        {
            var title = section?.Title ?? string.Empty;
            if (string.IsNullOrWhiteSpace(title))
                return false;

            return ContainsAny(title, "状态结论", "关注率对比", "异常结论", "分类读数", "读数口径", "结论说明", "AI诊断", "AI 诊断");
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

        private void OnAiAnalysisStateChanged(object sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(nameof(IsAiAnalysisLoading));
            OnPropertyChanged(nameof(AiAnalysisText));
            OnPropertyChanged(nameof(AiAnalysisStatusText));
            OnPropertyChanged(nameof(HasAiAnalysisText));
            OnPropertyChanged(nameof(HasAiAnalysisStatus));
            OnPropertyChanged(nameof(ShowAiAnalysisSection));
            OnPropertyChanged(nameof(ShowCoreJudgementSection));
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public void Dispose()
        {
            if (_aiAnalysisState != null)
                _aiAnalysisState.PropertyChanged -= OnAiAnalysisStateChanged;
        }
    }

    public sealed class ProcessAnalysisDetailAiState : INotifyPropertyChanged
    {
        private bool _isVisible = true;
        private bool _isBusy;
        private string _displayText = string.Empty;
        private string _statusText = string.Empty;

        public bool IsVisible
        {
            get => _isVisible;
            private set
            {
                if (_isVisible == value)
                    return;

                _isVisible = value;
                OnPropertyChanged(nameof(IsVisible));
            }
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (_isBusy == value)
                    return;

                _isBusy = value;
                OnPropertyChanged(nameof(IsBusy));
            }
        }

        public string DisplayText
        {
            get => _displayText;
            private set
            {
                if (_displayText == value)
                    return;

                _displayText = value ?? string.Empty;
                OnPropertyChanged(nameof(DisplayText));
            }
        }

        public string StatusText
        {
            get => _statusText;
            private set
            {
                if (_statusText == value)
                    return;

                _statusText = value ?? string.Empty;
                OnPropertyChanged(nameof(StatusText));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public static ProcessAnalysisDetailAiState Hidden()
        {
            var state = new ProcessAnalysisDetailAiState();
            state.IsVisible = false;
            return state;
        }

        public void Queue()
        {
            IsVisible = true;
            IsBusy = false;
            DisplayText = string.Empty;
            StatusText = "AI 判断排队中...";
        }

        public void Start()
        {
            IsVisible = true;
            IsBusy = true;
            DisplayText = string.Empty;
            StatusText = "AI 正在结合本块结论、关键事实和证据生成判断...";
        }

        public void Complete(string text)
        {
            IsVisible = true;
            IsBusy = false;
            StatusText = string.Empty;
            DisplayText = string.IsNullOrWhiteSpace(text)
                ? "AI 未形成额外判断，当前以本块数据证据为准。"
                : text.Trim();
        }

        public void Fail(string message)
        {
            IsVisible = true;
            IsBusy = false;
            DisplayText = string.Empty;
            StatusText = "AI 判断暂不可用：" + TrimStatusMessage(message);
        }

        public void Unavailable(string message)
        {
            IsVisible = true;
            IsBusy = false;
            DisplayText = string.Empty;
            StatusText = string.IsNullOrWhiteSpace(message)
                ? "AI 判断待配置。"
                : message.Trim();
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private static string TrimStatusMessage(string message)
        {
            var text = Regex.Replace(message ?? string.Empty, @"\s+", " ").Trim();
            if (text.Length > 80)
                text = text.Substring(0, 80).TrimEnd() + "...";

            return string.IsNullOrWhiteSpace(text) ? "请求未返回有效结果。" : text;
        }
    }

    public sealed class ProcessAnalysisMetricViewItem
    {
        public ProcessAnalysisMetricViewItem(ReportChartMetricItem source)
        {
            source = source ?? new ReportChartMetricItem();
            Name = source.Name ?? string.Empty;
            Value = source.Value ?? string.Empty;
            Description = source.Description ?? string.Empty;
            AccentBrush = ResolveAccentBrush(Name, Value, source.AccentBrush);
            SoftBrush = MakeSoftBrush(AccentBrush, 0.08);
        }

        public string Name { get; }
        public string Value { get; }
        public string Description { get; }
        public Brush AccentBrush { get; }
        public Brush SoftBrush { get; }
        public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

        private static Brush ResolveAccentBrush(string name, string value, Brush sourceBrush)
        {
            var solid = sourceBrush as SolidColorBrush;
            if (solid != null && solid.Color.A > 0)
                return sourceBrush;

            return ProcessAnalysisDetailBrushes.Resolve(name + " " + value);
        }

        private static Brush MakeSoftBrush(Brush brush, double opacity)
        {
            return ProcessAnalysisDetailBrushes.MakeSoftBrush(brush, opacity);
        }
    }

    public sealed class ProcessAnalysisDetailSectionViewItem
    {
        public ProcessAnalysisDetailSectionViewItem(ReportChartDetailSection source)
        {
            source = source ?? new ReportChartDetailSection();
            Title = source.Title ?? string.Empty;
            Summary = source.Summary ?? string.Empty;
            IsWide = source.IsWide;
            Items = (source.Items ?? new List<ReportChartDetailItem>())
                .Select(x => new ProcessAnalysisDetailItemViewItem(x))
                .ToList();
            AccentBrush = Items.FirstOrDefault()?.AccentBrush ?? ProcessAnalysisDetailBrushes.Resolve(Title + " " + Summary);
        }

        public string Title { get; }
        public string Summary { get; }
        public bool IsWide { get; }
        public bool IsRegular => !IsWide;
        public Brush AccentBrush { get; }
        public IList<ProcessAnalysisDetailItemViewItem> Items { get; }
        public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);
        public bool HasItems => Items != null && Items.Count > 0;
    }

    public sealed class ProcessAnalysisDetailItemViewItem
    {
        public ProcessAnalysisDetailItemViewItem(ReportChartDetailItem source)
        {
            source = source ?? new ReportChartDetailItem();
            Name = source.Name ?? string.Empty;
            Value = source.Value ?? string.Empty;
            DrilldownDataPoint = source.DrilldownDataPoint;
            AccentBrush = ResolveAccentBrush(Name, Value, source.AccentBrush);
            SoftBrush = ProcessAnalysisDetailBrushes.MakeSoftBrush(AccentBrush, 0.10);
            ValueFontSize = Value.Length > 46 ? 13 : 15;
        }

        public string Name { get; }
        public string Value { get; }
        public ReportChartDataPoint DrilldownDataPoint { get; }
        public Brush AccentBrush { get; }
        public Brush SoftBrush { get; }
        public double ValueFontSize { get; }
        public bool HasDrilldown => DrilldownDataPoint != null;
        public Cursor CardCursor => HasDrilldown ? Cursors.Hand : Cursors.Arrow;

        private static Brush ResolveAccentBrush(string name, string value, Brush sourceBrush)
        {
            var solid = sourceBrush as SolidColorBrush;
            if (solid != null && solid.Color.A > 0)
                return sourceBrush;

            return ProcessAnalysisDetailBrushes.Resolve(name + " " + value);
        }

        private static bool ContainsAny(string text, params string[] keys)
        {
            return ProcessAnalysisDetailBrushes.ContainsAny(text, keys);
        }
    }

    public sealed class ProcessAnalysisEvidenceViewItem
    {
        private const double PlotLeft = 54;
        private const double PlotTop = 24;
        private const double PlotRight = 500;
        private const double PlotBottom = 178;
        private const double BarPlotTop = 52;
        private const double BarPlotBottom = 242;
        private const double BarMaxHeight = 190;

        public ProcessAnalysisEvidenceViewItem(ReportChartEvidenceItem source)
        {
            source = source ?? new ReportChartEvidenceItem();
            Title = source.Title ?? string.Empty;
            Summary = source.Summary ?? string.Empty;
            Signal = source.Signal ?? string.Empty;
            ValueText = source.ValueText ?? string.Empty;
            BaselineText = source.BaselineText ?? string.Empty;
            IsPieDistribution = string.Equals(source.Kind, "risk_focus_distribution", StringComparison.OrdinalIgnoreCase);
            AccentBrush = source.AccentBrush ?? ProcessAnalysisDetailBrushes.Resolve(Title + " " + Summary);
            PreferChartOnly = source.PreferChartOnly;
            Bars = BuildBars(source, out var barAxisMax);
            PieSlices = BuildPieSlices(Bars).ToList();
            BarAxisMaxLabel = FormatBarAxisLabel(barAxisMax, IsPercentBarSet(source));
            BarAxisMidLabel = FormatBarAxisLabel(barAxisMax / 2.0, IsPercentBarSet(source));
            ConfigureBarReference(source, barAxisMax);
            Rows = (source.Rows ?? new List<ReportChartEvidenceRow>())
                .Select(x => new ProcessAnalysisEvidenceRowViewItem(x, AccentBrush))
                .ToList();
            BuildCurve(source);
        }

        public string Title { get; }
        public string Summary { get; }
        public string Signal { get; }
        public string ValueText { get; }
        public string BaselineText { get; }
        public Brush AccentBrush { get; }
        public bool PreferChartOnly { get; }
        public bool IsPieDistribution { get; }
        public IList<ProcessAnalysisEvidenceBarViewItem> Bars { get; }
        public IList<ProcessAnalysisEvidencePieSliceViewItem> PieSlices { get; }
        public IList<ProcessAnalysisEvidenceRowViewItem> Rows { get; }
        public PointCollection CurvePointCollection { get; private set; } = new PointCollection();
        public bool HasCurve => CurvePointCollection != null && CurvePointCollection.Count >= 2;
        public bool HasBars => Bars != null && Bars.Count > 0;
        public bool HasBarChart => HasBars && !IsPieDistribution;
        public bool HasPieDistribution => IsPieDistribution && PieSlices != null && PieSlices.Count > 0;
        public bool HasRows => !PreferChartOnly && Rows != null && Rows.Count > 0;
        public bool HasSignal => !string.IsNullOrWhiteSpace(Signal);
        public bool HasValueText => !string.IsNullOrWhiteSpace(ValueText);
        public bool HasJumpText => !string.IsNullOrWhiteSpace(JumpText);
        public bool HasBaselineText => !string.IsNullOrWhiteSpace(BaselineText);
        public bool HasBarReference { get; private set; }
        public bool HasMaxMarker { get; private set; }
        public bool HasJumpMarker { get; private set; }
        public double BarReferenceY { get; private set; }
        public double MaxMarkerLeft { get; private set; }
        public double MaxMarkerTop { get; private set; }
        public double JumpMarkerLeft { get; private set; }
        public double JumpMarkerTop { get; private set; }
        public string BarAxisMaxLabel { get; private set; } = string.Empty;
        public string BarAxisMidLabel { get; private set; } = string.Empty;
        public string AxisMinLabel { get; private set; } = string.Empty;
        public string AxisMaxLabel { get; private set; } = string.Empty;
        public string PressureMinLabel { get; private set; } = string.Empty;
        public string PressureMaxLabel { get; private set; } = string.Empty;
        public string JumpText { get; private set; } = string.Empty;

        private static IList<ProcessAnalysisEvidenceBarViewItem> BuildBars(
            ReportChartEvidenceItem source,
            out double axisMax)
        {
            var bars = (source?.Bars ?? new List<ReportChartEvidenceBar>())
                .Where(x => x != null && IsFinite(x.Value))
                .ToList();
            if (bars.Count == 0)
            {
                axisMax = 1;
                return new List<ProcessAnalysisEvidenceBarViewItem>();
            }

            axisMax = ResolveBarAxisMax(source, bars);
            var resolvedAxisMax = axisMax;

            return bars
                .Select(x => new ProcessAnalysisEvidenceBarViewItem(
                    x.Label,
                    x.ValueText,
                    x.MetaText,
                    x.BadgeText,
                    Math.Max(12, Math.Min(BarMaxHeight, Math.Max(0, x.Value) / resolvedAxisMax * BarMaxHeight)),
                    x.Fill ?? source.AccentBrush ?? ProcessAnalysisDetailBrushes.Resolve(source.Title + " " + x.Label)))
                .ToList();
        }

        private static IEnumerable<ProcessAnalysisEvidencePieSliceViewItem> BuildPieSlices(IList<ProcessAnalysisEvidenceBarViewItem> bars)
        {
            var sourceBars = (bars ?? new List<ProcessAnalysisEvidenceBarViewItem>())
                .Where(x => x != null)
                .ToList();
            if (sourceBars.Count == 0)
                yield break;

            var values = sourceBars.Select(x => ParseChartNumber(x.ValueText)).ToList();
            var pieValues = values.Any(x => x > 0)
                ? values.Select(x => Math.Max(0d, x)).ToList()
                : values.Select(x => 1d).ToList();
            var total = pieValues.Sum();
            if (total <= 0)
                yield break;

            var startAngle = -90d;
            for (var index = 0; index < sourceBars.Count; index++)
            {
                var bar = sourceBars[index];
                var value = pieValues[index];
                var sweep = value / total * 360d;
                if (index == sourceBars.Count - 1)
                    sweep = Math.Max(0d, 270d - startAngle);
                if (sweep >= 360d)
                    sweep = 359.99d;

                yield return new ProcessAnalysisEvidencePieSliceViewItem(
                    bar.Label,
                    bar.ValueText,
                    FormatPercent(value / total * 100d),
                    bar.Fill,
                    CreatePieGeometry(104d, 104d, 92d, startAngle, sweep));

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

        private static double ParseChartNumber(string text)
        {
            var match = Regex.Match(text ?? string.Empty, @"-?\d+(?:,\d{3})*(?:\.\d+)?");
            if (!match.Success)
                return 0d;

            if (!double.TryParse(match.Value.Replace(",", string.Empty), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return 0d;

            return IsFinite(value) ? Math.Max(0d, value) : 0d;
        }

        private static string FormatPercent(double value)
        {
            if (!IsFinite(value))
                return "0%";

            return value.ToString(value >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + "%";
        }

        private void ConfigureBarReference(ReportChartEvidenceItem source, double axisMax)
        {
            if (!source.ReferenceValue.HasValue || !IsFinite(source.ReferenceValue.Value) || axisMax <= 0)
                return;

            HasBarReference = true;
            var ratio = Math.Max(0, Math.Min(1, source.ReferenceValue.Value / axisMax));
            BarReferenceY = BarPlotBottom - ratio * (BarPlotBottom - BarPlotTop);
        }

        private static double ResolveBarAxisMax(ReportChartEvidenceItem source, IList<ReportChartEvidenceBar> bars)
        {
            var max = bars.Max(x => Math.Max(0, x.Value));
            if (source?.ReferenceValue.HasValue == true && IsFinite(source.ReferenceValue.Value))
                max = Math.Max(max, Math.Max(0, source.ReferenceValue.Value));
            if (max <= 0)
                max = 1;

            if (IsPercentBarSet(source) && max <= 100)
            {
                if (max > 75)
                    return 100;

                return Math.Max(10, Math.Ceiling(max / 10.0) * 10.0);
            }

            var magnitude = Math.Pow(10, Math.Max(0, Math.Floor(Math.Log10(max))));
            return Math.Ceiling(max / magnitude * 1.12) * magnitude;
        }

        private static bool IsPercentBarSet(ReportChartEvidenceItem source)
        {
            var text = (source?.Signal ?? string.Empty) + " " + (source?.Title ?? string.Empty) + " " + (source?.ValueText ?? string.Empty);
            if (text.IndexOf("%", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("率", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("占比", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            return (source?.Bars ?? new List<ReportChartEvidenceBar>())
                .Any(x => (x?.ValueText ?? string.Empty).IndexOf("%", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static string FormatBarAxisLabel(double value, bool isPercent)
        {
            var text = FormatChartNumber(value);
            return isPercent ? text + "%" : text;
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

    public sealed class ProcessAnalysisEvidenceRowViewItem
    {
        private const double PlotLeft = 54;
        private const double PlotTop = 24;
        private const double PlotRight = 500;
        private const double PlotBottom = 178;

        public ProcessAnalysisEvidenceRowViewItem(ReportChartEvidenceRow source, Brush fallbackBrush)
        {
            source = source ?? new ReportChartEvidenceRow();
            Sample = source.Sample ?? string.Empty;
            Station = source.Station ?? string.Empty;
            Signal = source.Signal ?? string.Empty;
            Value = source.Value ?? string.Empty;
            Baseline = source.Baseline ?? string.Empty;
            MarkerText = source.MarkerText ?? string.Empty;
            MarkerBrush = source.MarkerBrush ?? fallbackBrush ?? Brushes.Transparent;
            AccentBrush = fallbackBrush ?? Brushes.Transparent;
            JumpAxis = source.JumpAxis;
            JumpPressure = source.JumpPressure;
            CurvePoints = (source.CurvePoints ?? new List<ReportChartEvidencePoint>())
                .Select(x => new ReportChartEvidencePoint
                {
                    Axis = x.Axis,
                    Pressure = x.Pressure
                })
                .ToList();
            BuildCurvePreview();
        }

        public string Sample { get; }
        public string Station { get; }
        public string Signal { get; }
        public string Value { get; }
        public string Baseline { get; }
        public string MarkerText { get; }
        public Brush MarkerBrush { get; }
        public Brush AccentBrush { get; }
        public double? JumpAxis { get; }
        public double? JumpPressure { get; }
        public IList<ReportChartEvidencePoint> CurvePoints { get; }
        public PointCollection CurvePointCollection { get; private set; } = new PointCollection();
        public double MaxMarkerLeft { get; private set; }
        public double MaxMarkerTop { get; private set; }
        public double JumpMarkerLeft { get; private set; }
        public double JumpMarkerTop { get; private set; }
        public bool HasMaxMarker { get; private set; }
        public bool HasJumpMarker { get; private set; }
        public string AxisMinLabel { get; private set; } = string.Empty;
        public string AxisMaxLabel { get; private set; } = string.Empty;
        public string PressureMinLabel { get; private set; } = string.Empty;
        public string PressureMaxLabel { get; private set; } = string.Empty;
        public string CurveTitle { get; private set; } = string.Empty;
        public string CurveSummary { get; private set; } = string.Empty;
        public string JumpText { get; private set; } = string.Empty;
        public bool HasMarkerText => !string.IsNullOrWhiteSpace(MarkerText);
        public bool HasCurve => CurvePoints != null && CurvePoints.Count >= 2;
        public bool HasJumpText => !string.IsNullOrWhiteSpace(JumpText);

        private void BuildCurvePreview()
        {
            var points = (CurvePoints ?? new List<ReportChartEvidencePoint>())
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

            if (JumpAxis.HasValue && JumpPressure.HasValue)
            {
                var jump = MapPoint(JumpAxis.Value, JumpPressure.Value, axisMin, axisMax, pressureMin, pressureMax);
                JumpMarkerLeft = jump.X - 5;
                JumpMarkerTop = jump.Y - 5;
                HasJumpMarker = true;
                JumpText = "跳变点 " + FormatChartNumber(JumpAxis.Value) + " / " + FormatChartNumber(JumpPressure.Value);
            }

            CurveTitle = "样本曲线 · " + Sample;
            CurveSummary = string.Join("；", new[] { Station, Signal, Value, Baseline }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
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

    public sealed class ProcessAnalysisEvidenceBarViewItem
    {
        public ProcessAnalysisEvidenceBarViewItem(
            string label,
            string valueText,
            string metaText,
            string badgeText,
            double height,
            Brush fill)
        {
            Label = label ?? string.Empty;
            ValueText = valueText ?? string.Empty;
            MetaText = metaText ?? string.Empty;
            BadgeText = badgeText ?? string.Empty;
            Height = height;
            Fill = fill ?? Brushes.Transparent;
        }

        public string Label { get; }
        public string ValueText { get; }
        public string MetaText { get; }
        public string BadgeText { get; }
        public double Height { get; }
        public Brush Fill { get; }
        public bool HasMetaText => !string.IsNullOrWhiteSpace(MetaText);
        public bool HasBadgeText => !string.IsNullOrWhiteSpace(BadgeText);
    }

    public sealed class ProcessAnalysisEvidencePieSliceViewItem
    {
        public ProcessAnalysisEvidencePieSliceViewItem(
            string label,
            string valueText,
            string percentText,
            Brush fill,
            Geometry geometry)
        {
            Label = label ?? string.Empty;
            ValueText = valueText ?? string.Empty;
            PercentText = percentText ?? string.Empty;
            Fill = fill ?? Brushes.Transparent;
            Geometry = geometry ?? new PathGeometry();
        }

        public string Label { get; }
        public string ValueText { get; }
        public string PercentText { get; }
        public Brush Fill { get; }
        public Geometry Geometry { get; }
    }

    internal static class ProcessAnalysisDetailBrushes
    {
        public static Brush Resolve(string text)
        {
            text = text ?? string.Empty;
            if (ContainsAny(text, "异常", "风险", "升高", "高关注", "失败"))
                return CreateBrush("#DC2626");
            if (ContainsAny(text, "建议", "排查", "复核", "下一步", "查看"))
                return CreateBrush("#F59E0B");
            if (ContainsAny(text, "压力", "跳变", "曲线"))
                return CreateBrush("#14B8A6");
            if (ContainsAny(text, "样本", "数量", "日期", "窗口"))
                return CreateBrush("#2563EB");
            if (ContainsAny(text, "稳定", "正常"))
                return CreateBrush("#10B981");

            return CreateBrush("#475569");
        }

        public static Brush MakeSoftBrush(Brush brush, double opacity)
        {
            var solid = brush as SolidColorBrush;
            var color = solid?.Color ?? Color.FromRgb(71, 85, 105);
            var alpha = (byte)Math.Max(0, Math.Min(255, opacity * 255));
            return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        }

        public static bool ContainsAny(string text, params string[] keys)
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

        private static Brush CreateBrush(string color)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        }
    }
}
