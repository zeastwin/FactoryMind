using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EW_Assistant.Domain.MachineStates;

namespace EW_Assistant.Services.MachineStates
{
    /// <summary>
    /// 串联 CSV 读取、本地聚合、AI 分析与落盘。
    /// </summary>
    public class MachineStateAnalysisService
    {
        private readonly MachineStateCsvReader _reader;
        private readonly MachineStateAnalyzer _analyzer;
        private readonly MachineStateWorkflowClient _workflow;
        private readonly MachineStateStorageService _storage;

        public MachineStateAnalysisService(
            MachineStateCsvReader reader = null,
            MachineStateAnalyzer analyzer = null,
            MachineStateWorkflowClient workflow = null,
            MachineStateStorageService storage = null)
        {
            _reader = reader ?? new MachineStateCsvReader();
            _analyzer = analyzer ?? new MachineStateAnalyzer();
            _workflow = workflow ?? new MachineStateWorkflowClient();
            _storage = storage ?? new MachineStateStorageService();
        }

        public async Task<MachineStateReportInfo> GenerateFromCsvAsync(string csvPath, CancellationToken token = default(CancellationToken))
        {
            Log("开始导入 MACHINESTATE CSV：" + csvPath);
            var readResult = await Task.Run(() => _reader.Read(csvPath), token).ConfigureAwait(false);
            var data = _analyzer.Analyze(readResult);
            Log(string.Format("CSV 聚合完成：rows={0}, parsed={1}, devices={2}, range={3:yyyy-MM-dd HH:mm}~{4:yyyy-MM-dd HH:mm}",
                data.RowCount,
                data.ParsedRowCount,
                data.DeviceCount,
                data.StartTime,
                data.EndTime));

            return await SaveWithAiAnalysisAsync(data, token).ConfigureAwait(false);
        }

        public Task<MachineStateReportInfo> RegenerateAiAsync(MachineStateAnalysisData data, CancellationToken token = default(CancellationToken))
        {
            if (data == null)
            {
                throw new ArgumentNullException("data", "缺少历史数据快照，无法重新生成 AI 分析。");
            }

            data.GeneratedAt = DateTime.Now;
            RemovePreviousAiWarnings(data);
            Log("开始重新生成机台状态 AI 分析：" + data.SourceFileName + " hash=" + data.SourceHash);
            return SaveWithAiAnalysisAsync(data, token);
        }

        private async Task<MachineStateReportInfo> SaveWithAiAnalysisAsync(MachineStateAnalysisData data, CancellationToken token)
        {
            var analysisMarkdown = await GenerateAnalysisMarkdownAsync(data, token).ConfigureAwait(false);
            var path = _storage.SaveReportPackage(data, analysisMarkdown);
            Log("机台状态分析已保存：" + path);
            return _storage.GetReportInfoByPath(path);
        }

        private async Task<string> GenerateAnalysisMarkdownAsync(MachineStateAnalysisData data, CancellationToken token)
        {
            try
            {
                var payload = MachineStatePromptBuilder.BuildPayload(data);
                var markdown = await _workflow.GenerateMarkdownAsync(payload.Task, payload.DataJson, token).ConfigureAwait(false);
                Log("机台状态 Workflow 调用完成。");
                return string.IsNullOrWhiteSpace(markdown) ? "Workflow 未返回有效分析正文。" : markdown;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var message = "AI 分析未生成：" + ex.Message;
                if (data != null && data.Warnings != null)
                {
                    data.Warnings.Add(message);
                }

                Log(message);
                return "## 总体判断\n\n本地统计已完成，但未生成 AI 分析。\n\n## 数据注意事项\n\n- " + message;
            }
        }

        private static void Log(string message)
        {
            try
            {
                var dir = Path.Combine(@"D:\Data", "AiLog", "MachineStateAnalysis");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                try
                {
                    var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AiLog", "MachineStateAnalysis");
                    Directory.CreateDirectory(dir);
                    var path = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine, Encoding.UTF8);
                }
                catch
                {
                    // 日志失败不影响主流程。
                }
            }
        }

        private static void RemovePreviousAiWarnings(MachineStateAnalysisData data)
        {
            if (data == null || data.Warnings == null)
            {
                return;
            }

            for (var i = data.Warnings.Count - 1; i >= 0; i--)
            {
                var item = data.Warnings[i];
                if (!string.IsNullOrWhiteSpace(item) && item.StartsWith("AI 分析未生成：", StringComparison.Ordinal))
                {
                    data.Warnings.RemoveAt(i);
                }
            }
        }
    }
}
