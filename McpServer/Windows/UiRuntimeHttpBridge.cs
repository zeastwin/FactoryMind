using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json.Linq;
using System;
using System.Text;

namespace EW_Assistant.McpTools
{
    /// <summary>
    /// 面向 Assistant 的本地 UI 运行时桥接接口，负责观察、执行、验收与通用本地命令。
    /// </summary>
    internal static class UiRuntimeHttpBridge
    {
        public static void Map(WebApplication app)
        {
            app.MapPost("/runtime/observe", async (UiRuntimeObserveRequest req) =>
            {
                var json = await UiRuntimeService.ObserveAsync(req).ConfigureAwait(false);
                return AsJsonContent(json);
            });

            app.MapPost("/runtime/capture", async (HttpContext http, UiRuntimeCaptureRequest req) =>
            {
                var result = await UiRuntimeService.CaptureAsync(req).ConfigureAwait(false);
                if (!result.Ok)
                    return AsJsonContent(result.ErrorJson);

                http.Response.Headers["X-Ui-Runtime-Lane"] = result.Lane;
                http.Response.Headers["X-Ui-Runtime-Scope"] = result.Scope;
                http.Response.Headers["X-Ui-Runtime-Target-Title"] = Uri.EscapeDataString(result.TargetTitle ?? string.Empty);
                http.Response.Headers["X-Ui-Runtime-Capture-Left"] = result.CaptureLeft.ToString();
                http.Response.Headers["X-Ui-Runtime-Capture-Top"] = result.CaptureTop.ToString();
                http.Response.Headers["X-Ui-Runtime-Capture-Width"] = result.CaptureWidth.ToString();
                http.Response.Headers["X-Ui-Runtime-Capture-Height"] = result.CaptureHeight.ToString();
                return Results.File(result.ImageBytes, "image/png", fileDownloadName: result.FileName);
            });

            app.MapPost("/runtime/execute", async (UiRuntimeExecuteRequest req) =>
            {
                var json = await UiRuntimeService.ExecuteAsync(req).ConfigureAwait(false);
                return AsJsonContent(json);
            });

            app.MapPost("/runtime/verify", async (UiRuntimeVerifyRequest req) =>
            {
                var json = await UiRuntimeService.VerifyAsync(req).ConfigureAwait(false);
                return AsJsonContent(json);
            });

            app.MapPost("/runtime/command", async (UiRuntimeCommandRequest req) =>
            {
                var json = await UiRuntimeService.CommandAsync(req).ConfigureAwait(false);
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
                    ["where"] = "UiRuntimeHttpBridge",
                    ["message"] = "empty response"
                }.ToString();
            }

            return Results.Content(json, "application/json", Encoding.UTF8);
        }

        internal sealed class UiRuntimeObserveRequest
        {
            public string Lane { get; set; } = "default";
            public string Scope { get; set; } = "foreground_window";
            public string WindowTitleContains { get; set; } = string.Empty;
            public string DetailLevel { get; set; } = string.Empty;
            public string Goal { get; set; } = string.Empty;
            public bool? IncludeChildren { get; set; }
            public int? MaxChildren { get; set; }
            public int? MaxCandidates { get; set; }
            public bool? IncludeImages { get; set; }
        }

        internal sealed class UiRuntimeCaptureRequest
        {
            public string Lane { get; set; } = "default";
            public string Scope { get; set; } = "foreground_window";
            public string WindowTitleContains { get; set; } = string.Empty;
            public int DelayMs { get; set; }
        }

        internal sealed class UiRuntimeExecuteRequest
        {
            public string RuntimeId { get; set; } = string.Empty;
            public string TargetId { get; set; } = string.Empty;
            public string Action { get; set; } = "click";
            public string Text { get; set; } = string.Empty;
            public bool Confirmed { get; set; }
            public string Lane { get; set; } = "default";
            public string IdempotencyKey { get; set; } = string.Empty;
            public int Retries { get; set; } = 1;
            public int VerifyTimeoutMs { get; set; } = 900;
            public string VerifyTitleContains { get; set; } = string.Empty;
        }

        internal sealed class UiRuntimeVerifyRequest
        {
            public string Lane { get; set; } = "default";
            public string Scope { get; set; } = "foreground_window";
            public string WindowTitleContains { get; set; } = string.Empty;
            public string ExpectedTitleContains { get; set; } = string.Empty;
            public string ExpectedTextContains { get; set; } = string.Empty;
            public bool RequireTargetVisible { get; set; } = true;
            public bool IncludeChildren { get; set; }
            public int MaxChildren { get; set; } = 60;
        }

        internal sealed class UiRuntimeCommandRequest
        {
            public string Lane { get; set; } = "default";
            public string CommandType { get; set; } = "mouse";
            public string Operation { get; set; } = "move";
            public string Scope { get; set; } = "foreground_window";
            public string RuntimeId { get; set; } = string.Empty;
            public string TargetId { get; set; } = string.Empty;
            public int? X { get; set; }
            public int? Y { get; set; }
            public int? RelativeX { get; set; }
            public int? RelativeY { get; set; }
            public int[] Point_2d { get; set; } = Array.Empty<int>();
            public int[] Point2d { get; set; } = Array.Empty<int>();
            public int? CaptureLeft { get; set; }
            public int? CaptureTop { get; set; }
            public int? CaptureWidth { get; set; }
            public int? CaptureHeight { get; set; }
            public string Text { get; set; } = string.Empty;
            public string[] Keys { get; set; } = Array.Empty<string>();
            public string[] Modifiers { get; set; } = Array.Empty<string>();
            public string CommandLine { get; set; } = string.Empty;
            public string WorkingDirectory { get; set; } = string.Empty;
            public string FileName { get; set; } = string.Empty;
            public string AppName { get; set; } = string.Empty;
            public string BrowserName { get; set; } = string.Empty;
            public string Url { get; set; } = string.Empty;
            public string Query { get; set; } = string.Empty;
            public string Site { get; set; } = string.Empty;
            public int? MaxResults { get; set; }
            public string TargetWindowTitleContains { get; set; } = string.Empty;
            public string ExpectedTextContains { get; set; } = string.Empty;
            public bool? RequireTargetVisible { get; set; }
            public bool? IncludeChildren { get; set; }
            public int? MaxChildren { get; set; }
            public bool Confirmed { get; set; }
            public string IdempotencyKey { get; set; } = string.Empty;
            public int Retries { get; set; } = 1;
            public int? VerifyTimeoutMs { get; set; }
            public string VerifyTitleContains { get; set; } = string.Empty;
            public int? TimeoutMs { get; set; }
            public int? PollMs { get; set; }
        }
    }
}
