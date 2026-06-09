using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using EW_Assistant.Domain.MachineStates;
using EW_Assistant.Services.MachineStates;
using EW_Assistant.Services.Reports;
using EW_Assistant.ViewModels;
using EW_Assistant.Views.Reports;
using Microsoft.Win32;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using System.Windows.Input;
using System.Windows.Media;

namespace EW_Assistant.Views.MachineStates
{
    /// <summary>
    /// 机台状态分析入口页。
    /// </summary>
    public partial class MachineStateAnalysisView : UserControl
    {
        private static readonly SKTypeface FontCjk = ResolveCjkTypeface();
        private static readonly SKColor ColorRunning = new SKColor(0x16, 0xA3, 0x4A);
        private static readonly SKColor ColorIdle = new SKColor(0x25, 0x63, 0xEB);
        private static readonly SKColor ColorAbnormal = new SKColor(0xDC, 0x26, 0x26);
        private static readonly SKColor ColorPlanned = new SKColor(0xF5, 0x9E, 0x0B);
        private static readonly SKColor ColorMaintenance = new SKColor(0x0D, 0x94, 0x88);
        private static readonly SKColor ColorUnknown = new SKColor(0x94, 0xA3, 0xB8);
        private static readonly SKColor ColorGrid = new SKColor(0xE5, 0xE7, 0xEB);
        private static readonly SKColor ColorAxis = new SKColor(0xD1, 0xD5, 0xDB);
        private static readonly SKColor ColorText = new SKColor(0x37, 0x41, 0x51);
        private static readonly SKColor ColorMuted = new SKColor(0x6B, 0x72, 0x80);
        private static readonly SKColor ColorTrack = new SKColor(0xF1, 0xF5, 0xF9);
        private const string ChartStatusShare = "statusShare";
        private const string ChartHourTrend = "hourTrend";
        private const string ChartTopErrors = "topErrors";
        private const string ChartTopEntities = "topEntities";

        private readonly MachineStateAnalysisViewModel _viewModel;
        private readonly Dictionary<string, SKImageInfo> _chartInfos = new Dictionary<string, SKImageInfo>();
        private readonly Dictionary<string, List<MachineStateChartHit>> _chartHits = new Dictionary<string, List<MachineStateChartHit>>();
        private MachineStateChartHit _hoverHit;
        private MachineStateChartHit _selectedHit;

