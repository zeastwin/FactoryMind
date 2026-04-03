using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EW_Assistant.Services.Reports;
using SkiaSharp;

namespace EW_Assistant.Views.Reports
{
    internal static class ReportChartDrawingHelper
    {
        public static void DrawChart(ReportChartDefinition chart, SKCanvas canvas, SKImageInfo info)
        {
            if (canvas == null)
            {
                return;
            }

            canvas.Clear(SKColor.Parse("#FFFFFF"));

            if (chart == null)
            {
                DrawEmptyState(canvas, info, "暂无图表");
                return;
            }

            if (!chart.HasData)
            {
                DrawEmptyState(canvas, info, string.IsNullOrWhiteSpace(chart.EmptyHint) ? "暂无数据" : chart.EmptyHint);
                return;
            }

            switch (chart.Kind)
            {
                case ReportChartKind.StackedBar:
                    DrawStackedBarChart(canvas, info, chart);
                    break;
                case ReportChartKind.Bar:
                    DrawBarChart(canvas, info, chart);
                    break;
                case ReportChartKind.Line:
                    DrawLineChart(canvas, info, chart);
                    break;
                case ReportChartKind.Donut:
                    DrawDonutChart(canvas, info, chart);
                    break;
                default:
                    DrawEmptyState(canvas, info, "暂不支持该图表类型");
                    break;
            }
        }

        private static void DrawStackedBarChart(SKCanvas canvas, SKImageInfo info, ReportChartDefinition chart)
        {
            var rect = CreatePlotRect(info);
            var count = GetPointCount(chart);
            if (count <= 0)
            {
                DrawEmptyState(canvas, info, chart.EmptyHint);
                return;
            }

            var maxValue = 0d;
            for (int i = 0; i < count; i++)
            {
                var sum = chart.Series.Sum(s => GetSeriesValue(s, i));
                if (sum > maxValue)
                {
                    maxValue = sum;
                }
            }

            if (maxValue <= 0)
            {
                DrawEmptyState(canvas, info, chart.EmptyHint);
                return;
            }

            var niceMax = GetNiceMax(maxValue, chart.ValueFormat);
            DrawGridAndAxes(canvas, rect, niceMax, chart.ValueFormat);

            using var barPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
            var slotWidth = rect.Width / Math.Max(1, count);
            var barWidth = Math.Min(32f, slotWidth * 0.58f);

            for (int i = 0; i < count; i++)
            {
                var x = rect.Left + slotWidth * i + (slotWidth - barWidth) / 2f;
                var bottom = rect.Bottom;

                foreach (var series in chart.Series)
                {
                    var value = GetSeriesValue(series, i);
                    if (value <= 0)
                    {
                        continue;
                    }

                    var height = (float)(value / niceMax) * rect.Height;
                    var top = bottom - height;
                    barPaint.Color = ParseColor(series.ColorHex, "#94A3B8");
                    var round = new SKRoundRect(new SKRect(x, top, x + barWidth, bottom), 6f, 6f);
                    canvas.DrawRoundRect(round, barPaint);
                    bottom = top;
                }
            }

            DrawXAxisLabels(canvas, rect, chart.Labels, count, true);
        }

        private static void DrawBarChart(SKCanvas canvas, SKImageInfo info, ReportChartDefinition chart)
        {
            var rect = CreatePlotRect(info);
            var count = GetPointCount(chart);
            if (count <= 0)
            {
                DrawEmptyState(canvas, info, chart.EmptyHint);
                return;
            }

            var series = chart.Series.FirstOrDefault();
            var maxValue = series != null ? series.Values.DefaultIfEmpty(0d).Max() : 0d;
            if (maxValue <= 0)
            {
                DrawEmptyState(canvas, info, chart.EmptyHint);
                return;
            }

            var niceMax = GetNiceMax(maxValue, chart.ValueFormat);
            DrawGridAndAxes(canvas, rect, niceMax, chart.ValueFormat);

            using var barPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = ParseColor(series?.ColorHex, "#2563EB") };
            var slotWidth = rect.Width / Math.Max(1, count);
            var barWidth = Math.Min(30f, slotWidth * 0.58f);

