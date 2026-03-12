# AGENTS.md — EW-Assistant (WPF) × McpServer (.NET 8)

## 语言约定
- 所有代码注释、技术文档、提交说明一律使用**简体中文**。
- 代码中的标识符、API 名称、JSON 字段保持英文；用户可见字符串按 UI 设计需求呈现。
- 面向开发者的说明、分析、总结全部用简体中文输出。

## 编码约定
- 避免过度包装：仅做透传/一行调用的 helper 不要新增，直接在调用处展开。
- 多轮改动后必须清理冗余/无效代码与未使用的配置/引用，禁止保留不起作用的代码残留。
- 需求回滚或取消时，必须同步移除相关实现/入口/配置，禁止保留“未来可能用到”的遗留代码。

## 文档维护准则
- 任何功能改动完成后，必须同步更新本文件中对应模块说明；未更新文档视为任务未完成。
- 变更涉及协议、配置默认值、异常处理策略时，必须在本文件写明影响范围、运行约束与排查入口。
- 本文件定位为“首次接手项目的全局说明书”：读者不依赖历史记录，仅通过本文件即可建立完整系统认知。
- 文档只描述当前状态，不写“改动过程/前后对比/临时方案/兼容过渡”等叙事。
- 全文按“先系统、后模块、再细节”组织；任何章节都从整体职责、边界、输入输出开始描述。
- 涉及顺序、层级、布局、协议、权限、配置等结构化信息时，直接给出当前完整清单。
- 更新文档前先对照代码事实，确保说明与实际实现一致。

## 会话启动
- 每次新对话开始后，第一步必须先读取本文件（`AGENTS.md`/`AGENTS.MD`）再执行任何分析或改动。
- 首次回复需明确一句“已读取 AGENTS 约束并按其执行”，用于确认规则已生效。

## 不需要编译验证

## 仓库总览
- `EW-Assistant`：WPF 客户端（.NET Framework 4.8.1），依赖 SkiaSharp/AvalonEdit/LiveChartsCore/MdXaml/ClosedXML 等。主窗口当前显示 11 个导航入口：总览 Dashboard、AI 助手、AI 文档、产能看板、报警看板、性能监控、报表中心、预警中心、机台控制、库存管理、设置；“界面感知”“智能体控制”页面实现保留，但主导航入口已隐藏。
- `McpServer`：.NET 8 `net8.0-windows` 可执行 + 托盘程序，使用 MCP HTTP Transport 暴露工具（产能、报警、融合分析、IO、机台命令）。
- 核心后台流程：
  - WPF 启动时会初始化库存模块、按配置启动性能监控与性能自动分析。
  - 主窗体启动 `WorkHttpServer`（默认 `http://127.0.0.1:8091/`）、托管同目录 `McpServer\McpServer.exe`、预创建 AI 助手与预警中心页面、初始化报表并每 30 分钟补齐基础报表。
  - `McpServerProcessHost` 拉起 MCP 前会终止机器上其他同名进程，保证使用当前目录版本。

## 运行与配置
- WPF 配置文件：`D:\AppConfig.json`（`ConfigService` 读写）。
- WPF 字段清单：
  - 数据路径与服务：`ProductionLogPath`、`AlarmLogPath`、`IoMapCsvPath`、`MCPServerIP`、`URL`
  - UI 显示：`TitleBarText`
  - 业务标识：`MachineCode`、`User`
  - 业务 Key：`AutoKey`、`ChatKey`、`DocumentKey`、`VisionKey`、`ReportKey`、`EarlyWarningKey`、`PerformanceKey`
  - 开关与阈值：`EnablePerformanceMonitor`、`EnableDesktopVision`、`DesktopVisionIntervalSeconds`、`DiskUsageThresholdPercent`、`EnableAgentAutomation`、`EnableAgentApproval`、`AgentApprovalHighRiskOnly`、`AgentDryRun`、`AgentMaxRetries`、`AgentActionVerifyTimeoutMs`、`flatFileLayout`、`UseOkNgSplitTables`、`warningOptions`
