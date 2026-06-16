using EW_Assistant.Warnings;
using Microsoft.VisualBasic.FileIO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessAnalysisPayloadService
    {
        private const double MinimumJumpDrop = 0.005;
        private const double MinimumJumpPressure = 8.0;
        private const int PlateauSegmentWindowSize = 6;
        private const int PlateauRecoverySegmentCount = 8;
        private const double AbnormalPlateauMinAxisSpan = 0.04;
        private const double AbnormalPlateauSlopeRatio = 0.12;
        private const double AbnormalPlateauRecoverySlopeRatio = 0.45;
        private const int MinimumMetricSampleCount = 5;
        private const int MaxCompensationMetrics = 10;
        private const double ZeroValueTolerance = 0.0000000001;
        private const double TinyFloatPlaceholderTolerance = 1E-20;
        private const int MinimumValidPressureCurvePointCount = 20;
        private const int RecentWindowActiveDateCount = 7;
        private const int MaxPressureCurveEvidencePointCount = 160;
        private const string MissingEffectiveJumpKind = "未出现有效跳变";

        private static readonly string[] HeightMetrics =
        {
            "S2_测B2B组装后高度点1",
            "S2_测B2B组装后高度点2",
            "S2_测B2B组装后高度点3",
            "S2_测B2B组装后高度点4",
            "S2_FCM测高上",
            "S2_FCM测高下"
        };

        private static readonly string[] PressureMetrics =
        {
            "S2_扣B2B峰值",
            "S2_扣B2B谷值"
        };

        public ProcessAnalysisPayload BuildPayload(
            ProcessDataSourceConfig config,
            IEnumerable<DateTime> queryDates,
            string variantCode,
            string processName,
            string dateRangeText)
        {
            var dates = NormalizeDates(queryDates);
            var variant = NormalizeVariantCode(variantCode);
            var rangeText = !string.IsNullOrWhiteSpace(dateRangeText)
                ? dateRangeText
                : FormatDateRange(dates);
            var rootPath = ResolveVariantRootPath(config, variant);

            var metricValues = new Dictionary<string, MetricAccumulator>(StringComparer.OrdinalIgnoreCase);
            var outboundRecords = new List<OutboundProcessRecord>();
            var allPressureFeatures = new List<PressureCurveFeatureSummary>();
            var outboundSnSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var date in dates)
            {
                var dateText = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var dateRoot = BuildDateRoot(rootPath, config, date);
                var outputFile = BuildRelativePath(dateRoot, config?.OutputDataRelativePath);

                if (!string.IsNullOrWhiteSpace(outputFile) && File.Exists(outputFile))
                {
                    foreach (var record in ReadCsvRecords(outputFile))
                    {
                        var sn = GetFirstValue(record, "HSN", "SN", "HSG_SN", "HSG SN", "HSG条码", "产品条码").Trim();
                        if (string.IsNullOrWhiteSpace(sn))
                            continue;

                        outboundSnSet.Add(sn);
                        outboundRecords.Add(new OutboundProcessRecord
                        {
                            Sn = sn,
                            DateText = dateText,
                            Record = record
                        });
                    }
                }
            }

            foreach (var date in dates)
            {
                var dateText = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var dateRoot = BuildDateRoot(rootPath, config, date);
                var pressureRoot = BuildRelativePath(dateRoot, config?.PressureCurveDataRelativePath);
                var pressureFiles = EnumeratePressureCurveFilesSafe(pressureRoot, "*.csv").ToList();
                foreach (var file in pressureFiles)
                {
                    var feature = TryReadPressureCurve(file);
                    if (feature == null)
                        continue;

                    ApplyPressureCurveMetadata(feature, file, pressureRoot, dateText);
                    if (ShouldExcludePressureCurveFeature(feature))
                        continue;

                    allPressureFeatures.Add(feature);
                }
            }

            var matchedSnSet = BuildMatchedSnSet(outboundSnSet, allPressureFeatures);
            var alignedOutboundRecords = outboundRecords
                .Where(x => matchedSnSet.Contains(x.Sn))
                .ToList();
            var pressureFeatures = allPressureFeatures
                .Where(x => matchedSnSet.Contains(x.Sn))
                .ToList();
            foreach (var outboundRecord in alignedOutboundRecords)
                AddRecordMetricValues(metricValues, outboundRecord.Record, outboundRecord.DateText, outboundRecord.Sn);

            var outboundRecordCountByDate = BuildOutboundCountByDate(alignedOutboundRecords);
            var pressureCurveFileCountByDate = BuildPressureCountByDate(pressureFeatures);
            var processMetricStatistics = BuildProcessMetricStatistics(metricValues);
            var dailyTrends = BuildDailyTrendsJson(
                dates,
                alignedOutboundRecords,
                pressureFeatures);
            var recentDateTexts = SelectRecentDateTexts(dailyTrends, RecentWindowActiveDateCount);
            var periodSummary = BuildPeriodSummaryJson(dailyTrends);
            var recentWindow = BuildRecentWindowJson(dailyTrends, recentDateTexts);
            var recentAnomalies = BuildRecentAnomaliesJson(dailyTrends, metricValues.Values, recentDateTexts);
            var data = new JObject
            {
                ["schema_version"] = "b2b_process_analysis_v2_6",
                ["process"] = string.IsNullOrWhiteSpace(processName) ? "B2B" : processName,
                ["analysis_mode"] = "single_variant_process_metric_analysis",
                ["data_scope"] = new JObject
                {
                    ["variant"] = variant,
                    ["date_range"] = new JObject
                    {
                        ["start"] = dates.Count == 0 ? string.Empty : dates.First().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["end"] = dates.Count == 0 ? string.Empty : dates.Last().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["label"] = rangeText
                    },
                    ["source"] = "local_preprocessed"
                },
                ["input_notes"] = new JArray(
                    "本次分析仅使用出站数据与压力曲线均存在的SN样本。",
                    "出站数据按有效SN记录统计，空SN行不进入核心统计。",
                    "压力曲线按有效PressureData CSV统计，空SN曲线和明显无效曲线不进入核心统计。",
                    "未出现有效跳变是压力曲线关注状态，不等同产品OKNG或不良率。"),
                ["data_overview"] = new JObject
                {
                    ["metric_composition"] = new JArray(
                        "出站过程指标：组装高度、组装压力、组装对位补偿",
                        "压力曲线特征：最大压力、跳变类型、正常跳变、异常平台、未出现有效跳变"),
                    ["sample_situation"] = new JObject
                    {
                        ["aligned_outbound_records"] = alignedOutboundRecords.Count,
                        ["aligned_unique_sn"] = matchedSnSet.Count,
                        ["pressure_curve_files"] = pressureFeatures.Count,
                        ["pressure_curve_unique_sn"] = pressureFeatures
                            .Where(x => !string.IsNullOrWhiteSpace(x.Sn))
                            .Select(x => x.Sn)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .Count()
                    },
                    ["data_range"] = BuildActiveDateCoverageJson(
                        dates,
                        outboundRecordCountByDate,
                        pressureCurveFileCountByDate)
                },
                ["period_summary"] = periodSummary,
                ["daily_trends"] = dailyTrends,
                ["recent_window"] = recentWindow,
                ["recent_anomalies"] = recentAnomalies,
                ["process_metric_statistics"] = processMetricStatistics,
                ["pressure_curve_statistics"] = BuildPressureCurveStatisticsJson(pressureFeatures),
                ["data_limitations"] = BuildDataLimitations(processMetricStatistics)
            };

            return new ProcessAnalysisPayload
            {
                ProcessTask = BuildProcessTask(variant, rangeText),
                ProcessDataJson = data.ToString(Formatting.None),
                ProcessData = data,
                OutboundRecordCount = alignedOutboundRecords.Count,
                PressureCurveFileCount = pressureFeatures.Count,
                ProcessMetricStatCount = processMetricStatistics.Count
            };
        }

        public ProcessAnalysisPayload BuildMachineComparisonPayload(
            ProcessDataSourceConfig config,
            IEnumerable<DateTime> queryDates,
            IEnumerable<ProcessMachineComparisonSlot> machineSlots,
            string processName,
            string dateRangeText)
        {
            var dates = NormalizeDates(queryDates);
            var rangeText = !string.IsNullOrWhiteSpace(dateRangeText)
                ? dateRangeText
                : FormatDateRange(dates);
            var slots = NormalizeMachineComparisonSlots(machineSlots).ToList();
            var machineResults = slots
                .Select(slot => BuildMachineComparisonResult(config, dates, slot, processName, rangeText))
                .ToList();

            var machines = BuildMachineComparisonMachinesJson(machineResults);
            var machineSummaries = BuildMachineComparisonSummariesJson(machineResults);
            var dailyComparison = BuildDailyMachineComparisonJson(dates, machineResults);
            var metricDifferences = BuildMetricDifferencesJson(machineResults);
            var dataQualityNotes = BuildMachineComparisonDataQualityNotes(machineResults, metricDifferences);
            var overview = BuildMachineComparisonOverviewJson(machineResults, metricDifferences, dataQualityNotes);
            var data = new JObject
            {
                ["schema_version"] = "b2b_machine_comparison_v1",
                ["process"] = string.IsNullOrWhiteSpace(processName) ? "B2B" : processName,
                ["analysis_mode"] = "multi_machine_comparison",
                ["data_scope"] = new JObject
                {
                    ["date_range"] = new JObject
                    {
                        ["start"] = dates.Count == 0 ? string.Empty : dates.First().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["end"] = dates.Count == 0 ? string.Empty : dates.Last().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["label"] = rangeText
                    },
                    ["source"] = "local_preprocessed",
                    ["date_policy"] = "union"
                },
                ["input_notes"] = new JArray(
                    "每台设备内部仍按出站数据与压力曲线均存在的SN样本建模。",
                    "不同设备之间不按SN互相匹配；本报告比较设备级过程表现。",
                    "日期口径采用并集，某设备某日缺数据只作为数据质量提示，不直接判定为设备异常。"),
                ["machines"] = machines,
                ["machine_summaries"] = machineSummaries,
                ["comparison_overview"] = overview,
                ["daily_comparison"] = dailyComparison,
                ["metric_differences"] = metricDifferences,
                ["data_quality_notes"] = dataQualityNotes
            };

            return new ProcessAnalysisPayload
            {
                ProcessTask = BuildMachineComparisonProcessTask(rangeText, machineResults),
                ProcessDataJson = data.ToString(Formatting.None),
                ProcessData = data,
                OutboundRecordCount = machineResults.Sum(x => x.Payload?.OutboundRecordCount ?? 0),
                PressureCurveFileCount = machineResults.Sum(x => x.Payload?.PressureCurveFileCount ?? 0),
                ProcessMetricStatCount = metricDifferences.Count
            };
        }

        private MachineComparisonBuildResult BuildMachineComparisonResult(
            ProcessDataSourceConfig sourceConfig,
            IReadOnlyList<DateTime> dates,
            ProcessMachineComparisonSlot slot,
            string processName,
            string rangeText)
        {
            var result = new MachineComparisonBuildResult { Slot = slot ?? new ProcessMachineComparisonSlot() };
            try
            {
                if (string.IsNullOrWhiteSpace(result.Slot.RootPath))
                {
                    result.StatusCode = "missing_path";
                    result.StatusText = "未配置路径";
                    return result;
                }

                if (!Directory.Exists(result.Slot.RootPath))
                {
                    result.StatusCode = "path_not_found";
                    result.StatusText = "路径不可访问";
                    return result;
                }

                var config = (sourceConfig ?? new ProcessDataSourceConfig()).Clone();
                config.LgDataRootPath = result.Slot.RootPath;
                config.SmDataRootPath = result.Slot.RootPath;
                result.Payload = BuildPayload(config, dates, "LG", processName, rangeText);
                result.StatusCode = result.Payload != null && result.Payload.PressureCurveFileCount > 0 && result.Payload.OutboundRecordCount > 0
                    ? "ready"
                    : "no_aligned_samples";
                result.StatusText = string.Equals(result.StatusCode, "ready", StringComparison.Ordinal)
                    ? "可对比"
                    : "无对齐样本";
                return result;
            }
            catch (Exception ex)
            {
                result.StatusCode = "build_failed";
                result.StatusText = "建模失败";
                result.Error = ex.Message;
                return result;
            }
        }

        private static IEnumerable<ProcessMachineComparisonSlot> NormalizeMachineComparisonSlots(IEnumerable<ProcessMachineComparisonSlot> slots)
        {
            foreach (var slot in slots ?? Enumerable.Empty<ProcessMachineComparisonSlot>())
            {
                if (slot == null)
                    continue;

                var code = string.IsNullOrWhiteSpace(slot.SlotCode) ? "machine" : slot.SlotCode.Trim();
                yield return new ProcessMachineComparisonSlot
                {
                    SlotCode = code,
                    DisplayName = string.IsNullOrWhiteSpace(slot.DisplayName) ? code : slot.DisplayName.Trim(),
                    RootPath = (slot.RootPath ?? string.Empty).Trim(),
                    IsBaseline = slot.IsBaseline
                };
            }
        }

        private static JArray BuildMachineComparisonMachinesJson(IReadOnlyList<MachineComparisonBuildResult> results)
        {
            var array = new JArray();
            foreach (var item in results ?? Array.Empty<MachineComparisonBuildResult>())
            {
                var summary = ExtractMachineSummary(item);
                array.Add(new JObject
                {
                    ["slot"] = item.Slot.SlotCode,
                    ["display_name"] = item.Slot.DisplayName,
                    ["is_baseline"] = item.Slot.IsBaseline,
                    ["root_path_label"] = BuildPathLabel(item.Slot.RootPath),
                    ["data_status"] = item.StatusCode,
                    ["data_status_text"] = item.StatusText,
                    ["error"] = item.Error ?? string.Empty,
                    ["aligned_unique_sn"] = summary.AlignedUniqueSn,
                    ["active_date_count"] = summary.ActiveDateCount,
                    ["pressure_curve_files"] = summary.PressureCurveFiles,
                    ["concern_curve_rate"] = ToNumberToken(summary.ConcernCurveRate)
                });
            }

            return array;
        }

        private static JArray BuildMachineComparisonSummariesJson(IReadOnlyList<MachineComparisonBuildResult> results)
        {
            var array = new JArray();
            foreach (var item in results ?? Array.Empty<MachineComparisonBuildResult>())
            {
                var summary = ExtractMachineSummary(item);
                array.Add(new JObject
                {
                    ["slot"] = item.Slot.SlotCode,
                    ["display_name"] = item.Slot.DisplayName,
                    ["is_baseline"] = item.Slot.IsBaseline,
                    ["data_status"] = item.StatusCode,
                    ["data_status_text"] = item.StatusText,
                    ["sample_situation"] = CloneObject(item.Payload?.ProcessData?["data_overview"]?["sample_situation"]),
                    ["period_summary"] = CloneObject(item.Payload?.ProcessData?["period_summary"]),
                    ["recent_window"] = CloneObject(item.Payload?.ProcessData?["recent_window"]),
                    ["jump_type_counts"] = CloneObject(item.Payload?.ProcessData?["pressure_curve_statistics"]?["jump_type_counts"]),
                    ["top_metrics"] = CloneTopMetrics(item.Payload?.ProcessData?["process_metric_statistics"] as JArray, 8),
                    ["summary_values"] = new JObject
                    {
                        ["aligned_unique_sn"] = summary.AlignedUniqueSn,
                        ["active_date_count"] = summary.ActiveDateCount,
                        ["pressure_curve_files"] = summary.PressureCurveFiles,
                        ["concern_curve_count"] = summary.ConcernCurveCount,
                        ["concern_curve_rate"] = ToNumberToken(summary.ConcernCurveRate),
                        ["abnormal_jump"] = summary.AbnormalJump,
                        ["missing_effective_jump"] = summary.MissingEffectiveJump
                    }
                });
            }

            return array;
        }

        private static JObject BuildMachineComparisonOverviewJson(
            IReadOnlyList<MachineComparisonBuildResult> results,
            JArray metricDifferences,
            JArray dataQualityNotes)
        {
            var baseline = (results ?? Array.Empty<MachineComparisonBuildResult>())
                .FirstOrDefault(x => x?.Slot?.IsBaseline == true)
                ?? (results ?? Array.Empty<MachineComparisonBuildResult>()).FirstOrDefault();
            var baselineSummary = ExtractMachineSummary(baseline);
            var ranking = new JArray();
            foreach (var item in (results ?? Array.Empty<MachineComparisonBuildResult>())
                .Where(x => x != null)
                .OrderByDescending(x => ExtractMachineSummary(x).ConcernCurveRate)
                .ThenByDescending(x => ExtractMachineSummary(x).AbnormalJump + ExtractMachineSummary(x).MissingEffectiveJump))
            {
                var summary = ExtractMachineSummary(item);
                ranking.Add(new JObject
                {
                    ["slot"] = item.Slot.SlotCode,
                    ["display_name"] = item.Slot.DisplayName,
                    ["is_baseline"] = item.Slot.IsBaseline,
                    ["concern_curve_rate"] = ToNumberToken(summary.ConcernCurveRate),
                    ["concern_rate_delta_to_baseline"] = ToNumberToken(summary.ConcernCurveRate - baselineSummary.ConcernCurveRate),
                    ["abnormal_jump_delta_to_baseline"] = summary.AbnormalJump - baselineSummary.AbnormalJump,
                    ["pressure_curve_files"] = summary.PressureCurveFiles,
                    ["data_status"] = item.StatusCode
                });
            }

            var readableCount = (results ?? Array.Empty<MachineComparisonBuildResult>())
                .Count(x => string.Equals(x?.StatusCode, "ready", StringComparison.Ordinal));
            return new JObject
            {
                ["readable_machine_count"] = readableCount,
                ["baseline_slot"] = baseline?.Slot?.SlotCode ?? string.Empty,
                ["baseline_name"] = baseline?.Slot?.DisplayName ?? string.Empty,
                ["highest_concern_machine"] = ranking.OfType<JObject>().FirstOrDefault()?["display_name"] ?? string.Empty,
                ["ranking"] = ranking,
                ["metric_difference_count"] = metricDifferences?.Count ?? 0,
                ["data_quality_issue_count"] = dataQualityNotes?.Count ?? 0
            };
        }

        private static JArray BuildDailyMachineComparisonJson(
            IReadOnlyList<DateTime> requestedDates,
            IReadOnlyList<MachineComparisonBuildResult> results)
        {
            var allDateTexts = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var date in requestedDates ?? Array.Empty<DateTime>())
                allDateTexts.Add(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

            var byMachine = new Dictionary<string, Dictionary<string, JObject>>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in results ?? Array.Empty<MachineComparisonBuildResult>())
            {
                var map = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
                foreach (var day in (item.Payload?.ProcessData?["daily_trends"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    var dateText = TokenText(day["date"]);
                    if (string.IsNullOrWhiteSpace(dateText))
                        continue;

                    allDateTexts.Add(dateText);
                    map[dateText] = day;
                }

                byMachine[item.Slot.SlotCode] = map;
            }

            var resultArray = new JArray();
            foreach (var dateText in allDateTexts)
            {
                var machines = new JArray();
                var hasAnyData = false;
                foreach (var machine in results ?? Array.Empty<MachineComparisonBuildResult>())
                {
                    JObject day;
                    byMachine.TryGetValue(machine.Slot.SlotCode, out var machineMap);
                    machineMap = machineMap ?? new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
                    machineMap.TryGetValue(dateText, out day);
                    var pressure = GetJsonInt(day?["pressure_curve_files"]);
                    var outbound = GetJsonInt(day?["outbound_records"]);
                    if (pressure > 0 || outbound > 0)
                        hasAnyData = true;

                    machines.Add(new JObject
                    {
                        ["slot"] = machine.Slot.SlotCode,
                        ["display_name"] = machine.Slot.DisplayName,
                        ["has_data"] = pressure > 0 || outbound > 0,
                        ["outbound_records"] = outbound,
                        ["matched_unique_sn"] = GetJsonInt(day?["matched_unique_sn"]),
                        ["pressure_curve_files"] = pressure,
                        ["concern_curve_count"] = GetJsonInt(day?["concern_curve_count"]),
                        ["concern_curve_rate"] = ToNumberToken(GetJsonDouble(day?["concern_curve_rate"])),
                        ["top_concern_station"] = TokenText(day?["top_concern_station"])
                    });
                }

                if (!hasAnyData)
                    continue;

                resultArray.Add(new JObject
                {
                    ["date"] = dateText,
                    ["machines"] = machines
                });
            }

            return resultArray;
        }

        private static JArray BuildMetricDifferencesJson(IReadOnlyList<MachineComparisonBuildResult> results)
        {
            var baseline = (results ?? Array.Empty<MachineComparisonBuildResult>())
                .FirstOrDefault(x => x?.Slot?.IsBaseline == true);
            if (baseline?.Payload?.ProcessData == null)
                return new JArray();

            var baselineMetrics = BuildMetricMap(baseline.Payload.ProcessData["process_metric_statistics"] as JArray);
            var differences = new List<JObject>();
            foreach (var machine in (results ?? Array.Empty<MachineComparisonBuildResult>())
                .Where(x => x != null && !x.Slot.IsBaseline && x.Payload?.ProcessData != null))
            {
                var metricMap = BuildMetricMap(machine.Payload.ProcessData["process_metric_statistics"] as JArray);
                foreach (var pair in metricMap)
                {
                    if (!baselineMetrics.TryGetValue(pair.Key, out var baseMetric))
                        continue;

                    var compareMetric = pair.Value;
                    var baseSamples = GetJsonInt(baseMetric["sample_count"]);
                    var compareSamples = GetJsonInt(compareMetric["sample_count"]);
                    if (baseSamples < MinimumMetricSampleCount || compareSamples < MinimumMetricSampleCount)
                        continue;

                    var baseMedian = GetJsonDouble(baseMetric["median"]);
                    var compareMedian = GetJsonDouble(compareMetric["median"]);
                    var delta = compareMedian - baseMedian;
                    var relative = Math.Abs(baseMedian) < 0.000001 ? 0 : delta * 100.0 / Math.Abs(baseMedian);
                    differences.Add(new JObject
                    {
                        ["machine_slot"] = machine.Slot.SlotCode,
                        ["machine_name"] = machine.Slot.DisplayName,
                        ["metric"] = TokenText(compareMetric["metric"]),
                        ["category"] = TokenText(compareMetric["category"]),
                        ["baseline_median"] = ToNumberToken(baseMedian),
                        ["compare_median"] = ToNumberToken(compareMedian),
                        ["median_delta"] = ToNumberToken(delta),
                        ["relative_delta_percent"] = ToNumberToken(relative),
                        ["baseline_sample_count"] = baseSamples,
                        ["compare_sample_count"] = compareSamples,
                        ["baseline_range"] = CloneArray(baseMetric["observed_range_p10_p90"] as JArray),
                        ["compare_range"] = CloneArray(compareMetric["observed_range_p10_p90"] as JArray)
                    });
                }
            }

            return new JArray(differences
                .OrderByDescending(x => Math.Abs(GetJsonDouble(x["relative_delta_percent"])))
                .ThenByDescending(x => Math.Abs(GetJsonDouble(x["median_delta"])))
                .Take(16));
        }

        private static JArray BuildMachineComparisonDataQualityNotes(
            IReadOnlyList<MachineComparisonBuildResult> results,
            JArray metricDifferences)
        {
            var notes = new JArray();
            foreach (var item in results ?? Array.Empty<MachineComparisonBuildResult>())
            {
                if (item == null || string.Equals(item.StatusCode, "ready", StringComparison.Ordinal))
                    continue;

                notes.Add(new JObject
                {
                    ["slot"] = item.Slot.SlotCode,
                    ["display_name"] = item.Slot.DisplayName,
                    ["type"] = "machine_data_status",
                    ["message"] = item.StatusText,
                    ["detail"] = item.Error ?? BuildPathLabel(item.Slot.RootPath)
                });
            }

            AppendMetricDataQualityNotes(notes, results, 8);

            if ((metricDifferences?.Count ?? 0) == 0)
            {
                notes.Add(new JObject
                {
                    ["type"] = "metric_difference",
                    ["message"] = "未形成可比较的共有过程指标差异",
                    ["detail"] = "需要基准设备与对比设备同时存在样本充足的同名指标。"
                });
            }

            return notes;
        }

        private static void AppendMetricDataQualityNotes(
            JArray notes,
            IReadOnlyList<MachineComparisonBuildResult> results,
            int maxNotes)
        {
            if (notes == null || maxNotes <= 0)
                return;

            var baseline = (results ?? Array.Empty<MachineComparisonBuildResult>())
                .FirstOrDefault(x => x?.Slot?.IsBaseline == true && x.Payload?.ProcessData != null);
            if (baseline?.Payload?.ProcessData == null)
                return;

            var baselineMetrics = BuildMetricMap(baseline.Payload.ProcessData["process_metric_statistics"] as JArray);
            if (baselineMetrics.Count == 0)
                return;

            var added = 0;
            foreach (var machine in (results ?? Array.Empty<MachineComparisonBuildResult>())
                .Where(x => x != null && !x.Slot.IsBaseline && x.Payload?.ProcessData != null))
            {
                var compareMetrics = BuildMetricMap(machine.Payload.ProcessData["process_metric_statistics"] as JArray);
                if (compareMetrics.Count == 0)
                    continue;

                foreach (var metricName in compareMetrics.Keys
                    .Where(x => !baselineMetrics.ContainsKey(x))
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if (added >= maxNotes)
                        return;

                    notes.Add(new JObject
                    {
                        ["slot"] = machine.Slot.SlotCode,
                        ["display_name"] = machine.Slot.DisplayName,
                        ["type"] = "metric_unique_to_compare",
                        ["message"] = "对比设备存在基准未覆盖指标",
                        ["detail"] = metricName
                    });
                    added++;
                }

                foreach (var metricName in baselineMetrics.Keys
                    .Where(x => !compareMetrics.ContainsKey(x))
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if (added >= maxNotes)
                        return;

                    notes.Add(new JObject
                    {
                        ["slot"] = machine.Slot.SlotCode,
                        ["display_name"] = machine.Slot.DisplayName,
                        ["type"] = "metric_missing_in_compare",
                        ["message"] = "对比设备缺少基准共有指标",
                        ["detail"] = metricName
                    });
                    added++;
                }

                foreach (var pair in compareMetrics.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                {
                    if (added >= maxNotes)
                        return;

                    if (!baselineMetrics.TryGetValue(pair.Key, out var baseMetric))
                        continue;

                    var baseSamples = GetJsonInt(baseMetric["sample_count"]);
                    var compareSamples = GetJsonInt(pair.Value["sample_count"]);
                    if (baseSamples >= MinimumMetricSampleCount && compareSamples >= MinimumMetricSampleCount)
                        continue;

                    notes.Add(new JObject
                    {
                        ["slot"] = machine.Slot.SlotCode,
                        ["display_name"] = machine.Slot.DisplayName,
                        ["type"] = "metric_sample_insufficient",
                        ["message"] = "共有指标样本不足",
                        ["detail"] = pair.Key
                            + "，基准样本 "
                            + baseSamples.ToString(CultureInfo.InvariantCulture)
                            + " / 对比样本 "
                            + compareSamples.ToString(CultureInfo.InvariantCulture)
                    });
                    added++;
                }
            }
        }

        private static Dictionary<string, JObject> BuildMetricMap(JArray metrics)
        {
            var result = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var metric in (metrics ?? new JArray()).OfType<JObject>())
            {
                var name = TokenText(metric["metric"]);
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                if (!result.ContainsKey(name))
                    result[name] = metric;
            }

            return result;
        }

        private static MachineComparisonSummary ExtractMachineSummary(MachineComparisonBuildResult result)
        {
            var data = result?.Payload?.ProcessData;
            var sample = data?["data_overview"]?["sample_situation"];
            var range = data?["data_overview"]?["data_range"];
            var period = data?["period_summary"];
            var jumps = data?["pressure_curve_statistics"]?["jump_type_counts"] as JObject;
            return new MachineComparisonSummary
            {
                AlignedUniqueSn = GetJsonInt(sample?["aligned_unique_sn"]),
                ActiveDateCount = GetJsonInt(range?["active_date_count"]),
                PressureCurveFiles = GetJsonInt(period?["pressure_curve_files"]),
                ConcernCurveCount = GetJsonInt(period?["concern_curve_count"]),
                ConcernCurveRate = GetJsonDouble(period?["concern_curve_rate"]),
                AbnormalJump = GetObjectCount(jumps, "异常跳变"),
                MissingEffectiveJump = GetObjectCount(jumps, MissingEffectiveJumpKind)
            };
        }

        private static JObject CloneObject(JToken token)
        {
            return token == null ? new JObject() : (token.DeepClone() as JObject ?? new JObject());
        }

        private static JArray CloneArray(JArray array)
        {
            return array == null ? new JArray() : (array.DeepClone() as JArray ?? new JArray());
        }

        private static JArray CloneTopMetrics(JArray metrics, int maxCount)
        {
            return new JArray((metrics ?? new JArray()).OfType<JObject>()
                .OrderByDescending(GetObservedRangeWidth)
                .Take(Math.Max(0, maxCount))
                .Select(x => x.DeepClone()));
        }

        private static string BuildPathLabel(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            try
            {
                var normalized = path.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var name = Path.GetFileName(normalized);
                return string.IsNullOrWhiteSpace(name) ? normalized : name;
            }
            catch
            {
                return path.Trim();
            }
        }

        private static string BuildMachineComparisonProcessTask(
            string dateRangeText,
            IReadOnlyList<MachineComparisonBuildResult> results)
        {
            var machineText = string.Join("、", (results ?? Array.Empty<MachineComparisonBuildResult>())
                .Where(x => x != null)
                .Select(x => x.Slot.DisplayName)
                .Where(x => !string.IsNullOrWhiteSpace(x)));
            return "对比 "
                + (string.IsNullOrWhiteSpace(dateRangeText) ? "当前日期范围" : dateRangeText.Trim())
                + " 的 B2B 多设备过程表现。设备范围：" + machineText
                + "。请优先输出设备间差异、相对基准的关注率变化、关键过程指标差异和数据缺失提醒；缺数据只能作为数据质量问题，不要写成设备异常。";
        }

        private static string BuildProcessTask(string variantCode, string dateRangeText)
        {
            var scope = string.Empty;
            if (!string.IsNullOrWhiteSpace(dateRangeText) || !string.IsNullOrWhiteSpace(variantCode))
            {
                scope = (string.IsNullOrWhiteSpace(dateRangeText) ? "当前日期范围" : dateRangeText.Trim())
                    + " "
                    + (string.IsNullOrWhiteSpace(variantCode) ? string.Empty : variantCode.Trim())
                    + " 的";
            }

            return "分析 " + scope + " B2B 组装过程指标。请按简洁、决策友好的图表解读口径输出，先给核心摘要，再围绕关键影响因素、关键过程指标分布、压力曲线跳变结构、异常跳变日期/工位分布说明图表含义；重点覆盖出站高度、扣B2B峰值/谷值、对位补偿和压力曲线跳变识别结果。输出结构固定为：1. 核心摘要（3条以内）；2. 工艺因素解读（按因素/指标/曲线/工位展开）；3. 风险判断。每条结论使用短句，突出数值、趋势和优先级；涉及区间类数据时统一表述为“多数样本范围”。";
        }

        private static JObject BuildActiveDateCoverageJson(
            IReadOnlyList<DateTime> dates,
            SortedDictionary<string, int> outboundRecordCountByDate,
            SortedDictionary<string, int> pressureCurveFileCountByDate)
        {
            var allDateTexts = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var date in dates ?? Array.Empty<DateTime>())
                allDateTexts.Add(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            foreach (var key in (outboundRecordCountByDate ?? new SortedDictionary<string, int>()).Keys)
                allDateTexts.Add(key);
            foreach (var key in (pressureCurveFileCountByDate ?? new SortedDictionary<string, int>()).Keys)
                allDateTexts.Add(key);

            var activeDates = new JArray();
            foreach (var dateText in allDateTexts)
            {
                var outbound = GetDateCount(outboundRecordCountByDate, dateText);
                var curves = GetDateCount(pressureCurveFileCountByDate, dateText);
                if (outbound == 0 && curves == 0)
                    continue;

                activeDates.Add(new JObject
                {
                    ["date"] = dateText,
                    ["outbound_records"] = outbound,
                    ["pressure_curve_files"] = curves
                });
            }

            return new JObject
            {
                ["requested_start"] = (dates == null || dates.Count == 0) ? string.Empty : dates.First().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["requested_end"] = (dates == null || dates.Count == 0) ? string.Empty : dates.Last().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["requested_date_count"] = dates?.Count ?? 0,
                ["active_date_count"] = activeDates.Count,
                ["active_dates"] = activeDates
            };
        }

        private static int GetDateCount(IDictionary<string, int> counts, string dateText)
        {
            if (counts == null || string.IsNullOrWhiteSpace(dateText))
                return 0;

            return counts.TryGetValue(dateText, out var count) ? count : 0;
        }

        private static HashSet<string> BuildMatchedSnSet(
            HashSet<string> outboundSnSet,
            IReadOnlyList<PressureCurveFeatureSummary> pressureFeatures)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (outboundSnSet == null || outboundSnSet.Count == 0)
                return result;

            var pressureSnSet = new HashSet<string>(
                (pressureFeatures ?? Array.Empty<PressureCurveFeatureSummary>())
                .Select(x => x.Sn)
                .Where(x => !string.IsNullOrWhiteSpace(x)),
                StringComparer.OrdinalIgnoreCase);

            foreach (var sn in outboundSnSet)
            {
                if (pressureSnSet.Contains(sn))
                    result.Add(sn);
            }

            return result;
        }

        private static SortedDictionary<string, int> BuildOutboundCountByDate(IEnumerable<OutboundProcessRecord> records)
        {
            return BuildDateCountDictionary((records ?? Enumerable.Empty<OutboundProcessRecord>())
                .Select(x => x.DateText));
        }

        private static SortedDictionary<string, int> BuildPressureCountByDate(IEnumerable<PressureCurveFeatureSummary> features)
        {
            return BuildDateCountDictionary((features ?? Enumerable.Empty<PressureCurveFeatureSummary>())
                .Select(x => x.DateText));
        }

        private static SortedDictionary<string, int> BuildDateCountDictionary(IEnumerable<string> dateTexts)
        {
            var result = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var dateText in dateTexts ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(dateText))
                    continue;

                if (!result.ContainsKey(dateText))
                    result[dateText] = 0;

                result[dateText]++;
            }

            return result;
        }

        private static JArray BuildDailyTrendsJson(
            IReadOnlyList<DateTime> requestedDates,
            IReadOnlyList<OutboundProcessRecord> alignedOutboundRecords,
            IReadOnlyList<PressureCurveFeatureSummary> alignedPressureFeatures)
        {
            var alignedOutboundCountByDate = BuildDateCountDictionary((alignedOutboundRecords ?? Array.Empty<OutboundProcessRecord>()).Select(x => x.DateText));
            var alignedUniqueSnByDate = BuildUniqueSnCountByDate(alignedOutboundRecords);

            var alignedPressureCountByDate = BuildDateCountDictionary((alignedPressureFeatures ?? Array.Empty<PressureCurveFeatureSummary>()).Select(x => x.DateText));
            var alignedPressureByDate = (alignedPressureFeatures ?? Array.Empty<PressureCurveFeatureSummary>())
                .GroupBy(x => x.DateText ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, x => x.ToList(), StringComparer.OrdinalIgnoreCase);

            var allDateTexts = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var date in requestedDates ?? Array.Empty<DateTime>())
                allDateTexts.Add(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            foreach (var key in alignedOutboundCountByDate.Keys)
                allDateTexts.Add(key);
            foreach (var key in alignedPressureCountByDate.Keys)
                allDateTexts.Add(key);

            var result = new JArray();
            foreach (var dateText in allDateTexts)
            {
                var alignedOutbound = GetDateCount(alignedOutboundCountByDate, dateText);
                var alignedPressure = GetDateCount(alignedPressureCountByDate, dateText);
                if (alignedOutbound == 0 && alignedPressure == 0)
                    continue;

                List<PressureCurveFeatureSummary> alignedDatePressure;
                if (!alignedPressureByDate.TryGetValue(dateText ?? string.Empty, out alignedDatePressure))
                    alignedDatePressure = new List<PressureCurveFeatureSummary>();

                var alignedNormalJump = alignedDatePressure.Count(x => string.Equals(x.JumpKind, "正常跳变", StringComparison.Ordinal));
                var alignedAbnormalJump = alignedDatePressure.Count(x => string.Equals(x.JumpKind, "异常跳变", StringComparison.Ordinal));
                var alignedMissingJump = alignedDatePressure.Count(x => string.Equals(x.JumpKind, MissingEffectiveJumpKind, StringComparison.Ordinal));
                var alignedConcern = alignedAbnormalJump + alignedMissingJump;

                result.Add(new JObject
                {
                    ["date"] = dateText,
                    ["outbound_records"] = alignedOutbound,
                    ["matched_unique_sn"] = GetDateCount(alignedUniqueSnByDate, dateText),
                    ["pressure_curve_files"] = alignedPressure,
                    ["normal_jump"] = alignedNormalJump,
                    ["abnormal_jump"] = alignedAbnormalJump,
                    ["missing_effective_jump"] = alignedMissingJump,
                    ["concern_curve_count"] = alignedConcern,
                    ["concern_curve_rate"] = ToNumberToken(RatePercent(alignedConcern, alignedPressure)),
                    ["top_concern_station"] = BuildTopConcernStationText(alignedDatePressure),
                    ["sample_evidence"] = BuildPressureConcernSampleEvidenceJson(alignedDatePressure)
                });
            }

            return result;
        }

        private static SortedDictionary<string, int> BuildUniqueSnCountByDate(IEnumerable<OutboundProcessRecord> records)
        {
            var result = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in (records ?? Enumerable.Empty<OutboundProcessRecord>())
                .Where(x => !string.IsNullOrWhiteSpace(x.DateText))
                .GroupBy(x => x.DateText, StringComparer.OrdinalIgnoreCase))
            {
                result[group.Key] = group
                    .Where(x => !string.IsNullOrWhiteSpace(x.Sn))
                    .Select(x => x.Sn)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
            }

            return result;
        }

        private static JObject BuildPeriodSummaryJson(JArray dailyTrends)
        {
            var days = (dailyTrends ?? new JArray()).OfType<JObject>().ToList();
            var pressure = days.Sum(x => GetJsonInt(x["pressure_curve_files"]));
            var concern = days.Sum(x => GetJsonInt(x["concern_curve_count"]));
            var outbound = days.Sum(x => GetJsonInt(x["outbound_records"]));

            return new JObject
            {
                ["active_date_count"] = days.Count,
                ["first_data_date"] = days.Count == 0 ? string.Empty : TokenText(days.First()["date"]),
                ["latest_data_date"] = days.Count == 0 ? string.Empty : TokenText(days.Last()["date"]),
                ["outbound_records"] = outbound,
                ["pressure_curve_files"] = pressure,
                ["concern_curve_count"] = concern,
                ["concern_curve_rate"] = ToNumberToken(RatePercent(concern, pressure)),
                ["aligned_pressure_curve_files"] = pressure,
                ["aligned_concern_curve_count"] = concern,
                ["aligned_concern_curve_rate"] = ToNumberToken(RatePercent(concern, pressure))
            };
        }

        private static IReadOnlyList<string> SelectRecentDateTexts(JArray dailyTrends, int maxCount)
        {
            return (dailyTrends ?? new JArray()).OfType<JObject>()
                .Where(x => GetJsonInt(x["outbound_records"]) >= 5
                    && GetJsonInt(x["pressure_curve_files"]) >= 5)
                .Select(x => TokenText(x["date"]))
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase)
                .Take(Math.Max(1, maxCount))
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static JObject BuildRecentWindowJson(JArray dailyTrends, IReadOnlyList<string> recentDateTexts)
        {
            var recentSet = new HashSet<string>(recentDateTexts ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var allDays = (dailyTrends ?? new JArray()).OfType<JObject>().ToList();
            var recentDays = allDays
                .Where(x => recentSet.Contains(TokenText(x["date"])))
                .OrderBy(x => TokenText(x["date"]), StringComparer.OrdinalIgnoreCase)
                .ToList();

            var periodPressure = allDays.Sum(x => GetJsonInt(x["pressure_curve_files"]));
            var periodConcern = allDays.Sum(x => GetJsonInt(x["concern_curve_count"]));
            var recentPressure = recentDays.Sum(x => GetJsonInt(x["pressure_curve_files"]));
            var recentConcern = recentDays.Sum(x => GetJsonInt(x["concern_curve_count"]));
            var recentOutbound = recentDays.Sum(x => GetJsonInt(x["outbound_records"]));
            var periodRate = RatePercent(periodConcern, periodPressure);
            var recentRate = RatePercent(recentConcern, recentPressure);
            var rateDelta = recentRate - periodRate;

            var statusCode = "stable";
            var statusText = "近期稳定";
            if (recentDays.Count == 0)
            {
                statusCode = string.Empty;
                statusText = string.Empty;
            }
            else if (recentRate >= Math.Max(20, periodRate + 10))
            {
                statusCode = "risk";
                statusText = "近期风险";
            }
            else if (recentRate >= Math.Max(10, periodRate + 5))
            {
                statusCode = "watch";
                statusText = "近期关注";
            }

            return new JObject
            {
                ["window_active_date_count"] = recentDays.Count,
                ["start"] = recentDays.Count == 0 ? string.Empty : TokenText(recentDays.First()["date"]),
                ["end"] = recentDays.Count == 0 ? string.Empty : TokenText(recentDays.Last()["date"]),
                ["status_code"] = statusCode,
                ["status_text"] = statusText,
                ["outbound_records"] = recentOutbound,
                ["pressure_curve_files"] = recentPressure,
                ["concern_curve_count"] = recentConcern,
                ["concern_curve_rate"] = ToNumberToken(recentRate),
                ["period_concern_curve_rate"] = ToNumberToken(periodRate),
                ["concern_rate_delta"] = ToNumberToken(rateDelta),
                ["summary"] = BuildRecentWindowSummary(recentDays.Count, recentRate, periodRate, statusText)
            };
        }

        private static JArray BuildRecentAnomaliesJson(
            JArray dailyTrends,
            IEnumerable<MetricAccumulator> metrics,
            IReadOnlyList<string> recentDateTexts)
        {
            var allDays = (dailyTrends ?? new JArray()).OfType<JObject>().ToList();
            var recentSet = new HashSet<string>(recentDateTexts ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var recentDays = allDays
                .Where(x => recentSet.Contains(TokenText(x["date"])))
                .ToList();
            var periodPressure = allDays.Sum(x => GetJsonInt(x["pressure_curve_files"]));
            var periodConcern = allDays.Sum(x => GetJsonInt(x["concern_curve_count"]));
            var baselineConcernRate = RatePercent(periodConcern, periodPressure);

            var candidates = new List<RecentAnomalyCandidate>();
            foreach (var day in recentDays)
            {
                var dateText = TokenText(day["date"]);
                var pressure = GetJsonInt(day["pressure_curve_files"]);
                var concern = GetJsonInt(day["concern_curve_count"]);
                var concernRate = GetJsonDouble(day["concern_curve_rate"]);
                var rateElevated = concernRate >= Math.Max(10, baselineConcernRate + 5);

                if (pressure >= 5 && concern > 0 && rateElevated)
                {
                    candidates.Add(new RecentAnomalyCandidate
                    {
                        DateText = dateText,
                        Dimension = "压力曲线",
                        Issue = "异常/未有效跳变占比升高",
                        CurrentValueText = FormatPercentText(concernRate),
                        BaselineText = FormatPercentText(baselineConcernRate),
                        SampleText = "关注曲线 " + concern.ToString(CultureInfo.InvariantCulture) + " / " + pressure.ToString(CultureInfo.InvariantCulture),
                        FocusObjectText = TokenText(day["top_concern_station"]),
                        Evidence = "对齐完整曲线中，关注曲线 " + concern.ToString(CultureInfo.InvariantCulture) + " / " + pressure.ToString(CultureInfo.InvariantCulture)
                            + "，占 " + FormatPercentText(concernRate)
                            + "；全周期基线 " + FormatPercentText(baselineConcernRate) + "。"
                            + BuildStationSuffix(TokenText(day["top_concern_station"])),
                        Severity = concernRate >= Math.Max(20, baselineConcernRate + 10) ? "高" : "中",
                        SeverityScore = 50 + concernRate + Math.Max(0, concernRate - baselineConcernRate),
                        ActionHint = "优先按日期和工位复核压力曲线上升段、跳变点和平台段。",
                        SampleEvidence = (day["sample_evidence"] as JArray)?.DeepClone() as JArray ?? new JArray()
                    });
                }
            }

            AddRecentMetricAnomalies(candidates, metrics, recentSet);

            var result = new JArray();
            foreach (var item in candidates
                .OrderByDescending(x => x.SeverityScore)
                .ThenByDescending(x => x.DateText, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(new JObject
                {
                    ["date"] = item.DateText,
                    ["dimension"] = item.Dimension,
                    ["issue"] = item.Issue,
                    ["severity"] = item.Severity,
                    ["severity_score"] = ToNumberToken(item.SeverityScore),
                    ["current_value"] = item.CurrentValueText,
                    ["baseline"] = item.BaselineText,
                    ["sample"] = item.SampleText,
                    ["focus_object"] = item.FocusObjectText,
                    ["evidence"] = item.Evidence,
                    ["action_hint"] = item.ActionHint,
                    ["sample_evidence"] = item.SampleEvidence == null ? new JArray() : item.SampleEvidence.DeepClone()
                });
            }

            return result;
        }

        private static void AddRecentMetricAnomalies(
            ICollection<RecentAnomalyCandidate> candidates,
            IEnumerable<MetricAccumulator> metrics,
            HashSet<string> recentDateSet)
        {
            if (candidates == null || recentDateSet == null || recentDateSet.Count == 0)
                return;

            foreach (var metric in metrics ?? Enumerable.Empty<MetricAccumulator>())
            {
                if (metric == null || metric.Values.Count < MinimumMetricSampleCount)
                    continue;

                var ordered = metric.Values
                    .Where(x => !double.IsNaN(x) && !double.IsInfinity(x))
                    .OrderBy(x => x)
                    .ToList();
                if (ordered.Count < MinimumMetricSampleCount)
                    continue;

                var zeroRatio = ordered.Count == 0 ? 0 : (double)ordered.Count(IsZeroLike) / ordered.Count;
                var tinyRatio = ordered.Count == 0 ? 0 : (double)ordered.Count(IsTinyFloatPlaceholder) / ordered.Count;
                var fieldRole = ResolveFieldRole(metric.Name, zeroRatio, tinyRatio, CountUniqueRoundedValues(ordered));
                if (string.Equals(fieldRole, "placeholder_or_inactive", StringComparison.Ordinal)
                    || string.Equals(fieldRole, "tiny_float_placeholder", StringComparison.Ordinal)
                    || string.Equals(fieldRole, "fixed_or_constant", StringComparison.Ordinal))
                {
                    continue;
                }

                var p10 = Percentile(ordered, 0.10);
                var p90 = Percentile(ordered, 0.90);
                if (!p10.HasValue || !p90.HasValue)
                    continue;

                var rangeWidth = Math.Max(Math.Abs(p90.Value - p10.Value), 0.000001);
                foreach (var pair in metric.ValuesByDate)
                {
                    if (!recentDateSet.Contains(pair.Key))
                        continue;

                    var dailyValues = (pair.Value ?? new List<double>())
                        .Where(x => !double.IsNaN(x) && !double.IsInfinity(x))
                        .OrderBy(x => x)
                        .ToList();
                    if (dailyValues.Count < 3)
                        continue;

                    var median = Percentile(dailyValues, 0.50);
                    if (!median.HasValue)
                        continue;

                    var direction = string.Empty;
                    var distance = 0.0;
                    if (median.Value > p90.Value)
                    {
                        direction = "高于";
                        distance = median.Value - p90.Value;
                    }
                    else if (median.Value < p10.Value)
                    {
                        direction = "低于";
                        distance = p10.Value - median.Value;
                    }

                    if (string.IsNullOrWhiteSpace(direction))
                        continue;

                    var severityScore = 45 + Math.Min(45, distance / rangeWidth * 25);
                    candidates.Add(new RecentAnomalyCandidate
                    {
                        DateText = pair.Key,
                        Dimension = "过程指标",
                        Issue = ShortMetricNameForPayload(metric.Name) + " 近期中位数偏离",
                        CurrentValueText = FormatNumberText(median.Value),
                        BaselineText = FormatNumberText(p10.Value) + " ~ " + FormatNumberText(p90.Value),
                        SampleText = dailyValues.Count.ToString(CultureInfo.InvariantCulture) + " 条",
                        FocusObjectText = metric.Category + " / " + ShortMetricNameForPayload(metric.Name),
                        Evidence = metric.Category + "：" + ShortMetricNameForPayload(metric.Name)
                            + " 当日中位数 " + FormatNumberText(median.Value)
                            + "，" + direction + "全周期多数范围 "
                            + FormatNumberText(p10.Value) + " ~ " + FormatNumberText(p90.Value)
                            + "；当日样本 " + dailyValues.Count.ToString(CultureInfo.InvariantCulture) + " 条。",
                        Severity = severityScore >= 70 ? "高" : "中",
                        SeverityScore = severityScore,
                        ActionHint = "建议结合该日期批次、工位和现场换型/维护记录确认是否存在过程漂移。",
                        SampleEvidence = BuildMetricSampleEvidenceJson(metric, pair.Key, direction, median.Value, p10.Value, p90.Value)
                    });
                }
            }
        }

        private static JArray BuildPressureConcernSampleEvidenceJson(IReadOnlyList<PressureCurveFeatureSummary> pressureFeatures)
        {
            var result = new JArray();
            foreach (var feature in (pressureFeatures ?? Array.Empty<PressureCurveFeatureSummary>())
                .Where(x => IsConcernJumpKind(x.JumpKind))
                .OrderByDescending(x => string.Equals(x.JumpKind, "异常跳变", StringComparison.Ordinal) ? 1 : 0)
                .ThenByDescending(x => x.MaxPressure))
            {
                result.Add(new JObject
                {
                    ["type"] = "pressure_curve",
                    ["station"] = string.IsNullOrWhiteSpace(feature.Station) ? "unknown" : feature.Station,
                    ["signal"] = feature.JumpKind ?? string.Empty,
                    ["value"] = "最大压力 " + FormatNumberText(feature.MaxPressure),
                    ["jump_axis"] = ToNumberToken(feature.JumpAxis),
                    ["jump_pressure"] = ToNumberToken(feature.JumpPressure),
                    ["curve_points"] = BuildPressureCurvePointEvidenceJson(feature.Points)
                });
            }

            return result;
        }

        private static JArray BuildPressureCurvePointEvidenceJson(IReadOnlyList<PressureCurvePointSummary> points)
        {
            var result = new JArray();
            foreach (var point in points ?? Array.Empty<PressureCurvePointSummary>())
            {
                result.Add(new JObject
                {
                    ["axis"] = ToNumberToken(point.Axis),
                    ["pressure"] = ToNumberToken(point.Pressure)
                });
            }

            return result;
        }

        private static JArray BuildMetricSampleEvidenceJson(
            MetricAccumulator metric,
            string dateText,
            string direction,
            double median,
            double p10,
            double p90)
        {
            var result = new JArray();
            if (metric == null || string.IsNullOrWhiteSpace(dateText))
                return result;

            if (!metric.SamplesByDate.TryGetValue(dateText, out var samples) || samples == null || samples.Count == 0)
                return result;

            IEnumerable<MetricSampleSummary> orderedSamples = samples
                .Where(x => !double.IsNaN(x.Value) && !double.IsInfinity(x.Value));

            if (string.Equals(direction, "高于", StringComparison.Ordinal))
            {
                orderedSamples = orderedSamples
                    .Where(x => x.Value >= median)
                    .OrderByDescending(x => x.Value);
            }
            else
            {
                orderedSamples = orderedSamples
                    .Where(x => x.Value <= median)
                    .OrderBy(x => x.Value);
            }

            foreach (var sample in orderedSamples)
            {
                result.Add(new JObject
                {
                    ["type"] = "process_metric",
                    ["station"] = string.IsNullOrWhiteSpace(sample.Station) ? "unknown" : sample.Station,
                    ["metric"] = metric.Name ?? string.Empty,
                    ["signal"] = "样本值" + direction + "全周期多数范围",
                    ["value"] = FormatNumberText(sample.Value),
                    ["baseline"] = FormatNumberText(p10) + " ~ " + FormatNumberText(p90)
                });
            }

            return result;
        }

        private static string BuildTopConcernStationText(IReadOnlyList<PressureCurveFeatureSummary> pressureFeatures)
        {
            var groups = (pressureFeatures ?? Array.Empty<PressureCurveFeatureSummary>())
                .Where(x => IsConcernJumpKind(x.JumpKind))
                .GroupBy(x => NormalizeStationNameForDisplay(x.Station), StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Key + " " + x.Count().ToString(CultureInfo.InvariantCulture) + " 条")
                .ToList();

            return groups.Count == 0 ? string.Empty : string.Join("，", groups);
        }

        private static string NormalizeStationNameForDisplay(string station)
        {
            var text = (station ?? string.Empty).Trim();
            return string.IsNullOrWhiteSpace(text) || string.Equals(text, "unknown", StringComparison.OrdinalIgnoreCase)
                ? "未知工位"
                : text;
        }

        private static bool IsConcernJumpKind(string jumpKind)
        {
            return string.Equals(jumpKind, "异常跳变", StringComparison.Ordinal)
                || string.Equals(jumpKind, MissingEffectiveJumpKind, StringComparison.Ordinal);
        }

        private static string BuildStationSuffix(string stationText)
        {
            return string.IsNullOrWhiteSpace(stationText)
                ? string.Empty
                : " 关注对象分布：" + stationText + "。";
        }

        private static string BuildRecentWindowSummary(
            int dayCount,
            double recentRate,
            double periodRate,
            string statusText)
        {
            if (dayCount <= 0)
                return string.Empty;

            return statusText + "：最近 " + dayCount.ToString(CultureInfo.InvariantCulture)
                + " 个有效生产日对齐完整曲线关注率 " + FormatPercentText(recentRate)
                + "，全周期基线 " + FormatPercentText(periodRate) + "。";
        }

        private static double RatePercent(int numerator, int denominator)
        {
            if (denominator <= 0)
                return 0;

            return Math.Round(Math.Max(0, numerator) * 100.0 / denominator, 3);
        }

        private static int GetJsonInt(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return 0;

            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
                return Convert.ToInt32(Math.Round(token.Value<double>()));

            int value;
            return int.TryParse(TokenText(token), NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                ? value
                : 0;
        }

        private static double GetJsonDouble(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return 0;

            if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
                return token.Value<double>();

            double value;
            return double.TryParse(TokenText(token), NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                ? value
                : 0;
        }

        private static int GetObjectCount(JObject obj, string key)
        {
            if (obj == null || string.IsNullOrWhiteSpace(key))
                return 0;

            if (obj.TryGetValue(key, StringComparison.OrdinalIgnoreCase, out var token))
                return GetJsonInt(token);

            return 0;
        }

        private static string FormatPercentText(double value)
        {
            return Math.Max(0, value).ToString("0.#", CultureInfo.InvariantCulture) + "%";
        }

        private static string FormatNumberText(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string TokenText(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return string.Empty;

            if (token.Type == JTokenType.Float)
                return token.Value<double>().ToString("0.###", CultureInfo.InvariantCulture);

            return token.Type == JTokenType.String
                ? token.Value<string>() ?? string.Empty
                : token.ToString(Formatting.None);
        }

        private static string ShortMetricNameForPayload(string metric)
        {
            var text = (metric ?? string.Empty)
                .Replace("S2_", string.Empty)
                .Replace("B2B", string.Empty)
                .Trim('_', ' ', '-');
            if (string.IsNullOrWhiteSpace(text))
                return "过程指标";

            return text.Length <= 18 ? text : text.Substring(0, 18) + "...";
        }

        private static JArray BuildProcessMetricStatistics(Dictionary<string, MetricAccumulator> metricValues)
        {
            var allItems = metricValues.Values
                .Where(x => x.Values.Count >= MinimumMetricSampleCount)
                .Select(CreateMetricJson)
                .Where(x => x != null)
                .Where(x => !ShouldExcludeMetricFromAnalysis(x))
                .ToList();

            var selected = new List<JObject>();
            selected.AddRange(allItems.Where(IsCoreOrDataQualityMetric));
            selected.AddRange(allItems
                .Where(x => string.Equals((string)x["category"], "组装对位补偿", StringComparison.Ordinal)
                    && string.IsNullOrWhiteSpace((string)x["interpretation_hint"]))
                .OrderByDescending(GetObservedRangeWidth)
                .Take(MaxCompensationMetrics));

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new JArray();
            foreach (var item in selected)
            {
                var metric = (string)item["metric"] ?? string.Empty;
                if (!seen.Add(metric))
                    continue;

                result.Add(item);
            }

            return result;
        }

        private static JObject CreateMetricJson(MetricAccumulator metric)
        {
            if (metric == null || metric.Values.Count == 0)
                return null;

            var values = metric.Values.OrderBy(x => x).ToList();
            var zeroCount = values.Count(IsZeroLike);
            var tinyValueCount = values.Count(IsTinyFloatPlaceholder);
            var zeroRatio = values.Count == 0 ? 0 : (double)zeroCount / values.Count;
            var tinyValueRatio = values.Count == 0 ? 0 : (double)tinyValueCount / values.Count;
            var uniqueValueCount = CountUniqueRoundedValues(values);
            var fieldRole = ResolveFieldRole(metric.Name, zeroRatio, tinyValueRatio, uniqueValueCount);
            var interpretationHint = BuildInterpretationHint(fieldRole, zeroRatio);
            var item = new JObject
            {
                ["category"] = metric.Category,
                ["metric"] = metric.Name,
                ["field_role"] = fieldRole,
                ["sample_count"] = values.Count,
                ["median"] = ToNumberToken(Percentile(values, 0.50)),
                ["observed_range_p10_p90"] = new JArray(ToNumberToken(Percentile(values, 0.10)), ToNumberToken(Percentile(values, 0.90))),
                ["min"] = ToNumberToken(values.First()),
                ["max"] = ToNumberToken(values.Last())
            };

            if (zeroCount > 0)
            {
                item["zero_count"] = zeroCount;
                item["zero_ratio"] = Math.Round(zeroRatio, 4);
            }

            if (!string.IsNullOrWhiteSpace(interpretationHint))
                item["interpretation_hint"] = interpretationHint;

            var nonZeroValues = values.Where(x => !IsZeroLike(x)).ToList();
            if (zeroCount > 0 && nonZeroValues.Count >= MinimumMetricSampleCount)
            {
                item["nonzero_statistics"] = new JObject
                {
                    ["sample_count"] = nonZeroValues.Count,
                    ["median"] = ToNumberToken(Percentile(nonZeroValues, 0.50)),
                    ["observed_range_p10_p90"] = new JArray(ToNumberToken(Percentile(nonZeroValues, 0.10)), ToNumberToken(Percentile(nonZeroValues, 0.90))),
                    ["min"] = ToNumberToken(nonZeroValues.First()),
                    ["max"] = ToNumberToken(nonZeroValues.Last())
                };
            }

            var stationStatistics = ShouldIncludeStationStatistics(fieldRole, zeroRatio)
                ? BuildStationStatisticsJson(metric.ValuesByStation)
                : new JObject();
            if (stationStatistics.Count > 0)
                item["station_statistics"] = stationStatistics;

            return item;
        }

        private static bool ShouldIncludeStationStatistics(string fieldRole, double zeroRatio)
        {
            return zeroRatio >= 0.05;
        }

        private static bool IsCoreOrDataQualityMetric(JObject item)
        {
            var category = (string)item["category"] ?? string.Empty;
            return string.Equals(category, "组装高度", StringComparison.Ordinal)
                || string.Equals(category, "组装压力", StringComparison.Ordinal)
                || string.Equals(category, "组装速度", StringComparison.Ordinal)
                || string.Equals(category, "校准精度", StringComparison.Ordinal)
                || string.Equals(category, "组装水平度", StringComparison.Ordinal)
                || string.Equals(category, "刚性相关", StringComparison.Ordinal)
                || string.Equals(category, "BTB 来料尺寸", StringComparison.Ordinal)
                || !string.IsNullOrWhiteSpace((string)item["interpretation_hint"]);
        }

        private static bool ShouldExcludeMetricFromAnalysis(JObject item)
        {
            var fieldRole = (string)item?["field_role"] ?? string.Empty;
            return string.Equals(fieldRole, "placeholder_or_inactive", StringComparison.Ordinal)
                || string.Equals(fieldRole, "tiny_float_placeholder", StringComparison.Ordinal);
        }

        private static double GetObservedRangeWidth(JObject item)
        {
            var range = item?["observed_range_p10_p90"] as JArray;
            if (range == null || range.Count < 2)
                return 0;

            var p10 = range[0].Type == JTokenType.Null ? 0 : range[0].Value<double>();
            var p90 = range[1].Type == JTokenType.Null ? 0 : range[1].Value<double>();
            return Math.Abs(p90 - p10);
        }

        private static JObject BuildStationStatisticsJson(Dictionary<string, List<double>> valuesByStation)
        {
            var result = new JObject();
            if (valuesByStation == null || valuesByStation.Count == 0)
                return result;

            foreach (var pair in valuesByStation.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                var values = pair.Value?
                    .Where(x => !double.IsNaN(x) && !double.IsInfinity(x))
                    .OrderBy(x => x)
                    .ToList() ?? new List<double>();
                if (values.Count == 0)
                    continue;

                var zeroCount = values.Count(IsZeroLike);
                var zeroRatio = values.Count == 0 ? 0 : (double)zeroCount / values.Count;
                var station = new JObject
                {
                    ["sample_count"] = values.Count,
                    ["median"] = ToNumberToken(Percentile(values, 0.50)),
                    ["observed_range_p10_p90"] = new JArray(ToNumberToken(Percentile(values, 0.10)), ToNumberToken(Percentile(values, 0.90))),
                    ["min"] = ToNumberToken(values.First()),
                    ["max"] = ToNumberToken(values.Last()),
                    ["zero_count"] = zeroCount,
                    ["zero_ratio"] = Math.Round(zeroRatio, 4)
                };

                var nonZeroValues = values.Where(x => !IsZeroLike(x)).ToList();
                if (zeroCount > 0 && nonZeroValues.Count >= MinimumMetricSampleCount)
                {
                    station["nonzero_statistics"] = new JObject
                    {
                        ["sample_count"] = nonZeroValues.Count,
                        ["median"] = ToNumberToken(Percentile(nonZeroValues, 0.50)),
                        ["observed_range_p10_p90"] = new JArray(ToNumberToken(Percentile(nonZeroValues, 0.10)), ToNumberToken(Percentile(nonZeroValues, 0.90))),
                        ["min"] = ToNumberToken(nonZeroValues.First()),
                        ["max"] = ToNumberToken(nonZeroValues.Last())
                    };
                }

                result[pair.Key] = station;
            }

            return result;
        }

        private static string ResolveFieldRole(
            string metricName,
            double zeroRatio,
            double tinyValueRatio,
            int uniqueValueCount)
        {
            if (tinyValueRatio >= 0.95)
                return "tiny_float_placeholder";

            if (zeroRatio >= 0.95)
                return "placeholder_or_inactive";

            if (uniqueValueCount <= 1)
                return "fixed_or_constant";

            if (zeroRatio >= 0.25)
                return "zero_mixed_metric";

            return "effective_numeric";
        }

        private static string BuildInterpretationHint(string fieldRole, double zeroRatio)
        {
            switch (fieldRole ?? string.Empty)
            {
                case "tiny_float_placeholder":
                    return "极小浮点占位值，按无效占位理解，不作为有效补偿量分析";
                case "placeholder_or_inactive":
                    return "固定0/占位/未启用通道优先";
                case "fixed_or_constant":
                    return "样本内固定或几乎不变化，优先按基准/占位/未动态参与理解";
                case "zero_mixed_metric":
                    return zeroRatio >= 0.25
                        ? "混合了有效记录与0值记录，分布评价需分层"
                        : string.Empty;
                default:
                    return string.Empty;
            }
        }

        private static bool ShouldSkipPhysicallyInvalidMetricValue(string category, string metricName, double value)
        {
            if (string.Equals(category, "组装高度", StringComparison.Ordinal)
                && value <= 0)
            {
                return true;
            }

            if (string.Equals(category, "组装压力", StringComparison.Ordinal)
                && value < 0)
            {
                return true;
            }

            return false;
        }

        private static bool IsZeroLike(double value)
        {
            return Math.Abs(value) < ZeroValueTolerance;
        }

        private static bool IsTinyFloatPlaceholder(double value)
        {
            var abs = Math.Abs(value);
            return abs > 0 && abs < TinyFloatPlaceholderTolerance;
        }

        private static int CountUniqueRoundedValues(IEnumerable<double> values)
        {
            return (values ?? Enumerable.Empty<double>())
                .Where(x => !double.IsNaN(x) && !double.IsInfinity(x))
                .Select(x => Math.Round(x, 12))
                .Distinct()
                .Count();
        }

        private static JObject BuildPressureCurveStatisticsJson(IReadOnlyList<PressureCurveFeatureSummary> features)
        {
            var list = features ?? Array.Empty<PressureCurveFeatureSummary>();
            var data = BuildPressureCurveGroupStatistics(list);
            data["jump_type_counts_by_date"] = BuildJumpTypeCountsByDate(list);
            data["jump_type_counts_by_station"] = BuildJumpTypeCountsByStation(list);
            return data;
        }

        private static JObject BuildPressureCurveGroupStatistics(IReadOnlyList<PressureCurveFeatureSummary> features)
        {
            var list = features ?? Array.Empty<PressureCurveFeatureSummary>();
            var normalJumps = list.Where(x => string.Equals(x.JumpKind, "正常跳变", StringComparison.Ordinal)).ToList();
            var abnormalJumps = list.Where(x => string.Equals(x.JumpKind, "异常跳变", StringComparison.Ordinal)).ToList();
            var missingJumps = list.Where(x => string.Equals(x.JumpKind, MissingEffectiveJumpKind, StringComparison.Ordinal)).ToList();
            var uniqueSnCount = list
                .Where(x => !string.IsNullOrWhiteSpace(x.Sn))
                .Select(x => x.Sn)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();

            var data = new JObject
            {
                ["curve_file_count"] = list.Count,
                ["unique_sn_count"] = uniqueSnCount,
                ["station_counts"] = BuildStringCounts(list.Select(x => x.Station)),
                ["jump_type_counts"] = BuildStringCounts(list.Select(x => x.JumpKind)),
                ["point_count"] = BuildNumericStatObject(list.Select(x => (double?)x.PointCount)),
                ["max_pressure"] = BuildNumericStatObject(list.Select(x => (double?)x.MaxPressure)),
                ["normal_jump_feature_statistics"] = new JObject
                {
                    ["sample_count"] = normalJumps.Count,
                    ["jump_peak_pressure"] = BuildNumericStatObject(normalJumps.Select(x => x.JumpPeakPressure)),
                    ["jump_valley_pressure"] = BuildNumericStatObject(normalJumps.Select(x => x.JumpPressure)),
                    ["jump_delta"] = BuildNumericStatObject(normalJumps.Select(x => (double?)x.JumpDelta)),
                    ["jump_axis"] = BuildNumericStatObject(normalJumps.Select(x => x.JumpAxis))
                },
                ["missing_effective_jump_statistics"] = new JObject
                {
                    ["sample_count"] = missingJumps.Count
                }
            };

            if (abnormalJumps.Count > 0)
            {
                data["abnormal_jump_feature_statistics"] = new JObject
                {
                    ["sample_count"] = abnormalJumps.Count,
                    ["platform_start_pressure"] = BuildNumericStatObject(abnormalJumps.Select(x => x.JumpPeakPressure)),
                    ["platform_end_pressure"] = BuildNumericStatObject(abnormalJumps.Select(x => x.JumpPressure)),
                    ["platform_delta"] = BuildNumericStatObject(abnormalJumps.Select(x => (double?)x.JumpDelta)),
                    ["platform_end_axis"] = BuildNumericStatObject(abnormalJumps.Select(x => x.JumpAxis))
                };
            }

            return data;
        }

        private static JObject BuildJumpTypeCountsByStation(IReadOnlyList<PressureCurveFeatureSummary> features)
        {
            var result = new JObject();
            foreach (var group in (features ?? Array.Empty<PressureCurveFeatureSummary>())
                .GroupBy(x => string.IsNullOrWhiteSpace(x.Station) ? "unknown" : x.Station, StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                result[group.Key] = BuildStringCounts(group.Select(x => x.JumpKind));
            }

            return result;
        }

        private static JObject BuildJumpTypeCountsByDate(IReadOnlyList<PressureCurveFeatureSummary> features)
        {
            var result = new JObject();
            foreach (var dateGroup in (features ?? Array.Empty<PressureCurveFeatureSummary>())
                .GroupBy(x => x.DateText ?? string.Empty)
                .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                result[string.IsNullOrWhiteSpace(dateGroup.Key) ? "unknown" : dateGroup.Key] =
                    BuildStringCounts(dateGroup.Select(x => x.JumpKind));
            }

            return result;
        }

        private static JObject BuildStringCounts(IEnumerable<string> values)
        {
            var result = new JObject();
            foreach (var group in (values ?? Enumerable.Empty<string>())
                .Select(x => string.IsNullOrWhiteSpace(x) ? "unknown" : x.Trim())
                .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                result[group.Key] = group.Count();
            }

            return result;
        }

        private static JObject BuildNumericStatObject(IEnumerable<double?> values)
        {
            var list = (values ?? Enumerable.Empty<double?>())
                .Where(x => x.HasValue && !double.IsNaN(x.Value) && !double.IsInfinity(x.Value))
                .Select(x => x.Value)
                .OrderBy(x => x)
                .ToList();
            return new JObject
            {
                ["sample_count"] = list.Count,
                ["median"] = ToNumberToken(Percentile(list, 0.50)),
                ["observed_range_p10_p90"] = new JArray(ToNumberToken(Percentile(list, 0.10)), ToNumberToken(Percentile(list, 0.90))),
                ["min"] = ToNumberToken(list.Count == 0 ? (double?)null : list.First()),
                ["max"] = ToNumberToken(list.Count == 0 ? (double?)null : list.Last())
            };
        }

        private static JArray BuildDataLimitations(JArray processMetricStatistics)
        {
            var limitations = new JArray();
            if ((processMetricStatistics ?? new JArray()).OfType<JObject>().Any(x => !string.IsNullOrWhiteSpace((string)x["interpretation_hint"])))
                limitations.Add("部分保留字段存在全量0或大量0值，应优先按工位未触发、空循环或过程异常分层理解。");

            return limitations;
        }

        private static void AddRecordMetricValues(
            IDictionary<string, MetricAccumulator> metrics,
            IDictionary<string, string> record,
            string dateText,
            string sn)
        {
            if (record == null)
                return;

            var station = NormalizeStation(GetFirstValue(record, "S2_组装工位", "组装工位", "Station"));
            foreach (var pair in record)
            {
                var name = CleanHeader(pair.Key);
                var category = ResolveMetricCategory(name);
                if (string.IsNullOrWhiteSpace(category))
                    continue;

                if (!TryExtractNumber(pair.Value, out var value))
                    continue;

                if (ShouldSkipPhysicallyInvalidMetricValue(category, name, value))
                    continue;

                var key = category + "|" + name + "|出站数据";
                if (!metrics.TryGetValue(key, out var metric))
                {
                    metric = new MetricAccumulator
                    {
                        Category = category,
                        Name = name,
                        Source = "出站数据"
                    };
                    metrics[key] = metric;
                }

                metric.Values.Add(value);
                if (!string.IsNullOrWhiteSpace(dateText))
                {
                    if (!metric.ValuesByDate.TryGetValue(dateText, out var dateValues))
                    {
                        dateValues = new List<double>();
                        metric.ValuesByDate[dateText] = dateValues;
                    }

                    dateValues.Add(value);

                    if (!metric.SamplesByDate.TryGetValue(dateText, out var sampleValues))
                    {
                        sampleValues = new List<MetricSampleSummary>();
                        metric.SamplesByDate[dateText] = sampleValues;
                    }

                    sampleValues.Add(new MetricSampleSummary
                    {
                        DateText = dateText ?? string.Empty,
                        Sn = sn ?? string.Empty,
                        Station = station ?? string.Empty,
                        Value = value
                    });
                }

                if (!string.IsNullOrWhiteSpace(station))
                {
                    if (!metric.ValuesByStation.TryGetValue(station, out var stationValues))
                    {
                        stationValues = new List<double>();
                        metric.ValuesByStation[station] = stationValues;
                    }

                    stationValues.Add(value);
                }
            }
        }

        private static string ResolveMetricCategory(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            if (HeightMetrics.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)))
                return "组装高度";

            if (PressureMetrics.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)))
                return "组装压力";

            if (name.IndexOf("补偿", StringComparison.OrdinalIgnoreCase) >= 0)
                return "组装对位补偿";

            if (name.IndexOf("速度", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("speed", StringComparison.OrdinalIgnoreCase) >= 0)
                return "组装速度";

            if (name.IndexOf("校准", StringComparison.OrdinalIgnoreCase) >= 0)
                return "校准精度";

            if (name.IndexOf("水平", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("平面度", StringComparison.OrdinalIgnoreCase) >= 0)
                return "组装水平度";

            if (name.IndexOf("刚性", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("吸嘴", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("底座", StringComparison.OrdinalIgnoreCase) >= 0)
                return "刚性相关";

            if (name.IndexOf("来料尺寸", StringComparison.OrdinalIgnoreCase) >= 0
                || (name.IndexOf("尺寸", StringComparison.OrdinalIgnoreCase) >= 0
                    && (name.IndexOf("BTB", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("B2B", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("来料", StringComparison.OrdinalIgnoreCase) >= 0)))
                return "BTB 来料尺寸";

            return string.Empty;
        }

        private static IEnumerable<Dictionary<string, string>> ReadCsvRecords(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                yield break;

            using (var reader = CsvEncoding.OpenReader(path))
            {
                var headerLine = reader.ReadLine();
                if (string.IsNullOrWhiteSpace(headerLine))
                    yield break;

                headerLine = headerLine.Replace("\0", string.Empty);
                var delimiter = DetectDelimiter(headerLine);
                var headers = SplitSimpleDelimitedLine(headerLine, delimiter)
                    .Select(CleanHeader)
                    .ToList();
                NormalizeHeaders(headers);

                using (var parser = new TextFieldParser(reader))
                {
                    parser.TextFieldType = FieldType.Delimited;
                    parser.SetDelimiters(delimiter);
                    parser.HasFieldsEnclosedInQuotes = true;
                    while (!parser.EndOfData)
                    {
                        string[] fields;
                        try
                        {
                            fields = parser.ReadFields();
                        }
                        catch
                        {
                            continue;
                        }

                        if (fields == null || fields.Length == 0)
                            continue;

                        var record = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        for (var i = 0; i < headers.Count && i < fields.Length; i++)
                            record[headers[i]] = (fields[i] ?? string.Empty).Replace("\0", string.Empty).Trim();

                        yield return record;
                    }
                }
            }
        }

        private static PressureCurveFeatureSummary TryReadPressureCurve(string path)
        {
            try
            {
                var points = new List<PressureCurvePointSummary>();
                using (var reader = CsvEncoding.OpenReader(path))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var parts = SplitSimpleDelimitedLine(line.Replace("\0", string.Empty), DetectDelimiter(line));
                        if (parts.Length < 2)
                            continue;

                        if (TryParseDouble(parts[0], out var axis) && TryParseDouble(parts[1], out var pressure))
                            points.Add(new PressureCurvePointSummary { Axis = axis, Pressure = pressure });
                    }
                }

                if (points.Count == 0)
                    return null;

                var maxPressure = points.Max(x => x.Pressure);
                if (points.Count < MinimumValidPressureCurvePointCount || maxPressure < MinimumJumpPressure)
                    return null;

                var feature = new PressureCurveFeatureSummary
                {
                    PointCount = points.Count,
                    MinPressure = points.Min(x => x.Pressure),
                    MaxPressure = maxPressure,
                    Points = points
                };
                DetectJump(feature);
                feature.Points = SamplePressureCurvePoints(points, MaxPressureCurveEvidencePointCount);
                return feature;
            }
            catch
            {
                return null;
            }
        }

        private static List<PressureCurvePointSummary> SamplePressureCurvePoints(
            IReadOnlyList<PressureCurvePointSummary> points,
            int maxCount)
        {
            var source = (points ?? Array.Empty<PressureCurvePointSummary>())
                .Where(x => x != null && !double.IsNaN(x.Axis) && !double.IsInfinity(x.Axis)
                    && !double.IsNaN(x.Pressure) && !double.IsInfinity(x.Pressure))
                .ToList();
            if (source.Count <= Math.Max(2, maxCount))
                return source;

            var result = new List<PressureCurvePointSummary>();
            var lastIndex = source.Count - 1;
            for (var i = 0; i < maxCount; i++)
            {
                var index = (int)Math.Round(i * lastIndex / (double)(maxCount - 1));
                var point = source[Math.Max(0, Math.Min(lastIndex, index))];
                result.Add(new PressureCurvePointSummary
                {
                    Axis = point.Axis,
                    Pressure = point.Pressure
                });
            }

            return result;
        }

        private static void ApplyPressureCurveMetadata(
            PressureCurveFeatureSummary feature,
            string file,
            string pressureRoot,
            string dateText)
        {
            if (feature == null)
                return;

            feature.FileName = Path.GetFileName(file) ?? string.Empty;
            feature.RelativePath = GetRelativePathSafe(pressureRoot, file);
            feature.DateText = dateText ?? string.Empty;
            feature.Sn = ExtractPressureCurveSn(file, pressureRoot);
            feature.Station = ExtractPressureCurveStation(feature.FileName);
        }

        private static bool ShouldExcludePressureCurveFeature(PressureCurveFeatureSummary feature)
        {
            if (feature == null)
                return true;

            return string.IsNullOrWhiteSpace(feature.Sn);
        }

        private static string ExtractPressureCurveSn(string file, string pressureRoot)
        {
            var fileName = Path.GetFileNameWithoutExtension(file) ?? string.Empty;
            var sn = ExtractSnFromPressureFileName(fileName);
            if (!string.IsNullOrWhiteSpace(sn))
                return sn;

            var relativePath = GetRelativePathSafe(pressureRoot, file);
            var parts = relativePath.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 1)
            {
                var directorySn = parts[0].Trim();
                if (!string.IsNullOrWhiteSpace(directorySn) && !directorySn.StartsWith("_", StringComparison.Ordinal))
                    return directorySn;
            }

            return string.Empty;
        }

        private static string ExtractSnFromPressureFileName(string fileNameWithoutExtension)
        {
            var text = (fileNameWithoutExtension ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text) || text.StartsWith("_", StringComparison.Ordinal))
                return string.Empty;

            var index = text.IndexOf('_');
            return index > 0 ? text.Substring(0, index).Trim() : text;
        }

        private static string ExtractPressureCurveStation(string fileName)
        {
            var match = Regex.Match(fileName ?? string.Empty, @"_([AB])工位_", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value.ToUpperInvariant() : "unknown";
        }

        private static string GetRelativePathSafe(string root, string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            try
            {
                var fullPath = Path.GetFullPath(path);
                var fullRoot = string.IsNullOrWhiteSpace(root)
                    ? string.Empty
                    : Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;
                if (!string.IsNullOrWhiteSpace(fullRoot)
                    && fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return fullPath.Substring(fullRoot.Length);
                }
            }
            catch
            {
            }

            return Path.GetFileName(path) ?? string.Empty;
        }

        private static void DetectJump(PressureCurveFeatureSummary feature)
        {
            if (feature == null || feature.Points == null || feature.Points.Count < 2)
            {
                ApplyJumpStatus(feature, MissingEffectiveJumpKind);
                return;
            }

            var maxIndex = FindMaxPressureIndex(feature.Points);
            if (TryDetectPrePeakDrop(feature.Points, maxIndex, out var peakPoint, out var valleyPoint, out var dropDelta))
            {
                ApplyJump(feature, "正常跳变", peakPoint, valleyPoint, dropDelta);
                return;
            }

            if (TryDetectAbnormalPlateau(feature.Points, maxIndex, out peakPoint, out valleyPoint, out dropDelta))
            {
                ApplyJump(feature, "异常跳变", peakPoint, valleyPoint, dropDelta);
                return;
            }

            ApplyJumpStatus(feature, MissingEffectiveJumpKind);
        }

        private static void ApplyJump(
            PressureCurveFeatureSummary feature,
            string jumpKind,
            PressureCurvePointSummary peakPoint,
            PressureCurvePointSummary valleyPoint,
            double jumpDelta)
        {
            if (feature == null)
                return;

            feature.JumpKind = jumpKind;
            feature.JumpPeakAxis = peakPoint.Axis;
            feature.JumpPeakPressure = peakPoint.Pressure;
            feature.JumpAxis = valleyPoint.Axis;
            feature.JumpPressure = valleyPoint.Pressure;
            feature.JumpDelta = jumpDelta;
        }

        private static void ApplyJumpStatus(PressureCurveFeatureSummary feature, string jumpKind)
        {
            if (feature == null)
                return;

            feature.JumpKind = jumpKind ?? string.Empty;
            feature.JumpPeakAxis = null;
            feature.JumpPeakPressure = null;
            feature.JumpAxis = null;
            feature.JumpPressure = null;
            feature.JumpDelta = 0;
        }

        private static int FindMaxPressureIndex(IReadOnlyList<PressureCurvePointSummary> points)
        {
            var index = 0;
            var maxPressure = double.MinValue;
            for (var i = 0; i < points.Count; i++)
            {
                if (points[i].Pressure > maxPressure)
                {
                    maxPressure = points[i].Pressure;
                    index = i;
                }
            }

            return index;
        }

        private static bool TryDetectPrePeakDrop(
            IReadOnlyList<PressureCurvePointSummary> points,
            int maxIndex,
            out PressureCurvePointSummary peakPoint,
            out PressureCurvePointSummary valleyPoint,
            out double jumpDelta)
        {
            peakPoint = null;
            valleyPoint = null;
            jumpDelta = 0;
            if (points == null || points.Count < 3 || maxIndex <= 1)
                return false;

            var bestDrop = 0.0;
            for (var i = 1; i < maxIndex; i++)
            {
                if (points[i].Pressure >= points[i - 1].Pressure)
                    continue;

                var peakIndex = i - 1;
                var valleyIndex = i;
                while (valleyIndex + 1 < maxIndex
                    && points[valleyIndex + 1].Pressure <= points[valleyIndex].Pressure)
                {
                    valleyIndex++;
                }

                var hasRecovery = valleyIndex + 1 < maxIndex
                    && points[valleyIndex + 1].Pressure > points[valleyIndex].Pressure;
                if (!hasRecovery)
                {
                    i = valleyIndex;
                    continue;
                }

                var drop = points[peakIndex].Pressure - points[valleyIndex].Pressure;
                if (points[valleyIndex].Pressure < MinimumJumpPressure || drop < MinimumJumpDrop)
                {
                    i = valleyIndex;
                    continue;
                }

                if (drop > bestDrop)
                {
                    bestDrop = drop;
                    peakPoint = points[peakIndex];
                    valleyPoint = points[valleyIndex];
                    jumpDelta = points[valleyIndex].Pressure - points[peakIndex].Pressure;
                }

                i = valleyIndex;
            }

            return peakPoint != null && valleyPoint != null;
        }

        private static bool TryDetectAbnormalPlateau(
            IReadOnlyList<PressureCurvePointSummary> points,
            int maxIndex,
            out PressureCurvePointSummary plateauStart,
            out PressureCurvePointSummary plateauEnd,
            out double jumpDelta)
        {
            plateauStart = null;
            plateauEnd = null;
            jumpDelta = 0;
            if (points == null || points.Count < PlateauSegmentWindowSize + 2 || maxIndex <= PlateauSegmentWindowSize)
                return false;

            var segments = BuildSlopeSegments(points, maxIndex);
            if (segments.Count < PlateauSegmentWindowSize + PlateauRecoverySegmentCount)
                return false;

            var baselineSlope = Median(segments
                .Where(x => x.End.Pressure >= MinimumJumpPressure && x.Slope > 0)
                .Select(x => x.Slope)
                .ToList());
            if (baselineSlope <= 0)
                return false;

            PlateauCandidate best = null;
            for (var i = 0; i + PlateauSegmentWindowSize <= segments.Count; i++)
            {
                var first = segments[i];
                var last = segments[i + PlateauSegmentWindowSize - 1];
                var start = first.Start;
                var end = last.End;
                if (start.Pressure < MinimumJumpPressure)
                    continue;

                var axisSpan = end.Axis - start.Axis;
                if (axisSpan < AbnormalPlateauMinAxisSpan)
                    continue;

                var pressureDelta = end.Pressure - start.Pressure;
                if (pressureDelta < 0)
                    continue;

                var plateauSlope = pressureDelta / axisSpan;
                if (plateauSlope > baselineSlope * AbnormalPlateauSlopeRatio)
                    continue;

                var recoverySlope = AverageRecoverySlope(segments, i + PlateauSegmentWindowSize, PlateauRecoverySegmentCount);
                if (recoverySlope < baselineSlope * AbnormalPlateauRecoverySlopeRatio)
                    continue;

                var candidate = new PlateauCandidate
                {
                    Start = start,
                    End = end,
                    SlopeRatio = plateauSlope / baselineSlope,
                    AxisSpan = axisSpan,
                    RecoverySlope = recoverySlope
                };
                if (best == null
                    || candidate.SlopeRatio < best.SlopeRatio
                    || (Math.Abs(candidate.SlopeRatio - best.SlopeRatio) < 0.0001 && candidate.AxisSpan > best.AxisSpan))
                {
                    best = candidate;
                }
            }

            if (best == null)
                return false;

            plateauStart = best.Start;
            plateauEnd = best.End;
            jumpDelta = plateauEnd.Pressure - plateauStart.Pressure;
            return true;
        }

        private static List<PressureSlopeSegment> BuildSlopeSegments(IReadOnlyList<PressureCurvePointSummary> points, int maxIndex)
        {
            var result = new List<PressureSlopeSegment>();
            for (var i = 1; i <= maxIndex && i < points.Count; i++)
            {
                var start = points[i - 1];
                var end = points[i];
                var axisDelta = end.Axis - start.Axis;
                if (axisDelta <= 0)
                    continue;

                var pressureDelta = end.Pressure - start.Pressure;
                result.Add(new PressureSlopeSegment
                {
                    Start = start,
                    End = end,
                    Slope = pressureDelta / axisDelta
                });
            }

            return result;
        }

        private static double AverageRecoverySlope(IReadOnlyList<PressureSlopeSegment> segments, int startIndex, int maxCount)
        {
            var values = new List<double>();
            for (var i = startIndex; i < segments.Count && values.Count < maxCount; i++)
            {
                if (segments[i].Slope > 0)
                    values.Add(segments[i].Slope);
            }

            return values.Count == 0 ? 0 : values.Average();
        }

        private static double Median(List<double> values)
        {
            if (values == null || values.Count == 0)
                return 0;

            values.Sort();
            var middle = values.Count / 2;
            return values.Count % 2 == 1
                ? values[middle]
                : (values[middle - 1] + values[middle]) / 2.0;
        }

        private static double? Percentile(IReadOnlyList<double> values, double percentile)
        {
            if (values == null || values.Count == 0)
                return null;

            if (values.Count == 1)
                return values[0];

            var position = (values.Count - 1) * percentile;
            var lower = (int)Math.Floor(position);
            var upper = (int)Math.Ceiling(position);
            if (lower == upper)
                return values[lower];

            var weight = position - lower;
            return values[lower] + (values[upper] - values[lower]) * weight;
        }

        private static JToken ToNumberToken(double? value)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
                return JValue.CreateNull();

            return new JValue(Math.Round(value.Value, 3));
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

        private static string ResolveVariantRootPath(ProcessDataSourceConfig config, string variantCode)
        {
            if (config == null)
                return string.Empty;

            return string.Equals(NormalizeVariantCode(variantCode), "SM", StringComparison.OrdinalIgnoreCase)
                ? config.SmDataRootPath
                : config.LgDataRootPath;
        }

        private static string BuildDateRoot(string rootPath, ProcessDataSourceConfig config, DateTime date)
        {
            if (string.IsNullOrWhiteSpace(rootPath))
                return string.Empty;

            var pattern = string.IsNullOrWhiteSpace(config?.DateDirectoryPattern)
                ? "yyyy-MM-dd"
                : config.DateDirectoryPattern;
            return Path.Combine(rootPath, date.ToString(pattern, CultureInfo.InvariantCulture));
        }

        private static string BuildRelativePath(string rootPath, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(rootPath) || string.IsNullOrWhiteSpace(relativePath))
                return string.Empty;

            return Path.Combine(rootPath, relativePath);
        }

        private static string NormalizeVariantCode(string value)
        {
            var text = (value ?? string.Empty).Trim().ToUpperInvariant();
            return text.IndexOf("SM", StringComparison.OrdinalIgnoreCase) >= 0 ? "SM" : "LG";
        }

        private static IEnumerable<string> EnumeratePressureCurveFilesSafe(string directory, string pattern)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return Enumerable.Empty<string>();

            try
            {
                return Directory.EnumerateFiles(
                    directory,
                    string.IsNullOrWhiteSpace(pattern) ? "*.*" : pattern,
                    System.IO.SearchOption.AllDirectories);
            }
            catch
            {
                return Enumerable.Empty<string>();
            }
        }

        private static string GetFirstValue(IDictionary<string, string> row, params string[] names)
        {
            if (row == null)
                return string.Empty;

            foreach (var name in names ?? Array.Empty<string>())
            {
                if (row.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value))
                    return value;

                var pair = row.FirstOrDefault(x => string.Equals(CleanHeader(x.Key), CleanHeader(name), StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(pair.Value))
                    return pair.Value;
            }

            return string.Empty;
        }

        private static void NormalizeHeaders(IList<string> headers)
        {
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Count; i++)
            {
                var name = string.IsNullOrWhiteSpace(headers[i])
                    ? "Column" + (i + 1).ToString(CultureInfo.InvariantCulture)
                    : headers[i];
                if (seen.TryGetValue(name, out var count))
                {
                    count++;
                    seen[name] = count;
                    name = name + "_" + count.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    seen[name] = 1;
                }

                headers[i] = name;
            }
        }

        private static string DetectDelimiter(string line)
        {
            var text = line ?? string.Empty;
            var comma = text.Count(x => x == ',');
            var semicolon = text.Count(x => x == ';');
            var tab = text.Count(x => x == '\t');
            if (semicolon > comma && semicolon >= tab)
                return ";";
            if (tab > comma && tab > semicolon)
                return "\t";

            return ",";
        }

        private static string NormalizeStation(string value)
        {
            var text = (value ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            if (string.Equals(text, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "A", StringComparison.OrdinalIgnoreCase)
                || text.IndexOf("A工位", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("工位1", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "1";
            }

            if (string.Equals(text, "2", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "B", StringComparison.OrdinalIgnoreCase)
                || text.IndexOf("B工位", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("工位2", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "2";
            }

            return text;
        }

        private static string[] SplitSimpleDelimitedLine(string line, string delimiter)
        {
            var text = line ?? string.Empty;
            if (delimiter == "\t")
                return text.Split('\t');
            if (delimiter == ";")
                return text.Split(';');

            return text.Split(',');
        }

        private static bool TryExtractNumber(string text, out double value)
        {
            value = 0;
            var normalized = (text ?? string.Empty).Trim().Replace(",", string.Empty);
            var match = Regex.Match(normalized, @"[-+]?\d+(?:\.\d+)?(?:[Ee][-+]?\d+)?");
            if (!match.Success)
                return false;

            return double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryParseDouble(string text, out double value)
        {
            return double.TryParse((text ?? string.Empty).Trim().TrimStart('\uFEFF'),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value);
        }

        private static string CleanHeader(string text)
        {
            return (text ?? string.Empty).Trim().TrimStart('\uFEFF').Trim();
        }

        private sealed class OutboundProcessRecord
        {
            public string Sn { get; set; } = string.Empty;
            public string DateText { get; set; } = string.Empty;
            public Dictionary<string, string> Record { get; set; } =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class MetricAccumulator
        {
            public string Category { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string Source { get; set; } = string.Empty;
            public List<double> Values { get; } = new List<double>();
            public Dictionary<string, List<double>> ValuesByDate { get; } =
                new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, List<double>> ValuesByStation { get; } =
                new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, List<MetricSampleSummary>> SamplesByDate { get; } =
                new Dictionary<string, List<MetricSampleSummary>>(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class MetricSampleSummary
        {
            public string DateText { get; set; } = string.Empty;
            public string Sn { get; set; } = string.Empty;
            public string Station { get; set; } = string.Empty;
            public double Value { get; set; }
        }

        private sealed class RecentAnomalyCandidate
        {
            public string DateText { get; set; } = string.Empty;
            public string Dimension { get; set; } = string.Empty;
            public string Issue { get; set; } = string.Empty;
            public string Severity { get; set; } = string.Empty;
            public double SeverityScore { get; set; }
            public string CurrentValueText { get; set; } = string.Empty;
            public string BaselineText { get; set; } = string.Empty;
            public string SampleText { get; set; } = string.Empty;
            public string FocusObjectText { get; set; } = string.Empty;
            public string Evidence { get; set; } = string.Empty;
            public string ActionHint { get; set; } = string.Empty;
            public JArray SampleEvidence { get; set; } = new JArray();
        }

        private sealed class PressureCurveFeatureSummary
        {
            public string DateText { get; set; } = string.Empty;
            public string FileName { get; set; } = string.Empty;
            public string RelativePath { get; set; } = string.Empty;
            public string Sn { get; set; } = string.Empty;
            public string Station { get; set; } = string.Empty;
            public int PointCount { get; set; }
            public double MinPressure { get; set; }
            public double MaxPressure { get; set; }
            public string JumpKind { get; set; } = string.Empty;
            public double? JumpPeakAxis { get; set; }
            public double? JumpPeakPressure { get; set; }
            public double? JumpAxis { get; set; }
            public double? JumpPressure { get; set; }
            public double JumpDelta { get; set; }
            public List<PressureCurvePointSummary> Points { get; set; } = new List<PressureCurvePointSummary>();
        }

        private sealed class PressureCurvePointSummary
        {
            public double Axis { get; set; }
            public double Pressure { get; set; }
        }

        private sealed class PressureSlopeSegment
        {
            public PressureCurvePointSummary Start { get; set; }
            public PressureCurvePointSummary End { get; set; }
            public double Slope { get; set; }
        }

        private sealed class PlateauCandidate
        {
            public PressureCurvePointSummary Start { get; set; }
            public PressureCurvePointSummary End { get; set; }
            public double SlopeRatio { get; set; }
            public double AxisSpan { get; set; }
            public double RecoverySlope { get; set; }
        }

        private sealed class MachineComparisonBuildResult
        {
            public ProcessMachineComparisonSlot Slot { get; set; } = new ProcessMachineComparisonSlot();
            public ProcessAnalysisPayload Payload { get; set; }
            public string StatusCode { get; set; } = string.Empty;
            public string StatusText { get; set; } = string.Empty;
            public string Error { get; set; } = string.Empty;
        }

        private sealed class MachineComparisonSummary
        {
            public int AlignedUniqueSn { get; set; }
            public int ActiveDateCount { get; set; }
            public int PressureCurveFiles { get; set; }
            public int ConcernCurveCount { get; set; }
            public double ConcernCurveRate { get; set; }
            public int AbnormalJump { get; set; }
            public int MissingEffectiveJump { get; set; }
        }
    }

    public sealed class ProcessMachineComparisonSlot
    {
        public string SlotCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string RootPath { get; set; } = string.Empty;
        public bool IsBaseline { get; set; }
    }

    public sealed class ProcessAnalysisPayload
    {
        public string ProcessTask { get; set; } = string.Empty;
        public string ProcessDataJson { get; set; } = string.Empty;
        public JObject ProcessData { get; set; }
        public int OutboundRecordCount { get; set; }
        public int PressureCurveFileCount { get; set; }
        public int ProcessMetricStatCount { get; set; }
    }
}
