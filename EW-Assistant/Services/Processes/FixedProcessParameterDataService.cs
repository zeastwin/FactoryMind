using ClosedXML.Excel;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Globalization;
using System.IO;
using System.Linq;

namespace EW_Assistant.Services.Processes
{
    public sealed class FixedProcessParameterDataService
    {
        private const string DefaultLgPath = @"C:\EW-FactoryMind\Doc\视觉数据-523\吸头刚性精度-LG.xlsx";
        private const string DefaultSmPath = @"C:\EW-FactoryMind\Doc\视觉数据-523\吸头刚性精度-SM.xlsx";
        private const string DefaultLgRecheckPath = @"C:\EW-FactoryMind\Doc\视觉数据-523\LG\校验块复检-LG-523.xls";
        private const string DefaultSmRecheckPath = @"C:\EW-FactoryMind\Doc\视觉数据-523\SM\SM小铁片数据.xlsx";
        private const string DefaultLgImprintImagePath = @"C:\EW-FactoryMind\Doc\视觉数据-523\LG";
        private const string DefaultSmImprintImagePath = @"C:\EW-FactoryMind\Doc\视觉数据-523\SM";

        private static readonly string[] ImageExtensions =
        {
            ".jpg",
            ".jpeg",
            ".png",
            ".bmp",
            ".gif",
            ".webp"
        };

        private static readonly string[] RecheckHeaders =
        {
            "Time",
            "工站",
            "SN",
            "上距离",
            "下距离",
            "左距离",
            "右距离",
            "角度",
            "左右",
            "上下",
            "OKNG"
        };

        private static readonly IReadOnlyList<FixedProcessParameterSource> DefaultSources =
            new[]
            {
                new FixedProcessParameterSource("LG / 吸头刚性精度", DefaultLgPath, true, FixedProcessParameterReadMode.Sheet1Only, FixedProcessParameterDataKind.Generic),
                new FixedProcessParameterSource("SM / 吸头刚性精度", DefaultSmPath, true, FixedProcessParameterReadMode.Sheet1Only, FixedProcessParameterDataKind.Generic),
                new FixedProcessParameterSource("LG / 校验块复检", DefaultLgRecheckPath, true, FixedProcessParameterReadMode.AllSheets, FixedProcessParameterDataKind.Recheck),
                new FixedProcessParameterSource("SM / 小铁片复检", DefaultSmRecheckPath, true, FixedProcessParameterReadMode.AllSheets, FixedProcessParameterDataKind.Recheck),
                new FixedProcessParameterSource("LG / 压印均匀度图片", DefaultLgImprintImagePath, true, FixedProcessParameterReadMode.Sheet1Only, FixedProcessParameterDataKind.Image),
                new FixedProcessParameterSource("SM / 压印均匀度图片", DefaultSmImprintImagePath, true, FixedProcessParameterReadMode.Sheet1Only, FixedProcessParameterDataKind.Image)
            };

        public IReadOnlyList<FixedProcessParameterSheet> LoadDefaultSheets()
        {
            return LoadSheets(null);
        }

        public IReadOnlyList<FixedProcessParameterSheet> LoadSheets(ProcessDataSourceConfig config)
        {
            return LoadSheets(config, string.Empty);
        }

        public IReadOnlyList<FixedProcessParameterSheet> LoadSheets(ProcessDataSourceConfig config, string variantCode)
        {
            var sheets = new List<FixedProcessParameterSheet>();
            foreach (var source in BuildSources(config).Where(source => IsSourceVariantMatch(source, variantCode)))
            {
                sheets.AddRange(LoadSource(source));
            }

            return sheets;
        }

