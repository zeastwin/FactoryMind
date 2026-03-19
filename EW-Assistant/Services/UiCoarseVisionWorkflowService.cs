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
    /// 手动触发的 Dify 区域路由图像 Workflow 通道。
    /// </summary>
    public sealed class UiCoarseVisionWorkflowService
    {
        private static readonly Lazy<UiCoarseVisionWorkflowService> s_lazy =
            new Lazy<UiCoarseVisionWorkflowService>(() => new UiCoarseVisionWorkflowService());
        private static readonly object s_logLock = new object();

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
            if (string.IsNullOrWhiteSpace(request.Task))
                throw new InvalidOperationException("请先填写区域路由任务。");

            var cfg = ConfigService.Current ?? throw new InvalidOperationException("配置尚未加载。");
            if (string.IsNullOrWhiteSpace(cfg.URL))
                throw new InvalidOperationException("URL 未配置，无法调用区域路由图像 Workflow。");
            if (string.IsNullOrWhiteSpace(cfg.VisionKey))
                throw new InvalidOperationException("VisionKey 未配置，无法调用区域路由图像 Workflow。");

            var rootDir = Path.Combine(@"D:\", "Data", "AiLog", "UiCoarseVision");
            Directory.CreateDirectory(rootDir);

            var timestamp = DateTime.Now.ToString("yyyyMMdd-HHmmssfff");
            var imagePath = Path.Combine(rootDir, "coarse-" + timestamp + ".png");
            File.WriteAllBytes(imagePath, Convert.FromBase64String(request.ImageBase64));

            var userId = ResolveUser(cfg);
            var screenJson = string.IsNullOrWhiteSpace(request.ScreenJson)
                ? "{}"
                : request.ScreenJson.Trim();

            var extraInputs = new Dictionary<string, object>
            {
                ["goal"] = request.Task.Trim(),
                ["task"] = request.Task.Trim(),
                ["extra_hint"] = request.ExtraHint ?? string.Empty,
                ["screen_json"] = screenJson,
                ["channel"] = string.IsNullOrWhiteSpace(request.Channel)
                    ? "ui_runtime_region_router"
                    : request.Channel.Trim()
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
                Task = request.Task ?? string.Empty,
                ExtraHint = request.ExtraHint ?? string.Empty,
                ScreenJson = screenJson,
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
                sb.AppendLine("任务：" + (result?.Task ?? string.Empty));
                sb.AppendLine("用户：" + (result?.UserId ?? string.Empty));
                sb.AppendLine("WorkflowRunId：" + (result?.WorkflowRunId ?? string.Empty));
                sb.AppendLine("TaskId：" + (result?.TaskId ?? string.Empty));
                sb.AppendLine("标准结果：" + (result?.ResultJson ?? string.Empty));
                sb.AppendLine("错误信息：" + (result?.ErrorMessage ?? string.Empty));
                sb.AppendLine("screen_json：" + (result?.ScreenJson ?? string.Empty));
                sb.AppendLine("extra_hint：" + (result?.ExtraHint ?? string.Empty));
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
    }

    public sealed class UiCoarseVisionWorkflowRequest
    {
        public string ImageBase64 { get; set; }
        public string ImageKind { get; set; }
        public string Task { get; set; }
        public string ExtraHint { get; set; }
        public string ScreenJson { get; set; }
        public string WorkflowId { get; set; }
        public string Channel { get; set; }
    }

    public sealed class UiCoarseVisionWorkflowResult
    {
        public bool Succeeded { get; set; }
        public string ImageFilePath { get; set; }
        public string ImageKind { get; set; }
        public string UserId { get; set; }
        public string Task { get; set; }
        public string ExtraHint { get; set; }
        public string ScreenJson { get; set; }
        public string ResultJson { get; set; }
        public JObject Outputs { get; set; }
        public string RawResponse { get; set; }
        public string WorkflowRunId { get; set; }
        public string TaskId { get; set; }
        public string ErrorMessage { get; set; }
    }
}
