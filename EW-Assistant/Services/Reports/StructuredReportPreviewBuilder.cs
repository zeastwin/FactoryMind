using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using EW_Assistant.Domain.Reports;
using Newtonsoft.Json;

namespace EW_Assistant.Services.Reports
{
    public class StructuredReportPreview
    {
        public StructuredReportPreview()
        {
            Kpis = new List<ReportPreviewKpi>();
            Notes = new List<string>();
        }

        public IList<ReportPreviewKpi> Kpis { get; set; }
        public ReportChartDefinition PrimaryChart { get; set; }
        public ReportChartDefinition SecondaryChart { get; set; }
        public ReportChartDefinition TertiaryChart { get; set; }
        public string DetailTitle { get; set; }
        public DataTable DetailTable { get; set; }
        public string AnalysisMarkdown { get; set; }
        public IList<string> Notes { get; set; }
    }

    public class ReportPreviewKpi
    {
        public string Title { get; set; }
        public string Value { get; set; }
        public string Hint { get; set; }
        public Brush AccentBrush { get; set; }
    }

    public enum ReportChartKind
    {
        Bar,
        StackedBar,
        Line,
        Donut
    }

    public enum ReportChartValueFormat
    {
        Number,
        Percent,
        DurationMinutes
    }

    public class ReportChartDefinition
    {
        public ReportChartDefinition()
        {
            Labels = new List<string>();
            Series = new List<ReportChartSeriesDefinition>();
        }

        public string Title { get; set; }
        public string Subtitle { get; set; }
        public ReportChartKind Kind { get; set; }
        public ReportChartValueFormat ValueFormat { get; set; }
        public IList<string> Labels { get; set; }
        public IList<ReportChartSeriesDefinition> Series { get; set; }
        public string CenterText { get; set; }
        public string CenterSubtext { get; set; }
        public string EmptyHint { get; set; }

        public bool HasData
        {
            get
            {
                return Series != null &&
                       Series.Any(s => s != null && s.Values != null && s.Values.Any(v => Math.Abs(v) > 0.0001d));
            }
        }
    }

    public class ReportChartSeriesDefinition
    {
        public ReportChartSeriesDefinition()
        {
            Values = new List<double>();
        }

        public string Name { get; set; }
        public string ColorHex { get; set; }
        public Brush LegendBrush { get; set; }
        public IList<double> Values { get; set; }
    }

    public class StructuredReportPreviewBuilder
    {
        private static readonly string[] s_chartPalette =
        {
            "#2563EB",
            "#F97316",
            "#16A34A",
            "#EAB308",
            "#7C3AED",
            "#DC2626",
            "#0891B2",
            "#EA580C"
        };

        private readonly ReportStorageService _storage;
        private readonly DailyProdCalculator _dailyProdCalculator;
        private readonly DailyAlarmCalculator _dailyAlarmCalculator;
        private readonly WeeklyProdCalculator _weeklyProdCalculator;
        private readonly WeeklyAlarmCalculator _weeklyAlarmCalculator;

        public StructuredReportPreviewBuilder(ReportStorageService storage = null)
        {
            _storage = storage ?? new ReportStorageService();
            _dailyProdCalculator = new DailyProdCalculator();
            _dailyAlarmCalculator = new DailyAlarmCalculator();
            _weeklyProdCalculator = new WeeklyProdCalculator();
            _weeklyAlarmCalculator = new WeeklyAlarmCalculator();
        }

        public StructuredReportPreview Build(ReportInfo info)
        {
            if (info == null)
            {
                return BuildEmptyPreview("请选择左侧报表以查看图文预览。");
            }

            var preview = new StructuredReportPreview();
            var markdown = SafeReadMarkdown(info);
            var analysisMarkdown = ResolveAnalysisMarkdown(info, markdown, out var needsRegenerateHint);
            var snapshot = ResolveSnapshot(info);

            switch (info.Type)
            {
                case ReportType.DailyProd:
                    BuildDailyProd(preview, snapshot as DailyProdData ?? _dailyProdCalculator.Calculate(info.Date ?? DateTime.Today));
                    break;
                case ReportType.DailyAlarm:
                    BuildDailyAlarm(preview, snapshot as DailyAlarmData ?? _dailyAlarmCalculator.Calculate(info.Date ?? DateTime.Today));
                    break;
                case ReportType.WeeklyProd:
                    BuildWeeklyProd(preview, snapshot as WeeklyProdData ?? _weeklyProdCalculator.Calculate(info.StartDate ?? DateTime.Today.AddDays(-6), info.EndDate ?? DateTime.Today));
                    break;
                case ReportType.WeeklyAlarm:
                    BuildWeeklyAlarm(preview, snapshot as WeeklyAlarmData ?? _weeklyAlarmCalculator.Calculate(info.StartDate ?? DateTime.Today.AddDays(-6), info.EndDate ?? DateTime.Today));
                    break;
                default:
                    return BuildEmptyPreview("暂不支持该报表类型的结构化预览。");
            }

            preview.AnalysisMarkdown = analysisMarkdown;
            if (needsRegenerateHint)
            {
                preview.Notes.Add("该报表属于旧版纯 Markdown 产物，建议点击“重新生成”以获得独立分析正文和更稳定的图文预览。");
            }

            return preview;
        }