        private IEnumerable<FixedProcessParameterSheet> LoadSource(FixedProcessParameterSource source)
        {
            var resolvedPath = ResolvePath(source.FilePath, source.AllowRepositoryFallback);
            if (source.DataKind == FixedProcessParameterDataKind.Image)
                return LoadImageSource(source, resolvedPath);

            if (string.IsNullOrWhiteSpace(resolvedPath) || !File.Exists(resolvedPath))
            {
                return new[]
                {
                    FixedProcessParameterSheet.CreateError(
                        source.Name,
                        "未找到文件",
                        source.FilePath,
                        "文件不存在：" + source.FilePath)
                };
            }

            var sheets = new List<FixedProcessParameterSheet>();
            try
            {
                var extension = Path.GetExtension(resolvedPath) ?? string.Empty;
                if (string.Equals(extension, ".xls", StringComparison.OrdinalIgnoreCase))
                    sheets.AddRange(LoadLegacyXlsSource(source, resolvedPath));
                else
                    sheets.AddRange(LoadOpenXmlSource(source, resolvedPath));
            }
            catch (Exception ex)
            {
                sheets.Add(FixedProcessParameterSheet.CreateError(
                    source.Name,
                    "读取失败",
                    resolvedPath,
                    "打开文件失败：" + ex.Message));
            }

            if (sheets.Count == 0)
            {
                sheets.Add(FixedProcessParameterSheet.CreateError(
                    source.Name,
                    "无数据",
                    resolvedPath,
                    "未读取到可展示的固定参数数据。"));
            }

            return sheets;
        }

        private static IReadOnlyList<FixedProcessParameterSource> BuildSources(ProcessDataSourceConfig config)
        {
            if (config == null)
                return DefaultSources;

            var lgPath = string.IsNullOrWhiteSpace(config.FixedParameterLgFilePath)
                ? DefaultLgPath
                : config.FixedParameterLgFilePath;
            var smPath = string.IsNullOrWhiteSpace(config.FixedParameterSmFilePath)
                ? DefaultSmPath
                : config.FixedParameterSmFilePath;
            var lgRecheckPath = string.IsNullOrWhiteSpace(config.FixedParameterLgRecheckFilePath)
                ? DefaultLgRecheckPath
                : config.FixedParameterLgRecheckFilePath;
            var smRecheckPath = string.IsNullOrWhiteSpace(config.FixedParameterSmRecheckFilePath)
                ? DefaultSmRecheckPath
                : config.FixedParameterSmRecheckFilePath;
            var lgImprintImagePath = string.IsNullOrWhiteSpace(config.FixedParameterLgImprintImagePath)
                ? DefaultLgImprintImagePath
                : config.FixedParameterLgImprintImagePath;
            var smImprintImagePath = string.IsNullOrWhiteSpace(config.FixedParameterSmImprintImagePath)
                ? DefaultSmImprintImagePath
                : config.FixedParameterSmImprintImagePath;

            return new[]
            {
                new FixedProcessParameterSource(
                    "LG / 吸头刚性精度",
                    lgPath,
                    string.Equals(lgPath, DefaultLgPath, StringComparison.OrdinalIgnoreCase),
                    FixedProcessParameterReadMode.Sheet1Only,
                    FixedProcessParameterDataKind.Generic),
                new FixedProcessParameterSource(
                    "SM / 吸头刚性精度",
                    smPath,
                    string.Equals(smPath, DefaultSmPath, StringComparison.OrdinalIgnoreCase),
                    FixedProcessParameterReadMode.Sheet1Only,
                    FixedProcessParameterDataKind.Generic),
                new FixedProcessParameterSource(
                    "LG / 校验块复检",
                    lgRecheckPath,
                    string.Equals(lgRecheckPath, DefaultLgRecheckPath, StringComparison.OrdinalIgnoreCase),
                    FixedProcessParameterReadMode.AllSheets,
                    FixedProcessParameterDataKind.Recheck),
                new FixedProcessParameterSource(
                    "SM / 小铁片复检",
                    smRecheckPath,
                    string.Equals(smRecheckPath, DefaultSmRecheckPath, StringComparison.OrdinalIgnoreCase),
                    FixedProcessParameterReadMode.AllSheets,
                    FixedProcessParameterDataKind.Recheck),
                new FixedProcessParameterSource(
                    "LG / 压印均匀度图片",
                    lgImprintImagePath,
                    string.Equals(lgImprintImagePath, DefaultLgImprintImagePath, StringComparison.OrdinalIgnoreCase),
                    FixedProcessParameterReadMode.Sheet1Only,
                    FixedProcessParameterDataKind.Image),
                new FixedProcessParameterSource(
                    "SM / 压印均匀度图片",
                    smImprintImagePath,
                    string.Equals(smImprintImagePath, DefaultSmImprintImagePath, StringComparison.OrdinalIgnoreCase),
                    FixedProcessParameterReadMode.Sheet1Only,
                    FixedProcessParameterDataKind.Image)
            };
        }