- 智能体运行约束：`AgentAutomationService.ModuleEnabled=false`（代码级硬禁用）；当前版本下“智能体自动执行”与“桌面视觉截图分析”均不会运行，相关配置项仅保留存档，不触发执行。
- 配置校验约束：
  - `ConfigView` 保存时，上述关键字段不能为空（含 `VisionKey`、`MachineCode`、`User`）。
  - `EnablePerformanceMonitor=true` 时，`PerformanceKey` 必填。
  - `DesktopVisionIntervalSeconds` 允许范围 `1~3600`。
  - `DiskUsageThresholdPercent` 允许范围 `1~100`。
  - `AgentMaxRetries` 允许范围 `0~3`。
  - `AgentActionVerifyTimeoutMs` 允许范围 `200~5000`。
- WPF 默认值（缺字段自动补齐）：
  - 路径默认 `D:\`
  - `MCPServerIP` 默认 `127.0.0.1:8081`
  - `TitleBarText` 缺失时补齐为 `T66-TCT Program Powered By EW AI`
  - `MachineCode` 缺失时补齐为空字符串
  - `User` 缺失或为空时补齐为当前系统机器名（`Environment.MachineName`）
  - `VisionKey` 缺失时补齐为空字符串
  - `DesktopVisionIntervalSeconds` 默认 `10`
  - `DiskUsageThresholdPercent` 默认 `90`
  - `EnableAgentAutomation` 默认 `true`
  - `EnableAgentApproval` 默认 `true`
  - `AgentApprovalHighRiskOnly` 默认 `true`
  - `AgentDryRun` 默认 `false`
  - `AgentMaxRetries` 默认 `1`
  - `AgentActionVerifyTimeoutMs` 默认 `900`
  - `warningOptions` 自动归一化为默认规则参数
- MCP 配置读取：`McpServer/Base.ReadAppConfig()` 也读取 `D:\AppConfig.json`，使用字段：
  - `ProductionLogPath`、`AlarmLogPath`、`IoMapCsvPath`、`MCPServerIP`
  - `FlatFileLayout`、`UseOkNgSplitTables`
  - 兼容保留：`URL`、`AutoKey`、`ChatKey`、`DocumentKey`、`EarlyWarningKey`
- 构建顺序：
  - 先编译 `McpServer`，其 `CopyMcpToAssistantBin` 会复制输出到 `EW-Assistant/bin/Debug/McpServer/`
  - 再启动 WPF；WPF 通过 `McpServerProcessHost` 复用/拉起该目录下的可执行文件
- 运行位数约束：
  - `McpServer` 当前固定为 `x64` 输出；`PaddleOCRSharp` 运行时依赖为 AMD64，工控机需使用 64 位 Windows 环境。
- 本地 HTTP 协议（`WorkHttpServer`）：
  - 仅接受 `POST`
  - 请求体支持 lowerCamel/Pascal 双命名：`errorCode|ErrorCode`、`prompt|ErrorDesc`、`machineCode|MachineCode`、`workflowId|WorkflowId`、`onlyMajorNodes`
  - `machineCode|MachineCode` 字段仅用于兼容保留，AUTO 执行时实际机台编码统一读取 `AppConfig.MachineCode`
  - Dify 请求体中的 `user` 字段统一读取 `AppConfig.User`，不再使用代码硬编码常量
  - 返回语义：受理 `200 {ok:true}`；繁忙 `429 {ok:false,busy:true}`；内部异常 `500`
  - 并发约束：单通道闸门，不排队，最多 1 个自动分析任务
- McpServer 本地 UI 桥接接口（同 `MCPServerIP`）：
  - `POST /agent/ui/snapshot`：调用 `UiSnapshot`，返回窗口/控件快照与 `snapshotId/ref`。
  - `POST /agent/ui/act/ref`：调用 `UiActByRef`，按 `snapshotId+refId` 执行动作。
  - `POST /agent/ui/act/hwnd`：调用 `UiActByHwnd`，按窗口句柄直控动作。
  - `POST /agent/ui/act/selector`：调用 `UiActBySelector`，按稳定 selector（标题/类名/进程名/子控件）执行动作。
  - `POST /agent/ui/wait`：调用 `UiWaitWindow`，等待目标窗口出现。
  - `POST /agent/ui/monitor/status`：调用 `UiMonitorStatus`，查看增量窗口缓存命中与版本状态。
- McpServer 本地 UI 运行时接口（同 `MCPServerIP`，供 Assistant 内部页面调用，不走 MCP tool 语义）：
  - `POST /runtime/observe`：调用 `UiRuntimeService.ObserveAsync`，执行截图、结构化快照、OCR 融合并返回 `runtimeId/snapshotId/candidates/imageBase64/annotatedImageBase64`。
  - `POST /runtime/execute`：调用 `UiRuntimeService.ExecuteAsync`，按 `targetId -> refId/selector/hwnd` 优先级执行动作。
  - `POST /runtime/verify`：调用 `UiRuntimeService.VerifyAsync`，按标题、文本、目标可见性做本地验收。

## 日志与本地数据
- WPF 日志目录：
  - UI 信息流：`D:\Data\AiLog\UI\yyyy-MM-dd.log`
  - 主窗体右侧“AI运行信息”列表支持复制：可多选后点击“复制选中”、右键菜单复制、或使用 `Ctrl+C`。
  - 聊天：`D:\Data\AiLog\Chat\yyyy-MM-dd.txt`
  - 自动分析：`D:\Data\AiLog\Auto\yyyy-MM-dd.txt`
  - 文档 AI：`D:\Data\AiLog\DocumentAI\yyyy-MM-dd.txt`
  - 预警 AI：`D:\Data\AiLog\WarningAI\yyyy-MM-dd.log`
  - 性能 AI：`D:\Data\AiLog\PerformanceAI\yyyy-MM-dd.log`
  - 桌面视觉：`D:\Data\AiLog\VisionDeskTopLog\yyyy-MM-dd.log`（同目录保存轮询截图 `desktop-yyyyMMdd-HHmmssfff.png`）
  - 报表生成日志：`D:\Data\AiLog\Reports\yyyy-MM-dd.log`
- MCP 日志目录：
  - 工具调用总日志：`D:\Data\AiLog\McpTools\yyyy-MM-dd.txt`
  - IO 细粒度日志：`D:\Data\AiLog\McpTools\io-command-yyyy-MM-dd.log`（D 盘不可写时回落到运行目录 `AiLog/McpTools`）
- 本地业务数据目录：`D:\DataAI`
  - 库存：`inventory_spareparts.json`、`inventory_transactions.json`
  - 报表：`Reports/{ReportType}/...md`
  - 预警：`warning_tickets.json`、`WarningAnalysisCache.json`
  - 性能分析历史：`performance_ai_history.json`

## 数据输入与解析约定
- 产能 CSV（WPF/预警/报表）：
  - 单表默认按 `小时产量yyyyMMdd.csv` 读取；自动识别分隔符（`,`/`;`/Tab）。
  - `PASS/FAIL` 列按别名识别（如 `pass/良品/ok`、`fail/不良/ng/抛料`）。
  - `UseOkNgSplitTables=true` 时改读 `{yyyy-MM-dd}-产品记录表.csv`（OK）与 `{yyyy-MM-dd}-抛料记录表.csv`（NG），优先日目录再回根目录。
  - 分表模式按时间列逐行累计到小时桶（0-23），超范围行丢弃。
- 报警 CSV（WPF/预警）：
  - `flatFileLayout=true`：按日目录 `yyyy-MM-dd` 扫描；
  - `flatFileLayout=false`：按根目录扫描符合 `yyyy-MM-dd.csv` 或 `yyyy-MM-dd-报警记录表.csv` 的文件；
  - 自动识别分隔符，编码由 `CsvEncoding` 探测（优先 GB 系列，失败回退 UTF-8）。
  - 时长列缺失时使用 `Start/End` 差值补齐；输入时长默认按秒转分钟。
- IO 映射（MCP）：
  - `IoMapRepository.LoadFromXlsx` 读取 `IoMapCsvPath` 指定 Excel（默认首工作表，表头行=1）。
  - 仅使用第 1 列和第 9 列：
    - 组1：`Close=30000`、`Open=30001`、`CheckBase=30100`
    - 组2：`Close=30003`、`Open=30002`、`CheckBase=30140`
  - 每组 `CheckIndex` 为 1..16，按 LSB 编号（`1=最低位/右一位`，`16=最高位/左一位`）；超过 16 个点后 `CheckAddress` 递增 1。

## 核心模块速览
- **AIAssistantView**：
  - 基于 `DifyChatAdapter` 调用 `Config.URL + /chat-messages`（`ChatKey`），SSE 流式输出，支持 token 合并与整段替换。
  - 支持流程节点进度卡片（`workflow_started/node_started/node_finished/message_end`）。
  - `HistoryLimit` 默认 10，达到后清空旧消息；`Stop` 会调用 `/chat-messages/{task}/stop`。
- **DocumentAiView**：
  - `DocumentMindMapParser` 与 `DocumentChecklistParser` 通过 `FileWorkflowClient` 调用文件型 Workflow（`DocumentKey`）。
  - 支持拖拽/选文件、思维导图平移缩放、Checklist 生成、导出。
- **DashboardView**：
  - 读取近 7 天与当日 24 小时产能，Skia 绘制趋势/小时堆叠/良率环图。
  - 报警侧优先走 `AlarmLogCache` + `AlarmLogCompute`，自动刷新默认 10 秒。
- **ProductionBoardView**：
  - 大屏产能看板：周趋势、当日 24 小时、TOP 统计、低良率提示。
  - 仅在查看“今天”时执行自动刷新（10 秒）。
- **AlarmView**：
  - 报警周趋势、小时分布、类别 TOP、时长占比、明细联动。
  - 支持近 7 天日期切换，默认 10 秒自动刷新（查看非今天时默认不自动刷）。
- **PerformanceMonitorView**：
  - 展示 CPU/进程、内存、磁盘、规则事件与 AI 分析历史。
  - 支持手动触发测试事件 `CPU_TOTAL_HIGH_TEST` 并立即分析。
- **ReportsCenterView**：
  - 浏览/生成/重生成/导出 `DailyProd`、`DailyAlarm`、`WeeklyProd`、`WeeklyAlarm` Markdown 报表。
- **WarningCenterView**：
  - 规则引擎 + 工单 + AI 分析。
  - 页面每 10 秒检查产能/报警文件写入时间，变更后重算并异步补齐 AI 分析。
- **MachineControl**：
  - 调用 `http://127.0.0.1:8081` 统一命令接口，所有操作先确认再执行。
