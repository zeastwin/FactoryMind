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
            var metricValues = new Dictionary<string, MetricAccumulator>(StringComparer.OrdinalIgnoreCase);
            var pressureFeatures = new List<PressureCurveFeatureSummary>();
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
                        dailyRows++;
                        outboundRecords++;
                        if (!string.IsNullOrWhiteSpace(GetFirstValue(record, "HSN", "SN", "HSG_SN", "HSG SN", "HSG条码", "产品条码")))
                            nonEmptySnRecords++;

                        AddRecordMetricValues(metricValues, record);
                    }
                }

                outboundRecordCountByDate[dateText] = dailyRows;

                var pressureRoot = BuildRelativePath(dateRoot, config?.PressureCurveDataRelativePath);
                var pressureFiles = EnumerateFilesSafe(pressureRoot, "*.csv").ToList();
                pressureCurveFileCountByDate[dateText] = pressureFiles.Count;
                foreach (var file in pressureFiles)
                {
                    var feature = TryReadPressureCurve(file);
                    if (feature != null)
                        pressureFeatures.Add(feature);
                }
            }

            var fixedReferenceData = BuildFixedReferenceData(config, variant);
            var processMetricStatistics = BuildProcessMetricStatistics(metricValues);
            var data = new JObject
            {
                ["schema_version"] = "b2b_process_analysis_v2_1",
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
                    ["outbound_record_unit"] = "出站数据每行记录，近似代表一次工艺循环或出站记录",
                    ["pressure_curve_unit"] = "PressureData CSV 文件，每个文件代表一条压力曲线",
                    ["sn_usage_note"] = "当前分析以出站记录与曲线文件为主要样本单位，SN作为辅助字段。"
                },
                ["data_overview"] = new JObject
                {
                    ["metric_composition"] = new JArray(
                        "出站过程指标：组装高度、组装压力、组装对位补偿",
                        "压力曲线特征：点数、最大/最小压力、跳变类型、峰谷与跳变幅度",
                        "固定参考数据：刚性精度、校验块复检、压印均匀度图片目录"),
                    ["sample_situation"] = new JObject
                    {
                        ["outbound_records"] = outboundRecords,
                        ["records_with_non_empty_sn"] = nonEmptySnRecords,
                        ["pressure_curve_files"] = pressureFeatures.Count,
                        ["fixed_reference_item_count"] = fixedReferenceData.Count
                    },
                    ["date_coverage"] = new JObject
                    {
                        ["outbound_records_by_date"] = ToDateCountObject(outboundRecordCountByDate),
                        ["pressure_curve_files_by_date"] = ToDateCountObject(pressureCurveFileCountByDate)
                    }
                },
                ["process_metric_statistics"] = processMetricStatistics,
                ["pressure_curve_statistics"] = BuildPressureCurveStatisticsJson(pressureFeatures),
                ["fixed_reference_data"] = fixedReferenceData,
                ["data_limitations"] = BuildDataLimitations(outboundRecords, pressureFeatures.Count, processMetricStatistics, fixedReferenceData)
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

            return "分析 " + scope + " B2B 组装过程指标。请区分观测分布、算法状态、数据质量和工程关注方向，重点覆盖出站高度、压力、对位补偿、压力曲线跳变识别结果，以及零值/固定值对判断的影响。输出数据概览、关键发现、核心结论和建议。";
        }

        private static JObject BuildEngineeringSemanticsJson()
        {
            return new JObject
            {
                ["observed_range_p10_p90"] = "样本主要分布的观测区间，用于描述分布集中程度，不等同规格、管控标准或推荐设定值。",
                ["missing_effective_jump"] = "压力曲线未呈现满足当前定义的有效跳变特征，是需要分析的压力曲线关注状态；不等同产品OKNG字段或不良率，可能对应真实无跳变、跳变幅度过小、平台异常或采样/阈值不匹配。",
                ["zero_value_metrics"] = "零值可能来自占位、未启用通道、工位未触发或空循环；含大量零值的指标需要分层解释，非零有效分布优先参考 nonzero_statistics。",
                ["capability_assessment"] = "当前输入未提供USL/LSL等规格上下限，适合输出观测分布、可疑数据特征和工程关注方向。"
            };
        }

        private static JArray BuildProcessMetricStatistics(Dictionary<string, MetricAccumulator> metricValues)
        {
            var allItems = metricValues.Values
                .Where(x => x.Values.Count >= MinimumMetricSampleCount)
                .Select(CreateMetricJson)
                .Where(x => x != null)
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
            var zeroCount = values.Count(x => Math.Abs(x) < 0.0000000001);
            var zeroRatio = values.Count == 0 ? 0 : (double)zeroCount / values.Count;
            var item = new JObject
            {
                ["category"] = metric.Category,
                ["metric"] = metric.Name,
                ["source"] = metric.Source,
                ["sample_count"] = values.Count,
                ["median"] = ToNumberToken(Percentile(values, 0.50)),
                ["observed_range_p10_p90"] = new JArray(ToNumberToken(Percentile(values, 0.10)), ToNumberToken(Percentile(values, 0.90))),
                ["min"] = ToNumberToken(values.First()),
                ["max"] = ToNumberToken(values.Last()),
                ["zero_count"] = zeroCount,
                ["zero_ratio"] = Math.Round(zeroRatio, 4)
            };

            if (zeroRatio >= 0.95)
                item["interpretation_hint"] = "固定0/占位/未启用通道优先";
            else if (zeroRatio >= 0.25)
                item["interpretation_hint"] = "混合了有效记录与0值记录，分布评价需分层";

            var nonZeroValues = values.Where(x => Math.Abs(x) >= 0.0000000001).ToList();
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

            return item;
        }

        private static bool IsCoreOrDataQualityMetric(JObject item)
        {
            var category = (string)item["category"] ?? string.Empty;
            return string.Equals(category, "组装高度", StringComparison.Ordinal)
                || string.Equals(category, "组装压力", StringComparison.Ordinal)
                || !string.IsNullOrWhiteSpace((string)item["interpretation_hint"]);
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

        private static JObject BuildPressureCurveStatisticsJson(IReadOnlyList<PressureCurveFeatureSummary> features)
        {
            var list = features ?? Array.Empty<PressureCurveFeatureSummary>();
            var normalJumps = list.Where(x => string.Equals(x.JumpKind, "正常跳变", StringComparison.Ordinal)).ToList();
            var abnormalJumps = list.Where(x => string.Equals(x.JumpKind, "异常跳变", StringComparison.Ordinal)).ToList();
            var jumpTypeCounts = new JObject();
            foreach (var group in list.GroupBy(x => x.JumpKind ?? string.Empty).OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                jumpTypeCounts[string.IsNullOrWhiteSpace(group.Key) ? "未识别" : group.Key] = group.Count();

            var data = new JObject
            {
                ["source"] = "PressureData",
                ["curve_file_count"] = list.Count,
                ["point_count"] = BuildNumericStatObject(list.Select(x => (double?)x.PointCount)),
                ["max_pressure"] = BuildNumericStatObject(list.Select(x => (double?)x.MaxPressure)),
                ["min_pressure"] = BuildNumericStatObject(list.Select(x => (double?)x.MinPressure)),
                ["jump_type_counts"] = jumpTypeCounts,
                ["normal_jump_feature_statistics"] = new JObject
                {
                    ["sample_count"] = normalJumps.Count,
                    ["jump_peak_pressure"] = BuildNumericStatObject(normalJumps.Select(x => x.JumpPeakPressure)),
                    ["jump_valley_pressure"] = BuildNumericStatObject(normalJumps.Select(x => x.JumpPressure)),
                    ["jump_delta"] = BuildNumericStatObject(normalJumps.Select(x => (double?)x.JumpDelta)),
                    ["jump_axis"] = BuildNumericStatObject(normalJumps.Select(x => x.JumpAxis))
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
            int pressureCurveFiles,
            JArray processMetricStatistics,
            JArray fixedReferenceData)
        {
            var limitations = new JArray();
            if (outboundRecords != pressureCurveFiles)
                limitations.Add("出站记录数与压力曲线文件数不一致，当前只能分别分析分布特征。");

            if ((processMetricStatistics ?? new JArray()).OfType<JObject>().Any(x => !string.IsNullOrWhiteSpace((string)x["interpretation_hint"])))
                limitations.Add("部分字段存在全量0或大量0值，应优先按占位、未启用、工位未触发或空循环记录理解。");

            limitations.Add("当前输入没有明确工艺规格上下限，过程能力或达标状态需要结合规格后判断。");

            if ((fixedReferenceData ?? new JArray()).Count > 0)
                limitations.Add("当前固定参考数据仅提供可用状态摘要，未展开原始测量明细。");

            return limitations;
        }

        private static void AddRecordMetricValues(IDictionary<string, MetricAccumulator> metrics, IDictionary<string, string> record)
        {
            if (record == null)
                return;

            foreach (var pair in record)
            {
                var name = CleanHeader(pair.Key);
                var category = ResolveMetricCategory(name);
                if (string.IsNullOrWhiteSpace(category))
                    continue;

                if (!TryExtractNumber(pair.Value, out var value))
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

                var feature = new PressureCurveFeatureSummary
                {
                    PointCount = points.Count,
                    MinPressure = points.Min(x => x.Pressure),
                    MaxPressure = points.Max(x => x.Pressure),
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

        private static void DetectJump(PressureCurveFeatureSummary feature)
        {
            if (feature == null || feature.Points == null || feature.Points.Count < 2)
            {
                ApplyJumpStatus(feature, "未出现有效跳变");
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

            ApplyJumpStatus(feature, "未出现有效跳变");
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

        private static string GetFirstValue(Dictionary<string, string> row, params string[] names)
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
        }

        private sealed class PressureCurveFeatureSummary
        {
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
