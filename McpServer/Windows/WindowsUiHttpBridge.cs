using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json.Linq;
using System.Text;

namespace EW_Assistant.McpTools
{
    /// <summary>
    /// Windows UI 工具的本地 HTTP 桥接，便于 WPF 端直接调用。
    /// </summary>
    internal static class WindowsUiHttpBridge
    {
        public static void Map(WebApplication app)
        {
            app.MapPost("/agent/ui/snapshot", async (UiSnapshotRequest req) =>
            {
                var json = await WindowsUiTools.UiSnapshot(
                    lane: req?.Lane ?? "default",
                    windowTitleContains: req?.WindowTitleContains,
                    includeChildren: req?.IncludeChildren ?? true,
                    maxChildren: req?.MaxChildren ?? 120).ConfigureAwait(false);
                return AsJsonContent(json);
            });

            app.MapPost("/agent/ui/act/ref", async (UiActByRefRequest req) =>
            {
                var json = await WindowsUiTools.UiActByRef(
                    snapshotId: req?.SnapshotId,
                    refId: req?.RefId,
                    action: req?.Action,
                    text: req?.Text,
                    confirmed: req?.Confirmed ?? false,
                    lane: req?.Lane ?? "default",
                    idempotencyKey: req?.IdempotencyKey,
                    retries: req?.Retries ?? 1,
                    verifyTimeoutMs: req?.VerifyTimeoutMs ?? 900,
                    verifyTitleContains: req?.VerifyTitleContains).ConfigureAwait(false);
                return AsJsonContent(json);
            });

            app.MapPost("/agent/ui/act/hwnd", async (UiActByHwndRequest req) =>
            {
                var json = await WindowsUiTools.UiActByHwnd(
                    hwnd: req?.Hwnd ?? 0,
                    action: req?.Action,
                    text: req?.Text,
                    confirmed: req?.Confirmed ?? false,
                    lane: req?.Lane ?? "default",
                    idempotencyKey: req?.IdempotencyKey,
                    x: req?.X,
                    y: req?.Y,
                    retries: req?.Retries ?? 1,
                    verifyTimeoutMs: req?.VerifyTimeoutMs ?? 900,
                    verifyTitleContains: req?.VerifyTitleContains).ConfigureAwait(false);
                return AsJsonContent(json);
            });

            app.MapPost("/agent/ui/act/selector", async (UiActBySelectorRequest req) =>
            {
                var json = await WindowsUiTools.UiActBySelector(
                    titleContains: req?.TitleContains,
                    className: req?.ClassName,
                    processName: req?.ProcessName,
                    childTitleContains: req?.ChildTitleContains,
                    childClassName: req?.ChildClassName,
                    windowIndex: req?.WindowIndex ?? 0,
                    action: req?.Action,
                    text: req?.Text,
                    confirmed: req?.Confirmed ?? false,
                    lane: req?.Lane ?? "default",
                    idempotencyKey: req?.IdempotencyKey,
                    retries: req?.Retries ?? 1,
                    verifyTimeoutMs: req?.VerifyTimeoutMs ?? 900,
                    verifyTitleContains: req?.VerifyTitleContains).ConfigureAwait(false);
                return AsJsonContent(json);
            });

            app.MapPost("/agent/ui/wait", async (UiWaitWindowRequest req) =>
            {
                var json = await WindowsUiTools.UiWaitWindow(
                    titleContains: req?.TitleContains,
                    timeoutMs: req?.TimeoutMs ?? 5000,
                    pollMs: req?.PollMs ?? 200,
                    lane: req?.Lane ?? "default").ConfigureAwait(false);
                return AsJsonContent(json);
            });

            app.MapPost("/agent/ui/monitor/status", async (UiMonitorStatusRequest req) =>
            {
                var json = await WindowsUiTools.UiMonitorStatus(
                    forceRefresh: req?.ForceRefresh ?? false,
                    lane: req?.Lane ?? "default").ConfigureAwait(false);
                return AsJsonContent(json);
            });
        }

        private static IResult AsJsonContent(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                json = new JObject
                {
                    ["type"] = "error",
                    ["where"] = "WindowsUiHttpBridge",
                    ["message"] = "empty response"
                }.ToString();
            }

            return Results.Content(json, "application/json", Encoding.UTF8);
        }

        internal sealed class UiSnapshotRequest
        {
            public string Lane { get; set; } = "default";
            public string WindowTitleContains { get; set; } = string.Empty;
            public bool IncludeChildren { get; set; } = true;
            public int MaxChildren { get; set; } = 120;
        }

        internal sealed class UiActByRefRequest
        {
            public string SnapshotId { get; set; } = string.Empty;
            public string RefId { get; set; } = string.Empty;
            public string Action { get; set; } = string.Empty;
            public string Text { get; set; } = string.Empty;
            public bool Confirmed { get; set; }
            public string Lane { get; set; } = "default";
            public string IdempotencyKey { get; set; } = string.Empty;
            public int Retries { get; set; } = 1;
            public int VerifyTimeoutMs { get; set; } = 900;
            public string VerifyTitleContains { get; set; } = string.Empty;
        }

        internal sealed class UiActByHwndRequest
        {
            public long Hwnd { get; set; }
            public string Action { get; set; } = string.Empty;
            public string Text { get; set; } = string.Empty;
            public bool Confirmed { get; set; }
            public string Lane { get; set; } = "default";
            public string IdempotencyKey { get; set; } = string.Empty;
            public int? X { get; set; }
            public int? Y { get; set; }
            public int Retries { get; set; } = 1;
            public int VerifyTimeoutMs { get; set; } = 900;
            public string VerifyTitleContains { get; set; } = string.Empty;
        }

        internal sealed class UiActBySelectorRequest
        {
            public string TitleContains { get; set; } = string.Empty;
            public string ClassName { get; set; } = string.Empty;
            public string ProcessName { get; set; } = string.Empty;
            public string ChildTitleContains { get; set; } = string.Empty;
            public string ChildClassName { get; set; } = string.Empty;
            public int WindowIndex { get; set; }
            public string Action { get; set; } = string.Empty;
            public string Text { get; set; } = string.Empty;
            public bool Confirmed { get; set; }
            public string Lane { get; set; } = "default";
            public string IdempotencyKey { get; set; } = string.Empty;
            public int Retries { get; set; } = 1;
            public int VerifyTimeoutMs { get; set; } = 900;
            public string VerifyTitleContains { get; set; } = string.Empty;
        }

        internal sealed class UiWaitWindowRequest
        {
            public string TitleContains { get; set; } = string.Empty;
            public int TimeoutMs { get; set; } = 5000;
            public int PollMs { get; set; } = 200;
            public string Lane { get; set; } = "default";
        }

        internal sealed class UiMonitorStatusRequest
        {
            public bool ForceRefresh { get; set; }
            public string Lane { get; set; } = "default";
        }
    }
}
