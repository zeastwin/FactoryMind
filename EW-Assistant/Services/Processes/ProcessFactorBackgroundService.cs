using ClosedXML.Excel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessFactorBackgroundService
    {
        private static readonly string[] DefaultFilePaths =
        {
            @"C:\EW-FactoryMind\Doc\关键因子背景信息采集表.xlsx",
            @"C:\EW-FactoryMind\Doc\关键因子背景信息采集表_程序匹配版.xlsx"
        };

        private static readonly string[] RequiredHeaders =
        {
            "关键因子",
            "这个因子是什么"
        };

        public IReadOnlyDictionary<string, ProcessFactorBackgroundItem> LoadDefault()
        {
            foreach (var path in DefaultFilePaths)
            {
                if (File.Exists(path))
                    return Load(path);
            }

            return new Dictionary<string, ProcessFactorBackgroundItem>(StringComparer.OrdinalIgnoreCase);
        }

        public IReadOnlyDictionary<string, ProcessFactorBackgroundItem> Load(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return new Dictionary<string, ProcessFactorBackgroundItem>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (var workbook = new XLWorkbook(filePath))
                {
                    var worksheet = workbook.Worksheets
                        .FirstOrDefault(x => string.Equals(x.Name, "关键因子填写表", StringComparison.OrdinalIgnoreCase))
                        ?? workbook.Worksheets.FirstOrDefault();
                    if (worksheet == null)
                        return new Dictionary<string, ProcessFactorBackgroundItem>(StringComparer.OrdinalIgnoreCase);

                    var headerRow = FindHeaderRow(worksheet);
                    if (headerRow <= 0)
                        return new Dictionary<string, ProcessFactorBackgroundItem>(StringComparer.OrdinalIgnoreCase);

                    var headers = BuildHeaderMap(worksheet.Row(headerRow));
                    if (!headers.ContainsKey("关键因子"))
                        return new Dictionary<string, ProcessFactorBackgroundItem>(StringComparer.OrdinalIgnoreCase);

                    var result = new Dictionary<string, ProcessFactorBackgroundItem>(StringComparer.OrdinalIgnoreCase);
                    var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? headerRow;
                    for (var rowIndex = headerRow + 1; rowIndex <= lastRow; rowIndex++)
                    {
                        var row = worksheet.Row(rowIndex);
                        var factor = ReadCell(row, headers, "关键因子");
                        var sequence = ReadCell(row, headers, "序号");
                        if (ShouldSkipRow(sequence, factor))
                            continue;

                        var item = new ProcessFactorBackgroundItem
                        {
                            Factor = factor,
                            ControlStandard = ReadCell(row, headers, "程序管控标准"),
                            Meaning = ReadCell(row, headers, "这个因子是什么"),
                            Importance = ReadCell(row, headers, "为什么重要"),
                            NormalReading = ReadCell(row, headers, "正常时怎么看"),
                            AbnormalReading = ReadCell(row, headers, "异常时怎么看"),
                            DirectionMeaning = ReadCell(row, headers, "偏高/偏低/波动大说明什么"),
                            FirstCheck = ReadCell(row, headers, "现场优先查什么")
                        };

                        if (!item.HasUsefulContent)
                            continue;

                        result[item.Factor] = item;
                    }

                    return result;
                }
            }
            catch
            {
                return new Dictionary<string, ProcessFactorBackgroundItem>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private static int FindHeaderRow(IXLWorksheet worksheet)
        {
            var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;
            var lastColumn = worksheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            for (var rowIndex = 1; rowIndex <= lastRow; rowIndex++)
            {
                var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (var columnIndex = 1; columnIndex <= lastColumn; columnIndex++)
                {
                    var value = NormalizeCellText(worksheet.Cell(rowIndex, columnIndex).GetString());
                    if (!string.IsNullOrWhiteSpace(value))
                        values.Add(value);
                }

                if (RequiredHeaders.All(values.Contains))
                    return rowIndex;
            }

            return -1;
        }

        private static Dictionary<string, int> BuildHeaderMap(IXLRow row)
        {
            var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var lastColumn = row.Worksheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            for (var columnIndex = 1; columnIndex <= lastColumn; columnIndex++)
            {
                var header = NormalizeCellText(row.Cell(columnIndex).GetString());
                if (!string.IsNullOrWhiteSpace(header) && !result.ContainsKey(header))
                    result[header] = columnIndex;
            }

            return result;
        }

        private static string ReadCell(IXLRow row, Dictionary<string, int> headers, string header)
        {
            if (!headers.TryGetValue(header, out var columnIndex))
                return string.Empty;

            return NormalizeCellText(row.Cell(columnIndex).GetString());
        }

        private static bool ShouldSkipRow(string sequence, string factor)
        {
            if (string.IsNullOrWhiteSpace(factor))
                return true;

            return ContainsIgnoreCase(sequence, "示例")
                || ContainsIgnoreCase(factor, "示例")
                || ContainsIgnoreCase(factor, "不读取");
        }

        private static string NormalizeCellText(string value)
        {
            return (value ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n").Trim();
        }

        private static bool ContainsIgnoreCase(string text, string value)
        {
            return (text ?? string.Empty).IndexOf(value ?? string.Empty, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public sealed class ProcessFactorBackgroundItem
    {
        public string Factor { get; set; } = string.Empty;
        public string ControlStandard { get; set; } = string.Empty;
        public string Meaning { get; set; } = string.Empty;
        public string Importance { get; set; } = string.Empty;
        public string NormalReading { get; set; } = string.Empty;
        public string AbnormalReading { get; set; } = string.Empty;
        public string DirectionMeaning { get; set; } = string.Empty;
        public string FirstCheck { get; set; } = string.Empty;

        public bool HasUsefulContent =>
            !string.IsNullOrWhiteSpace(Meaning)
            || !string.IsNullOrWhiteSpace(Importance)
            || !string.IsNullOrWhiteSpace(NormalReading)
            || !string.IsNullOrWhiteSpace(AbnormalReading)
            || !string.IsNullOrWhiteSpace(DirectionMeaning)
            || !string.IsNullOrWhiteSpace(FirstCheck);
    }
}
