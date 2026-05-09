// Net/DifyWorkflowClient.cs
using EW_Assistant.Diagnostics;
using EW_Assistant.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using EW_Assistant.Warnings;

namespace EW_Assistant.Net
{
    /// <summary>
    /// 面向本地 WPF 的 Dify Workflow 流式调用封装，内置并发闸门与日志记录，
    /// 支持“独占执行”与“尝试触发”两种入口，结果流向 AIAssistantView。
    /// </summary>
    public static class DifyWorkflowClient
    {
        // ====== 并发闸门（一次只跑一个问答）======
        private static readonly TimeSpan AutoWorkflowHardTimeout = TimeSpan.FromMinutes(5);
        private static readonly SemaphoreSlim _gate = new(1, 1);
        private static readonly object _currentRunSync = new object();
        private static volatile bool _isBusy = false;
        private static volatile bool _shutdownRequested = false;
        private static CancellationTokenSource _currentRunCts = null;
        private static string _currentTaskId = null;
        private static string _currentRunId = null;

        public static bool IsBusy => _isBusy;
        public static string CurrentTaskId => _currentTaskId;
        public static string CurrentRunId => _currentRunId;
        public sealed class RunHandle
        {
            public string WorkflowRunId { get; set; }
            public string TaskId { get; set; }  
            public string FinalText { get; set; }
            public bool Succeeded { get; set; }
        }

        public sealed class AutoStartAttemptResult
        {
            public bool Accepted { get; set; }
            public string RejectReason { get; set; }
            public string Message { get; set; }
        }
        /// <summary>
        /// 对外入口（单通道）：使用 ConfigService.Current.AutoURL / AutoKey 调用 workflow（streaming）。
        /// 忙则直接返回 null（不排队），仅推送大节点到信息流，完整文本由 AIAssistantView 展示。
        /// </summary>
        public static async Task<RunHandle> RunAutoAnalysisExclusiveAsync(
            EW_Assistant.Views.AIAssistantView aiView,
            string errorCode,
            string prompt,
            string machineCode,
            bool onlyMajorNodes = true,
            string autoTraceId = null,
            CancellationToken ct = default)
        {
            if (_shutdownRequested)
            {
                return null;
            }

            var cfg = EW_Assistant.Services.ConfigService.Current;
            if (string.IsNullOrWhiteSpace(cfg?.URL) || string.IsNullOrWhiteSpace(cfg?.AutoKey))
            {
                Post("AutoURL / AutoKey 未配置。", "warn");
                return null;
            }

            // 尝试立即占用闸门（不等待）
            if (!await _gate.WaitAsync(0, ct).ConfigureAwait(false))
            {
              //  Post("当前有问答正在执行，请稍后再试。", "warn");
                return null;
            }

            _isBusy = true;
            try
            {
                using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                linkedCts.CancelAfter(AutoWorkflowHardTimeout);
                RegisterCurrentRunCts(linkedCts);
                var handle = await RunWorkflowStreamingAsync(
                    baseUrl: cfg.URL + "/workflows/run",
                    apiKey: cfg.AutoKey,
                    errorCode: errorCode ?? "0",
                    prompt: prompt ?? string.Empty,
                    machineCode: machineCode ?? string.Empty,
                    aiView: aiView,
                    onlyMajorNodes: onlyMajorNodes,
                    autoTraceId: autoTraceId,
                    ct: linkedCts.Token
                ).ConfigureAwait(false);

                return handle;
            }
            finally
            {
                ClearCurrentRunCts();
                _currentTaskId = null;
                _currentRunId = null;
                _isBusy = false;
                _gate.Release();
            }
        }

        /// <summary>
        /// 立刻返回：尝试启动一次后台 AI 自动分析（独占闸门）。
        /// true=已受理并在后台执行；false=繁忙或配置不完整；AUTO 可不绑定聊天页接收器。
        /// </summary>
        public static AutoStartAttemptResult TryStartAutoAnalysisNow(
            EW_Assistant.Views.AIAssistantView aiView,
            string errorCode,
            string prompt,
            string machineCode,
            bool onlyMajorNodes = true,
            string autoTraceId = null)
        {
            if (_shutdownRequested)
            {
                return new AutoStartAttemptResult
                {
                    Accepted = false,
                    RejectReason = "shutting_down",
                    Message = "程序正在退出，已拒绝新的 AUTO 分析。"
                };
            }

            var cfg = EW_Assistant.Services.ConfigService.Current;
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.AutoKey))
            {
                Post("AutoURL / AutoKey 未配置。", "warn");
                return new AutoStartAttemptResult
                {
                    Accepted = false,
                    RejectReason = "invalid_config",
                    Message = "AutoURL / AutoKey 未配置。"
                };
            }

