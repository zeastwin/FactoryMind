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
        private const string MissingEffectiveJumpKind = "未出现有效跳变";
        private const string LinkedSnCurve = "sn_linked_curve";
        private const string BlankSnCurve = "blank_sn_curve";
        private const string UnlinkedSnCurve = "unlinked_sn_curve";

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
            "S2_工位1保压压力",
            "S2_工位2保压压力",
            "S2_扣B2B峰值",
            "S2_扣B2B谷值"
        };

        private static readonly string[] ImageExtensions =
        {
            ".jpg",
            ".jpeg",
            ".png",
            ".bmp",
            ".gif",
            ".webp"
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

            var outboundRecordCountByDate = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var pressureCurveFileCountByDate = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var pressureCurveSnLinkedCountByDate = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var pressureCurveUnlinkedSnCountByDate = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var metricValues = new Dictionary<string, MetricAccumulator>(StringComparer.OrdinalIgnoreCase);
            var pressureFeatures = new List<PressureCurveFeatureSummary>();
            var outboundSnSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var outboundRecords = 0;
            var nonEmptySnRecords = 0;

            foreach (var date in dates)
            {
                var dateText = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var dateRoot = BuildDateRoot(rootPath, config, date);
                var outputFile = BuildRelativePath(dateRoot, config?.OutputDataRelativePath);
                var dailyRows = 0;

                if (!string.IsNullOrWhiteSpace(outputFile) && File.Exists(outputFile))
                {
                    foreach (var record in ReadCsvRecords(outputFile))
                    {
                        var sn = GetFirstValue(record, "HSN", "SN", "HSG_SN", "HSG SN", "HSG条码", "产品条码").Trim();
                        if (string.IsNullOrWhiteSpace(sn))
                            continue;

                        dailyRows++;
                        outboundRecords++;
                        nonEmptySnRecords++;
                        outboundSnSet.Add(sn);

                        AddRecordMetricValues(metricValues, record);
                    }
                }

                outboundRecordCountByDate[dateText] = dailyRows;
            }

            foreach (var date in dates)
            {
                var dateText = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var dateRoot = BuildDateRoot(rootPath, config, date);
                var pressureRoot = BuildRelativePath(dateRoot, config?.PressureCurveDataRelativePath);
                var pressureFiles = EnumeratePressureCurveFilesSafe(pressureRoot, "*.csv").ToList();
                var dailyCurves = 0;
                var dailyLinked = 0;
                var dailyUnlinked = 0;
                foreach (var file in pressureFiles)
                {
                    var feature = TryReadPressureCurve(file);
                    if (feature == null)
                        continue;

                    ApplyPressureCurveMetadata(feature, file, pressureRoot, dateText, outboundSnSet);
                    if (ShouldExcludePressureCurveFeature(feature))
                        continue;

                    dailyCurves++;
                    if (string.Equals(feature.LinkageType, LinkedSnCurve, StringComparison.Ordinal))
                        dailyLinked++;
                    else
                        dailyUnlinked++;

                    pressureFeatures.Add(feature);
                }

                pressureCurveFileCountByDate[dateText] = dailyCurves;
                pressureCurveSnLinkedCountByDate[dateText] = dailyLinked;
                pressureCurveUnlinkedSnCountByDate[dateText] = dailyUnlinked;
            }

            var fixedReferenceData = BuildFixedReferenceData(config, variant);
            var processMetricStatistics = BuildProcessMetricStatistics(metricValues);
            var data = new JObject
            {
                ["schema_version"] = "b2b_process_analysis_v2_3",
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
                ["engineering_semantics"] = BuildEngineeringSemanticsJson(),
                ["sample_definition"] = new JObject
                {
                    ["outbound_record_unit"] = "出站数据有效SN记录，近似代表一次工艺循环或出站记录；空SN行不进入核心统计",
                    ["pressure_curve_unit"] = "有效PressureData CSV 文件，每个文件代表一条压力曲线；明显无效曲线不进入核心统计",
                    ["sn_usage_note"] = "当前分析保留出站SN、压力曲线SN和未匹配SN状态，压力曲线按SN关联/未匹配SN分层。"
                },
                ["data_overview"] = new JObject
                {
                    ["metric_composition"] = new JArray(
                        "出站过程指标：组装高度、组装压力、组装对位补偿，并标注有效指标、站别互斥、零值混合和固定常量；占位字段不进入核心统计",
                        "压力曲线特征：递归读取PressureData，按SN关联曲线、未匹配SN曲线和A/B工位分层统计",
                        "固定参考数据：刚性精度、校验块复检、压印均匀度图片目录"),
                    ["sample_situation"] = new JObject
                    {
                        ["outbound_records"] = outboundRecords,
                        ["records_with_non_empty_sn"] = nonEmptySnRecords,
                        ["unique_outbound_sn"] = outboundSnSet.Count,
                        ["pressure_curve_files"] = pressureFeatures.Count,
                        ["pressure_curve_sn_linked_files"] = pressureFeatures.Count(x => string.Equals(x.LinkageType, LinkedSnCurve, StringComparison.Ordinal)),
                        ["pressure_curve_unlinked_sn_files"] = pressureFeatures.Count(x => string.Equals(x.LinkageType, UnlinkedSnCurve, StringComparison.Ordinal)),
                        ["pressure_curve_unique_sn"] = pressureFeatures
                            .Where(x => !string.IsNullOrWhiteSpace(x.Sn))
                            .Select(x => x.Sn)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .Count(),
                        ["fixed_reference_item_count"] = fixedReferenceData.Count
                    },
                    ["date_coverage"] = new JObject
                    {
                        ["outbound_records_by_date"] = ToDateCountObject(outboundRecordCountByDate),
                        ["pressure_curve_files_by_date"] = ToDateCountObject(pressureCurveFileCountByDate),
                        ["pressure_curve_sn_linked_files_by_date"] = ToDateCountObject(pressureCurveSnLinkedCountByDate),
                        ["pressure_curve_unlinked_sn_files_by_date"] = ToDateCountObject(pressureCurveUnlinkedSnCountByDate)
                    }
                },
                ["field_semantics"] = BuildFieldSemanticsJson(processMetricStatistics),
                ["sn_linkage_summary"] = BuildSnLinkageSummary(outboundSnSet, pressureFeatures),
                ["process_metric_statistics"] = processMetricStatistics,
                ["pressure_curve_statistics"] = BuildPressureCurveStatisticsJson(pressureFeatures),
                ["fixed_reference_data"] = fixedReferenceData,
                ["data_limitations"] = BuildDataLimitations(outboundRecords, outboundSnSet.Count, pressureFeatures, processMetricStatistics, fixedReferenceData)
            };

            return new ProcessAnalysisPayload
            {
                ProcessTask = BuildProcessTask(variant, rangeText),
                ProcessDataJson = data.ToString(Formatting.None),
                ProcessData = data,
                OutboundRecordCount = outboundRecords,
                PressureCurveFileCount = pressureFeatures.Count,
                ProcessMetricStatCount = processMetricStatistics.Count,
                FixedReferenceDataCount = fixedReferenceData.Count
            };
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

            return "分析 " + scope + " B2B 组装过程指标。请结合字段语义、SN关联关系和压力曲线分层统计，区分有效过程指标、站别互斥字段、零值混合字段、算法状态、数据质量和工程关注方向；重点覆盖出站高度、压力、对位补偿、压力曲线跳变识别结果，以及SN关联曲线与未匹配SN曲线的差异。输出数据概览、关键发现、核心结论和建议。";
        }

        private static JObject BuildEngineeringSemanticsJson()
        {
            return new JObject
            {
                ["observed_range_p10_p90"] = "样本主要分布的观测区间，用于描述分布集中程度，不等同规格、管控标准或推荐设定值。",
                ["missing_effective_jump"] = "压力曲线未呈现满足当前定义的有效跳变特征，是需要分析的压力曲线关注状态；不等同产品OKNG字段或不良率，可能对应真实无跳变、跳变幅度过小、平台异常或采样/阈值不匹配。",
                ["zero_value_metrics"] = "零值可能来自工位未触发、空循环或真实过程异常；占位/未启用字段会在本地输入阶段剔除，含大量零值的保留指标需要分层解释，非零有效分布优先参考 nonzero_statistics。",
                ["station_exclusive_metrics"] = "工位1/工位2相关字段通常按S2_组装工位互斥触发；非对应工位的0值已在本地输入阶段剔除，不进入核心统计或摘要，匹配工位内的0值仍保留为可能的过程异常。",
                ["tiny_float_placeholders"] = "接近0的极小浮点数通常是设备或PLC默认占位值，已按无效占位从核心统计中剔除，不应解释为有效补偿量。",
                ["capability_assessment"] = "当前输入未提供USL/LSL等规格上下限，适合输出观测分布、可疑数据特征和工程关注方向。"
            };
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
                ["source"] = metric.Source,
                ["field_role"] = fieldRole,
                ["sample_count"] = values.Count,
                ["median"] = ToNumberToken(Percentile(values, 0.50)),
                ["observed_range_p10_p90"] = new JArray(ToNumberToken(Percentile(values, 0.10)), ToNumberToken(Percentile(values, 0.90))),
                ["min"] = ToNumberToken(values.First()),
                ["max"] = ToNumberToken(values.Last()),
                ["zero_count"] = zeroCount,
                ["zero_ratio"] = Math.Round(zeroRatio, 4),
                ["tiny_value_count"] = tinyValueCount,
                ["tiny_value_ratio"] = Math.Round(tinyValueRatio, 4),
                ["unique_value_count"] = uniqueValueCount
            };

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

            var stationStatistics = BuildStationStatisticsJson(metric.ValuesByStation);
            if (stationStatistics.Count > 0)
                item["station_statistics"] = stationStatistics;

            return item;
        }

        private static bool IsCoreOrDataQualityMetric(JObject item)
        {
            var category = (string)item["category"] ?? string.Empty;
            return string.Equals(category, "组装高度", StringComparison.Ordinal)
                || string.Equals(category, "组装压力", StringComparison.Ordinal)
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

        private static JArray BuildFieldSemanticsJson(JArray processMetricStatistics)
        {
            var result = new JArray();
            foreach (var item in (processMetricStatistics ?? new JArray()).OfType<JObject>())
            {
                var semantic = new JObject
                {
                    ["category"] = item["category"],
                    ["metric"] = item["metric"],
                    ["field_role"] = item["field_role"],
                    ["sample_count"] = item["sample_count"],
                    ["zero_ratio"] = item["zero_ratio"],
                    ["tiny_value_ratio"] = item["tiny_value_ratio"],
                    ["unique_value_count"] = item["unique_value_count"]
                };

                if (item["interpretation_hint"] != null)
                    semantic["interpretation_hint"] = item["interpretation_hint"];
                if (item["station_statistics"] != null)
                    semantic["has_station_statistics"] = true;

                result.Add(semantic);
            }

            return result;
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

            if (IsStationExclusiveMetric(metricName))
                return "station_exclusive_metric";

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
                case "station_exclusive_metric":
                    return "按组装工位互斥触发，非对应工位0值已剔除，匹配工位内0值仍按可能过程异常保留";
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

        private static bool IsStationExclusiveMetric(string metricName)
        {
            var name = metricName ?? string.Empty;
            return name.IndexOf("工位1", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("工位2", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ShouldSkipStationExclusiveZero(string metricName, string station, double value)
        {
            if (!IsZeroLike(value))
                return false;

            var expectedStation = ResolveMetricExpectedStation(metricName);
            if (string.IsNullOrWhiteSpace(expectedStation) || string.IsNullOrWhiteSpace(station))
                return false;

            return !string.Equals(expectedStation, station, StringComparison.OrdinalIgnoreCase);
        }

        private static string ResolveMetricExpectedStation(string metricName)
        {
            var name = metricName ?? string.Empty;
            if (name.IndexOf("工位1", StringComparison.OrdinalIgnoreCase) >= 0)
                return "1";

            if (name.IndexOf("工位2", StringComparison.OrdinalIgnoreCase) >= 0)
                return "2";

            return string.Empty;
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
            data["source"] = "PressureData";
            data["curve_linkage_counts"] = BuildStringCounts(list.Select(x => x.LinkageType));
            data["jump_type_counts_by_date"] = BuildJumpTypeCountsByDate(list);
            data["sn_linked_jump_type_counts_by_date"] = BuildJumpTypeCountsByDate(list.Where(x => string.Equals(x.LinkageType, LinkedSnCurve, StringComparison.Ordinal)).ToList());
            data["sn_linked_curves"] = BuildPressureCurveGroupStatistics(list.Where(x => string.Equals(x.LinkageType, LinkedSnCurve, StringComparison.Ordinal)).ToList());
            data["unlinked_sn_curves"] = BuildPressureCurveGroupStatistics(list.Where(x => string.Equals(x.LinkageType, UnlinkedSnCurve, StringComparison.Ordinal)).ToList());
            data["by_station"] = BuildPressureCurveStationGroups(list);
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
                ["min_pressure"] = BuildNumericStatObject(list.Select(x => (double?)x.MinPressure)),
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

        private static JObject BuildPressureCurveStationGroups(IReadOnlyList<PressureCurveFeatureSummary> features)
        {
            var result = new JObject();
            foreach (var group in (features ?? Array.Empty<PressureCurveFeatureSummary>())
                .GroupBy(x => string.IsNullOrWhiteSpace(x.Station) ? "unknown" : x.Station, StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                result[group.Key] = BuildPressureCurveGroupStatistics(group.ToList());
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

        private static JArray BuildFixedReferenceData(ProcessDataSourceConfig config, string variantCode)
        {
            var variant = NormalizeVariantCode(variantCode);
            var result = new JArray();
            if (string.Equals(variant, "SM", StringComparison.OrdinalIgnoreCase))
            {
                AddFixedReference(result, config?.FixedParameterSmFilePath, "刚性精度Excel");
                AddFixedReference(result, config?.FixedParameterSmRecheckFilePath, "复检数据");
                AddFixedReference(result, config?.FixedParameterSmImprintImagePath, "压印均匀度图片目录");
            }
            else
            {
                AddFixedReference(result, config?.FixedParameterLgFilePath, "刚性精度Excel");
                AddFixedReference(result, config?.FixedParameterLgRecheckFilePath, "复检数据");
                AddFixedReference(result, config?.FixedParameterLgImprintImagePath, "压印均匀度图片目录");
            }

            return result;
        }

        private static void AddFixedReference(JArray result, string path, string type)
        {
            if (result == null || string.IsNullOrWhiteSpace(path))
                return;

            var item = new JObject
            {
                ["name"] = GetDisplayName(path),
                ["type"] = type,
                ["path"] = path
            };

            if (Directory.Exists(path))
            {
                item["status"] = "available";
                item["image_count"] = EnumerateFilesSafe(path, "*.*")
                    .Count(x => ImageExtensions.Contains((Path.GetExtension(x) ?? string.Empty).ToLowerInvariant()));
            }
            else if (File.Exists(path))
            {
                item["status"] = "available";
                item["file_size_bytes"] = SafeGetFileLength(path);
            }
            else
            {
                item["status"] = "missing";
            }

            result.Add(item);
        }

        private static JArray BuildDataLimitations(
            int outboundRecords,
            int outboundUniqueSnCount,
            IReadOnlyList<PressureCurveFeatureSummary> pressureFeatures,
            JArray processMetricStatistics,
            JArray fixedReferenceData)
        {
            var pressureCurveFiles = pressureFeatures?.Count ?? 0;
            var limitations = new JArray();
            if (outboundRecords != pressureCurveFiles)
                limitations.Add("出站有效SN记录数与有效压力曲线文件数不是一一对应关系，当前按出站记录、SN关联曲线、未匹配SN曲线分别分析。");

            var pressureSnWithoutOutbound = (pressureFeatures ?? Array.Empty<PressureCurveFeatureSummary>())
                .Where(x => string.Equals(x.LinkageType, UnlinkedSnCurve, StringComparison.Ordinal))
                .Select(x => x.Sn)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
            if (pressureSnWithoutOutbound > 0)
                limitations.Add("存在PressureData曲线SN未匹配当前出站SN，需按未匹配SN曲线谨慎解释。");

            if (outboundUniqueSnCount == 0 && pressureCurveFiles > 0)
                limitations.Add("当前出站记录未提供有效SN，压力曲线只能按文件级别和未匹配SN状态分析。");

            if ((processMetricStatistics ?? new JArray()).OfType<JObject>().Any(x => !string.IsNullOrWhiteSpace((string)x["interpretation_hint"])))
                limitations.Add("部分保留字段存在全量0或大量0值，应优先按工位未触发、空循环或过程异常分层理解。");

            limitations.Add("当前输入没有明确工艺规格上下限，过程能力或达标状态需要结合规格后判断。");

            if ((fixedReferenceData ?? new JArray()).Count > 0)
                limitations.Add("当前固定参考数据仅提供可用状态摘要，未展开原始测量明细。");

            return limitations;
        }

        private static JObject BuildSnLinkageSummary(
            HashSet<string> outboundSnSet,
            IReadOnlyList<PressureCurveFeatureSummary> pressureFeatures)
        {
            var outboundSns = outboundSnSet ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var curves = pressureFeatures ?? Array.Empty<PressureCurveFeatureSummary>();
            var pressureSns = curves
                .Where(x => !string.IsNullOrWhiteSpace(x.Sn))
                .Select(x => x.Sn)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var matchedSnCount = pressureSns.Count(x => outboundSns.Contains(x));
            var outboundWithoutCurveCount = outboundSns.Count(x => !pressureSns.Contains(x, StringComparer.OrdinalIgnoreCase));
            var pressureSnWithoutOutboundCount = pressureSns.Count(x => !outboundSns.Contains(x));

            return new JObject
            {
                ["outbound_unique_sn"] = outboundSns.Count,
                ["pressure_curve_unique_sn"] = pressureSns.Count,
                ["pressure_curve_sn_matched_to_outbound"] = matchedSnCount,
                ["outbound_sn_without_pressure_curve"] = outboundWithoutCurveCount,
                ["pressure_curve_sn_without_outbound"] = pressureSnWithoutOutboundCount,
                ["pressure_curve_files_by_linkage"] = BuildStringCounts(curves.Select(x => x.LinkageType)),
                ["pressure_curve_files_with_sn"] = curves.Count(x => !string.IsNullOrWhiteSpace(x.Sn)),
                ["pressure_curve_files_without_sn"] = curves.Count(x => string.IsNullOrWhiteSpace(x.Sn))
            };
        }

        private static void AddRecordMetricValues(IDictionary<string, MetricAccumulator> metrics, IDictionary<string, string> record)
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

                if (ShouldSkipStationExclusiveZero(name, station, value))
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
                feature.Points = null;
                return feature;
            }
            catch
            {
                return null;
            }
        }

        private static void ApplyPressureCurveMetadata(
            PressureCurveFeatureSummary feature,
            string file,
            string pressureRoot,
            string dateText,
            HashSet<string> outboundSnSet)
        {
            if (feature == null)
                return;

            feature.FileName = Path.GetFileName(file) ?? string.Empty;
            feature.RelativePath = GetRelativePathSafe(pressureRoot, file);
            feature.DateText = dateText ?? string.Empty;
            feature.Sn = ExtractPressureCurveSn(file, pressureRoot);
            feature.Station = ExtractPressureCurveStation(feature.FileName);
            if (string.IsNullOrWhiteSpace(feature.Sn))
            {
                feature.LinkageType = BlankSnCurve;
            }
            else if ((outboundSnSet ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Contains(feature.Sn))
            {
                feature.LinkageType = LinkedSnCurve;
            }
            else
            {
                feature.LinkageType = UnlinkedSnCurve;
            }
        }

        private static bool ShouldExcludePressureCurveFeature(PressureCurveFeatureSummary feature)
        {
            if (feature == null)
                return true;

            return string.Equals(feature.LinkageType, BlankSnCurve, StringComparison.Ordinal);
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

        private static JObject ToDateCountObject(IEnumerable<KeyValuePair<string, int>> values)
        {
            var obj = new JObject();
            foreach (var pair in values ?? Enumerable.Empty<KeyValuePair<string, int>>())
                obj[pair.Key] = pair.Value;

            return obj;
        }

        private static IEnumerable<string> EnumerateFilesSafe(string directory, string pattern)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                return Enumerable.Empty<string>();

            try
            {
                return Directory.EnumerateFiles(directory, string.IsNullOrWhiteSpace(pattern) ? "*.*" : pattern);
            }
            catch
            {
                return Enumerable.Empty<string>();
            }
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

        private static string GetDisplayName(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            var text = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var name = Path.GetFileName(text);
            return string.IsNullOrWhiteSpace(name) ? text : name;
        }

        private static long SafeGetFileLength(string path)
        {
            try
            {
                return new FileInfo(path).Length;
            }
            catch
            {
                return 0;
            }
        }

        private sealed class MetricAccumulator
        {
            public string Category { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string Source { get; set; } = string.Empty;
            public List<double> Values { get; } = new List<double>();
            public Dictionary<string, List<double>> ValuesByStation { get; } =
                new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class PressureCurveFeatureSummary
        {
            public string DateText { get; set; } = string.Empty;
            public string FileName { get; set; } = string.Empty;
            public string RelativePath { get; set; } = string.Empty;
            public string Sn { get; set; } = string.Empty;
            public string Station { get; set; } = string.Empty;
            public string LinkageType { get; set; } = string.Empty;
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
    }

    public sealed class ProcessAnalysisPayload
    {
        public string ProcessTask { get; set; } = string.Empty;
        public string ProcessDataJson { get; set; } = string.Empty;
        public JObject ProcessData { get; set; }
        public int OutboundRecordCount { get; set; }
        public int PressureCurveFileCount { get; set; }
        public int ProcessMetricStatCount { get; set; }
        public int FixedReferenceDataCount { get; set; }
    }
}
