using ClosedXML.Excel;
using EW_Assistant.Warnings;
using Microsoft.VisualBasic.FileIO;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessBarcodeDataService
    {
        private const double MinimumJumpDrop = 0.005;
        private const double MajorJumpDrop = 0.14;
        private const double MinimumJumpPressure = 8.0;
        private const int PlateauSegmentWindowSize = 6;
        private const int PlateauRecoverySegmentCount = 8;
        private const double AbnormalPlateauMinAxisSpan = 0.04;
        private const double AbnormalPlateauSlopeRatio = 0.12;
        private const double AbnormalPlateauRecoverySlopeRatio = 0.45;
        private const string NormalJumpKind = "正常跳变";
        private const string AbnormalJumpKind = "异常跳变";
        private const string NgJumpKind = "NG";
        private const string VisualRecordKeyPrefix = "visual:";
        private const int MaxPressureCurveCacheItems = 4096;
        private static readonly string[] VisualWorkbookExtensions = { ".xlsx", ".xls" };
        private static readonly string[] ImageFilePatterns = { "*.jpg", "*.jpeg", "*.png", "*.bmp", "*.gif", "*.webp" };
        private static readonly object PressureCurveCacheLock = new object();
        private static readonly Dictionary<string, PressureCurveCandidate> PressureCurveCache =
            new Dictionary<string, PressureCurveCandidate>(StringComparer.OrdinalIgnoreCase);
        private static readonly string[] HeaderlessVisualHeaders =
        {
            "检测时间",
            "检测项目",
            "位置",
            "测量值1",
            "测量值2",
            "测量值3",
            "测量值4",
            "测量值5",
            "测量值6",
            "测量值7",
            "判定结果"
        };

        public ProcessBarcodeQueryResult QueryByBarcode(ProcessDataSourceConfig config, string barcode)
        {
            return QueryByBarcode(config, barcode, Enumerable.Empty<DateTime>(), string.Empty);
        }

        public IReadOnlyList<VisualProcessRecord> LoadVisualRecords(ProcessDataSourceConfig config, IEnumerable<DateTime> queryDates)
        {
            if (config == null || !config.HasQueryPath)
                return Array.Empty<VisualProcessRecord>();

            var dates = NormalizeQueryDates(queryDates);
            return EnumerateSnDataScopes(config)
                .SelectMany(scope => EnumerateVisualRecords(config, dates, scope))
                .ToList();
        }

        public IReadOnlyList<ProcessBarcodeListItem> ListBarcodes(ProcessDataSourceConfig config, IEnumerable<DateTime> queryDates)
        {
            return ListBarcodes(config, queryDates, string.Empty);
        }

        public IReadOnlyList<ProcessBarcodeListItem> ListBarcodes(ProcessDataSourceConfig config, IEnumerable<DateTime> queryDates, string variantCode)
        {
            var items = new List<ProcessBarcodeListItem>();
            if (config == null || !config.HasQueryPath)
                return items;

            var dates = NormalizeQueryDates(queryDates);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var scope in ResolveQueryScopes(config, variantCode))
            {
                foreach (var file in EnumerateOutputDataFiles(config, dates, scope))
                {
                    foreach (var record in ReadCsvRecords(file))
                    {
                        var barcode = GetBarcodeValue(record);
                        if (string.IsNullOrWhiteSpace(barcode) || !seen.Add(scope.Code + ":csv:" + barcode))
                            continue;

                        var time = GetFirstValue(record, "Time", "时间", "出站时间", "DateTime", "日期");
                        items.Add(new ProcessBarcodeListItem
                        {
                            Barcode = barcode,
                            QueryKey = barcode,
                            VariantCode = scope.Code,
                            VariantName = scope.Name,
                            DisplayTime = time,
                            DateText = ExtractDateText(file, time),
                            SourceName = scope.Name + " / " + Path.GetFileName(file),
                            SourcePath = file
                        });
                    }
                }
            }

            return items
                .OrderByDescending(x => x.DateText, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(x => x.DisplayTime, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Barcode, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public ProcessRecommendationSampleBatch LoadRecommendationSamples(
            ProcessDataSourceConfig config,
            IEnumerable<DateTime> queryDates,
            string variantCode,
            int? maxSamplesPerVariant)
        {
            var batch = new ProcessRecommendationSampleBatch();
            if (config == null || !config.HasQueryPath)
                return batch;

            var dates = NormalizeQueryDates(queryDates);
            foreach (var scope in ResolveQueryScopes(config, variantCode))
            {
                var samples = LoadOutputRecommendationSamples(config, dates, scope, maxSamplesPerVariant);
                AddPressureCurveRecommendationValues(config, dates, scope, samples);
                foreach (var sample in samples.Items)
                    batch.Samples.Add(sample);

                var summary = scope.Name + " " + samples.Items.Count.ToString(CultureInfo.InvariantCulture);
                if (samples.Items.Count != samples.TotalCount)
                {
                    summary += "/" + samples.TotalCount.ToString(CultureInfo.InvariantCulture);
                }

                batch.VariantSampleSummaries.Add(summary + " 条SN");
            }

            return batch;
        }

        public ProcessBarcodeQueryResult QueryByBarcode(ProcessDataSourceConfig config, string barcode, IEnumerable<DateTime> queryDates)
        {
            return QueryByBarcode(config, barcode, queryDates, string.Empty);
        }

        public ProcessBarcodeQueryResult QueryByBarcode(ProcessDataSourceConfig config, string barcode, IEnumerable<DateTime> queryDates, string variantCode)
        {
            var result = new ProcessBarcodeQueryResult
            {
                ProcessCode = config?.ProcessCode ?? string.Empty,
                Barcode = (barcode ?? string.Empty).Trim(),
                VariantCode = NormalizeVariantCode(variantCode)
            };

            if (config == null || !config.HasQueryPath)
            {
                result.StatusText = "请先配置当前工艺的数据地址。";
                result.Summary = "未配置数据源";
                return result;
            }

            if (string.IsNullOrWhiteSpace(result.Barcode))
            {
                result.StatusText = "请输入产品条码。";
                result.Summary = "条码为空";
                return result;
            }

            var dates = NormalizeQueryDates(queryDates);
            var scopes = ResolveQueryScopes(config, result.VariantCode).ToList();
            if (scopes.Count == 0)
            {
                result.StatusText = string.IsNullOrWhiteSpace(result.VariantCode)
                    ? "请先配置 LG 或 SM 的 SN 数据根目录。"
                    : "请先配置 " + result.VariantCode + " 的 SN 数据根目录。";
                result.Summary = "未配置数据源";
                return result;
            }

            if (!scopes.Any(scope => LoadVisualRecord(config, result, dates, scope)))
            {
                foreach (var scope in scopes)
                {
                    var matchedOutput = LoadOutputData(config, result, dates, scope);
                    var matchedPressure = LoadPressureCurveData(config, result, dates, scope);
                    if (matchedOutput || matchedPressure)
                    {
                        ApplyScope(result, scope);
                        break;
                    }
                }
            }

            var groups = result.Values.Select(x => x.Category).Distinct().Count();
            var sources = result.Artifacts.Count;
            result.Summary = result.Values.Count == 0
                ? "没有找到匹配条码的数据"
                : $"已找到 {result.Values.Count} 个字段，覆盖 {groups} 类数据，关联文件 {sources} 个";
            result.StatusText = result.Values.Count == 0
                ? "未命中：" + result.Barcode
                : "查询完成：" + result.Barcode;
            return result;
        }

        private static bool LoadOutputData(ProcessDataSourceConfig config, ProcessBarcodeQueryResult result, IReadOnlyList<DateTime> queryDates, ProcessDataSourceScope scope)
        {
            if (config == null || scope == null)
                return false;

            foreach (var file in EnumerateOutputDataFiles(config, queryDates, scope))
            {
                if (!TryFindCsvRecord(file, result.Barcode, out var record))
                    continue;

                ApplyScope(result, scope);
                result.OutputDataFile = file;
                result.Artifacts.Add(new ProcessDataArtifact
                {
                    Kind = "出站数据",
                    Name = Path.GetFileName(file),
                    Path = file
                });
                AddValue(result, "数据文件", "出站数据文件", Path.GetFileName(file), "出站数据");

                AddOutputDataValues(result, record);
                return true;
            }

            return false;
        }

        private static bool LoadPressureCurveData(ProcessDataSourceConfig config, ProcessBarcodeQueryResult result, IReadOnlyList<DateTime> queryDates, ProcessDataSourceScope scope)
        {
            if (config == null || scope == null)
                return false;

            var candidates = EnumeratePressureCurveDataRoots(config, queryDates, scope)
                .SelectMany(root => FindBarcodeFiles(root, result.Barcode, "*.csv"))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(CreatePressureCurveCandidate)
                .Where(x => x != null)
                .ToList();
            var candidate = SelectPressureCurveCandidate(candidates);
            if (candidate == null)
                return false;

            var file = candidate.FilePath;
            var feature = candidate.Feature;

            ApplyScope(result, scope);
            result.PressureCurveDataFile = file;
            result.PressureCurve = feature;
            result.Artifacts.Add(new ProcessDataArtifact
            {
                Kind = "压力曲线",
                Name = Path.GetFileName(file),
                Path = file
            });
            AddPressureCurveValues(result, feature, file);
            return true;
        }

        private static void AddOutputDataValues(ProcessBarcodeQueryResult result, Dictionary<string, string> record)
        {
            AddKnownFields(result, record, "组装压力", new[]
            {
                "S2_工位1保压压力",
                "S2_工位2保压压力",
                "S2_扣B2B最大压力",
                "S2_扣B2B峰值",
                "S2_扣B2B谷值"
            }, "出站数据");

            AddContainsFields(result, record, "组装对位精度", "补偿", "出站数据");

            AddKnownFields(result, record, "组装高度", new[]
            {
                "S2_测B2B组装后高度点1",
                "S2_测B2B组装后高度点2",
                "S2_测B2B组装后高度点3",
                "S2_测B2B组装后高度点4",
                "S2_FCM测高上",
                "S2_FCM测高下"
            }, "出站数据");

            AddKnownFields(result, record, "产品节拍", new[] { "Time", "HSN", "SN", "产品CT", "OKNG", "判定结果", "结果" }, "出站数据");
        }

        private static void AddPressureCurveValues(ProcessBarcodeQueryResult result, PressureCurveFeature feature, string file)
        {
            if (feature == null)
                return;

            AddValue(result, "数据文件", "压力曲线文件", Path.GetFileName(file), "PressureData");
            AddValue(result, "压力曲线与跳变点", "曲线点数", feature.PointCount.ToString(CultureInfo.InvariantCulture), "PressureData");
            AddValue(result, "压力曲线与跳变点", "最大压力", FormatNumber(feature.MaxPressure), "PressureData");
            AddValue(result, "压力曲线与跳变点", "最小压力", FormatNumber(feature.MinPressure), "PressureData");
            if (!string.IsNullOrWhiteSpace(feature.JumpKind))
            {
                AddValue(result, "压力曲线与跳变点", "跳变类型", feature.JumpKind, "PressureData");
                if (feature.IsNgJump)
                {
                    AddValue(result, "压力曲线与跳变点", "跳变点", "NG 未识别跳变", "PressureData");
                }
                else if (feature.IsAbnormalJump)
                {
                    AddValue(result, "压力曲线与跳变点", "平台起点",
                        $"{FormatNumber(feature.JumpPeakPressure)} N @ {FormatNumber(feature.JumpPeakAxis)}",
                        "PressureData");
                    AddValue(result, "压力曲线与跳变点", "平台终点",
                        $"{FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}",
                        "PressureData");
                    AddValue(result, "压力曲线与跳变点", "异常跳变",
                        $"{FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}，平台Δ={FormatNumber(feature.JumpDelta)}",
                        "PressureData");
                }
                else
                {
                    AddValue(result, "压力曲线与跳变点", "跳变前峰值",
                        $"{FormatNumber(feature.JumpPeakPressure)} N @ {FormatNumber(feature.JumpPeakAxis)}",
                        "PressureData");
                    AddValue(result, "压力曲线与跳变点", "跳变谷底",
                        $"{FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}",
                        "PressureData");
                    AddValue(result, "压力曲线与跳变点", "跳变点",
                        $"{FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}，Δ={FormatNumber(feature.JumpDelta)}",
                        "PressureData");
                }
            }
            AddValue(result, "组装压力", "曲线最大压力", FormatNumber(feature.MaxPressure), "PressureData");
        }

        private static RecommendationScopeSamples LoadOutputRecommendationSamples(
            ProcessDataSourceConfig config,
            IReadOnlyList<DateTime> queryDates,
            ProcessDataSourceScope scope,
            int? limit)
        {
            var result = new RecommendationScopeSamples();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var allItems = new List<ProcessRecommendationSample>();
            foreach (var file in EnumerateOutputDataFiles(config, queryDates, scope))
            {
                foreach (var record in ReadCsvRecords(file))
                {
                    var barcode = GetBarcodeValue(record);
                    if (string.IsNullOrWhiteSpace(barcode) || !seen.Add(barcode))
                        continue;

                    var queryResult = new ProcessBarcodeQueryResult
                    {
                        ProcessCode = config?.ProcessCode ?? string.Empty,
                        Barcode = barcode,
                        VariantCode = scope.Code,
                        VariantName = scope.Name,
                        OutputDataFile = file
                    };
                    ApplyScope(queryResult, scope);
                    AddOutputDataValues(queryResult, record);

                    var time = GetFirstValue(record, "Time", "时间", "出站时间", "DateTime", "日期");
                    allItems.Add(new ProcessRecommendationSample
                    {
                        Barcode = barcode,
                        VariantCode = scope.Code,
                        VariantName = scope.Name,
                        DisplayTime = time,
                        DateText = ExtractDateText(file, time),
                        SourcePath = file,
                        Values = queryResult.Values.ToList()
                    });
                }
            }

            result.TotalCount = seen.Count;
            var ordered = allItems
                .OrderByDescending(x => x.DateText, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(x => x.DisplayTime, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Barcode, StringComparer.OrdinalIgnoreCase);
            result.Items.AddRange(limit.HasValue
                ? ordered.Take(Math.Max(1, limit.Value))
                : ordered);
            return result;
        }

        private static void AddPressureCurveRecommendationValues(
            ProcessDataSourceConfig config,
            IReadOnlyList<DateTime> queryDates,
            ProcessDataSourceScope scope,
            RecommendationScopeSamples samples)
        {
            if (samples == null || samples.Items.Count == 0)
                return;

            var candidateFilesByBarcode = BuildPressureCurveCandidateFileIndex(config, queryDates, scope, samples.Items);
            foreach (var sample in samples.Items)
            {
                if (!candidateFilesByBarcode.TryGetValue(sample.Barcode, out var files) || files.Count == 0)
                    continue;

                var candidates = files
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(CreatePressureCurveCandidate)
                    .Where(x => x != null)
                    .ToList();
                var candidate = SelectPressureCurveCandidate(candidates);
                if (candidate == null)
                    continue;

                var queryResult = new ProcessBarcodeQueryResult
                {
                    ProcessCode = config?.ProcessCode ?? string.Empty,
                    Barcode = sample.Barcode,
                    VariantCode = scope.Code,
                    VariantName = scope.Name,
                    PressureCurveDataFile = candidate.FilePath,
                    PressureCurve = candidate.Feature
                };
                ApplyScope(queryResult, scope);
                AddPressureCurveValues(queryResult, candidate.Feature, candidate.FilePath);
                sample.Values.AddRange(queryResult.Values);
            }
        }

        private static Dictionary<string, List<string>> BuildPressureCurveCandidateFileIndex(
            ProcessDataSourceConfig config,
            IReadOnlyList<DateTime> queryDates,
            ProcessDataSourceScope scope,
            IReadOnlyList<ProcessRecommendationSample> samples)
        {
            var result = samples
                .Where(x => !string.IsNullOrWhiteSpace(x.Barcode))
                .GroupBy(x => x.Barcode, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(x => x.Key, _ => new List<string>(), StringComparer.OrdinalIgnoreCase);
            if (result.Count == 0)
                return result;

            var barcodes = result.Keys.ToList();
            foreach (var root in EnumeratePressureCurveDataRoots(config, queryDates, scope))
            {
                foreach (var barcode in barcodes)
                {
                    var directBarcodeDir = Path.Combine(root, barcode);
                    foreach (var file in EnumerateFilesSafe(directBarcodeDir, "*.csv"))
                        result[barcode].Add(file);
                }

                foreach (var file in EnumerateFilesSafe(root, "*.csv"))
                {
                    var fileName = Path.GetFileName(file) ?? string.Empty;
                    foreach (var barcode in barcodes)
                    {
                        if (fileName.IndexOf(barcode, StringComparison.OrdinalIgnoreCase) >= 0)
                            result[barcode].Add(file);
                    }
                }
            }

            return result;
        }

        private static PressureCurveCandidate CreatePressureCurveCandidate(string file)
        {
            if (string.IsNullOrWhiteSpace(file))
                return null;

            var cacheKey = BuildPressureCurveCacheKey(file);
            if (!string.IsNullOrWhiteSpace(cacheKey))
            {
                lock (PressureCurveCacheLock)
                {
                    if (PressureCurveCache.TryGetValue(cacheKey, out var cached))
                        return cached;
                }
            }

            var feature = TryReadPressureCurve(file);
            if (feature == null)
                return null;

            var candidate = new PressureCurveCandidate
            {
                FilePath = file,
                TimeKey = ExtractPressureCurveTimeKey(file),
                Feature = feature
            };
            if (!string.IsNullOrWhiteSpace(cacheKey))
            {
                lock (PressureCurveCacheLock)
                {
                    if (PressureCurveCache.Count >= MaxPressureCurveCacheItems)
                        PressureCurveCache.Clear();

                    PressureCurveCache[cacheKey] = candidate;
                }
            }

            return candidate;
        }

        private static string BuildPressureCurveCacheKey(string file)
        {
            try
            {
                var info = new FileInfo(file);
                if (!info.Exists)
                    return string.Empty;

                return info.FullName
                    + "|"
                    + info.Length.ToString(CultureInfo.InvariantCulture)
                    + "|"
                    + info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static PressureCurveCandidate SelectPressureCurveCandidate(IReadOnlyList<PressureCurveCandidate> candidates)
        {
            if (candidates == null || candidates.Count == 0)
                return null;

            return candidates
                .OrderByDescending(x => x.Feature.HasJump)
                .ThenByDescending(x => IsMajorJump(x.Feature))
                .ThenByDescending(x => IsMajorJump(x.Feature) ? Math.Abs(x.Feature.JumpDelta) : 0)
                .ThenByDescending(x => x.Feature.MaxPressure)
                .ThenBy(x => x.TimeKey, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => Path.GetFileName(x.FilePath), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        private static bool IsMajorJump(PressureCurveFeature feature)
        {
            return feature != null
                && feature.HasJump
                && Math.Abs(feature.JumpDelta) >= MajorJumpDrop;
        }

        private static string ExtractPressureCurveTimeKey(string path)
        {
            var name = Path.GetFileNameWithoutExtension(path) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            var fullTimestamp = Regex.Match(name, @"(?<!\d)(\d{14})(?!\d)");
            if (fullTimestamp.Success)
                return fullTimestamp.Groups[1].Value.Substring(8, 6);

            var shortTimestamp = Regex.Match(name, @"(?<!\d)(\d{2})-(\d{2})-(\d{2})(?!\d)");
            if (shortTimestamp.Success)
                return shortTimestamp.Groups[1].Value + shortTimestamp.Groups[2].Value + shortTimestamp.Groups[3].Value;

            return string.Empty;
        }

        private static bool LoadVisualRecord(ProcessDataSourceConfig config, ProcessBarcodeQueryResult result, IReadOnlyList<DateTime> queryDates, ProcessDataSourceScope scope)
        {
            if (config == null || result == null || scope == null || !IsVisualRecordKey(result.Barcode))
                return false;

            var record = EnumerateVisualRecords(config, queryDates, scope)
                .FirstOrDefault(x => string.Equals(x.QueryKey, result.Barcode, StringComparison.OrdinalIgnoreCase));
            if (record == null)
                return false;

            ApplyScope(result, scope);
            result.Barcode = record.DisplayName;
            result.OutputDataFile = record.SourcePath;
            result.Artifacts.Add(new ProcessDataArtifact
            {
                Kind = "视觉数据",
                Name = Path.GetFileName(record.SourcePath),
                Path = record.SourcePath
            });

            foreach (var value in record.Values)
                AddValue(result, value.Category, value.Name, value.Value, value.Source);

            var imageCount = 0;
            foreach (var image in EnumerateRelatedVisualImages(record).Take(8))
            {
                if (result.Artifacts.Any(x => string.Equals(x.Path, image, StringComparison.OrdinalIgnoreCase)))
                    continue;

                imageCount++;
                result.Artifacts.Add(new ProcessDataArtifact
                {
                    Kind = "视觉图片",
                    Name = Path.GetFileName(image),
                    Path = image
                });
            }

            if (imageCount > 0)
                AddValue(result, "数据文件", "视觉图片", imageCount + " 张", "视觉数据");

            return true;
        }

        private static IEnumerable<VisualProcessRecord> ReadVisualWorkbookRecords(string file)
        {
            var extension = Path.GetExtension(file) ?? string.Empty;
            if (string.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase))
                return ReadOpenXmlVisualRecords(file);

            if (string.Equals(extension, ".xls", StringComparison.OrdinalIgnoreCase))
                return ReadLegacyXlsVisualRecords(file);

            return Enumerable.Empty<VisualProcessRecord>();
        }

        private static IEnumerable<VisualProcessRecord> ReadOpenXmlVisualRecords(string file)
        {
            var records = new List<VisualProcessRecord>();
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var workbook = new XLWorkbook(stream))
                {
                    foreach (var sheet in workbook.Worksheets)
                    {
                        var used = sheet.RangeUsed();
                        if (used == null)
                            continue;

                        var firstRow = used.RangeAddress.FirstAddress.RowNumber;
                        var lastRow = used.RangeAddress.LastAddress.RowNumber;
                        var firstColumn = used.RangeAddress.FirstAddress.ColumnNumber;
                        var lastColumn = used.RangeAddress.LastAddress.ColumnNumber;
                        if (lastRow < firstRow || lastColumn < firstColumn)
                            continue;

                        var firstRowValues = ReadWorksheetRow(sheet, firstRow, firstColumn, lastColumn);
                        if (LooksLikeHeaderlessVisualRow(firstRowValues))
                        {
                            for (var row = firstRow; row <= lastRow; row++)
                            {
                                var values = ReadWorksheetRow(sheet, row, firstColumn, lastColumn);
                                var record = CreateHeaderlessVisualRecord(file, sheet.Name, row, values);
                                if (record != null)
                                    records.Add(record);
                            }
                        }
                        else if (LooksLikeRigiditySheet(firstRowValues))
                        {
                            var rows = new List<IReadOnlyList<string>>();
                            for (var row = firstRow + 1; row <= lastRow; row++)
                                rows.Add(ReadWorksheetRow(sheet, row, firstColumn, lastColumn));

                            var record = CreateRigiditySummaryRecord(file, sheet.Name, firstRowValues, rows);
                            if (record != null)
                                records.Add(record);
                        }
                        else
                        {
                            var headers = BuildHeaders(firstRowValues);
                            for (var row = firstRow + 1; row <= lastRow; row++)
                            {
                                var values = ReadWorksheetRow(sheet, row, firstColumn, lastColumn);
                                var record = CreateHeaderedVisualRecord(file, sheet.Name, row, headers, values);
                                if (record != null)
                                    records.Add(record);
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return records;
        }

        private static IEnumerable<VisualProcessRecord> ReadLegacyXlsVisualRecords(string file)
        {
            var records = new List<VisualProcessRecord>();
            var lastError = string.Empty;
            foreach (var connectionString in BuildLegacyExcelConnectionStrings(file))
            {
                try
                {
                    using (var connection = new OleDbConnection(connectionString))
                    {
                        connection.Open();
                        var sheets = connection.GetOleDbSchemaTable(OleDbSchemaGuid.Tables, null);
                        if (sheets == null)
                            continue;

                        foreach (DataRow sheetRow in sheets.Rows)
                        {
                            var sheetName = Convert.ToString(sheetRow["TABLE_NAME"], CultureInfo.InvariantCulture);
                            if (string.IsNullOrWhiteSpace(sheetName) || sheetName.IndexOf("$", StringComparison.Ordinal) < 0)
                                continue;

                            var displaySheetName = sheetName.Trim('\'').TrimEnd('$');
                            var safeSheetName = sheetName.Replace("]", "]]");
                            using (var adapter = new OleDbDataAdapter("SELECT * FROM [" + safeSheetName + "]", connection))
                            {
                                var table = new DataTable();
                                adapter.Fill(table);
                                AddLegacyTableRecords(file, displaySheetName, table, records);
                            }
                        }
                    }

                    if (records.Count > 0)
                        return records;

                    lastError = "未读取到有效工作表数据";
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                    records.Clear();
                }
            }

            return CreateLegacyXlsFallbackRecords(file, lastError);
        }

        private static IEnumerable<VisualProcessRecord> CreateLegacyXlsFallbackRecords(string file, string error)
        {
            var station = InferStationName(file, string.Empty);
            var displayName = string.IsNullOrWhiteSpace(station)
                ? Path.GetFileNameWithoutExtension(file)
                : station + " " + Path.GetFileNameWithoutExtension(file);
            var record = CreateVisualRecord(file, "LegacyXls", -1, displayName, null, station);
            AddRecordValue(record, "数据文件", "视觉数据文件", Path.GetFileName(file), "视觉数据");
            AddRecordValue(record, "视觉复检", "读取状态", "旧版 .xls 未能直接解析，需本机安装 Excel OleDb 驱动，或将文件另存为 .xlsx。", "视觉数据");
            AddRecordValue(record, "视觉复检", "错误信息", error, "视觉数据");
            return new[] { record };
        }

        private static void AddLegacyTableRecords(string file, string sheetName, DataTable table, List<VisualProcessRecord> records)
        {
            if (table == null || records == null || table.Rows.Count == 0)
                return;

            var rowValues = table.Rows
                .Cast<DataRow>()
                .Select(row => table.Columns.Cast<DataColumn>()
                    .Select(column => Convert.ToString(row[column], CultureInfo.InvariantCulture) ?? string.Empty)
                    .ToList())
                .ToList();
            if (rowValues.Count == 0)
                return;

            var firstRow = rowValues[0];
            if (LooksLikeHeaderlessVisualRow(firstRow))
            {
                for (var i = 0; i < rowValues.Count; i++)
                {
                    var record = CreateHeaderlessVisualRecord(file, sheetName, i + 1, rowValues[i]);
                    if (record != null)
                        records.Add(record);
                }
            }
            else
            {
                var headers = BuildHeaders(firstRow);
                for (var i = 1; i < rowValues.Count; i++)
                {
                    var record = CreateHeaderedVisualRecord(file, sheetName, i + 1, headers, rowValues[i]);
                    if (record != null)
                        records.Add(record);
                }
            }
        }

        private static IEnumerable<string> BuildLegacyExcelConnectionStrings(string file)
        {
            var escaped = (file ?? string.Empty).Replace("'", "''");
            yield return "Provider=Microsoft.ACE.OLEDB.12.0;Data Source='" + escaped + "';Extended Properties='Excel 8.0;HDR=NO;IMEX=1;'";
            yield return "Provider=Microsoft.Jet.OLEDB.4.0;Data Source='" + escaped + "';Extended Properties='Excel 8.0;HDR=NO;IMEX=1;'";
        }

        private static IReadOnlyList<DateTime> NormalizeQueryDates(IEnumerable<DateTime> queryDates)
        {
            return (queryDates ?? Enumerable.Empty<DateTime>())
                .Select(x => x.Date)
                .Distinct()
                .OrderByDescending(x => x)
                .ToList();
        }

        private static IEnumerable<ProcessDataSourceScope> ResolveQueryScopes(ProcessDataSourceConfig config, string variantCode)
        {
            var scopes = EnumerateSnDataScopes(config).ToList();
            var code = NormalizeVariantCode(variantCode);
            if (string.IsNullOrWhiteSpace(code))
                return scopes;

            return scopes.Where(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
        }

        private static IEnumerable<ProcessDataSourceScope> EnumerateSnDataScopes(ProcessDataSourceConfig config)
        {
            if (config == null)
                yield break;

            if (!string.IsNullOrWhiteSpace(config.LgDataRootPath))
            {
                yield return new ProcessDataSourceScope
                {
                    Code = "LG",
                    Name = "LG",
                    RootPath = config.LgDataRootPath.Trim()
                };
            }

            if (!string.IsNullOrWhiteSpace(config.SmDataRootPath))
            {
                yield return new ProcessDataSourceScope
                {
                    Code = "SM",
                    Name = "SM",
                    RootPath = config.SmDataRootPath.Trim()
                };
            }
        }

        private static string NormalizeVariantCode(string value)
        {
            var text = (value ?? string.Empty).Trim().ToUpperInvariant();
            if (text.IndexOf("LG", StringComparison.OrdinalIgnoreCase) >= 0)
                return "LG";

            if (text.IndexOf("SM", StringComparison.OrdinalIgnoreCase) >= 0)
                return "SM";

            return text;
        }

        private static void ApplyScope(ProcessBarcodeQueryResult result, ProcessDataSourceScope scope)
        {
            if (result == null || scope == null)
                return;

            result.VariantCode = scope.Code;
            result.VariantName = scope.Name;
            if (!string.IsNullOrWhiteSpace(scope.Name)
                && !result.Values.Any(x => string.Equals(x.Category, "数据文件", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(x.Name, "SN类型", StringComparison.OrdinalIgnoreCase)))
            {
                AddValue(result, "数据文件", "SN类型", scope.Name, "配置");
            }
        }

        private static IEnumerable<string> EnumerateOutputDataFiles(ProcessDataSourceConfig config, IReadOnlyList<DateTime> queryDates, ProcessDataSourceScope scope)
        {
            var yielded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in EnumerateDateScopedPaths(config, queryDates, scope, config.OutputDataRelativePath))
            {
                foreach (var file in EnumerateCsvFiles(path, "出站数据信息"))
                {
                    if (yielded.Add(file))
                        yield return file;
                }
            }
        }

        private static IEnumerable<string> EnumeratePressureCurveDataRoots(ProcessDataSourceConfig config, IReadOnlyList<DateTime> queryDates, ProcessDataSourceScope scope)
        {
            return EnumerateDateScopedPaths(config, queryDates, scope, config.PressureCurveDataRelativePath)
                .Where(PathExists)
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static IEnumerable<VisualProcessRecord> EnumerateVisualRecords(ProcessDataSourceConfig config, IReadOnlyList<DateTime> queryDates, ProcessDataSourceScope scope)
        {
            var yielded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in EnumerateVisualWorkbookFiles(config, queryDates, scope))
            {
                foreach (var record in ReadVisualWorkbookRecords(file))
                {
                    if (record == null || string.IsNullOrWhiteSpace(record.QueryKey) || !yielded.Add(record.QueryKey))
                        continue;

                    yield return record;
                }
            }
        }

        private static IEnumerable<string> EnumerateVisualWorkbookFiles(ProcessDataSourceConfig config, IReadOnlyList<DateTime> queryDates, ProcessDataSourceScope scope)
        {
            if (config == null || scope == null)
                yield break;

            var roots = new List<string>();
            roots.AddRange(EnumerateDateScopedPaths(config, queryDates, scope, config.OutputDataRelativePath));

            if (LooksLikeVisualDataDirectory(scope.RootPath))
                roots.Add(scope.RootPath);

            var yielded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in roots.Where(PathExists))
            {
                foreach (var file in EnumerateVisualWorkbookFiles(root))
                {
                    if (yielded.Add(file))
                        yield return file;
                }
            }
        }

        private static IEnumerable<string> EnumerateVisualWorkbookFiles(string root)
        {
            if (string.IsNullOrWhiteSpace(root))
                yield break;

            if (File.Exists(root))
            {
                if (IsVisualWorkbookFile(root))
                    yield return root;
                yield break;
            }

            if (!Directory.Exists(root))
                yield break;

            foreach (var file in EnumerateVisualWorkbookFilesInDirectory(root))
                yield return file;

            IEnumerable<string> directories;
            try
            {
                directories = Directory.EnumerateDirectories(root, "*", System.IO.SearchOption.TopDirectoryOnly);
            }
            catch
            {
                yield break;
            }

            foreach (var directory in directories)
            {
                foreach (var file in EnumerateVisualWorkbookFilesInDirectory(directory))
                    yield return file;
            }
        }

        private static IEnumerable<string> EnumerateVisualWorkbookFilesInDirectory(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                yield break;

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(directory, "*.*", System.IO.SearchOption.TopDirectoryOnly);
            }
            catch
            {
                yield break;
            }

            foreach (var file in files)
            {
                if (IsVisualWorkbookFile(file))
                    yield return file;
            }
        }

        private static bool LooksLikeVisualDataDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                return false;

            return EnumerateVisualWorkbookFiles(path).Any();
        }

        private static bool IsVisualWorkbookFile(string path)
        {
            var fileName = Path.GetFileName(path) ?? string.Empty;
            if (fileName.StartsWith("~$", StringComparison.Ordinal))
                return false;

            var extension = Path.GetExtension(path) ?? string.Empty;
            return VisualWorkbookExtensions.Any(x => string.Equals(x, extension, StringComparison.OrdinalIgnoreCase));
        }

        private static IEnumerable<string> EnumerateDateScopedPaths(ProcessDataSourceConfig config, IReadOnlyList<DateTime> queryDates, ProcessDataSourceScope scope, string relativePath)
        {
            if (config == null
                || scope == null
                || string.IsNullOrWhiteSpace(scope.RootPath)
                || string.IsNullOrWhiteSpace(relativePath)
                || queryDates == null
                || queryDates.Count == 0)
            {
                yield break;
            }

            foreach (var date in queryDates)
            {
                var dateDirectory = FormatDateDirectory(config.DateDirectoryPattern, date);
                yield return CombinePath(scope.RootPath, dateDirectory, relativePath);
            }
        }

        private static string FormatDateDirectory(string pattern, DateTime date)
        {
            var text = string.IsNullOrWhiteSpace(pattern) ? "yyyy-MM-dd" : pattern.Trim();
            var tokenStart = text.IndexOf("{date:", StringComparison.OrdinalIgnoreCase);
            if (tokenStart >= 0)
            {
                var tokenEnd = text.IndexOf("}", tokenStart, StringComparison.Ordinal);
                if (tokenEnd > tokenStart)
                {
                    var format = text.Substring(tokenStart + 6, tokenEnd - tokenStart - 6);
                    return text.Substring(0, tokenStart)
                        + date.ToString(string.IsNullOrWhiteSpace(format) ? "yyyy-MM-dd" : format, CultureInfo.InvariantCulture)
                        + text.Substring(tokenEnd + 1);
                }
            }

            if (text.IndexOf("{date}", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var value = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return text.Replace("{date}", value).Replace("{Date}", value).Replace("{DATE}", value);
            }

            return date.ToString(text, CultureInfo.InvariantCulture);
        }

        private static bool PathExists(string path)
        {
            return File.Exists(path) || Directory.Exists(path);
        }

        private static string CombinePath(params string[] parts)
        {
            var result = string.Empty;
            foreach (var part in parts ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(part))
                    continue;

                var normalized = part.Trim().Trim('\\', '/');
                result = string.IsNullOrWhiteSpace(result)
                    ? TrimTrailingSeparators(part.Trim())
                    : Path.Combine(result, normalized);
            }

            return result;
        }

        private static string TrimTrailingSeparators(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            var root = Path.GetPathRoot(path) ?? string.Empty;
            var result = path;
            while (result.Length > root.Length
                && (result.EndsWith("\\", StringComparison.Ordinal) || result.EndsWith("/", StringComparison.Ordinal)))
            {
                result = result.Substring(0, result.Length - 1);
            }

            return result;
        }

        private static void AddKnownFields(ProcessBarcodeQueryResult result, Dictionary<string, string> record, string category, IEnumerable<string> names, string source)
        {
            foreach (var name in names)
            {
                if (!TryGetValue(record, name, out var value))
                    continue;

                AddValue(result, category, name, value, source);
            }
        }

        private static void AddContainsFields(ProcessBarcodeQueryResult result, Dictionary<string, string> record, string category, string keyword, string source)
        {
            foreach (var pair in record)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || !pair.Key.Contains(keyword))
                    continue;

                AddValue(result, category, pair.Key, pair.Value, source);
            }
        }

        private static void AddValue(ProcessBarcodeQueryResult result, string category, string name, string value, string source)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            result.Values.Add(new ProcessDataValue
            {
                Category = category,
                Name = name,
                Value = value,
                Source = source
            });
        }

        private static IEnumerable<string> EnumerateCsvFiles(string configuredPath, string preferredNameContains)
        {
            if (string.IsNullOrWhiteSpace(configuredPath))
                yield break;

            if (File.Exists(configuredPath))
            {
                yield return configuredPath;
                yield break;
            }

            if (!Directory.Exists(configuredPath))
                yield break;

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(
                    configuredPath,
                    "*.csv",
                    System.IO.SearchOption.TopDirectoryOnly);
            }
            catch
            {
                yield break;
            }

            foreach (var file in files)
            {
                var name = Path.GetFileNameWithoutExtension(file) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(preferredNameContains)
                    || name.IndexOf(preferredNameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    yield return file;
                }
            }
        }

        private static IEnumerable<string> FindBarcodeFiles(string root, string barcode, IEnumerable<string> patterns)
        {
            foreach (var pattern in patterns ?? Enumerable.Empty<string>())
            {
                foreach (var file in FindBarcodeFiles(root, barcode, pattern))
                    yield return file;
            }
        }

        private static IEnumerable<string> FindBarcodeFiles(string root, string barcode, string pattern)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(barcode))
                yield break;

            if (File.Exists(root))
            {
                var fileName = Path.GetFileName(root) ?? string.Empty;
                if (fileName.IndexOf(barcode, StringComparison.OrdinalIgnoreCase) >= 0)
                    yield return root;
                yield break;
            }

            if (!Directory.Exists(root))
                yield break;

            var yielded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directBarcodeDir = Path.Combine(root, barcode);
            foreach (var file in EnumerateFilesSafe(directBarcodeDir, pattern))
            {
                if (yielded.Add(file))
                    yield return file;
            }

            foreach (var file in EnumerateFilesSafe(root, pattern))
            {
                var fileName = Path.GetFileName(file) ?? string.Empty;
                if (fileName.IndexOf(barcode, StringComparison.OrdinalIgnoreCase) >= 0 && yielded.Add(file))
                    yield return file;
            }
        }

        private static IEnumerable<string> EnumerateRelatedVisualImages(VisualProcessRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.SourcePath))
                yield break;

            var directories = new List<string>();
            var sourceDirectory = Path.GetDirectoryName(record.SourcePath);
            AddDirectory(directories, sourceDirectory);

            var parent = string.IsNullOrWhiteSpace(sourceDirectory)
                ? null
                : Directory.GetParent(sourceDirectory)?.FullName;
            var station = record.StationName ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(parent))
            {
                AddDirectory(directories, parent);
                if (!string.IsNullOrWhiteSpace(station))
                    AddDirectory(directories, Path.Combine(parent, station));
            }

            if (!string.IsNullOrWhiteSpace(sourceDirectory) && !string.IsNullOrWhiteSpace(station))
                AddDirectory(directories, Path.Combine(sourceDirectory, station));

            var yielded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var directory in directories.Where(Directory.Exists))
            {
                foreach (var pattern in ImageFilePatterns)
                {
                    foreach (var image in EnumerateFilesSafe(directory, pattern))
                    {
                        if (yielded.Add(image))
                            yield return image;
                    }
                }
            }
        }

        private static void AddDirectory(ICollection<string> directories, string directory)
        {
            if (directories == null || string.IsNullOrWhiteSpace(directory))
                return;

            if (!directories.Any(x => string.Equals(x, directory, StringComparison.OrdinalIgnoreCase)))
                directories.Add(directory);
        }

        private static IEnumerable<string> EnumerateFilesSafe(string root, string pattern)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                yield break;

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, pattern, System.IO.SearchOption.TopDirectoryOnly);
            }
            catch
            {
                yield break;
            }

            foreach (var file in files)
                yield return file;
        }

        private static bool TryFindCsvRecord(string path, string barcode, out Dictionary<string, string> record)
        {
            record = null;
            foreach (var row in ReadCsvRecords(path))
            {
                if (IsBarcodeRecord(row, barcode))
                {
                    record = row;
                    return true;
                }
            }

            return false;
        }

        private static List<Dictionary<string, string>> ReadCsvRecords(string path)
        {
            var records = new List<Dictionary<string, string>>();
            try
            {
                using (var reader = CsvEncoding.OpenReader(path))
                using (var parser = new TextFieldParser(reader))
                {
                    parser.TextFieldType = FieldType.Delimited;
                    parser.SetDelimiters(",", ";", "\t");
                    parser.HasFieldsEnclosedInQuotes = true;

                    if (parser.EndOfData)
                        return records;

                    var headers = parser.ReadFields() ?? Array.Empty<string>();
                    headers = headers.Select(CleanHeader).ToArray();
                    while (!parser.EndOfData)
                    {
                        var fields = parser.ReadFields() ?? Array.Empty<string>();
                        records.Add(BuildRecord(headers, fields));
                    }
                }
            }
            catch
            {
            }

            return records;
        }

        private static Dictionary<string, string> BuildRecord(string[] headers, string[] fields)
        {
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var count = Math.Min(headers.Length, fields.Length);
            for (var i = 0; i < count; i++)
            {
                var header = CleanHeader(headers[i]);
                if (string.IsNullOrWhiteSpace(header))
                    continue;

                row[header] = (fields[i] ?? string.Empty).Trim();
            }

            return row;
        }

        private static IReadOnlyList<string> ReadWorksheetRow(IXLWorksheet sheet, int row, int firstColumn, int lastColumn)
        {
            var values = new List<string>();
            for (var column = firstColumn; column <= lastColumn; column++)
                values.Add(CleanHeader(sheet.Cell(row, column).GetString()));

            return values;
        }

        private static bool LooksLikeHeaderlessVisualRow(IReadOnlyList<string> values)
        {
            if (values == null || values.Count < 4)
                return false;

            return TryParseVisualDateTime(values.ElementAtOrDefault(0), out _);
        }

        private static bool LooksLikeRigiditySheet(IReadOnlyList<string> firstRowValues)
        {
            if (firstRowValues == null)
                return false;

            return firstRowValues.Any(x => string.Equals(CleanHeader(x), "Z轴精度", StringComparison.OrdinalIgnoreCase))
                && firstRowValues.Any(x => string.Equals(CleanHeader(x), "压力值", StringComparison.OrdinalIgnoreCase));
        }

        private static IReadOnlyList<string> BuildHeaders(IReadOnlyList<string> rawHeaders)
        {
            var headers = new List<string>();
            for (var i = 0; i < (rawHeaders?.Count ?? 0); i++)
            {
                var header = CleanHeader(rawHeaders[i]);
                headers.Add(string.IsNullOrWhiteSpace(header) ? "字段" + (i + 1).ToString(CultureInfo.InvariantCulture) : header);
            }

            return headers;
        }

        private static VisualProcessRecord CreateHeaderlessVisualRecord(string file, string sheetName, int rowNumber, IReadOnlyList<string> values)
        {
            if (values == null || values.All(string.IsNullOrWhiteSpace) || !TryParseVisualDateTime(values.ElementAtOrDefault(0), out var parsedTime))
                return null;

            var station = InferStationName(file, sheetName);
            var resultText = values.ElementAtOrDefault(Math.Min(values.Count - 1, HeaderlessVisualHeaders.Length - 1)) ?? string.Empty;
            var displayName = BuildVisualDisplayName(station, parsedTime, resultText);
            var record = CreateVisualRecord(file, sheetName, rowNumber, displayName, parsedTime, station);

            AddRecordValue(record, "数据文件", "视觉数据文件", Path.GetFileName(file), "视觉数据");
            AddRecordValue(record, "数据文件", "工作表", sheetName, "视觉数据");
            AddRecordValue(record, "视觉复检", "工位", station, "视觉数据");
            for (var i = 0; i < values.Count; i++)
            {
                var name = i < HeaderlessVisualHeaders.Length
                    ? HeaderlessVisualHeaders[i]
                    : "测量值" + (i + 1).ToString(CultureInfo.InvariantCulture);
                AddRecordValue(record, "视觉复检", name, values[i], "视觉数据");
            }

            return record;
        }

        private static VisualProcessRecord CreateRigiditySummaryRecord(string file, string sheetName, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
        {
            if (headers == null || rows == null)
                return null;

            var usableRows = rows
                .Where(row => row != null && row.Any(value => !string.IsNullOrWhiteSpace(value)))
                .ToList();
            if (usableRows.Count == 0)
                return null;

            var station = InferStationName(file, sheetName);
            var displayName = string.IsNullOrWhiteSpace(station)
                ? Path.GetFileNameWithoutExtension(file)
                : station + " " + Path.GetFileNameWithoutExtension(file);
            var record = CreateVisualRecord(file, sheetName, 0, displayName, null, station);

            AddRecordValue(record, "数据文件", "视觉数据文件", Path.GetFileName(file), "视觉数据");
            AddRecordValue(record, "数据文件", "工作表", sheetName, "视觉数据");
            AddRecordValue(record, "吸头刚性与精度", "工位", station, "视觉数据");
            AddRecordValue(record, "吸头刚性与精度", "样本数", usableRows.Count.ToString(CultureInfo.InvariantCulture), "视觉数据");

            for (var i = 0; i < headers.Count; i++)
            {
                var header = CleanHeader(headers[i]);
                if (string.IsNullOrWhiteSpace(header) || string.Equals(header, "数据", StringComparison.OrdinalIgnoreCase))
                    continue;

                var numbers = usableRows
                    .Select(row => row.ElementAtOrDefault(i))
                    .Where(text => TryParseDouble(text, out _))
                    .Select(text =>
                    {
                        TryParseDouble(text, out var value);
                        return value;
                    })
                    .ToList();
                if (numbers.Count == 0)
                    continue;

                AddRecordValue(record, "吸头刚性与精度", header + "平均值", FormatNumber(numbers.Average()), "视觉数据");
                AddRecordValue(record, "吸头刚性与精度", header + "最小值", FormatNumber(numbers.Min()), "视觉数据");
                AddRecordValue(record, "吸头刚性与精度", header + "最大值", FormatNumber(numbers.Max()), "视觉数据");
            }

            var firstIndex = usableRows.FirstOrDefault()?.ElementAtOrDefault(0);
            var lastIndex = usableRows.LastOrDefault()?.ElementAtOrDefault(0);
            if (!string.IsNullOrWhiteSpace(firstIndex) || !string.IsNullOrWhiteSpace(lastIndex))
                AddRecordValue(record, "吸头刚性与精度", "数据序号", (firstIndex ?? string.Empty) + "-" + (lastIndex ?? string.Empty), "视觉数据");

            return record;
        }

        private static VisualProcessRecord CreateHeaderedVisualRecord(string file, string sheetName, int rowNumber, IReadOnlyList<string> headers, IReadOnlyList<string> values)
        {
            if (headers == null || values == null || values.All(string.IsNullOrWhiteSpace))
                return null;

            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < Math.Min(headers.Count, values.Count); i++)
            {
                var name = CleanHeader(headers[i]);
                if (!string.IsNullOrWhiteSpace(name))
                    row[name] = CleanHeader(values[i]);
            }

            if (row.Values.All(string.IsNullOrWhiteSpace))
                return null;

            var timeText = GetFirstValue(row, "Time", "时间", "检测时间", "DateTime", "日期");
            TryParseVisualDateTime(timeText, out var parsedTime);
            var station = InferStationName(file, sheetName);
            var namePart = GetFirstValue(row, "SN", "HSN", "产品条码", "检测项目", "项目", "数据");
            if (string.IsNullOrWhiteSpace(namePart))
                namePart = Path.GetFileNameWithoutExtension(file) + " R" + rowNumber.ToString(CultureInfo.InvariantCulture);

            var resultText = GetFirstValue(row, "OKNG", "判定结果", "结果");
            var displayName = BuildVisualDisplayName(station, parsedTime == DateTime.MinValue ? (DateTime?)null : parsedTime, resultText);
            if (string.IsNullOrWhiteSpace(timeText))
                displayName = string.IsNullOrWhiteSpace(station) ? namePart : station + " " + namePart;

            var record = CreateVisualRecord(file, sheetName, rowNumber, displayName, parsedTime == DateTime.MinValue ? (DateTime?)null : parsedTime, station);
            AddRecordValue(record, "数据文件", "视觉数据文件", Path.GetFileName(file), "视觉数据");
            AddRecordValue(record, "数据文件", "工作表", sheetName, "视觉数据");
            AddRecordValue(record, "视觉复检", "工位", station, "视觉数据");

            foreach (var pair in row)
                AddRecordValue(record, "视觉复检", pair.Key, pair.Value, "视觉数据");

            return record;
        }

        private static VisualProcessRecord CreateVisualRecord(string file, string sheetName, int rowNumber, string displayName, DateTime? time, string station)
        {
            return new VisualProcessRecord
            {
                QueryKey = BuildVisualRecordKey(file, sheetName, rowNumber),
                DisplayName = displayName,
                DisplayTime = time.HasValue ? time.Value.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : string.Empty,
                DateText = time.HasValue ? time.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : ExtractVisualDateText(file),
                SourcePath = file,
                SheetName = sheetName ?? string.Empty,
                StationName = station ?? string.Empty
            };
        }

        private static string ExtractVisualDateText(string file)
        {
            var dateText = ExtractDateText(file, string.Empty);
            if (!string.IsNullOrWhiteSpace(dateText))
                return dateText;

            try
            {
                if (File.Exists(file))
                    return File.GetLastWriteTime(file).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            catch
            {
            }

            return string.Empty;
        }

        private static void AddRecordValue(VisualProcessRecord record, string category, string name, string value, string source)
        {
            if (record == null || string.IsNullOrWhiteSpace(value))
                return;

            record.Values.Add(new ProcessDataValue
            {
                Category = category,
                Name = name,
                Value = value,
                Source = source
            });
        }

        private static string BuildVisualDisplayName(string station, DateTime? time, string resultText)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(station))
                parts.Add(station);
            if (time.HasValue)
                parts.Add(time.Value.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            if (!string.IsNullOrWhiteSpace(resultText))
                parts.Add(resultText);

            return parts.Count == 0 ? "视觉检测记录" : string.Join(" ", parts);
        }

        private static string BuildVisualRecordKey(string file, string sheetName, int rowNumber)
        {
            return VisualRecordKeyPrefix
                + (file ?? string.Empty)
                + "|"
                + (sheetName ?? string.Empty)
                + "|"
                + rowNumber.ToString(CultureInfo.InvariantCulture);
        }

        private static bool IsVisualRecordKey(string value)
        {
            return !string.IsNullOrWhiteSpace(value)
                && value.StartsWith(VisualRecordKeyPrefix, StringComparison.OrdinalIgnoreCase);
        }

        private static string InferStationName(string file, string sheetName)
        {
            var text = ((Path.GetFileNameWithoutExtension(file) ?? string.Empty) + " " + (Path.GetDirectoryName(file) ?? string.Empty) + " " + (sheetName ?? string.Empty)).ToUpperInvariant();
            if (text.IndexOf("LG", StringComparison.OrdinalIgnoreCase) >= 0)
                return "LG";
            if (text.IndexOf("SM", StringComparison.OrdinalIgnoreCase) >= 0)
                return "SM";

            return sheetName ?? string.Empty;
        }

        private static bool TryParseVisualDateTime(string text, out DateTime value)
        {
            var normalized = (text ?? string.Empty).Trim();
            var formats = new[]
            {
                "yyyy/MM/dd HH:mm:ss:fff",
                "yyyy/M/d H:mm:ss:fff",
                "yyyy-MM-dd HH:mm:ss.fff",
                "yyyy-M-d H:mm:ss.fff",
                "yyyy/MM/dd HH:mm:ss",
                "yyyy/M/d H:mm:ss",
                "yyyy-MM-dd HH:mm:ss",
                "yyyy-M-d H:mm:ss"
            };

            return DateTime.TryParseExact(normalized,
                    formats,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out value)
                || DateTime.TryParse(normalized, CultureInfo.CurrentCulture, DateTimeStyles.None, out value);
        }

        private static bool IsBarcodeRecord(Dictionary<string, string> row, string barcode)
        {
            foreach (var name in new[] { "HSN", "SN", "HSG_SN", "HSG SN", "HSG条码", "产品条码" })
            {
                if (TryGetValue(row, name, out var value)
                    && string.Equals(value?.Trim(), barcode?.Trim(), StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return row.Values.Any(x => string.Equals(x?.Trim(), barcode?.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static string GetBarcodeValue(Dictionary<string, string> row)
        {
            return GetFirstValue(row, "HSN", "SN", "HSG_SN", "HSG SN", "HSG条码", "产品条码");
        }

        private static string GetFirstValue(Dictionary<string, string> row, params string[] names)
        {
            foreach (var name in names ?? Array.Empty<string>())
            {
                if (TryGetValue(row, name, out var value))
                    return value;
            }

            return string.Empty;
        }

        private static string ExtractDateText(string path, string time)
        {
            if (!string.IsNullOrWhiteSpace(time)
                && DateTime.TryParse(time, CultureInfo.CurrentCulture, DateTimeStyles.None, out var parsed))
                return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            foreach (var part in (path ?? string.Empty).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (DateTime.TryParseExact(part.Trim(),
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var date))
                {
                    return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
            }

            return string.Empty;
        }

        private static bool TryGetValue(Dictionary<string, string> row, string name, out string value)
        {
            value = null;
            if (row == null || string.IsNullOrWhiteSpace(name))
                return false;

            if (row.TryGetValue(name, out value))
                return !string.IsNullOrWhiteSpace(value);

            var pair = row.FirstOrDefault(x => string.Equals(CleanHeader(x.Key), CleanHeader(name), StringComparison.OrdinalIgnoreCase));
            value = pair.Value;
            return !string.IsNullOrWhiteSpace(value);
        }

        private static PressureCurveFeature TryReadPressureCurve(string path)
        {
            try
            {
                var points = new List<PressureCurvePoint>();
                using (var reader = CsvEncoding.OpenReader(path))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var parts = SplitSimpleDelimitedLine(line);
                        if (parts.Length < 2)
                            continue;

                        if (TryParseDouble(parts[0], out var axis) && TryParseDouble(parts[1], out var pressure))
                        {
                            points.Add(new PressureCurvePoint { Axis = axis, Pressure = pressure });
                        }
                    }
                }

                if (points.Count == 0)
                    return null;

                var feature = new PressureCurveFeature
                {
                    FilePath = path,
                    PointCount = points.Count,
                    MinPressure = points.Min(x => x.Pressure),
                    MaxPressure = points.Max(x => x.Pressure),
                    Points = points
                };

                DetectJump(feature);
                return feature;
            }
            catch
            {
                return null;
            }
        }

        private static void DetectJump(PressureCurveFeature feature)
        {
            if (feature == null)
                return;

            if (feature.Points == null || feature.Points.Count < 2)
            {
                ApplyJumpStatus(feature, NgJumpKind);
                return;
            }

            var maxIndex = FindMaxPressureIndex(feature.Points);
            if (TryDetectPrePeakDrop(feature.Points, maxIndex, out var peakPoint, out var valleyPoint, out var dropDelta))
            {
                ApplyJump(feature, NormalJumpKind, peakPoint, valleyPoint, dropDelta);
                return;
            }

            if (TryDetectAbnormalPlateau(feature.Points, maxIndex, out peakPoint, out valleyPoint, out dropDelta))
            {
                ApplyJump(feature, AbnormalJumpKind, peakPoint, valleyPoint, dropDelta);
                return;
            }

            ApplyJumpStatus(feature, NgJumpKind);
        }

        private static void ApplyJump(
            PressureCurveFeature feature,
            string jumpKind,
            PressureCurvePoint peakPoint,
            PressureCurvePoint valleyPoint,
            double jumpDelta)
        {
            feature.HasJump = true;
            feature.JumpKind = jumpKind;
            feature.JumpPeakAxis = peakPoint.Axis;
            feature.JumpPeakPressure = peakPoint.Pressure;
            feature.JumpAxis = valleyPoint.Axis;
            feature.JumpPressure = valleyPoint.Pressure;
            feature.JumpDelta = jumpDelta;
        }

        private static void ApplyJumpStatus(PressureCurveFeature feature, string jumpKind)
        {
            if (feature == null)
                return;

            feature.HasJump = false;
            feature.JumpKind = jumpKind ?? string.Empty;
            feature.JumpPeakAxis = 0;
            feature.JumpPeakPressure = 0;
            feature.JumpAxis = 0;
            feature.JumpPressure = 0;
            feature.JumpDelta = 0;
        }

        private static int FindMaxPressureIndex(IReadOnlyList<PressureCurvePoint> points)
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
            IReadOnlyList<PressureCurvePoint> points,
            int maxIndex,
            out PressureCurvePoint peakPoint,
            out PressureCurvePoint valleyPoint,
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
                if (points[valleyIndex].Pressure < MinimumJumpPressure)
                {
                    i = valleyIndex;
                    continue;
                }

                if (drop < MinimumJumpDrop)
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
            IReadOnlyList<PressureCurvePoint> points,
            int maxIndex,
            out PressureCurvePoint plateauStart,
            out PressureCurvePoint plateauEnd,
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

        private static List<PressureSlopeSegment> BuildSlopeSegments(IReadOnlyList<PressureCurvePoint> points, int maxIndex)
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
            if (values.Count % 2 == 1)
                return values[middle];

            return (values[middle - 1] + values[middle]) / 2.0;
        }

        private static bool TryParseDouble(string text, out double value)
        {
            return double.TryParse((text ?? string.Empty).Trim().TrimStart('\uFEFF'),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out value);
        }

        private static string[] SplitSimpleDelimitedLine(string line)
        {
            var text = line ?? string.Empty;
            if (text.IndexOf(',') >= 0)
                return text.Split(',');

            if (text.IndexOf(';') >= 0)
                return text.Split(';');

            return text.Split('\t');
        }

        private static string CleanHeader(string text)
        {
            return (text ?? string.Empty).Trim().TrimStart('\uFEFF').Trim();
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private sealed class ProcessDataSourceScope
        {
            public string Code { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string RootPath { get; set; } = string.Empty;
        }

        private sealed class RecommendationScopeSamples
        {
            public int TotalCount { get; set; }
            public List<ProcessRecommendationSample> Items { get; } = new List<ProcessRecommendationSample>();
        }

        private sealed class PressureCurveCandidate
        {
            public string FilePath { get; set; } = string.Empty;
            public string TimeKey { get; set; } = string.Empty;
            public PressureCurveFeature Feature { get; set; }
        }

        private sealed class PressureSlopeSegment
        {
            public PressureCurvePoint Start { get; set; }
            public PressureCurvePoint End { get; set; }
            public double Slope { get; set; }
        }

        private sealed class PlateauCandidate
        {
            public PressureCurvePoint Start { get; set; }
            public PressureCurvePoint End { get; set; }
            public double SlopeRatio { get; set; }
            public double AxisSpan { get; set; }
            public double RecoverySlope { get; set; }
        }
    }

    public sealed class ProcessBarcodeQueryResult
    {
        public string ProcessCode { get; set; } = string.Empty;
        public string Barcode { get; set; } = string.Empty;
        public string VariantCode { get; set; } = string.Empty;
        public string VariantName { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string StatusText { get; set; } = string.Empty;
        public string OutputDataFile { get; set; } = string.Empty;
        public string PressureCurveDataFile { get; set; } = string.Empty;
        public PressureCurveFeature PressureCurve { get; set; }
        public List<ProcessDataValue> Values { get; } = new List<ProcessDataValue>();
        public List<ProcessDataArtifact> Artifacts { get; } = new List<ProcessDataArtifact>();
    }

    public sealed class ProcessBarcodeListItem
    {
        public string Barcode { get; set; } = string.Empty;
        public string QueryKey { get; set; } = string.Empty;
        public string VariantCode { get; set; } = string.Empty;
        public string VariantName { get; set; } = string.Empty;
        public string DisplayTime { get; set; } = string.Empty;
        public string DateText { get; set; } = string.Empty;
        public string SourceName { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
    }

    public sealed class ProcessRecommendationSampleBatch
    {
        public List<ProcessRecommendationSample> Samples { get; } = new List<ProcessRecommendationSample>();
        public List<string> VariantSampleSummaries { get; } = new List<string>();
    }

    public sealed class ProcessRecommendationSample
    {
        public string Barcode { get; set; } = string.Empty;
        public string VariantCode { get; set; } = string.Empty;
        public string VariantName { get; set; } = string.Empty;
        public string DisplayTime { get; set; } = string.Empty;
        public string DateText { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public List<ProcessDataValue> Values { get; set; } = new List<ProcessDataValue>();
    }

    public sealed class ProcessDataValue
    {
        public string Category { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
    }

    public sealed class ProcessDataArtifact
    {
        public string Kind { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;

        public bool IsImage
        {
            get
            {
                if ((Kind ?? string.Empty).IndexOf("图片", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;

                var extension = System.IO.Path.GetExtension(Path) ?? string.Empty;
                return string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(extension, ".bmp", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(extension, ".gif", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(extension, ".webp", StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    public sealed class PressureCurveFeature
    {
        public string FilePath { get; set; } = string.Empty;
        public int PointCount { get; set; }
        public double MinPressure { get; set; }
        public double MaxPressure { get; set; }
        public bool HasJump { get; set; }
        public string JumpKind { get; set; } = string.Empty;
        public bool IsAbnormalJump => string.Equals(JumpKind, "异常跳变", StringComparison.Ordinal);
        public bool IsNgJump => string.Equals(JumpKind, "NG", StringComparison.Ordinal);
        public double JumpPeakAxis { get; set; }
        public double JumpPeakPressure { get; set; }
        public double JumpAxis { get; set; }
        public double JumpPressure { get; set; }
        public double JumpDelta { get; set; }
        public List<PressureCurvePoint> Points { get; set; } = new List<PressureCurvePoint>();
    }

    public sealed class PressureCurvePoint
    {
        public double Axis { get; set; }
        public double Pressure { get; set; }
    }

    public sealed class VisualProcessRecord
    {
        public string QueryKey { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string DisplayTime { get; set; } = string.Empty;
        public string DateText { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public string SheetName { get; set; } = string.Empty;
        public string StationName { get; set; } = string.Empty;
        public List<ProcessDataValue> Values { get; } = new List<ProcessDataValue>();
    }
}