            // 无等待占闸门：一次只能跑一个
            if (!_gate.Wait(0))
            {
                return new AutoStartAttemptResult
                {
                    Accepted = false,
                    RejectReason = "busy_running",
                    Message = "当前已有任务执行中。"
                };
            }

            _isBusy = true;

            // 后台跑（不阻塞调用方）
            Task.Run(async () =>
            {
                using var timeoutCts = new CancellationTokenSource(AutoWorkflowHardTimeout);
                try
                {
                    RegisterCurrentRunCts(timeoutCts);
                    await RunWorkflowStreamingAsync(
                        baseUrl: cfg.URL + "/workflows/run",
                        apiKey: cfg.AutoKey,
                        errorCode: string.IsNullOrWhiteSpace(errorCode) ? "0" : errorCode,
                        prompt: prompt ?? string.Empty,
                        machineCode: machineCode ?? string.Empty,
                        aiView: aiView,                 // 可为 null，内部已判空
                        onlyMajorNodes: onlyMajorNodes,
                        autoTraceId: autoTraceId,
                        ct: timeoutCts.Token
                    ).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    var timeoutMessage = _shutdownRequested
                        ? "AUTO 分析已因程序退出取消。"
                        : "AUTO 分析超时，已在 " + FormatElapsed(AutoWorkflowHardTimeout) + " 后中止。";
                    AutoClearAlarmAudit.MarkWorkflowDispatchFailed(autoTraceId, timeoutMessage);
                    MainWindow.NotifyAutoDispatchFailed(autoTraceId, timeoutMessage);
                    Post(timeoutMessage, "warn");
                    WriteLog(timeoutMessage);
                }
                catch (Exception ex)
                {
                    AutoClearAlarmAudit.MarkWorkflowDispatchFailed(autoTraceId, "后台执行异常: " + ex.Message);
                    MainWindow.NotifyAutoDispatchFailed(autoTraceId, ex.Message);
                    Post("后台执行异常：" + ex.Message, "warn");
                }
                finally
                {
                    ClearCurrentRunCts();
                    _currentTaskId = null;
                    _currentRunId = null;
                    _isBusy = false;
                    try { _gate.Release(); } catch { }
                }
            });

