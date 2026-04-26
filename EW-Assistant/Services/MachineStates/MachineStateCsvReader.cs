using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EW_Assistant.Domain.MachineStates;
using EW_Assistant.Warnings;
using Microsoft.VisualBasic.FileIO;

namespace EW_Assistant.Services.MachineStates
{
    /// <summary>
    /// 读取 MACHINESTATE CSV，保留原始状态片段供后续聚合。
    /// </summary>
    public class MachineStateCsvReader
    {
        private const int MaxWarnings = 80;

        public MachineStateReadResult Read(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentNullException("path", "请选择 MACHINESTATE CSV 文件。");
            }

            if (!File.Exists(path))
            {
                throw new FileNotFoundException("MACHINESTATE CSV 文件不存在。", path);
            }

            var result = new MachineStateReadResult
            {
                SourceFilePath = path,
                SourceFileName = Path.GetFileName(path),
                SourceHash = CalculateSha1(path)
            };

            using (var reader = CsvEncoding.OpenReader(path))
            {
                var headerLine = ReadHeaderLine(reader);
                if (string.IsNullOrWhiteSpace(headerLine))
                {
                    throw new InvalidOperationException("CSV 文件为空，未找到表头。");
                }

                var delimiter = DetectDelimiter(headerLine);
                var headers = headerLine.Split(new[] { delimiter }, StringSplitOptions.None)
                                        .Select(NormalizeHeader)
                                        .ToArray();
                var map = BuildIndexMap(headers);
                AddMissingColumnWarnings(map, result.Warnings);

                using (var parser = new TextFieldParser(reader))
                {
                    parser.TextFieldType = FieldType.Delimited;
                    parser.SetDelimiters(delimiter.ToString());
                    parser.HasFieldsEnclosedInQuotes = true;
                    parser.TrimWhiteSpace = false;

                    var rowNumber = 1;
                    while (!parser.EndOfData)
                    {
                        var dataRowNumber = rowNumber + 1;
                        string[] cells;
                        try
                        {
                            cells = parser.ReadFields();
                        }
                        catch (MalformedLineException ex)
                        {
                            AddWarning(result.Warnings, "第 " + dataRowNumber + " 行 CSV 格式异常，已跳过：" + ex.Message);
                            rowNumber = dataRowNumber;
                            continue;
                        }

                        rowNumber = dataRowNumber;
                        if (cells == null || cells.Length == 0 || cells.All(string.IsNullOrWhiteSpace))
                        {
                            continue;
                        }

                        result.RowCount++;
                        var record = BuildRecord(cells, map, dataRowNumber, result.Warnings);
                        if (record != null)
                        {
                            result.Records.Add(record);
                        }
                    }
                }
            }

            if (result.Records.Count == 0)
            {
                AddWarning(result.Warnings, "未解析到有效状态片段，请确认文件是否为 MACHINESTATE 导出。");
            }

            return result;
        }

        private static MachineStateRecord BuildRecord(string[] cells, IDictionary<string, int> map, int rowNumber, IList<string> warnings)
        {
            var start = ParseDateTime(GetCell(cells, map, "start_time"));
            var end = ParseDateTime(GetCell(cells, map, "end_time"));
            var duration = ParseDouble(GetCell(cells, map, "time_in_state"));

            if (duration <= 0d && start.HasValue && end.HasValue && end.Value > start.Value)
            {
                duration = (end.Value - start.Value).TotalSeconds;
            }

            if (!end.HasValue && start.HasValue && duration > 0d)
            {
                end = start.Value.AddSeconds(duration);
                AddWarning(warnings, "第 " + rowNumber + " 行缺少 end_time，已按 start_time + time_in_state 补齐。");
            }

            if (duration <= 0d)
            {
                AddWarning(warnings, "第 " + rowNumber + " 行缺少有效 time_in_state，已跳过。");
                return null;
            }

            if (!start.HasValue)
            {
                AddWarning(warnings, "第 " + rowNumber + " 行缺少有效 start_time，将只参与总量统计，不能拆入小时趋势。");
            }

            return new MachineStateRecord
            {
                RowNumber = rowNumber,
                StartTime = start,
                EndTime = end,
                DurationSeconds = duration,
                StateCode = Clean(GetCell(cells, map, "state")),
                MachineState = Clean(GetCell(cells, map, "d.machine_state")),
                Entity = Clean(GetCell(cells, map, "entity")),
                Station = Clean(GetCell(cells, map, "station")),
                Line = Clean(GetCell(cells, map, "line")),
                Rfid = Clean(GetCell(cells, map, "rfid")),
                ErrorCode = Clean(GetCell(cells, map, "d.code")),
                ErrorMessage = Clean(GetCell(cells, map, "d.error_message")),
                ErrorDetail = Clean(GetCell(cells, map, "d.error_detail"))
            };
        }

