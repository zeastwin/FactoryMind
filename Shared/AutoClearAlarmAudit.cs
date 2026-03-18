using System;
using System.IO;
using System.Text;
using System.Threading;
using Newtonsoft.Json;

namespace EW_Assistant.Diagnostics
{
    /// <summary>
    /// 记录 AUTO 发给 AI 的内容、AI 最终回复，以及该次流程是否实际调用了 ClearMachineAlarms。
    /// 对外日志只保留最终摘要；状态文件仅用于 WPF 与 McpServer 跨进程串联。
    /// </summary>
    public static class AutoClearAlarmAudit
    {
        private const string LogRoot = @"D:\Data\AiLog\AutoClearAlarm";
        private const string StateRoot = @"D:\DataAI";
        private const string StateFileName = "auto_clear_alarm_state.json";
        private const string AuditMutexName = @"Global\EWAssistant_AutoClearAlarmAudit";
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly TimeSpan ActiveTraceWindow = TimeSpan.FromMinutes(30);

        public static string CreateTraceId()
        {
            return $"auto-{DateTime.Now:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}".Substring(0, 37);
        }

        public static void StartAutoTrace(string traceId, string errorCode, string prompt, string machineCode, string workflowId)
        {
            _ = machineCode;
            _ = workflowId;

            if (string.IsNullOrWhiteSpace(traceId))
            {
                return;
            }

            ExecuteLocked(() =>
            {
                var now = DateTime.Now;
                WriteStateUnsafe(new AutoClearAlarmState
                {
                    TraceId = traceId,
                    InputMessage = BuildInputText(errorCode, prompt),
                    StartedAt = now,
                    LastUpdatedAt = now,
                    ClearMachineAlarmsCalled = false,
                    FinalReply = string.Empty
                });
            });
        }

        public static void MarkAutoAccepted(string traceId)
        {
            TouchTrace(traceId);
        }

        public static void MarkAutoRejected(string traceId, string reason)
        {
            FinalizeTrace(traceId, reason);
        }

        public static void MarkWorkflowStarted(string traceId, string workflowRunId, string taskId)
        {
            _ = workflowRunId;
            _ = taskId;
            TouchTrace(traceId);
        }

        public static void MarkWorkflowDispatchFailed(string traceId, string message)
        {
            FinalizeTrace(traceId, message);
        }

        public static void MarkClearMachineAlarmsDetectedInWorkflow(string traceId, string source, string detail)
        {
            _ = traceId;
            _ = source;
            _ = detail;
            // 审计只记录实际工具调用，不记录 workflow 节点猜测结果。
        }

        public static void RecordClearMachineAlarmsToolCall(bool shadowMode, bool executed, string result, string error = null, string source = null)
        {
            _ = shadowMode;
            _ = executed;
            _ = result;
            _ = error;
            _ = source;

            ExecuteLocked(() =>
            {
                var now = DateTime.Now;
                var state = ReadStateUnsafe();
                if (!CanAttachToActiveTrace(state, now))
                {
                    return;
                }

                state.ClearMachineAlarmsCalled = true;
                state.LastUpdatedAt = now;
                WriteStateUnsafe(state);
            });
        }

        public static void MarkWorkflowFinished(string traceId, bool succeeded, string finalText)
        {
            _ = succeeded;
            FinalizeTrace(traceId, finalText);
        }

        private static void TouchTrace(string traceId)
        {
            if (string.IsNullOrWhiteSpace(traceId))
            {
                return;
            }

            ExecuteLocked(() =>
            {
                var state = ReadStateUnsafe();
                if (!IsSameTrace(state, traceId))
                {
                    return;
                }

                state.LastUpdatedAt = DateTime.Now;
                WriteStateUnsafe(state);
            });
        }

        private static void FinalizeTrace(string traceId, string finalReply = null)
        {
            if (string.IsNullOrWhiteSpace(traceId))
            {
                return;
            }

            ExecuteLocked(() =>
            {
                var state = ReadStateUnsafe();
                if (!IsSameTrace(state, traceId))
                {
                    return;
                }

                if (finalReply != null)
                {
                    state.FinalReply = TrimMultilineText(finalReply, 4000);
                }

                AppendSummaryLogUnsafe(state);
                DeleteStateUnsafe();
            });
        }

        private static void ExecuteLocked(Action action)
        {
            try
            {
                using var mutex = new Mutex(false, AuditMutexName);
                var hasHandle = false;
                try
                {
                    hasHandle = mutex.WaitOne(TimeSpan.FromSeconds(5));
                }
                catch (AbandonedMutexException)
                {
                    hasHandle = true;
                }

                if (!hasHandle)
                {
                    return;
                }

                try
                {
                    action();
                }
                finally
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
            }
            catch
            {
                // 审计写入失败忽略，避免阻断主流程
            }
        }

