# UI Agent Runtime 方案记录

## 1. 背景

本项目的目标不是做一套纯视觉“看图点坐标”的桌面自动化，而是基于现有 Windows 结构化 UI 能力，逐步落成一套适合离线双机环境的界面感知、决策、执行闭环。

当前项目已有这些基础：

- `EW-Assistant` 是 WPF 客户端，负责主界面、状态展示、人工确认和业务编排。
- `McpServer` 是 `net8.0-windows` 进程，已经具备 `WindowsUiTools` 提供的结构化快照与执行能力。
- 本地 AI 推理环境是双机部署：
  - 工控机/操作机：运行 `EW-Assistant` 与 `McpServer`
  - AI 推理机：运行 `Qwen3-VL 8B` 与 `gpt-oss-20b`
  - 两台机器通过隔离内网 HTTP 通信

本方案的核心判断是：

- 结构化控件信息比纯视觉坐标稳定。
- 视觉模型适合做“补充观察”，不适合直接拥有执行权。
- 文本模型适合做“从候选里选目标”的决策，不适合直接理解原始桌面坐标。


## 2. 总体目标

最终要实现的目标是：

1. 本地观察当前 Windows 界面
2. 生成统一候选元素列表
3. 把任务与候选交给 Dify 编排的模型链路
4. 得到严格 JSON 决策
5. 在本地执行动作
6. 在本地完成验收与回退

整体模式遵循 OpenClaw 风格：

`observe -> decide -> act -> verify`


## 3. 当前定版架构

### 3.1 进程职责

#### EW-Assistant

职责：

- 主界面入口
- 手动触发观察/执行/验收
- 展示截图、候选列表、原始 JSON
- 后续接入 Dify 决策调用
- 人工确认与日志展示

不负责：

- OCR 推理
- 结构化控件采集
- UI 实际点击执行
- 高频重试与验收轮询

#### McpServer

职责：

- 内嵌 `UiAgentRuntime`
- 本地截图
- 调用 `WindowsUiTools.UiSnapshot`
- OCR
- 本地融合结构化控件与 OCR
- 执行动作
- 本地验收

不负责：

- Dify 工作流编排
- 视觉决策
- 文本决策

#### Dify

职责：

- 编排模型调用顺序
- 先调用 `Qwen3-VL 8B`
- 再调用 `gpt-oss-20b`
- 输出严格 JSON 决策

不负责：

- 本地点击
- 本地窗口焦点恢复
- 高频重试
- 本地验收循环

#### Qwen3-VL 8B

职责：

- 读取标注图和界面截图
- 输出视觉补充观察结果
- 识别结构化层拿不到的视觉语义

不负责：

- 直接输出点击动作
- 直接输出裸坐标执行

#### gpt-oss-20b

职责：

- 基于任务、候选列表、视觉补充结果进行最终决策
- 只从已有 `targetId` 中选择目标
- 返回严格 JSON

不负责：

- 发明新目标
- 直接操作鼠标


## 4. 核心流程

### 4.1 本地观察

`Assistant -> McpServer /runtime/observe`

本地完成：

1. 截图
2. 结构化快照
3. OCR
4. 本地融合
5. 生成统一候选列表

输出字段：

- `runtimeId`
- `snapshotId`
- `imageBase64`
- `annotatedImageBase64`
- `candidates[]`
- `ocr`

### 4.2 模型决策

后续由 `Assistant -> Dify`

Dify 固定工作流：

1. 输入：
   - `task`
   - `runtimeId`
   - `snapshotId`
   - `candidates`
   - `annotatedImage`
   - 风险规则
2. 调 `Qwen3-VL 8B`
3. 代码节点归一化视觉观察
4. 调 `gpt-oss-20b`
5. 代码节点校验 JSON
6. 返回决策结果

### 4.3 本地执行

`Assistant -> McpServer /runtime/execute`

执行优先级固定为：

1. `refId`
2. `selector`
3. `hwnd`
4. 坐标兜底

### 4.4 本地验收

`Assistant -> McpServer /runtime/verify`

验收条件支持：

- 标题包含指定文本
- OCR 文本包含指定文本
- 目标窗口仍可见

验收失败后，后续应按以下顺序处理：

1. 先走本地 fallback
2. 再重新 observe
3. 再次请求 Dify 决策


## 5. 统一候选列表原则

统一候选列表是本方案的关键，不能删除。

原因：

- `UiSnapshot` 返回的是一套结构化控件体系
- OCR 返回的是文本框体系
- 视觉模型返回的是观察结论体系

如果没有本地统一候选列表，模型看到的是三份互相可能冲突的数据，最后很难稳定映射回 `refId/selector/hwnd`。

当前原则：

- 结构化控件是主事实源
- OCR 负责补文字
- 视觉模型只补视觉语义
- 所有结果最终收敛到统一 `targetId`


## 6. 当前代码实现进度

### 6.1 已完成

#### McpServer

已新增：

- `McpServer/Windows/UiRuntimeHttpBridge.cs`
- `McpServer/Windows/UiRuntimeService.cs`

已接线路由：

- `POST /runtime/observe`
- `POST /runtime/execute`
- `POST /runtime/verify`

实现内容：

- 截图
- 调用 `WindowsUiTools.UiSnapshot`
- 调用 `PaddleOCRSharp`
- 结构化控件与 OCR 融合
- 标注图生成
- `runtimeId` 会话缓存
- `targetId -> refId/selector/hwnd` 执行映射
- 基础验收逻辑

#### EW-Assistant

已新增：

