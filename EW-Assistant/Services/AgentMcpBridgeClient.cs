using EW_Assistant.Settings;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EW_Assistant.Services
{
    /// <summary>
    /// 面向本地 McpServer 的 HTTP 网关客户端，用于调用 Windows UI 自动化桥接接口。
    /// </summary>
    public sealed class AgentMcpBridgeClient
    {
        private static readonly Lazy<AgentMcpBridgeClient> s_lazy =
            new Lazy<AgentMcpBridgeClient>(() => new AgentMcpBridgeClient());
        private static readonly HttpClient s_http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };

        public static AgentMcpBridgeClient Instance => s_lazy.Value;

        private AgentMcpBridgeClient() { }

        public Task<JObject> UiRuntimeObserveAsync(
            string lane,
            string scope,
            string windowTitleContains,
            bool includeChildren,
            int maxChildren,
            bool includeOcr,
            int maxCandidates,
            bool includeImages = true,
            CancellationToken ct = default)
        {
            var body = new JObject
            {
                ["lane"] = lane ?? "default",
                ["scope"] = scope ?? "foreground_window",
                ["windowTitleContains"] = windowTitleContains ?? string.Empty,
                ["includeChildren"] = includeChildren,
                ["maxChildren"] = maxChildren,
                ["includeOcr"] = includeOcr,
                ["maxCandidates"] = maxCandidates,
                ["includeImages"] = includeImages
            };
            return PostJsonAsync("/runtime/observe", body, ct);
        }

        public Task<JObject> UiRuntimeExecuteAsync(
            string runtimeId,
            string targetId,
            string action,
            string text,
            bool confirmed,
            string lane,
            string idempotencyKey,
            int retries = 1,
            int verifyTimeoutMs = 900,
            string verifyTitleContains = null,
            CancellationToken ct = default)
        {
            var body = new JObject
            {
                ["runtimeId"] = runtimeId ?? string.Empty,
                ["targetId"] = targetId ?? string.Empty,
                ["action"] = action ?? "click",
                ["text"] = text ?? string.Empty,
                ["confirmed"] = confirmed,
                ["lane"] = lane ?? "default",
                ["idempotencyKey"] = idempotencyKey ?? string.Empty,
                ["retries"] = retries,
                ["verifyTimeoutMs"] = verifyTimeoutMs,
                ["verifyTitleContains"] = verifyTitleContains ?? string.Empty
            };
            return PostJsonAsync("/runtime/execute", body, ct);
        }

        public Task<JObject> UiRuntimeVerifyAsync(
            string lane,
            string scope,
            string windowTitleContains,
            string expectedTitleContains,
            string expectedTextContains,
            bool requireTargetVisible,
            bool includeChildren,
            int maxChildren,
            bool includeOcr,
            CancellationToken ct = default)
        {
            var body = new JObject
            {
                ["lane"] = lane ?? "default",
                ["scope"] = scope ?? "foreground_window",
                ["windowTitleContains"] = windowTitleContains ?? string.Empty,
                ["expectedTitleContains"] = expectedTitleContains ?? string.Empty,
                ["expectedTextContains"] = expectedTextContains ?? string.Empty,
                ["requireTargetVisible"] = requireTargetVisible,
                ["includeChildren"] = includeChildren,
                ["maxChildren"] = maxChildren,
                ["includeOcr"] = includeOcr
            };
            return PostJsonAsync("/runtime/verify", body, ct);
        }

        public Task<JObject> UiRuntimeCommandAsync(
            string commandType,
            string operation,
            int relativeX,
            int relativeY,
            int? captureLeft,
            int? captureTop,
            int? captureWidth,
            int? captureHeight,
            string lane = "default",
            CancellationToken ct = default)
        {
            var body = new JObject
            {
                ["lane"] = lane ?? "default",
                ["commandType"] = commandType ?? "mouse",
                ["operation"] = operation ?? string.Empty,
                ["point_2d"] = new JArray(relativeX, relativeY)
            };

            if (captureLeft.HasValue) body["captureLeft"] = captureLeft.Value;
            if (captureTop.HasValue) body["captureTop"] = captureTop.Value;
            if (captureWidth.HasValue) body["captureWidth"] = captureWidth.Value;
            if (captureHeight.HasValue) body["captureHeight"] = captureHeight.Value;

            return PostJsonAsync("/runtime/command", body, ct);
        }

        private async Task<JObject> PostJsonAsync(string path, JObject body, CancellationToken ct)
        {
            var baseUrl = BuildBaseUrl(ConfigService.Current);
            if (string.IsNullOrWhiteSpace(baseUrl))
                return BuildClientError("MCPServerIP 未配置或格式无效。");

            var url = baseUrl + path;
            try
            {
                using var content = new StringContent(
                    body?.ToString(Formatting.None) ?? "{}",
                    Encoding.UTF8,
                    "application/json");
                using var response = await s_http.PostAsync(url, content, ct).ConfigureAwait(false);
                var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                    return BuildClientError($"HTTP {(int)response.StatusCode}", text);

                try
                {
                    return JObject.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
                }
                catch
                {
                    return BuildClientError("返回体不是有效 JSON。", text);
                }
            }
            catch (Exception ex)
            {
                return BuildClientError("请求异常：" + ex.Message);
            }
        }

        private static string BuildBaseUrl(AppConfig cfg)
        {
            var endpoint = cfg?.MCPServerIP;
            if (string.IsNullOrWhiteSpace(endpoint))
                return string.Empty;

            var text = endpoint.Trim();
            if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                text = "http://" + text;
            }

            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
                return string.Empty;

            if (string.IsNullOrWhiteSpace(uri.Host) || uri.Port <= 0)
                return string.Empty;

            return $"{uri.Scheme}://{uri.Host}:{uri.Port}";
        }

        private static JObject BuildClientError(string message, string detail = null)
        {
            var jo = new JObject
            {
                ["type"] = "error",
                ["where"] = "AgentMcpBridgeClient",
                ["ok"] = false,
                ["message"] = message ?? "请求失败"
            };
            if (!string.IsNullOrWhiteSpace(detail))
                jo["detail"] = detail;
            return jo;
        }
    }
}
