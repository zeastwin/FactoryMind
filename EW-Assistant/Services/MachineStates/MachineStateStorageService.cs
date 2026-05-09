using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using EW_Assistant.Domain.MachineStates;
using EW_Assistant.Services;
using Newtonsoft.Json;

namespace EW_Assistant.Services.MachineStates
{
    /// <summary>
    /// 机台状态分析结果的本地存储与索引。
    /// </summary>
    public class MachineStateStorageService
    {
        private const string Root = @"D:\DataAI\MachineStateAnalysis";

        public MachineStateStorageService()
        {
            Directory.CreateDirectory(Root);
        }

        public string RootDirectory
        {
            get { return Root; }
        }

        public IList<MachineStateReportInfo> GetReports()
        {
            Directory.CreateDirectory(Root);
            var result = new List<MachineStateReportInfo>();
            foreach (var file in Directory.GetFiles(Root, "*.md", SearchOption.TopDirectoryOnly)
                                          .Where(f => !IsArtifactMarkdown(f)))
            {
                try
                {
                    var info = BuildInfo(file);
                    if (info != null)
                    {
                        result.Add(info);
                    }
                }
                catch
                {
                    // 单个历史文件损坏不影响页面打开。
                }
            }

            return result.OrderByDescending(r => r.EndTime ?? r.StartTime ?? r.GeneratedAt)
                         .ThenByDescending(r => r.GeneratedAt)
                         .ToList();
        }

        public string SaveReportPackage(MachineStateAnalysisData data, string analysisMarkdown)
        {
            if (data == null)
            {
                throw new ArgumentNullException("data");
            }

            Directory.CreateDirectory(Root);
            var path = BuildReportPath(data);
            analysisMarkdown = DifyOutputSanitizer.Clean(analysisMarkdown);
            var markdown = MachineStateMarkdownFormatter.Render(data, analysisMarkdown);
            File.WriteAllText(path, markdown, Encoding.UTF8);
            File.WriteAllText(BuildArtifactPath(path, ".analysis.md"), analysisMarkdown ?? string.Empty, Encoding.UTF8);
            File.WriteAllText(BuildArtifactPath(path, ".data.json"), JsonConvert.SerializeObject(data, Formatting.Indented), Encoding.UTF8);
            return path;
        }

        public string ReadReportContent(MachineStateReportInfo info)
        {
            if (info == null || string.IsNullOrWhiteSpace(info.FilePath) || !File.Exists(info.FilePath))
            {
                return string.Empty;
            }

            return File.ReadAllText(info.FilePath, Encoding.UTF8);
        }

        public string ReadAnalysisContent(MachineStateReportInfo info)
        {
            return DifyOutputSanitizer.Clean(ReadArtifactContent(info, ".analysis.md"));
        }

        public MachineStateAnalysisData ReadDataSnapshot(MachineStateReportInfo info)
        {
            var text = ReadArtifactContent(info, ".data.json");
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            return JsonConvert.DeserializeObject<MachineStateAnalysisData>(text);
        }

        public MachineStateReportInfo GetReportInfoByPath(string path)
        {
            return BuildInfo(path);
        }

        public void ExportReport(MachineStateReportInfo info, string targetPath)
        {
            if (info == null || string.IsNullOrWhiteSpace(info.FilePath) || string.IsNullOrWhiteSpace(targetPath))
            {
                return;
            }

            File.Copy(info.FilePath, targetPath, true);
        }

        private MachineStateReportInfo BuildInfo(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            var data = TryReadDataSnapshot(path);
            var name = Path.GetFileNameWithoutExtension(path) ?? string.Empty;
            var start = data != null ? data.StartTime : null;
            var end = data != null ? data.EndTime : null;
            var hash = data != null ? data.SourceHash : ParseHash(name);
            var file = new FileInfo(path);

            return new MachineStateReportInfo
            {
                Id = name,
                Title = "机台状态分析（" + BuildDateLabel(start, end) + "）",
                DateLabel = BuildDateLabel(start, end),
                FilePath = path,
                FileName = Path.GetFileName(path),
                GeneratedAt = file.LastWriteTime,
                StartTime = start,
                EndTime = end,
                SourceHash = hash,
                FileSize = file.Length,
                FileSizeText = FormatFileSize(file.Length)
            };
        }

        private MachineStateAnalysisData TryReadDataSnapshot(string markdownPath)
        {
            try
            {
                var dataPath = BuildArtifactPath(markdownPath, ".data.json");
                if (!File.Exists(dataPath))
                {
                    return null;
                }

                return JsonConvert.DeserializeObject<MachineStateAnalysisData>(File.ReadAllText(dataPath, Encoding.UTF8));
            }
            catch
            {
                return null;
            }
        }

        private string ReadArtifactContent(MachineStateReportInfo info, string suffix)
        {
            if (info == null || string.IsNullOrWhiteSpace(info.FilePath))
            {
                return string.Empty;
            }

            var path = BuildArtifactPath(info.FilePath, suffix);
            if (!File.Exists(path))
            {
                return string.Empty;
            }

            return File.ReadAllText(path, Encoding.UTF8);
        }

        private static string BuildReportPath(MachineStateAnalysisData data)
        {
            var start = data.StartTime.HasValue && data.StartTime.Value.Year > 1900 ? data.StartTime.Value : DateTime.Now;
            var end = data.EndTime.HasValue && data.EndTime.Value.Year > 1900 ? data.EndTime.Value : start;
            var hash = string.IsNullOrWhiteSpace(data.SourceHash) ? "nohash" : data.SourceHash;
            var fileName = string.Format(
                CultureInfo.InvariantCulture,
                "MachineState_{0:yyyy-MM-dd_HHmm}~{1:yyyy-MM-dd_HHmm}_{2}.md",
                start,
                end,
                SafeFilePart(hash));
            return Path.Combine(Root, fileName);
        }

        private static string BuildArtifactPath(string markdownPath, string suffix)
        {
            var dir = Path.GetDirectoryName(markdownPath) ?? Root;
            var name = Path.GetFileNameWithoutExtension(markdownPath) ?? "MachineState";
            return Path.Combine(dir, name + suffix);
        }

        private static bool IsArtifactMarkdown(string path)
        {
            var name = Path.GetFileNameWithoutExtension(path) ?? string.Empty;
            return name.EndsWith(".analysis", StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildDateLabel(DateTime? start, DateTime? end)
        {
            if (start.HasValue && end.HasValue && start.Value.Year > 1900)
            {
                return string.Format("{0:yyyy-MM-dd HH:mm} ~ {1:yyyy-MM-dd HH:mm}", start.Value, end.Value);
            }

            return "未识别时间范围";
        }

        private static string ParseHash(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            var match = Regex.Match(name, @"_([a-fA-F0-9]{8,40})$");
            return match.Success ? match.Groups[1].Value : string.Empty;
        }

        private static string SafeFilePart(string value)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = (value ?? string.Empty).Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray();
            return new string(chars);
        }

        private static string FormatFileSize(long bytes)
        {
            if (bytes < 1024)
            {
                return bytes + " B";
            }

            if (bytes < 1024 * 1024)
            {
                return (bytes / 1024d).ToString("F1") + " KB";
            }

            return (bytes / 1024d / 1024d).ToString("F1") + " MB";
        }
    }
}
