using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using EW_Assistant.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EW_Assistant.Services.MachineStates
{
    /// <summary>
    /// 调用机台状态分析 Dify Workflow，沿用报表中心的 REPORT_TASK / REPORT_DATA_JSON 入参机制。
    /// </summary>
    public class MachineStateWorkflowClient
    {
        private static readonly TimeSpan WorkflowTimeout = TimeSpan.FromMinutes(3);
        private readonly HttpClient _http;

        public MachineStateWorkflowClient(HttpClient http = null)
        {
            _http = http ?? new HttpClient { Timeout = WorkflowTimeout };
        }

        public async Task<string> GenerateMarkdownAsync(string task, string dataJson, CancellationToken token = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(task) && string.IsNullOrWhiteSpace(dataJson))
            {
                throw new ArgumentNullException("task", "机台状态分析参数为空，无法调用 Workflow。");
            }

            var cfg = ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.MachineStateKey))
            {
                throw new InvalidOperationException("LLM 地址或 MachineStateKey 未配置，请在设置中填写。");
            }

            var url = cfg.URL.TrimEnd('/') + "/workflows/run";
            var inputs = new Dictionary<string, object>();
            if (!string.IsNullOrWhiteSpace(task))
            {
                inputs["REPORT_TASK"] = task;
            }
            if (!string.IsNullOrWhiteSpace(dataJson))
            {
                inputs["REPORT_DATA_JSON"] = dataJson;
            }

            var payload = new Dictionary<string, object>
            {
                ["inputs"] = inputs,
                ["response_mode"] = "blocking",
                ["user"] = string.IsNullOrWhiteSpace(cfg.User) ? "machine-state-bot" : cfg.User
            };

            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.MachineStateKey);
                req.Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json");

                try
                {
                    using (var resp = await _http.SendAsync(req, token).ConfigureAwait(false))
                    {
                        var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            throw new InvalidOperationException("机台状态 Workflow 调用失败：HTTP " + (int)resp.StatusCode + "，" + text);
                        }

                        return NormalizeMarkdown(ExtractAnswer(text));
                    }
                }
                catch (TaskCanceledException ex) when (!token.IsCancellationRequested)
                {
                    throw new InvalidOperationException("机台状态 Workflow 调用超时。", ex);
                }
            }
        }

        private static string ExtractAnswer(string respText)
        {
            if (string.IsNullOrWhiteSpace(respText))
            {
                return string.Empty;
            }

            var root = JObject.Parse(respText);
            var data = root["data"] as JObject ?? root;
            var outputs = data["outputs"] as JObject;
            if (outputs == null)
            {
                return respText;
            }

            return outputs.Value<string>("text")
                   ?? outputs.Value<string>("output")
                   ?? outputs.ToString(Formatting.None);
        }

        private static string NormalizeMarkdown(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown))
            {
                return string.Empty;
            }

            var text = markdown.Trim();
            if (text.StartsWith("```", StringComparison.Ordinal))
            {
                var newlineIndex = text.IndexOf('\n');
                if (newlineIndex >= 0)
                {
                    text = text.Substring(newlineIndex + 1);
                }

                var lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
                if (lastFence >= 0)
                {
                    text = text.Substring(0, lastFence);
                }
            }

            return StripReasoningBlocks(text).Trim();
        }

        private static string StripReasoningBlocks(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            var cleaned = text;
            foreach (var tag in new[] { "think", "thinking", "reasoning" })
            {
                cleaned = Regex.Replace(
                    cleaned,
                    "<" + tag + @"\b[^>]*>.*?</" + tag + ">",
                    string.Empty,
                    RegexOptions.IgnoreCase | RegexOptions.Singleline);
            }

            return StripUnclosedReasoningBlock(cleaned);
        }

        private static string StripUnclosedReasoningBlock(string text)
        {
            var index = text.IndexOf("<think", StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return text;
            }

            var nextHeading = text.IndexOf("\n## ", index, StringComparison.Ordinal);
            if (nextHeading >= 0)
            {
                return (text.Substring(0, index) + text.Substring(nextHeading + 1)).Trim();
            }

            return text.Substring(0, index).Trim();
        }
    }
}