- **UiRuntimeView**：
  - 页面用于手动触发本地 `observe / execute / verify`，展示截图预览、统一候选列表与原始 JSON；当前版本主导航入口“界面感知”隐藏。
  - 页面会生成供 Dify 决策工作流使用的输入载荷预览；当前只做人工调试与链路联调，不直接接管自动执行队列。
- **AgentControlView**：
  - 智能体能力中心页面当前处于临时停用状态：主导航入口“智能体控制”隐藏，路由层拒绝进入页面。
  - 页面根容器按 `AgentAutomationService.ModuleEnabled` 绑定禁用；即使被打开，任务控制台、配置面板与测试按钮也不可交互。
- **AgentAutomationService**：
  - 服务由常量 `ModuleEnabled=false` 硬禁用：`TryExecuteFromAiTextAsync/EnqueueFromAiTextAsync` 直接返回“智能体控制模块已临时停用”，不解析动作计划、不入队。
  - 队列 Worker 在禁用状态不启动；`GetRuntimeSnapshot()` 返回空队列 + 暂停态快照。
  - 队列控制接口 `PauseQueue/ResumeQueue/ApproveTask/RejectTask/CancelTask` 在禁用状态全部返回 `false`，不改变任务状态。
- **InventoryView**：
  - 本地库存管理（文件仓储），支持备件 CRUD 与入库/出库/调整、流水查看。