        private StructuredReportPreview BuildEmptyPreview(string message)
        {
            return new StructuredReportPreview
            {
                AnalysisMarkdown = BuildHintMarkdown(message)
            };
        }

        private string SafeReadMarkdown(ReportInfo info)
        {
            try
            {
                return _storage.ReadReportContent(info);
            }
            catch
            {
                return string.Empty;
            }
        }

        private string ResolveAnalysisMarkdown(ReportInfo info, string fullMarkdown, out bool needsRegenerateHint)
        {
            needsRegenerateHint = false;

            try
            {
                var analysis = _storage.ReadReportAnalysisContent(info);
                if (!string.IsNullOrWhiteSpace(analysis))
                {
                    return analysis.Trim();
                }
            }
            catch
            {
                // 回退到历史 Markdown 提取
            }

            var extracted = ReportAnalysisMarkdownExtractor.Extract(info.Type, fullMarkdown);
            if (!string.IsNullOrWhiteSpace(extracted))
            {
                needsRegenerateHint = true;
                return extracted.Trim();
            }

            needsRegenerateHint = true;
            return BuildHintMarkdown("未找到独立分析正文，当前图表仍可查看；如需更完整的 AI 分析，请点击“重新生成”。");
        }

        private object ResolveSnapshot(ReportInfo info)
        {
            try
            {
                var json = _storage.ReadReportDataSnapshot(info);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return null;
                }

                switch (info.Type)
                {
                    case ReportType.DailyProd:
                        return JsonConvert.DeserializeObject<DailyProdData>(json);
                    case ReportType.DailyAlarm:
                        return JsonConvert.DeserializeObject<DailyAlarmData>(json);
                    case ReportType.WeeklyProd:
                        return JsonConvert.DeserializeObject<WeeklyProdData>(json);
                    case ReportType.WeeklyAlarm:
                        return JsonConvert.DeserializeObject<WeeklyAlarmData>(json);
                    default:
                        return null;
                }
            }
            catch
            {
                return null;
            }
        }

