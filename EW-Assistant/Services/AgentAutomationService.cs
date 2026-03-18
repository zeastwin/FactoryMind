using EW_Assistant.Settings;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace EW_Assistant.Services
{
    public enum AgentTaskStatus
    {
        PendingApproval,
        Queued,
        Running,
        Paused,
        Completed,
        Failed,
        Cancelled,
        Rejected
    }

    public sealed class AgentAutomationTaskInfo
    {
        public string TaskId { get; set; } = string.Empty;
        public string MachineCode { get; set; } = string.Empty;
        public string Lane { get; set; } = "default";
        public AgentTaskStatus Status { get; set; } = AgentTaskStatus.Queued;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public int TotalSteps { get; set; }
        public int CompletedSteps { get; set; }
        public bool RequiresApproval { get; set; }
        public bool HasHighRiskAction { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public sealed class AgentAutomationRuntimeSnapshot
    {
        public bool IsPaused { get; set; }
        public int QueueCount { get; set; }
        public int PendingApprovalCount { get; set; }
        public string RunningTaskId { get; set; } = string.Empty;
        public List<AgentAutomationTaskInfo> Tasks { get; set; } = new List<AgentAutomationTaskInfo>();
    }

    internal enum AgentActionRisk
    {
        ReadOnly,
        Low,
        High
    }

    /// <summary>
    /// AI 自动动作执行中心：负责计划校验、审批、排队、执行与恢复。
    /// </summary>
    public sealed class AgentAutomationService
    {
        private static readonly Lazy<AgentAutomationService> s_lazy =
            new Lazy<AgentAutomationService>(() => new AgentAutomationService());

        private static readonly Dictionary<string, string> s_toolAlias =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["uisnapshot"] = "UiSnapshot",
                ["uiwaitwindow"] = "UiWaitWindow",
                ["uiactbyref"] = "UiActByRef",
                ["uiactbyhwnd"] = "UiActByHwnd",
                ["uiactbyselector"] = "UiActBySelector"
            };

        private readonly object _sync = new object();
        private readonly List<AgentTaskContext> _queue = new List<AgentTaskContext>();
        private readonly Dictionary<string, AgentTaskContext> _tasks = new Dictionary<string, AgentTaskContext>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AgentTaskContext> _pendingApprovals = new Dictionary<string, AgentTaskContext>(StringComparer.OrdinalIgnoreCase);
        private readonly CancellationTokenSource _workerCts = new CancellationTokenSource();
        private bool _moduleConfigSubscribed;

        private bool _workerStarted;
        private bool _queuePaused;
        private int _taskCounter;

        public static AgentAutomationService Instance => s_lazy.Value;
        public static bool ModuleEnabled => ConfigService.IsAgentControlModuleEnabled();
        private const string ModuleDisabledMessage = "智能体控制模块已冻结。";

        public event EventHandler RuntimeChanged;

        private AgentAutomationService()
        {
            if (!_moduleConfigSubscribed)
            {
                ConfigService.ConfigChanged += ConfigService_ConfigChanged;
                _moduleConfigSubscribed = true;
            }

            if (ModuleEnabled)
                EnsureWorkerStarted();
        }

        public AgentAutomationRuntimeSnapshot GetRuntimeSnapshot()
        {
            if (!ModuleEnabled)
            {
                return new AgentAutomationRuntimeSnapshot
                {
                    IsPaused = true,
                    QueueCount = 0,
                    PendingApprovalCount = 0,
                    RunningTaskId = string.Empty,
                    Tasks = new List<AgentAutomationTaskInfo>()
                };
            }

            lock (_sync)
            {
                return new AgentAutomationRuntimeSnapshot
                {
                    IsPaused = _queuePaused,
                    QueueCount = _queue.Count,
                    PendingApprovalCount = _pendingApprovals.Count,
                    RunningTaskId = _tasks.Values.FirstOrDefault(x => x.Status == AgentTaskStatus.Running || x.Status == AgentTaskStatus.Paused)?.TaskId ?? string.Empty,
                    Tasks = _tasks.Values
                        .OrderByDescending(x => x.UpdatedAt)
                        .Take(120)
                        .Select(x => new AgentAutomationTaskInfo
                        {
                            TaskId = x.TaskId,
                            MachineCode = x.MachineCode,
                            Lane = x.Lane,
                            Status = x.Status,
                            CreatedAt = x.CreatedAt,
                            UpdatedAt = x.UpdatedAt,
                            TotalSteps = x.Actions.Count,
                            CompletedSteps = x.CompletedSteps,
                            RequiresApproval = x.RequiresApproval,
                            HasHighRiskAction = x.HasHighRiskAction,
                            Message = x.Message
                        })
                        .ToList()
                };
            }
        }

        public bool PauseQueue()
        {
            if (!ModuleEnabled)
                return false;

            lock (_sync)
            {
                if (_queuePaused)
                    return false;
                _queuePaused = true;
            }
            RaiseRuntimeChanged();
            MainWindow.PostProgramInfo("[AgentAuto] 自动执行队列已暂停。", "warn");
            return true;
        }

        public bool ResumeQueue()
        {
            if (!ModuleEnabled)
                return false;

            lock (_sync)
            {
                if (!_queuePaused)
                    return false;
                _queuePaused = false;
            }
            RaiseRuntimeChanged();
            MainWindow.PostProgramInfo("[AgentAuto] 自动执行队列已恢复。", "ok");
            return true;
        }

        public bool ApproveTask(string taskId)
        {
            if (!ModuleEnabled)
                return false;

            if (string.IsNullOrWhiteSpace(taskId))
                return false;

            AgentTaskContext task;
            lock (_sync)
            {
                if (!_pendingApprovals.TryGetValue(taskId.Trim(), out task) || task == null)
                    return false;

                _pendingApprovals.Remove(task.TaskId);
                task.RequiresApproval = false;
                task.Status = AgentTaskStatus.Queued;
                task.UpdatedAt = DateTime.Now;
                task.Message = "审批通过，已加入队列。";
                _queue.Add(task);
            }

            RaiseRuntimeChanged();
            MainWindow.PostProgramInfo($"[AgentAuto] 已通过审批：{task.TaskId}", "ok");
            return true;
        }

        public bool RejectTask(string taskId)
        {
            if (!ModuleEnabled)
                return false;

            if (string.IsNullOrWhiteSpace(taskId))
                return false;

            AgentTaskContext task;
            lock (_sync)
            {
                if (!_pendingApprovals.TryGetValue(taskId.Trim(), out task) || task == null)
                    return false;

                _pendingApprovals.Remove(task.TaskId);
                task.Status = AgentTaskStatus.Rejected;
                task.UpdatedAt = DateTime.Now;
                task.Message = "审批拒绝，任务结束。";
            }

            var result = AgentAutomationResult.None("审批拒绝，未执行动作。");
            result.TaskId = task.TaskId;
            result.RequiresApproval = true;
            task.Completion.TrySetResult(result);
            _ = NotifyCompletionAsync(task, result);

            RaiseRuntimeChanged();
            MainWindow.PostProgramInfo($"[AgentAuto] 已拒绝任务：{task.TaskId}", "warn");
            return true;
        }

        public bool CancelTask(string taskId)
        {
            if (!ModuleEnabled)
                return false;

            if (string.IsNullOrWhiteSpace(taskId))
                return false;

            AgentTaskContext task;
            lock (_sync)
            {
                if (!_tasks.TryGetValue(taskId.Trim(), out task) || task == null)
                    return false;

                if (task.Status == AgentTaskStatus.Completed ||
                    task.Status == AgentTaskStatus.Failed ||
                    task.Status == AgentTaskStatus.Cancelled ||
                    task.Status == AgentTaskStatus.Rejected)
                {
                    return false;
                }

                task.CancelRequested = true;
                task.Cts.Cancel();

                if (task.Status == AgentTaskStatus.PendingApproval)
                {
                    _pendingApprovals.Remove(task.TaskId);
                    task.Status = AgentTaskStatus.Cancelled;
                    task.UpdatedAt = DateTime.Now;
                    task.Message = "审批前取消。";

                    var pendingResult = AgentAutomationResult.None("任务已取消。");
                    pendingResult.TaskId = task.TaskId;
                    task.Completion.TrySetResult(pendingResult);
                    _ = NotifyCompletionAsync(task, pendingResult);
                }
                else if (task.Status == AgentTaskStatus.Queued)
                {
                    _queue.RemoveAll(x => string.Equals(x.TaskId, task.TaskId, StringComparison.OrdinalIgnoreCase));
                    task.Status = AgentTaskStatus.Cancelled;
                    task.UpdatedAt = DateTime.Now;
                    task.Message = "排队中取消。";

                    var queuedResult = AgentAutomationResult.None("任务已取消。");
                    queuedResult.TaskId = task.TaskId;
                    task.Completion.TrySetResult(queuedResult);
                    _ = NotifyCompletionAsync(task, queuedResult);
                }
                else
                {
                    task.Message = "已请求终止，等待当前步骤中断。";
                    task.UpdatedAt = DateTime.Now;
                }
            }

            RaiseRuntimeChanged();
            MainWindow.PostProgramInfo($"[AgentAuto] 已请求终止任务：{taskId}", "warn");
            return true;
        }

        /// <summary>
        /// 兼容旧入口：入队后在无需审批时等待执行完成。
        /// </summary>
        public async Task<AgentAutomationResult> TryExecuteFromAiTextAsync(
            string aiText,
            string machineCode,
            CancellationToken ct = default)
        {
            if (!ModuleEnabled)
                return AgentAutomationResult.None(ModuleDisabledMessage);

            var accepted = await EnqueueFromAiTextAsync(aiText, machineCode, null, ct).ConfigureAwait(false);
            if (!accepted.Queued || accepted.RequiresApproval || string.IsNullOrWhiteSpace(accepted.TaskId))
                return accepted;

            AgentTaskContext task;
            lock (_sync)
            {
                if (!_tasks.TryGetValue(accepted.TaskId, out task))
                    return accepted;
            }

            try
            {
                return await task.Completion.Task.ConfigureAwait(false);
            }
            catch
            {
                return AgentAutomationResult.None("等待执行结果异常。");
            }
        }

        /// <summary>
        /// 新入口：仅入队，不阻塞调用线程；完成后回调通知。
        /// </summary>
        public Task<AgentAutomationResult> EnqueueFromAiTextAsync(
            string aiText,
            string machineCode,
            Func<AgentAutomationResult, Task> onCompletedAsync,
            CancellationToken ct = default)
        {
            if (!ModuleEnabled)
                return Task.FromResult(AgentAutomationResult.None(ModuleDisabledMessage));

            ct.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(aiText))
                return Task.FromResult(AgentAutomationResult.None("AI 文本为空，跳过执行。"));

            var cfg = ConfigService.Current ?? ConfigService.Load();
            if (cfg == null || !cfg.EnableAgentAutomation)
                return Task.FromResult(AgentAutomationResult.None("智能体自动执行已关闭。"));

            if (!TryParseActionPlanStrict(aiText, out var actions, out var parseMessage))
                return Task.FromResult(AgentAutomationResult.None("动作计划校验失败：" + parseMessage));

            var lane = BuildLane(machineCode);
            var task = new AgentTaskContext
            {
                TaskId = BuildTaskId(),
                MachineCode = machineCode ?? string.Empty,
                Lane = lane,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now,
                Actions = actions,
                HasHighRiskAction = actions.Any(x => x.Risk == AgentActionRisk.High),
                DryRun = cfg.AgentDryRun,
                MaxRetries = Math.Max(0, Math.Min(3, cfg.AgentMaxRetries)),
                VerifyTimeoutMs = Math.Max(200, Math.Min(5000, cfg.AgentActionVerifyTimeoutMs)),
                OnCompletedAsync = onCompletedAsync
            };

            var needApproval = NeedApproval(cfg, task);
            task.RequiresApproval = needApproval;
            task.Status = needApproval ? AgentTaskStatus.PendingApproval : AgentTaskStatus.Queued;
            task.Message = needApproval ? "待审批" : "已入队";

            lock (_sync)
            {
                _tasks[task.TaskId] = task;
                if (needApproval)
                    _pendingApprovals[task.TaskId] = task;
                else
                    _queue.Add(task);

                TrimHistoryNoLock(200);
            }

            RaiseRuntimeChanged();
            MainWindow.PostProgramInfo($"[AgentAuto] 已创建任务：{task.TaskId}，动作 {actions.Count} 条，lane={lane}", "info");

            var accepted = new AgentAutomationResult
            {
                TaskId = task.TaskId,
                Queued = true,
                RequiresApproval = needApproval,
                Executed = false,
                Success = false,
                ActionCount = actions.Count,
                Message = needApproval ? "任务待审批。" : "任务已入队。"
            };
            return Task.FromResult(accepted);
        }

        private bool NeedApproval(AppConfig cfg, AgentTaskContext task)
        {
            if (cfg == null || !cfg.EnableAgentApproval)
                return false;

            var mutatingActionExists = task.Actions.Any(x => x.Risk != AgentActionRisk.ReadOnly);
            if (!mutatingActionExists)
                return false;

            if (cfg.AgentApprovalHighRiskOnly)
                return task.HasHighRiskAction;

            return true;
        }

        private void ConfigService_ConfigChanged(object sender, AppConfig cfg)
        {
            if (ConfigService.IsAgentControlModuleEnabled(cfg))
            {
                EnsureWorkerStarted();
                return;
            }

            CancelTasksForModuleFreeze();
        }

        private void EnsureWorkerStarted()
        {
            lock (_sync)
            {
                if (_workerStarted)
                    return;
                _workerStarted = true;
            }

            _ = Task.Run(WorkerLoopAsync);
        }

        private void CancelTasksForModuleFreeze()
        {
            var completed = new List<(AgentTaskContext Task, AgentAutomationResult Result)>();
            var runningTasks = new List<AgentTaskContext>();

            lock (_sync)
            {
                foreach (var task in _pendingApprovals.Values.ToList())
                {
                    if (IsTerminalStatus(task.Status))
                        continue;

                    task.Status = AgentTaskStatus.Cancelled;
                    task.UpdatedAt = DateTime.Now;
                    task.Message = "智能体控制模块已冻结，任务已取消。";
                    completed.Add((task, BuildModuleFrozenResult(task.TaskId, queued: true)));
                }

                _pendingApprovals.Clear();

                foreach (var task in _queue.ToList())
                {
                    if (IsTerminalStatus(task.Status))
                        continue;

                    task.Status = AgentTaskStatus.Cancelled;
                    task.UpdatedAt = DateTime.Now;
                    task.Message = "智能体控制模块已冻结，任务已取消。";
                    completed.Add((task, BuildModuleFrozenResult(task.TaskId, queued: true)));
                }

                _queue.Clear();
                _queuePaused = false;

                runningTasks = _tasks.Values
                    .Where(x => x.Status == AgentTaskStatus.Running || x.Status == AgentTaskStatus.Paused)
                    .ToList();

                foreach (var task in runningTasks)
                {
                    task.CancelRequested = true;
                    task.UpdatedAt = DateTime.Now;
                    task.Message = "智能体控制模块已冻结，正在终止当前任务。";
                    try { task.Cts.Cancel(); } catch { }
                }
            }

            foreach (var item in completed)
            {
                item.Task.Completion.TrySetResult(item.Result);
                _ = NotifyCompletionAsync(item.Task, item.Result);
            }

            if (completed.Count > 0 || runningTasks.Count > 0)
            {
                MainWindow.PostProgramInfo(
                    $"[AgentAuto] 智能体控制模块已冻结，已取消 {completed.Count} 个待执行任务，终止中 {runningTasks.Count} 个运行中任务。",
                    "warn");
            }

            RaiseRuntimeChanged();
        }

        private async Task WorkerLoopAsync()
        {
            while (!_workerCts.IsCancellationRequested)
            {
                AgentTaskContext next = null;
                lock (_sync)
                {
                    if (!_queuePaused && _queue.Count > 0)
                    {
                        next = _queue[0];
                        _queue.RemoveAt(0);
                        next.Status = AgentTaskStatus.Running;
                        next.UpdatedAt = DateTime.Now;
                        next.Message = "执行中";
                    }
                }

                if (next == null)
                {
                    try
                    {
                        await Task.Delay(150, _workerCts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    continue;
                }

                RaiseRuntimeChanged();

                AgentAutomationResult result;
                try
                {
                    result = await ExecuteTaskAsync(next, _workerCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    result = AgentAutomationResult.None("任务已取消。");
                    result.TaskId = next.TaskId;
                }
                catch (Exception ex)
                {
                    result = AgentAutomationResult.None("执行异常：" + ex.Message);
                    result.TaskId = next.TaskId;
                }

                lock (_sync)
                {
                    if (next.CancelRequested)
                    {
                        next.Status = AgentTaskStatus.Cancelled;
                        next.Message = "任务已取消。";
                    }
                    else if (next.Status == AgentTaskStatus.Running || next.Status == AgentTaskStatus.Paused)
                    {
                        next.Status = result.Success ? AgentTaskStatus.Completed : AgentTaskStatus.Failed;
                        if (string.IsNullOrWhiteSpace(next.Message))
                            next.Message = result.Success ? "执行成功。" : "执行失败。";
                    }

                    next.UpdatedAt = DateTime.Now;
                }

                next.Completion.TrySetResult(result);
                _ = NotifyCompletionAsync(next, result);
                RaiseRuntimeChanged();
            }
        }

        private async Task<AgentAutomationResult> ExecuteTaskAsync(AgentTaskContext task, CancellationToken workerCt)
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(workerCt, task.Cts.Token);
            var ct = linkedCts.Token;

            var lines = new List<string>
            {
                "### UI自动执行结果",
                $"taskId: `{task.TaskId}`，lane: `{task.Lane}`，动作数: `{task.Actions.Count}`"
            };

            if (task.DryRun)
                lines.Add("模式：`dry-run`（非只读动作仅记录，不下发真实操作）");

            var latestSnapshotId = string.Empty;
            var successCount = 0;

            for (int i = 0; i < task.Actions.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                await WaitIfPausedAsync(task, ct).ConfigureAwait(false);

                var stepNo = i + 1;
                var item = task.Actions[i];

                lock (_sync)
                {
                    task.CompletedSteps = i;
                    task.UpdatedAt = DateTime.Now;
                    task.Message = $"步骤 {stepNo}/{task.Actions.Count} 执行中：{BuildToolSummary(item)}";
                }
                RaiseRuntimeChanged();

                JObject res;
                try
                {
                    (res, latestSnapshotId) = await ExecuteStepAsync(task, item, stepNo, latestSnapshotId, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    res = BuildError("AgentAutomationService", "步骤异常：" + ex.Message);
                }

                var ok = IsOk(res);
                if (ok) successCount++;

                var stepMessage = BuildStepMessage(res);
                lines.Add($"{stepNo}. `{BuildToolSummary(item)}` -> {(ok ? "OK" : "FAIL")} {stepMessage}".Trim());
                MainWindow.PostProgramInfo($"[AgentAuto] {task.TaskId} 步骤{stepNo} {(ok ? "成功" : "失败")}：{BuildToolSummary(item)}", ok ? "ok" : "warn");
            }

            lock (_sync)
            {
                task.CompletedSteps = task.Actions.Count;
                task.UpdatedAt = DateTime.Now;
                task.Message = $"执行完成：成功 {successCount}/{task.Actions.Count}";
            }

            lines.Add(string.Empty);
            lines.Add($"执行完成：成功 `{successCount}` / 总计 `{task.Actions.Count}`");

            return new AgentAutomationResult
            {
                TaskId = task.TaskId,
                Queued = false,
                RequiresApproval = false,
                Executed = true,
                Success = successCount == task.Actions.Count,
                ActionCount = task.Actions.Count,
                MarkdownSummary = string.Join(Environment.NewLine, lines),
                Message = $"执行完成：成功 {successCount}/{task.Actions.Count}"
            };
        }

        private async Task WaitIfPausedAsync(AgentTaskContext task, CancellationToken ct)
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();

                bool paused;
                lock (_sync)
                {
                    paused = _queuePaused;
                    if (paused)
                    {
                        task.Status = AgentTaskStatus.Paused;
                        task.UpdatedAt = DateTime.Now;
                        task.Message = "队列暂停中，等待恢复。";
                    }
                    else if (task.Status == AgentTaskStatus.Paused)
                    {
                        task.Status = AgentTaskStatus.Running;
                        task.UpdatedAt = DateTime.Now;
                        task.Message = "队列已恢复，继续执行。";
                    }
                }

                if (!paused)
                    return;

                RaiseRuntimeChanged();
                await Task.Delay(150, ct).ConfigureAwait(false);
            }
        }

        private async Task<(JObject Result, string SnapshotId)> ExecuteStepAsync(
            AgentTaskContext task,
            AgentActionItem item,
            int stepNo,
            string latestSnapshotId,
            CancellationToken ct)
        {
            var client = AgentMcpBridgeClient.Instance;
            var retries = item.Args.Value<int?>("retries") ?? task.MaxRetries;
            retries = Math.Max(0, Math.Min(3, retries));
            var verifyTimeoutMs = item.Args.Value<int?>("verifyTimeoutMs") ?? task.VerifyTimeoutMs;
            verifyTimeoutMs = Math.Max(200, Math.Min(5000, verifyTimeoutMs));
            var verifyTitleContains = item.Args.Value<string>("verifyTitleContains") ?? string.Empty;
            var idempotencyKey = item.Args.Value<string>("idempotencyKey") ?? BuildIdempotencyKey(task.TaskId, stepNo, item.Tool);

            if (task.DryRun && item.Risk != AgentActionRisk.ReadOnly)
            {
                var dryResult = new JObject
                {
                    ["type"] = "ui.act",
                    ["ok"] = true,
                    ["dryRun"] = true,
                    ["message"] = "dry-run 启用，本步骤跳过真实执行。"
                };
                return (dryResult, latestSnapshotId);
            }

            JObject res;
            switch (item.Tool)
            {
                case "UiSnapshot":
                    {
                        var title = item.Args.Value<string>("windowTitleContains");
                        var includeChildren = item.Args.Value<bool?>("includeChildren") ?? false;
                        var maxChildren = item.Args.Value<int?>("maxChildren") ?? 120;
                        res = await client.UiSnapshotAsync(task.Lane, title, includeChildren, maxChildren, ct).ConfigureAwait(false);
                        var snapshotId = res.Value<string>("snapshotId");
                        return (res, string.IsNullOrWhiteSpace(snapshotId) ? latestSnapshotId : snapshotId);
                    }

                case "UiWaitWindow":
                    {
                        var title = item.Args.Value<string>("titleContains") ?? string.Empty;
                        var timeoutMs = item.Args.Value<int?>("timeoutMs") ?? 5000;
                        var pollMs = item.Args.Value<int?>("pollMs") ?? 200;
                        res = await client.UiWaitWindowAsync(title, timeoutMs, pollMs, task.Lane, ct).ConfigureAwait(false);
                        return (res, latestSnapshotId);
                    }

                case "UiActByRef":
                    {
                        var snapshotId = item.Args.Value<string>("snapshotId");
                        if (string.IsNullOrWhiteSpace(snapshotId))
                            snapshotId = latestSnapshotId;

                        if (string.IsNullOrWhiteSpace(snapshotId))
                        {
                            res = BuildError("AgentAutomationService", "UiActByRef 缺少 snapshotId，且前序未生成快照。");
                            return (res, latestSnapshotId);
                        }

                        var refId = item.Args.Value<string>("refId") ?? "TARGET";
                        var action = item.Args.Value<string>("action") ?? "activate";
                        var text = item.Args.Value<string>("text") ?? string.Empty;
                        var confirmed = item.Args.Value<bool?>("confirmed") ?? false;

                        res = await client.UiActByRefAsync(
                            snapshotId,
                            refId,
                            action,
                            text,
                            confirmed,
                            task.Lane,
                            idempotencyKey,
                            retries,
                            verifyTimeoutMs,
                            verifyTitleContains,
                            ct).ConfigureAwait(false);

                        if (!IsOk(res) && NeedSnapshotRecover(res))
                        {
                            var recoverTitle = item.Args.Value<string>("titleContains") ?? verifyTitleContains;
                            var recoverSnap = await client.UiSnapshotAsync(task.Lane, recoverTitle, false, 60, ct).ConfigureAwait(false);
                            var recoverId = recoverSnap.Value<string>("snapshotId") ?? string.Empty;
                            if (!string.IsNullOrWhiteSpace(recoverId))
                            {
                                res = await client.UiActByRefAsync(
                                    recoverId,
                                    refId,
                                    action,
                                    text,
                                    confirmed,
                                    task.Lane,
                                    idempotencyKey + "-recover",
                                    retries,
                                    verifyTimeoutMs,
                                    verifyTitleContains,
                                    ct).ConfigureAwait(false);
                                snapshotId = recoverId;
                            }
                        }

                        return (res, snapshotId);
                    }

                case "UiActByHwnd":
                    {
                        var hwnd = item.Args.Value<long?>("hwnd") ?? 0;
                        var action = item.Args.Value<string>("action") ?? "activate";
                        var text = item.Args.Value<string>("text") ?? string.Empty;
                        var confirmed = item.Args.Value<bool?>("confirmed") ?? false;
                        var x = item.Args.Value<int?>("x");
                        var y = item.Args.Value<int?>("y");

                        res = await client.UiActByHwndAsync(
                            hwnd,
                            action,
                            text,
                            confirmed,
                            task.Lane,
                            idempotencyKey,
                            x,
                            y,
                            retries,
                            verifyTimeoutMs,
                            verifyTitleContains,
                            ct).ConfigureAwait(false);

                        if (!IsOk(res) && NeedSelectorRecover(res) && HasSelectorArgs(item.Args))
                        {
                            res = await client.UiActBySelectorAsync(
                                item.Args.Value<string>("titleContains"),
                                item.Args.Value<string>("className"),
                                item.Args.Value<string>("processName"),
                                item.Args.Value<string>("childTitleContains"),
                                item.Args.Value<string>("childClassName"),
                                item.Args.Value<int?>("windowIndex") ?? 0,
                                action,
                                text,
                                confirmed,
                                task.Lane,
                                idempotencyKey + "-selector-recover",
                                retries,
                                verifyTimeoutMs,
                                verifyTitleContains,
                                ct).ConfigureAwait(false);
                        }

                        return (res, latestSnapshotId);
                    }

                case "UiActBySelector":
                    {
                        var action = item.Args.Value<string>("action") ?? "activate";
                        var text = item.Args.Value<string>("text") ?? string.Empty;
                        var confirmed = item.Args.Value<bool?>("confirmed") ?? false;

                        res = await client.UiActBySelectorAsync(
                            item.Args.Value<string>("titleContains"),
                            item.Args.Value<string>("className"),
                            item.Args.Value<string>("processName"),
                            item.Args.Value<string>("childTitleContains"),
                            item.Args.Value<string>("childClassName"),
                            item.Args.Value<int?>("windowIndex") ?? 0,
                            action,
                            text,
                            confirmed,
                            task.Lane,
                            idempotencyKey,
                            retries,
                            verifyTimeoutMs,
                            verifyTitleContains,
                            ct).ConfigureAwait(false);

                        return (res, latestSnapshotId);
                    }

                default:
                    return (BuildError("AgentAutomationService", "不支持工具：" + item.Tool), latestSnapshotId);
            }
        }

        private static bool HasSelectorArgs(JObject args)
        {
            if (args == null)
                return false;

            return !string.IsNullOrWhiteSpace(args.Value<string>("titleContains"))
                   || !string.IsNullOrWhiteSpace(args.Value<string>("className"))
                   || !string.IsNullOrWhiteSpace(args.Value<string>("processName"))
                   || !string.IsNullOrWhiteSpace(args.Value<string>("childTitleContains"))
                   || !string.IsNullOrWhiteSpace(args.Value<string>("childClassName"));
        }

        private static bool NeedSnapshotRecover(JObject result)
        {
            var msg = (result?.Value<string>("message") ?? string.Empty).ToLowerInvariant();
            var where = (result?.Value<string>("where") ?? string.Empty).ToLowerInvariant();
            return msg.Contains("snapshot")
                   || msg.Contains("快照")
                   || msg.Contains("ref")
                   || where.Contains("uiactbyref");
        }

        private static bool NeedSelectorRecover(JObject result)
        {
            var msg = (result?.Value<string>("message") ?? string.Empty).ToLowerInvariant();
            return msg.Contains("hwnd") || msg.Contains("句柄");
        }

        private static bool IsOk(JObject result) => result?.Value<bool?>("ok") == true;

        private static string BuildStepMessage(JObject result)
        {
            if (result == null)
                return string.Empty;

            return result.Value<string>("message")
                   ?? result.Value<string>("status")
                   ?? result.Value<string>("where")
                   ?? string.Empty;
        }

        private static string BuildToolSummary(AgentActionItem action)
        {
            if (action == null || string.IsNullOrWhiteSpace(action.Tool))
                return string.Empty;

            if (string.Equals(action.Tool, "UiActByRef", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(action.Tool, "UiActByHwnd", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(action.Tool, "UiActBySelector", StringComparison.OrdinalIgnoreCase))
            {
                return action.Tool + "(" + (action.Args.Value<string>("action") ?? "activate") + ")";
            }

            return action.Tool;
        }

        private static string BuildLane(string machineCode)
        {
            var code = string.IsNullOrWhiteSpace(machineCode) ? "default" : machineCode.Trim();
            return "auto-" + code;
        }

        private string BuildTaskId()
        {
            var stamp = DateTime.Now.ToString("yyyyMMddHHmmssfff");
            lock (_sync)
            {
                _taskCounter++;
                return "agt-" + stamp + "-" + _taskCounter.ToString("D4");
            }
        }

        private static string BuildIdempotencyKey(string taskId, int stepNo, string tool)
        {
            var suffix = string.IsNullOrWhiteSpace(tool) ? "act" : tool.ToLowerInvariant();
            return $"{taskId}-s{stepNo}-{suffix}";
        }

        private static bool IsTerminalStatus(AgentTaskStatus status)
        {
            return status == AgentTaskStatus.Completed
                   || status == AgentTaskStatus.Failed
                   || status == AgentTaskStatus.Cancelled
                   || status == AgentTaskStatus.Rejected;
        }

        private static AgentAutomationResult BuildModuleFrozenResult(string taskId, bool queued)
        {
            return new AgentAutomationResult
            {
                TaskId = taskId,
                Queued = queued,
                RequiresApproval = false,
                Executed = false,
                Success = false,
                ActionCount = 0,
                Message = ModuleDisabledMessage
            };
        }

        private void TrimHistoryNoLock(int keep)
        {
            if (_tasks.Count <= keep)
                return;

            var removable = _tasks.Values
                .Where(x => x.Status == AgentTaskStatus.Completed
                            || x.Status == AgentTaskStatus.Failed
                            || x.Status == AgentTaskStatus.Cancelled
                            || x.Status == AgentTaskStatus.Rejected)
                .OrderBy(x => x.UpdatedAt)
                .Take(Math.Max(0, _tasks.Count - keep))
                .ToList();

            foreach (var item in removable)
                _tasks.Remove(item.TaskId);
        }

        private void RaiseRuntimeChanged()
        {
            try
            {
                RuntimeChanged?.Invoke(this, EventArgs.Empty);
            }
            catch
            {
            }
        }

        private static async Task NotifyCompletionAsync(AgentTaskContext task, AgentAutomationResult result)
        {
            if (task?.OnCompletedAsync == null)
                return;

            try
            {
                await task.OnCompletedAsync(result).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("[AgentAuto] 完成回调异常：" + ex.Message, "warn");
            }
        }

        private static JObject BuildError(string where, string message)
        {
            return new JObject
            {
                ["type"] = "error",
                ["where"] = where ?? "AgentAutomationService",
                ["ok"] = false,
                ["message"] = message ?? "unknown"
            };
        }

        private bool TryParseActionPlanStrict(string text, out List<AgentActionItem> actions, out string message)
        {
            actions = new List<AgentActionItem>();
            message = string.Empty;

            var candidates = EnumerateJsonCandidates(text).ToList();
            if (candidates.Count == 0)
            {
                message = "未发现 JSON 动作计划。";
                return false;
            }

            foreach (var candidate in candidates)
            {
                if (TryParseCandidateStrict(candidate, out actions, out message))
                    return actions.Count > 0;
            }

            if (string.IsNullOrWhiteSpace(message))
                message = "动作计划格式不合法。";
            return false;
        }

        private IEnumerable<string> EnumerateJsonCandidates(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                yield break;

            var trimmed = text.Trim();
            if ((trimmed.StartsWith("{") && trimmed.EndsWith("}")) ||
                (trimmed.StartsWith("[") && trimmed.EndsWith("]")))
            {
                yield return trimmed;
            }

            var regex = new Regex(@"```(?:json|agent-action|agent_actions)?\s*([\s\S]*?)```", RegexOptions.IgnoreCase);
            foreach (Match match in regex.Matches(text))
            {
                var block = match.Groups[1].Value?.Trim();
                if (!string.IsNullOrWhiteSpace(block))
                    yield return block;
            }
        }

        private bool TryParseCandidateStrict(string candidate, out List<AgentActionItem> actions, out string message)
        {
            actions = new List<AgentActionItem>();
            message = string.Empty;

            JToken token;
            try
            {
                token = JToken.Parse(candidate);
            }
            catch (Exception ex)
            {
                message = "JSON 解析失败：" + ex.Message;
                return false;
            }

            var nodes = new List<JObject>();
            if (token is JObject obj)
            {
                if (obj["agent_actions"] is JArray aa)
                    nodes.AddRange(aa.OfType<JObject>());
                else if (obj["actions"] is JArray a)
                    nodes.AddRange(a.OfType<JObject>());
                else
                    nodes.Add(obj);
            }
            else if (token is JArray arr)
            {
                nodes.AddRange(arr.OfType<JObject>());
            }

            if (nodes.Count == 0)
            {
                message = "动作数组为空。";
                return false;
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                if (!TryBuildAction(nodes[i], i + 1, out var action, out var reason))
                {
                    message = reason;
                    return false;
                }
                actions.Add(action);
            }

            return true;
        }

        private bool TryBuildAction(JObject node, int index, out AgentActionItem action, out string reason)
        {
            action = null;
            reason = string.Empty;

            if (node == null)
            {
                reason = $"第 {index} 条动作为空。";
                return false;
            }

            var toolRaw = node.Value<string>("tool") ?? node.Value<string>("name");
            if (string.IsNullOrWhiteSpace(toolRaw))
            {
                reason = $"第 {index} 条动作缺少 tool/name。";
                return false;
            }

            if (!s_toolAlias.TryGetValue(toolRaw.Trim(), out var tool))
            {
                reason = $"第 {index} 条动作 tool 不支持：{toolRaw}";
                return false;
            }

            var args = node["args"] as JObject;
            if (args == null)
            {
                args = new JObject();
                foreach (var p in node.Properties())
                {
                    if (string.Equals(p.Name, "tool", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(p.Name, "name", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(p.Name, "args", StringComparison.OrdinalIgnoreCase))
                        continue;
                    args[p.Name] = p.Value;
                }
            }

            if (!TryValidateArgs(tool, args, index, out var normalized, out var risk, out reason))
                return false;

            action = new AgentActionItem
            {
                Tool = tool,
                Args = normalized,
                Risk = risk
            };
            return true;
        }

        private bool TryValidateArgs(string tool, JObject args, int index, out JObject normalized, out AgentActionRisk risk, out string reason)
        {
            normalized = new JObject();
            risk = AgentActionRisk.ReadOnly;
            reason = string.Empty;

            switch (tool)
            {
                case "UiSnapshot":
                    if (!EnsureAllowedArgs(args, index, out reason, "windowTitleContains", "includeChildren", "maxChildren"))
                        return false;
                    normalized["windowTitleContains"] = NormalizeString(args.Value<string>("windowTitleContains"), 120);
                    normalized["includeChildren"] = args.Value<bool?>("includeChildren") ?? false;
                    normalized["maxChildren"] = ClampInt(args, "maxChildren", 10, 300, 120);
                    risk = AgentActionRisk.ReadOnly;
                    return true;

                case "UiWaitWindow":
                    if (!EnsureAllowedArgs(args, index, out reason, "titleContains", "timeoutMs", "pollMs"))
                        return false;
                    var title = NormalizeString(args.Value<string>("titleContains"), 120);
                    if (string.IsNullOrWhiteSpace(title))
                    {
                        reason = $"第 {index} 条 UiWaitWindow 缺少 titleContains。";
                        return false;
                    }
                    normalized["titleContains"] = title;
                    normalized["timeoutMs"] = ClampInt(args, "timeoutMs", 200, 120000, 5000);
                    normalized["pollMs"] = ClampInt(args, "pollMs", 50, 2000, 200);
                    risk = AgentActionRisk.ReadOnly;
                    return true;

                case "UiActByRef":
                    if (!EnsureAllowedArgs(args, index, out reason,
                        "snapshotId", "refId", "action", "text", "confirmed", "idempotencyKey",
                        "retries", "verifyTimeoutMs", "verifyTitleContains",
                        "titleContains", "className", "processName", "windowIndex",
                        "childTitleContains", "childClassName"))
                        return false;
                    return BuildActArgsByRef(args, index, out normalized, out risk, out reason);

                case "UiActByHwnd":
                    if (!EnsureAllowedArgs(args, index, out reason,
                        "hwnd", "action", "text", "confirmed", "idempotencyKey",
                        "x", "y", "retries", "verifyTimeoutMs", "verifyTitleContains",
                        "titleContains", "className", "processName", "windowIndex",
                        "childTitleContains", "childClassName"))
                        return false;
                    return BuildActArgsByHwnd(args, index, out normalized, out risk, out reason);

                case "UiActBySelector":
                    if (!EnsureAllowedArgs(args, index, out reason,
                        "titleContains", "className", "processName",
                        "childTitleContains", "childClassName", "windowIndex",
                        "action", "text", "confirmed", "idempotencyKey",
                        "retries", "verifyTimeoutMs", "verifyTitleContains"))
                        return false;
                    return BuildActArgsBySelector(args, index, out normalized, out risk, out reason);

                default:
                    reason = $"第 {index} 条 tool 不支持：{tool}";
                    return false;
            }
        }

        private static bool BuildActArgsByRef(JObject args, int index, out JObject normalized, out AgentActionRisk risk, out string reason)
        {
            normalized = new JObject();
            risk = AgentActionRisk.Low;
            reason = string.Empty;

            var action = NormalizeAction(args.Value<string>("action"));
            if (string.IsNullOrWhiteSpace(action))
            {
                reason = $"第 {index} 条 UiActByRef 缺少 action。";
                return false;
            }

            var text = args.Value<string>("text") ?? string.Empty;
            if (action == "set_text" && string.IsNullOrWhiteSpace(text))
            {
                reason = $"第 {index} 条 UiActByRef 的 set_text 缺少 text。";
                return false;
            }

            normalized["snapshotId"] = NormalizeString(args.Value<string>("snapshotId"), 128);
            normalized["refId"] = NormalizeString(args.Value<string>("refId"), 64);
            if (string.IsNullOrWhiteSpace(normalized.Value<string>("refId")))
                normalized["refId"] = "TARGET";
            normalized["action"] = action;
            normalized["text"] = text;
            normalized["confirmed"] = args.Value<bool?>("confirmed") ?? false;
            normalized["idempotencyKey"] = NormalizeString(args.Value<string>("idempotencyKey"), 128);
            normalized["retries"] = ClampInt(args, "retries", 0, 3, 1);
            normalized["verifyTimeoutMs"] = ClampInt(args, "verifyTimeoutMs", 200, 5000, 900);
            normalized["verifyTitleContains"] = NormalizeString(args.Value<string>("verifyTitleContains"), 120);
            normalized["titleContains"] = NormalizeString(args.Value<string>("titleContains"), 120);
            normalized["className"] = NormalizeString(args.Value<string>("className"), 120);
            normalized["processName"] = NormalizeString(args.Value<string>("processName"), 120);
            normalized["windowIndex"] = ClampInt(args, "windowIndex", 0, 20, 0);
            normalized["childTitleContains"] = NormalizeString(args.Value<string>("childTitleContains"), 120);
            normalized["childClassName"] = NormalizeString(args.Value<string>("childClassName"), 120);

            risk = action == "close" ? AgentActionRisk.High : AgentActionRisk.Low;
            return true;
        }

        private static bool BuildActArgsByHwnd(JObject args, int index, out JObject normalized, out AgentActionRisk risk, out string reason)
        {
            normalized = new JObject();
            risk = AgentActionRisk.Low;
            reason = string.Empty;

            var hwnd = args.Value<long?>("hwnd") ?? 0;
            if (hwnd <= 0)
            {
                reason = $"第 {index} 条 UiActByHwnd 缺少有效 hwnd。";
                return false;
            }

            var action = NormalizeAction(args.Value<string>("action"));
            if (string.IsNullOrWhiteSpace(action))
            {
                reason = $"第 {index} 条 UiActByHwnd 缺少 action。";
                return false;
            }

            var text = args.Value<string>("text") ?? string.Empty;
            if (action == "set_text" && string.IsNullOrWhiteSpace(text))
            {
                reason = $"第 {index} 条 UiActByHwnd 的 set_text 缺少 text。";
                return false;
            }

            normalized["hwnd"] = hwnd;
            normalized["action"] = action;
            normalized["text"] = text;
            normalized["confirmed"] = args.Value<bool?>("confirmed") ?? false;
            normalized["idempotencyKey"] = NormalizeString(args.Value<string>("idempotencyKey"), 128);
            normalized["x"] = args["x"]?.Type == JTokenType.Null ? null : args.Value<int?>("x");
            normalized["y"] = args["y"]?.Type == JTokenType.Null ? null : args.Value<int?>("y");
            normalized["retries"] = ClampInt(args, "retries", 0, 3, 1);
            normalized["verifyTimeoutMs"] = ClampInt(args, "verifyTimeoutMs", 200, 5000, 900);
            normalized["verifyTitleContains"] = NormalizeString(args.Value<string>("verifyTitleContains"), 120);
            normalized["titleContains"] = NormalizeString(args.Value<string>("titleContains"), 120);
            normalized["className"] = NormalizeString(args.Value<string>("className"), 120);
            normalized["processName"] = NormalizeString(args.Value<string>("processName"), 120);
            normalized["windowIndex"] = ClampInt(args, "windowIndex", 0, 20, 0);
            normalized["childTitleContains"] = NormalizeString(args.Value<string>("childTitleContains"), 120);
            normalized["childClassName"] = NormalizeString(args.Value<string>("childClassName"), 120);

            risk = action == "close" ? AgentActionRisk.High : AgentActionRisk.Low;
            return true;
        }

        private static bool BuildActArgsBySelector(JObject args, int index, out JObject normalized, out AgentActionRisk risk, out string reason)
        {
            normalized = new JObject();
            risk = AgentActionRisk.Low;
            reason = string.Empty;

            var titleContains = NormalizeString(args.Value<string>("titleContains"), 120);
            var className = NormalizeString(args.Value<string>("className"), 120);
            var processName = NormalizeString(args.Value<string>("processName"), 120);
            var childTitleContains = NormalizeString(args.Value<string>("childTitleContains"), 120);
            var childClassName = NormalizeString(args.Value<string>("childClassName"), 120);

            if (string.IsNullOrWhiteSpace(titleContains) &&
                string.IsNullOrWhiteSpace(className) &&
                string.IsNullOrWhiteSpace(processName) &&
                string.IsNullOrWhiteSpace(childTitleContains) &&
                string.IsNullOrWhiteSpace(childClassName))
            {
                reason = $"第 {index} 条 UiActBySelector 缺少选择器字段。";
                return false;
            }

            var action = NormalizeAction(args.Value<string>("action"));
            if (string.IsNullOrWhiteSpace(action))
            {
                reason = $"第 {index} 条 UiActBySelector 缺少 action。";
                return false;
            }

            var text = args.Value<string>("text") ?? string.Empty;
            if (action == "set_text" && string.IsNullOrWhiteSpace(text))
            {
                reason = $"第 {index} 条 UiActBySelector 的 set_text 缺少 text。";
                return false;
            }

            normalized["titleContains"] = titleContains;
            normalized["className"] = className;
            normalized["processName"] = processName;
            normalized["childTitleContains"] = childTitleContains;
            normalized["childClassName"] = childClassName;
            normalized["windowIndex"] = ClampInt(args, "windowIndex", 0, 20, 0);
            normalized["action"] = action;
            normalized["text"] = text;
            normalized["confirmed"] = args.Value<bool?>("confirmed") ?? false;
            normalized["idempotencyKey"] = NormalizeString(args.Value<string>("idempotencyKey"), 128);
            normalized["retries"] = ClampInt(args, "retries", 0, 3, 1);
            normalized["verifyTimeoutMs"] = ClampInt(args, "verifyTimeoutMs", 200, 5000, 900);
            normalized["verifyTitleContains"] = NormalizeString(args.Value<string>("verifyTitleContains"), 120);

            risk = action == "close" ? AgentActionRisk.High : AgentActionRisk.Low;
            return true;
        }

        private static bool EnsureAllowedArgs(JObject args, int index, out string reason, params string[] allowed)
        {
            reason = string.Empty;
            var set = new HashSet<string>(allowed ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (var p in args.Properties())
            {
                if (!set.Contains(p.Name))
                {
                    reason = $"第 {index} 条动作包含未允许字段：{p.Name}";
                    return false;
                }
            }
            return true;
        }

        private static string NormalizeAction(string raw)
        {
            var value = (raw ?? string.Empty).Trim().ToLowerInvariant();
            return value switch
            {
                "activate" or "focus" or "激活" or "聚焦" => "activate",
                "click" or "单击" or "点击" => "click",
                "set_text" or "type" or "输入" or "写入" => "set_text",
                "close" or "关闭" => "close",
                _ => string.Empty
            };
        }

        private static string NormalizeString(string value, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;
            var text = value.Trim();
            return text.Length <= maxLen ? text : text.Substring(0, maxLen);
        }

        private static int ClampInt(JObject args, string key, int min, int max, int fallback)
        {
            var token = args?[key];
            if (token == null || token.Type == JTokenType.Null)
                return fallback;

            int value;
            if (token.Type == JTokenType.Integer)
                value = token.Value<int>();
            else if (token.Type == JTokenType.String && int.TryParse(token.Value<string>(), out var parsed))
                value = parsed;
            else
                return fallback;

            if (value < min) value = min;
            if (value > max) value = max;
            return value;
        }

        private sealed class AgentActionItem
        {
            public string Tool { get; set; } = string.Empty;
            public JObject Args { get; set; } = new JObject();
            public AgentActionRisk Risk { get; set; } = AgentActionRisk.ReadOnly;
        }

        private sealed class AgentTaskContext
        {
            public string TaskId { get; set; } = string.Empty;
            public string MachineCode { get; set; } = string.Empty;
            public string Lane { get; set; } = "default";
            public DateTime CreatedAt { get; set; }
            public DateTime UpdatedAt { get; set; }
            public List<AgentActionItem> Actions { get; set; } = new List<AgentActionItem>();
            public AgentTaskStatus Status { get; set; } = AgentTaskStatus.Queued;
            public bool RequiresApproval { get; set; }
            public bool HasHighRiskAction { get; set; }
            public bool DryRun { get; set; }
            public int MaxRetries { get; set; }
            public int VerifyTimeoutMs { get; set; }
            public int CompletedSteps { get; set; }
            public string Message { get; set; } = string.Empty;
            public bool CancelRequested { get; set; }
            public CancellationTokenSource Cts { get; } = new CancellationTokenSource();
            public TaskCompletionSource<AgentAutomationResult> Completion { get; } =
                new TaskCompletionSource<AgentAutomationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            public Func<AgentAutomationResult, Task> OnCompletedAsync { get; set; }
        }
    }

    public sealed class AgentAutomationResult
    {
        public string TaskId { get; set; } = string.Empty;
        public bool Queued { get; set; }
        public bool RequiresApproval { get; set; }
        public bool Executed { get; set; }
        public bool Success { get; set; }
        public int ActionCount { get; set; }
        public string MarkdownSummary { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;

        public static AgentAutomationResult None(string message)
        {
            return new AgentAutomationResult
            {
                TaskId = string.Empty,
                Queued = false,
                RequiresApproval = false,
                Executed = false,
                Success = false,
                Message = message ?? string.Empty
            };
        }
    }
}
