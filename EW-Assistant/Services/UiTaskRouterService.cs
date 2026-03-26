using EW_Assistant.Settings;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EW_Assistant.Services
{
    /// <summary>
    /// 本地任务路由层：先调用 Brain workflow，再根据结果路由到具体 Executor workflow。
    /// </summary>
    public sealed class UiTaskRouterService
    {
        private static readonly Lazy<UiTaskRouterService> s_lazy =
            new Lazy<UiTaskRouterService>(() => new UiTaskRouterService());
        private static readonly object s_logLock = new object();

        private readonly BrainWorkflowService _brainWorkflowService = new BrainWorkflowService();
        private readonly ExecutorRegistryService _executorRegistryService = new ExecutorRegistryService();

        public static UiTaskRouterService Instance => s_lazy.Value;

        private UiTaskRouterService() { }

        public async Task<UiTaskRouteResult> RunStreamingAsync(
            UiTaskRouteRequest request,
            Func<UiTaskRouteDispatchInfo, Task> onDispatch = null,
            Func<UiCoarseVisionWorkflowStreamEvent, Task> onExecutorEvent = null,
            CancellationToken ct = default)
        {
            if (!AgentAutomationService.ModuleEnabled)
                throw new InvalidOperationException("智能体控制模块已冻结。");
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.Goal))
                throw new InvalidOperationException("请先填写目标。");
            if (string.IsNullOrWhiteSpace(request.BrainWorkflowId))
                throw new InvalidOperationException("请先填写 Brain WorkflowId。");

            var routeTraceId = string.IsNullOrWhiteSpace(request.RouteTraceId)
                ? CreateRouteTraceId()
                : request.RouteTraceId.Trim();
            MainWindow.PostProgramInfo("[UiTaskRoute] 开始调用 Brain workflow，traceId=" + routeTraceId, "info");

            var brainResult = await _brainWorkflowService.RunAsync(new BrainWorkflowRequest
            {
                Goal = request.Goal,
                BrainWorkflowId = request.BrainWorkflowId,
                RouteTraceId = routeTraceId
            }, ct).ConfigureAwait(false);

            UiTaskRouteResult routeResult;
            if (!brainResult.Succeeded)
            {
                routeResult = new UiTaskRouteResult
                {
                    RouteTraceId = routeTraceId,
                    BrainResult = brainResult,
                    FinalDecision = "need_human",
                    FinalReply = string.IsNullOrWhiteSpace(brainResult.UserReply)
                        ? "主脑调用失败，当前无法继续自动执行。"
                        : brainResult.UserReply,
                    Succeeded = false,
                    ErrorMessage = string.IsNullOrWhiteSpace(brainResult.ErrorMessage)
                        ? "Brain workflow 调用失败。"
                        : brainResult.ErrorMessage,
                    CompletedAtLocal = DateTime.Now
                };
                WriteTrace(routeResult);
                return routeResult;
            }

            if (!string.Equals(brainResult.Decision, "run_executor", StringComparison.OrdinalIgnoreCase))
            {
                routeResult = new UiTaskRouteResult
                {
                    RouteTraceId = routeTraceId,
                    BrainResult = brainResult,
                    FinalDecision = NormalizeDecision(brainResult.Decision),
                    FinalReply = FirstNonEmpty(
                        brainResult.UserReply,
                        string.Equals(brainResult.Decision, "reply_direct", StringComparison.OrdinalIgnoreCase)
                            ? "这是一个不需要执行器的请求。"
                            : "当前需要人工补充信息。"),
                    Succeeded = string.Equals(brainResult.Decision, "reply_direct", StringComparison.OrdinalIgnoreCase),
                    ErrorMessage = string.Empty,
                    CompletedAtLocal = DateTime.Now
                };
                WriteTrace(routeResult);
                return routeResult;
            }

            var descriptor = _executorRegistryService.Resolve(brainResult.ExecutorKey);
            if (descriptor == null || string.IsNullOrWhiteSpace(descriptor.WorkflowId))
            {
                routeResult = new UiTaskRouteResult
                {
                    RouteTraceId = routeTraceId,
                    BrainResult = brainResult,
                    FinalDecision = "need_human",
                    FinalReply = "主脑已选中执行器，但本地未找到可用的 executor 映射。",
                    Succeeded = false,
                    ErrorMessage = "未找到 executor_key=" + SafeValue(brainResult.ExecutorKey) + " 对应的 workflowId。",
                    CompletedAtLocal = DateTime.Now
                };
                WriteTrace(routeResult);
                return routeResult;
            }

            var commandCatalogMode = string.IsNullOrWhiteSpace(brainResult.CommandCatalogMode)
                ? descriptor.DefaultCommandCatalogMode
                : brainResult.CommandCatalogMode.Trim();
            if (string.IsNullOrWhiteSpace(commandCatalogMode))
                commandCatalogMode = "grounded_light_compact";

            MainWindow.PostProgramInfo(
                "[UiTaskRoute] Brain 已选中 executor，key=" + descriptor.Key + "，workflowId=" + descriptor.WorkflowId + "。",
                "info");

            if (onDispatch != null)
            {
                await onDispatch(new UiTaskRouteDispatchInfo
                {
                    RouteTraceId = routeTraceId,
                    ExecutorKey = descriptor.Key,
                    ExecutorWorkflowId = descriptor.WorkflowId,
                    ExecutorApiKey = descriptor.ApiKey,
                    ExecutorGoal = brainResult.ExecutorGoal,
                    CommandCatalogMode = commandCatalogMode
                }).ConfigureAwait(false);
            }

            var executorExtraInputs = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
            {
                ["route_trace_id"] = routeTraceId,
                ["brain_reason"] = brainResult.Reason ?? string.Empty,
                ["completion_contract_json"] = brainResult.CompletionContractJson ?? "{}",
                ["executor_key"] = descriptor.Key ?? string.Empty
            };

            var executorResult = await UiCoarseVisionWorkflowService.Instance.RunStreamingAsync(
                new UiCoarseVisionWorkflowRequest
                {
                    Goal = brainResult.ExecutorGoal,
                    WorkflowId = descriptor.WorkflowId,
                    CommandCatalogMode = commandCatalogMode,
                    ApiKeyOverride = descriptor.ApiKey,
                    ExtraInputs = executorExtraInputs
                },
                onExecutorEvent,
                ct).ConfigureAwait(false);

            routeResult = new UiTaskRouteResult
            {
                RouteTraceId = routeTraceId,
                BrainResult = brainResult,
                ExecutorDescriptor = descriptor,
                ExecutorResult = executorResult,
                FinalDecision = "run_executor",
                FinalReply = FirstNonEmpty(brainResult.UserReply, "已交给执行器继续处理。"),
                Succeeded = executorResult?.Succeeded == true,
                ErrorMessage = executorResult?.Succeeded == true
                    ? string.Empty
                    : FirstNonEmpty(executorResult?.ErrorMessage, "Executor workflow 调用失败。"),
                CompletedAtLocal = DateTime.Now
            };
            WriteTrace(routeResult);
            return routeResult;
        }

        public Task StopExecutorAsync(string taskId, string apiKeyOverride = null, CancellationToken ct = default)
        {
            return UiCoarseVisionWorkflowService.Instance.StopAsync(taskId, apiKeyOverride, ct);
        }

        private static string CreateRouteTraceId()
        {
            return "route-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        private static string NormalizeDecision(string decision)
        {
            var normalized = (decision ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "reply_direct" => "reply_direct",
                "run_executor" => "run_executor",
                "reject" => "reject",
                _ => "need_human"
            };
        }

        private static string SafeValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();
        }

        private static string FirstNonEmpty(params string[] values)
        {
            if (values == null)
                return string.Empty;

            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }

            return string.Empty;
        }

        private static void WriteTrace(UiTaskRouteResult result)
        {
            try
            {
                var rootDir = Path.Combine(@"D:\", "Data", "AiLog", "UiAgentRouter");
                Directory.CreateDirectory(rootDir);

                var now = result?.CompletedAtLocal ?? DateTime.Now;
                var summaryLogPath = Path.Combine(rootDir, now.ToString("yyyy-MM-dd-HH") + ".log");
                var detailDir = Path.Combine(rootDir, "Details", now.ToString("yyyy-MM-dd"));
                Directory.CreateDirectory(detailDir);
                var traceIdPart = MakeSafeFileNamePart(result?.RouteTraceId, 64);
                var detailLogPath = Path.Combine(detailDir, now.ToString("yyyyMMdd-HHmmssfff") + "-" + traceIdPart + ".log");

                var summaryText = BuildSummaryTrace(result, detailLogPath);
                var detailText = BuildDetailTrace(result);

                lock (s_logLock)
                {
                    File.WriteAllText(detailLogPath, detailText, new UTF8Encoding(false));
                    File.AppendAllText(summaryLogPath, summaryText + Environment.NewLine + new string('-', 64) + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch
            {
                // 路由日志失败不影响主流程
            }
        }

        private static string BuildSummaryTrace(UiTaskRouteResult result, string detailLogPath)
        {
            var sb = new StringBuilder();
            var completedAt = result?.CompletedAtLocal ?? DateTime.Now;
            sb.AppendLine("时间：" + completedAt.ToString("yyyy-MM-dd HH:mm:ss"));
            AppendKeyValue(sb, "RouteTraceId", result?.RouteTraceId);
            AppendKeyValue(sb, "结果", result?.Succeeded == true ? "成功" : "失败", showIfEmpty: true);
            AppendKeyValue(sb, "主脑决策", result?.BrainResult?.Decision, showIfEmpty: true);
            AppendKeyValue(sb, "主脑回复", result?.FinalReply, showIfEmpty: true);
            AppendKeyValue(sb, "执行器", result?.ExecutorDescriptor?.Key, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorWorkflowId", result?.ExecutorDescriptor?.WorkflowId, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorWorkflowRunId", result?.ExecutorResult?.WorkflowRunId, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorTaskId", result?.ExecutorResult?.TaskId, showIfEmpty: true);
            AppendKeyValue(sb, "错误信息", result?.ErrorMessage, showIfEmpty: true);
            AppendKeyValue(sb, "详细日志", detailLogPath);
            return sb.ToString().TrimEnd();
        }

        private static string BuildDetailTrace(UiTaskRouteResult result)
        {
            var sb = new StringBuilder();
            var completedAt = result?.CompletedAtLocal ?? DateTime.Now;
            sb.AppendLine("时间：" + completedAt.ToString("yyyy-MM-dd HH:mm:ss"));
            AppendKeyValue(sb, "RouteTraceId", result?.RouteTraceId);
            AppendKeyValue(sb, "最终决策", result?.FinalDecision, showIfEmpty: true);
            AppendKeyValue(sb, "最终回复", result?.FinalReply, showIfEmpty: true);
            AppendKeyValue(sb, "结果", result?.Succeeded == true ? "成功" : "失败", showIfEmpty: true);
            AppendKeyValue(sb, "错误信息", result?.ErrorMessage, showIfEmpty: true);

            sb.AppendLine();
            sb.AppendLine("Brain");
            sb.AppendLine("----------------------------------------");
            AppendKeyValue(sb, "WorkflowId", result?.BrainResult?.WorkflowId, showIfEmpty: true);
            AppendKeyValue(sb, "WorkflowRunId", result?.BrainResult?.WorkflowRunId, showIfEmpty: true);
            AppendKeyValue(sb, "TaskId", result?.BrainResult?.TaskId, showIfEmpty: true);
            AppendKeyValue(sb, "Decision", result?.BrainResult?.Decision, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorKey", result?.BrainResult?.ExecutorKey, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorGoal", result?.BrainResult?.ExecutorGoal, showIfEmpty: true);
            AppendKeyValue(sb, "CommandCatalogMode", result?.BrainResult?.CommandCatalogMode, showIfEmpty: true);
            AppendKeyValue(sb, "UserReply", result?.BrainResult?.UserReply, showIfEmpty: true);
            AppendKeyValue(sb, "Reason", result?.BrainResult?.Reason, showIfEmpty: true);
            AppendJsonSection(sb, "Brain 请求输入", result?.BrainResult?.RequestInputsJson);
            AppendJsonSection(sb, "Brain 请求体", result?.BrainResult?.RequestPayloadJson);
            AppendJsonSection(sb, "Brain 输出", result?.BrainResult?.Outputs);
            AppendJsonSection(sb, "Brain 结构化结果", result?.BrainResult?.BrainResultJson);

            if (result?.ExecutorResult != null)
            {
                sb.AppendLine();
                sb.AppendLine("Executor");
                sb.AppendLine("----------------------------------------");
                AppendKeyValue(sb, "ExecutorKey", result?.ExecutorDescriptor?.Key, showIfEmpty: true);
                AppendKeyValue(sb, "WorkflowId", result?.ExecutorResult?.WorkflowId, showIfEmpty: true);
                AppendKeyValue(sb, "WorkflowRunId", result?.ExecutorResult?.WorkflowRunId, showIfEmpty: true);
                AppendKeyValue(sb, "TaskId", result?.ExecutorResult?.TaskId, showIfEmpty: true);
                AppendKeyValue(sb, "Goal", result?.ExecutorResult?.Goal, showIfEmpty: true);
                AppendKeyValue(sb, "CommandCatalogMode", result?.ExecutorResult?.CommandCatalogMode, showIfEmpty: true);
                AppendKeyValue(sb, "错误信息", result?.ExecutorResult?.ErrorMessage, showIfEmpty: true);
                AppendJsonSection(sb, "Executor 请求输入", result?.ExecutorResult?.RequestInputsJson);
                AppendJsonSection(sb, "Executor 请求体", result?.ExecutorResult?.RequestPayloadJson);
                AppendJsonSection(sb, "Executor 输出", result?.ExecutorResult?.Outputs);
                AppendJsonSection(sb, "Executor 最终结果 JSON", result?.ExecutorResult?.ResultJson);
            }

            return sb.ToString().TrimEnd();
        }

        private static void AppendKeyValue(StringBuilder sb, string label, string value, bool showIfEmpty = false)
        {
            if (sb == null || string.IsNullOrWhiteSpace(label))
                return;

            var normalized = value == null ? string.Empty : value.Trim();
            if (!showIfEmpty && string.IsNullOrWhiteSpace(normalized))
                return;

            sb.AppendLine(label + "：" + (string.IsNullOrWhiteSpace(normalized) ? "-" : normalized));
        }

        private static void AppendJsonSection(StringBuilder sb, string title, object value)
        {
            if (sb == null || string.IsNullOrWhiteSpace(title) || value == null)
                return;

            string text = value switch
            {
                string raw => raw,
                JToken token => token.ToString(Formatting.Indented),
                _ => JsonConvert.SerializeObject(value, Formatting.Indented)
            };

            if (string.IsNullOrWhiteSpace(text))
                return;

            sb.AppendLine();
            sb.AppendLine(title);
            sb.AppendLine("----------------------------------------");
            sb.AppendLine(text.Trim());
        }

        private static string MakeSafeFileNamePart(string value, int maxLength)
        {
            var text = (value ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
                return "no-trace-id";

            var invalidChars = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder();
            foreach (var ch in text)
            {
                if (invalidChars.Contains(ch))
                    continue;

                builder.Append(ch);
                if (builder.Length >= maxLength)
                    break;
            }

            return builder.Length == 0 ? "no-trace-id" : builder.ToString();
        }
    }

    public sealed class UiTaskRouteRequest
    {
        public string Goal { get; set; }
        public string BrainWorkflowId { get; set; }
        public string RouteTraceId { get; set; }
    }

    public sealed class UiTaskRouteResult
    {
        public string RouteTraceId { get; set; }
        public BrainWorkflowResult BrainResult { get; set; }
        public ExecutorDescriptor ExecutorDescriptor { get; set; }
        public UiCoarseVisionWorkflowResult ExecutorResult { get; set; }
        public string FinalDecision { get; set; }
        public string FinalReply { get; set; }
        public bool Succeeded { get; set; }
        public string ErrorMessage { get; set; }
        public DateTime CompletedAtLocal { get; set; }
    }

    public sealed class UiTaskRouteDispatchInfo
    {
        public string RouteTraceId { get; set; }
        public string ExecutorKey { get; set; }
        public string ExecutorWorkflowId { get; set; }
        public string ExecutorApiKey { get; set; }
        public string ExecutorGoal { get; set; }
        public string CommandCatalogMode { get; set; }
    }

    public sealed class BrainWorkflowRequest
    {
        public string Goal { get; set; }
        public string BrainWorkflowId { get; set; }
        public string RouteTraceId { get; set; }
    }

    public sealed class BrainWorkflowResult
    {
        public bool Succeeded { get; set; }
        public string WorkflowId { get; set; }
        public string WorkflowRunId { get; set; }
        public string TaskId { get; set; }
        public string Decision { get; set; }
        public string ExecutorKey { get; set; }
        public string ExecutorGoal { get; set; }
        public string CommandCatalogMode { get; set; }
        public string CompletionContractJson { get; set; }
        public string UserReply { get; set; }
        public string Reason { get; set; }
        public string ErrorMessage { get; set; }
        public string RequestInputsJson { get; set; }
        public string RequestPayloadJson { get; set; }
        public string BrainResultJson { get; set; }
        public JObject Outputs { get; set; }
        public string RawResponse { get; set; }
    }

    public sealed class ExecutorDescriptor
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public string WorkflowId { get; set; }
        public string ApiKey { get; set; }
        public string DefaultCommandCatalogMode { get; set; }
        public bool Enabled { get; set; }
    }

    internal sealed class BrainWorkflowService
    {
        public async Task<BrainWorkflowResult> RunAsync(BrainWorkflowRequest request, CancellationToken ct = default)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.Goal))
                throw new InvalidOperationException("请先填写目标。");
            if (string.IsNullOrWhiteSpace(request.BrainWorkflowId))
                throw new InvalidOperationException("请先填写 Brain WorkflowId。");

            var cfg = ConfigService.Current ?? throw new InvalidOperationException("配置尚未加载。");
            if (string.IsNullOrWhiteSpace(cfg.URL))
                throw new InvalidOperationException("URL 未配置，无法调用 Brain workflow。");
            var brainApiKey = ConfigService.ResolveBrainWorkflowApiKey(cfg);
            if (string.IsNullOrWhiteSpace(brainApiKey))
                throw new InvalidOperationException("Brain Key 未配置，无法调用 Brain workflow。");

            var workspace = new AgentWorkspaceService().LoadSnapshot(DateTime.Now);
            var userId = string.IsNullOrWhiteSpace(cfg.User) ? Environment.MachineName : cfg.User.Trim();
            var extraInputs = new Dictionary<string, object>
            {
                ["goal"] = request.Goal.Trim(),
                ["persona_md"] = workspace.PersonaMarkdown,
                ["memory_digest_md"] = workspace.MemoryDigestMarkdown,
                ["daily_memory_md"] = workspace.DailyMemoryMarkdown,
                ["available_executors_json"] = workspace.AvailableExecutorsJson,
                ["route_trace_id"] = request.RouteTraceId ?? string.Empty
            };
            var requestInputsJson = JObject.FromObject(extraInputs).ToString(Formatting.Indented);
            var requestPayloadJson = new JObject
            {
                ["inputs"] = JObject.FromObject(extraInputs),
                ["response_mode"] = "blocking",
                ["user"] = userId
            }.ToString(Formatting.Indented);

            FileWorkflowResult workflowResult;
            using (var client = new FileWorkflowClient(new FileWorkflowClientOptions
            {
                BaseUrl = cfg.URL,
                ApiKey = brainApiKey,
                WorkflowId = request.BrainWorkflowId.Trim()
            }))
            {
                workflowResult = await client.RunAsync(new FileWorkflowRequest
                {
                    UserId = userId,
                    PromptVariableName = null,
                    OutputFieldName = "brain_result_json",
                    ExtraInputs = extraInputs
                }, ct).ConfigureAwait(false);
            }

            var outputs = workflowResult.Outputs;
            var resultToken = ParseJsonLike(
                outputs?["brain_result_json"]?.ToString()
                ?? workflowResult.OutputText
                ?? outputs?.ToString(Formatting.None),
                new JObject()) as JObject ?? new JObject();
            var executorKeys = ExecutorRegistryService.ParseExecutorKeys(workspace.AvailableExecutorsJson);

            var decision = NormalizeDecision(resultToken.Value<string>("decision"));
            var executorKey = (resultToken.Value<string>("executor_key") ?? string.Empty).Trim();
            var executorGoal = (resultToken.Value<string>("executor_goal") ?? string.Empty).Trim();
            var commandCatalogMode = (resultToken.Value<string>("command_catalog_mode") ?? string.Empty).Trim();
            var completionContractJson = NormalizeCompletionContractJson(resultToken["completion_contract_json"]);
            var userReply = (resultToken.Value<string>("user_reply") ?? string.Empty).Trim();
            var reason = (resultToken.Value<string>("reason") ?? string.Empty).Trim();

            if (!string.Equals(decision, "run_executor", StringComparison.OrdinalIgnoreCase))
            {
                executorKey = string.Empty;
                executorGoal = string.Empty;
                commandCatalogMode = string.Empty;
            }
            else if (!executorKeys.Contains(executorKey, StringComparer.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(executorGoal))
            {
                decision = "need_human";
                executorKey = string.Empty;
                executorGoal = string.Empty;
                commandCatalogMode = string.Empty;
                if (string.IsNullOrWhiteSpace(userReply))
                    userReply = "主脑当前还无法稳定确定执行器或执行目标。";
                if (string.IsNullOrWhiteSpace(reason))
                    reason = "Brain 输出缺少有效的 executor_key 或 executor_goal。";
            }

            if (string.IsNullOrWhiteSpace(userReply))
            {
                userReply = decision switch
                {
                    "reply_direct" => "这是一个不需要执行器的请求。",
                    "reject" => "这个请求当前不适合直接执行。",
                    "run_executor" => "我会先交给执行器继续处理。",
                    _ => "当前信息还不够，我需要更明确的目标。"
                };
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                reason = decision switch
                {
                    "reply_direct" => "该请求属于直接回复场景。",
                    "reject" => "请求超出边界或不应执行。",
                    "run_executor" => "目标明确，适合交给执行器。",
                    _ => "目标不够清晰或执行条件不足。"
                };
            }

            var normalized = new JObject
            {
                ["decision"] = decision,
                ["executor_key"] = executorKey,
                ["executor_goal"] = executorGoal,
                ["command_catalog_mode"] = commandCatalogMode,
                ["completion_contract_json"] = ParseJsonLike(completionContractJson, new JObject()) as JObject ?? new JObject(),
                ["user_reply"] = userReply,
                ["reason"] = reason
            };

            return new BrainWorkflowResult
            {
                Succeeded = workflowResult.Succeeded,
                WorkflowId = request.BrainWorkflowId.Trim(),
                WorkflowRunId = workflowResult.WorkflowRunId ?? string.Empty,
                TaskId = workflowResult.TaskId ?? string.Empty,
                Decision = decision,
                ExecutorKey = executorKey,
                ExecutorGoal = executorGoal,
                CommandCatalogMode = commandCatalogMode,
                CompletionContractJson = completionContractJson,
                UserReply = userReply,
                Reason = reason,
                ErrorMessage = workflowResult.Succeeded
                    ? string.Empty
                    : FirstNonEmpty(workflowResult.ErrorMessage, workflowResult.RawResponse),
                RequestInputsJson = requestInputsJson,
                RequestPayloadJson = requestPayloadJson,
                BrainResultJson = normalized.ToString(Formatting.None),
                Outputs = outputs,
                RawResponse = workflowResult.RawResponse ?? string.Empty
            };
        }

        private static string NormalizeDecision(string decision)
        {
            var normalized = (decision ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "reply_direct" => "reply_direct",
                "run_executor" => "run_executor",
                "reject" => "reject",
                _ => "need_human"
            };
        }

        private static string NormalizeCompletionContractJson(JToken token)
        {
            var jo = ParseJsonLike(token, new JObject()) as JObject ?? new JObject();
            var normalized = new JObject
            {
                ["done_when"] = new JArray(NormalizeTextList(jo["done_when"])),
                ["not_enough"] = new JArray(NormalizeTextList(jo["not_enough"]))
            };

            if (!normalized["done_when"].Any())
                normalized["done_when"] = new JArray("屏幕上出现明确的目标完成证据");
            if (!normalized["not_enough"].Any())
                normalized["not_enough"] = new JArray("仅推测成功但没有明确完成证据");

            return normalized.ToString(Formatting.None);
        }

        private static IEnumerable<string> NormalizeTextList(JToken token)
        {
            if (token is not JArray arr)
                return Enumerable.Empty<string>();

            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in arr)
            {
                var text = item?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(text))
                    continue;
                if (seen.Contains(text))
                    continue;
                seen.Add(text);
                result.Add(text);
                if (result.Count >= 8)
                    break;
            }
            return result;
        }

        internal static object ParseJsonLike(object value, object fallback)
        {
            if (value is JObject || value is JArray)
                return value;

            var text = value?.ToString();
            if (string.IsNullOrWhiteSpace(text))
                return fallback;

            if (text.StartsWith("```", StringComparison.Ordinal))
            {
                var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).ToList();
                if (lines.Count > 0 && lines[0].TrimStart().StartsWith("```", StringComparison.Ordinal))
                    lines.RemoveAt(0);
                if (lines.Count > 0 && lines[lines.Count - 1].Trim() == "```")
                    lines.RemoveAt(lines.Count - 1);
                text = string.Join("\n", lines).Trim();
            }

            var startObj = text.IndexOf('{');
            var endObj = text.LastIndexOf('}');
            var startArr = text.IndexOf('[');
            var endArr = text.LastIndexOf(']');

            try
            {
                if (startArr >= 0 && endArr > startArr && (startObj < 0 || startArr < startObj))
                    return JArray.Parse(text.Substring(startArr, endArr - startArr + 1));
                if (startObj >= 0 && endObj > startObj)
                    return JObject.Parse(text.Substring(startObj, endObj - startObj + 1));
                return JToken.Parse(text);
            }
            catch
            {
                return fallback;
            }
        }

        private static string FirstNonEmpty(params string[] values)
        {
            if (values == null)
                return string.Empty;

            foreach (var value in values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }

            return string.Empty;
        }
    }

    internal sealed class ExecutorRegistryService
    {
        private readonly AgentWorkspaceService _workspaceService = new AgentWorkspaceService();

        public ExecutorDescriptor Resolve(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return null;

            return LoadAll()
                .FirstOrDefault(x => x.Enabled && string.Equals(x.Key, key.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private IReadOnlyList<ExecutorDescriptor> LoadAll()
        {
            var snapshot = _workspaceService.LoadSnapshot(DateTime.Now);
            var root = BrainWorkflowService.ParseJsonLike(snapshot.AvailableExecutorsJson, new JObject());
            var executors = new List<ExecutorDescriptor>();

            IEnumerable<JToken> items = root switch
            {
                JObject jo when jo["executors"] is JArray arr => arr,
                JArray arr => arr,
                _ => Enumerable.Empty<JToken>()
            };

            foreach (var item in items.OfType<JObject>())
            {
                var key = item.Value<string>("key")?.Trim();
                if (string.IsNullOrWhiteSpace(key))
                    continue;

                executors.Add(new ExecutorDescriptor
                {
                    Key = key,
                    DisplayName = item.Value<string>("display_name")?.Trim() ?? string.Empty,
                    WorkflowId = item.Value<string>("workflow_id")?.Trim() ?? string.Empty,
                    ApiKey = item.Value<string>("api_key")?.Trim() ?? string.Empty,
                    DefaultCommandCatalogMode = item.Value<string>("default_command_catalog_mode")?.Trim() ?? "grounded_light_compact",
                    Enabled = item["enabled"] == null || item.Value<bool?>("enabled") != false
                });
            }

            return executors;
        }

        public static IReadOnlyCollection<string> ParseExecutorKeys(string availableExecutorsJson)
        {
            var root = BrainWorkflowService.ParseJsonLike(availableExecutorsJson, new JObject());
            IEnumerable<JToken> items = root switch
            {
                JObject jo when jo["executors"] is JArray arr => arr,
                JArray arr => arr,
                _ => Enumerable.Empty<JToken>()
            };

            return items
                .OfType<JObject>()
                .Select(x => x.Value<string>("key")?.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    internal sealed class AgentWorkspaceService
    {
        private const string RootDirectory = @"D:\DataAI\AgentWorkspace";
        private const string DefaultExecutorWorkflowId = "f51e1554-c45a-4685-bfa1-9b979bde3298";

        private const string DefaultPersonaMarkdown =
@"# 角色
你是一个冷静、直接、可靠的桌面智能体主脑。

# 风格
- 回答简洁
- 不夸张
- 不假装完成
- 优先给出可执行判断

# 边界
- 不伪造观察结果
- 不把不确定说成确定
- 不输出底层工具参数
- 高风险或目标不清时优先 need_human

# 决策偏好
- 能直接回答的问题就直接回答
- 明确的桌面执行任务才交给 executor
- executor_goal 要单任务、单场景、可观察完成";

        private const string DefaultMemoryMarkdown =
@"# 长期记忆摘要
- 用户偏好先设计清楚再逐步落地
- 当前系统采用 Brain / Executor 分层
- Brain 负责路由与任务重写
- Executor 负责 observe / act / verify
- 当前默认桌面执行器 key 为 desktop_default";

        private const string DefaultDailyMemoryMarkdown =
@"# 当日记忆
- 当前正在构建 Brain V1
- 当前阶段先做主脑路由，不直接在 Brain 中调用工具
- 当前只有一个桌面通用执行器";

        private static readonly string DefaultExecutorsJson =
@"{
  ""version"": ""v1"",
  ""default_executor_key"": ""desktop_default"",
  ""executors"": [
    {
      ""key"": ""desktop_default"",
      ""display_name"": ""桌面通用执行器"",
      ""workflow_id"": """ + DefaultExecutorWorkflowId + @""",
      ""api_key"": """",
      ""default_command_catalog_mode"": ""grounded_light_compact"",
      ""enabled"": true,
      ""capabilities"": [
        ""Windows桌面导航"",
        ""资源管理器打开与定位"",
        ""窗口切换"",
        ""基础点击"",
        ""基础输入"",
        ""基础界面验证""
      ],
      ""good_for"": [
        ""打开D盘"",
        ""打开文件夹"",
        ""切换到某个窗口"",
        ""在已知界面中点击、输入、验证""
      ],
      ""not_good_for"": [
        ""纯解释问答"",
        ""目标不明确的请求"",
        ""开放式闲聊""
      ]
    }
  ]
}";

        public AgentWorkspaceSnapshot LoadSnapshot(DateTime now)
        {
            Directory.CreateDirectory(RootDirectory);
            Directory.CreateDirectory(Path.Combine(RootDirectory, "memory"));

            var personaMarkdown = EnsureFile(Path.Combine(RootDirectory, "SOUL.md"), DefaultPersonaMarkdown);
            var memoryMarkdown = EnsureFile(Path.Combine(RootDirectory, "MEMORY.md"), DefaultMemoryMarkdown);
            var dailyMemoryPath = Path.Combine(RootDirectory, "memory", now.ToString("yyyy-MM-dd") + ".md");
            var dailyMemoryMarkdown = EnsureFile(dailyMemoryPath, DefaultDailyMemoryMarkdown);
            var executorsJson = EnsureFile(Path.Combine(RootDirectory, "executors.json"), DefaultExecutorsJson);

            return new AgentWorkspaceSnapshot
            {
                PersonaMarkdown = personaMarkdown,
                MemoryDigestMarkdown = memoryMarkdown,
                DailyMemoryMarkdown = dailyMemoryMarkdown,
                AvailableExecutorsJson = executorsJson,
                RootDirectory = RootDirectory
            };
        }

        private static string EnsureFile(string path, string defaultContent)
        {
            if (string.IsNullOrWhiteSpace(path))
                return defaultContent ?? string.Empty;

            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            if (!File.Exists(path))
                File.WriteAllText(path, defaultContent ?? string.Empty, new UTF8Encoding(false));

            return File.ReadAllText(path, Encoding.UTF8);
        }
    }

    internal sealed class AgentWorkspaceSnapshot
    {
        public string PersonaMarkdown { get; set; }
        public string MemoryDigestMarkdown { get; set; }
        public string DailyMemoryMarkdown { get; set; }
        public string AvailableExecutorsJson { get; set; }
        public string RootDirectory { get; set; }
    }
}