        private void BuildDailyProd(StructuredReportPreview preview, DailyProdData data)
        {
            var hours = (data.Hours ?? new List<DailyProdHourStat>()).OrderBy(x => x.Hour).ToList();

            preview.Kpis = new List<ReportPreviewKpi>
            {
                CreateKpi("总产量", FormatInt(data.DayTotal), "PASS " + FormatInt(data.DayPass) + " / FAIL " + FormatInt(data.DayFail), "#2563EB"),
                CreateKpi("当日良率", FormatPercent(data.DayYield), "低良率小时 " + hours.Count(h => h.Total > 0 && h.Yield < 0.85) + " 个", "#16A34A"),
                CreateKpi("活跃小时", data.ActiveHours + "/24", "稼动率 " + FormatPercent(data.ActiveRate), "#D97706"),
                CreateKpi("波动系数", FormatPercent(data.Cv), BuildDowntimeHint(data.Downtimes), "#7C3AED")
            };

            preview.PrimaryChart = new ReportChartDefinition
            {
                Title = "24 小时 PASS / FAIL 分布",
                Subtitle = "按小时堆叠，直观看出每个时段的产出结构",
                Kind = ReportChartKind.StackedBar,
                ValueFormat = ReportChartValueFormat.Number,
                Labels = hours.Select(h => HourLabel(h.Hour)).ToList(),
                EmptyHint = "当天没有读取到产能明细。"
            };
            preview.PrimaryChart.Series.Add(CreateSeries("PASS", "#2563EB", hours.Select(h => (double)h.Pass)));
            preview.PrimaryChart.Series.Add(CreateSeries("FAIL", "#F97316", hours.Select(h => (double)h.Fail)));

            preview.SecondaryChart = new ReportChartDefinition
            {
                Title = "逐小时良率走势",
                Subtitle = "单位：%，便于快速定位低良率时段",
                Kind = ReportChartKind.Line,
                ValueFormat = ReportChartValueFormat.Percent,
                Labels = hours.Select(h => HourLabel(h.Hour)).ToList(),
                EmptyHint = "当天没有可用于绘图的良率数据。"
            };
            preview.SecondaryChart.Series.Add(CreateSeries("良率", "#16A34A", hours.Select(h => h.Yield * 100d)));

            preview.TertiaryChart = new ReportChartDefinition
            {
                Title = "PASS / FAIL 占比",
                Subtitle = "从日维度看整体产出结构",
                Kind = ReportChartKind.Donut,
                ValueFormat = ReportChartValueFormat.Number,
                CenterText = FormatPercent(data.DayYield),
                CenterSubtext = "整体良率",
                EmptyHint = "当天没有产出记录。"
            };
            preview.TertiaryChart.Series.Add(CreateSeries("PASS", "#2563EB", new[] { (double)data.DayPass }));
            preview.TertiaryChart.Series.Add(CreateSeries("FAIL", "#F97316", new[] { (double)data.DayFail }));

            preview.DetailTitle = "24 小时产能明细";
            preview.DetailTable = BuildDailyProdTable(hours);

            AppendWarnings(preview.Notes, data.Warnings);
            if (data.PeakHours != null && data.PeakHours.Count > 0)
            {
                preview.Notes.Add("峰值小时：" + string.Join("、", data.PeakHours.Select(h => HourLabel(h.Hour) + "（" + FormatInt(h.Total) + "）")));
            }
        }

        private void BuildDailyAlarm(StructuredReportPreview preview, DailyAlarmData data)
        {
            var hours = (data.Hours ?? new List<DailyAlarmHourStat>()).OrderBy(x => x.Hour).ToList();
            var topAlarms = BuildDailyAlarmTopList(data);

            preview.Kpis = new List<ReportPreviewKpi>
            {
                CreateKpi("报警条数", FormatInt(data.DayAlarmCount), "活跃小时 " + data.ActiveHours + "/24", "#DC2626"),
                CreateKpi("报警总时长", FormatDuration(data.DayAlarmSeconds), data.PeakHour != null ? "峰值 " + HourLabel(data.PeakHour.Hour) : "当天无峰值时段", "#EA580C"),
                CreateKpi("平均单次", FormatSeconds(data.AvgPerAlarmSeconds), topAlarms.Count > 0 ? "Top 报警 " + topAlarms[0].Code : "当天暂无报警分类", "#2563EB"),
                CreateKpi("高发时段", data.PeakHour != null ? HourLabel(data.PeakHour.Hour) : "无", BuildTopAlarmHint(topAlarms), "#7C3AED")
            };

            preview.PrimaryChart = new ReportChartDefinition
            {
                Title = "逐小时报警次数",
                Subtitle = "按小时识别高发区间",
                Kind = ReportChartKind.Bar,
                ValueFormat = ReportChartValueFormat.Number,
                Labels = hours.Select(h => HourLabel(h.Hour)).ToList(),
                EmptyHint = "当天没有读取到报警次数。"
            };
            preview.PrimaryChart.Series.Add(CreateSeries("报警次数", "#DC2626", hours.Select(h => (double)h.AlarmCount)));

            preview.SecondaryChart = new ReportChartDefinition
            {
                Title = "逐小时报警时长",
                Subtitle = "单位：分钟，观察长时报警集中区间",
                Kind = ReportChartKind.Line,
                ValueFormat = ReportChartValueFormat.DurationMinutes,
                Labels = hours.Select(h => HourLabel(h.Hour)).ToList(),
                EmptyHint = "当天没有读取到报警时长。"
            };
            preview.SecondaryChart.Series.Add(CreateSeries("报警时长", "#F97316", hours.Select(h => h.AlarmSeconds / 60d)));

            preview.TertiaryChart = new ReportChartDefinition
            {
                Title = "Top 报警时长占比",
                Subtitle = "优先观察长时报警的主导类别",
                Kind = ReportChartKind.Donut,
                ValueFormat = ReportChartValueFormat.DurationMinutes,
                CenterText = FormatDuration(data.DayAlarmSeconds),
                CenterSubtext = "累计时长",
                EmptyHint = "当天没有 Top 报警分布。"
            };
            foreach (var item in BuildTopAlarmDonutSeries(topAlarms))
            {
                preview.TertiaryChart.Series.Add(item);
            }

            preview.DetailTitle = "24 小时报警明细";
            preview.DetailTable = BuildDailyAlarmTable(hours);

            AppendWarnings(preview.Notes, data.Warnings);
            if (data.PeakHour != null)
            {
                preview.Notes.Add("峰值报警时段：" + HourLabel(data.PeakHour.Hour) + "，累计时长 " + FormatDuration(data.PeakHour.Seconds) + "。");
            }
        }

