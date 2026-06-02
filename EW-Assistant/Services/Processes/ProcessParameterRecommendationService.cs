using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessParameterRecommendationService
    {
        private const int MaxSnPerVariant = 800;
        private const int MinimumRecommendedSampleCount = 5;

        private readonly ProcessBarcodeDataService _barcodeDataService = new ProcessBarcodeDataService();
        private readonly FixedProcessParameterDataService _fixedDataService = new FixedProcessParameterDataService();

        public ProcessParameterRecommendationReport BuildReport(
            ProcessDataSourceConfig config,
            IEnumerable<DateTime> queryDates)
        {
            return BuildReport(config, queryDates, string.Empty);
        }

        public ProcessParameterRecommendationReport BuildReport(
            ProcessDataSourceConfig config,
            IEnumerable<DateTime> queryDates,
            string variantCode)
        {
            var dates = NormalizeDates(queryDates);
            var targetVariantCode = ResolveVariantCode(variantCode);
            var report = new ProcessParameterRecommendationReport
            {
                GeneratedAt = DateTime.Now,
                DateRangeText = FormatDateRange(dates),
                TargetVariantCode = targetVariantCode
            };

            var stats = new Dictionary<string, MutableParameterStats>(StringComparer.OrdinalIgnoreCase);
            var variantSampleSummaries = new List<string>();

            if (config == null || !config.HasQueryPath)
            {
                variantSampleSummaries.Add("SN根目录未配置");
            }
            else
            {
                var batch = _barcodeDataService.LoadRecommendationSamples(
                    config,
                    dates,
                    targetVariantCode,
                    MaxSnPerVariant);
                variantSampleSummaries.AddRange(batch.VariantSampleSummaries);
                foreach (var sample in batch.Samples)
                {
                    var status = ResolveResultStatus(sample.Values);
                    foreach (var value in sample.Values)
                        AddResultValue(stats, sample.VariantCode, sample.VariantName, value, status);
                }
            }

            var fixedSheets = _fixedDataService.LoadSheets(config, targetVariantCode)
                .Where(sheet => IsFixedSheetIncluded(config, sheet))
                .ToList();
            AddFixedParameterStats(stats, fixedSheets);
            AddFixedPromptItems(report, fixedSheets);

            foreach (var item in BuildRecommendationItems(stats))
                report.Items.Add(item);

            report.StatusText = report.Items.Count == 0
                ? "当前数据不足以形成参数推荐，请确认日期范围内已有 " + FormatVariantName(targetVariantCode) + " 的出站数据、压力曲线或固定参数。"
                : "已生成 " + report.Items.Count.ToString(CultureInfo.InvariantCulture) + " 条推荐参数；样本：" + string.Join("，", variantSampleSummaries);
            report.PromptText = BuildPrompt(report);
            return report;
        }

        private static void AddFixedParameterStats(
            IDictionary<string, MutableParameterStats> stats,
            IEnumerable<FixedProcessParameterSheet> fixedSheets)
        {
            foreach (var sheet in fixedSheets ?? Enumerable.Empty<FixedProcessParameterSheet>())
            {
                var variantCode = ResolveVariantCode(sheet.SourceName);
                if (string.IsNullOrWhiteSpace(variantCode) || sheet.ChartSeries == null)
                    continue;

                foreach (var series in sheet.ChartSeries)
                {
                    if (series?.Points == null || series.Points.Count < MinimumRecommendedSampleCount)
                        continue;

                    var name = sheet.DisplayName + " / " + series.Name;
                    var stat = GetOrCreateStats(stats, variantCode, variantCode, "固定工艺参数", name, "固定参数");
                    foreach (var point in series.Points)
                        stat.AllValues.Add(point.Y);
                }
            }
        }

        private static void AddFixedPromptItems(
            ProcessParameterRecommendationReport report,
            IEnumerable<FixedProcessParameterSheet> fixedSheets)
        {
            if (report == null)
                return;

            foreach (var sheet in fixedSheets ?? Enumerable.Empty<FixedProcessParameterSheet>())
            {
                report.FixedItems.Add(new ProcessFixedParameterPromptItem
                {
                    VariantName = ResolveVariantCode(sheet.SourceName),
                    Name = sheet.DisplayName,
                    Type = sheet.IsImage ? "图片" : "表格",
                    Path = sheet.FilePath,
                    Summary = BuildFixedSheetSummary(sheet)
                });
            }
        }

        private static bool IsFixedSheetIncluded(ProcessDataSourceConfig config, FixedProcessParameterSheet sheet)
        {
            if (sheet == null || !sheet.CanIncludeInPrompt || string.IsNullOrWhiteSpace(sheet.PromptKey))
                return false;

            var excludedKeys = config?.FixedParameterPromptExcludedKeys ?? new List<string>();
            return !excludedKeys.Any(x => string.Equals(x, sheet.PromptKey, StringComparison.OrdinalIgnoreCase));
        }

        private static string BuildFixedSheetSummary(FixedProcessParameterSheet sheet)
        {
            if (sheet == null)
                return string.Empty;

            if (sheet.IsImage)
                return "压印均匀度图片";

            var rowCount = sheet.Table?.Rows.Count ?? 0;
            var columnNames = sheet.Table == null
                ? new List<string>()
                : sheet.Table.Columns
                    .Cast<DataColumn>()
                    .Select(x => x.ColumnName)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Take(8)
                    .ToList();
            var seriesNames = sheet.ChartSeries?
                .Select(x => x.Name)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Take(8)
                .ToList() ?? new List<string>();

            var parts = new List<string>
            {
                "行数=" + rowCount.ToString(CultureInfo.InvariantCulture)
            };
            if (columnNames.Count > 0)
                parts.Add("字段=" + string.Join("/", columnNames));
            if (seriesNames.Count > 0)
                parts.Add("曲线=" + string.Join("/", seriesNames));

            return string.Join("；", parts);
        }

        private static IEnumerable<ProcessParameterRecommendationItem> BuildRecommendationItems(
            IDictionary<string, MutableParameterStats> stats)
        {
            return stats.Values
                .Select(CreateRecommendationItem)
                .Where(x => x != null)
                .OrderBy(x => x.VariantName, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(x => x.Score)
                .ThenBy(x => x.ParameterName, StringComparer.OrdinalIgnoreCase)
                .Take(40)
                .ToList();
        }

        private static ProcessParameterRecommendationItem CreateRecommendationItem(MutableParameterStats stat)
        {
            if (stat == null || stat.AllValues.Count < MinimumRecommendedSampleCount)
                return null;

            var basis = stat.OkValues.Count >= MinimumRecommendedSampleCount
                ? stat.OkValues
                : stat.AllValues;
            if (basis.Count < MinimumRecommendedSampleCount)
                return null;

            var p10 = Percentile(basis, 0.10);
            var p90 = Percentile(basis, 0.90);
            var median = Percentile(basis, 0.50);
            var reason = "基于" + (basis == stat.OkValues ? "OK样本" : "全部样本")
                + "P10-P90稳定区间";

            var score = (double)basis.Count;
            if (stat.NgValues.Count >= MinimumRecommendedSampleCount && stat.OkValues.Count >= MinimumRecommendedSampleCount)
            {
                var okMedian = Percentile(stat.OkValues, 0.50);
                var ngMedian = Percentile(stat.NgValues, 0.50);
                var delta = ngMedian - okMedian;
                reason += "，NG中位数偏移 " + FormatNumber(delta);
                score += Math.Min(100d, Math.Abs(delta) * 10d);
            }

            return new ProcessParameterRecommendationItem
            {
                VariantCode = stat.VariantCode,
                VariantName = stat.VariantName,
                Category = stat.Category,
                ParameterName = stat.Name,
                Source = stat.Source,
                SampleCount = basis.Count,
                MedianText = FormatNumber(median),
                SuggestedRange = FormatNumber(p10) + " ~ " + FormatNumber(p90),
                ConfidenceText = BuildConfidenceText(basis.Count),
                Reason = reason,
                Score = score
            };
        }

        private static string BuildConfidenceText(int sampleCount)
        {
            if (sampleCount >= 50)
                return "高";

            if (sampleCount >= 15)
                return "中";

            return "低";
        }

        private static void AddResultValue(
            IDictionary<string, MutableParameterStats> stats,
            string variantCode,
            string variantName,
            ProcessDataValue item,
            ProcessSampleStatus status)
        {
            if (item == null || ShouldSkipValue(item))
                return;

            if (!TryExtractNumber(item.Value, out var number))
                return;

            var stat = GetOrCreateStats(stats, variantCode, variantName, item.Category, item.Name, item.Source);
            stat.AllValues.Add(number);
            if (status == ProcessSampleStatus.Ok)
                stat.OkValues.Add(number);
            else if (status == ProcessSampleStatus.Ng)
                stat.NgValues.Add(number);
        }

        private static MutableParameterStats GetOrCreateStats(
            IDictionary<string, MutableParameterStats> stats,
            string variantCode,
            string variantName,
            string category,
            string name,
            string source)
        {
            var normalizedVariant = ResolveVariantCode(variantCode);
            var key = normalizedVariant + "|" + (category ?? string.Empty) + "|" + (name ?? string.Empty) + "|" + (source ?? string.Empty);
            if (stats.TryGetValue(key, out var stat))
                return stat;

            stat = new MutableParameterStats
            {
                VariantCode = normalizedVariant,
                VariantName = string.IsNullOrWhiteSpace(variantName) ? normalizedVariant : variantName,
                Category = category ?? string.Empty,
                Name = name ?? string.Empty,
                Source = source ?? string.Empty
            };
            stats[key] = stat;
            return stat;
        }

        private static bool ShouldSkipValue(ProcessDataValue item)
        {
            var category = item.Category ?? string.Empty;
            var name = item.Name ?? string.Empty;
            if (string.Equals(category, "数据文件", StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.Equals(name, "HSN", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "SN", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Time", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "时间", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "曲线点数", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "数据序号", StringComparison.OrdinalIgnoreCase)
                || name.IndexOf("文件", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            return false;
        }

        private static ProcessSampleStatus ResolveResultStatus(ProcessBarcodeQueryResult result)
        {
            if (result == null)
                return ProcessSampleStatus.Unknown;

            return ResolveResultStatus(result.Values);
        }

        private static ProcessSampleStatus ResolveResultStatus(IEnumerable<ProcessDataValue> values)
        {
            foreach (var value in values ?? Enumerable.Empty<ProcessDataValue>())
            {
                var name = value.Name ?? string.Empty;
                if (name.IndexOf("OKNG", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("判定", StringComparison.OrdinalIgnoreCase) < 0
                    && name.IndexOf("结果", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                var text = (value.Value ?? string.Empty).Trim();
                if (text.IndexOf("NG", StringComparison.OrdinalIgnoreCase) >= 0
                    || text.IndexOf("FAIL", StringComparison.OrdinalIgnoreCase) >= 0
                    || text.IndexOf("不良", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ProcessSampleStatus.Ng;
                }

                if (text.IndexOf("OK", StringComparison.OrdinalIgnoreCase) >= 0
                    || text.IndexOf("PASS", StringComparison.OrdinalIgnoreCase) >= 0
                    || text.IndexOf("良品", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ProcessSampleStatus.Ok;
                }
            }

            return ProcessSampleStatus.Unknown;
        }

        private static bool TryExtractNumber(string text, out double value)
        {
            value = 0;
            var normalized = (text ?? string.Empty).Trim().Replace(",", string.Empty);
            var match = Regex.Match(normalized, @"[-+]?\d+(?:\.\d+)?");
            if (!match.Success)
                return false;

            return double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static double Percentile(IEnumerable<double> values, double percentile)
        {
            var sorted = (values ?? Enumerable.Empty<double>())
                .OrderBy(x => x)
                .ToList();
            if (sorted.Count == 0)
                return 0;

            if (sorted.Count == 1)
                return sorted[0];

            var position = (sorted.Count - 1) * percentile;
            var lower = (int)Math.Floor(position);
            var upper = (int)Math.Ceiling(position);
            if (lower == upper)
                return sorted[lower];

            var weight = position - lower;
            return sorted[lower] + (sorted[upper] - sorted[lower]) * weight;
        }

        private static IReadOnlyList<DateTime> NormalizeDates(IEnumerable<DateTime> queryDates)
        {
            return (queryDates ?? Enumerable.Empty<DateTime>())
                .Select(x => x.Date)
                .Distinct()
                .OrderBy(x => x)
                .ToList();
        }

        private static string FormatDateRange(IReadOnlyList<DateTime> dates)
        {
            if (dates == null || dates.Count == 0)
                return string.Empty;

            return dates.First().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + " 至 "
                + dates.Last().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string FormatVariantName(string variantCode)
        {
            var code = ResolveVariantCode(variantCode);
            return string.IsNullOrWhiteSpace(code) ? "LG / SM" : code;
        }

        private static string ResolveVariantCode(string text)
        {
            var value = (text ?? string.Empty).Trim().ToUpperInvariant();
            if (value.IndexOf("LG", StringComparison.OrdinalIgnoreCase) >= 0)
                return "LG";

            if (value.IndexOf("SM", StringComparison.OrdinalIgnoreCase) >= 0)
                return "SM";

            return value;
        }

        private static string BuildPrompt(ProcessParameterRecommendationReport report)
        {
            var targetVariant = FormatVariantName(report.TargetVariantCode);
            var sb = new StringBuilder();
            sb.AppendLine("你是 B2B 工艺参数工程师。请基于以下本地统计摘要，输出 " + targetVariant + " 的推荐参数。");
            sb.AppendLine("要求：给出推荐范围、调整方向、置信度、依据字段、风险提醒和需要现场验证的项目。不要引入未选择类型的数据。");
            sb.AppendLine();
            sb.AppendLine("当前类型：" + targetVariant);
            sb.AppendLine("日期范围：" + (report.DateRangeText ?? string.Empty));
            sb.AppendLine("本地状态：" + (report.StatusText ?? string.Empty));
            sb.AppendLine("已选择固定工艺参数：");
            if (report.FixedItems.Count == 0)
            {
                sb.AppendLine("- 未选择固定工艺参数项。");
            }
            else
            {
                foreach (var item in report.FixedItems.Take(40))
                {
                    sb.AppendLine("- 类型=" + item.VariantName
                        + "；名称=" + item.Name
                        + "；数据类型=" + item.Type
                        + "；摘要=" + item.Summary
                        + "；路径=" + item.Path);
                }
            }

            sb.AppendLine("候选参数：");

            foreach (var item in report.Items.Take(30))
            {
                sb.AppendLine("- 类型=" + item.VariantName
                    + "；参数=" + item.ParameterName
                    + "；类别=" + item.Category
                    + "；推荐范围=" + item.SuggestedRange
                    + "；中位数=" + item.MedianText
                    + "；样本数=" + item.SampleCount.ToString(CultureInfo.InvariantCulture)
                    + "；置信度=" + item.ConfidenceText
                    + "；依据=" + item.Reason);
            }

            sb.AppendLine();
            sb.AppendLine("请按 Markdown 表格输出，并在最后给出 3 条最优先验证建议。");
            return sb.ToString();
        }

        private sealed class MutableParameterStats
        {
            public string VariantCode { get; set; } = string.Empty;
            public string VariantName { get; set; } = string.Empty;
            public string Category { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string Source { get; set; } = string.Empty;
            public List<double> AllValues { get; } = new List<double>();
            public List<double> OkValues { get; } = new List<double>();
            public List<double> NgValues { get; } = new List<double>();
        }

        private enum ProcessSampleStatus
        {
            Unknown,
            Ok,
            Ng
        }
    }

    public sealed class ProcessParameterRecommendationReport
    {
        public DateTime GeneratedAt { get; set; }
        public string TargetVariantCode { get; set; } = string.Empty;
        public string DateRangeText { get; set; } = string.Empty;
        public string StatusText { get; set; } = string.Empty;
        public string PromptText { get; set; } = string.Empty;
        public List<ProcessParameterRecommendationItem> Items { get; } = new List<ProcessParameterRecommendationItem>();
        public List<ProcessFixedParameterPromptItem> FixedItems { get; } = new List<ProcessFixedParameterPromptItem>();
    }

    public sealed class ProcessFixedParameterPromptItem
    {
        public string VariantName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
    }

    public sealed class ProcessParameterRecommendationItem
    {
        public string VariantCode { get; set; } = string.Empty;
        public string VariantName { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string ParameterName { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public int SampleCount { get; set; }
        public string MedianText { get; set; } = string.Empty;
        public string SuggestedRange { get; set; } = string.Empty;
        public string ConfidenceText { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public double Score { get; set; }
    }
}