- **ConfigView**：
  - `AppConfig.json` 可视化编辑、重载、保存、校验并广播 `ConfigChanged`。
  - 设置页提供 `MachineCode`、`User`、`TitleBarText` 配置入口；页面文案分别为“机台编码”“User”“顶部标题栏”。
  - `TitleBarText` 用于主窗体顶部标题栏中间文案，保存后会通过 `ConfigChanged` 动态生效。
  - `MachineCode` 作为 AUTO 分析与后续自动执行链路的统一机台编码来源，`User` 作为 Dify 调用统一用户标识来源。
  - 设置页不提供“桌面视觉/智能体自动执行”参数编辑入口；该组参数当前处于模块冻结状态，不参与运行。
  - 视觉 Workflow 输入固定为：`inputs.picture`（单文件对象，`type=image/transfer_method=local_file/upload_file_id`）与 `inputs.prompt`（文本提示词）。

## 性能监控模块
- 采样频率：
  - CPU：1 秒
  - 内存：1 秒
  - 磁盘：15 秒（限制在 10~30 秒范围内）
- 规则引擎：
  - CPU 总占用阈值固定 `80%`，触发 `CPU_TOTAL_HIGH`
  - 磁盘阈值来自 `DiskUsageThresholdPercent`（默认 90）
  - 事件通过 `PerformanceMonitorService.PerformanceEventsRaised` 广播