        private void BuildWeeklyProd(StructuredReportPreview preview, WeeklyProdData data)
        {
            var days = (data.Days ?? new List<WeeklyProdDay>()).OrderBy(x => x.Date).ToList();

            preview.Kpis = new List<ReportPreviewKpi>
            {
                CreateKpi("周总产量", FormatInt(data.Total), "PASS " + FormatInt(data.Pass) + " / FAIL " + FormatInt(data.Fail), "#2563EB"),
                CreateKpi("周整体良率", FormatPercent(data.Yield), "按全周总产量计算", "#16A34A"),
                CreateKpi("周均良率", FormatPercent(data.AvgYield), "中位产量 " + FormatInt(data.MedianTotal), "#0891B2"),
                CreateKpi("波动系数", FormatPercent(data.Volatility), BuildLastDayDeltaHint(data), "#7C3AED")
            };

            preview.PrimaryChart = new ReportChartDefinition
            {
                Title = "每日 PASS / FAIL",
                Subtitle = "看一周内各天的产出结构",
                Kind = ReportChartKind.StackedBar,
                ValueFormat = ReportChartValueFormat.Number,
                Labels = days.Select(d => DayLabel(d.Date)).ToList(),
                EmptyHint = "当前周报没有日度产能数据。"
            };
            preview.PrimaryChart.Series.Add(CreateSeries("PASS", "#2563EB", days.Select(d => (double)d.Pass)));
            preview.PrimaryChart.Series.Add(CreateSeries("FAIL", "#F97316", days.Select(d => (double)d.Fail)));

            preview.SecondaryChart = new ReportChartDefinition
            {
                Title = "每日良率走势",
                Subtitle = "单位：%，方便对比最佳/较弱日期",
                Kind = ReportChartKind.Line,
                ValueFormat = ReportChartValueFormat.Percent,
                Labels = days.Select(d => DayLabel(d.Date)).ToList(),
                EmptyHint = "当前周报没有可用于绘图的良率数据。"
            };
            preview.SecondaryChart.Series.Add(CreateSeries("良率", "#16A34A", days.Select(d => d.Yield * 100d)));

            preview.TertiaryChart = new ReportChartDefinition
            {
                Title = "PASS / FAIL 占比",
                Subtitle = "从周维度看整体产出结构",
                Kind = ReportChartKind.Donut,
                ValueFormat = ReportChartValueFormat.Number,
                CenterText = FormatPercent(data.Yield),
                CenterSubtext = "周整体良率",
                EmptyHint = "当前周报没有 PASS / FAIL 分布。"
            };
            preview.TertiaryChart.Series.Add(CreateSeries("PASS", "#2563EB", new[] { (double)data.Pass }));
            preview.TertiaryChart.Series.Add(CreateSeries("FAIL", "#F97316", new[] { (double)data.Fail }));

            preview.DetailTitle = "日度产能明细";
            preview.DetailTable = BuildWeeklyProdTable(days);

            AppendWarnings(preview.Notes, data.Warnings);
            if (data.BestDays != null && data.BestDays.Count > 0)
            {
                preview.Notes.Add("最佳产出日：" + string.Join("、", data.BestDays.Select(d => DayLabel(d.Date) + "（" + FormatInt(d.Total) + "）")));
            }
        }

