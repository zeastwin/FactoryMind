using EW_Assistant.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EW_Assistant.Services.Processes
{
    /// <summary>
    /// 调用 B2B 工艺分析 Dify Workflow，输入固定为 PROCESS_TASK / PROCESS_DATA_JSON。
    /// </summary>
    public sealed class ProcessAnalysisWorkflowClient
    {
        private static readonly TimeSpan WorkflowTimeout = TimeSpan.FromMinutes(5);
        private const int DifyProcessDataJsonHardLimit = 16384;
        private readonly HttpClient _http;

        public ProcessAnalysisWorkflowClient(HttpClient http = null)
        {
            _http = http ?? new HttpClient { Timeout = WorkflowTimeout };
        }

        public async Task<string> GenerateMarkdownAsync(
            string processTask,
            string processDataJson,
            CancellationToken token = default(CancellationToken))
        {
            return await RunWorkflowTextAsync(processTask, processDataJson, token).ConfigureAwait(false);
        }

        public async Task<string> GenerateInsightTextAsync(
            string processTask,
            string processDataJson,
            CancellationToken token = default(CancellationToken))
        {
            return await RunWorkflowTextAsync(processTask, processDataJson, token).ConfigureAwait(false);
        }

        public async Task<string> GenerateAnomalyDiagnosisAsync(
            string processTask,
            string processDataJson,
            CancellationToken token = default(CancellationToken))
        {
            return await RunWorkflowTextAsync(processTask, processDataJson, token).ConfigureAwait(false);
        }

        private async Task<string> RunWorkflowTextAsync(
            string processTask,
            string processDataJson,
            CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(processTask) && string.IsNullOrWhiteSpace(processDataJson))
                throw new ArgumentNullException(nameof(processTask), "工艺分析参数为空，无法调用 Workflow。");

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.ProcessAnalysisKey))
                throw new InvalidOperationException("LLM 地址或 ProcessAnalysisKey 未配置，请在设置中填写。");

            if (!string.IsNullOrWhiteSpace(processDataJson)
                && processDataJson.Length >= DifyProcessDataJsonHardLimit)
            {
                throw new InvalidOperationException("PROCESS_DATA_JSON 已超过 Dify 字段上限，当前长度 "
                    + processDataJson.Length
                    + "，上限 "
                    + DifyProcessDataJsonHardLimit
                    + "。请继续缩小工艺分析事实包。");
            }

            var url = cfg.URL.TrimEnd('/') + "/workflows/run";
            var inputs = new Dictionary<string, object>();
            if (!string.IsNullOrWhiteSpace(processTask))
                inputs["PROCESS_TASK"] = processTask;
            if (!string.IsNullOrWhiteSpace(processDataJson))
                inputs["PROCESS_DATA_JSON"] = processDataJson;

            var payload = new Dictionary<string, object>
            {
                ["inputs"] = inputs,
                ["response_mode"] = "blocking",
                ["user"] = string.IsNullOrWhiteSpace(cfg.User) ? "process-analysis-bot" : cfg.User
            };

            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ProcessAnalysisKey);
                req.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");

                try
                {
                    using (var resp = await _http.SendAsync(req, token).ConfigureAwait(false))
                    {
                        var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                            throw new InvalidOperationException("工艺分析 Workflow 调用失败：HTTP " + (int)resp.StatusCode + "，" + text);

                        return NormalizeMarkdown(ExtractAnswer(text));
                    }
                }
                catch (TaskCanceledException ex) when (!token.IsCancellationRequested)
                {
                    throw new InvalidOperationException("工艺分析 Workflow 调用超时。", ex);
                }
            }
        }

        private static string ExtractAnswer(string respText)
        {
            if (string.IsNullOrWhiteSpace(respText))
                return string.Empty;

            var root = JObject.Parse(respText);
            var data = root["data"] as JObject ?? root;
            var outputs = data["outputs"] as JObject;
            if (outputs == null)
                return respText;

            return DifyOutputSanitizer.ExtractVisibleText(outputs, "answer_md", "text", "output", "answer", "result");
        }

        private static string NormalizeMarkdown(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown))
                return string.Empty;

            var text = markdown.Trim();
            if (text.StartsWith("```", StringComparison.Ordinal))
            {
                var newlineIndex = text.IndexOf('\n');
                if (newlineIndex >= 0)
                    text = text.Substring(newlineIndex + 1);

                var lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
                if (lastFence >= 0)
                    text = text.Substring(0, lastFence);
            }

            return DifyOutputSanitizer.Clean(text);
        }
    }
}
