using McpServer;
using ModelContextProtocol.Server;
using Newtonsoft.Json;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace EW_Assistant.McpTools
{
    [McpServerToolType]
    public static class WindowsUiTools
    {
        private const uint WM_SETTEXT = 0x000C;
        private const uint WM_CLOSE = 0x0010;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const string ModuleDisabledMessage = "智能体控制模块已冻结。";
        private static readonly TimeSpan TopWindowCacheTtl = TimeSpan.FromMilliseconds(400);

        private static readonly object s_cacheLock = new();
        private static List<WindowNode> s_cachedTopWindows = new();
        private static DateTime s_cachedTopWindowsAtUtc = DateTime.MinValue;
        private static int s_cachedFingerprint;
        private static int s_monitorVersion;
        private static long s_cacheHitCount;
        private static long s_cacheMissCount;

        [McpServerTool, Description(
            "采集 Windows 结构化 UI 快照，返回 snapshotId 与 ref 列表（优先使用 ref 驱动动作）。\n" +
            "参数：lane 为会话通道；windowTitleContains 可限定目标窗口；includeChildren 控制是否采集子控件。")]
        public static async Task<string> UiSnapshot(
            [Description("会话通道标识，同一 lane 串行执行。")] string lane = "default",
            [Description("目标窗口标题包含关键字，可空。")] string windowTitleContains = null,
            [Description("是否采集目标窗口的子控件。")] bool includeChildren = true,
            [Description("子控件采集上限，范围建议 10~300。")] int maxChildren = 120)
        {
            if (!Base.IsAgentControlModuleEnabled())
                return BuildError(nameof(UiSnapshot), ModuleDisabledMessage);

            return await UiLaneScheduler.RunAsync(lane, () =>
            {
                var laneKey = UiLaneScheduler.NormalizeLane(lane);
                var childrenLimit = Math.Clamp(maxChildren, 10, 300);

                var windows = GetTopWindows(forceRefresh: false);
                if (windows.Count == 0)
                {
                    var empty = JsonConvert.SerializeObject(new
                    {
                        type = "ui.snapshot",
                        ok = false,
                        lane = laneKey,
                        message = "未发现可见窗口。"
                    });
                    ToolCallLogger.Log(nameof(UiSnapshot), new { lane, windowTitleContains, includeChildren, maxChildren }, empty);
                    return Task.FromResult(empty);
                }

                var foreground = ToHwndLong(GetForegroundWindow());
                var target = SelectTargetWindow(windows, foreground, windowTitleContains);
                var refMap = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

                var windowsWithRef = new List<object>();
                for (var i = 0; i < windows.Count; i++)
                {
                    var item = windows[i];
                    var refId = $"W{i + 1}";
                    refMap[refId] = item.Hwnd;
                    windowsWithRef.Add(new
                    {
                        refId,
                        item.Hwnd,
                        item.Title,
                        item.ClassName,
                        item.ProcessName,
                        item.Left,
                        item.Top,
                        item.Width,
                        item.Height,
                        item.Enabled,
                        item.Visible,
                        isForeground = item.Hwnd == foreground,
                        selector = new
                        {
                            titleContains = item.Title,
                            className = item.ClassName,
                            processName = item.ProcessName,
                            windowIndex = i
                        }
                    });
                }

                var childrenWithRef = new List<object>();
                if (includeChildren && target != null)
                {
                    var children = EnumerateChildWindows(new IntPtr(target.Hwnd), childrenLimit);
                    for (var i = 0; i < children.Count; i++)
                    {
                        var child = children[i];
                        var refId = $"C{i + 1}";
                        refMap[refId] = child.Hwnd;
                        childrenWithRef.Add(new
                        {
                            refId,
                            child.Hwnd,
                            child.Title,
                            child.ClassName,
                            child.ProcessName,
                            child.Left,
                            child.Top,
                            child.Width,
                            child.Height,
                            child.Enabled,
                            child.Visible,
                            selector = new
                            {
                                titleContains = target.Title,
                                className = target.ClassName,
                                processName = target.ProcessName,
                                childTitleContains = child.Title,
                                childClassName = child.ClassName,
                                windowIndex = 0
                            }
                        });
                    }
                }

                if (target != null)
                    refMap["TARGET"] = target.Hwnd;

                var snapshot = UiSnapshotStore.Create(laneKey, refMap);
                var result = JsonConvert.SerializeObject(new
                {
                    type = "ui.snapshot",
                    ok = true,
                    lane = laneKey,
                    snapshotId = snapshot.SnapshotId,
                    capturedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    monitorVersion = GetMonitorVersion(),
                    target = target == null
                        ? null
                        : new
                        {
                            refId = "TARGET",
                            target.Hwnd,
                            target.Title,
                            target.ClassName,
                            target.ProcessName,
                            target.Left,
                            target.Top,
                            target.Width,
                            target.Height
                        },
                    windows = windowsWithRef,
                    children = childrenWithRef,
                    tips = "推荐使用 selector+ref 双策略：先 snapshot，再 act；ref 失效时回退 selector。"
                });
                ToolCallLogger.Log(nameof(UiSnapshot), new { lane, windowTitleContains, includeChildren, maxChildren = childrenLimit }, result);
                return Task.FromResult(result);
            }).ConfigureAwait(false);
        }

        [McpServerTool, Description(
            "按 snapshot ref 执行 UI 动作。支持 action：activate/click/set_text/close。\n" +
            "支持 retries 与 verifyTimeoutMs，用于动作后验收与自动重试。")]
        public static async Task<string> UiActByRef(
            [Description("快照 ID，来自 UiSnapshot 返回。")] string snapshotId = null,
            [Description("元素引用 ID，例如 TARGET、W1、C3。")] string refId = null,
            [Description("动作名：activate/click/set_text/close。")] string action = null,
            [Description("set_text 时写入文本。")] string text = null,
            [Description("close 等高风险动作需显式确认。")] bool confirmed = false,
            [Description("会话通道标识，同一 lane 串行执行。")] string lane = "default",
            [Description("幂等键。相同 lane+key 在有效期内直接复用结果。")] string idempotencyKey = null,
            [Description("动作失败时重试次数（0~3）。")] int retries = 1,
            [Description("动作验收超时（毫秒，200~5000）。")] int verifyTimeoutMs = 900,
            [Description("验收时可选标题关键字。")] string verifyTitleContains = null)
        {
            if (!Base.IsAgentControlModuleEnabled())
                return BuildError(nameof(UiActByRef), ModuleDisabledMessage);

            return await UiLaneScheduler.RunAsync(lane, () =>
            {
                if (UiSnapshotStore.TryGetCachedAction(lane, idempotencyKey, out var cached))
                {
                    var dedup = BuildDeduplicatedResult(cached);
                    ToolCallLogger.Log(nameof(UiActByRef), new { snapshotId, refId, action, lane, idempotencyKey }, dedup);
                    return Task.FromResult(dedup);
                }

                if (!UiSnapshotStore.TryResolveRef(snapshotId, refId, out var hwnd, out var reason))
                {
                    var err = BuildError("UiActByRef", reason);
                    ToolCallLogger.Log(nameof(UiActByRef), new { snapshotId, refId, action, lane, idempotencyKey }, null, reason);
                    return Task.FromResult(err);
                }

                var result = ExecuteActionWithVerify(
                    hwnd: hwnd,
                    action: action,
                    text: text,
                    confirmed: confirmed,
                    lane: lane,
                    source: refId,
                    x: null,
                    y: null,
                    retries: retries,
                    verifyTimeoutMs: verifyTimeoutMs,
                    verifyTitleContains: verifyTitleContains);

                UiSnapshotStore.PutCachedAction(lane, idempotencyKey, result);
                ToolCallLogger.Log(nameof(UiActByRef), new { snapshotId, refId, action, text, confirmed, lane, idempotencyKey, retries, verifyTimeoutMs, verifyTitleContains }, result);
                return Task.FromResult(result);
            }).ConfigureAwait(false);
        }

        [McpServerTool, Description(
            "按窗口句柄执行 UI 动作。支持 action：activate/click/set_text/close。\n" +
            "支持 retries 与 verifyTimeoutMs，用于动作后验收与自动重试。")]
        public static async Task<string> UiActByHwnd(
            [Description("窗口句柄（十进制），例如 131072。")] long hwnd = 0,
            [Description("动作名：activate/click/set_text/close。")] string action = null,
            [Description("set_text 时写入文本。")] string text = null,
            [Description("close 等高风险动作需显式确认。")] bool confirmed = false,
            [Description("会话通道标识，同一 lane 串行执行。")] string lane = "default",
            [Description("幂等键。相同 lane+key 在有效期内直接复用结果。")] string idempotencyKey = null,
            [Description("click 时可选 X 坐标（屏幕坐标）。")] int? x = null,
            [Description("click 时可选 Y 坐标（屏幕坐标）。")] int? y = null,
            [Description("动作失败时重试次数（0~3）。")] int retries = 1,
            [Description("动作验收超时（毫秒，200~5000）。")] int verifyTimeoutMs = 900,
            [Description("验收时可选标题关键字。")] string verifyTitleContains = null)
        {
            if (!Base.IsAgentControlModuleEnabled())
                return BuildError(nameof(UiActByHwnd), ModuleDisabledMessage);

            return await UiLaneScheduler.RunAsync(lane, () =>
            {
                if (hwnd == 0)
                {
                    var err = BuildError("UiActByHwnd", "缺少 hwnd。");
                    ToolCallLogger.Log(nameof(UiActByHwnd), new { hwnd, action, text, confirmed, lane, idempotencyKey, x, y }, null, "缺少 hwnd");
                    return Task.FromResult(err);
                }

                if (UiSnapshotStore.TryGetCachedAction(lane, idempotencyKey, out var cached))
                {
                    var dedup = BuildDeduplicatedResult(cached);
                    ToolCallLogger.Log(nameof(UiActByHwnd), new { hwnd, action, lane, idempotencyKey }, dedup);
                    return Task.FromResult(dedup);
                }

                var result = ExecuteActionWithVerify(
                    hwnd: hwnd,
                    action: action,
                    text: text,
                    confirmed: confirmed,
                    lane: lane,
                    source: "hwnd",
                    x: x,
                    y: y,
                    retries: retries,
                    verifyTimeoutMs: verifyTimeoutMs,
                    verifyTitleContains: verifyTitleContains);

                UiSnapshotStore.PutCachedAction(lane, idempotencyKey, result);
                ToolCallLogger.Log(nameof(UiActByHwnd), new { hwnd, action, text, confirmed, lane, idempotencyKey, x, y, retries, verifyTimeoutMs, verifyTitleContains }, result);
                return Task.FromResult(result);
            }).ConfigureAwait(false);
        }

        [McpServerTool, Description(
            "按稳定 selector 执行动作。可用字段：titleContains/className/processName/childTitleContains/childClassName/windowIndex。")]
        public static async Task<string> UiActBySelector(
            [Description("窗口标题关键字，可空。")] string titleContains = null,
            [Description("窗口类名，可空。")] string className = null,
            [Description("进程名，可空。")] string processName = null,
            [Description("子控件标题关键字，可空。")] string childTitleContains = null,
            [Description("子控件类名，可空。")] string childClassName = null,
            [Description("命中多个窗口时取第几个（0-based）。")] int windowIndex = 0,
            [Description("动作名：activate/click/set_text/close。")] string action = null,
            [Description("set_text 时写入文本。")] string text = null,
            [Description("close 等高风险动作需显式确认。")] bool confirmed = false,
            [Description("会话通道标识，同一 lane 串行执行。")] string lane = "default",
            [Description("幂等键。相同 lane+key 在有效期内直接复用结果。")] string idempotencyKey = null,
            [Description("动作失败时重试次数（0~3）。")] int retries = 1,
            [Description("动作验收超时（毫秒，200~5000）。")] int verifyTimeoutMs = 900,
            [Description("验收时可选标题关键字。")] string verifyTitleContains = null)
        {
            if (!Base.IsAgentControlModuleEnabled())
                return BuildError(nameof(UiActBySelector), ModuleDisabledMessage);

            return await UiLaneScheduler.RunAsync(lane, () =>
            {
                if (UiSnapshotStore.TryGetCachedAction(lane, idempotencyKey, out var cached))
                {
                    var dedup = BuildDeduplicatedResult(cached);
                    ToolCallLogger.Log(nameof(UiActBySelector), new { titleContains, className, processName, childTitleContains, childClassName, windowIndex, action, lane, idempotencyKey }, dedup);
                    return Task.FromResult(dedup);
                }

                var windows = ResolveWindowsBySelector(titleContains, className, processName);
                if (windows.Count == 0)
                {
                    var err = BuildError("UiActBySelector", "未匹配到目标窗口。", new { titleContains, className, processName });
                    ToolCallLogger.Log(nameof(UiActBySelector), new { titleContains, className, processName, childTitleContains, childClassName, windowIndex, action, lane, idempotencyKey }, err, "selector no match");
                    return Task.FromResult(err);
                }

                var idx = Math.Clamp(windowIndex, 0, windows.Count - 1);
                var selectedWindow = windows[idx];
                var selectedHwnd = selectedWindow.Hwnd;
                var selectorSource = "selector-window";

                if (!string.IsNullOrWhiteSpace(childTitleContains) || !string.IsNullOrWhiteSpace(childClassName))
                {
                    var childCandidates = EnumerateChildWindows(new IntPtr(selectedWindow.Hwnd), 300)
                        .Where(c =>
                            (string.IsNullOrWhiteSpace(childTitleContains) || ContainsIgnoreCase(c.Title, childTitleContains)) &&
                            (string.IsNullOrWhiteSpace(childClassName) || ContainsIgnoreCase(c.ClassName, childClassName)))
                        .ToList();

                    if (childCandidates.Count == 0)
                    {
                        var err = BuildError("UiActBySelector", "窗口已命中，但未匹配到子控件。", new
                        {
                            titleContains,
                            className,
                            processName,
                            childTitleContains,
                            childClassName,
                            windowIndex = idx
                        });
                        ToolCallLogger.Log(nameof(UiActBySelector), new { titleContains, className, processName, childTitleContains, childClassName, windowIndex, action, lane, idempotencyKey }, err, "selector child no match");
                        return Task.FromResult(err);
                    }

                    selectedHwnd = childCandidates[0].Hwnd;
                    selectorSource = "selector-child";
                }

                var result = ExecuteActionWithVerify(
                    hwnd: selectedHwnd,
                    action: action,
                    text: text,
                    confirmed: confirmed,
                    lane: lane,
                    source: selectorSource,
                    x: null,
                    y: null,
                    retries: retries,
                    verifyTimeoutMs: verifyTimeoutMs,
                    verifyTitleContains: verifyTitleContains);

                UiSnapshotStore.PutCachedAction(lane, idempotencyKey, result);
                ToolCallLogger.Log(nameof(UiActBySelector), new { titleContains, className, processName, childTitleContains, childClassName, windowIndex = idx, selectedHwnd, action, text, confirmed, lane, idempotencyKey, retries, verifyTimeoutMs, verifyTitleContains }, result);
                return Task.FromResult(result);
            }).ConfigureAwait(false);
        }

        [McpServerTool, Description("等待指定标题关键字的窗口出现，常用于动作前置同步。")]
        public static async Task<string> UiWaitWindow(
            [Description("窗口标题关键字。")] string titleContains = null,
            [Description("超时时间（毫秒），默认 5000。")] int timeoutMs = 5000,
            [Description("轮询间隔（毫秒），默认 200。")] int pollMs = 200,
            [Description("会话通道标识，同一 lane 串行执行。")] string lane = "default")
        {
            if (!Base.IsAgentControlModuleEnabled())
                return BuildError(nameof(UiWaitWindow), ModuleDisabledMessage);

            return await UiLaneScheduler.RunAsync(lane, async () =>
            {
                if (string.IsNullOrWhiteSpace(titleContains))
                {
                    var err = BuildError("UiWaitWindow", "缺少 titleContains。");
                    ToolCallLogger.Log(nameof(UiWaitWindow), new { titleContains, timeoutMs, pollMs, lane }, null, "缺少 titleContains");
                    return err;
                }

                var timeout = Math.Clamp(timeoutMs, 200, 120000);
                var interval = Math.Clamp(pollMs, 50, 2000);
                var deadline = DateTime.UtcNow.AddMilliseconds(timeout);

                while (DateTime.UtcNow <= deadline)
                {
                    var windows = GetTopWindows(forceRefresh: true);
                    var found = windows.FirstOrDefault(w => ContainsIgnoreCase(w.Title, titleContains));
                    if (found != null)
                    {
                        var ok = JsonConvert.SerializeObject(new
                        {
                            type = "ui.wait",
                            ok = true,
                            lane = UiLaneScheduler.NormalizeLane(lane),
                            titleContains,
                            hwnd = found.Hwnd,
                            title = found.Title
                        });
                        ToolCallLogger.Log(nameof(UiWaitWindow), new { titleContains, timeoutMs = timeout, pollMs = interval, lane }, ok);
                        return ok;
                    }

                    await Task.Delay(interval).ConfigureAwait(false);
                }

                var timeoutResult = JsonConvert.SerializeObject(new
                {
                    type = "ui.wait",
                    ok = false,
                    lane = UiLaneScheduler.NormalizeLane(lane),
                    titleContains,
                    message = "超时未找到窗口。"
                });
                ToolCallLogger.Log(nameof(UiWaitWindow), new { titleContains, timeoutMs = timeout, pollMs = interval, lane }, timeoutResult, "timeout");
                return timeoutResult;
            }).ConfigureAwait(false);
        }

        [McpServerTool, Description("返回 UI 监控缓存状态（用于增量快照调优）。")]
        public static async Task<string> UiMonitorStatus(
            [Description("true 时强制刷新窗口缓存。")] bool forceRefresh = false,
            [Description("会话通道标识，同一 lane 串行执行。")] string lane = "default")
        {
            if (!Base.IsAgentControlModuleEnabled())
                return BuildError(nameof(UiMonitorStatus), ModuleDisabledMessage);

            return await UiLaneScheduler.RunAsync(lane, () =>
            {
                var windows = GetTopWindows(forceRefresh);
                var status = JsonConvert.SerializeObject(new
                {
                    type = "ui.monitor",
                    ok = true,
                    lane = UiLaneScheduler.NormalizeLane(lane),
                    monitorVersion = GetMonitorVersion(),
                    windowCount = windows.Count,
                    cache = new
                    {
                        hit = Interlocked.Read(ref s_cacheHitCount),
                        miss = Interlocked.Read(ref s_cacheMissCount),
                        lastRefreshUtc = s_cachedTopWindowsAtUtc.ToString("O"),
                        ttlMs = (int)TopWindowCacheTtl.TotalMilliseconds
                    }
                });
                ToolCallLogger.Log(nameof(UiMonitorStatus), new { forceRefresh, lane }, status);
                return Task.FromResult(status);
            }).ConfigureAwait(false);
        }

        [McpServerTool, Description(
            "执行本地通用命令。\n" +
            "commandType 当前支持 mouse；mouse 的 operation 支持 move、move_click、move_double_click、move_right_click。\n" +
            "后续可扩展 keyboard、shell 等类别而不改变调用协议。")]
        public static async Task<string> UiCommand(
            [Description("命令类别。当前支持 mouse。")] string commandType = "mouse",
            [Description("命令操作名。mouse 当前支持 move、move_click、move_double_click、move_right_click。")] string operation = "move",
            [Description("屏幕绝对 X 坐标，可空。")] int? x = null,
            [Description("屏幕绝对 Y 坐标，可空。")] int? y = null,
            [Description("0-1000 相对 X 坐标，可空。")] int? relativeX = null,
            [Description("0-1000 相对 Y 坐标，可空。")] int? relativeY = null,
            [Description("截图范围左边界，可空；为空时默认虚拟屏幕。")] int? captureLeft = null,
            [Description("截图范围上边界，可空；为空时默认虚拟屏幕。")] int? captureTop = null,
            [Description("截图范围宽度，可空；为空时默认虚拟屏幕。")] int? captureWidth = null,
            [Description("截图范围高度，可空；为空时默认虚拟屏幕。")] int? captureHeight = null,
            [Description("键盘输入文本；供 keyboard 类命令后续扩展使用。")] string text = null,
            [Description("按键数组；供 keyboard 类命令后续扩展使用。")] string[] keys = null,
            [Description("修饰键数组；供 keyboard 类命令后续扩展使用。")] string[] modifiers = null,
            [Description("命令行内容；供 shell 类命令后续扩展使用。")] string commandLine = null,
            [Description("工作目录；供 shell 类命令后续扩展使用。")] string workingDirectory = null,
            [Description("目标窗口标题关键字；供 window/shell/keyboard 类命令后续扩展使用。")] string targetWindowTitleContains = null,
            [Description("会话通道标识，同一 lane 串行执行。")] string lane = "default")
        {
            if (!Base.IsAgentControlModuleEnabled())
                return BuildError(nameof(UiCommand), ModuleDisabledMessage);

            var normalizedCommandType = NormalizeCommandType(commandType);
            if (string.IsNullOrWhiteSpace(normalizedCommandType))
            {
                var err = BuildError("UiCommand", "commandType 当前仅支持 mouse。", new
                {
                    commandType
                });
                ToolCallLogger.Log(nameof(UiCommand), new
                {
                    commandType,
                    operation,
                    x,
                    y,
                    relativeX,
                    relativeY,
                    captureLeft,
                    captureTop,
                    captureWidth,
                    captureHeight,
                    text,
                    keys,
                    modifiers,
                    commandLine,
                    workingDirectory,
                    targetWindowTitleContains,
                    lane
                }, err, "invalid commandType");
                return err;
            }

            if (!string.Equals(normalizedCommandType, "mouse", StringComparison.Ordinal))
            {
                var err = BuildError("UiCommand", $"commandType={normalizedCommandType} 暂未实现。", new
                {
                    commandType = normalizedCommandType,
                    operation,
                    text,
                    keys,
                    modifiers,
                    commandLine,
                    workingDirectory,
                    targetWindowTitleContains
                });
                ToolCallLogger.Log(nameof(UiCommand), new
                {
                    commandType = normalizedCommandType,
                    operation,
                    x,
                    y,
                    relativeX,
                    relativeY,
                    captureLeft,
                    captureTop,
                    captureWidth,
                    captureHeight,
                    text,
                    keys,
                    modifiers,
                    commandLine,
                    workingDirectory,
                    targetWindowTitleContains,
                    lane
                }, err, "not implemented");
                return err;
            }

            return await ExecuteMouseCommandAsync(
                operation: operation,
                x: x,
                y: y,
                relativeX: relativeX,
                relativeY: relativeY,
                captureLeft: captureLeft,
                captureTop: captureTop,
                captureWidth: captureWidth,
                captureHeight: captureHeight,
                lane: lane).ConfigureAwait(false);
        }

        private static string ExecuteActionWithVerify(
            long hwnd,
            string action,
            string text,
            bool confirmed,
            string lane,
            string source,
            int? x,
            int? y,
            int retries,
            int verifyTimeoutMs,
            string verifyTitleContains)
        {
            var policy = UiActionPolicy.Evaluate(action, confirmed);
            if (!policy.allowed)
                return BuildError("UiAct", policy.reason, new { action, risk = policy.risk.ToString() });

            var normalized = policy.action;
            var retryCount = Math.Clamp(retries, 0, 3);
            var timeout = Math.Clamp(verifyTimeoutMs, 200, 5000);
            var attempts = retryCount + 1;

            string lastVerifyMessage = "未知验收失败。";
            for (var attempt = 1; attempt <= attempts; attempt++)
            {
                var handle = new IntPtr(hwnd);
                if (handle == IntPtr.Zero || !IsWindow(handle))
                    return BuildError("UiAct", $"窗口句柄无效：{hwnd}");

                if (!TryExecuteActionOnce(handle, normalized, text, x, y, out var executeMessage, out var pointX, out var pointY))
                    return BuildError("UiAct", executeMessage, new { hwnd, action = normalized });

                if (VerifyAction(handle, normalized, text, timeout, verifyTitleContains, out var verifyMessage))
                {
                    return JsonConvert.SerializeObject(new
                    {
                        type = "ui.act",
                        ok = true,
                        lane = UiLaneScheduler.NormalizeLane(lane),
                        source,
                        action = normalized,
                        risk = policy.risk.ToString(),
                        hwnd,
                        x = pointX,
                        y = pointY,
                        retries = retryCount,
                        attemptsUsed = attempt,
                        verified = true,
                        message = executeMessage,
                        verifyMessage
                    });
                }

                lastVerifyMessage = verifyMessage;
                if (attempt < attempts)
                    Thread.Sleep(120);
            }

            return BuildError("UiActVerify", lastVerifyMessage, new
            {
                action = normalized,
                hwnd,
                retries = retryCount,
                verifyTimeoutMs = timeout,
                verifyTitleContains
            });
        }

        private static bool TryExecuteActionOnce(IntPtr handle, string normalizedAction, string text, int? x, int? y, out string message, out int? pointX, out int? pointY)
        {
            pointX = null;
            pointY = null;
            message = string.Empty;

            if (normalizedAction == "activate")
            {
                var ok = SetForegroundWindow(handle);
                message = ok ? "窗口激活请求已发送。" : "窗口激活请求发送失败。";
                return true;
            }

            if (normalizedAction == "click")
            {
                if (!GetWindowRect(handle, out var rect))
                {
                    message = "读取窗口区域失败。";
                    return false;
                }

                var px = x ?? (rect.Left + Math.Max(1, rect.Right - rect.Left) / 2);
                var py = y ?? (rect.Top + Math.Max(1, rect.Bottom - rect.Top) / 2);

                SetForegroundWindow(handle);
                Thread.Sleep(40);
                SetCursorPos(px, py);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);

                pointX = px;
                pointY = py;
                message = "单击已发送。";
                return true;
            }

            if (normalizedAction == "set_text")
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    message = "set_text 需要 text 参数。";
                    return false;
                }

                SendMessage(handle, WM_SETTEXT, IntPtr.Zero, text);
                message = "文本写入请求已发送。";
                return true;
            }

            if (normalizedAction == "close")
            {
                SendMessage(handle, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                message = "窗口关闭消息已发送。";
                return true;
            }

            message = $"未实现的 action：{normalizedAction}";
            return false;
        }

        private static string NormalizeCommandType(string commandType)
        {
            var normalized = (commandType ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "" => "mouse",
                "mouse" => "mouse",
                "keyboard" => "keyboard",
                "shell" => "shell",
                "window" => "window",
                _ => string.Empty
            };
        }

        private static async Task<string> ExecuteMouseCommandAsync(
            string operation,
            int? x,
            int? y,
            int? relativeX,
            int? relativeY,
            int? captureLeft,
            int? captureTop,
            int? captureWidth,
            int? captureHeight,
            string lane)
        {
            return await UiLaneScheduler.RunAsync(lane, () =>
            {
                var normalizedOperation = NormalizeMouseOperation(operation);
                if (string.IsNullOrWhiteSpace(normalizedOperation))
                {
                    var err = BuildError("UiCommand", "mouse.operation 仅支持 move、move_click、move_double_click、move_right_click。", new
                    {
                        operation
                    });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "mouse",
                        operation,
                        x,
                        y,
                        relativeX,
                        relativeY,
                        captureLeft,
                        captureTop,
                        captureWidth,
                        captureHeight,
                        lane
                    }, err, "invalid operation");
                    return Task.FromResult(err);
                }

                var screenBounds = SystemInformation.VirtualScreen;
                var resolvedLeft = captureLeft ?? screenBounds.Left;
                var resolvedTop = captureTop ?? screenBounds.Top;
                var resolvedWidth = captureWidth ?? screenBounds.Width;
                var resolvedHeight = captureHeight ?? screenBounds.Height;
                if (resolvedWidth <= 0 || resolvedHeight <= 0)
                {
                    var err = BuildError("UiCommand", "capture 范围无效。", new
                    {
                        captureLeft = resolvedLeft,
                        captureTop = resolvedTop,
                        captureWidth = resolvedWidth,
                        captureHeight = resolvedHeight
                    });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "mouse",
                        operation = normalizedOperation,
                        x,
                        y,
                        relativeX,
                        relativeY,
                        captureLeft = resolvedLeft,
                        captureTop = resolvedTop,
                        captureWidth = resolvedWidth,
                        captureHeight = resolvedHeight,
                        lane
                    }, err, "invalid capture");
                    return Task.FromResult(err);
                }

                int screenX;
                int screenY;
                var pointSource = "absolute";
                if (x.HasValue && y.HasValue)
                {
                    screenX = x.Value;
                    screenY = y.Value;
                }
                else
                {
                    if (!relativeX.HasValue || !relativeY.HasValue)
                    {
                        var err = BuildError("UiCommand", "缺少 x/y 或 relativeX/relativeY。");
                        ToolCallLogger.Log(nameof(UiCommand), new
                        {
                            commandType = "mouse",
                            operation = normalizedOperation,
                            x,
                            y,
                            relativeX,
                            relativeY,
                            captureLeft = resolvedLeft,
                            captureTop = resolvedTop,
                            captureWidth = resolvedWidth,
                            captureHeight = resolvedHeight,
                            lane
                        }, err, "missing coordinates");
                        return Task.FromResult(err);
                    }

                    if (relativeX.Value < 0 || relativeX.Value > 1000 || relativeY.Value < 0 || relativeY.Value > 1000)
                    {
                        var err = BuildError("UiCommand", "relativeX/relativeY 必须在 0 到 1000 之间。", new
                        {
                            relativeX,
                            relativeY
                        });
                        ToolCallLogger.Log(nameof(UiCommand), new
                        {
                            commandType = "mouse",
                            operation = normalizedOperation,
                            x,
                            y,
                            relativeX,
                            relativeY,
                            captureLeft = resolvedLeft,
                            captureTop = resolvedTop,
                            captureWidth = resolvedWidth,
                            captureHeight = resolvedHeight,
                            lane
                        }, err, "relative out of range");
                        return Task.FromResult(err);
                    }

                    var maxX = resolvedLeft + Math.Max(resolvedWidth - 1, 0);
                    var maxY = resolvedTop + Math.Max(resolvedHeight - 1, 0);
                    screenX = resolvedLeft + (int)Math.Round(relativeX.Value * resolvedWidth / 1000.0, MidpointRounding.AwayFromZero);
                    screenY = resolvedTop + (int)Math.Round(relativeY.Value * resolvedHeight / 1000.0, MidpointRounding.AwayFromZero);
                    screenX = Math.Max(resolvedLeft, Math.Min(maxX, screenX));
                    screenY = Math.Max(resolvedTop, Math.Min(maxY, screenY));
                    pointSource = "relative";
                }

                var executed = ExecuteMouseActionAtPoint(screenX, screenY, normalizedOperation, out var message);
                var result = JsonConvert.SerializeObject(new
                {
                    type = "ui.command",
                    ok = executed,
                    lane = UiLaneScheduler.NormalizeLane(lane),
                    commandType = "mouse",
                    operation = normalizedOperation,
                    source = pointSource,
                    x = screenX,
                    y = screenY,
                    relativeX,
                    relativeY,
                    capture = new
                    {
                        left = resolvedLeft,
                        top = resolvedTop,
                        width = resolvedWidth,
                        height = resolvedHeight
                    },
                    message
                });
                ToolCallLogger.Log(nameof(UiCommand), new
                {
                    commandType = "mouse",
                    operation = normalizedOperation,
                    x,
                    y,
                    relativeX,
                    relativeY,
                    captureLeft = resolvedLeft,
                    captureTop = resolvedTop,
                    captureWidth = resolvedWidth,
                    captureHeight = resolvedHeight,
                    lane
                }, result, executed ? null : message);
                return Task.FromResult(result);
            }).ConfigureAwait(false);
        }

        private static string NormalizeMouseOperation(string operation)
        {
            var normalized = (operation ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "" => "move",
                "move" => "move",
                "move_click" => "move_click",
                "click" => "move_click",
                "move_double_click" => "move_double_click",
                "double_click" => "move_double_click",
                "move_right_click" => "move_right_click",
                "right_click" => "move_right_click",
                _ => string.Empty
            };
        }

        private static bool ExecuteMouseActionAtPoint(int screenX, int screenY, string operation, out string message)
        {
            if (!SetCursorPos(screenX, screenY))
            {
                message = "鼠标移动失败。";
                return false;
            }

            switch (operation)
            {
                case "move":
                    message = "鼠标已移动到目标点。";
                    return true;
                case "move_click":
                    Thread.Sleep(30);
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    message = "鼠标已移动到目标点并完成单击。";
                    return true;
                case "move_double_click":
                    Thread.Sleep(30);
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(80);
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    message = "鼠标已移动到目标点并完成双击。";
                    return true;
                case "move_right_click":
                    Thread.Sleep(30);
                    mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
                    mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
                    message = "鼠标已移动到目标点并完成右击。";
                    return true;
                default:
                    message = "未实现的鼠标动作。";
                    return false;
            }
        }

        private static bool VerifyAction(IntPtr handle, string normalizedAction, string text, int timeoutMs, string verifyTitleContains, out string message)
        {
            if (normalizedAction == "activate")
            {
                var ok = WaitUntil(() =>
                {
                    var fg = GetForegroundWindow();
                    if (fg == handle) return true;
                    if (!string.IsNullOrWhiteSpace(verifyTitleContains))
                    {
                        var title = GetWindowTitle(fg);
                        return ContainsIgnoreCase(title, verifyTitleContains);
                    }
                    return false;
                }, timeoutMs, 50);
                message = ok ? "激活验收通过。" : "激活验收失败。";
                return ok;
            }

            if (normalizedAction == "click")
            {
                var ok = WaitUntil(() => IsWindow(handle) && IsWindowVisible(handle), Math.Min(timeoutMs, 1200), 80);
                message = ok ? "单击验收通过（窗口仍可见）。" : "单击验收失败（窗口不可见或句柄失效）。";
                return ok;
            }

            if (normalizedAction == "set_text")
            {
                var expected = text ?? string.Empty;
                var ok = WaitUntil(() =>
                {
                    var current = GetWindowTitle(handle);
                    if (string.IsNullOrWhiteSpace(expected))
                        return true;
                    if (string.Equals(current, expected, StringComparison.Ordinal))
                        return true;
                    return current?.Contains(expected) == true;
                }, timeoutMs, 60);
                message = ok ? "文本写入验收通过。" : "文本写入验收失败。";
                return ok;
            }

            if (normalizedAction == "close")
            {
                var ok = WaitUntil(() => !IsWindow(handle) || !IsWindowVisible(handle), timeoutMs, 80);
                message = ok ? "关闭验收通过。" : "关闭验收失败（窗口仍存在）。";
                return ok;
            }

            message = "未知动作，无法验收。";
            return false;
        }

        private static bool WaitUntil(Func<bool> predicate, int timeoutMs, int pollMs)
        {
            if (predicate == null)
                return false;

            var timeout = Math.Max(100, timeoutMs);
            var poll = Math.Max(20, pollMs);
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds <= timeout)
            {
                try
                {
                    if (predicate())
                        return true;
                }
                catch
                {
                }

                Thread.Sleep(poll);
            }
            return false;
        }

        private static string BuildDeduplicatedResult(string cachedJson)
        {
            if (string.IsNullOrWhiteSpace(cachedJson))
                return cachedJson;

            try
            {
                var jo = JsonConvert.DeserializeObject<Dictionary<string, object>>(cachedJson) ?? new Dictionary<string, object>();
                jo["deduplicated"] = true;
                return JsonConvert.SerializeObject(jo);
            }
            catch
            {
                return cachedJson;
            }
        }

        private static string BuildError(string where, string message, object detail = null)
        {
            return JsonConvert.SerializeObject(new
            {
                type = "error",
                ok = false,
                where,
                message,
                detail
            });
        }

        private static WindowNode SelectTargetWindow(List<WindowNode> windows, long foreground, string titleContains)
        {
            if (windows == null || windows.Count == 0)
                return null;

            if (!string.IsNullOrWhiteSpace(titleContains))
            {
                var found = windows.FirstOrDefault(w => ContainsIgnoreCase(w.Title, titleContains));
                if (found != null) return found;
            }

            var fg = windows.FirstOrDefault(w => w.Hwnd == foreground);
            if (fg != null && !IsDesktopShellWindow(fg))
                return fg;

            var fallback = windows.FirstOrDefault(IsPreferredObserveTarget);
            return fallback ?? fg ?? windows[0];
        }

        private static List<WindowNode> ResolveWindowsBySelector(string titleContains, string className, string processName)
        {
            var windows = GetTopWindows(forceRefresh: true);
            var filtered = windows.Where(w =>
                (string.IsNullOrWhiteSpace(titleContains) || ContainsIgnoreCase(w.Title, titleContains)) &&
                (string.IsNullOrWhiteSpace(className) || ContainsIgnoreCase(w.ClassName, className)) &&
                (string.IsNullOrWhiteSpace(processName) || ContainsIgnoreCase(w.ProcessName, processName)))
                .ToList();

            return filtered;
        }

        private static List<WindowNode> GetTopWindows(bool forceRefresh)
        {
            var now = DateTime.UtcNow;
            lock (s_cacheLock)
            {
                if (!forceRefresh &&
                    s_cachedTopWindows.Count > 0 &&
                    (now - s_cachedTopWindowsAtUtc) <= TopWindowCacheTtl)
                {
                    Interlocked.Increment(ref s_cacheHitCount);
                    return CloneWindows(s_cachedTopWindows);
                }
            }

            var fresh = EnumerateTopWindowsRaw();
            var fingerprint = ComputeFingerprint(fresh);

            lock (s_cacheLock)
            {
                Interlocked.Increment(ref s_cacheMissCount);
                if (fingerprint != s_cachedFingerprint)
                {
                    s_monitorVersion++;
                    s_cachedFingerprint = fingerprint;
                }
                s_cachedTopWindows = CloneWindows(fresh);
                s_cachedTopWindowsAtUtc = now;
                return CloneWindows(s_cachedTopWindows);
            }
        }

        private static int GetMonitorVersion()
        {
            lock (s_cacheLock)
            {
                return s_monitorVersion;
            }
        }

        private static int ComputeFingerprint(List<WindowNode> windows)
        {
            unchecked
            {
                var hash = 17;
                hash = hash * 31 + (windows?.Count ?? 0);
                if (windows != null)
                {
                    for (var i = 0; i < windows.Count && i < 12; i++)
                    {
                        var w = windows[i];
                        hash = hash * 31 + w.Hwnd.GetHashCode();
                        hash = hash * 31 + (w.Title?.GetHashCode() ?? 0);
                        hash = hash * 31 + (w.ClassName?.GetHashCode() ?? 0);
                    }
                }
                return hash;
            }
        }

        private static List<WindowNode> CloneWindows(List<WindowNode> source)
        {
            return source?.Select(x => x.Clone()).ToList() ?? new List<WindowNode>();
        }

        private static List<WindowNode> EnumerateTopWindowsRaw()
        {
            var result = new List<WindowNode>();
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd))
                    return true;

                if (!GetWindowRect(hWnd, out var rect))
                    return true;

                var width = Math.Max(0, rect.Right - rect.Left);
                var height = Math.Max(0, rect.Bottom - rect.Top);
                if (width <= 0 || height <= 0)
                    return true;

                var title = GetWindowTitle(hWnd);
                var className = GetWindowClass(hWnd);
                if (string.IsNullOrWhiteSpace(title) && !IsUsefulUntitledTopWindow(className))
                    return true;

                result.Add(BuildWindowNode(hWnd, title, className, rect));
                return true;
            }, IntPtr.Zero);

            var fg = ToHwndLong(GetForegroundWindow());
            var foregroundIndex = result.FindIndex(x => x.Hwnd == fg);
            if (foregroundIndex > 0)
            {
                var foregroundWindow = result[foregroundIndex];
                result.RemoveAt(foregroundIndex);
                result.Insert(0, foregroundWindow);
            }

            return result;
        }

        private static List<WindowNode> EnumerateChildWindows(IntPtr parent, int maxChildren)
        {
            var result = new List<WindowNode>();
            if (parent == IntPtr.Zero || maxChildren <= 0)
                return result;

            EnumChildWindows(parent, (hWnd, _) =>
            {
                if (result.Count >= maxChildren)
                    return false;

                if (!GetWindowRect(hWnd, out var rect))
                    return true;

                var title = GetWindowTitle(hWnd);
                var cls = GetWindowClass(hWnd);
                if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(cls))
                    return true;

                result.Add(BuildWindowNode(hWnd, title, rect));
                return true;
            }, IntPtr.Zero);

            return result;
        }

        private static WindowNode BuildWindowNode(IntPtr hWnd, string title, RECT rect)
        {
            return BuildWindowNode(hWnd, title, string.Empty, rect);
        }

        private static WindowNode BuildWindowNode(IntPtr hWnd, string title, string className, RECT rect)
        {
            var processName = string.Empty;
            try
            {
                GetWindowThreadProcessId(hWnd, out var pid);
                if (pid > 0)
                    processName = Process.GetProcessById((int)pid).ProcessName ?? string.Empty;
            }
            catch
            {
                processName = string.Empty;
            }

            var resolvedClassName = string.IsNullOrWhiteSpace(className)
                ? GetWindowClass(hWnd)
                : className;
            var resolvedTitle = title ?? string.Empty;
            if (string.IsNullOrWhiteSpace(resolvedTitle) &&
                string.Equals(resolvedClassName, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase))
            {
                resolvedTitle = "任务栏";
            }

            return new WindowNode
            {
                Hwnd = ToHwndLong(hWnd),
                Title = resolvedTitle,
                ClassName = resolvedClassName,
                ProcessName = processName,
                Left = rect.Left,
                Top = rect.Top,
                Width = Math.Max(0, rect.Right - rect.Left),
                Height = Math.Max(0, rect.Bottom - rect.Top),
                Enabled = IsWindowEnabled(hWnd),
                Visible = IsWindowVisible(hWnd)
            };
        }

        private static bool IsPreferredObserveTarget(WindowNode window)
        {
            return window != null
                && window.Visible
                && window.Width >= 160
                && window.Height >= 120
                && !IsDesktopShellWindow(window);
        }

        private static bool IsDesktopShellWindow(WindowNode window)
        {
            if (window == null)
                return false;

            var className = (window.ClassName ?? string.Empty).Trim();
            if (string.Equals(className, "Progman", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(className, "WorkerW", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(className, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase))
                return true;

            var title = (window.Title ?? string.Empty).Trim();
            return string.Equals(title, "Program Manager", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsUsefulUntitledTopWindow(string className)
        {
            return string.Equals(className, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase);
        }

        private static bool ContainsIgnoreCase(string value, string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return true;
            if (string.IsNullOrWhiteSpace(value))
                return false;
            return value.IndexOf(keyword.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string GetWindowTitle(IntPtr hWnd)
        {
            var length = GetWindowTextLength(hWnd);
            if (length <= 0)
                return string.Empty;

            var sb = new StringBuilder(length + 1);
            _ = GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private static string GetWindowClass(IntPtr hWnd)
        {
            var sb = new StringBuilder(256);
            _ = GetClassName(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }

        private static long ToHwndLong(IntPtr hWnd) => hWnd.ToInt64();

        private sealed class WindowNode
        {
            public long Hwnd { get; set; }
            public string Title { get; set; } = string.Empty;
            public string ClassName { get; set; } = string.Empty;
            public string ProcessName { get; set; } = string.Empty;
            public int Left { get; set; }
            public int Top { get; set; }
            public int Width { get; set; }
            public int Height { get; set; }
            public bool Enabled { get; set; }
            public bool Visible { get; set; }

            public WindowNode Clone()
            {
                return new WindowNode
                {
                    Hwnd = Hwnd,
                    Title = Title,
                    ClassName = ClassName,
                    ProcessName = ProcessName,
                    Left = Left,
                    Top = Top,
                    Width = Width,
                    Height = Height,
                    Enabled = Enabled,
                    Visible = Visible
                };
            }
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowEnabled(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    }
}