        private void BuildWeeklyAlarm(StructuredReportPreview preview, WeeklyAlarmData data)
        {
            var days = (data.ByDay ?? new List<WeeklyAlarmDay>()).OrderBy(x => x.Date).ToList();
            var averageSeconds = data.TotalCount > 0 ? data.TotalDurationSeconds / data.TotalCount : 0d;

            preview.Kpis = new List<ReportPreviewKpi>
            {
                CreateKpi("报警次数", FormatInt(data.TotalCount), "一周累计报警数量", "#DC2626"),
                CreateKpi("报警总时长", FormatDuration(data.TotalDurationSeconds), "覆盖小时 " + data.ActiveHours + "/168", "#EA580C"),
                CreateKpi("平均单次", FormatSeconds(averageSeconds), data.Top != null && data.Top.Count > 0 ? "Top 报警 " + data.Top[0].Code : "暂无 Top 报警", "#2563EB"),
                CreateKpi("日均报警", days.Count > 0 ? (data.TotalCount / (double)Math.Max(1, days.Count)).ToString("0.0", CultureInfo.InvariantCulture) : "0", "按周内有记录日期平均", "#7C3AED")
            };

            preview.PrimaryChart = new ReportChartDefinition
            {
                Title = "日度报警次数",
                Subtitle = "按天观察周内报警波动",
                Kind = ReportChartKind.Bar,
                ValueFormat = ReportChartValueFormat.Number,
                Labels = days.Select(d => DayLabel(d.Date)).ToList(),
                EmptyHint = "当前周报没有日度报警次数。"
            };
            preview.PrimaryChart.Series.Add(CreateSeries("报警次数", "#DC2626", days.Select(d => (double)d.AlarmCount)));

            preview.SecondaryChart = new ReportChartDefinition
            {
                Title = "日度报警时长",
                Subtitle = "单位：分钟，便于识别长时报警集中日",
                Kind = ReportChartKind.Line,
                ValueFormat = ReportChartValueFormat.DurationMinutes,
                Labels = days.Select(d => DayLabel(d.Date)).ToList(),
                EmptyHint = "当前周报没有日度报警时长。"
            };
            preview.SecondaryChart.Series.Add(CreateSeries("报警时长", "#F97316", days.Select(d => d.AlarmSeconds / 60d)));

            preview.TertiaryChart = new ReportChartDefinition
            {
                Title = "Top 报警时长占比",
                Subtitle = "优先关注时长占比高的报警类别",
                Kind = ReportChartKind.Donut,
                ValueFormat = ReportChartValueFormat.DurationMinutes,
                CenterText = FormatDuration(data.TotalDurationSeconds),
                CenterSubtext = "周累计时长",
                EmptyHint = "当前周报没有 Top 报警分布。"
            };
            foreach (var item in BuildTopAlarmDonutSeries(MapWeeklyTop(data.Top)))
            {
                preview.TertiaryChart.Series.Add(item);
            }

            preview.DetailTitle = "日度报警明细";
            preview.DetailTable = BuildWeeklyAlarmTable(days);

            AppendWarnings(preview.Notes, data.Warnings);
            if (data.Top != null && data.Top.Count > 0)
            {
                preview.Notes.Add("本周 Top 报警：" + string.Join("、", data.Top.Take(3).Select(t => t.Code + "（" + FormatDuration(t.DurationSeconds) + "）")));
            }
        }

        private static DataTable BuildDailyProdTable(IList<DailyProdHourStat> hours)
        {
            var table = CreateTable("时段", "PASS", "FAIL", "总量", "良率");
            foreach (var item in hours)
            {
                table.Rows.Add(
                    HourRange(item.Hour),
                    FormatInt(item.Pass),
                    FormatInt(item.Fail),
                    FormatInt(item.Total),
                    FormatPercent(item.Yield));
            }

            return table;
        }

        private static DataTable BuildDailyAlarmTable(IList<DailyAlarmHourStat> hours)
        {
            var table = CreateTable("时段", "报警条数", "报警时长", "平均单次", "Top代码", "Top内容");
            foreach (var item in hours)
            {
                table.Rows.Add(
                    HourRange(item.Hour),
                    FormatInt(item.AlarmCount),
                    FormatDuration(item.AlarmSeconds),
                    FormatSeconds(item.AvgSeconds()),
                    string.IsNullOrWhiteSpace(item.TopAlarmCode) ? "无" : item.TopAlarmCode,
                    string.IsNullOrWhiteSpace(item.TopAlarmContent) ? "无" : item.TopAlarmContent);
            }

            return table;
        }

