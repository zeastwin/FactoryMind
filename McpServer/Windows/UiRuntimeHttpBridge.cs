using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Newtonsoft.Json.Linq;
using System.Text;

namespace EW_Assistant.McpTools
{
    /// <summary>
    /// 面向 Assistant 的本地 UI 运行时桥接接口，负责观察、执行与验收。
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
            public bool IncludeChildren { get; set; } = true;
            public int MaxChildren { get; set; } = 120;
            public bool IncludeOcr { get; set; } = true;
            public int MaxCandidates { get; set; } = 80;
            public bool IncludeImages { get; set; } = true;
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
            public bool IncludeOcr { get; set; } = true;
        }
    }
}