- 自动 AI 分析：
  - 监听性能事件，过滤测试事件后触发
  - 同类型事件 2 小时冷却；触发记录保留 30 分钟
  - 使用 `Config.URL + /workflows/run` + `PerformanceKey`
  - 历史写入 `D:\DataAI\performance_ai_history.json`（最多 200 条，保留 7 天）
- 启停约束：
  - `EnablePerformanceMonitor=false` 时，`App` 启动后不会启动性能采集/自动分析，并在配置切换时动态停止

## 报表中心
- 报表类型：`DailyProd`、`DailyAlarm`、`WeeklyProd`、`WeeklyAlarm`。
- 存储位置：`D:\DataAI\Reports\{Type}\`。
- 命名规则：
  - 日报：`{Type}_{yyyy-MM-dd}.md`
  - 周报：`{Type}_{start~end}.md`
- 生成链路：
  - `ReportCalculators` 本地聚合 CSV
  - `ReportPromptBuilders` 组装任务 + 数据 JSON
  - `LlmWorkflowClient` 调用 `URL/workflows/run`（`ReportKey`）
  - `ReportMarkdownFormatters` 合成最终 Markdown
- 调度策略：
  - `ReportScheduler` 每 30 分钟检查一次
  - 检查最近 3 天窗口（含今天），自动跳过当天日报，仅补历史日报
  - 自动补上一自然周周报
- 异常策略：
  - 生成失败写 UI 信息流与 `AiLog/Reports`，不阻塞主线程

## 预警中心
- 数据源：
  - `ProductionCsvReader`、`AlarmCsvReader` 读取 `AppConfig` 指定路径
  - 支持 `UseOkNgSplitTables` 与 `flatFileLayout`
- 规则引擎：
  - `WarningRuleEngine.BuildWarnings(now)` 当前按**最近 12 小时窗口**计算（`now-12h ~ now`）
  - 基线参数来自 `warningOptions`，默认 Lookback 14 天
  - 基线缓存 TTL 5 分钟，支持规则压制（`SuppressionHours`）
- 工单与状态：
  - 持久化文件 `D:\DataAI\warning_tickets.json`，保留 7 天
  - 当前常用状态流转：`Active -> Processed -> Resolved`
  - UI 的 `Pending` 过滤等价于 `Active/Acknowledged`
- AI 分析：
  - `AiWarningAnalysisService` 调用 `URL/workflows/run` + `EarlyWarningKey`
  - 结果缓存到 `WarningAnalysisCache.json`，同会话失败项避免重复请求

## 库存管理
- `InventoryModule` 启动时初始化，数据目录固定 `D:\DataAI`。
- `FileInventoryRepository` 使用 `SemaphoreSlim` 串行化读写。
- 文件：
  - 备件主数据：`inventory_spareparts.json`
  - 流水：`inventory_transactions.json`
- 流水字段包含：`QtyChange`、`AfterQty`、`Reason`、`Operator`、`RelatedDevice`。
- `InventoryRepositoryMode=Api` 仍未实现，当前仅可用 File 模式。

## MCP 工具与数据接口
- `MCPTools.Tool`（通用命令）：
  - 基础样例：`GetCurrentTime`、`OpenThisPC`
  - 机台命令：`ClearMachineAlarms`、`ResetMachine`、`StartMachine`、`PauseMachine`、`VisionCalibrateMachine`、`QuickInspectionMachine`
  - 命令网关固定 `http://127.0.0.1:8081`，请求 JSON `{action,target,params}`