            for (int i = 0; i < count; i++)
            {
                var value = GetSeriesValue(series, i);
                if (value <= 0)
                {
                    continue;
                }

                var height = (float)(value / niceMax) * rect.Height;
                var x = rect.Left + slotWidth * i + (slotWidth - barWidth) / 2f;
                var top = rect.Bottom - height;
                var round = new SKRoundRect(new SKRect(x, top, x + barWidth, rect.Bottom), 6f, 6f);
                canvas.DrawRoundRect(round, barPaint);
            }

            DrawXAxisLabels(canvas, rect, chart.Labels, count, true);
        }

        private static void DrawLineChart(SKCanvas canvas, SKImageInfo info, ReportChartDefinition chart)
        {
            var rect = CreatePlotRect(info);
            var count = GetPointCount(chart);
            if (count <= 0)
            {
                DrawEmptyState(canvas, info, chart.EmptyHint);
                return;
            }

            var series = chart.Series.FirstOrDefault();
            var maxValue = series != null ? series.Values.DefaultIfEmpty(0d).Max() : 0d;
            if (chart.ValueFormat == ReportChartValueFormat.Percent)
            {
                maxValue = Math.Max(100d, maxValue);
            }

            if (maxValue <= 0)
            {
                DrawEmptyState(canvas, info, chart.EmptyHint);
                return;
            }

            var niceMax = GetNiceMax(maxValue, chart.ValueFormat);
            DrawGridAndAxes(canvas, rect, niceMax, chart.ValueFormat);

            using var linePaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 3f,
                Color = ParseColor(series?.ColorHex, "#16A34A"),
                StrokeCap = SKStrokeCap.Round,
                StrokeJoin = SKStrokeJoin.Round
            };
            using var fillPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                Color = linePaint.Color.WithAlpha(26)
            };
            using var pointPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                Color = linePaint.Color
            };

            var slotWidth = count > 1 ? rect.Width / (count - 1) : 0f;
            using var path = new SKPath();
            using var fillPath = new SKPath();

            for (int i = 0; i < count; i++)
            {
                var value = GetSeriesValue(series, i);
                var x = count == 1 ? rect.MidX : rect.Left + slotWidth * i;
                var y = rect.Bottom - (float)(value / niceMax) * rect.Height;

                if (i == 0)
                {
                    path.MoveTo(x, y);
                    fillPath.MoveTo(x, rect.Bottom);
                    fillPath.LineTo(x, y);
                }
                else
                {
                    path.LineTo(x, y);
                    fillPath.LineTo(x, y);
                }
            }

            if (count > 0)
            {
                var lastX = count == 1 ? rect.MidX : rect.Left + slotWidth * (count - 1);
                fillPath.LineTo(lastX, rect.Bottom);
                fillPath.Close();
            }

            canvas.DrawPath(fillPath, fillPaint);
            canvas.DrawPath(path, linePaint);

            for (int i = 0; i < count; i++)
            {
                var value = GetSeriesValue(series, i);
                var x = count == 1 ? rect.MidX : rect.Left + slotWidth * i;
                var y = rect.Bottom - (float)(value / niceMax) * rect.Height;
                canvas.DrawCircle(x, y, 4.5f, pointPaint);
            }

            DrawXAxisLabels(canvas, rect, chart.Labels, count, false);
        }

        private static void DrawDonutChart(SKCanvas canvas, SKImageInfo info, ReportChartDefinition chart)
        {
            var series = chart.Series.Where(s => GetSeriesValue(s, 0) > 0).ToList();
            if (series.Count == 0)
            {
                DrawEmptyState(canvas, info, chart.EmptyHint);
                return;
            }

            var total = series.Sum(s => GetSeriesValue(s, 0));
            if (total <= 0)
            {
                DrawEmptyState(canvas, info, chart.EmptyHint);
                return;
            }

            var rect = new SKRect(0, 0, info.Width, info.Height);
            var centerX = rect.MidX;
            var centerY = rect.MidY;
            var compactMode = info.Width <= 240 || info.Height <= 160;
            var radius = Math.Min(rect.Width, rect.Height) * (compactMode ? 0.30f : 0.28f);
            var strokeWidth = radius * 0.36f;
            var donutRect = new SKRect(centerX - radius, centerY - radius, centerX + radius, centerY + radius);

            using var paint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = strokeWidth,
                StrokeCap = SKStrokeCap.Butt
            };

            float startAngle = -90f;
            foreach (var item in series)
            {
                var value = GetSeriesValue(item, 0);
                var sweep = (float)(value / total) * 360f;
                if (sweep >= 360f)
                {
                    sweep = 359.99f;
                }

                paint.Color = ParseColor(item.ColorHex, "#94A3B8");
                canvas.DrawArc(donutRect, startAngle, sweep, false, paint);
                startAngle += sweep;
            }

            using var centerValuePaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColor.Parse("#111827"),
                TextSize = compactMode ? 22f : 28f,
                FakeBoldText = true,
                TextAlign = SKTextAlign.Center
            };
            using var centerTextPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColor.Parse("#64748B"),
                TextSize = compactMode ? 12f : 14f,
                TextAlign = SKTextAlign.Center
            };

            var centerText = string.IsNullOrWhiteSpace(chart.CenterText) ? FormatValue(total, chart.ValueFormat) : chart.CenterText;
            FitCenteredText(centerValuePaint, centerText, radius * 1.5f);
            canvas.DrawText(centerText, centerX, centerY + 4f, centerValuePaint);

            if (!string.IsNullOrWhiteSpace(chart.CenterSubtext))
            {
                FitCenteredText(centerTextPaint, chart.CenterSubtext, radius * 1.7f);
                canvas.DrawText(chart.CenterSubtext, centerX, centerY + (compactMode ? 24f : 30f), centerTextPaint);
            }
        }

        private static void DrawGridAndAxes(SKCanvas canvas, SKRect rect, double maxValue, ReportChartValueFormat valueFormat)
        {
            using var gridPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColor.Parse("#E5E7EB"),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1f
            };
            using var axisPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColor.Parse("#CBD5E1"),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.2f
            };
            using var labelPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColor.Parse("#64748B"),
                TextSize = 12f,
                TextAlign = SKTextAlign.Right
            };

            const int steps = 4;
            for (int i = 0; i <= steps; i++)
            {
                var y = rect.Bottom - rect.Height * i / steps;
                canvas.DrawLine(rect.Left, y, rect.Right, y, i == 0 ? axisPaint : gridPaint);
                var value = maxValue * i / steps;
                canvas.DrawText(FormatValue(value, valueFormat), rect.Left - 8f, y + 4f, labelPaint);
            }

            canvas.DrawLine(rect.Left, rect.Top, rect.Left, rect.Bottom, axisPaint);
            canvas.DrawLine(rect.Left, rect.Bottom, rect.Right, rect.Bottom, axisPaint);
        }

        private static void DrawXAxisLabels(SKCanvas canvas, SKRect rect, IList<string> labels, int count, bool useSlotCenters)
        {
            if (labels == null || labels.Count == 0 || count <= 0)
            {
                return;
            }

            using var labelPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColor.Parse("#64748B"),
                TextSize = 12f,
                TextAlign = SKTextAlign.Center
            };

            var maxLabels = Math.Max(4, (int)(rect.Width / 58f));
            var step = Math.Max(1, (int)Math.Ceiling(count / (double)maxLabels));

            if (count == 1)
            {
                canvas.DrawText(labels[0], rect.MidX, rect.Bottom + 20f, labelPaint);
                return;
            }

            var slotWidth = useSlotCenters
                ? rect.Width / Math.Max(1, count)
                : rect.Width / Math.Max(1, count - 1);
            for (int i = 0; i < count; i++)
            {
                if (i % step != 0 && i != count - 1)
                {
                    continue;
                }

                var x = useSlotCenters
                    ? rect.Left + slotWidth * i + slotWidth / 2f
                    : rect.Left + slotWidth * i;
                var text = i < labels.Count ? labels[i] : string.Empty;
                canvas.DrawText(text, x, rect.Bottom + 20f, labelPaint);
            }
        }

        private static void DrawEmptyState(SKCanvas canvas, SKImageInfo info, string message)
        {
            using var titlePaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColor.Parse("#94A3B8"),
                TextSize = 16f,
                TextAlign = SKTextAlign.Center
            };
            using var boxPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColor.Parse("#F8FAFC"),
                Style = SKPaintStyle.Fill
            };
            using var borderPaint = new SKPaint
            {
                IsAntialias = true,
                Color = SKColor.Parse("#E5E7EB"),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1f
            };

            var rect = new SKRect(24f, 18f, info.Width - 24f, info.Height - 18f);
            var round = new SKRoundRect(rect, 16f, 16f);
            canvas.DrawRoundRect(round, boxPaint);
            canvas.DrawRoundRect(round, borderPaint);
            canvas.DrawText(string.IsNullOrWhiteSpace(message) ? "暂无图表数据" : message, rect.MidX, rect.MidY, titlePaint);
        }

        private static SKRect CreatePlotRect(SKImageInfo info)
        {
            return new SKRect(56f, 12f, info.Width - 18f, info.Height - 36f);
        }

        private static int GetPointCount(ReportChartDefinition chart)
        {
            if (chart == null)
            {
                return 0;
            }

            var labelCount = chart.Labels != null ? chart.Labels.Count : 0;
            var seriesCount = chart.Series != null && chart.Series.Count > 0
                ? chart.Series.Max(s => s != null && s.Values != null ? s.Values.Count : 0)
                : 0;

            return Math.Max(labelCount, seriesCount);
        }

        private static double GetSeriesValue(ReportChartSeriesDefinition series, int index)
        {
            if (series == null || series.Values == null || index < 0 || index >= series.Values.Count)
            {
                return 0d;
            }

            return series.Values[index];
        }

        private static double GetNiceMax(double value, ReportChartValueFormat format)
        {
            if (format == ReportChartValueFormat.Percent)
            {
                return 100d;
            }

            if (value <= 0)
            {
                return 1d;
            }

            var exponent = Math.Pow(10, Math.Floor(Math.Log10(value)));
            var normalized = value / exponent;

            if (normalized <= 1d) return exponent;
            if (normalized <= 2d) return 2d * exponent;
            if (normalized <= 5d) return 5d * exponent;
            return 10d * exponent;
        }

        private static string FormatValue(double value, ReportChartValueFormat format)
        {
            switch (format)
            {
                case ReportChartValueFormat.Percent:
                    return value.ToString("0", CultureInfo.InvariantCulture) + "%";
                case ReportChartValueFormat.DurationMinutes:
                    if (value >= 60d)
                    {
                        return (value / 60d).ToString("0.#", CultureInfo.InvariantCulture) + "h";
                    }

                    return value.ToString("0", CultureInfo.InvariantCulture) + "m";
                default:
                    if (value >= 10000d)
                    {
                        return (value / 1000d).ToString("0.#", CultureInfo.InvariantCulture) + "k";
                    }

                    return value.ToString("0", CultureInfo.InvariantCulture);
            }
        }

        private static void FitCenteredText(SKPaint paint, string text, float maxWidth)
        {
            if (paint == null || string.IsNullOrWhiteSpace(text) || maxWidth <= 0f)
            {
                return;
            }

            while (paint.TextSize > 10f && paint.MeasureText(text) > maxWidth)
            {
                paint.TextSize -= 1f;
            }
        }

        private static SKColor ParseColor(string colorHex, string fallbackHex)
        {
            try
            {
                return SKColor.Parse(string.IsNullOrWhiteSpace(colorHex) ? fallbackHex : colorHex);
            }
            catch
            {
                return SKColor.Parse(fallbackHex);
            }
        }
    }
}