        public MachineStateAnalysisView()
        {
            InitializeComponent();
            _viewModel = new MachineStateAnalysisViewModel();
            DataContext = _viewModel;
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            Unloaded += MachineStateAnalysisView_Unloaded;
        }

        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MachineStateAnalysisViewModel.CurrentData))
            {
                _hoverHit = null;
                _selectedHit = null;
                HideChartTooltip();
                InvalidateCharts();
            }
        }

        private void MachineStateAnalysisView_Unloaded(object sender, RoutedEventArgs e)
        {
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }

        private void ChooseCsvButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "选择 MACHINESTATE CSV",
                Filter = "CSV 文件 (*.csv)|*.csv|所有文件 (*.*)|*.*",
                Multiselect = false
            };

            if (dialog.ShowDialog() == true)
            {
                _viewModel.SelectCsvFile(dialog.FileName);
            }
        }

        private async void GenerateButton_Click(object sender, RoutedEventArgs e)
        {
            await _viewModel.GenerateAsync();
            InvalidateCharts();
            MainWindow.PostProgramInfo(_viewModel.StatusText, "info");
        }

        private async void RegenerateAiButton_Click(object sender, RoutedEventArgs e)
        {
            await _viewModel.RegenerateAiAsync();
            InvalidateCharts();
            MainWindow.PostProgramInfo(_viewModel.StatusText, "info");
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            var info = _viewModel.SelectedReport;
            if (info == null)
            {
                MessageBox.Show("请选择要导出的状态分析报告。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dialog = new SaveFileDialog
            {
                Title = "导出状态分析报告",
                Filter = "PDF 文件 (*.pdf)|*.pdf|Markdown 文件 (*.md)|*.md|纯文本文件 (*.txt)|*.txt",
                FilterIndex = 1,
                FileName = BuildDefaultExportFileName(info),
                DefaultExt = ".pdf",
                AddExtension = true
            };

            if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FileName))
            {
                return;
            }

            string error;
            var format = ResolveExportFormat(dialog.FilterIndex, dialog.FileName);
            var targetPath = EnsureExportExtension(dialog.FileName, format);
            if (!string.Equals(targetPath, dialog.FileName, StringComparison.OrdinalIgnoreCase) && File.Exists(targetPath))
            {
                var overwrite = MessageBox.Show(
                    "目标文件已存在，是否覆盖？\n" + targetPath,
                    "导出状态分析报告",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (overwrite != MessageBoxResult.Yes)
                {
                    return;
                }
            }

            if (_viewModel.TryExportSelected(targetPath, format, out error))
            {
                MainWindow.PostProgramInfo("状态分析报告已导出：" + targetPath, "ok");
            }
            else
            {
                MainWindow.PostProgramInfo("状态分析报告导出失败：" + error, "error");
                MessageBox.Show("导出失败：" + error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static MachineStateExportFormat ResolveExportFormat(int filterIndex, string fileName)
        {
            if (filterIndex == 1)
            {
                return MachineStateExportFormat.Pdf;
            }

            if (filterIndex == 2)
            {
                return MachineStateExportFormat.Markdown;
            }

            if (filterIndex == 3)
            {
                return MachineStateExportFormat.Text;
            }

            var extension = Path.GetExtension(fileName) ?? string.Empty;
            if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return MachineStateExportFormat.Pdf;
            }

            return extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)
                ? MachineStateExportFormat.Text
                : MachineStateExportFormat.Markdown;
        }

        private static string EnsureExportExtension(string fileName, MachineStateExportFormat format)
        {
            var extension = ".md";
            if (format == MachineStateExportFormat.Pdf)
            {
                extension = ".pdf";
            }
            else if (format == MachineStateExportFormat.Text)
            {
                extension = ".txt";
            }

            return Path.ChangeExtension(fileName, extension);
        }

        private static string BuildDefaultExportFileName(MachineStateReportInfo info)
        {
            var baseName = Path.GetFileNameWithoutExtension(info?.FileName);
            if (string.IsNullOrWhiteSpace(baseName))
            {
                baseName = "MachineState";
            }

            return baseName + ".pdf";
        }

        private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
        {
            var info = _viewModel.SelectedReport;
            if (info == null || string.IsNullOrWhiteSpace(info.FilePath) || !File.Exists(info.FilePath))
            {
                MessageBox.Show("请选择有效的状态分析报告。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                Process.Start("explorer.exe", "/select,\"" + info.FilePath + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开目录失败：" + ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void InvalidateCharts()
        {
            SkStatusShare?.InvalidateVisual();
            SkHourTrend?.InvalidateVisual();
            SkTopErrors?.InvalidateVisual();
            SkTopEntities?.InvalidateVisual();
        }

        private void ChartCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            var element = sender as SKElement;
            if (element == null)
            {
                return;
            }

            var point = e.GetPosition(element);
            var hit = ResolveChartHit(element, point);
            if (!SameHit(_hoverHit, hit))
            {
                _hoverHit = hit;
                InvalidateCharts();
            }

            if (hit == null)
            {
                element.Cursor = Cursors.Arrow;
                HideChartTooltip();
                return;
            }

            element.Cursor = Cursors.Hand;
            ShowChartTooltip(element, point, hit.Tooltip);
        }

        private void ChartCanvas_MouseLeave(object sender, MouseEventArgs e)
        {
            var element = sender as SKElement;
            if (element != null)
            {
                element.Cursor = Cursors.Arrow;
            }

            if (_hoverHit != null)
            {
                _hoverHit = null;
                InvalidateCharts();
            }

            HideChartTooltip();
        }

        private void ChartCanvas_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            var element = sender as SKElement;
            if (element == null)
            {
                return;
            }

            var hit = ResolveChartHit(element, e.GetPosition(element));
            if (hit == null || hit.DataPoint == null)
            {
                return;
            }

            _selectedHit = hit;
            HideChartTooltip();
            InvalidateCharts();

            var owner = Window.GetWindow(this);
            var window = new ReportChartDrilldownWindow("状态分析", hit.DataPoint, ResolveElementScreenBounds(element));
            if (owner != null)
            {
                window.Owner = owner;
            }

            window.ShowDialog();
            e.Handled = true;
        }

        private static Rect? ResolveElementScreenBounds(FrameworkElement element)
        {
            if (element == null)
                return null;

            var width = element.ActualWidth;
            var height = element.ActualHeight;
            if (width <= 0 || height <= 0
                || double.IsNaN(width) || double.IsInfinity(width)
                || double.IsNaN(height) || double.IsInfinity(height))
                return null;

            return new Rect(element.PointToScreen(new Point(0, 0)), new Size(width, height));
        }

        private void NestedScrollRegion_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (RootScrollViewer == null)
            {
                return;
            }

            HideChartTooltip();
            RootScrollViewer.ScrollToVerticalOffset(RootScrollViewer.VerticalOffset - e.Delta);
            e.Handled = true;
        }

        private void ScrollableRegion_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var source = sender as DependencyObject;
            var innerScrollViewer = source as ScrollViewer ?? FindDescendant<ScrollViewer>(source);
            if (innerScrollViewer != null && innerScrollViewer.ScrollableHeight > 0d)
            {
                var scrollingUp = e.Delta > 0;
                var canScrollInside = scrollingUp
                    ? innerScrollViewer.VerticalOffset > 0d
                    : innerScrollViewer.VerticalOffset < innerScrollViewer.ScrollableHeight;
                if (canScrollInside)
                {
                    return;
                }
            }

            NestedScrollRegion_PreviewMouseWheel(sender, e);
        }

        private static T FindDescendant<T>(DependencyObject source) where T : DependencyObject
        {
            if (source == null)
            {
                return null;
            }

            var count = VisualTreeHelper.GetChildrenCount(source);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(source, i);
                var typed = child as T;
                if (typed != null)
                {
                    return typed;
                }

                var nested = FindDescendant<T>(child);
                if (nested != null)
                {
                    return nested;
                }
            }

            return null;
        }

        private void SkStatusShare_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            SetChartInfo(ChartStatusShare, e.Info);
            var hits = new List<MachineStateChartHit>();
            var canvas = e.Surface.Canvas;
            var info = e.Info;
            canvas.Clear(SKColors.White);

            var data = _viewModel.CurrentData;
            if (data == null || data.TotalObservedSeconds <= 0d)
            {
                RegisterChartHits(ChartStatusShare, hits);
                DrawEmpty(canvas, info, "导入 CSV 后显示状态占比");
                return;
            }

            var slices = BuildStatusSlices(data).Where(s => s.Seconds > 0.5d).ToList();
            if (slices.Count == 0)
            {
                RegisterChartHits(ChartStatusShare, hits);
                DrawEmpty(canvas, info, "暂无状态占比数据");
                return;
            }

            float pad = 14f;
            var area = new SKRect(pad, pad, info.Width - pad, info.Height - pad);
            if (area.Width <= 10f || area.Height <= 10f)
            {
                RegisterChartHits(ChartStatusShare, hits);
                return;
            }

            float legendWidth = Math.Min(240f, Math.Max(160f, area.Width * 0.42f));
            float donutAreaWidth = Math.Max(120f, area.Width - legendWidth - 20f);
            float diameter = Math.Min(area.Height - 34f, donutAreaWidth - 34f);
            diameter *= 0.88f;
            if (diameter < 90f)
            {
                legendWidth = 0f;
                donutAreaWidth = area.Width;
                diameter = Math.Min(area.Height - 34f, donutAreaWidth - 34f) * 0.88f;
            }

            float cx = area.Left + donutAreaWidth / 2f - 4f;
            float cy = area.MidY;
            float stroke = Math.Max(18f, diameter * 0.16f);
            var rect = new SKRect(cx - diameter / 2f, cy - diameter / 2f, cx + diameter / 2f, cy + diameter / 2f);

            using (var paint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = stroke, IsAntialias = true, StrokeCap = SKStrokeCap.Butt })
            {
                float start = -90f;
                for (int i = 0; i < slices.Count; i++)
                {
                    var slice = slices[i];
                    var sweep = (float)(slice.Seconds / data.TotalObservedSeconds * 360d);
                    if (sweep <= 0f)
                    {
                        continue;
                    }

                    hits.Add(new MachineStateChartHit
                    {
                        ChartId = ChartStatusShare,
                        Index = i,
                        DataPoint = BuildStatusDataPoint(slice, data),
                        Tooltip = BuildStatusTooltip(slice, data),
                        IsDonut = true,
                        CenterX = cx,
                        CenterY = cy,
                        InnerRadius = diameter / 2f - stroke / 2f - 4f,
                        OuterRadius = diameter / 2f + stroke / 2f + 6f,
                        StartAngle = start,
                        SweepAngle = sweep
                    });

                    var active = IsActiveHit(ChartStatusShare, i);
                    paint.StrokeWidth = active ? stroke + 7f : stroke;
                    paint.Color = active ? slice.Color : WithAlpha(slice.Color, 218);
                    canvas.DrawArc(rect, start, sweep, false, paint);
                    start += sweep;
                }
            }

            using (var title = CreateTextPaint(15f, ColorMuted, false))
            using (var value = CreateTextPaint(32f, new SKColor(0x11, 0x18, 0x27), true))
            using (var sub = CreateTextPaint(13f, ColorMuted, false))
            {
                DrawCenteredText(canvas, "运行率", cx, cy - 28f, title);
                DrawCenteredText(canvas, FormatPercent(data.RunningRate), cx, cy + 8f, value);
                DrawCenteredText(canvas, "总观测 " + FormatDuration(data.TotalObservedSeconds), cx, cy + 34f, sub);
            }

            if (legendWidth <= 0f)
            {
                RegisterChartHits(ChartStatusShare, hits);
                return;
            }

            float lx = area.Right - legendWidth + 8f;
            float ly = area.Top + 18f;
            using (var label = CreateTextPaint(13f, ColorText, true))
            using (var meta = CreateTextPaint(12f, ColorMuted, false))
            using (var swatch = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill })
            {
                for (int i = 0; i < slices.Count; i++)
                {
                    var slice = slices[i];
                    var legendBounds = new SKRect(lx, ly - 14f, area.Right - 4f, ly + 27f);
                    hits.Add(new MachineStateChartHit
                    {
                        ChartId = ChartStatusShare,
                        Index = i,
                        Bounds = legendBounds,
                        DataPoint = BuildStatusDataPoint(slice, data),
                        Tooltip = BuildStatusTooltip(slice, data)
                    });

                    if (IsActiveHit(ChartStatusShare, i))
                    {
                        using (var bg = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill, IsAntialias = true })
                        {
                            canvas.DrawRoundRect(legendBounds, 8f, 8f, bg);
                        }
                    }

                    swatch.Color = slice.Color;
                    canvas.DrawRoundRect(new SKRect(lx, ly - 9f, lx + 11f, ly + 2f), 3f, 3f, swatch);
                    canvas.DrawText(slice.Name, lx + 18f, ly, label);
                    var text = FormatDuration(slice.Seconds) + " · " + FormatPercent(slice.Seconds / data.TotalObservedSeconds);
                    canvas.DrawText(text, lx + 18f, ly + 18f, meta);
                    ly += 43f;
                }
            }

            RegisterChartHits(ChartStatusShare, hits);
        }

        private void SkHourTrend_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            SetChartInfo(ChartHourTrend, e.Info);
            var hits = new List<MachineStateChartHit>();
            var canvas = e.Surface.Canvas;
            var info = e.Info;
            canvas.Clear(SKColors.White);

            var data = _viewModel.CurrentData;
            var hourly = data == null || data.Hourly == null
                ? new List<MachineStateHourStat>()
                : data.Hourly.Where(h => h.TotalSeconds > 0.5d).OrderBy(h => h.Hour).ToList();

            if (hourly.Count == 0)
            {
                RegisterChartHits(ChartHourTrend, hits);
                DrawEmpty(canvas, info, "导入 CSV 后显示小时趋势");
                return;
            }

            float left = 48f;
            float right = 18f;
            float top = 30f;
            float bottom = 38f;
            var chart = new SKRect(left, top, info.Width - right, info.Height - bottom);
            if (chart.Width <= 20f || chart.Height <= 20f)
            {
                RegisterChartHits(ChartHourTrend, hits);
                return;
            }

            using (var grid = new SKPaint { Color = ColorGrid, StrokeWidth = 1f, Style = SKPaintStyle.Stroke, IsAntialias = true })
            using (var axis = new SKPaint { Color = ColorAxis, StrokeWidth = 1f, Style = SKPaintStyle.Stroke, IsAntialias = true })
            using (var txt = CreateTextPaint(11f, ColorMuted, false))
            {
                for (int i = 0; i <= 4; i++)
                {
                    float y = chart.Top + chart.Height * i / 4f;
                    canvas.DrawLine(chart.Left, y, chart.Right, y, grid);
                    string label = (100 - i * 25).ToString() + "%";
                    DrawRightText(canvas, label, chart.Left - 8f, y + 4f, txt);
                }

                canvas.DrawLine(chart.Left, chart.Bottom, chart.Right, chart.Bottom, axis);
                canvas.DrawLine(chart.Left, chart.Top, chart.Left, chart.Bottom, axis);
            }

            DrawCompactLegend(canvas, chart.Left, 16f, new[]
            {
                new ChartSlice("运行", 1d, ColorRunning),
                new ChartSlice("待机", 1d, ColorIdle),
                new ChartSlice("异常", 1d, ColorAbnormal),
                new ChartSlice("计划", 1d, ColorPlanned),
                new ChartSlice("维护", 1d, ColorMaintenance)
            });

            float slot = chart.Width / hourly.Count;
            float barWidth = Math.Max(3f, Math.Min(18f, slot * 0.72f));
            using (var activeBg = new SKPaint { Color = new SKColor(0xE0, 0xF2, 0xFE, 110), Style = SKPaintStyle.Fill, IsAntialias = true })
            {
                for (int i = 0; i < hourly.Count; i++)
                {
                    var x1 = chart.Left + slot * i;
                    var x2 = x1 + slot;
                    hits.Add(new MachineStateChartHit
                    {
                        ChartId = ChartHourTrend,
                        Index = i,
                        Bounds = new SKRect(x1, chart.Top - 4f, x2, chart.Bottom + 26f),
                        DataPoint = BuildHourDataPoint(hourly[i]),
                        Tooltip = BuildHourTooltip(hourly[i])
                    });

                    if (IsActiveHit(ChartHourTrend, i))
                    {
                        canvas.DrawRoundRect(new SKRect(x1 + 1f, chart.Top, x2 - 1f, chart.Bottom), 6f, 6f, activeBg);
                    }
                }
            }

            using (var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true })
            using (var label = CreateTextPaint(11f, ColorMuted, false))
            {
                for (int i = 0; i < hourly.Count; i++)
                {
                    var h = hourly[i];
                    float x = chart.Left + slot * i + slot / 2f;
                    float yBottom = chart.Bottom;
                    DrawStackSegment(canvas, fill, x, barWidth, ref yBottom, chart.Height, h.RunningSeconds, h.TotalSeconds, ColorRunning);
                    DrawStackSegment(canvas, fill, x, barWidth, ref yBottom, chart.Height, h.IdleSeconds, h.TotalSeconds, ColorIdle);
                    DrawStackSegment(canvas, fill, x, barWidth, ref yBottom, chart.Height, h.AbnormalSeconds, h.TotalSeconds, ColorAbnormal);
                    DrawStackSegment(canvas, fill, x, barWidth, ref yBottom, chart.Height, h.PlannedDowntimeSeconds, h.TotalSeconds, ColorPlanned);
                    DrawStackSegment(canvas, fill, x, barWidth, ref yBottom, chart.Height, h.MaintenanceSeconds, h.TotalSeconds, ColorMaintenance);
                    DrawStackSegment(canvas, fill, x, barWidth, ref yBottom, chart.Height, h.UnknownSeconds, h.TotalSeconds, ColorUnknown);
                }

                int labelStep = Math.Max(1, (int)Math.Ceiling(hourly.Count / 8d));
                for (int i = 0; i < hourly.Count; i += labelStep)
                {
                    float x = chart.Left + slot * i + slot / 2f;
                    string text = hourly[i].Hour.ToString(hourly.Count > 24 ? "MM-dd HH" : "HH:00");
                    DrawCenteredText(canvas, text, x, chart.Bottom + 18f, label);
                }
            }

            using (var line = new SKPaint { Color = new SKColor(0x0F, 0x76, 0x5E), StrokeWidth = 2.5f, Style = SKPaintStyle.Stroke, IsAntialias = true })
            using (var dot = new SKPaint { Color = new SKColor(0x0F, 0x76, 0x5E), Style = SKPaintStyle.Fill, IsAntialias = true })
            using (var path = new SKPath())
            {
                bool hasPoint = false;
                for (int i = 0; i < hourly.Count; i++)
                {
                    var h = hourly[i];
                    if (h.TotalSeconds <= 0d)
                    {
                        continue;
                    }

                    float x = chart.Left + slot * i + slot / 2f;
                    float y = chart.Bottom - (float)(Clamp01(h.RunningSeconds / h.TotalSeconds) * chart.Height);
                    if (!hasPoint)
                    {
                        path.MoveTo(x, y);
                        hasPoint = true;
                    }
                    else
                    {
                        path.LineTo(x, y);
                    }
                }

                if (hasPoint)
                {
                    canvas.DrawPath(path, line);
                    int dotStep = Math.Max(1, (int)Math.Ceiling(hourly.Count / 24d));
                    for (int i = 0; i < hourly.Count; i += dotStep)
                    {
                        var h = hourly[i];
                        if (h.TotalSeconds <= 0d)
                        {
                            continue;
                        }

                        float x = chart.Left + slot * i + slot / 2f;
                        float y = chart.Bottom - (float)(Clamp01(h.RunningSeconds / h.TotalSeconds) * chart.Height);
                        canvas.DrawCircle(x, y, 3.2f, dot);
                    }
                }
            }

            RegisterChartHits(ChartHourTrend, hits);
        }

        private void SkTopErrors_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            SetChartInfo(ChartTopErrors, e.Info);
            var hits = new List<MachineStateChartHit>();
            var canvas = e.Surface.Canvas;
            var info = e.Info;
            canvas.Clear(SKColors.White);

            var data = _viewModel.CurrentData;
            var rows = data == null || data.TopErrors == null
                ? new List<MachineStateErrorSummary>()
                : data.TopErrors.Where(x => x.DurationSeconds > 0.5d).Take(8).ToList();

            if (rows.Count == 0)
            {
                RegisterChartHits(ChartTopErrors, hits);
                DrawEmpty(canvas, info, "暂无异常/停机数据");
                return;
            }

            float left = 12f;
            float right = 12f;
            float top = 8f;
            float bottom = 10f;
            var area = new SKRect(left, top, info.Width - right, info.Height - bottom);
            DrawHorizontalDurationBars(
                canvas,
                area,
                rows,
                rows.Max(r => r.DurationSeconds),
                r => r.ErrorMessage,
                r => FormatDuration(r.DurationSeconds) + " · " + r.Count + " 次",
                r => ResolveCategoryColor(r.Category),
                r => r.DurationSeconds,
                ChartTopErrors,
                hits,
                r => BuildErrorDataPoint(r, data),
                r => BuildErrorTooltip(r, data));
            RegisterChartHits(ChartTopErrors, hits);
        }

        private void SkTopEntities_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            SetChartInfo(ChartTopEntities, e.Info);
            var hits = new List<MachineStateChartHit>();
            var canvas = e.Surface.Canvas;
            var info = e.Info;
            canvas.Clear(SKColors.White);

            var data = _viewModel.CurrentData;
            var rows = data == null || data.TopEntities == null
                ? new List<MachineStateTargetSummary>()
                : data.TopEntities.Where(x => x.DowntimeSeconds > 0.5d).Take(8).ToList();

            if (rows.Count == 0)
            {
                RegisterChartHits(ChartTopEntities, hits);
                DrawEmpty(canvas, info, "暂无机台停机数据");
                return;
            }

            DrawCompactLegend(canvas, 12f, 16f, new[]
            {
                new ChartSlice("异常", 1d, ColorAbnormal),
                new ChartSlice("计划", 1d, ColorPlanned),
                new ChartSlice("维护", 1d, ColorMaintenance)
            });

            float left = 12f;
            float right = 12f;
            float top = 32f;
            float bottom = 10f;
            var area = new SKRect(left, top, info.Width - right, info.Height - bottom);
            var max = rows.Max(r => r.DowntimeSeconds);

            using (var label = CreateTextPaint(12f, ColorText, true))
            using (var meta = CreateTextPaint(12f, ColorMuted, false))
            using (var activeBg = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill, IsAntialias = true })
            using (var track = new SKPaint { Color = ColorTrack, Style = SKPaintStyle.Fill, IsAntialias = true })
            using (var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true })
            {
                float labelWidth = Math.Min(260f, Math.Max(150f, area.Width * 0.44f));
                float valueWidth = 88f;
                float barLeft = area.Left + labelWidth;
                float barRight = area.Right - valueWidth;
                float fullWidth = Math.Max(20f, barRight - barLeft);
                float rowHeight = area.Height / rows.Count;
                float barHeight = Math.Min(15f, Math.Max(9f, rowHeight * 0.28f));

                for (int i = 0; i < rows.Count; i++)
                {
                    var item = rows[i];
                    float rowTop = area.Top + i * rowHeight;
                    float y = rowTop + rowHeight * 0.54f;
                    var hitBounds = new SKRect(area.Left, rowTop + 2f, area.Right, rowTop + rowHeight - 2f);
                    hits.Add(new MachineStateChartHit
                    {
                        ChartId = ChartTopEntities,
                        Index = i,
                        Bounds = hitBounds,
                        DataPoint = BuildEntityDataPoint(item, data),
                        Tooltip = BuildEntityTooltip(item)
                    });

                    if (IsActiveHit(ChartTopEntities, i))
                    {
                        canvas.DrawRoundRect(hitBounds, 8f, 8f, activeBg);
                    }

                    string name = EllipsisFit(item.Name ?? string.Empty, label, labelWidth - 10f);
                    canvas.DrawText(name, area.Left, y + 4f, label);

                    var trackRect = new SKRect(barLeft, y - barHeight / 2f, barRight, y + barHeight / 2f);
                    canvas.DrawRoundRect(trackRect, barHeight / 2f, barHeight / 2f, track);

                    float width = max > 0d ? (float)(item.DowntimeSeconds / max * fullWidth) : 0f;
                    float cursor = barLeft;
                    DrawEntitySegment(canvas, fill, cursor, ref cursor, y, barHeight, width, item.AbnormalSeconds, item.DowntimeSeconds, ColorAbnormal);
                    DrawEntitySegment(canvas, fill, cursor, ref cursor, y, barHeight, width, item.PlannedDowntimeSeconds, item.DowntimeSeconds, ColorPlanned);
                    DrawEntitySegment(canvas, fill, cursor, ref cursor, y, barHeight, width, item.MaintenanceSeconds, item.DowntimeSeconds, ColorMaintenance);

                    DrawRightText(canvas, FormatDuration(item.DowntimeSeconds), area.Right, y + 4f, meta);
                }
            }

            RegisterChartHits(ChartTopEntities, hits);
        }

        private void DrawHorizontalDurationBars<T>(
            SKCanvas canvas,
            SKRect area,
            IList<T> rows,
            double maxValue,
            Func<T, string> labelSelector,
            Func<T, string> valueSelector,
            Func<T, SKColor> colorSelector,
            Func<T, double> valueSelectorRaw,
            string chartId,
            IList<MachineStateChartHit> hits,
            Func<T, ReportChartDataPoint> dataPointSelector,
            Func<T, string> tooltipSelector)
        {
            using (var label = CreateTextPaint(12f, ColorText, true))
            using (var meta = CreateTextPaint(12f, ColorMuted, false))
            using (var activeBg = new SKPaint { Color = new SKColor(0xF8, 0xFA, 0xFC), Style = SKPaintStyle.Fill, IsAntialias = true })
            using (var track = new SKPaint { Color = ColorTrack, Style = SKPaintStyle.Fill, IsAntialias = true })
            using (var fill = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true })
            {
                float labelWidth = Math.Min(220f, Math.Max(140f, area.Width * 0.38f));
                float valueWidth = 128f;
                float barLeft = area.Left + labelWidth;
                float barRight = area.Right - valueWidth;
                float fullWidth = Math.Max(20f, barRight - barLeft);
                float rowHeight = area.Height / rows.Count;
                float barHeight = Math.Min(18f, Math.Max(10f, rowHeight * 0.34f));

                for (int i = 0; i < rows.Count; i++)
                {
                    var item = rows[i];
                    float rowTop = area.Top + i * rowHeight;
                    float y = rowTop + rowHeight * 0.55f;
                    var hitBounds = new SKRect(area.Left, rowTop + 2f, area.Right, rowTop + rowHeight - 2f);
                    if (hits != null)
                    {
                        hits.Add(new MachineStateChartHit
                        {
                            ChartId = chartId,
                            Index = i,
                            Bounds = hitBounds,
                            DataPoint = dataPointSelector == null ? null : dataPointSelector(item),
                            Tooltip = tooltipSelector == null ? string.Empty : tooltipSelector(item)
                        });
                    }

                    if (IsActiveHit(chartId, i))
                    {
                        canvas.DrawRoundRect(hitBounds, 8f, 8f, activeBg);
                    }

                    string name = EllipsisFit(labelSelector(item) ?? string.Empty, label, labelWidth - 10f);
                    canvas.DrawText(name, area.Left, y + 4f, label);

                    var trackRect = new SKRect(barLeft, y - barHeight / 2f, barRight, y + barHeight / 2f);
                    canvas.DrawRoundRect(trackRect, barHeight / 2f, barHeight / 2f, track);

                    var value = Math.Max(0d, valueSelectorRaw(item));
                    float width = maxValue > 0d ? (float)(value / maxValue * fullWidth) : 0f;
                    if (width > 0.5f)
                    {
                        fill.Color = colorSelector(item);
                        var barRect = new SKRect(barLeft, y - barHeight / 2f, barLeft + Math.Max(barHeight, width), y + barHeight / 2f);
                        if (barRect.Right > barRight)
                        {
                            barRect.Right = barRight;
                        }

                        canvas.DrawRoundRect(barRect, barHeight / 2f, barHeight / 2f, fill);
                    }

                    DrawRightText(canvas, valueSelector(item), area.Right, y + 4f, meta);
                }
            }
        }

        private void SetChartInfo(string chartId, SKImageInfo info)
        {
            _chartInfos[chartId] = info;
        }

        private void RegisterChartHits(string chartId, List<MachineStateChartHit> hits)
        {
            _chartHits[chartId] = hits ?? new List<MachineStateChartHit>();
        }

        private MachineStateChartHit ResolveChartHit(SKElement element, Point point)
        {
            var chartId = ResolveChartId(element);
            if (string.IsNullOrWhiteSpace(chartId))
            {
                return null;
            }

            SKImageInfo info;
            if (!_chartInfos.TryGetValue(chartId, out info) || info.Width <= 0 || info.Height <= 0 || element.ActualWidth <= 0d || element.ActualHeight <= 0d)
            {
                return null;
            }

            List<MachineStateChartHit> hits;
            if (!_chartHits.TryGetValue(chartId, out hits) || hits == null || hits.Count == 0)
            {
                return null;
            }

            var skPoint = new SKPoint(
                (float)(point.X * info.Width / element.ActualWidth),
                (float)(point.Y * info.Height / element.ActualHeight));

            for (int i = hits.Count - 1; i >= 0; i--)
            {
                if (hits[i] != null && hits[i].Contains(skPoint))
                {
                    return hits[i];
                }
            }

            return null;
        }

        private static string ResolveChartId(SKElement element)
        {
            if (element == null)
            {
                return string.Empty;
            }

            if (string.Equals(element.Name, "SkStatusShare", StringComparison.Ordinal))
            {
                return ChartStatusShare;
            }

            if (string.Equals(element.Name, "SkHourTrend", StringComparison.Ordinal))
            {
                return ChartHourTrend;
            }

            if (string.Equals(element.Name, "SkTopErrors", StringComparison.Ordinal))
            {
                return ChartTopErrors;
            }

            if (string.Equals(element.Name, "SkTopEntities", StringComparison.Ordinal))
            {
                return ChartTopEntities;
            }

            return string.Empty;
        }

        private bool IsActiveHit(string chartId, int index)
        {
            return IsSameKey(_hoverHit, chartId, index) || IsSameKey(_selectedHit, chartId, index);
        }

        private static bool SameHit(MachineStateChartHit left, MachineStateChartHit right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left == null || right == null)
            {
                return false;
            }

            return string.Equals(left.ChartId, right.ChartId, StringComparison.Ordinal) && left.Index == right.Index;
        }

        private static bool IsSameKey(MachineStateChartHit hit, string chartId, int index)
        {
            return hit != null &&
                   string.Equals(hit.ChartId, chartId, StringComparison.Ordinal) &&
                   hit.Index == index;
        }

        private void ShowChartTooltip(SKElement element, Point point, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                HideChartTooltip();
                return;
            }

            ChartTooltipTextBlock.Text = text;
            ChartTooltipPopup.PlacementTarget = element;
            ChartTooltipPopup.HorizontalOffset = point.X + 16d;
            ChartTooltipPopup.VerticalOffset = point.Y + 12d;
            ChartTooltipPopup.IsOpen = true;
        }

        private void HideChartTooltip()
        {
            if (ChartTooltipPopup != null)
            {
                ChartTooltipPopup.IsOpen = false;
            }
        }

        private ReportChartDataPoint BuildStatusDataPoint(ChartSlice slice, MachineStateAnalysisData data)
        {
            var table = new DataTable();
            table.Columns.Add("状态码");
            table.Columns.Add("状态");
            table.Columns.Add("类别");
            table.Columns.Add("次数");
            table.Columns.Add("时长");
            table.Columns.Add("占比");

            foreach (var item in (data.StateSummaries ?? new List<MachineStateStateSummary>())
                .Where(s => string.Equals(s.Category, slice.Name, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(s => s.DurationSeconds))
            {
                table.Rows.Add(item.StateCode, item.StateName, item.Category, item.Count, FormatDuration(item.DurationSeconds), FormatPercent(item.Rate));
            }

            if (table.Rows.Count == 0)
            {
                table.Rows.Add("-", slice.Name, slice.Name, "-", FormatDuration(slice.Seconds), FormatPercent(SafeRate(slice.Seconds, data.TotalObservedSeconds)));
            }

            return new ReportChartDataPoint
            {
                Label = slice.Name,
                DetailTitle = "状态占比详情",
                Summary = slice.Name + "累计 " + FormatDuration(slice.Seconds) + "，占总观测时长 " + FormatPercent(SafeRate(slice.Seconds, data.TotalObservedSeconds)) + "。",
                DetailTable = table,
                Metrics = new List<ReportChartMetricItem>
                {
                    CreateMetric("状态", slice.Name, slice.Color),
                    CreateMetric("累计时长", FormatDuration(slice.Seconds), slice.Color),
                    CreateMetric("占比", FormatPercent(SafeRate(slice.Seconds, data.TotalObservedSeconds)), slice.Color),
                    CreateMetric("总观测", FormatDuration(data.TotalObservedSeconds), ColorMuted)
                }
            };
        }

        private ReportChartDataPoint BuildHourDataPoint(MachineStateHourStat item)
        {
            var table = new DataTable();
            table.Columns.Add("状态");
            table.Columns.Add("时长");
            table.Columns.Add("占比");
            table.Rows.Add("运行", FormatDuration(item.RunningSeconds), FormatPercent(SafeRate(item.RunningSeconds, item.TotalSeconds)));
            table.Rows.Add("待机/空闲", FormatDuration(item.IdleSeconds), FormatPercent(SafeRate(item.IdleSeconds, item.TotalSeconds)));
            table.Rows.Add("异常/停机", FormatDuration(item.AbnormalSeconds), FormatPercent(SafeRate(item.AbnormalSeconds, item.TotalSeconds)));
            table.Rows.Add("计划停机", FormatDuration(item.PlannedDowntimeSeconds), FormatPercent(SafeRate(item.PlannedDowntimeSeconds, item.TotalSeconds)));
            table.Rows.Add("日常维护", FormatDuration(item.MaintenanceSeconds), FormatPercent(SafeRate(item.MaintenanceSeconds, item.TotalSeconds)));
            if (item.UnknownSeconds > 0.5d)
            {
                table.Rows.Add("未知", FormatDuration(item.UnknownSeconds), FormatPercent(SafeRate(item.UnknownSeconds, item.TotalSeconds)));
            }

            return new ReportChartDataPoint
            {
                Label = item.Hour.ToString("yyyy-MM-dd HH:00"),
                DetailTitle = "小时状态详情",
                Summary = item.Hour.ToString("yyyy-MM-dd HH:00") + " 的状态结构，运行率 " + FormatPercent(SafeRate(item.RunningSeconds, item.TotalSeconds)) + "。",
                DetailTable = table,
                Metrics = new List<ReportChartMetricItem>
                {
                    CreateMetric("小时", item.Hour.ToString("MM-dd HH:00"), ColorIdle),
                    CreateMetric("总时长", FormatDuration(item.TotalSeconds), ColorMuted),
                    CreateMetric("运行率", FormatPercent(SafeRate(item.RunningSeconds, item.TotalSeconds)), ColorRunning),
                    CreateMetric("异常停机率", FormatPercent(SafeRate(item.AbnormalSeconds, item.TotalSeconds)), ColorAbnormal)
                }
            };
        }

        private ReportChartDataPoint BuildErrorDataPoint(MachineStateErrorSummary item, MachineStateAnalysisData data)
        {
            var table = new DataTable();
            table.Columns.Add("异常信息");
            table.Columns.Add("错误码");
            table.Columns.Add("类别");
            table.Columns.Add("次数");
            table.Columns.Add("时长");
            table.Columns.Add("总占比");
            table.Rows.Add(item.ErrorMessage, item.ErrorCode, item.Category, item.Count, FormatDuration(item.DurationSeconds), FormatPercent(item.Rate));

            return new ReportChartDataPoint
            {
                Label = item.ErrorMessage,
                DetailTitle = "异常/停机详情",
                Summary = item.ErrorMessage + "累计 " + FormatDuration(item.DurationSeconds) + "，出现 " + item.Count + " 次。",
                DetailTable = table,
                Metrics = new List<ReportChartMetricItem>
                {
                    CreateMetric("类别", item.Category, ResolveCategoryColor(item.Category)),
                    CreateMetric("累计时长", FormatDuration(item.DurationSeconds), ResolveCategoryColor(item.Category)),
                    CreateMetric("次数", item.Count + " 次", ResolveCategoryColor(item.Category)),
                    CreateMetric("总占比", FormatPercent(SafeRate(item.DurationSeconds, data.TotalObservedSeconds)), ResolveCategoryColor(item.Category))
                }
            };
        }

        private ReportChartDataPoint BuildEntityDataPoint(MachineStateTargetSummary item, MachineStateAnalysisData data)
        {
            var table = new DataTable();
            table.Columns.Add("类别");
            table.Columns.Add("时长");
            table.Columns.Add("机台停机占比");
            table.Rows.Add("异常/停机", FormatDuration(item.AbnormalSeconds), FormatPercent(SafeRate(item.AbnormalSeconds, item.DowntimeSeconds)));
            table.Rows.Add("计划停机", FormatDuration(item.PlannedDowntimeSeconds), FormatPercent(SafeRate(item.PlannedDowntimeSeconds, item.DowntimeSeconds)));
            table.Rows.Add("日常维护", FormatDuration(item.MaintenanceSeconds), FormatPercent(SafeRate(item.MaintenanceSeconds, item.DowntimeSeconds)));

            return new ReportChartDataPoint
            {
                Label = item.Name,
                DetailTitle = "影响机台详情",
                Summary = item.Name + "累计停机相关时长 " + FormatDuration(item.DowntimeSeconds) + "，占总观测时长 " + FormatPercent(SafeRate(item.DowntimeSeconds, data.TotalObservedSeconds)) + "。",
                DetailTable = table,
                Metrics = new List<ReportChartMetricItem>
                {
                    CreateMetric("机台", item.Name, ColorIdle),
                    CreateMetric("停机时长", FormatDuration(item.DowntimeSeconds), ColorAbnormal),
                    CreateMetric("异常", FormatDuration(item.AbnormalSeconds), ColorAbnormal),
                    CreateMetric("计划", FormatDuration(item.PlannedDowntimeSeconds), ColorPlanned),
                    CreateMetric("维护", FormatDuration(item.MaintenanceSeconds), ColorMaintenance)
                }
            };
        }

        private static string BuildStatusTooltip(ChartSlice slice, MachineStateAnalysisData data)
        {
            return slice.Name + Environment.NewLine +
                   "时长：" + FormatDuration(slice.Seconds) + Environment.NewLine +
                   "占比：" + FormatPercent(SafeRate(slice.Seconds, data.TotalObservedSeconds)) + Environment.NewLine +
                   "单击查看详情";
        }

        private static string BuildHourTooltip(MachineStateHourStat item)
        {
            return item.Hour.ToString("MM-dd HH:00") + Environment.NewLine +
                   "运行率：" + FormatPercent(SafeRate(item.RunningSeconds, item.TotalSeconds)) + Environment.NewLine +
                   "异常：" + FormatDuration(item.AbnormalSeconds) + Environment.NewLine +
                   "单击查看详情";
        }

        private static string BuildErrorTooltip(MachineStateErrorSummary item, MachineStateAnalysisData data)
        {
            return item.ErrorMessage + Environment.NewLine +
                   "时长：" + FormatDuration(item.DurationSeconds) + Environment.NewLine +
                   "次数：" + item.Count + " 次" + Environment.NewLine +
                   "总占比：" + FormatPercent(SafeRate(item.DurationSeconds, data.TotalObservedSeconds)) + Environment.NewLine +
                   "单击查看详情";
        }

        private static string BuildEntityTooltip(MachineStateTargetSummary item)
        {
            return item.Name + Environment.NewLine +
                   "停机时长：" + FormatDuration(item.DowntimeSeconds) + Environment.NewLine +
                   "异常：" + FormatDuration(item.AbnormalSeconds) + Environment.NewLine +
                   "计划：" + FormatDuration(item.PlannedDowntimeSeconds) + Environment.NewLine +
                   "单击查看详情";
        }

        private static ReportChartMetricItem CreateMetric(string name, string value, SKColor color)
        {
            return new ReportChartMetricItem
            {
                Name = name,
                Value = value,
                AccentBrush = ToBrush(color)
            };
        }

        private static SolidColorBrush ToBrush(SKColor color)
        {
            var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(color.Red, color.Green, color.Blue));
            brush.Freeze();
            return brush;
        }

        private static void DrawStackSegment(SKCanvas canvas, SKPaint paint, float x, float width, ref float yBottom, float chartHeight, double value, double total, SKColor color)
        {
            if (value <= 0d || total <= 0d)
            {
                return;
            }

            var height = (float)(value / total * chartHeight);
            if (height < 0.5f)
            {
                return;
            }

            paint.Color = color;
            var rect = new SKRect(x - width / 2f, yBottom - height, x + width / 2f, yBottom);
            canvas.DrawRect(rect, paint);
            yBottom -= height;
        }

        private static void DrawEntitySegment(SKCanvas canvas, SKPaint paint, float segmentLeft, ref float cursor, float y, float barHeight, float totalWidth, double value, double total, SKColor color)
        {
            if (value <= 0d || total <= 0d || totalWidth <= 0.5f)
            {
                return;
            }

            var width = (float)(value / total * totalWidth);
            if (width < 0.5f)
            {
                return;
            }

            paint.Color = color;
            var rect = new SKRect(segmentLeft, y - barHeight / 2f, segmentLeft + width, y + barHeight / 2f);
            canvas.DrawRect(rect, paint);
            cursor = segmentLeft + width;
        }

        private static void DrawCompactLegend(SKCanvas canvas, float x, float y, IEnumerable<ChartSlice> slices)
        {
            using (var swatch = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true })
            using (var text = CreateTextPaint(11f, ColorMuted, false))
            {
                float cursor = x;
                foreach (var slice in slices)
                {
                    swatch.Color = slice.Color;
                    canvas.DrawRoundRect(new SKRect(cursor, y - 8f, cursor + 10f, y + 2f), 3f, 3f, swatch);
                    canvas.DrawText(slice.Name, cursor + 14f, y + 1f, text);
                    cursor += Math.Max(54f, MeasureText(text, slice.Name) + 32f);
                }
            }
        }

        private static List<ChartSlice> BuildStatusSlices(MachineStateAnalysisData data)
        {
            return new List<ChartSlice>
            {
                new ChartSlice("运行", data.RunningSeconds, ColorRunning),
                new ChartSlice("待机/空闲", data.IdleSeconds, ColorIdle),
                new ChartSlice("异常/停机", data.AbnormalSeconds, ColorAbnormal),
                new ChartSlice("计划停机", data.PlannedDowntimeSeconds, ColorPlanned),
                new ChartSlice("日常维护", data.MaintenanceSeconds, ColorMaintenance),
                new ChartSlice("未知", data.UnknownSeconds, ColorUnknown)
            };
        }

        private static SKColor ResolveCategoryColor(string category)
        {
            var value = category ?? string.Empty;
            if (value.IndexOf("计划", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ColorPlanned;
            }

            if (value.IndexOf("维护", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ColorMaintenance;
            }

            if (value.IndexOf("待机", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ColorIdle;
            }

            if (value.IndexOf("运行", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ColorRunning;
            }

            if (value.IndexOf("异常", StringComparison.OrdinalIgnoreCase) >= 0 || value.IndexOf("停机", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ColorAbnormal;
            }

            return ColorUnknown;
        }

        private static void DrawEmpty(SKCanvas canvas, SKImageInfo info, string text)
        {
            using (var paint = CreateTextPaint(13f, ColorMuted, false))
            {
                DrawCenteredText(canvas, text, info.Width / 2f, info.Height / 2f, paint);
            }
        }

        private static SKPaint CreateTextPaint(float size, SKColor color, bool bold)
        {
            return new SKPaint
            {
                Typeface = FontCjk,
                TextSize = size,
                Color = color,
                FakeBoldText = bold,
                IsAntialias = true
            };
        }

        private static void DrawCenteredText(SKCanvas canvas, string text, float cx, float baseline, SKPaint paint)
        {
            var bounds = new SKRect();
            paint.MeasureText(text ?? string.Empty, ref bounds);
            canvas.DrawText(text ?? string.Empty, cx - bounds.MidX, baseline, paint);
        }

        private static void DrawRightText(SKCanvas canvas, string text, float right, float baseline, SKPaint paint)
        {
            var bounds = new SKRect();
            paint.MeasureText(text ?? string.Empty, ref bounds);
            canvas.DrawText(text ?? string.Empty, right - bounds.Width, baseline, paint);
        }

        private static float MeasureText(SKPaint paint, string text)
        {
            var bounds = new SKRect();
            paint.MeasureText(text ?? string.Empty, ref bounds);
            return bounds.Width;
        }

        private static string EllipsisFit(string text, SKPaint paint, float maxWidth)
        {
            if (string.IsNullOrEmpty(text) || maxWidth <= 0f)
            {
                return string.Empty;
            }

            if (MeasureText(paint, text) <= maxWidth)
            {
                return text;
            }

            const string ellipsis = "...";
            int left = 0;
            int right = text.Length;
            string best = ellipsis;
            while (left <= right)
            {
                int mid = (left + right) / 2;
                string value = text.Substring(0, mid) + ellipsis;
                if (MeasureText(paint, value) <= maxWidth)
                {
                    best = value;
                    left = mid + 1;
                }
                else
                {
                    right = mid - 1;
                }
            }

            return best;
        }

        private static double Clamp01(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return 0d;
            }

            if (value < 0d) return 0d;
            if (value > 1d) return 1d;
            return value;
        }

        private static double SafeRate(double value, double total)
        {
            return total > 0d ? value / total : 0d;
        }

        private static SKColor WithAlpha(SKColor color, byte alpha)
        {
            return new SKColor(color.Red, color.Green, color.Blue, alpha);
        }

        private static string FormatDuration(double seconds)
        {
            return MachineStateMarkdownFormatter.FormatDuration(seconds);
        }

        private static string FormatPercent(double value)
        {
            return MachineStateMarkdownFormatter.FormatPercent(value);
        }

        private static SKTypeface ResolveCjkTypeface()
        {
            string[] candidates =
            {
                "Microsoft YaHei UI",
                "Microsoft YaHei",
                "SimHei",
                "SimSun",
                "Noto Sans CJK SC",
                "Noto Sans SC",
                "PingFang SC"
            };

            foreach (var name in candidates)
            {
                var typeface = SKTypeface.FromFamilyName(name);
                if (typeface == null)
                {
                    continue;
                }

                using (var paint = new SKPaint { Typeface = typeface, TextSize = 12f, IsAntialias = true })
                {
                    if (paint.ContainsGlyphs("测试中文123"))
                    {
                        return typeface;
                    }
                }
            }

            return SKTypeface.Default;
        }

        private sealed class MachineStateChartHit
        {
            public string ChartId { get; set; }
            public int Index { get; set; }
            public SKRect Bounds { get; set; }
            public bool IsDonut { get; set; }
            public float CenterX { get; set; }
            public float CenterY { get; set; }
            public float InnerRadius { get; set; }
            public float OuterRadius { get; set; }
            public float StartAngle { get; set; }
            public float SweepAngle { get; set; }
            public string Tooltip { get; set; }
            public ReportChartDataPoint DataPoint { get; set; }

            public bool Contains(SKPoint point)
            {
                if (!IsDonut)
                {
                    return Bounds.Contains(point.X, point.Y);
                }

                var dx = point.X - CenterX;
                var dy = point.Y - CenterY;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                if (distance < InnerRadius || distance > OuterRadius)
                {
                    return false;
                }

                var angle = NormalizeAngle((float)(Math.Atan2(dy, dx) * 180d / Math.PI));
                var start = NormalizeAngle(StartAngle);
                var sweep = Math.Max(0f, Math.Min(360f, SweepAngle));
                if (sweep >= 359.9f)
                {
                    return true;
                }

                var end = NormalizeAngle(start + sweep);
                if (start <= end)
                {
                    return angle >= start && angle <= end;
                }

                return angle >= start || angle <= end;
            }

            private static float NormalizeAngle(float angle)
            {
                while (angle < 0f) angle += 360f;
                while (angle >= 360f) angle -= 360f;
                return angle;
            }
        }

        private sealed class ChartSlice
        {
            public ChartSlice(string name, double seconds, SKColor color)
            {
                Name = name;
                Seconds = seconds;
                Color = color;
            }

            public string Name { get; private set; }
            public double Seconds { get; private set; }
            public SKColor Color { get; private set; }
        }
    }
}