- `ProdCsvTools`（产能）：
  - `GetProductionSummary`、`GetWeeklyProductionSummary`、`GetHourlyStats`、`QuickQueryWindow`、`GetSummaryLastHours`、`GetProductionRangeSummary`
  - 支持单表与 OK/NG 分表；最近 N 小时按整点对齐；缺文件返回 warnings 并补齐结构
- `ProdAlarmTools`（产能+报警融合）：
  - `GetHourlyProdWithAlarms`、`GetAlarmImpactSummary`、`GetTopAlarmsDuringLowYield`、`AnalyzeProdAndAlarmsNL`
  - 影响分析使用去重并集后的报警秒数，返回相关系数与 `weeklyTotals`
  - 日期支持 `yyyy-MM-dd / MM-dd / dd`（自然语言入口仅支持“本月 d1-d2”表达）
- `AlarmCsvTools`（报警统计）：
  - `GetAlarmRangeWindowSummary`、`QueryAlarms`
  - 日期参数要求 `yyyy-MM-dd`
  - `TimeWindow` 为闭区间（`Contains: t >= From && t <= To`）
  - `flatFileLayout=true` 时按日目录逐天读取
- `IoMcpTools`（IO）：
  - `IoCommand`：仅支持 open/close 语义（拒绝 toggle）
  - `IoQueryStatus`：批量查询 IO 当前状态
  - `IoCommand` 在执行 open 且读回地址前缀为 `3010` 时，会将读回地址切换为对应 `3012x` 做状态核验
  - `IoCommand` 回读位语义按地址角色判定：`3010x` 的 bit=1 表示 close，`3012x` 的 bit=1 表示 open；其他地址按兼容默认语义判定
  - `IoCommand` 回读校验状态：`ok`、`readback_unexpected`、`readback_unavailable`、`timeout`
- `WindowsUiTools`（Windows UI 自动化）：
  - `UiSnapshot`：采集可见窗口与目标窗口子控件，返回 `snapshotId` 与 `ref` 映射。
  - `UiActByRef`：按 `snapshotId + refId` 执行动作（`activate/click/set_text/close`），支持验收与重试。
  - `UiActByHwnd`：按窗口句柄直控动作（建议仅在 ref 缺失时使用），支持验收与重试。
  - `UiActBySelector`：按稳定 selector（窗口标题/类名/进程名/子控件）执行动作，适合 ref 失效恢复。
  - `UiWaitWindow`：按标题关键字等待窗口出现。
  - `UiMonitorStatus`：输出增量窗口缓存版本、命中率、刷新时间，用于监控性能。
  - 并发约束：按 `lane` 串行 + 全局并发阈值，避免多任务抢占同一 UI 环境。
  - 风险约束：`close` 属于高风险动作，必须显式传入 `confirmed=true`。
  - 幂等约束：`UiActByRef/UiActByHwnd/UiActBySelector` 支持 `idempotencyKey` 结果复用，避免重复执行。
- 返回格式约定：
  - 数据分析类工具主要返回 JSON 字符串
  - 机台通用命令工具可返回普通文本
  - 大部分参数错误按 `{type:"error", where, message}` 返回

## 故障排查入口
- 自动分析接口返回 429：
  - 先看 `WorkHttpServer` 请求频率与 `DifyWorkflowClient` 单闸门状态（`IsBusy`）。