        private static AutoClearAlarmState ReadStateUnsafe()
        {
            try
            {
                var path = GetStatePath();
                if (!File.Exists(path))
                {
                    return new AutoClearAlarmState();
                }

                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(fs, Utf8NoBom, true);
                var json = reader.ReadToEnd();
                if (string.IsNullOrWhiteSpace(json))
                {
                    return new AutoClearAlarmState();
                }

                return JsonConvert.DeserializeObject<AutoClearAlarmState>(json) ?? new AutoClearAlarmState();
            }
            catch
            {
                return new AutoClearAlarmState();
            }
        }

        private static void WriteStateUnsafe(AutoClearAlarmState state)
        {
            EnsureDir(StateRoot);
            var path = GetStatePath();
            var json = JsonConvert.SerializeObject(state ?? new AutoClearAlarmState(), Formatting.Indented);
            File.WriteAllText(path, json, Utf8NoBom);
        }

        private static void DeleteStateUnsafe()
        {
            try
            {
                var path = GetStatePath();
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // 状态删除失败忽略
            }
        }

        private static void AppendSummaryLogUnsafe(AutoClearAlarmState state)
        {
            EnsureDir(LogRoot);
            var path = Path.Combine(LogRoot, $"{DateTime.Now:yyyy-MM-dd}.log");
            var sb = new StringBuilder();
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}]");
            sb.AppendLine("发送给AI:");
            sb.AppendLine(FormatLogValue(state?.InputMessage));
            sb.AppendLine("AI最终回复:");
            sb.AppendLine(FormatLogValue(state?.FinalReply));
            sb.AppendLine($"调用ClearMachineAlarms: {(state?.ClearMachineAlarmsCalled == true ? "是" : "否")}");
            sb.AppendLine(new string('-', 72));
            File.AppendAllText(path, sb.ToString(), Utf8NoBom);
        }

        private static string GetStatePath()
        {
            return Path.Combine(StateRoot, StateFileName);
        }

        private static bool IsSameTrace(AutoClearAlarmState state, string traceId)
        {
            return state != null
                   && !string.IsNullOrWhiteSpace(state.TraceId)
                   && string.Equals(state.TraceId, traceId, StringComparison.OrdinalIgnoreCase);
        }

        private static bool CanAttachToActiveTrace(AutoClearAlarmState state, DateTime now)
        {
            if (state == null || string.IsNullOrWhiteSpace(state.TraceId))
            {
                return false;
            }

            var activeAt = state.LastUpdatedAt == default ? state.StartedAt : state.LastUpdatedAt;
            if (activeAt == default)
            {
                return false;
            }

            return now - activeAt <= ActiveTraceWindow;
        }

        private static string BuildInputText(string errorCode, string prompt)
        {
            var code = TrimPlainText(errorCode, 256);
            var desc = TrimMultilineText(prompt, 4000);

            if (!string.IsNullOrWhiteSpace(code) && !string.IsNullOrWhiteSpace(desc))
            {
                return $"报警代码={code}{Environment.NewLine}内容={desc}";
            }

            if (!string.IsNullOrWhiteSpace(desc))
            {
                return desc;
            }

            return string.IsNullOrWhiteSpace(code) ? "空" : code;
        }

        private static string TrimPlainText(string text, int max)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            var normalized = text.Replace("\r\n", " ").Replace('\n', ' ').Trim();
            if (normalized.Length <= max)
            {
                return normalized;
            }

            return normalized.Substring(0, max) + $"...（后续截断 {normalized.Length - max} 字符）";
        }

        private static string TrimMultilineText(string text, int max)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            var normalized = text
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Trim()
                .Replace("\n", Environment.NewLine);

            if (normalized.Length <= max)
            {
                return normalized;
            }

            return normalized.Substring(0, max) + $"...（后续截断 {normalized.Length - max} 字符）";
        }

        private static string FormatLogValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "空" : value;
        }

        private static void EnsureDir(string path)
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
        }

        private sealed class AutoClearAlarmState
        {
            public string TraceId { get; set; }
            public string InputMessage { get; set; }
            public string FinalReply { get; set; }
            public DateTime StartedAt { get; set; }
            public DateTime LastUpdatedAt { get; set; }
            public bool ClearMachineAlarmsCalled { get; set; }
        }
    }
}
