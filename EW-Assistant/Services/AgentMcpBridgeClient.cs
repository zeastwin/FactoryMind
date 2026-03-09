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

        public Task<JObject> UiSnapshotAsync(
            string lane,
            string windowTitleContains,
            bool includeChildren,
            int maxChildren,
            CancellationToken ct = default)
        {
            var body = new JObject
            {
                ["lane"] = lane ?? "default",
                ["windowTitleContains"] = windowTitleContains ?? string.Empty,
                ["includeChildren"] = includeChildren,
                ["maxChildren"] = maxChildren
            };
            return PostJsonAsync("/agent/ui/snapshot", body, ct);
        }

        public Task<JObject> UiActByRefAsync(
            string snapshotId,
            string refId,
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
                ["snapshotId"] = snapshotId ?? string.Empty,
                ["refId"] = refId ?? string.Empty,
                ["action"] = action ?? string.Empty,
                ["text"] = text ?? string.Empty,
                ["confirmed"] = confirmed,
                ["lane"] = lane ?? "default",
                ["idempotencyKey"] = idempotencyKey ?? string.Empty,
                ["retries"] = retries,
                ["verifyTimeoutMs"] = verifyTimeoutMs,
                ["verifyTitleContains"] = verifyTitleContains ?? string.Empty
            };
            return PostJsonAsync("/agent/ui/act/ref", body, ct);
        }

        public Task<JObject> UiActByHwndAsync(
            long hwnd,
            string action,
            string text,
            bool confirmed,
            string lane,
            string idempotencyKey,
            int? x = null,
            int? y = null,
            int retries = 1,
            int verifyTimeoutMs = 900,
            string verifyTitleContains = null,
            CancellationToken ct = default)
        {
            var body = new JObject
            {
                ["hwnd"] = hwnd,
                ["action"] = action ?? string.Empty,
                ["text"] = text ?? string.Empty,
                ["confirmed"] = confirmed,
                ["lane"] = lane ?? "default",
                ["idempotencyKey"] = idempotencyKey ?? string.Empty,
                ["retries"] = retries,
                ["verifyTimeoutMs"] = verifyTimeoutMs,
                ["verifyTitleContains"] = verifyTitleContains ?? string.Empty
            };
            if (x.HasValue) body["x"] = x.Value;
            if (y.HasValue) body["y"] = y.Value;
            return PostJsonAsync("/agent/ui/act/hwnd", body, ct);
        }

        public Task<JObject> UiActBySelectorAsync(
            string titleContains,
            string className,
            string processName,
            string childTitleContains,
            string childClassName,
            int windowIndex,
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
                ["titleContains"] = titleContains ?? string.Empty,
                ["className"] = className ?? string.Empty,
                ["processName"] = processName ?? string.Empty,
                ["childTitleContains"] = childTitleContains ?? string.Empty,
                ["childClassName"] = childClassName ?? string.Empty,
                ["windowIndex"] = windowIndex,
                ["action"] = action ?? string.Empty,
                ["text"] = text ?? string.Empty,
                ["confirmed"] = confirmed,
                ["lane"] = lane ?? "default",
                ["idempotencyKey"] = idempotencyKey ?? string.Empty,
                ["retries"] = retries,
                ["verifyTimeoutMs"] = verifyTimeoutMs,
                ["verifyTitleContains"] = verifyTitleContains ?? string.Empty
            };
            return PostJsonAsync("/agent/ui/act/selector", body, ct);
        }

        public Task<JObject> UiWaitWindowAsync(
            string titleContains,
            int timeoutMs,
            int pollMs,
            string lane,
            CancellationToken ct = default)
        {
            var body = new JObject
            {
                ["titleContains"] = titleContains ?? string.Empty,
                ["timeoutMs"] = timeoutMs,
                ["pollMs"] = pollMs,
                ["lane"] = lane ?? "default"
            };
            return PostJsonAsync("/agent/ui/wait", body, ct);
        }

        public Task<JObject> UiMonitorStatusAsync(
            bool forceRefresh = false,
            string lane = "default",
            CancellationToken ct = default)
        {
            var body = new JObject
            {
                ["forceRefresh"] = forceRefresh,
                ["lane"] = lane ?? "default"
            };
            return PostJsonAsync("/agent/ui/monitor/status", body, ct);
        }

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