- 性能监控无数据/无 AI：
  - 检查 `EnablePerformanceMonitor`、`PerformanceKey`、`DiskUsageThresholdPercent`。
  - 查看 `D:\Data\AiLog\PerformanceAI` 与 `D:\DataAI\performance_ai_history.json`。
- 桌面视觉上传失败：
  - 当前代码约束：`AgentAutomationService.ModuleEnabled=false`，桌面视觉链路被冻结，不会启动上传。
  - 检查 `URL`、`VisionKey` 是否已保存且生效。
  - 检查 `D:\Data\AiLog\VisionDeskTopLog\` 是否可写、桌面尺寸是否有效。
  - 核对应用图片大小限制（截图默认以 `png` 上传）。
  - 查看 UI 信息流关键字 `[DesktopVision]`。
- 桌面视觉 Workflow 失败：
  - 当前代码约束：`AgentAutomationService.ModuleEnabled=false`，桌面视觉链路被冻结，不会调用 Workflow。
  - 核对 Workflow 开始节点变量名是否为 `picture`（单文件）与 `prompt`。
  - 确认目标应用已发布且 `VisionKey` 对应该 Workflow 应用。
  - 查看 UI 信息流关键字 `[DesktopVision]` 与日志中的 HTTP 返回体。
- 预警中心无记录：
  - 核对 `ProductionLogPath`、`AlarmLogPath`、`flatFileLayout`、`UseOkNgSplitTables`。
  - 确认文件名是否符合 `yyyy-MM-dd*.csv` 约定。
- MCP 工具失效：
  - 检查 `EW-Assistant/bin/Debug/McpServer/` 是否存在完整产物。
  - 查看 `D:\Data\AiLog\McpTools` 与 UI 信息流中的 `McpServerProcessHost` 启停日志。
- Windows UI 工具执行异常：
  - 先调用 `UiSnapshot` 验证目标窗口是否可见，确认 `snapshotId/refId` 未过期。
  - `UiActByRef/UiActByHwnd/UiActBySelector` 如返回策略拒绝，检查 `action` 与 `confirmed` 参数是否符合风险约束。
  - 若返回验收失败，检查 `retries`、`verifyTimeoutMs`、`verifyTitleContains` 参数是否与现场界面一致。
  - 若动作重复触发，核对 `lane` 与 `idempotencyKey` 是否复用导致结果去重。
- 界面感知页面无候选或无截图：
  - 先检查 `POST /runtime/observe` 返回的 `ok`、`message`、`ocr.error` 字段，再确认目标窗口是否位于前台或标题过滤是否过严。
  - 若只返回结构化候选、没有 OCR 文字，检查工控机上的 `PaddleOCRSharp` 运行时依赖与位数是否匹配。
  - 若执行失败，优先检查候选是否含 `refId`；没有稳定引用时，确认 `selector/hwnd` 与现场窗口句柄是否一致。
- AUTO 分析未触发 UI 自动执行：
  - 当前代码约束：`AgentAutomationService.ModuleEnabled=false`，AUTO 阶段不会触发 UI 自动执行，属于预期行为。
  - 当前实现不会向主窗体右侧 AI 信息流注入“智能体控制模块已停用/禁用”提示；排查时请以业务状态与 `D:\Data\AiLog\UI\` 日志文件为准。
  - 如需恢复执行，需先修改代码常量并重新发布客户端；仅修改 `AppConfig.json` 智能体开关无效。
- 报警知识库未生效：
  - `MainWindow_Loaded` 会按 `IoMapCsvPath` 同目录加载 `报警知识库IO.xlsx`。
  - 入口日志：UI 信息流关键字“报警知识库”。

## 开发注意事项
- 全程使用 UTF-8（无 BOM）读写文件；非 ASCII 文本一律使用简体中文。
- 本地依赖仅限 Windows（托盘/HttpListener/WinExe），避免引入跨平台不支持的 API。
- 新增 CSV 字段时保持向后兼容，不得破坏现有命名与路径约定（D 盘默认目录）。
- MCP 工具日志写入失败时必须静默，不得阻断业务主流程。
- 涉及端口监听（MCP、HttpListener urlacl）时需提前处理管理员权限。