- “智能体控制”页内子页签“界面感知”
- `UiRuntimeView.xaml`
- `UiRuntimeView.xaml.cs`
- `AgentMcpBridgeClient` 对 `/runtime/*` 的调用方法

页面已具备：

- 观察当前界面
- 预览原图/标注图
- 查看统一候选列表
- 手动执行选中候选
- 手动执行验收
- 复制给 Dify 的决策输入 JSON

#### 依赖

`McpServer` 已接入：

- `Microsoft.ML.OnnxRuntime`
- `OpenCvSharp4.Windows`
- `PaddleOCRSharp`

当前实际主链路已使用：

- `PaddleOCRSharp`

当前尚未使用但已预留：

- `OpenCvSharp4.Windows`
- `Microsoft.ML.OnnxRuntime`

### 6.2 已完成的构建检查

已验证：

- `dotnet build .\McpServer\McpServer.csproj`
- `MSBuild.exe .\EW-Assistant\EW-Assistant.csproj /t:Build /p:Configuration=Debug /p:Platform=AnyCPU`

两边均可构建通过。


## 7. 当前已知限制

### 7.1 还没有接入 Dify 决策

当前页面能生成“决策输入”，但还没有把这份输入自动发给 Dify，也没有自动接收决策结果再执行。

### 7.2 当前候选主要来自结构化控件与 OCR

现在没有本地 ONNX 控件检测器。

这意味着：

- 标准 Win32/WPF/WinForms 界面可用性较高
- 纯图标、自绘、图片按钮场景仍然依赖后续的 `Qwen3-VL`

### 7.3 自动执行主模块已启用

项目当前为：

- `AgentAutomationService.ModuleEnabled = true`

这意味着：

- `agent_actions` 计划已可接回旧的 AUTO 自动执行队列
- 是否实际入队/执行仍受 `EnableAgentAutomation`、审批闸门与动作校验结果控制


## 8. Dify 侧的固定约定

### 8.1 Qwen3-VL 的职责

Qwen 只返回视觉观察，不返回动作。

建议输出格式：

```json
{
  "observations": [
    {
      "candidateId": "E012",
      "label": "保存按钮",
      "confidence": 0.88,
      "evidence": "右上角软盘图标"
    }
  ],
  "globalNotes": [
    "当前主窗口已激活"
  ]
}
```

### 8.2 gpt-oss-20b 的职责

只做最终决策。

建议输出格式：

```json
{
  "action": "click",
  "targetId": "E012",
  "confidence": 0.92,
  "reason": "任务要求保存，E012 最匹配",
  "fallbackTargetIds": ["E007", "E019"],
  "expectedOutcome": "出现保存成功提示或窗口状态变化",
  "needHumanConfirm": false
}
```

### 8.3 必须遵守的约束

- 只能从 `candidates[].targetId` 中选择 `targetId`
- 不允许生成新目标
- 不允许直接返回裸坐标作为首选执行方式
- 高风险动作必须显式标注确认要求


## 9. 下次继续开发的建议顺序

### 第一步：接 Dify 决策客户端

新增一个 `Assistant` 侧客户端，例如：

- `EW-Assistant/Services/DifyDecisionClient.cs`

职责：

- 把 `UiRuntimeView` 里已有的决策输入 JSON 发送给 Dify
- 接收 Dify 返回的决策 JSON
- 做基础错误处理

### 第二步：在 UiRuntimeView 增加一键决策入口

建议新增按钮：

- “发送到 Dify 决策”
- “按决策执行”
- “决策并执行”

这一步完成后，就能把当前手动三段操作串成单步闭环。

### 第三步：做本地 fallback 链路

当 Dify 返回失败或置信度低时：

1. 优先尝试 `fallbackTargetIds`
2. 再次 `/runtime/observe`
3. 再次请求 Dify

### 第四步：抽一个轻量编排服务

建议新增一个本地编排层，例如：

- `EW-Assistant/Services/UiAgentOrchestrator.cs`

负责：

- `observe -> decide -> execute -> verify`
- fallback
- 日志串联
- 高风险动作确认

### 第五步：最后才考虑接回旧的自动执行框架

在以下条件都满足前，不建议接回旧 AUTO 链路：

- Dify 决策已稳定
- 本地闭环已稳定
- fallback 可用
- 验收规则足够可靠


## 10. 当前关键文件

### McpServer

- `McpServer/Program.cs`
- `McpServer/McpServer.csproj`
- `McpServer/Windows/UiRuntimeHttpBridge.cs`
- `McpServer/Windows/UiRuntimeService.cs`
- `McpServer/Windows/WindowsUiTools.cs`

### EW-Assistant

- `EW-Assistant/MainWindow.xaml`
- `EW-Assistant/MainWindow.xaml.cs`
- `EW-Assistant/Services/AgentMcpBridgeClient.cs`
- `EW-Assistant/Views/UiRuntimeView.xaml`
- `EW-Assistant/Views/UiRuntimeView.xaml.cs`


## 11. 当前构建命令

### McpServer

```powershell
dotnet build .\McpServer\McpServer.csproj
```

### EW-Assistant

```powershell
& 'C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe' .\EW-Assistant\EW-Assistant.csproj /t:Build /p:Configuration=Debug /p:Platform=AnyCPU
```


## 12. 结论

当前方案已经从“口头设计”进入“第一版可运行骨架”阶段。

现在最重要的不是继续扩模型，而是把下面这条最小闭环打通并稳定：

1. 观察
2. 生成候选
3. Dify 决策
4. 本地执行
5. 本地验收

下次继续开发时，直接从“接 Dify 决策客户端 + 单步自动闭环”开始，不要跳去做本地检测模型、游戏模式或多步任务编排。
