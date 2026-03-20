using EW_Assistant.Settings;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EW_Assistant.Services
{
    /// <summary>
    /// 手动触发的 Dify 多轮任务流 Workflow 通道。
    /// </summary>
    public sealed class UiCoarseVisionWorkflowService
    {
        private static readonly Lazy<UiCoarseVisionWorkflowService> s_lazy =
            new Lazy<UiCoarseVisionWorkflowService>(() => new UiCoarseVisionWorkflowService());
        private static readonly object s_logLock = new object();
        private const string DefaultCommandCatalogMode = "mouse_only_compact";

        public static UiCoarseVisionWorkflowService Instance => s_lazy.Value;

        private UiCoarseVisionWorkflowService() { }

        public async Task<UiCoarseVisionWorkflowResult> RunAsync(
            UiCoarseVisionWorkflowRequest request,
            CancellationToken ct = default)
        {
            if (!AgentAutomationService.ModuleEnabled)
                throw new InvalidOperationException("智能体控制模块已冻结。");
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.ImageBase64))
                throw new InvalidOperationException("当前没有可发送的截图。");
            if (string.IsNullOrWhiteSpace(request.Goal))
                throw new InvalidOperationException("请先填写目标。");

            var cfg = ConfigService.Current ?? throw new InvalidOperationException("配置尚未加载。");
            if (string.IsNullOrWhiteSpace(cfg.URL))
                throw new InvalidOperationException("URL 未配置，无法调用多轮任务流 Workflow。");
            if (string.IsNullOrWhiteSpace(cfg.VisionKey))
                throw new InvalidOperationException("多轮任务流 Key 未配置，无法调用 Workflow。");

            var rootDir = Path.Combine(@"D:\", "Data", "AiLog", "UiCoarseVision");
            Directory.CreateDirectory(rootDir);

            var timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff");
            var imagePath = Path.Combine(rootDir, "coarse-" + timestamp + ".png");
            File.WriteAllBytes(imagePath, Convert.FromBase64String(request.ImageBase64));

            var userId = ResolveUser(cfg);
            var normalizedCatalogMode = NormalizeCommandCatalogMode(request.CommandCatalogMode);
            var commandCatalog = BuildCommandCatalog(normalizedCatalogMode);
            var extraInputs = new Dictionary<string, object>
            {
                ["goal"] = request.Goal.Trim(),
                ["command_catalog"] = commandCatalog.ToString(Formatting.None)
            };

            FileWorkflowResult workflowResult;
            using (var client = new FileWorkflowClient(new FileWorkflowClientOptions
            {
                BaseUrl = cfg.URL,
                ApiKey = cfg.VisionKey,
                WorkflowId = string.IsNullOrWhiteSpace(request.WorkflowId) ? null : request.WorkflowId.Trim()
            }))
            {
                workflowResult = await client.RunAsync(new FileWorkflowRequest
                {
                    FilePath = imagePath,
                    UserId = userId,
                    FileVariableName = "picture",
                    PromptVariableName = null,
                    OutputFieldName = null,
                    DocumentType = "image",
                    ExtraInputs = extraInputs
                }, ct).ConfigureAwait(false);
            }

            var result = new UiCoarseVisionWorkflowResult
            {
                Succeeded = workflowResult.Succeeded,
                ImageFilePath = imagePath,
                ImageKind = request.ImageKind ?? string.Empty,
                UserId = userId,
                Goal = request.Goal ?? string.Empty,
                CommandCatalogMode = normalizedCatalogMode,
                CommandCatalogJson = commandCatalog.ToString(Formatting.None),
                ResultJson = ExtractResultJson(workflowResult),
                Outputs = workflowResult.Outputs,
                RawResponse = workflowResult.RawResponse ?? string.Empty,
                WorkflowRunId = workflowResult.WorkflowRunId ?? string.Empty,
                TaskId = workflowResult.TaskId ?? string.Empty,
                ErrorMessage = workflowResult.Succeeded ? string.Empty : ExtractErrorMessage(workflowResult)
            };

            WriteTrace(result);
            return result;
        }

        public async Task<UiCoarseVisionWorkflowResult> RunStreamingAsync(
            UiCoarseVisionWorkflowRequest request,
            Func<UiCoarseVisionWorkflowStreamEvent, Task> onEvent = null,
            CancellationToken ct = default)
        {
            if (!AgentAutomationService.ModuleEnabled)
                throw new InvalidOperationException("智能体控制模块已冻结。");
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.ImageBase64))
                throw new InvalidOperationException("当前没有可发送的截图。");
            if (string.IsNullOrWhiteSpace(request.Goal))
                throw new InvalidOperationException("请先填写目标。");

            var cfg = ConfigService.Current ?? throw new InvalidOperationException("配置尚未加载。");
            if (string.IsNullOrWhiteSpace(cfg.URL))
                throw new InvalidOperationException("URL 未配置，无法调用多轮任务流 Workflow。");
            if (string.IsNullOrWhiteSpace(cfg.VisionKey))
                throw new InvalidOperationException("多轮任务流 Key 未配置，无法调用 Workflow。");

            var rootDir = Path.Combine(@"D:\", "Data", "AiLog", "UiCoarseVision");
            Directory.CreateDirectory(rootDir);

            var timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff");
            var imagePath = Path.Combine(rootDir, "coarse-" + timestamp + ".png");
            File.WriteAllBytes(imagePath, Convert.FromBase64String(request.ImageBase64));

            var userId = ResolveUser(cfg);
            var normalizedCatalogMode = NormalizeCommandCatalogMode(request.CommandCatalogMode);
            var commandCatalog = BuildCommandCatalog(normalizedCatalogMode);
            var extraInputs = new Dictionary<string, object>
            {
                ["goal"] = request.Goal.Trim(),
                ["command_catalog"] = commandCatalog.ToString(Formatting.None)
            };

            FileWorkflowResult workflowResult;
            using (var client = new FileWorkflowClient(new FileWorkflowClientOptions
            {
                BaseUrl = cfg.URL,
                ApiKey = cfg.VisionKey,
                WorkflowId = string.IsNullOrWhiteSpace(request.WorkflowId) ? null : request.WorkflowId.Trim()
            }))
            {
                workflowResult = await client.RunStreamingAsync(new FileWorkflowRequest
                {
                    FilePath = imagePath,
                    UserId = userId,
                    FileVariableName = "picture",
                    PromptVariableName = null,
                    OutputFieldName = null,
                    DocumentType = "image",
                    ExtraInputs = extraInputs
                },
                onEvent == null
                    ? null
                    : async evt =>
                    {
                        await onEvent(new UiCoarseVisionWorkflowStreamEvent
                        {
                            EventName = evt.EventName ?? string.Empty,
                            WorkflowRunId = evt.WorkflowRunId ?? string.Empty,
                            TaskId = evt.TaskId ?? string.Empty,
                            NodeTitle = evt.Data?.Value<string>("title") ?? string.Empty,
                            NodeType = evt.Data?.Value<string>("node_type") ?? string.Empty,
                            Status = evt.Data?.Value<string>("status") ?? string.Empty,
                            Data = evt.Data,
                            RawJson = evt.RawJson ?? string.Empty
                        }).ConfigureAwait(false);
                    },
                ct).ConfigureAwait(false);
            }

            var result = new UiCoarseVisionWorkflowResult
            {
                Succeeded = workflowResult.Succeeded,
                ImageFilePath = imagePath,
                ImageKind = request.ImageKind ?? string.Empty,
                UserId = userId,
                Goal = request.Goal ?? string.Empty,
                CommandCatalogMode = normalizedCatalogMode,
                CommandCatalogJson = commandCatalog.ToString(Formatting.None),
                ResultJson = ExtractResultJson(workflowResult),
                Outputs = workflowResult.Outputs,
                RawResponse = workflowResult.RawResponse ?? string.Empty,
                WorkflowRunId = workflowResult.WorkflowRunId ?? string.Empty,
                TaskId = workflowResult.TaskId ?? string.Empty,
                ErrorMessage = workflowResult.Succeeded ? string.Empty : ExtractErrorMessage(workflowResult)
            };

            WriteTrace(result);
            return result;
        }

        private static string ExtractResultJson(FileWorkflowResult workflowResult)
        {
            if (workflowResult?.Outputs == null)
                return workflowResult?.OutputText ?? string.Empty;

            var token = workflowResult.Outputs["result_json"] ?? workflowResult.Outputs["text"];
            if (token == null || token.Type == JTokenType.Null)
                return workflowResult.OutputText ?? workflowResult.Outputs.ToString(Formatting.None);

            if (token.Type == JTokenType.String)
                return token.Value<string>() ?? string.Empty;

            return token.ToString(Formatting.None);
        }

        private static string ExtractErrorMessage(FileWorkflowResult workflowResult)
        {
            if (workflowResult == null)
                return "Workflow 未返回结果。";

            if (!string.IsNullOrWhiteSpace(workflowResult.ErrorMessage))
                return workflowResult.ErrorMessage;

            var raw = workflowResult.RawResponse ?? string.Empty;
            if (string.IsNullOrWhiteSpace(raw))
                return "Workflow 调用失败。";

            var preview = raw
                .Replace("\r", " ")
                .Replace("\n", " / ")
                .Trim();
            return preview.Length <= 240 ? preview : preview.Substring(0, 237) + "...";
        }

        private static string ResolveUser(AppConfig cfg)
        {
            var configuredUser = cfg?.User;
            return string.IsNullOrWhiteSpace(configuredUser)
                ? Environment.MachineName
                : configuredUser.Trim();
        }

        private static void WriteTrace(UiCoarseVisionWorkflowResult result)
        {
            try
            {
                var rootDir = Path.Combine(@"D:\", "Data", "AiLog", "UiCoarseVision");
                Directory.CreateDirectory(rootDir);

                var logPath = Path.Combine(rootDir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                var sb = new StringBuilder();
                sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("结果：" + (result?.Succeeded == true ? "成功" : "失败"));
                sb.AppendLine("图片文件：" + (result?.ImageFilePath ?? string.Empty));
                sb.AppendLine("图片来源：" + (result?.ImageKind ?? string.Empty));
                sb.AppendLine("目标：" + (result?.Goal ?? string.Empty));
                sb.AppendLine("CommandCatalogMode：" + (result?.CommandCatalogMode ?? string.Empty));
                sb.AppendLine("CommandCatalog：" + (result?.CommandCatalogJson ?? string.Empty));
                sb.AppendLine("用户：" + (result?.UserId ?? string.Empty));
                sb.AppendLine("WorkflowRunId：" + (result?.WorkflowRunId ?? string.Empty));
                sb.AppendLine("TaskId：" + (result?.TaskId ?? string.Empty));
                sb.AppendLine("标准结果：" + (result?.ResultJson ?? string.Empty));
                sb.AppendLine("错误信息：" + (result?.ErrorMessage ?? string.Empty));
                sb.AppendLine("原始响应：");
                sb.AppendLine(result?.RawResponse ?? string.Empty);
                sb.AppendLine(new string('-', 64));

                lock (s_logLock)
                {
                    File.AppendAllText(logPath, sb.ToString(), new UTF8Encoding(false));
                }
            }
            catch
            {
                // 日志失败不影响主流程
            }
        }

        private static string NormalizeCommandCatalogMode(string mode)
        {
            var normalized = (mode ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "" => DefaultCommandCatalogMode,
                "mouse_only_compact" or "mouse_compact" or "mouse" => "mouse_only_compact",
                "general_compact" or "compact" or "general" => "general_compact",
                "mouse_only_full" or "mouse_full" => "mouse_only_full",
                "general_full" or "full" => "general_full",
                _ => DefaultCommandCatalogMode
            };
        }

        private static JObject BuildCommandCatalog(string mode)
        {
            return mode switch
            {
                "general_compact" => UiCommandCatalogService.BuildCompactCatalog(),
                "mouse_only_full" => UiCommandCatalogService.BuildMouseOnlyCatalog(),
                "general_full" => UiCommandCatalogService.BuildCatalog(),
                _ => UiCommandCatalogService.BuildMouseOnlyCompactCatalog()
            };
        }
    }

    public sealed class UiCoarseVisionWorkflowRequest
    {
        public string ImageBase64 { get; set; }
        public string ImageKind { get; set; }
        public string Goal { get; set; }
        public string WorkflowId { get; set; }
        public string CommandCatalogMode { get; set; }
    }

    public sealed class UiCoarseVisionWorkflowResult
    {
        public bool Succeeded { get; set; }
        public string ImageFilePath { get; set; }
        public string ImageKind { get; set; }
        public string UserId { get; set; }
        public string Goal { get; set; }
        public string CommandCatalogMode { get; set; }
        public string CommandCatalogJson { get; set; }
        public string ResultJson { get; set; }
        public JObject Outputs { get; set; }
        public string RawResponse { get; set; }
        public string WorkflowRunId { get; set; }
        public string TaskId { get; set; }
        public string ErrorMessage { get; set; }
    }

    public sealed class UiCoarseVisionWorkflowStreamEvent
    {
        public string EventName { get; set; }
        public string WorkflowRunId { get; set; }
        public string TaskId { get; set; }
        public string NodeTitle { get; set; }
        public string NodeType { get; set; }
        public string Status { get; set; }
        public JObject Data { get; set; }
        public string RawJson { get; set; }
    }
}