        private static bool IsSourceVariantMatch(FixedProcessParameterSource source, string variantCode)
        {
            var code = NormalizeVariantCode(variantCode);
            if (string.IsNullOrWhiteSpace(code))
                return true;

            return source != null
                && source.Name.IndexOf(code, StringComparison.OrdinalIgnoreCase) >= 0;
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

        private static IEnumerable<FixedProcessParameterSheet> LoadImageSource(
            FixedProcessParameterSource source,
            string resolvedPath)
        {
            var sheets = new List<FixedProcessParameterSheet>();
            if (string.IsNullOrWhiteSpace(resolvedPath) || (!File.Exists(resolvedPath) && !Directory.Exists(resolvedPath)))
            {
                sheets.Add(FixedProcessParameterSheet.CreateError(
                    source.Name,
                    "未找到图片",
                    source.FilePath,
                    "图片路径不存在：" + source.FilePath));
                return sheets;
            }

            var imageFiles = EnumerateImageFiles(resolvedPath)
                .OrderBy(x => Path.GetFileName(x), StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (imageFiles.Count == 0)
            {
                sheets.Add(FixedProcessParameterSheet.CreateError(
                    source.Name,
                    "无图片",
                    resolvedPath,
                    "未读取到可展示的压印均匀度图片。"));
                return sheets;
            }

            foreach (var imageFile in imageFiles)
                sheets.Add(CreateImageSheet(source, imageFile));

            return sheets;
        }

        private static IEnumerable<string> EnumerateImageFiles(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                yield break;

            if (File.Exists(path))
            {
                if (IsImageFile(path))
                    yield return path;
                yield break;
            }

            if (!Directory.Exists(path))
                yield break;

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(path, "*.*", System.IO.SearchOption.TopDirectoryOnly);
            }
            catch
            {
                yield break;
            }

            foreach (var file in files)
            {
                if (IsImageFile(file))
                    yield return file;
            }
        }

        private static FixedProcessParameterSheet CreateImageSheet(
            FixedProcessParameterSource source,
            string imageFile)
        {
            var table = new DataTable();
            table.Columns.Add("属性", typeof(string));
            table.Columns.Add("值", typeof(string));
            table.Rows.Add("图片文件", Path.GetFileName(imageFile));
            table.Rows.Add("完整路径", imageFile);

            try
            {
                var info = new FileInfo(imageFile);
                table.Rows.Add("文件大小", FormatFileSize(info.Length));
                table.Rows.Add("修改时间", info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            }
            catch
            {
            }

            return new FixedProcessParameterSheet
            {
                SourceName = source.Name,
                SheetName = Path.GetFileName(imageFile),
                FilePath = imageFile,
                ImagePath = imageFile,
                PromptKey = FixedProcessParameterSheet.CreatePromptKey(source.Name, Path.GetFileName(imageFile), imageFile),
                CanIncludeInPrompt = true,
                IsIncludedInPrompt = true,
                Table = table,
                ChartSeries = new List<FixedProcessChartSeries>(),
                StatusText = "已加载压印均匀度图片"
            };
        }

        private static IEnumerable<FixedProcessParameterSheet> LoadOpenXmlSource(FixedProcessParameterSource source, string resolvedPath)
        {
            var sheets = new List<FixedProcessParameterSheet>();
            using (var workbook = new XLWorkbook(resolvedPath))
            {
                var worksheets = SelectWorksheets(workbook.Worksheets, source.ReadMode).ToList();
                if (worksheets.Count == 0 && source.ReadMode == FixedProcessParameterReadMode.Sheet1Only)
                {
                    sheets.Add(FixedProcessParameterSheet.CreateError(
                        source.Name,
                        "Sheet1",
                        resolvedPath,
                        "未找到 Sheet1。"));
                    return sheets;
                }

                foreach (var worksheet in worksheets)
                {
                    try
                    {
                        var table = ReadWorksheet(worksheet);
                        AddSheetIfHasData(sheets, source, worksheet.Name, resolvedPath, table);
                    }
                    catch (Exception ex)
                    {
                        sheets.Add(FixedProcessParameterSheet.CreateError(
                            source.Name,
                            worksheet.Name,
                            resolvedPath,
                            "读取失败：" + ex.Message));
                    }
                }
            }

            return sheets;
        }

        private static IEnumerable<IXLWorksheet> SelectWorksheets(
            IXLWorksheets worksheets,
            FixedProcessParameterReadMode readMode)
        {
            if (readMode == FixedProcessParameterReadMode.AllSheets)
                return worksheets;

            var sheet1 = worksheets.FirstOrDefault(x =>
                string.Equals(x.Name, "Sheet1", StringComparison.OrdinalIgnoreCase));
            return sheet1 == null
                ? Enumerable.Empty<IXLWorksheet>()
                : new[] { sheet1 };
        }

        private static IEnumerable<FixedProcessParameterSheet> LoadLegacyXlsSource(FixedProcessParameterSource source, string resolvedPath)
        {
            var sheets = new List<FixedProcessParameterSheet>();
            var lastError = string.Empty;
            foreach (var connectionString in BuildLegacyExcelConnectionStrings(resolvedPath))
            {
                try
                {
                    using (var connection = new OleDbConnection(connectionString))
                    {
                        connection.Open();
                        var schema = connection.GetOleDbSchemaTable(OleDbSchemaGuid.Tables, null);
                        if (schema == null)
                            continue;

                        var sheetNames = schema.Rows
                            .Cast<DataRow>()
                            .Select(row => Convert.ToString(row["TABLE_NAME"], CultureInfo.InvariantCulture))
                            .Where(IsWorksheetTableName)
                            .ToList();
                        if (source.ReadMode == FixedProcessParameterReadMode.Sheet1Only)
                        {
                            sheetNames = sheetNames
                                .Where(x => string.Equals(GetDisplaySheetName(x), "Sheet1", StringComparison.OrdinalIgnoreCase))
                                .ToList();
                            if (sheetNames.Count == 0)
                            {
                                sheets.Add(FixedProcessParameterSheet.CreateError(
                                    source.Name,
                                    "Sheet1",
                                    resolvedPath,
                                    "未找到 Sheet1。"));
                                return sheets;
                            }
                        }

                        foreach (var sheetName in sheetNames)
                        {
                            var displaySheetName = GetDisplaySheetName(sheetName);
                            try
                            {
                                var safeSheetName = sheetName.Replace("]", "]]");
                                using (var adapter = new OleDbDataAdapter("SELECT * FROM [" + safeSheetName + "]", connection))
                                {
                                    var rawTable = new DataTable();
                                    adapter.Fill(rawTable);
                                    var table = ConvertLegacyTable(rawTable);
                                    AddSheetIfHasData(sheets, source, displaySheetName, resolvedPath, table);
                                }
                            }
                            catch (Exception ex)
                            {
                                sheets.Add(FixedProcessParameterSheet.CreateError(
                                    source.Name,
                                    displaySheetName,
                                    resolvedPath,
                                    "读取失败：" + ex.Message));
                            }
                        }
                    }

                    return sheets;
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                    sheets.Clear();
                }
            }

            sheets.Add(FixedProcessParameterSheet.CreateError(
                source.Name,
                "读取失败",
                resolvedPath,
                "旧版 .xls 读取失败，请确认本机已安装 Microsoft ACE/Jet Excel OleDb 驱动。错误：" + lastError));
            return sheets;
        }

        private static void AddSheetIfHasData(
            ICollection<FixedProcessParameterSheet> sheets,
            FixedProcessParameterSource source,
            string sheetName,
            string filePath,
            DataTable table)
        {
            if (source.DataKind == FixedProcessParameterDataKind.Recheck)
                table = NormalizeRecheckTable(table);

            var chartSeries = BuildChartSeries(table, source.DataKind);
            if ((table?.Rows.Count ?? 0) == 0 && chartSeries.Count == 0)
                return;

            sheets.Add(new FixedProcessParameterSheet
            {
                SourceName = source.Name,
                SheetName = sheetName,
                FilePath = filePath,
                PromptKey = FixedProcessParameterSheet.CreatePromptKey(source.Name, sheetName, filePath),
                CanIncludeInPrompt = true,
                IsIncludedInPrompt = true,
                Table = table ?? new DataTable(),
                ChartSeries = chartSeries,
                StatusText = "已加载 " + (table?.Rows.Count ?? 0) + " 行 / " + Math.Max(0, (table?.Columns.Count ?? 1) - 1) + " 列"
            });
        }

        private static DataTable NormalizeRecheckTable(DataTable rawTable)
        {
            var table = new DataTable();
            table.Columns.Add("行号", typeof(string));
            foreach (var header in RecheckHeaders)
                table.Columns.Add(header, typeof(string));

            if (rawTable == null || rawTable.Rows.Count == 0)
                return table;

            var firstRowHasHeader = LooksLikeRecheckHeaderRow(rawTable.Rows[0]);
            var startRow = firstRowHasHeader ? 1 : 0;
            var dataRowNumber = 1;
            for (var row = startRow; row < rawTable.Rows.Count; row++)
            {
                if (IsRawTableRowEmpty(rawTable.Rows[row], Math.Min(rawTable.Columns.Count - 1, RecheckHeaders.Length)))
                    continue;

                var values = table.NewRow();
                values[0] = dataRowNumber.ToString(CultureInfo.InvariantCulture);
                for (var column = 0; column < RecheckHeaders.Length; column++)
                    values[column + 1] = column + 1 < rawTable.Columns.Count
                        ? Convert.ToString(rawTable.Rows[row][column + 1], CultureInfo.InvariantCulture) ?? string.Empty
                        : string.Empty;

                table.Rows.Add(values);
                dataRowNumber++;
            }

            return table;
        }

        private static bool LooksLikeRecheckHeaderRow(DataRow row)
        {
            if (row == null || row.Table == null || row.Table.Columns.Count < 2)
                return false;

            var first = CleanCellText(Convert.ToString(row[1], CultureInfo.InvariantCulture));
            var second = row.Table.Columns.Count > 2
                ? CleanCellText(Convert.ToString(row[2], CultureInfo.InvariantCulture))
                : string.Empty;
            return string.Equals(first, "Time", StringComparison.OrdinalIgnoreCase)
                && (string.Equals(second, "工站", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(second, "Station", StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsRawTableRowEmpty(DataRow row, int lastColumn)
        {
            if (row == null)
                return true;

            for (var column = 1; column <= lastColumn; column++)
            {
                if (!string.IsNullOrWhiteSpace(Convert.ToString(row[column], CultureInfo.InvariantCulture)))
                    return false;
            }

            return true;
        }

        private static DataTable ReadWorksheet(IXLWorksheet worksheet)
        {
            var table = new DataTable();
            table.Columns.Add("行号", typeof(string));

            var range = worksheet.RangeUsed();
            if (range == null)
                return table;

            var firstRow = range.RangeAddress.FirstAddress.RowNumber;
            var lastRow = range.RangeAddress.LastAddress.RowNumber;
            var firstColumn = range.RangeAddress.FirstAddress.ColumnNumber;
            var lastColumn = range.RangeAddress.LastAddress.ColumnNumber;

            for (var column = firstColumn; column <= lastColumn; column++)
            {
                table.Columns.Add(ToColumnName(column), typeof(string));
            }

            for (var row = firstRow; row <= lastRow; row++)
            {
                var values = table.NewRow();
                values[0] = row.ToString();
                for (var column = firstColumn; column <= lastColumn; column++)
                {
                    values[column - firstColumn + 1] = GetCellDisplayText(worksheet.Cell(row, column));
                }

                table.Rows.Add(values);
            }

            return table;
        }

        private static DataTable ConvertLegacyTable(DataTable rawTable)
        {
            var table = new DataTable();
            table.Columns.Add("行号", typeof(string));
            if (rawTable == null || rawTable.Rows.Count == 0 || rawTable.Columns.Count == 0)
                return table;

            var lastColumn = rawTable.Columns.Count - 1;
            while (lastColumn >= 0 && IsLegacyColumnEmpty(rawTable, lastColumn))
                lastColumn--;

            if (lastColumn < 0)
                return table;

            for (var column = 0; column <= lastColumn; column++)
                table.Columns.Add(ToColumnName(column + 1), typeof(string));

            for (var row = 0; row < rawTable.Rows.Count; row++)
            {
                if (IsLegacyRowEmpty(rawTable.Rows[row], lastColumn))
                    continue;

                var values = table.NewRow();
                values[0] = (row + 1).ToString(CultureInfo.InvariantCulture);
                for (var column = 0; column <= lastColumn; column++)
                    values[column + 1] = Convert.ToString(rawTable.Rows[row][column], CultureInfo.InvariantCulture) ?? string.Empty;

                table.Rows.Add(values);
            }

            return table;
        }

        private static bool IsLegacyColumnEmpty(DataTable table, int column)
        {
            foreach (DataRow row in table.Rows)
            {
                if (!string.IsNullOrWhiteSpace(Convert.ToString(row[column], CultureInfo.InvariantCulture)))
                    return false;
            }

            return true;
        }

        private static bool IsLegacyRowEmpty(DataRow row, int lastColumn)
        {
            for (var column = 0; column <= lastColumn; column++)
            {
                if (!string.IsNullOrWhiteSpace(Convert.ToString(row[column], CultureInfo.InvariantCulture)))
                    return false;
            }

            return true;
        }

        private static List<FixedProcessChartSeries> BuildChartSeries(DataTable table, FixedProcessParameterDataKind dataKind)
        {
            if (dataKind == FixedProcessParameterDataKind.Recheck)
                return BuildRecheckChartSeries(table);

            var seriesList = new List<FixedProcessChartSeries>();
            if (table == null || table.Rows.Count < 2 || table.Columns.Count < 3)
                return seriesList;

            var xName = Convert.ToString(table.Rows[0][1], CultureInfo.InvariantCulture) ?? string.Empty;
            if (string.IsNullOrWhiteSpace(xName))
                xName = table.Columns[1].ColumnName;

            for (var column = 2; column < table.Columns.Count; column++)
            {
                var name = Convert.ToString(table.Rows[0][column], CultureInfo.InvariantCulture) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name))
                    name = table.Columns[column].ColumnName;

                var points = new List<FixedProcessChartPoint>();
                for (var row = 1; row < table.Rows.Count; row++)
                {
                    double x;
                    if (!TryParseNumber(Convert.ToString(table.Rows[row][1], CultureInfo.InvariantCulture), out x))
                        x = row;

                    double y;
                    if (!TryParseNumber(Convert.ToString(table.Rows[row][column], CultureInfo.InvariantCulture), out y))
                        continue;

                    points.Add(new FixedProcessChartPoint { X = x, Y = y });
                }

                if (points.Count < 2)
                    continue;

                seriesList.Add(new FixedProcessChartSeries
                {
                    Name = name,
                    XName = xName,
                    Points = points
                });
            }

            return seriesList;
        }

        private static List<FixedProcessChartSeries> BuildRecheckChartSeries(DataTable table)
        {
            var seriesList = new List<FixedProcessChartSeries>();
            if (table == null || table.Rows.Count < 2 || table.Columns.Count < 4)
                return seriesList;

            for (var column = 4; column < table.Columns.Count; column++)
            {
                var columnName = table.Columns[column].ColumnName;
                if (string.Equals(columnName, "OKNG", StringComparison.OrdinalIgnoreCase))
                    continue;

                var points = new List<FixedProcessChartPoint>();
                for (var row = 0; row < table.Rows.Count; row++)
                {
                    double y;
                    if (!TryParseNumber(Convert.ToString(table.Rows[row][column], CultureInfo.InvariantCulture), out y))
                        continue;

                    points.Add(new FixedProcessChartPoint
                    {
                        X = row + 1,
                        Y = y
                    });
                }

                if (points.Count < 2)
                    continue;

                seriesList.Add(new FixedProcessChartSeries
                {
                    Name = columnName,
                    XName = "序号",
                    Points = points
                });
            }

            return seriesList;
        }

        private static IEnumerable<string> BuildLegacyExcelConnectionStrings(string file)
        {
            var escaped = (file ?? string.Empty).Replace("'", "''");
            yield return "Provider=Microsoft.ACE.OLEDB.12.0;Data Source='" + escaped + "';Extended Properties='Excel 8.0;HDR=NO;IMEX=1;'";
            yield return "Provider=Microsoft.Jet.OLEDB.4.0;Data Source='" + escaped + "';Extended Properties='Excel 8.0;HDR=NO;IMEX=1;'";
        }

        private static bool IsWorksheetTableName(string sheetName)
        {
            if (string.IsNullOrWhiteSpace(sheetName))
                return false;

            var normalized = sheetName.Trim('\'');
            return normalized.EndsWith("$", StringComparison.Ordinal)
                && normalized.IndexOf("_xlnm#", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static string GetDisplaySheetName(string sheetName)
        {
            return (sheetName ?? string.Empty)
                .Trim('\'')
                .TrimEnd('$');
        }

        private static string GetCellDisplayText(IXLCell cell)
        {
            if (cell == null || cell.IsEmpty())
                return string.Empty;

            try
            {
                return cell.GetFormattedString(CultureInfo.CurrentCulture);
            }
            catch
            {
                return cell.Value.ToString();
            }
        }

        private static bool TryParseNumber(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            return double.TryParse(text, NumberStyles.Any, CultureInfo.CurrentCulture, out value)
                || double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
        }

        private static string CleanCellText(string value)
        {
            return (value ?? string.Empty).Trim();
        }

        private static bool IsImageFile(string path)
        {
            var extension = Path.GetExtension(path) ?? string.Empty;
            return ImageExtensions.Any(x => string.Equals(x, extension, StringComparison.OrdinalIgnoreCase));
        }

        private static string FormatFileSize(long bytes)
        {
            if (bytes >= 1024 * 1024)
                return (bytes / 1024.0 / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " MB";

            if (bytes >= 1024)
                return (bytes / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " KB";

            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }

        private static string ToColumnName(int columnNumber)
        {
            var value = string.Empty;
            var column = columnNumber;
            while (column > 0)
            {
                column--;
                value = (char)('A' + column % 26) + value;
                column /= 26;
            }

            return value;
        }

        private static string ResolvePath(string path, bool allowRepositoryFallback)
        {
            if (File.Exists(path) || Directory.Exists(path))
                return path;

            if (!allowRepositoryFallback)
                return path;

            var fileName = Path.GetFileName(path);
            if (string.IsNullOrWhiteSpace(fileName))
                return path;

            foreach (var root in EnumerateCandidateRoots())
            {
                foreach (var candidate in new[]
                {
                    Path.Combine(root, "Doc", "视觉数据-523", fileName),
                    Path.Combine(root, "Doc", "视觉数据-523", "LG", fileName),
                    Path.Combine(root, "Doc", "视觉数据-523", "SM", fileName)
                })
                {
                    if (File.Exists(candidate) || Directory.Exists(candidate))
                        return candidate;
                }
            }

            return path;
        }

        private static IEnumerable<string> EnumerateCandidateRoots()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var start in new[] { AppDomain.CurrentDomain.BaseDirectory, Environment.CurrentDirectory })
            {
                if (string.IsNullOrWhiteSpace(start))
                    continue;

                var directory = new DirectoryInfo(start);
                while (directory != null)
                {
                    if (seen.Add(directory.FullName))
                        yield return directory.FullName;

                    directory = directory.Parent;
                }
            }
        }
    }

    public sealed class FixedProcessParameterSource
    {
        public FixedProcessParameterSource(
            string name,
            string filePath,
            bool allowRepositoryFallback = false,
            FixedProcessParameterReadMode readMode = FixedProcessParameterReadMode.Sheet1Only,
            FixedProcessParameterDataKind dataKind = FixedProcessParameterDataKind.Generic)
        {
            Name = name ?? string.Empty;
            FilePath = filePath ?? string.Empty;
            AllowRepositoryFallback = allowRepositoryFallback;
            ReadMode = readMode;
            DataKind = dataKind;
        }

        public string Name { get; }

        public string FilePath { get; }

        public bool AllowRepositoryFallback { get; }

        public FixedProcessParameterReadMode ReadMode { get; }

        public FixedProcessParameterDataKind DataKind { get; }
    }

    public enum FixedProcessParameterReadMode
    {
        Sheet1Only,
        AllSheets
    }

    public enum FixedProcessParameterDataKind
    {
        Generic,
        Recheck,
        Image
    }

    public sealed class FixedProcessParameterSheet
    {
        public string SourceName { get; set; } = string.Empty;

        public string SheetName { get; set; } = string.Empty;

        public string FilePath { get; set; } = string.Empty;

        public string ImagePath { get; set; } = string.Empty;

        public string PromptKey { get; set; } = string.Empty;

        public bool CanIncludeInPrompt { get; set; } = true;

        public bool IsIncludedInPrompt { get; set; } = true;

        public string StatusText { get; set; } = string.Empty;

        public DataTable Table { get; set; } = new DataTable();

        public List<FixedProcessChartSeries> ChartSeries { get; set; } = new List<FixedProcessChartSeries>();

        public string DisplayName => string.IsNullOrWhiteSpace(SheetName)
            || string.Equals(SheetName, "Sheet1", StringComparison.OrdinalIgnoreCase)
            ? SourceName
            : SourceName + " / " + SheetName;

        public bool IsImage => !string.IsNullOrWhiteSpace(ImagePath);

        public string RowCountText => IsImage ? "图片" : (Table == null ? "0 行" : Table.Rows.Count + " 行");

        public static string CreatePromptKey(string sourceName, string sheetName, string filePath)
        {
            return (sourceName ?? string.Empty).Trim()
                + "|"
                + (sheetName ?? string.Empty).Trim()
                + "|"
                + (filePath ?? string.Empty).Trim();
        }

        public static FixedProcessParameterSheet CreateError(string sourceName, string sheetName, string filePath, string message)
        {
            var table = new DataTable();
            table.Columns.Add("提示", typeof(string));
            table.Rows.Add(message ?? string.Empty);
            return new FixedProcessParameterSheet
            {
                SourceName = sourceName ?? string.Empty,
                SheetName = sheetName ?? string.Empty,
                FilePath = filePath ?? string.Empty,
                PromptKey = CreatePromptKey(sourceName, sheetName, filePath),
                CanIncludeInPrompt = false,
                IsIncludedInPrompt = false,
                StatusText = message ?? string.Empty,
                Table = table
            };
        }
    }

    public sealed class FixedProcessChartSeries
    {
        public string Name { get; set; } = string.Empty;

        public string XName { get; set; } = string.Empty;

        public List<FixedProcessChartPoint> Points { get; set; } = new List<FixedProcessChartPoint>();
    }

    public sealed class FixedProcessChartPoint
    {
        public double X { get; set; }

        public double Y { get; set; }
    }
}
