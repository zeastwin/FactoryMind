using EW_Assistant.Warnings;
using Microsoft.VisualBasic.FileIO;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessBarcodeDataService
    {
        private const double JumpWindowMin = 15.0;
        private const double JumpWindowMax = 20.0;

        public ProcessBarcodeQueryResult QueryByBarcode(ProcessDataSourceConfig config, string barcode)
        {
            return QueryByBarcode(config, barcode, Enumerable.Empty<DateTime>());
        }

        public IReadOnlyList<ProcessBarcodeListItem> ListBarcodes(ProcessDataSourceConfig config, IEnumerable<DateTime> queryDates)
        {
            var items = new List<ProcessBarcodeListItem>();
            if (config == null || !config.HasQueryPath)
                return items;

            var dates = NormalizeQueryDates(queryDates);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in EnumerateOutputDataFiles(config, dates))
            {
                foreach (var record in ReadCsvRecords(file))
                {
                    var barcode = GetBarcodeValue(record);
                    if (string.IsNullOrWhiteSpace(barcode) || !seen.Add(barcode))
                        continue;

                    var time = GetFirstValue(record, "Time", "时间", "出站时间", "DateTime", "日期");
                    items.Add(new ProcessBarcodeListItem
                    {
                        Barcode = barcode,
                        DisplayTime = time,
                        DateText = ExtractDateText(file, time),
                        SourceName = Path.GetFileName(file),
                        SourcePath = file
                    });
                }
            }

            return items
                .OrderByDescending(x => x.DateText, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(x => x.DisplayTime, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Barcode, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public ProcessBarcodeQueryResult QueryByBarcode(ProcessDataSourceConfig config, string barcode, IEnumerable<DateTime> queryDates)
        {
            var result = new ProcessBarcodeQueryResult
            {
                ProcessCode = config?.ProcessCode ?? string.Empty,
                Barcode = (barcode ?? string.Empty).Trim()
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
            LoadOutputData(config, result, dates);
            LoadPressureCurveData(config, result, dates);
            LoadPressureCurveImages(config, result, dates);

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

        private static void LoadOutputData(ProcessDataSourceConfig config, ProcessBarcodeQueryResult result, IReadOnlyList<DateTime> queryDates)
        {
            if (config == null)
                return;

            foreach (var file in EnumerateOutputDataFiles(config, queryDates))
            {
                if (!TryFindCsvRecord(file, result.Barcode, out var record))
                    continue;

                result.OutputDataFile = file;
                result.Artifacts.Add(new ProcessDataArtifact
                {
                    Kind = "出站数据",
                    Name = Path.GetFileName(file),
                    Path = file
                });
                AddValue(result, "数据文件", "出站数据文件", Path.GetFileName(file), "出站数据");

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

                AddKnownFields(result, record, "产品节拍", new[] { "Time", "HSN", "SN", "产品CT" }, "出站数据");
                return;
            }
        }

        private static void LoadPressureCurveData(ProcessDataSourceConfig config, ProcessBarcodeQueryResult result, IReadOnlyList<DateTime> queryDates)
        {
            if (config == null)
                return;

            var file = EnumeratePressureCurveDataRoots(config, queryDates)
                .Select(root => FindBarcodeFile(root, result.Barcode, "*.csv"))
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
            if (string.IsNullOrWhiteSpace(file))
                return;

            var feature = TryReadPressureCurve(file);
            if (feature == null)
                return;

            result.PressureCurveDataFile = file;
            result.PressureCurve = feature;
            result.Artifacts.Add(new ProcessDataArtifact
            {
                Kind = "压力曲线",
                Name = Path.GetFileName(file),
                Path = file
            });
            AddValue(result, "数据文件", "压力曲线文件", Path.GetFileName(file), "PressureData");

            AddValue(result, "压力曲线与跳变点", "曲线点数", feature.PointCount.ToString(CultureInfo.InvariantCulture), "PressureData");
            AddValue(result, "压力曲线与跳变点", "最大压力", FormatNumber(feature.MaxPressure), "PressureData");
            AddValue(result, "压力曲线与跳变点", "最小压力", FormatNumber(feature.MinPressure), "PressureData");
            AddValue(result, "压力曲线与跳变点", "监控窗口", "15-20 N", "PressureData");
            AddValue(result, "压力曲线与跳变点", "跳变点", feature.HasJump
                ? $"{FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}，Δ={FormatNumber(feature.JumpDelta)}"
                : "未识别", "PressureData");
            AddValue(result, "组装压力", "曲线最大压力", FormatNumber(feature.MaxPressure), "PressureData");
        }

        private static void LoadPressureCurveImages(ProcessDataSourceConfig config, ProcessBarcodeQueryResult result, IReadOnlyList<DateTime> queryDates)
        {
            if (config == null)
                return;

            var imageCount = 0;
            foreach (var file in EnumeratePressureCurveImageRoots(config, queryDates)
                .SelectMany(root => FindBarcodeFiles(root, result.Barcode, "*.jpg"))
                .Take(3))
            {
                imageCount++;
                result.Artifacts.Add(new ProcessDataArtifact
                {
                    Kind = "曲线图片",
                    Name = Path.GetFileName(file),
                    Path = file
                });
            }

            if (imageCount > 0)
                AddValue(result, "数据文件", "曲线图片", imageCount + " 张", "PressurePIC");
        }

        private static IReadOnlyList<DateTime> NormalizeQueryDates(IEnumerable<DateTime> queryDates)
        {
            return (queryDates ?? Enumerable.Empty<DateTime>())
                .Select(x => x.Date)
                .Distinct()
                .OrderByDescending(x => x)
                .ToList();
        }

        private static IEnumerable<string> EnumerateOutputDataFiles(ProcessDataSourceConfig config, IReadOnlyList<DateTime> queryDates)
        {
            var yielded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in EnumerateDateScopedPaths(config, queryDates, config.OutputDataRelativePath))
            {
                foreach (var file in EnumerateCsvFiles(path, "出站数据信息"))
                {
                    if (yielded.Add(file))
                        yield return file;
                }
            }

            foreach (var file in EnumerateCsvFiles(config.OutputDataPath, "出站数据信息"))
            {
                if (yielded.Add(file))
                    yield return file;
            }
        }

        private static IEnumerable<string> EnumeratePressureCurveDataRoots(ProcessDataSourceConfig config, IReadOnlyList<DateTime> queryDates)
        {
            return EnumerateDateScopedPaths(config, queryDates, config.PressureCurveDataRelativePath)
                .Concat(ToSinglePath(config.PressureCurveDataPath))
                .Where(PathExists)
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static IEnumerable<string> EnumeratePressureCurveImageRoots(ProcessDataSourceConfig config, IReadOnlyList<DateTime> queryDates)
        {
            return EnumerateDateScopedPaths(config, queryDates, config.PressureCurveImageRelativePath)
                .Concat(ToSinglePath(config.PressureCurveImagePath))
                .Where(PathExists)
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static IEnumerable<string> EnumerateDateScopedPaths(ProcessDataSourceConfig config, IReadOnlyList<DateTime> queryDates, string relativePath)
        {
            if (config == null
                || string.IsNullOrWhiteSpace(config.DataRootPath)
                || string.IsNullOrWhiteSpace(relativePath)
                || queryDates == null
                || queryDates.Count == 0)
            {
                yield break;
            }

            foreach (var date in queryDates)
            {
                var dateDirectory = FormatDateDirectory(config.DateDirectoryPattern, date);
                yield return CombinePath(config.DataRootPath, dateDirectory, relativePath);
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

        private static IEnumerable<string> ToSinglePath(string path)
        {
            if (!string.IsNullOrWhiteSpace(path))
                yield return path;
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

        private static string FindBarcodeFile(string root, string barcode, string pattern)
        {
            return FindBarcodeFiles(root, barcode, pattern).FirstOrDefault();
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
            if (feature == null || feature.Points == null || feature.Points.Count < 2)
                return;

            double bestDelta = 0;
            PressureCurvePoint bestPoint = null;
            for (var i = 1; i < feature.Points.Count; i++)
            {
                var prev = feature.Points[i - 1];
                var current = feature.Points[i];
                var inWindow = IsPressureInJumpWindow(prev.Pressure)
                    || IsPressureInJumpWindow(current.Pressure)
                    || CrossesJumpWindow(prev.Pressure, current.Pressure);
                if (!inWindow)
                    continue;

                var delta = current.Pressure - prev.Pressure;
                if (Math.Abs(delta) > Math.Abs(bestDelta))
                {
                    bestDelta = delta;
                    bestPoint = current;
                }
            }

            if (bestPoint == null)
            {
                for (var i = 1; i < feature.Points.Count; i++)
                {
                    var prev = feature.Points[i - 1];
                    var current = feature.Points[i];
                    var delta = current.Pressure - prev.Pressure;
                    if (Math.Abs(delta) > Math.Abs(bestDelta))
                    {
                        bestDelta = delta;
                        bestPoint = current;
                    }
                }
            }

            if (bestPoint == null)
                return;

            feature.HasJump = true;
            feature.JumpAxis = bestPoint.Axis;
            feature.JumpPressure = bestPoint.Pressure;
            feature.JumpDelta = bestDelta;
        }

        private static bool IsPressureInJumpWindow(double pressure)
        {
            return pressure >= JumpWindowMin && pressure <= JumpWindowMax;
        }

        private static bool CrossesJumpWindow(double left, double right)
        {
            var min = Math.Min(left, right);
            var max = Math.Max(left, right);
            return min <= JumpWindowMax && max >= JumpWindowMin;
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
    }

    public sealed class ProcessBarcodeQueryResult
    {
        public string ProcessCode { get; set; } = string.Empty;
        public string Barcode { get; set; } = string.Empty;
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
        public string DisplayTime { get; set; } = string.Empty;
        public string DateText { get; set; } = string.Empty;
        public string SourceName { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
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
}