            return new AutoStartAttemptResult
            {
                Accepted = true,
                RejectReason = string.Empty,
                Message = "accepted"
            };
        }

        public static void RequestShutdown()
        {
            _shutdownRequested = true;

            CancellationTokenSource cts;
            lock (_currentRunSync)
            {
                cts = _currentRunCts;
            }

            try { cts?.Cancel(); } catch { }

            if (!string.IsNullOrWhiteSpace(_currentTaskId))
            {
                _ = StopCurrentAsyncAuto();
            }
        }

        private static void RegisterCurrentRunCts(CancellationTokenSource cts)
        {
            if (cts == null)
                return;

            lock (_currentRunSync)
            {
                _currentRunCts = cts;
            }

            if (_shutdownRequested)
            {
                try { cts.Cancel(); } catch { }
            }
        }

        private static void ClearCurrentRunCts()
        {
            lock (_currentRunSync)
            {
                _currentRunCts = null;
            }
        }

        /// <summary>
        /// 流式运行（SSE）。只把“大节点”推到信息流；最终文本推到 AIAssistantView。
        /// </summary>
        public static async Task<RunHandle> RunWorkflowStreamingAsync(
            string baseUrl,
            string apiKey,
            string errorCode,
            string prompt,           // ErrorDesc
            string machineCode,
            EW_Assistant.Views.AIAssistantView aiView,
            bool onlyMajorNodes = true,           // 只上报大节点
            string autoTraceId = null,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            var effectiveMachineCode = ResolveMachineCode(machineCode);

            var handle = new RunHandle();
            var stopwatch = Stopwatch.StartNew();

            try
            {
                WriteLog(prompt);

                var ioInput = string.Empty;
                var alarmContext = string.Empty;
                BuildAlarmContext(prompt, out ioInput, out alarmContext);
                var triggerLog = BuildAutoTriggerLog(effectiveMachineCode, prompt);
                if (!string.IsNullOrWhiteSpace(triggerLog))
                {
                    Post(triggerLog, "error");
                }

                var body = new
                {
                    inputs = new
                    {
                        ErrorCode = errorCode,
                        ErrorDesc = prompt,
                        machineCode = effectiveMachineCode,
                        IOInput = ioInput,
                        alarm_context = alarmContext
                    },
                    response_mode = "streaming",
                    user = ResolveUser()
                };
                var json = JsonConvert.SerializeObject(body);

                using var client = new HttpClient { Timeout = AutoWorkflowHardTimeout };
                var req = new HttpRequestMessage(HttpMethod.Post, baseUrl);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");

                using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    var err = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    handle.FinalText = $"HTTP {(int)resp.StatusCode}: {err}";
                    AutoClearAlarmAudit.MarkWorkflowDispatchFailed(autoTraceId, handle.FinalText);
                    MainWindow.NotifyAutoDispatchFailed(autoTraceId, handle.FinalText);
                    Post(string.IsNullOrWhiteSpace(handle.FinalText) ? "执行失败" : handle.FinalText, "error");
                    return handle;
                }

                string runId = null;
                string taskId = null;
                string finalText = null;

                using var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var reader = new StreamReader(stream, Encoding.UTF8);

                var evtBuf = new StringBuilder();

                while (!reader.EndOfStream)
                {
                    ct.ThrowIfCancellationRequested();

                    var line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (line == null) break;

                    // 仅处理以 data: 开头的行，其他忽略
                    if (line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                    {
                        evtBuf.Append(line.Substring(5).TrimStart());
                    }
                    else if (string.IsNullOrWhiteSpace(line))
                    {
                        // 一个事件结束
                        if (evtBuf.Length == 0) continue;

                        var one = evtBuf.ToString();
                        evtBuf.Clear();

                        JObject evt;
                        try { evt = JObject.Parse(one); }
                        catch { continue; }

                        var type = (string)evt["event"];
                        var d = evt["data"] as JObject;

                        switch (type)
                        {
                            case "workflow_started":
                            {
                                runId = d?["id"]?.ToString();
                                handle.WorkflowRunId = evt.Value<string>("workflow_run_id") ?? runId;
                                taskId = evt.Value<string>("task_id");
                                handle.TaskId = taskId;
                                _currentRunId = handle.WorkflowRunId;
                                _currentTaskId = handle.TaskId;
                                AutoClearAlarmAudit.MarkWorkflowStarted(autoTraceId, handle.WorkflowRunId, handle.TaskId);
                                MainWindow.NotifyAutoWorkflowStarted(autoTraceId, handle.WorkflowRunId, handle.TaskId);
                                break;
                            }

                            case "node_started":
                                {
                                    AutoClearAlarmAudit.RecordWorkflowNodeStarted(autoTraceId, d);
                                    TryMarkClearMachineAlarmsNode(autoTraceId, "node_started", d);
                                    if (!ShouldReportNode(d, onlyMajorNodes)) break;
                                    var title = d?["title"]?.ToString() ?? "未命名节点";
                                    var nodeType = d?["node_type"]?.ToString() ?? string.Empty;
                                    MainWindow.NotifyAutoNodeStarted(autoTraceId, title, nodeType);
                                    break;
                                }

                            case "text_chunk":
                            case "text_delta":
                                // 你不需要中途显示文本，所以这里不处理
                                break;

                            case "node_finished":
                                {
                                    TryMarkClearMachineAlarmsNode(autoTraceId, "node_finished", d);
                                    // 仅把明确的输出节点当作候选最终文本，避免中间 LLM 节点抢占最终结果。
                                    var nodeType = d?["node_type"]?.ToString()?.ToLowerInvariant() ?? "";
                                    var title = d?["title"]?.ToString() ?? "";
                                    double? elapsedSeconds = null;
                                    if (double.TryParse(d?["elapsed_time"]?.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedElapsed))
                                    {
                                        elapsedSeconds = parsedElapsed;
                                    }

                                    AutoClearAlarmAudit.RecordWorkflowNodeFinished(autoTraceId, d, elapsedSeconds);

                                    var isTextNode = nodeType is "output" or "end"
                                                     || title.Contains("结束")
                                                     || title.Contains("输出");
                                    var previewText = isTextNode ? ExtractText(d?["outputs"], textOnly: true) : null;

                                    if (isTextNode && string.IsNullOrEmpty(finalText))
                                    {
                                        var outText = previewText;
                                        // 过滤掉过短/无意义内容（如 "0"）
                                        if (!string.IsNullOrWhiteSpace(outText) && outText.Trim().Length >= 2)
                                            finalText = outText;
                                    }

                                    if (ShouldReportNode(d, onlyMajorNodes))
                                    {
                                        MainWindow.NotifyAutoNodeFinished(autoTraceId, title, nodeType, elapsedSeconds, previewText);
                                    }
                                }
                                break;

                            case "workflow_finished":
                                {
                                    var status = d?["status"]?.ToString() ?? "succeeded";
                                    handle.Succeeded = string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase);

                                    var outputs = d?["outputs"];
                                    // workflow_finished 的 outputs 才是最终事实来源；若存在有效输出，应覆盖前面缓存。
                                    var workflowFinalText = DifyOutputSanitizer.ExtractVisibleText(outputs, "text", "answer", "result", "output", "message");
                                    if (!string.IsNullOrWhiteSpace(workflowFinalText))
                                    {
                                        finalText = DifyOutputSanitizer.Clean(workflowFinalText);
                                    }

                                    handle.FinalText = DifyOutputSanitizer.Clean(finalText);

                                    if (aiView != null)
                                        Ui(() => aiView.AddBotMarkdownFinal(string.IsNullOrWhiteSpace(handle.FinalText)
                                            ? "*（无文本输出）*" : handle.FinalText));

                                    Post(handle.Succeeded
                                            ? "结果已返回"
                                            : (string.IsNullOrWhiteSpace(handle.FinalText) ? "执行失败" : handle.FinalText),
                                        handle.Succeeded ? "ok" : "warn");
                                    WriteLog(handle.FinalText);
                                    AutoClearAlarmAudit.MarkWorkflowFinished(autoTraceId, handle.Succeeded, handle.FinalText);
                                    MainWindow.NotifyAutoWorkflowFinished(autoTraceId, handle.Succeeded, handle.FinalText);
                                }
                                break;

                            case "tts_message":
                            case "tts_message_end":
                            case "ping":
                            default:
                                // 忽略
                                break;
                        }
                    }
                }

                return handle;
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested || stopwatch.Elapsed >= AutoWorkflowHardTimeout - TimeSpan.FromSeconds(1))
            {
                handle.FinalText = "AUTO 分析超时，已在 " + FormatElapsed(AutoWorkflowHardTimeout) + " 后中止。";
                AutoClearAlarmAudit.MarkWorkflowDispatchFailed(autoTraceId, handle.FinalText);
                MainWindow.NotifyAutoDispatchFailed(autoTraceId, handle.FinalText);
                Post(handle.FinalText, "warn");
                WriteLog(handle.FinalText);
                return handle;
            }
            catch (OperationCanceledException)
            {
                handle.FinalText = "AUTO 分析已取消。";
                AutoClearAlarmAudit.MarkWorkflowDispatchFailed(autoTraceId, handle.FinalText);
                MainWindow.NotifyAutoDispatchFailed(autoTraceId, handle.FinalText);
                Post(handle.FinalText, "warn");
                WriteLog(handle.FinalText);
                return handle;
            }
        }
        private static readonly object s_autoLogLock = new object();
        public static void WriteLog(string str)
        {
            var folderPath = @"D:\Data\AiLog\Auto";
            Directory.CreateDirectory(folderPath);
            var path = Path.Combine(folderPath, DateTime.Now.ToString("yyyy-MM-dd") + ".txt");

            try
            {
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]     {str}"
                           .Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

                lock (s_autoLogLock)
                {
                    using var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
                    if (fs.Length == 0)
                    {
                        var bom = Encoding.UTF8.GetPreamble();
                        if (bom.Length > 0) fs.Write(bom, 0, bom.Length);
                    }

                    fs.Seek(0, SeekOrigin.End);
                    using var writer = new StreamWriter(fs, new UTF8Encoding(false)); // 追加时不再写 BOM
                    writer.WriteLine(line);
                    writer.Flush();
                }

                LogRetentionPolicy.TryCleanupFiles(
                    folderPath,
                    "*.txt",
                    SearchOption.TopDirectoryOnly,
                    TimeSpan.FromDays(30));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// （可选）停止当前流式任务：POST /workflows/tasks/:task_id/stop
        /// </summary>
        public static async Task<bool> StopCurrentAsyncAuto()
        {
            try
            {
                var taskId = _currentTaskId;
                if (string.IsNullOrEmpty(taskId)) return false;

                var cfg = ConfigService.Current;
                if (cfg == null || string.IsNullOrWhiteSpace(cfg.URL) || string.IsNullOrWhiteSpace(cfg.AutoKey))
                    return false;

                var baseUrl = cfg.URL.TrimEnd('/');
                var url = $"{baseUrl}/workflows/tasks/{taskId}/stop";
                using var client = new HttpClient();
                using var req = new HttpRequestMessage(HttpMethod.Post, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.AutoKey);
                req.Content = new StringContent(JsonConvert.SerializeObject(new { user = ResolveUser() }), Encoding.UTF8, "application/json");

                using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                using var resp = await client.SendAsync(req, stopCts.Token).ConfigureAwait(false);
                var ok = resp.IsSuccessStatusCode;
                if (ok) Post("⏹ 已请求停止当前任务", "warn");
                return ok;
            }
            catch (Exception ex)
            {
                WriteLog("停止当前 AUTO 任务失败：" + ex.Message);
                return false;
            }
        }
        // 本地函数
        static bool ShouldReportNode(JObject data, bool onlyMajor)
        {
            if (data == null) return false;
            if (!onlyMajor) return true;

            var nodeType = data.Value<string>("node_type")?.ToLowerInvariant() ?? "";
            var title = data.Value<string>("title") ?? "";

            if (nodeType is "start" or "end" or "llm" or "if_else" or "agent" or "output")
                return true;

            if (title.Contains("LLM") ||
                title.Contains("条件") || title.Contains("Agent") ||
                title.Contains("开始") || title.Contains("结束") || title.Contains("输出"))
                return true;

            return false;
        }

        static string ExtractText(JToken token, bool textOnly = true)
        {
            if (token == null || token.Type == JTokenType.Null) return null;

            // 只要纯文本：数值/布尔一律忽略（避免 "0"）
            if (textOnly)
            {
                if (token.Type is JTokenType.Integer or JTokenType.Float or JTokenType.Boolean)
                    return null;
            }

            if (token.Type == JTokenType.String) return DifyOutputSanitizer.Clean(token.ToString());

            if (token is JObject obj)
            {
                // 常见键优先
                foreach (var k in new[] { "text", "answer", "result", "output", "message", "output_text" })
                    if (obj.TryGetValue(k, out var v))
                    {
                        var s = ExtractText(v, textOnly);
                        if (!string.IsNullOrWhiteSpace(s)) return s;
                    }

                // 任意字符串字段
                foreach (var p in obj.Properties())
                {
                    if (DifyOutputSanitizer.IsReasoningFieldName(p.Name))
                        continue;

                    if (p.Value.Type == JTokenType.String)
                        return DifyOutputSanitizer.Clean(p.Value.ToString());
                }

                // 兜底：允许返回紧凑 JSON（仅当 textOnly=false）
                return textOnly ? null : DifyOutputSanitizer.CleanToken(obj);
            }

            if (token is JArray arr)
            {
                foreach (var it in arr)
                {
                    var s = ExtractText(it, textOnly);
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
                return null;
            }

            // 允许在兜底阶段把数字也转成字符串
            return textOnly ? null : DifyOutputSanitizer.Clean(token.ToString());
        }


        static void Post(string text, string level) =>
            Ui(() => MainWindow.PostProgramInfo(text, level));

        static void Ui(Action action)
        {
            try
            {
                var disp = Application.Current?.Dispatcher;
                if (disp == null || disp.CheckAccess()) action();
                else disp.Invoke(action);
            }
            catch { }
        }

        private static void BuildAlarmContext(string errorDesc, out string ioInput, out string alarmContext)
        {
            ioInput = string.Empty;
            alarmContext = string.Empty;

            if (string.IsNullOrWhiteSpace(errorDesc))
            {
                return;
            }

            EnsureAlarmKnowledgeLoaded();

            if (!AlarmIoKnowledgeRepository.TryMatchByErrorDesc(errorDesc, out var item) || item == null)
            {
                return;
            }

            var doList = item.DoList ?? Array.Empty<string>();
            var cleanDoList = doList
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToArray();

            ioInput = cleanDoList.Length > 0 ? string.Join(",", cleanDoList) : string.Empty;

            var ctx = new
            {
                alarm_code = item.AlarmCode ?? string.Empty,
                alarm_name = item.AlarmName ?? string.Empty,
                goal = item.Goal ?? string.Empty,
                do_list = cleanDoList,
                di_list = item.DiList ?? Array.Empty<string>(),
                io_meaning = item.IoMeaning ?? string.Empty,
                expectation = item.Expectation ?? string.Empty
            };
            alarmContext = JsonConvert.SerializeObject(ctx, Formatting.None);
        }

        private static void EnsureAlarmKnowledgeLoaded()
        {
            if (AlarmIoKnowledgeRepository.Count > 0)
            {
                return;
            }

            var ioMapPath = ConfigService.Current?.IoMapCsvPath;
            if (string.IsNullOrWhiteSpace(ioMapPath))
            {
                return;
            }

            AlarmIoKnowledgeRepository.TryLoadFromIoMapPath(ioMapPath, out _);
        }

        private static string FormatElapsed(TimeSpan elapsed)
        {
            var totalSeconds = Math.Max(0, elapsed.TotalSeconds);
            if (totalSeconds >= 60)
            {
                var minutes = Math.Floor(totalSeconds / 60d);
                var seconds = totalSeconds - (minutes * 60d);
                return string.Format(CultureInfo.InvariantCulture, "{0}分{1:0.000}秒", minutes, seconds);
            }

            return string.Format(CultureInfo.InvariantCulture, "{0:0.000}秒", totalSeconds);
        }

        private static string FormatDisplayId(string value)
        {
            var text = value?.Trim() ?? string.Empty;
            if (text.Length <= 12)
            {
                return string.IsNullOrWhiteSpace(text) ? "空" : text;
            }

            return text.Substring(0, 12) + "...";
        }

        private static string ResolveMachineCode(string incomingMachineCode)
        {
            _ = incomingMachineCode; // 保留参数仅为兼容既有调用方
            var configuredMachine = ConfigService.Current?.MachineCode;
            return string.IsNullOrWhiteSpace(configuredMachine) ? string.Empty : configuredMachine.Trim();
        }

        private static string ResolveUser()
        {
            var configuredUser = ConfigService.Current?.User;
            return string.IsNullOrWhiteSpace(configuredUser) ? Environment.MachineName : configuredUser.Trim();
        }

        private static string BuildAutoTriggerLog(string machineCode, string errorDesc)
        {
            var safeMachine = FormatLogValue(machineCode);
            var safeDesc = FormatLogValue(errorDesc);

            return string.Format(
                "⚡ AUTO触发：machineCode={0}。捕获到机台报警：报警代码为：{1}，进入AI分析流程。",
                safeMachine,
                safeDesc
            );
        }

        private static string FormatLogValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "空" : value;
        }

        private static void TryMarkClearMachineAlarmsNode(string autoTraceId, string source, JObject data)
        {
            if (string.IsNullOrWhiteSpace(autoTraceId) || data == null)
            {
                return;
            }

            if (!ContainsClearMachineAlarmsSignature(data))
            {
                return;
            }

            var detail = new
            {
                source,
                nodeType = data.Value<string>("node_type"),
                title = data.Value<string>("title"),
                raw = DifyOutputSanitizer.CleanToken(data)
            };
            AutoClearAlarmAudit.MarkClearMachineAlarmsDetectedInWorkflow(
                autoTraceId,
                source,
                JsonConvert.SerializeObject(detail, Formatting.None));
        }

        private static bool ContainsClearMachineAlarmsSignature(JObject data)
        {
            if (data == null)
            {
                return false;
            }

            var nodeType = data.Value<string>("node_type") ?? string.Empty;
            var title = data.Value<string>("title") ?? string.Empty;
            var raw = data.ToString(Formatting.None);

            if (raw.IndexOf("ClearMachineAlarms", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (!string.Equals(nodeType, "tool", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return title.IndexOf("清除报警", StringComparison.OrdinalIgnoreCase) >= 0
                   || title.IndexOf("报警消除", StringComparison.OrdinalIgnoreCase) >= 0
                   || raw.IndexOf("清除报警", StringComparison.OrdinalIgnoreCase) >= 0
                   || raw.IndexOf("报警消除", StringComparison.OrdinalIgnoreCase) >= 0;
        }

    }
}
