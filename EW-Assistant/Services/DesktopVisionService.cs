using EW_Assistant.Settings;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace EW_Assistant.Services
{
    /// <summary>
    /// 桌面视觉轮询服务：按配置间隔执行“截图 -> 上传 -> Workflow 推理 -> 记录日志”。
    /// </summary>
    public sealed class DesktopVisionService
    {
        private static readonly Lazy<DesktopVisionService> s_lazy =
            new Lazy<DesktopVisionService>(() => new DesktopVisionService());

        private const string PromptText = "请分析图片并提取关键信息。";
        private static readonly object s_logLock = new object();

        private readonly object _gate = new object();
        private CancellationTokenSource _cts;
        private Task _worker;
        private string _baseUrl = string.Empty;
        private string _apiKey = string.Empty;
        private int _intervalSeconds = 10;

        public static DesktopVisionService Instance => s_lazy.Value;

        private DesktopVisionService() { }

        public void ApplyConfig(AppConfig cfg)
        {
            if (!AgentAutomationService.ModuleEnabled)
            {
                Stop();
                return;
            }

            if (cfg == null || !cfg.EnableDesktopVision)
            {
                Stop();
                return;
            }

            StartOrRestart(cfg.URL, cfg.VisionKey, cfg.DesktopVisionIntervalSeconds);
        }

        public void StartOrRestart(string baseUrl, string apiKey, int intervalSeconds)
        {
            if (!AgentAutomationService.ModuleEnabled)
            {
                Stop();
                return;
            }

            var url = string.IsNullOrWhiteSpace(baseUrl) ? string.Empty : baseUrl.TrimEnd('/');
            var key = string.IsNullOrWhiteSpace(apiKey) ? string.Empty : apiKey.Trim();
            var interval = NormalizeIntervalSeconds(intervalSeconds);

            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(key))
            {
                Stop();
                MainWindow.PostProgramInfo("[DesktopVision] 未启动：URL 或 VisionKey 未配置。", "warn");
                return;
            }

            bool started = false;
            lock (_gate)
            {
                var shouldRestart =
                    _cts == null
                    || _worker == null
                    || _worker.IsCompleted
                    || !string.Equals(_baseUrl, url, StringComparison.Ordinal)
                    || !string.Equals(_apiKey, key, StringComparison.Ordinal)
                    || _intervalSeconds != interval;

                if (!shouldRestart)
                    return;

                StopNoLock();

                _baseUrl = url;
                _apiKey = key;
                _intervalSeconds = interval;

                _cts = new CancellationTokenSource();
                var token = _cts.Token;
                _worker = Task.Run(() => LoopAsync(url, key, interval, token), token);
                started = true;
            }

            if (started)
                MainWindow.PostProgramInfo($"[DesktopVision] 已启动，间隔 {interval} 秒。", "ok");
        }

        public void Stop()
        {
            bool stopped;
            lock (_gate)
            {
                stopped = StopNoLock();
            }

            if (stopped)
                MainWindow.PostProgramInfo("[DesktopVision] 已停止。", "warn");
        }

        private bool StopNoLock()
        {
            if (_cts == null)
                return false;

            try { _cts.Cancel(); } catch { }
            _cts = null;
            _worker = null;
            _baseUrl = string.Empty;
            _apiKey = string.Empty;
            _intervalSeconds = 10;
            return true;
        }

        private async Task LoopAsync(string baseUrl, string apiKey, int intervalSeconds, CancellationToken token)
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(180) };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            while (!token.IsCancellationRequested)
            {
                try
                {
                    var result = await RunOneCycleAsync(http, baseUrl, token).ConfigureAwait(false);
                    var preview = BuildPreview(result.ResultText, 180);
                    MainWindow.PostProgramInfo("[DesktopVision] AI结果：" + preview, "ok");
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    MainWindow.PostProgramInfo("[DesktopVision] 本轮执行失败：" + ex.Message, "error");
                    WriteTrace("CycleFailed", null, null, ex.ToString());
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task<DesktopVisionCycleResult> RunOneCycleAsync(HttpClient http, string baseUrl, CancellationToken token)
        {
            var rootDir = Path.Combine(@"D:\", "Data", "AiLog", "VisionDeskTopLog");
            Directory.CreateDirectory(rootDir);

            var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
            if (bounds.Width <= 0 || bounds.Height <= 0)
                throw new InvalidOperationException("桌面尺寸无效，无法截图。");

            var fileName = "desktop-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".png";
            var filePath = Path.Combine(rootDir, fileName);

            using (var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb))
            {
                using var graphics = Graphics.FromImage(bitmap);
                graphics.CopyFromScreen(
                    sourceX: bounds.Left,
                    sourceY: bounds.Top,
                    destinationX: 0,
                    destinationY: 0,
                    blockRegionSize: new System.Drawing.Size(bounds.Width, bounds.Height),
                    copyPixelOperation: CopyPixelOperation.SourceCopy);
                bitmap.Save(filePath, ImageFormat.Png);
            }

            MainWindow.PostProgramInfo("[DesktopVision] 已抓取桌面截图：" + filePath, "info");

            var uploadUrl = baseUrl + "/files/upload";
            using var form = new MultipartFormDataContent();
            using var stream = File.OpenRead(filePath);
            using var fileContent = new StreamContent(stream);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(fileContent, "file", fileName);
            var user = ResolveUser();
            form.Add(new StringContent(user, Encoding.UTF8), "user");

            using var uploadResponse = await http.PostAsync(uploadUrl, form, token).ConfigureAwait(false);
            var uploadBody = await uploadResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!uploadResponse.IsSuccessStatusCode)
                throw new InvalidOperationException("上传截图失败，HTTP " + (int)uploadResponse.StatusCode + "：" + uploadBody);

            var uploadJson = JObject.Parse(uploadBody);
            var fileId = uploadJson.Value<string>("id") ?? string.Empty;
            if (string.IsNullOrWhiteSpace(fileId))
                throw new InvalidOperationException("上传成功但未返回 file_id。");

            MainWindow.PostProgramInfo("[DesktopVision] 截图上传成功，file_id=" + fileId, "ok");

            var runPayload = new JObject
            {
                ["inputs"] = new JObject
                {
                    ["picture"] = new JObject
                    {
                        ["type"] = "image",
                        ["transfer_method"] = "local_file",
                        ["upload_file_id"] = fileId
                    },
                    ["prompt"] = PromptText
                },
                ["response_mode"] = "blocking",
                ["user"] = user
            };

            var runUrl = baseUrl + "/workflows/run";
            using var runContent = new StringContent(runPayload.ToString(Formatting.None), Encoding.UTF8, "application/json");
            using var runResponse = await http.PostAsync(runUrl, runContent, token).ConfigureAwait(false);
            var runBody = await runResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!runResponse.IsSuccessStatusCode)
                throw new InvalidOperationException("Workflow 调用失败，HTTP " + (int)runResponse.StatusCode + "：" + runBody);

            var runJson = JObject.Parse(runBody);
            var data = runJson["data"] as JObject ?? runJson;
            var status = data.Value<string>("status") ?? runJson.Value<string>("status") ?? string.Empty;
            if (!string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase))
            {
                var errorMsg = data["error"]?.ToString() ?? runJson["error"]?.ToString() ?? "未知错误";
                throw new InvalidOperationException("Workflow 状态异常：" + status + "，" + errorMsg);
            }

            var outputs = data["outputs"] as JObject;
            var resultText = outputs?["text"]?.ToString();
            if (string.IsNullOrWhiteSpace(resultText) && outputs != null)
                resultText = outputs.ToString(Formatting.None);
            if (string.IsNullOrWhiteSpace(resultText))
                resultText = "(Workflow 未返回 text/outputs)";

            WriteTrace("CycleSucceeded", filePath, fileId, resultText);
            return new DesktopVisionCycleResult
            {
                FilePath = filePath,
                FileId = fileId,
                ResultText = resultText
            };
        }

        private static int NormalizeIntervalSeconds(int seconds)
        {
            if (seconds < 1) return 10;
            if (seconds > 3600) return 3600;
            return seconds;
        }

        private static string ResolveUser()
        {
            var configuredUser = ConfigService.Current?.User;
            return string.IsNullOrWhiteSpace(configuredUser) ? Environment.MachineName : configuredUser.Trim();
        }

        private static string BuildPreview(string text, int maxLength)
        {
            var value = text ?? string.Empty;
            var oneLine = value.Replace("\r", " ").Replace("\n", " ").Trim();
            if (oneLine.Length <= maxLength) return oneLine;
            return oneLine.Substring(0, maxLength) + "...";
        }

        private static void WriteTrace(string tag, string filePath, string fileId, string result)
        {
            try
            {
                var rootDir = Path.Combine(@"D:\", "Data", "AiLog", "VisionDeskTopLog");
                Directory.CreateDirectory(rootDir);
                var logPath = Path.Combine(rootDir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                var sb = new StringBuilder();
                sb.AppendLine(new string('=', 72));
                sb.AppendLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + tag);
                if (!string.IsNullOrWhiteSpace(filePath))
                    sb.AppendLine("screenshot: " + filePath);
                if (!string.IsNullOrWhiteSpace(fileId))
                    sb.AppendLine("file_id: " + fileId);
                sb.AppendLine("result:");
                sb.AppendLine(result ?? string.Empty);

                lock (s_logLock)
                {
                    File.AppendAllText(logPath, sb.ToString(), new UTF8Encoding(false));
                }
            }
            catch
            {
                // 日志失败时静默，不影响主流程
            }
        }

        private sealed class DesktopVisionCycleResult
        {
            public string FilePath { get; set; }
            public string FileId { get; set; }
            public string ResultText { get; set; }
        }
    }
}