        private static DataTable BuildWeeklyProdTable(IList<WeeklyProdDay> days)
        {
            var table = CreateTable("日期", "PASS", "FAIL", "总量", "良率", "备注");
            foreach (var item in days)
            {
                table.Rows.Add(
                    item.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    FormatInt(item.Pass),
                    FormatInt(item.Fail),
                    FormatInt(item.Total),
                    FormatPercent(item.Yield),
                    string.IsNullOrWhiteSpace(item.Note) ? "正常" : item.Note);
            }

            return table;
        }

        private static DataTable BuildWeeklyAlarmTable(IList<WeeklyAlarmDay> days)
        {
            var table = CreateTable("日期", "报警次数", "报警时长", "平均单次", "Top 报警");
            foreach (var item in days)
            {
                var averageSeconds = item.AlarmCount > 0 ? item.AlarmSeconds / item.AlarmCount : 0d;
                table.Rows.Add(
                    item.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    FormatInt(item.AlarmCount),
                    FormatDuration(item.AlarmSeconds),
                    FormatSeconds(averageSeconds),
                    string.IsNullOrWhiteSpace(item.TopAlarm) ? "无" : item.TopAlarm);
            }

            return table;
        }

        private static DataTable CreateTable(params string[] columns)
        {
            var table = new DataTable();
            foreach (var column in columns)
            {
                table.Columns.Add(column, typeof(string));
            }

            return table;
        }

