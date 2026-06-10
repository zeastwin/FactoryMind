using EW_Assistant.Diagnostics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessAnalysisQaLogService
    {
        private static readonly object WriteLock = new object();
        private static readonly TimeSpan Retention = TimeSpan.FromDays(30);
        private const string LogRoot = @"D:\Data\AiLog\ProcessAnalysisQA";

        public ProcessAnalysisQaTrace Start(
            string callType,
            string target,
            int runVersion,
            string processTask,
            string processDataJson)
        {
            return new ProcessAnalysisQaTrace(
                callType,
                target,
                runVersion,
                processTask,
                processDataJson);
        }

        internal static void Write(ProcessAnalysisQaTrace trace, string status, string output, string cleanedOutput, Exception error)
        {
            if (trace == null)
                return;

            try
            {
                var now = DateTime.Now;
                var day = now.ToString("yyyy-MM-dd");
                var dir = Path.Combine(LogRoot, day);
                Directory.CreateDirectory(dir);

                var fileName = now.ToString("yyyyMMdd-HHmmssfff")
                    + "-"
                    + SafeFileName(trace.CallType)
                    + "-"
                    + SafeFileName(trace.Target)
                    + "-"
                    + trace.RequestId
                    + ".json";
                var detailPath = Path.Combine(dir, fileName);
                var reviewPack = BuildManualReviewPack(trace.ProcessDataJson, output, cleanedOutput);

                var detail = new JObject
                {
                    ["schema_version"] = "process_analysis_qa_v1",
                    ["request_id"] = trace.RequestId,
                    ["created_at"] = trace.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                    ["finished_at"] = now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                    ["status"] = status ?? string.Empty,
                    ["call_type"] = trace.CallType ?? string.Empty,
                    ["target"] = trace.Target ?? string.Empty,
                    ["run_version"] = trace.RunVersion,
                    ["elapsed_ms"] = trace.ElapsedMilliseconds,
                    ["input"] = new JObject
                    {
                        ["process_task_length"] = (trace.ProcessTask ?? string.Empty).Length,
                        ["process_data_json_length"] = (trace.ProcessDataJson ?? string.Empty).Length,
                        ["process_task"] = trace.ProcessTask ?? string.Empty,
                        ["process_data_json"] = TryParseJson(trace.ProcessDataJson) ?? new JValue(trace.ProcessDataJson ?? string.Empty)
                    },
                    ["output"] = new JObject
                    {
                        ["raw_text_length"] = (output ?? string.Empty).Length,
                        ["cleaned_text_length"] = (cleanedOutput ?? string.Empty).Length,
                        ["raw_text"] = output ?? string.Empty,
                        ["cleaned_text"] = cleanedOutput ?? string.Empty
                    },
                    ["manual_review"] = reviewPack
                };

                if (error != null)
                {
                    detail["error"] = new JObject
                    {
                        ["type"] = error.GetType().FullName,
                        ["message"] = error.Message ?? string.Empty,
                        ["detail"] = error.ToString()
                    };
                }

                var summary = new JObject
                {
                    ["time"] = now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                    ["request_id"] = trace.RequestId,
                    ["status"] = status ?? string.Empty,
                    ["call_type"] = trace.CallType ?? string.Empty,
                    ["target"] = trace.Target ?? string.Empty,
                    ["run_version"] = trace.RunVersion,
                    ["elapsed_ms"] = trace.ElapsedMilliseconds,
                    ["input_chars"] = (trace.ProcessDataJson ?? string.Empty).Length,
                    ["output_chars"] = (cleanedOutput ?? output ?? string.Empty).Length,
                    ["context_factors"] = reviewPack["factor_context_names"],
                    ["evidence_factors"] = reviewPack["factor_evidence_names"],
                    ["output_factor_mentions"] = reviewPack["output_factor_mentions"],
                    ["detail_path"] = detailPath
                };

                lock (WriteLock)
                {
                    File.WriteAllText(detailPath, detail.ToString(Formatting.Indented), new UTF8Encoding(false));
                    File.AppendAllText(
                        Path.Combine(LogRoot, day + ".jsonl"),
                        summary.ToString(Formatting.None) + Environment.NewLine,
                        new UTF8Encoding(false));
                }

                LogRetentionPolicy.TryCleanupFiles(
                    LogRoot,
                    "*.jsonl",
                    SearchOption.TopDirectoryOnly,
                    Retention);
                LogRetentionPolicy.TryCleanupFiles(
                    LogRoot,
                    "*.json",
                    SearchOption.AllDirectories,
                    Retention);
            }
            catch
            {
                // QA 日志不能影响主流程。
            }
        }

        private static JObject BuildManualReviewPack(string processDataJson, string output, string cleanedOutput)
        {
            var root = TryParseJson(processDataJson) as JObject;
            var contextFactors = ExtractPackFactors(root, "factor_context_pack", "related_factor_context_pack");
            var evidenceFactors = ExtractPackFactors(root, "factor_evidence_pack", "key_factor_evidence");
            var decisionFactors = ExtractDecisionMatrixFactors(root, false);
            var decisionFactorsWithEvidence = ExtractDecisionMatrixFactors(root, true);
            var allFactors = contextFactors
                .Concat(evidenceFactors)
                .Concat(decisionFactors)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();
            var visibleOutput = string.IsNullOrWhiteSpace(cleanedOutput) ? output : cleanedOutput;
            var mentioned = allFactors
                .Where(f => ContainsText(visibleOutput, f))
                .ToList();

            return new JObject
            {
                ["note"] = "仅供人工复盘，不包含自动质量评分。",
                ["schema_version"] = root?["schema_version"]?.ToString() ?? string.Empty,
                ["module"] = root?.SelectToken("module_focus.module")?.ToString() ?? string.Empty,
                ["detail_title"] = root?.SelectToken("detail_focus.title")?.ToString() ?? string.Empty,
                ["factor_context_names"] = JToken.FromObject(contextFactors),
                ["factor_evidence_names"] = JToken.FromObject(evidenceFactors),
                ["factor_decision_names"] = JToken.FromObject(decisionFactors),
                ["factor_decision_with_evidence_names"] = JToken.FromObject(decisionFactorsWithEvidence),
                ["output_factor_mentions"] = JToken.FromObject(mentioned),
                ["evidence_factors_not_mentioned"] = JToken.FromObject(
                    evidenceFactors
                        .Where(f => !mentioned.Contains(f, StringComparer.OrdinalIgnoreCase))
                        .ToList()),
                ["input_sections"] = JToken.FromObject(CollectTopLevelSections(root))
            };
        }

        private static IList<string> ExtractDecisionMatrixFactors(JObject root, bool requireEvidence)
        {
            var result = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            if (root == null)
                return result.ToList();

            foreach (var matrix in root.DescendantsAndSelf()
                .OfType<JProperty>()
                .Where(x => string.Equals(x.Name, "factor_decision_matrix", StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Value)
                .OfType<JArray>())
            {
                foreach (var item in matrix.OfType<JObject>())
                {
                    if (requireEvidence && !IsTruthy(item["has_current_evidence"]))
                        continue;

                    var factor = item["factor"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(factor))
                        result.Add(factor.Trim());
                }
            }

            return result.ToList();
        }

        private static bool IsTruthy(JToken token)
        {
            if (token == null)
                return false;

            if (token.Type == JTokenType.Boolean)
                return token.Value<bool>();

            var text = token.ToString();
            return string.Equals(text, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "yes", StringComparison.OrdinalIgnoreCase);
        }

        private static IList<string> ExtractPackFactors(JObject root, params string[] packNames)
        {
            var result = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            if (root == null || packNames == null || packNames.Length == 0)
                return result.ToList();

            CollectPackFactors(root, new HashSet<string>(packNames, StringComparer.OrdinalIgnoreCase), result);
            return result.ToList();
        }

        private static void CollectPackFactors(JToken token, ISet<string> packNames, ISet<string> result)
        {
            if (token == null)
                return;

            var obj = token as JObject;
            if (obj != null)
            {
                foreach (var property in obj.Properties())
                {
                    if (packNames.Contains(property.Name))
                    {
                        CollectFactorNames(property.Value, result);
                        continue;
                    }

                    CollectPackFactors(property.Value, packNames, result);
                }
            }
            else
            {
                foreach (var child in token.Children())
                    CollectPackFactors(child, packNames, result);
            }
        }

        private static void CollectFactorNames(JToken token, ISet<string> result)
        {
            if (token == null)
                return;

            var obj = token as JObject;
            if (obj != null)
            {
                var factor = obj["factor"]?.ToString();
                if (!string.IsNullOrWhiteSpace(factor))
                    result.Add(factor.Trim());

                foreach (var child in obj.Properties().Select(x => x.Value))
                    CollectFactorNames(child, result);
                return;
            }

            foreach (var child in token.Children())
                CollectFactorNames(child, result);
        }

        private static IList<string> CollectTopLevelSections(JObject root)
        {
            if (root == null)
                return new List<string>();

            return root.Properties()
                .Select(x => x.Name)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();
        }

        private static JToken TryParseJson(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;

            try
            {
                return JToken.Parse(text);
            }
            catch
            {
                return null;
            }
        }

        private static bool ContainsText(string text, string value)
        {
            return !string.IsNullOrWhiteSpace(text)
                && !string.IsNullOrWhiteSpace(value)
                && text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string SafeFileName(string text)
        {
            var value = Regex.Replace(text ?? string.Empty, @"[^\w\u4e00-\u9fa5.-]+", "-").Trim('-');
            if (string.IsNullOrWhiteSpace(value))
                value = "ai";
            return value.Length > 48 ? value.Substring(0, 48).Trim('-') : value;
        }
    }

    public sealed class ProcessAnalysisQaTrace
    {
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private bool _written;

        internal ProcessAnalysisQaTrace(
            string callType,
            string target,
            int runVersion,
            string processTask,
            string processDataJson)
        {
            RequestId = Guid.NewGuid().ToString("N").Substring(0, 12);
            CreatedAt = DateTime.Now;
            CallType = callType ?? string.Empty;
            Target = target ?? string.Empty;
            RunVersion = runVersion;
            ProcessTask = processTask ?? string.Empty;
            ProcessDataJson = processDataJson ?? string.Empty;
        }

        public string RequestId { get; }
        public DateTime CreatedAt { get; }
        public string CallType { get; }
        public string Target { get; }
        public int RunVersion { get; }
        public string ProcessTask { get; }
        public string ProcessDataJson { get; }
        public long ElapsedMilliseconds => _watch.ElapsedMilliseconds;

        public void Complete(string output, string cleanedOutput = null)
        {
            WriteOnce("success", output, cleanedOutput, null);
        }

        public void Fail(Exception error, string output = null, string cleanedOutput = null)
        {
            WriteOnce("failed", output, cleanedOutput, error);
        }

        private void WriteOnce(string status, string output, string cleanedOutput, Exception error)
        {
            if (_written)
                return;

            _written = true;
            _watch.Stop();
            ProcessAnalysisQaLogService.Write(this, status, output, cleanedOutput, error);
        }
    }
}
