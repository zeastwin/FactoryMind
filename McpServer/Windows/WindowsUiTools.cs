using McpServer;
using ModelContextProtocol.Server;
using Newtonsoft.Json;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace EW_Assistant.McpTools
{
    [McpServerToolType]
    public static class WindowsUiTools
    {
        private const uint WM_SETTEXT = 0x000C;
        private const uint WM_GETTEXT = 0x000D;
        private const uint WM_GETTEXTLENGTH = 0x000E;
        private const uint WM_CLOSE = 0x0010;
        private const uint EM_REPLACESEL = 0x00C2;
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private const uint INPUT_KEYBOARD = 1;
        private const int SW_RESTORE = 9;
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
            "按 snapshot ref 执行 UI 动作。支持 action：activate/click/double_click/right_click/set_text/close。\n" +
            "支持 retries 与 verifyTimeoutMs，用于动作后验收与自动重试。")]
        public static async Task<string> UiActByRef(
            [Description("快照 ID，来自 UiSnapshot 返回。")] string snapshotId = null,
            [Description("元素引用 ID，例如 TARGET、W1、C3。")] string refId = null,
            [Description("动作名：activate/click/double_click/right_click/set_text/close。")] string action = null,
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
            "按窗口句柄执行 UI 动作。支持 action：activate/click/double_click/right_click/set_text/close。\n" +
            "支持 retries 与 verifyTimeoutMs，用于动作后验收与自动重试。")]
        public static async Task<string> UiActByHwnd(
            [Description("窗口句柄（十进制），例如 131072。")] long hwnd = 0,
            [Description("动作名：activate/click/double_click/right_click/set_text/close。")] string action = null,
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
            [Description("动作名：activate/click/double_click/right_click/set_text/close。")] string action = null,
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
            "commandType 当前支持 mouse、keyboard、window、shell。\n" +
            "mouse 支持 move、move_click、move_double_click、move_right_click；" +
            "keyboard 支持 type_text、focus_type_text、key_press、hotkey；" +
            "window 支持 activate、wait_appear、wait_disappear、close；" +
            "shell 支持 open_path、launch_app、open_url。")]
        public static async Task<string> UiCommand(
            [Description("命令类别。当前支持 mouse、keyboard、window、shell。")] string commandType = "mouse",
            [Description("命令操作名。不同 commandType 支持不同 operation。")] string operation = "move",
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
            [Description("目标窗口标题关键字；供 window/keyboard 类命令使用。")] string targetWindowTitleContains = null,
            [Description("高风险命令显式确认标记，例如 window.close。")] bool confirmed = false,
            [Description("等待/激活类命令超时（毫秒，200~120000）。")] int timeoutMs = 5000,
            [Description("等待类命令轮询间隔（毫秒，50~2000）。")] int pollMs = 200,
            [Description("会话通道标识，同一 lane 串行执行。")] string lane = "default")
        {
            if (!Base.IsAgentControlModuleEnabled())
                return BuildError(nameof(UiCommand), ModuleDisabledMessage);

            var normalizedCommandType = NormalizeCommandType(commandType);
            if (string.IsNullOrWhiteSpace(normalizedCommandType))
            {
                var err = BuildError("UiCommand", "commandType 当前仅支持 mouse、keyboard、window、shell。", new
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
                    confirmed,
                    timeoutMs,
                    pollMs,
                    lane
                }, err, "invalid commandType");
                return err;
            }

            if (string.Equals(normalizedCommandType, "mouse", StringComparison.Ordinal))
            {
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

            if (string.Equals(normalizedCommandType, "keyboard", StringComparison.Ordinal))
            {
                return await ExecuteKeyboardCommandAsync(
                    operation: operation,
                    text: text,
                    keys: keys ?? Array.Empty<string>(),
                    modifiers: modifiers ?? Array.Empty<string>(),
                    targetWindowTitleContains: targetWindowTitleContains,
                    timeoutMs: timeoutMs,
                    pollMs: pollMs,
                    lane: lane).ConfigureAwait(false);
            }

            if (string.Equals(normalizedCommandType, "window", StringComparison.Ordinal))
            {
                return await ExecuteWindowCommandAsync(
                    operation: operation,
                    targetWindowTitleContains: targetWindowTitleContains,
                    confirmed: confirmed,
                    timeoutMs: timeoutMs,
                    pollMs: pollMs,
                    lane: lane).ConfigureAwait(false);
            }

            return await ExecuteShellCommandAsync(
                operation: operation,
                commandLine: commandLine,
                workingDirectory: workingDirectory,
                timeoutMs: timeoutMs,
                pollMs: pollMs,
                lane: lane).ConfigureAwait(false);
        }

        private static string NormalizeKeyboardOperation(string operation)
        {
            var normalized = (operation ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "type_text" or "input_text" or "text" or "输入文本" => "type_text",
                "focus_type_text" or "activate_type_text" or "focus_and_type_text" or "聚焦输入" or "聚焦后输入" => "focus_type_text",
                "key_press" or "press_key" or "按键" => "key_press",
                "hotkey" or "shortcut" or "快捷键" => "hotkey",
                _ => string.Empty
            };
        }

        private static string NormalizeWindowOperation(string operation)
        {
            var normalized = (operation ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "activate" or "focus" or "激活" or "聚焦" => "activate",
                "wait_appear" or "wait_window" or "等待出现" => "wait_appear",
                "wait_disappear" or "wait_close" or "等待消失" => "wait_disappear",
                "close" or "关闭" => "close",
                _ => string.Empty
            };
        }

        private static string NormalizeShellOperation(string operation)
        {
            var normalized = (operation ?? string.Empty).Trim().ToLowerInvariant();
            return normalized switch
            {
                "open_path" or "open_file" or "open_folder" or "打开路径" => "open_path",
                "launch_app" or "start_app" or "open_app" or "启动程序" => "launch_app",
                "open_url" or "browse_url" or "打开网址" => "open_url",
                _ => string.Empty
            };
        }

        private static async Task<string> ExecuteKeyboardCommandAsync(
            string operation,
            string text,
            string[] keys,
            string[] modifiers,
            string targetWindowTitleContains,
            int timeoutMs,
            int pollMs,
            string lane)
        {
            return await UiLaneScheduler.RunAsync(lane, () =>
            {
                var normalizedOperation = NormalizeKeyboardOperation(operation);
                if (string.IsNullOrWhiteSpace(normalizedOperation))
                {
                    var err = BuildError("UiCommand", "keyboard.operation 仅支持 type_text、focus_type_text、key_press、hotkey。", new { operation });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "keyboard",
                        operation,
                        text,
                        keys,
                        modifiers,
                        targetWindowTitleContains,
                        timeoutMs,
                        pollMs,
                        lane
                    }, err, "invalid operation");
                    return Task.FromResult(err);
                }

                var timeout = Math.Clamp(timeoutMs, 200, 120000);
                var poll = Math.Clamp(pollMs, 50, 2000);
                WindowNode targetWindow = null;
                WindowNode focusTarget = null;
                var focusStrategy = string.Empty;
                if (!string.IsNullOrWhiteSpace(targetWindowTitleContains))
                {
                    if (!TryFindWindowByTitle(targetWindowTitleContains, out targetWindow))
                    {
                        var err = BuildError("UiCommand", "未匹配到目标窗口。", new { targetWindowTitleContains });
                        ToolCallLogger.Log(nameof(UiCommand), new
                        {
                            commandType = "keyboard",
                            operation = normalizedOperation,
                            text,
                            keys,
                            modifiers,
                            targetWindowTitleContains,
                            timeoutMs = timeout,
                            pollMs = poll,
                            lane
                        }, err, "target window not found");
                        return Task.FromResult(err);
                    }
                }

                bool executed;
                string message;
                switch (normalizedOperation)
                {
                    case "type_text":
                    case "focus_type_text":
                        if (string.IsNullOrWhiteSpace(text))
                        {
                            var err = BuildError("UiCommand", "keyboard.type_text 需要 text。");
                            ToolCallLogger.Log(nameof(UiCommand), new
                            {
                                commandType = "keyboard",
                                operation = normalizedOperation,
                                text,
                                targetWindowTitleContains,
                                lane
                            }, err, "missing text");
                            return Task.FromResult(err);
                        }

                        if (string.Equals(normalizedOperation, "focus_type_text", StringComparison.Ordinal) &&
                            string.IsNullOrWhiteSpace(targetWindowTitleContains))
                        {
                            var err = BuildError("UiCommand", "keyboard.focus_type_text 需要 targetWindowTitleContains。");
                            ToolCallLogger.Log(nameof(UiCommand), new
                            {
                                commandType = "keyboard",
                                operation = normalizedOperation,
                                text,
                                targetWindowTitleContains,
                                lane
                            }, err, "missing targetWindowTitleContains");
                            return Task.FromResult(err);
                        }

                        if (targetWindow != null)
                        {
                            var requireInputFocus = string.Equals(normalizedOperation, "focus_type_text", StringComparison.Ordinal);
                            if (!PrepareWindowForKeyboardInput(
                                    targetWindow,
                                    timeout,
                                    poll,
                                    requireInputFocus,
                                    out focusTarget,
                                    out focusStrategy,
                                    out var prepareMessage))
                            {
                                var err = BuildError("UiCommand", prepareMessage, new
                                {
                                    targetWindowTitleContains,
                                    hwnd = targetWindow.Hwnd,
                                    focusStrategy
                                });
                                ToolCallLogger.Log(nameof(UiCommand), new
                                {
                                    commandType = "keyboard",
                                    operation = normalizedOperation,
                                    text,
                                    targetWindowTitleContains,
                                    timeoutMs = timeout,
                                    pollMs = poll,
                                    lane
                                }, err, "prepare input focus failed");
                                return Task.FromResult(err);
                            }

                            Thread.Sleep(requireInputFocus ? 220 : 80);
                        }

                        executed = TrySendText(text, targetWindow, focusTarget, out message);
                        break;
                    case "key_press":
                    {
                        if (targetWindow != null)
                        {
                            if (!ActivateWindow(targetWindow, timeout, poll, out var activateMessage))
                            {
                                var err = BuildError("UiCommand", activateMessage, new { targetWindowTitleContains, hwnd = targetWindow.Hwnd });
                                ToolCallLogger.Log(nameof(UiCommand), new
                                {
                                    commandType = "keyboard",
                                    operation = normalizedOperation,
                                    keys,
                                    modifiers,
                                    targetWindowTitleContains,
                                    timeoutMs = timeout,
                                    pollMs = poll,
                                    lane
                                }, err, "target window activate failed");
                                return Task.FromResult(err);
                            }

                            Thread.Sleep(60);
                        }

                        if (!TryResolveVirtualKeys(keys, out var keyVks, out var keyError))
                        {
                            var err = BuildError("UiCommand", keyError);
                            ToolCallLogger.Log(nameof(UiCommand), new
                            {
                                commandType = "keyboard",
                                operation = normalizedOperation,
                                keys,
                                modifiers,
                                targetWindowTitleContains,
                                lane
                            }, err, "invalid keys");
                            return Task.FromResult(err);
                        }

                        if (!TryResolveOptionalVirtualKeys(modifiers, out var modifierVks, out var modifierError))
                        {
                            var err = BuildError("UiCommand", modifierError);
                            ToolCallLogger.Log(nameof(UiCommand), new
                            {
                                commandType = "keyboard",
                                operation = normalizedOperation,
                                keys,
                                modifiers,
                                targetWindowTitleContains,
                                lane
                            }, err, "invalid modifiers");
                            return Task.FromResult(err);
                        }

                        executed = ExecuteKeySequence(modifierVks, keyVks, out message);
                        break;
                    }
                    case "hotkey":
                    {
                        if (targetWindow != null)
                        {
                            if (!ActivateWindow(targetWindow, timeout, poll, out var activateMessage))
                            {
                                var err = BuildError("UiCommand", activateMessage, new { targetWindowTitleContains, hwnd = targetWindow.Hwnd });
                                ToolCallLogger.Log(nameof(UiCommand), new
                                {
                                    commandType = "keyboard",
                                    operation = normalizedOperation,
                                    keys,
                                    modifiers,
                                    targetWindowTitleContains,
                                    timeoutMs = timeout,
                                    pollMs = poll,
                                    lane
                                }, err, "target window activate failed");
                                return Task.FromResult(err);
                            }

                            Thread.Sleep(60);
                        }

                        if (!TryResolveVirtualKeys(keys, out var keyVks, out var keyError))
                        {
                            var err = BuildError("UiCommand", keyError);
                            ToolCallLogger.Log(nameof(UiCommand), new
                            {
                                commandType = "keyboard",
                                operation = normalizedOperation,
                                keys,
                                modifiers,
                                targetWindowTitleContains,
                                lane
                            }, err, "invalid keys");
                            return Task.FromResult(err);
                        }

                        if (!TryResolveOptionalVirtualKeys(modifiers, out var modifierVks, out var modifierError))
                        {
                            var err = BuildError("UiCommand", modifierError);
                            ToolCallLogger.Log(nameof(UiCommand), new
                            {
                                commandType = "keyboard",
                                operation = normalizedOperation,
                                keys,
                                modifiers,
                                targetWindowTitleContains,
                                lane
                            }, err, "invalid modifiers");
                            return Task.FromResult(err);
                        }

                        executed = ExecuteHotkey(modifierVks, keyVks, out message);
                        break;
                    }
                    default:
                        executed = false;
                        message = "未实现的键盘动作。";
                        break;
                }

                var result = JsonConvert.SerializeObject(new
                {
                    type = "ui.command",
                    ok = executed,
                    lane = UiLaneScheduler.NormalizeLane(lane),
                    commandType = "keyboard",
                    operation = normalizedOperation,
                    targetWindowTitleContains = targetWindowTitleContains ?? string.Empty,
                    targetWindowTitle = targetWindow?.Title ?? string.Empty,
                    targetHwnd = targetWindow?.Hwnd ?? 0,
                    focusTargetHwnd = focusTarget?.Hwnd ?? targetWindow?.Hwnd ?? 0,
                    focusTargetClassName = focusTarget?.ClassName ?? string.Empty,
                    focusStrategy = focusStrategy ?? string.Empty,
                    textLength = text?.Length ?? 0,
                    keys = keys ?? Array.Empty<string>(),
                    modifiers = modifiers ?? Array.Empty<string>(),
                    message
                });
                ToolCallLogger.Log(nameof(UiCommand), new
                {
                    commandType = "keyboard",
                    operation = normalizedOperation,
                    text,
                    keys,
                    modifiers,
                    targetWindowTitleContains,
                    timeoutMs = timeout,
                    pollMs = poll,
                    lane
                }, result, executed ? null : message);
                return Task.FromResult(result);
            }).ConfigureAwait(false);
        }

        private static async Task<string> ExecuteWindowCommandAsync(
            string operation,
            string targetWindowTitleContains,
            bool confirmed,
            int timeoutMs,
            int pollMs,
            string lane)
        {
            return await UiLaneScheduler.RunAsync(lane, async () =>
            {
                var normalizedOperation = NormalizeWindowOperation(operation);
                if (string.IsNullOrWhiteSpace(normalizedOperation))
                {
                    var err = BuildError("UiCommand", "window.operation 仅支持 activate、wait_appear、wait_disappear、close。", new { operation });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "window",
                        operation,
                        targetWindowTitleContains,
                        confirmed,
                        timeoutMs,
                        pollMs,
                        lane
                    }, err, "invalid operation");
                    return err;
                }

                if (string.IsNullOrWhiteSpace(targetWindowTitleContains))
                {
                    var err = BuildError("UiCommand", "window 类命令需要 targetWindowTitleContains。");
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "window",
                        operation = normalizedOperation,
                        targetWindowTitleContains,
                        confirmed,
                        timeoutMs,
                        pollMs,
                        lane
                    }, err, "missing targetWindowTitleContains");
                    return err;
                }

                var timeout = Math.Clamp(timeoutMs, 200, 120000);
                var poll = Math.Clamp(pollMs, 50, 2000);

                if (normalizedOperation == "wait_appear")
                {
                    var result = await UiWaitWindow(
                        titleContains: targetWindowTitleContains,
                        timeoutMs: timeout,
                        pollMs: poll,
                        lane: lane).ConfigureAwait(false);
                    return WrapWindowCommandResult(result, normalizedOperation, targetWindowTitleContains);
                }

                if (normalizedOperation == "wait_disappear")
                {
                    var ok = WaitUntil(
                        () => !TryFindWindowByTitle(targetWindowTitleContains, out _),
                        timeout,
                        poll);
                    var result = JsonConvert.SerializeObject(new
                    {
                        type = "ui.command",
                        ok,
                        lane = UiLaneScheduler.NormalizeLane(lane),
                        commandType = "window",
                        operation = normalizedOperation,
                        targetWindowTitleContains,
                        message = ok ? "目标窗口已消失。" : "超时等待窗口消失。"
                    });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "window",
                        operation = normalizedOperation,
                        targetWindowTitleContains,
                        timeoutMs = timeout,
                        pollMs = poll,
                        lane
                    }, result, ok ? null : "timeout");
                    return result;
                }

                if (!TryFindWindowByTitle(targetWindowTitleContains, out var targetWindow))
                {
                    var err = BuildError("UiCommand", "未匹配到目标窗口。", new { targetWindowTitleContains });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "window",
                        operation = normalizedOperation,
                        targetWindowTitleContains,
                        confirmed,
                        timeoutMs = timeout,
                        pollMs = poll,
                        lane
                    }, err, "target window not found");
                    return err;
                }

                if (normalizedOperation == "activate")
                {
                    var ok = ActivateWindow(targetWindow, timeout, poll, out var message);
                    var result = JsonConvert.SerializeObject(new
                    {
                        type = "ui.command",
                        ok,
                        lane = UiLaneScheduler.NormalizeLane(lane),
                        commandType = "window",
                        operation = normalizedOperation,
                        targetWindowTitleContains,
                        hwnd = targetWindow.Hwnd,
                        title = targetWindow.Title,
                        message
                    });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "window",
                        operation = normalizedOperation,
                        targetWindowTitleContains,
                        timeoutMs = timeout,
                        pollMs = poll,
                        lane
                    }, result, ok ? null : message);
                    return result;
                }

                if (!confirmed)
                {
                    var err = BuildError("UiCommand", "window.close 为高风险动作，需 confirmed=true。", new { targetWindowTitleContains });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "window",
                        operation = normalizedOperation,
                        targetWindowTitleContains,
                        confirmed,
                        timeoutMs = timeout,
                        pollMs = poll,
                        lane
                    }, err, "missing confirmed");
                    return err;
                }

                var handle = new IntPtr(targetWindow.Hwnd);
                _ = SendMessage(handle, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                var closeOk = WaitUntil(() => !IsWindow(handle) || !IsWindowVisible(handle), timeout, poll);
                var closeResult = JsonConvert.SerializeObject(new
                {
                    type = "ui.command",
                    ok = closeOk,
                    lane = UiLaneScheduler.NormalizeLane(lane),
                    commandType = "window",
                    operation = normalizedOperation,
                    targetWindowTitleContains,
                    hwnd = targetWindow.Hwnd,
                    title = targetWindow.Title,
                    confirmed,
                    message = closeOk ? "目标窗口已关闭。" : "关闭后窗口仍存在。"
                });
                ToolCallLogger.Log(nameof(UiCommand), new
                {
                    commandType = "window",
                    operation = normalizedOperation,
                    targetWindowTitleContains,
                    confirmed,
                    timeoutMs = timeout,
                    pollMs = poll,
                    lane
                }, closeResult, closeOk ? null : "close verify failed");
                return closeResult;
            }).ConfigureAwait(false);
        }

        private static async Task<string> ExecuteShellCommandAsync(
            string operation,
            string commandLine,
            string workingDirectory,
            int timeoutMs,
            int pollMs,
            string lane)
        {
            return await UiLaneScheduler.RunAsync(lane, () =>
            {
                var normalizedOperation = NormalizeShellOperation(operation);
                if (string.IsNullOrWhiteSpace(normalizedOperation))
                {
                    var err = BuildError("UiCommand", "shell.operation 仅支持 open_path、launch_app、open_url。", new { operation });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "shell",
                        operation,
                        commandLine,
                        workingDirectory,
                        lane
                    }, err, "invalid operation");
                    return Task.FromResult(err);
                }

                var trimmedCommand = (commandLine ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(trimmedCommand))
                {
                    var err = BuildError("UiCommand", $"shell.{normalizedOperation} 需要 commandLine。");
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "shell",
                        operation = normalizedOperation,
                        commandLine,
                        workingDirectory,
                        lane
                    }, err, "missing commandLine");
                    return Task.FromResult(err);
                }

                try
                {
                    Process process;
                    var timeout = Math.Clamp(timeoutMs, 200, 120000);
                    var poll = Math.Clamp(pollMs, 50, 2000);
                    switch (normalizedOperation)
                    {
                        case "open_path":
                            if (!Directory.Exists(trimmedCommand) &&
                                !File.Exists(trimmedCommand) &&
                                !trimmedCommand.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
                            {
                                var err = BuildError("UiCommand", "open_path 需要现有文件、目录或 shell: 路径。", new { commandLine = trimmedCommand });
                                ToolCallLogger.Log(nameof(UiCommand), new
                                {
                                    commandType = "shell",
                                    operation = normalizedOperation,
                                    commandLine = trimmedCommand,
                                    workingDirectory,
                                    lane
                                }, err, "path not found");
                                return Task.FromResult(err);
                            }
                            process = Process.Start(new ProcessStartInfo
                            {
                                FileName = trimmedCommand,
                                WorkingDirectory = NormalizeWorkingDirectory(workingDirectory),
                                UseShellExecute = true
                            });
                            break;
                        case "open_url":
                            if (!Uri.TryCreate(trimmedCommand, UriKind.Absolute, out var uri) ||
                                !(string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
                            {
                                var err = BuildError("UiCommand", "open_url 仅支持 http/https 绝对网址。", new { commandLine = trimmedCommand });
                                ToolCallLogger.Log(nameof(UiCommand), new
                                {
                                    commandType = "shell",
                                    operation = normalizedOperation,
                                    commandLine = trimmedCommand,
                                    workingDirectory,
                                    lane
                                }, err, "invalid url");
                                return Task.FromResult(err);
                            }
                            process = Process.Start(new ProcessStartInfo
                            {
                                FileName = trimmedCommand,
                                UseShellExecute = true
                            });
                            break;
                        default:
                            process = Process.Start(new ProcessStartInfo
                            {
                                FileName = trimmedCommand,
                                WorkingDirectory = NormalizeWorkingDirectory(workingDirectory),
                                UseShellExecute = true
                            });
                            break;
                    }

                    var processReturned = process != null;
                    var activatedWindow = false;
                    var activatedHwnd = 0L;
                    var activatedTitle = string.Empty;
                    var activateMessage = string.Empty;
                    if (normalizedOperation == "launch_app" && processReturned)
                    {
                        activatedWindow = TryActivateLaunchedProcessWindow(
                            process,
                            timeout,
                            poll,
                            out activatedHwnd,
                            out activatedTitle,
                            out activateMessage);
                    }

                    var ok = true;
                    var result = JsonConvert.SerializeObject(new
                    {
                        type = "ui.command",
                        ok,
                        lane = UiLaneScheduler.NormalizeLane(lane),
                        commandType = "shell",
                        operation = normalizedOperation,
                        commandLine = trimmedCommand,
                        workingDirectory = NormalizeWorkingDirectory(workingDirectory),
                        processReturned,
                        processId = process?.Id ?? 0,
                        activatedWindow,
                        activatedHwnd,
                        activatedTitle,
                        activateMessage,
                        message = processReturned
                            ? (activatedWindow ? "命令已启动，并已尝试激活新窗口。" : "命令已启动。")
                            : "系统已受理打开请求，未返回进程句柄。"
                    });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "shell",
                        operation = normalizedOperation,
                        commandLine = trimmedCommand,
                        workingDirectory,
                        timeoutMs = timeout,
                        pollMs = poll,
                        lane
                    }, result);
                    return Task.FromResult(result);
                }
                catch (Exception ex)
                {
                    var err = BuildError("UiCommand", ex.Message, new
                    {
                        commandType = "shell",
                        operation = normalizedOperation,
                        commandLine = trimmedCommand,
                        workingDirectory
                    });
                    ToolCallLogger.Log(nameof(UiCommand), new
                    {
                        commandType = "shell",
                        operation = normalizedOperation,
                        commandLine = trimmedCommand,
                        workingDirectory,
                        lane
                    }, err, ex.Message);
                    return Task.FromResult(err);
                }
            }).ConfigureAwait(false);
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
                TryRequestForeground(handle);
                message = "窗口激活请求已发送。";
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

                TryRequestForeground(handle);
                Thread.Sleep(40);
                SetCursorPos(px, py);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);

                pointX = px;
                pointY = py;
                message = "单击已发送。";
                return true;
            }

            if (normalizedAction == "double_click")
            {
                if (!GetWindowRect(handle, out var rect))
                {
                    message = "读取窗口区域失败。";
                    return false;
                }

                var px = x ?? (rect.Left + Math.Max(1, rect.Right - rect.Left) / 2);
                var py = y ?? (rect.Top + Math.Max(1, rect.Bottom - rect.Top) / 2);

                TryRequestForeground(handle);
                Thread.Sleep(40);
                SetCursorPos(px, py);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(60);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);

                pointX = px;
                pointY = py;
                message = "双击已发送。";
                return true;
            }

            if (normalizedAction == "right_click")
            {
                if (!GetWindowRect(handle, out var rect))
                {
                    message = "读取窗口区域失败。";
                    return false;
                }

                var px = x ?? (rect.Left + Math.Max(1, rect.Right - rect.Left) / 2);
                var py = y ?? (rect.Top + Math.Max(1, rect.Bottom - rect.Top) / 2);

                TryRequestForeground(handle);
                Thread.Sleep(40);
                SetCursorPos(px, py);
                mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);

                pointX = px;
                pointY = py;
                message = "右击已发送。";
                return true;
            }

            if (normalizedAction == "set_text")
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    message = "set_text 需要 text 参数。";
                    return false;
                }

                TryRequestForeground(handle);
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

        private static string NormalizeWorkingDirectory(string workingDirectory)
        {
            var trimmed = (workingDirectory ?? string.Empty).Trim();
            return string.IsNullOrWhiteSpace(trimmed) ? string.Empty : trimmed;
        }

        private static bool TryFindWindowByTitle(string titleContains, out WindowNode window)
        {
            window = null;
            var windows = GetTopWindows(forceRefresh: true);
            window = windows.FirstOrDefault(w => MatchesWindowQuery(w, titleContains));
            return window != null;
        }

        private static bool ActivateWindow(WindowNode targetWindow, int timeoutMs, int pollMs, out string message)
        {
            message = string.Empty;
            if (targetWindow == null)
            {
                message = "目标窗口为空。";
                return false;
            }

            var handle = new IntPtr(targetWindow.Hwnd);
            if (handle == IntPtr.Zero || !IsWindow(handle))
            {
                message = "目标窗口句柄无效。";
                return false;
            }

            var ok = ActivateWindowHandle(handle, targetWindow.Title, timeoutMs, pollMs, out var activateMessage);
            if (!ok)
            {
                Thread.Sleep(Math.Min(120, pollMs));
                ok = ActivateWindowHandle(handle, targetWindow.Title, timeoutMs, pollMs, out activateMessage);
            }

            message = ok ? "目标窗口已激活。" : activateMessage;
            return ok;
        }

        private static bool ActivateWindowHandle(IntPtr handle, string verifyTitleContains, int timeoutMs, int pollMs, out string message)
        {
            message = string.Empty;
            if (handle == IntPtr.Zero || !IsWindow(handle))
            {
                message = "目标窗口句柄无效。";
                return false;
            }

            TryRequestForeground(handle);
            var ok = WaitUntil(() =>
            {
                var fg = GetForegroundWindow();
                if (fg == handle)
                    return true;
                if (string.IsNullOrWhiteSpace(verifyTitleContains))
                    return false;
                var currentTitle = GetWindowTitle(fg);
                return ContainsIgnoreCase(currentTitle, verifyTitleContains);
            }, timeoutMs, pollMs);

            message = ok ? "目标窗口已激活。" : "已发送窗口激活请求，但未通过验收。";
            return ok;
        }

        private static void TryRequestForeground(IntPtr handle)
        {
            if (handle == IntPtr.Zero || !IsWindow(handle))
                return;

            var currentThreadId = GetCurrentThreadId();
            var attachedThreadIds = new List<uint>();
            try
            {
                var foreground = GetForegroundWindow();
                var foregroundThreadId = foreground == IntPtr.Zero
                    ? 0
                    : GetWindowThreadProcessId(foreground, out _);
                var targetThreadId = GetWindowThreadProcessId(handle, out _);

                if (foregroundThreadId != 0 &&
                    foregroundThreadId != currentThreadId &&
                    AttachThreadInput(currentThreadId, foregroundThreadId, true))
                {
                    attachedThreadIds.Add(foregroundThreadId);
                }

                if (targetThreadId != 0 &&
                    targetThreadId != currentThreadId &&
                    !attachedThreadIds.Contains(targetThreadId) &&
                    AttachThreadInput(currentThreadId, targetThreadId, true))
                {
                    attachedThreadIds.Add(targetThreadId);
                }

                _ = ShowWindow(handle, SW_RESTORE);
                _ = BringWindowToTop(handle);
                _ = SetActiveWindow(handle);
                _ = SetForegroundWindow(handle);
                _ = SetFocus(handle);
            }
            catch
            {
            }
            finally
            {
                for (var i = attachedThreadIds.Count - 1; i >= 0; i--)
                {
                    try
                    {
                        _ = AttachThreadInput(currentThreadId, attachedThreadIds[i], false);
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static bool PrepareWindowForKeyboardInput(
            WindowNode targetWindow,
            int timeoutMs,
            int pollMs,
            bool requireInputFocus,
            out WindowNode focusTarget,
            out string focusStrategy,
            out string message)
        {
            focusTarget = null;
            focusStrategy = "activate_window";
            message = string.Empty;

            if (!ActivateWindow(targetWindow, timeoutMs, pollMs, out var activateMessage))
            {
                message = activateMessage;
                return false;
            }

            if (!requireInputFocus)
            {
                message = activateMessage;
                return true;
            }

            var preferredTextEntry = FindPreferredTextEntryChild(targetWindow);
            if (preferredTextEntry == null)
            {
                focusStrategy = "activate_window_only";
                message = "已激活目标窗口，未识别到明显输入控件，改为直接向窗口发送键盘输入。";
                return true;
            }

            if (!TryClickChildForTextInput(targetWindow, preferredTextEntry, timeoutMs, pollMs, out var focusMessage))
            {
                message = focusMessage;
                return false;
            }

            focusTarget = preferredTextEntry;
            focusStrategy = "activate_window_click_input";
            message = focusMessage;
            return true;
        }

        private static WindowNode FindPreferredTextEntryChild(WindowNode targetWindow)
        {
            if (targetWindow == null || targetWindow.Hwnd == 0)
                return null;

            return EnumerateChildWindows(new IntPtr(targetWindow.Hwnd), 180)
                .Where(IsLikelyTextEntryChild)
                .OrderByDescending(ScoreTextEntryChild)
                .FirstOrDefault();
        }

        private static bool IsLikelyTextEntryChild(WindowNode child)
        {
            if (child == null || child.Hwnd == 0 || !child.Visible || !child.Enabled)
                return false;

            return IsLikelyTextEntryClass(child.ClassName);
        }

        private static bool IsLikelyTextEntryClass(string className)
        {
            var normalized = (className ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(normalized))
                return false;

            return normalized.Contains("edit") ||
                   normalized.Contains("textbox") ||
                   normalized.Contains("richedit") ||
                   normalized.Contains("scintilla");
        }

        private static int ScoreTextEntryChild(WindowNode child)
        {
            if (child == null)
                return 0;

            var className = (child.ClassName ?? string.Empty).Trim().ToLowerInvariant();
            var score = 0;
            if (className.Contains("richedit"))
                score += 1500;
            if (className.Contains("edit"))
                score += 1200;
            if (className.Contains("textbox"))
                score += 1000;
            if (className.Contains("scintilla"))
                score += 1000;
            if (child.Visible)
                score += 300;
            if (child.Enabled)
                score += 300;

            var area = Math.Max(1, child.Width) * Math.Max(1, child.Height);
            score += Math.Min(area / 400, 800);
            return score;
        }

        private static bool TryClickChildForTextInput(WindowNode targetWindow, WindowNode child, int timeoutMs, int pollMs, out string message)
        {
            message = string.Empty;
            if (targetWindow == null || child == null)
            {
                message = "缺少输入焦点目标。";
                return false;
            }

            var targetHandle = new IntPtr(targetWindow.Hwnd);
            var childHandle = new IntPtr(child.Hwnd);
            if (!IsWindow(targetHandle) || !IsWindow(childHandle))
            {
                message = "输入焦点目标已失效。";
                return false;
            }

            TryRequestForeground(targetHandle);
            if (!GetWindowRect(childHandle, out var rect))
            {
                message = "读取输入控件区域失败。";
                return false;
            }

            var width = Math.Max(1, rect.Right - rect.Left);
            var height = Math.Max(1, rect.Bottom - rect.Top);
            var clickX = Math.Clamp(rect.Left + Math.Max(12, Math.Min(32, width / 8)), rect.Left, rect.Right - 1);
            var clickY = Math.Clamp(rect.Top + Math.Max(8, Math.Min(24, height / 2)), rect.Top, rect.Bottom - 1);
            if (!SetCursorPos(clickX, clickY))
            {
                message = "移动到输入控件失败。";
                return false;
            }

            Thread.Sleep(40);
            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);

            var ok = WaitUntil(() =>
            {
                var foreground = GetForegroundWindow();
                if (foreground == targetHandle)
                    return true;

                var title = GetWindowTitle(foreground);
                return ContainsIgnoreCase(title, targetWindow.Title);
            }, Math.Min(timeoutMs, 1500), pollMs);

            message = ok
                ? "目标窗口已激活，并已点击输入区域获取焦点。"
                : "已点击输入区域，但前台窗口验收未通过。";
            return ok;
        }

        private static bool TryActivateLaunchedProcessWindow(
            Process process,
            int timeoutMs,
            int pollMs,
            out long activatedHwnd,
            out string activatedTitle,
            out string message)
        {
            activatedHwnd = 0;
            activatedTitle = string.Empty;
            message = string.Empty;
            if (process == null)
            {
                message = "未返回进程对象。";
                return false;
            }

            try
            {
                if (!process.HasExited)
                    process.WaitForInputIdle(Math.Min(timeoutMs, 3000));
            }
            catch
            {
            }

            IntPtr handle = IntPtr.Zero;
            long foundHwnd = 0;
            string foundTitle = string.Empty;
            var found = WaitUntil(() =>
            {
                try
                {
                    process.Refresh();
                }
                catch
                {
                }

                handle = process.MainWindowHandle;
                if (handle == IntPtr.Zero || !IsWindow(handle))
                    return false;

                foundHwnd = ToHwndLong(handle);
                foundTitle = GetWindowTitle(handle);
                return true;
            }, Math.Min(timeoutMs, 5000), pollMs);

            if (!found)
            {
                message = "进程已启动，但暂未检测到主窗口。";
                return false;
            }

            activatedHwnd = foundHwnd;
            activatedTitle = foundTitle;
            var activated = ActivateWindowHandle(handle, activatedTitle, Math.Min(timeoutMs, 5000), pollMs, out var activateMessage);
            activatedHwnd = ToHwndLong(handle);
            activatedTitle = GetWindowTitle(handle);
            message = activateMessage;
            return activated;
        }

        private static bool TryResolveVirtualKeys(string[] rawKeys, out List<ushort> virtualKeys, out string error)
        {
            virtualKeys = new List<ushort>();
            error = string.Empty;

            var items = (rawKeys ?? Array.Empty<string>())
                .Select(x => (x ?? string.Empty).Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();

            if (items.Count == 0)
            {
                error = "缺少 keys。";
                return false;
            }

            foreach (var item in items)
            {
                if (!TryGetVirtualKeyCode(item, out var vk))
                {
                    error = $"不支持的按键：{item}";
                    return false;
                }

                virtualKeys.Add(vk);
            }

            return true;
        }

        private static bool TryResolveOptionalVirtualKeys(string[] rawKeys, out List<ushort> virtualKeys, out string error)
        {
            virtualKeys = new List<ushort>();
            error = string.Empty;

            var items = (rawKeys ?? Array.Empty<string>())
                .Select(x => (x ?? string.Empty).Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();

            if (items.Count == 0)
                return true;

            foreach (var item in items)
            {
                if (!TryGetVirtualKeyCode(item, out var vk))
                {
                    error = $"不支持的修饰键：{item}";
                    return false;
                }

                virtualKeys.Add(vk);
            }

            return true;
        }

        private static bool TryGetVirtualKeyCode(string key, out ushort virtualKey)
        {
            virtualKey = 0;
            var normalized = (key ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(normalized))
                return false;

            switch (normalized.ToLowerInvariant())
            {
                case "enter":
                case "return":
                    virtualKey = (ushort)Keys.Enter;
                    return true;
                case "esc":
                case "escape":
                    virtualKey = (ushort)Keys.Escape;
                    return true;
                case "tab":
                    virtualKey = (ushort)Keys.Tab;
                    return true;
                case "space":
                    virtualKey = (ushort)Keys.Space;
                    return true;
                case "backspace":
                    virtualKey = (ushort)Keys.Back;
                    return true;
                case "delete":
                case "del":
                    virtualKey = (ushort)Keys.Delete;
                    return true;
                case "insert":
                case "ins":
                    virtualKey = (ushort)Keys.Insert;
                    return true;
                case "up":
                    virtualKey = (ushort)Keys.Up;
                    return true;
                case "down":
                    virtualKey = (ushort)Keys.Down;
                    return true;
                case "left":
                    virtualKey = (ushort)Keys.Left;
                    return true;
                case "right":
                    virtualKey = (ushort)Keys.Right;
                    return true;
                case "home":
                    virtualKey = (ushort)Keys.Home;
                    return true;
                case "end":
                    virtualKey = (ushort)Keys.End;
                    return true;
                case "pageup":
                case "pgup":
                    virtualKey = (ushort)Keys.PageUp;
                    return true;
                case "pagedown":
                case "pgdn":
                    virtualKey = (ushort)Keys.PageDown;
                    return true;
                case "ctrl":
                case "control":
                    virtualKey = (ushort)Keys.ControlKey;
                    return true;
                case "shift":
                    virtualKey = (ushort)Keys.ShiftKey;
                    return true;
                case "alt":
                    virtualKey = (ushort)Keys.Menu;
                    return true;
                case "win":
                case "windows":
                case "lwin":
                    virtualKey = (ushort)Keys.LWin;
                    return true;
                case "rwin":
                    virtualKey = (ushort)Keys.RWin;
                    return true;
            }

            if (normalized.Length == 1)
            {
                var ch = char.ToUpperInvariant(normalized[0]);
                if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
                {
                    virtualKey = ch;
                    return true;
                }
            }

            if (Enum.TryParse<Keys>(normalized, true, out var parsed))
            {
                virtualKey = (ushort)(parsed & Keys.KeyCode);
                return virtualKey != 0;
            }

            return false;
        }

        private static bool ExecuteKeySequence(IReadOnlyList<ushort> modifiers, IReadOnlyList<ushort> keys, out string message)
        {
            message = string.Empty;
            var pressedModifiers = new List<ushort>();

            try
            {
                foreach (var modifier in modifiers ?? Array.Empty<ushort>())
                {
                    if (!SendVirtualKey(modifier, keyUp: false))
                    {
                        message = "修饰键按下失败。";
                        return false;
                    }

                    pressedModifiers.Add(modifier);
                }

                foreach (var key in keys ?? Array.Empty<ushort>())
                {
                    if (!SendVirtualKey(key, keyUp: false) || !SendVirtualKey(key, keyUp: true))
                    {
                        message = "按键发送失败。";
                        return false;
                    }

                    Thread.Sleep(40);
                }

                message = "按键序列已发送。";
                return true;
            }
            finally
            {
                ReleasePressedKeys(pressedModifiers);
            }
        }

        private static bool ExecuteHotkey(IReadOnlyList<ushort> modifiers, IReadOnlyList<ushort> keys, out string message)
        {
            message = string.Empty;
            var modifierList = (modifiers ?? Array.Empty<ushort>()).ToList();
            var keyList = (keys ?? Array.Empty<ushort>()).ToList();
            if (keyList.Count == 0)
            {
                message = "缺少快捷键主键。";
                return false;
            }

            return ExecuteKeySequence(modifierList, keyList, out message);
        }

        private static void ReleasePressedKeys(IReadOnlyList<ushort> keys)
        {
            if (keys == null)
                return;

            for (var i = keys.Count - 1; i >= 0; i--)
            {
                _ = SendVirtualKey(keys[i], keyUp: true);
            }
        }

        private static bool SendVirtualKey(ushort virtualKey, bool keyUp)
        {
            var inputs = new[]
            {
                new INPUT
                {
                    Type = INPUT_KEYBOARD,
                    Data = new INPUTUNION
                    {
                        Keyboard = new KEYBDINPUT
                        {
                            Vk = virtualKey,
                            Scan = 0,
                            Flags = keyUp ? KEYEVENTF_KEYUP : 0,
                            Time = 0,
                            ExtraInfo = IntPtr.Zero
                        }
                    }
                }
            };

            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()) == inputs.Length;
        }

        private static bool TrySendText(string text, WindowNode targetWindow, WindowNode focusTarget, out string message)
        {
            if (SendUnicodeText(text, out message))
                return true;

            var sendInputMessage = message;
            var textTarget = ResolveTextEntryTarget(targetWindow, focusTarget);
            if (textTarget == null)
            {
                message = sendInputMessage;
                return false;
            }

            if (!TryWriteTextViaControlMessage(textTarget, text, out var fallbackMessage))
            {
                message = string.IsNullOrWhiteSpace(fallbackMessage)
                    ? sendInputMessage
                    : sendInputMessage + " " + fallbackMessage;
                return false;
            }

            message = string.IsNullOrWhiteSpace(sendInputMessage)
                ? fallbackMessage
                : sendInputMessage + " 已自动回退到控件消息写入。";
            return true;
        }

        private static WindowNode ResolveTextEntryTarget(WindowNode targetWindow, WindowNode focusTarget)
        {
            if (focusTarget != null && focusTarget.Hwnd != 0 && IsWindow(new IntPtr(focusTarget.Hwnd)))
                return focusTarget;

            if (targetWindow == null || targetWindow.Hwnd == 0)
                return null;

            var preferred = FindPreferredTextEntryChild(targetWindow);
            if (preferred != null)
                return preferred;

            return IsLikelyTextEntryClass(targetWindow.ClassName) ? targetWindow : null;
        }

        private static bool TryWriteTextViaControlMessage(WindowNode textTarget, string text, out string message)
        {
            message = string.Empty;
            if (textTarget == null || textTarget.Hwnd == 0)
            {
                message = "未找到可回退写入的文本控件。";
                return false;
            }

            var handle = new IntPtr(textTarget.Hwnd);
            if (!IsWindow(handle))
            {
                message = "文本控件句柄已失效。";
                return false;
            }

            var className = GetWindowClass(handle);
            if (!IsLikelyTextEntryClass(className))
            {
                message = "目标控件不是已知文本输入控件。";
                return false;
            }

            var expected = NormalizeTextForCompare(text);
            if (TryWriteTextViaMessage(handle, text, expected, useReplaceSel: true, out var observed))
            {
                message = "控件消息写入成功。";
                return true;
            }

            if (TryWriteTextViaMessage(handle, text, expected, useReplaceSel: false, out observed))
            {
                message = "控件消息写入成功（WM_SETTEXT 回退）。";
                return true;
            }

            if (string.IsNullOrWhiteSpace(expected))
            {
                message = "控件消息写入已发送。";
                return true;
            }

            message = "控件消息写入后未读到目标文本，当前控件文本：" + TrimForLog(observed);
            return false;
        }

        private static bool TryWriteTextViaMessage(IntPtr handle, string text, string expected, bool useReplaceSel, out string observed)
        {
            observed = string.Empty;
            try
            {
                if (useReplaceSel)
                    SendMessage(handle, EM_REPLACESEL, (IntPtr)1, text ?? string.Empty);
                else
                    SendMessage(handle, WM_SETTEXT, IntPtr.Zero, text ?? string.Empty);
            }
            catch
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(expected))
                return true;

            var lastObserved = string.Empty;
            var ok = WaitUntil(() =>
            {
                lastObserved = NormalizeTextForCompare(ReadControlText(handle));
                if (string.IsNullOrWhiteSpace(lastObserved))
                    return false;

                return string.Equals(lastObserved, expected, StringComparison.Ordinal) ||
                       lastObserved.Contains(expected, StringComparison.Ordinal);
            }, 1200, 60);

            observed = lastObserved;
            return ok;
        }

        private static bool SendUnicodeText(string text, out string message)
        {
            message = string.Empty;
            if (string.IsNullOrEmpty(text))
            {
                message = "缺少文本。";
                return false;
            }

            foreach (var ch in text)
            {
                if (ch == '\r')
                    continue;

                if (ch == '\n')
                {
                    if (!SendVirtualKey((ushort)Keys.Enter, keyUp: false) ||
                        !SendVirtualKey((ushort)Keys.Enter, keyUp: true))
                    {
                        message = "换行发送失败。";
                        return false;
                    }

                    continue;
                }

                var inputs = new[]
                {
                    new INPUT
                    {
                        Type = INPUT_KEYBOARD,
                        Data = new INPUTUNION
                        {
                            Keyboard = new KEYBDINPUT
                            {
                                Vk = 0,
                                Scan = ch,
                                Flags = KEYEVENTF_UNICODE,
                                Time = 0,
                                ExtraInfo = IntPtr.Zero
                            }
                        }
                    },
                    new INPUT
                    {
                        Type = INPUT_KEYBOARD,
                        Data = new INPUTUNION
                        {
                            Keyboard = new KEYBDINPUT
                            {
                                Vk = 0,
                                Scan = ch,
                                Flags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP,
                                Time = 0,
                                ExtraInfo = IntPtr.Zero
                            }
                        }
                    }
                };

                var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
                if (sent != inputs.Length)
                {
                    var lastError = Marshal.GetLastWin32Error();
                    message = lastError > 0
                        ? $"文本输入失败（SendInput={sent}/{inputs.Length}, Win32={lastError}）。"
                        : $"文本输入失败（SendInput={sent}/{inputs.Length}）。";
                    return false;
                }
            }

            message = "文本已发送。";
            return true;
        }

        private static string WrapWindowCommandResult(string rawJson, string operation, string targetWindowTitleContains)
        {
            try
            {
                var wrapper = JsonConvert.DeserializeObject<Dictionary<string, object>>(rawJson)
                    ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                wrapper["type"] = "ui.command";
                wrapper["commandType"] = "window";
                wrapper["operation"] = operation;
                wrapper["targetWindowTitleContains"] = targetWindowTitleContains;
                return JsonConvert.SerializeObject(wrapper);
            }
            catch
            {
                return rawJson;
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

            if (normalizedAction == "double_click")
            {
                var ok = WaitUntil(() => IsWindow(handle) && IsWindowVisible(handle), Math.Min(timeoutMs, 1200), 80);
                message = ok ? "双击验收通过（窗口仍可见）。" : "双击验收失败（窗口不可见或句柄失效）。";
                return ok;
            }

            if (normalizedAction == "right_click")
            {
                var ok = WaitUntil(() => IsWindow(handle) && IsWindowVisible(handle), Math.Min(timeoutMs, 1200), 80);
                message = ok ? "右击验收通过（窗口仍可见）。" : "右击验收失败（窗口不可见或句柄失效）。";
                return ok;
            }

            if (normalizedAction == "set_text")
            {
                var expected = text ?? string.Empty;
                var lastObservedText = string.Empty;
                var ok = WaitUntil(() =>
                {
                    var current = ReadControlText(handle);
                    lastObservedText = current;
                    if (string.IsNullOrWhiteSpace(expected))
                        return true;
                    var normalizedCurrent = NormalizeTextForCompare(current);
                    var normalizedExpected = NormalizeTextForCompare(expected);
                    if (string.IsNullOrWhiteSpace(normalizedCurrent))
                        return false;
                    if (string.Equals(normalizedCurrent, normalizedExpected, StringComparison.Ordinal))
                        return true;
                    return normalizedCurrent.Contains(normalizedExpected, StringComparison.Ordinal);
                }, timeoutMs, 60);
                message = ok
                    ? "文本写入验收通过。"
                    : $"文本写入验收失败，当前控件文本：{TrimForLog(lastObservedText)}";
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

        private static bool MatchesWindowQuery(WindowNode window, string query)
        {
            if (window == null)
                return false;

            foreach (var keyword in ExpandWindowQueryKeywords(query))
            {
                if (ContainsIgnoreCase(window.Title, keyword) ||
                    ContainsIgnoreCase(window.ProcessName, keyword) ||
                    ContainsIgnoreCase(window.ClassName, keyword))
                {
                    return true;
                }
            }

            return false;
        }

        private static IEnumerable<string> ExpandWindowQueryKeywords(string query)
        {
            var normalized = (query ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(normalized))
                return Array.Empty<string>();

            var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                normalized
            };

            if (ContainsIgnoreCase(normalized, "记事本") || ContainsIgnoreCase(normalized, "notepad"))
            {
                values.Add("记事本");
                values.Add("notepad");
            }

            if (ContainsIgnoreCase(normalized, "资源管理器") ||
                ContainsIgnoreCase(normalized, "文件资源管理器") ||
                ContainsIgnoreCase(normalized, "explorer"))
            {
                values.Add("资源管理器");
                values.Add("文件资源管理器");
                values.Add("explorer");
            }

            if (normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                values.Add(normalized.Substring(0, normalized.Length - 4));

            return values;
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

        private static string ReadControlText(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd))
                return string.Empty;

            try
            {
                var lengthResult = SendMessage(hWnd, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
                var length = Math.Clamp(lengthResult.ToInt32(), 0, 32767);
                if (length <= 0)
                    return string.Empty;

                var sb = new StringBuilder(length + 1);
                _ = SendMessage(hWnd, WM_GETTEXT, (IntPtr)sb.Capacity, sb);
                return sb.ToString();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string NormalizeTextForCompare(string value)
        {
            return (value ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Trim();
        }

        private static string TrimForLog(string value, int maxLength = 80)
        {
            var normalized = NormalizeTextForCompare(value);
            if (string.IsNullOrWhiteSpace(normalized))
                return "<empty>";

            return normalized.Length <= maxLength
                ? normalized
                : normalized[..Math.Max(0, maxLength - 3)] + "...";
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
        private struct INPUT
        {
            public uint Type;
            public INPUTUNION Data;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)]
            public MOUSEINPUT Mouse;

            [FieldOffset(0)]
            public KEYBDINPUT Keyboard;

            [FieldOffset(0)]
            public HARDWAREINPUT Hardware;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort Vk;
            public ushort Scan;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int X;
            public int Y;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint Msg;
            public ushort ParamL;
            public ushort ParamH;
        }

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
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr SetActiveWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr SetFocus(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
    }
}