        private static IList<AlarmCategoryStat> BuildDailyAlarmTopList(DailyAlarmData data)
        {
            var direct = (data.TopAlarms ?? new List<AlarmCategoryStat>())
                .Where(x => x != null && x.DurationSeconds > 0)
                .OrderByDescending(x => x.DurationSeconds)
                .ToList();
            if (direct.Count > 0)
            {
                return direct;
            }

            return (data.Hours ?? new List<DailyAlarmHourStat>())
                .Where(x => !string.IsNullOrWhiteSpace(x.TopAlarmCode) && x.TopAlarmCode != "无" && x.TopAlarmSeconds > 0)
                .GroupBy(x => x.TopAlarmCode)
                .Select(g => new AlarmCategoryStat
                {
                    Code = g.Key,
                    Content = g.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.TopAlarmContent))?.TopAlarmContent ?? "无",
                    Count = g.Sum(x => x.AlarmCount),
                    DurationSeconds = g.Sum(x => x.TopAlarmSeconds)
                })
                .OrderByDescending(x => x.DurationSeconds)
                .ToList();
        }

        private static IList<AlarmCategoryStat> MapWeeklyTop(IList<WeeklyAlarmTop> top)
        {
            return (top ?? new List<WeeklyAlarmTop>())
                .Where(x => x != null && x.DurationSeconds > 0)
                .Select(x => new AlarmCategoryStat
                {
                    Code = x.Code,
                    Content = x.Content,
                    Count = x.Count,
                    DurationSeconds = x.DurationSeconds
                })
                .ToList();
        }

        private static IList<ReportChartSeriesDefinition> BuildTopAlarmDonutSeries(IList<AlarmCategoryStat> topAlarms)
        {
            var result = new List<ReportChartSeriesDefinition>();
            if (topAlarms == null || topAlarms.Count == 0)
            {
                return result;
            }

            var ranked = topAlarms.OrderByDescending(x => x.DurationSeconds).ToList();
            var topFive = ranked.Take(5).ToList();
            var others = ranked.Skip(5).Sum(x => x.DurationSeconds);

            for (int i = 0; i < topFive.Count; i++)
            {
                var item = topFive[i];
                result.Add(CreateSeries(item.Code, s_chartPalette[i % s_chartPalette.Length], new[] { item.DurationSeconds / 60d }));
            }

            if (others > 0)
            {
                result.Add(CreateSeries("其他", "#94A3B8", new[] { others / 60d }));
            }

            return result;
        }

        private static ReportPreviewKpi CreateKpi(string title, string value, string hint, string colorHex)
        {
            return new ReportPreviewKpi
            {
                Title = title,
                Value = value,
                Hint = hint,
                AccentBrush = CreateBrush(colorHex)
            };
        }

        private static ReportChartSeriesDefinition CreateSeries(string name, string colorHex, IEnumerable<double> values)
        {
            return new ReportChartSeriesDefinition
            {
                Name = name,
                ColorHex = colorHex,
                LegendBrush = CreateBrush(colorHex),
                Values = values != null ? values.ToList() : new List<double>()
            };
        }

        private static Brush CreateBrush(string colorHex)
        {
            try
            {
                var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(colorHex);
                if (brush.CanFreeze)
                {
                    brush.Freeze();
                }

                return brush;
            }
            catch
            {
                return Brushes.SlateBlue;
            }
        }

        private static void AppendWarnings(IList<string> notes, IList<string> warnings)
        {
            if (notes == null || warnings == null)
            {
                return;
            }

            foreach (var warning in warnings.Where(w => !string.IsNullOrWhiteSpace(w)))
            {
                notes.Add(warning);
            }
        }

        private static string BuildHintMarkdown(string message)
        {
            return "> " + (string.IsNullOrWhiteSpace(message) ? "暂无分析正文。" : message.Trim());
        }

        private static string BuildDowntimeHint(IList<DowntimeWindow> windows)
        {
            if (windows == null || windows.Count == 0)
            {
                return "当天未识别到连续停机窗口";
            }

            var longest = windows.OrderByDescending(w => w.DurationHours).ThenBy(w => w.StartHour).First();
            return "最长停机 " + HourRange(longest.StartHour, longest.EndHour) + "，持续 " + longest.DurationHours + " 小时";
        }

        private static string BuildLastDayDeltaHint(WeeklyProdData data)
        {
            if (data == null || data.LastDay == null || data.LastDayDelta == null)
            {
                return "最后一天与周均对比数据不足";
            }

            return "最后一天 vs 周均：产量 " + FormatSignedPercent(data.LastDayDelta.TotalDelta) + "，良率 " + FormatSignedPercent(data.LastDayDelta.YieldDelta);
        }

        private static string BuildTopAlarmHint(IList<AlarmCategoryStat> topAlarms)
        {
            if (topAlarms == null || topAlarms.Count == 0)
            {
                return "当天暂无主导报警类别";
            }

            var top = topAlarms[0];
            return top.Code + " 占比最高，累计 " + FormatDuration(top.DurationSeconds);
        }

        private static string HourLabel(int hour)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:00", hour);
        }

        private static string DayLabel(DateTime day)
        {
            return day.ToString("MM-dd", CultureInfo.InvariantCulture);
        }

        private static string HourRange(int startHour)
        {
            return HourRange(startHour, (startHour + 1) % 24);
        }

        private static string HourRange(int startHour, int endHour)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:00-{1:00}:00", startHour, endHour);
        }

        private static string FormatInt(int value)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        private static string FormatPercent(double value)
        {
            return (value * 100d).ToString("0.00", CultureInfo.InvariantCulture) + "%";
        }

        private static string FormatSignedPercent(double value)
        {
            return value >= 0
                ? "+" + (value * 100d).ToString("0.00", CultureInfo.InvariantCulture) + "%"
                : (value * 100d).ToString("0.00", CultureInfo.InvariantCulture) + "%";
        }

        private static string FormatSeconds(double seconds)
        {
            return seconds.ToString("0.0", CultureInfo.InvariantCulture) + "s";
        }

        private static string FormatDuration(double seconds)
        {
            if (seconds <= 0)
            {
                return "0m";
            }

            var minutes = seconds / 60d;
            if (minutes >= 60d)
            {
                return (minutes / 60d).ToString("0.0", CultureInfo.InvariantCulture) + "h";
            }

            return minutes.ToString("0.0", CultureInfo.InvariantCulture) + "m";
        }
    }

    internal static class ReportAnalysisMarkdownExtractor
    {
        public static string Extract(ReportType type, string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown))
            {
                return string.Empty;
            }

            switch (type)
            {
                case ReportType.DailyProd:
                    {
                        var modernDailyProd = ExtractBetween(markdown,
                            new[] { "## 趋势洞察" },
                            new[] { "\n## 注意事项" });
                        if (!string.IsNullOrWhiteSpace(modernDailyProd))
                        {
                            return modernDailyProd;
                        }

                        return ExtractDailyLegacy(markdown, "## 产能与良率诊断");
                    }

                case ReportType.DailyAlarm:
                    {
                        var modernDailyAlarm = ExtractBetween(markdown,
                            new[] { "## 当日观察" },
                            new[] { "\n## 注意事项" });
                        if (!string.IsNullOrWhiteSpace(modernDailyAlarm))
                        {
                            return modernDailyAlarm;
                        }

                        return ExtractDailyLegacy(markdown, "## 概览结论");
                    }

                case ReportType.WeeklyProd:
                    return ExtractWeekly(markdown);

                case ReportType.WeeklyAlarm:
                    return ExtractWeekly(markdown);

                default:
                    return string.Empty;
            }
        }

        private static string ExtractWeekly(string markdown)
        {
            var modern = ExtractBetween(markdown,
                new[] { "## AI 周度总结" },
                new[] { "\n## 异常/缺失" });
            if (!string.IsNullOrWhiteSpace(modern))
            {
                return modern;
            }

            var legacy = ExtractFromNthHeading(markdown, "## 周度KPI", 2, new[] { "\n## 异常/缺失" });
            if (!string.IsNullOrWhiteSpace(legacy))
            {
                return legacy;
            }

            return string.Empty;
        }

        private static string ExtractDailyLegacy(string markdown, string startHeading)
        {
            if (string.IsNullOrWhiteSpace(markdown) || string.IsNullOrWhiteSpace(startHeading))
            {
                return string.Empty;
            }

            var start = markdown.IndexOf(startHeading, StringComparison.Ordinal);
            if (start < 0)
            {
                return string.Empty;
            }

            var noteHeading = "\n## 注意事项";
            var firstNote = markdown.IndexOf(noteHeading, start + startHeading.Length, StringComparison.Ordinal);
            if (firstNote < 0)
            {
                return markdown.Substring(start).Trim();
            }

            var secondNote = markdown.IndexOf(noteHeading, firstNote + noteHeading.Length, StringComparison.Ordinal);
            var end = secondNote >= 0 ? secondNote : markdown.Length;
            if (end <= start)
            {
                return string.Empty;
            }

            return markdown.Substring(start, end - start).Trim();
        }

        private static string ExtractBetween(string markdown, IEnumerable<string> startMarkers, IEnumerable<string> endMarkers)
        {
            var start = FindFirst(markdown, startMarkers);
            if (start < 0)
            {
                return string.Empty;
            }

            var end = FindFirstAfter(markdown, endMarkers, start + 1);
            if (end < 0)
            {
                end = markdown.Length;
            }

            if (end <= start)
            {
                return string.Empty;
            }

            return markdown.Substring(start, end - start).Trim();
        }

        private static string ExtractFromNthHeading(string markdown, string heading, int occurrence, IEnumerable<string> endMarkers)
        {
            if (string.IsNullOrWhiteSpace(markdown) || string.IsNullOrWhiteSpace(heading) || occurrence <= 0)
            {
                return string.Empty;
            }

            var start = IndexOfNth(markdown, heading, occurrence);
            if (start < 0)
            {
                return string.Empty;
            }

            var end = FindFirstAfter(markdown, endMarkers, start + heading.Length);
            if (end < 0)
            {
                end = markdown.Length;
            }

            if (end <= start)
            {
                return string.Empty;
            }

            return markdown.Substring(start, end - start).Trim();
        }

        private static int FindFirst(string text, IEnumerable<string> markers)
        {
            if (string.IsNullOrWhiteSpace(text) || markers == null)
            {
                return -1;
            }

            var indexes = markers
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => text.IndexOf(m, StringComparison.Ordinal))
                .Where(i => i >= 0)
                .ToList();

            return indexes.Count > 0 ? indexes.Min() : -1;
        }

        private static int FindFirstAfter(string text, IEnumerable<string> markers, int startIndex)
        {
            if (string.IsNullOrWhiteSpace(text) || markers == null)
            {
                return -1;
            }

            var indexes = markers
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => text.IndexOf(m, startIndex, StringComparison.Ordinal))
                .Where(i => i >= 0)
                .ToList();

            return indexes.Count > 0 ? indexes.Min() : -1;
        }

        private static int IndexOfNth(string text, string value, int occurrence)
        {
            var index = -1;
            var count = 0;
            var start = 0;

            while (start < text.Length)
            {
                index = text.IndexOf(value, start, StringComparison.Ordinal);
                if (index < 0)
                {
                    return -1;
                }

                count++;
                if (count == occurrence)
                {
                    return index;
                }

                start = index + value.Length;
            }

            return -1;
        }
    }
}