        private static string ReadHeaderLine(StreamReader reader)
        {
            while (!reader.EndOfStream)
            {
                var line = reader.ReadLine();
                if (!string.IsNullOrWhiteSpace(line))
                {
                    return line;
                }
            }

            return null;
        }

        private static IDictionary<string, int> BuildIndexMap(string[] headers)
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Length; i++)
            {
                if (!map.ContainsKey(headers[i]))
                {
                    map.Add(headers[i], i);
                }
            }

            return map;
        }

        private static void AddMissingColumnWarnings(IDictionary<string, int> map, IList<string> warnings)
        {
            var required = new[]
            {
                "start_time",
                "end_time",
                "time_in_state",
                "state",
                "entity",
                "station",
                "line",
                "d.error_message"
            };

            foreach (var name in required)
            {
                if (!map.ContainsKey(NormalizeHeader(name)))
                {
                    AddWarning(warnings, "CSV 缺少字段：" + name);
                }
            }
        }

        private static string GetCell(string[] cells, IDictionary<string, int> map, string name)
        {
            int index;
            if (!map.TryGetValue(NormalizeHeader(name), out index) || index < 0 || index >= cells.Length)
            {
                return null;
            }

            return cells[index];
        }

        private static DateTime? ParseDateTime(string value)
        {
            var text = Clean(value);
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            DateTimeOffset dto;
            if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out dto))
            {
                return dto.DateTime;
            }

            var normalized = NormalizeIsoDateTimeText(text);
            if (!string.Equals(normalized, text, StringComparison.Ordinal) &&
                DateTimeOffset.TryParse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out dto))
            {
                return dto.DateTime;
            }

            DateTime dt;
            if (DateTime.TryParse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out dt) ||
                DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out dt))
            {
                return dt;
            }

            return null;
        }

        private static string NormalizeIsoDateTimeText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            var normalized = Regex.Replace(text.Trim(), @"([+-]\d{2})(\d{2})$", "$1:$2");
            normalized = Regex.Replace(normalized, @"(\.\d{7})\d+([+-]\d{2}:?\d{2}|Z)?$", "$1$2", RegexOptions.IgnoreCase);
            normalized = Regex.Replace(normalized, @"([+-]\d{2})(\d{2})$", "$1:$2");
            return normalized;
        }

        private static double ParseDouble(string value)
        {
            var text = Clean(value);
            if (string.IsNullOrWhiteSpace(text))
            {
                return 0d;
            }

            double parsed;
            if (double.TryParse(text.Replace(",", string.Empty), NumberStyles.Any, CultureInfo.InvariantCulture, out parsed))
            {
                return parsed;
            }

            if (double.TryParse(text, NumberStyles.Any, CultureInfo.CurrentCulture, out parsed))
            {
                return parsed;
            }

            return 0d;
        }

        private static string Clean(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var text = value.Trim();
            if (text.Length >= 2)
            {
                var first = text[0];
                var last = text[text.Length - 1];
                if ((first == '"' && last == '"') || (first == '\'' && last == '\''))
                {
                    text = text.Substring(1, text.Length - 2).Replace("\"\"", "\"");
                }
            }

            return text.Trim();
        }

        private static string NormalizeHeader(string value)
        {
            return (value ?? string.Empty).Trim().Trim('\uFEFF').Trim('"', '\'').Replace(" ", string.Empty).ToLowerInvariant();
        }

        private static char DetectDelimiter(string headerLine)
        {
            var candidates = new[] { ',', ';', '\t' };
            return candidates.OrderByDescending(c => headerLine.Count(ch => ch == c)).First();
        }

        private static string CalculateSha1(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sha1 = SHA1.Create())
            {
                var hash = sha1.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant().Substring(0, 10);
            }
        }

        private static void AddWarning(IList<string> warnings, string message)
        {
            if (warnings == null || string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            if (warnings.Count < MaxWarnings)
            {
                warnings.Add(message);
            }
            else if (warnings.Count == MaxWarnings)
            {
                warnings.Add("更多 CSV 解析警告已省略，请优先检查缺失时间或格式异常的行。");
            }
        }
    }
}
