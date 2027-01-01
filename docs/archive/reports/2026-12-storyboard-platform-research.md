# Storyboard IDE · 宿主、预览与 Agent 资料对照

> 2027-01-02 从 2026 年 12 月的设计资料摘录。上游实现与许可证结论限于所引版本，不表示已引入依赖。实际范围见[路线总览](<../../storyboard-ide-roadmap.md>)，运行时组合仍为[技术提案](<../../storyboard-ide-harness.md>)。

## 桌面与 Web 舞台

- [共享采样器](<../../../shared/Storyboard/StoryboardSampler.cs>)接收未校准媒体秒，输出绘制项、裁切数据和 HUD 样式。[共享工程](<../../../shared/DynamiteUniverse.Shared.csproj>)是普通 .NET 9 库。浏览器候选从不依赖文件系统的解析、编译、采样路径开始，不能据此假定整库已经适配浏览器。
- [现有绘制](<../../../presentation/game/storyboard/StoryboardCanvas.cs>)及[裁切几何](<../../../presentation/game/storyboard/StoryboardGeometry.cs>)依赖 Godot。浏览器端另写绘制时需验证变换次序、加色、渐变、嵌套裁切和粒子辉光。游戏合成还涉及 Note、视频和原生 HUD，单独画出背景只验证了一部分。
- [Godot 4.7 官方 Web 导出说明](https://github.com/godotengine/godot-docs/blob/4.7/tutorials/export/exporting_for_web.rst)说明 C# 项目不能直接导出 Web，Web 目标使用 WebGL 2.0 和 Compatibility 渲染器。[当前游戏资源管理](<../../../client/scripts/game/gameplay/StoryboardResidencyLedger.cs>)在非 headless 环境要求 RenderingDevice。即使另写 Godot Web 展示层，也需要重新处理这条加载路径。

| 路线 | 收益 | 需要承担的工作 |
| --- | --- | --- |
| 桌面 React 外壳 + 原生 Godot 舞台 | 沿用游戏 C# 绘制和采样，适合真实合成与 Agent 取帧 | 已测内嵌分栏缩放、弹窗遮挡和工作区切换，跨屏 DPI 与可见窗口焦点仍待验证。浏览器无法直接启动此舞台。 |
| React + TypeScript 完整实现 | 浏览器直接运行，部署简单 | 维护第二套 UVSB 解析、拍时钟、粒子和绘制逻辑，持续做一致性测试。 |
| React + .NET WebAssembly 采样 + TypeScript/WebGL 2 绘制 | 保留现有 C# 动画求值，舞台能放入网页画布 | 参考 [.NET 的浏览器互操作](https://learn.microsoft.com/aspnet/core/client-side/dotnet-interop/wasm-browser-app)。需实测下载及启动成本、兼容性、每帧数据传输和视觉一致性。优先试批量数值缓冲，避免逐对象交互和每帧 JSON。 |

[临时探针](<2026-12-14-storyboard-probes.md#web-stage-probe>)验证了四组样片的 .NET WASM 采样和 WebGL 2 绘制。尚需对照真实谱面、HUD、视频、Godot Shader 与 3D。React 负责界面和操作意图，舞台自行推进播放。浏览器制谱器另议。

## Agent 框架许可初筛

框架分工和技术依据见[运行时组合](<../../storyboard-ide-harness.md>)。复用时记录版本、许可、依赖与本地改动。

[DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/LICENSE)、[Pi](https://github.com/earendil-works/pi/blob/967fcb228511832e677b4fb98b092e517ac2b67a/LICENSE)、[OpenCode](https://github.com/anomalyco/opencode/blob/b32ca1ef159d1ffa13402537c92ce4760b60a8c2/LICENSE) 仓库根许可为 MIT，[Codex](https://github.com/openai/codex/blob/2cf1fa1e9ed5bbb516d47a21a4c22dd4b23111aa/LICENSE) 为 Apache-2.0。限制商业用途的源码许可也可单独评估，需逐项核实修改、嵌入、再分发和依赖条件。项目零收入本身不足以判定符合所有许可。

[DeepSeek Harness 技能注册](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/skills.md)区分提供者注册和资源发现。[Pi 的默认做法](https://github.com/earendil-works/pi/blob/main/packages/coding-agent/docs/skills.md)把技能名称、描述和路径放进系统提示，按需读正文。[Pi SDK](https://github.com/earendil-works/pi/blob/main/packages/coding-agent/docs/sdk.md)允许宿主自定义资源加载。这些机制给出原型入口，具体能否控制首轮请求、保留 Ask 与 Approval、支持前台转后台和模型切换，仍需用同一任务对照。

## DeepSeek Harness 源码依据

下面均指 [deepseek-ai/deepseek-harness 固定提交](https://github.com/deepseek-ai/deepseek-harness/tree/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87)。本表依据上游源码、测试和文档。另在[临时探针](<2026-12-14-storyboard-probes.md#harness-probe>)单独运行日志缓冲和中断恢复函数，未启动完整 DSH 运行时。

| 主题 | 本次核实的行为 | 对我们的意义 |
| --- | --- | --- |
| 前台转后台 | [本地 Bash 实现](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/shell/tool-bash/src/index.ts#L405-L475)及[测试](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/shell/tool-bash/tests/background.spec.ts#L210-L270)在启用相应支持时先登记任务。前台等待超时且进程已启动，返回原任务 ID 和此前输出，后续可从相同位置继续读取。准备阶段超时另行处理。 | 手动「转后台」可复用同样的等待机制。此处核实的是超时转后台，手动按钮属于我们的提案。 |
| 后台并发 | [本地注册表](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/jobs/jobs-local/src/index.ts#L220-L240)按所有者限制活跃数，[默认值为 10](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/jobs/jobs-local/src/index.ts#L35)。 | 本项目不采用这个上限。工具自身占用设备或外部服务排队，应如实报告。 |
| 结果交付 | [任务生命周期与输出](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/jobs.zh.md)将登记与完成事件归给原会话，任务可以晚于该轮结束。用户查看日志与模型读取增量输出互不干扰。 | 切换聊天后仍能追溯结果，不会因用户展开日志导致模型漏读。 |
| 长会话 | [会话](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/session.zh.md)保存按顺序追加的事件，按需生成模型消息。[压缩](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/compaction.zh.md)和[崩溃恢复](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/persistence.zh.md)有明确的开始、结束与中断记录。 | 压缩后的模型输入和用户可回看的历史可以不同。重开后能区分“上次中断”和“已完成”。 |
| 工作区、跨会话引用 | [工作区](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/workspace.zh.md)将稳定 ID 与目录路径分开并记录会话归属。[会话引用](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/session-reference.zh.md)提供结构化跨会话引用。 | 项目可以有多个会话。把另一段对话的结论带过来，应能追溯来源。 |

## 长结果处理

| 上游固定版本 | 源码中的做法 | 用在本产品的哪一步 |
| --- | --- | --- |
| OpenCode [命令完成](https://github.com/anomalyco/opencode/blob/b32ca1ef159d1ffa13402537c92ce4760b60a8c2/packages/core/src/tool/plugin/shell.ts#L286-L298)和[结果展示](https://github.com/anomalyco/opencode/blob/b32ca1ef159d1ffa13402537c92ce4760b60a8c2/packages/core/src/tool/plugin/shell.ts#L200-L206) | 捕获输出被截短时附上完整输出文件的位置 | 命令日志边写边存，模型拿到可搜索的依据，不用重跑生成器 |
| Pi [读取文件](https://github.com/earendil-works/pi/blob/967fcb228511832e677b4fb98b092e517ac2b67a/packages/coding-agent/src/core/tools/read.ts#L322-L347) | 说明本次读到哪一行、下次从哪继续，单行过长另行处理 | 分页返回下一页入口，单个巨大对象可再选字段或范围，避免一直重读同一行 |
| Codex [MCP 结果处理](https://github.com/openai/codex/blob/2cf1fa1e9ed5bbb516d47a21a4c22dd4b23111aa/codex-rs/utils/output-truncation/src/lib.rs#L99-L164)和[混合内容处理](https://github.com/openai/codex/blob/2cf1fa1e9ed5bbb516d47a21a4c22dd4b23111aa/codex-rs/utils/output-truncation/src/lib.rs#L388-L458) | 保留错误标志，复核 JSON 转义后的字节数。混合输出中，文本可节选，音频按估算成本整块取舍 | 最后检查实际请求，给多项并行调用预留各自的状态和引用，媒体按模型能力单独估算 |
| DSH [压缩时修剪旧结果](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/compaction/compaction-tool-result-pruner/README.zh.md)和[移出旧图片](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/compaction/compaction-image-offload/src/projection.ts#L8-L30) | 上下文出现压力后可先确定性地缩短旧文本，选定图片可从后续请求中移出，原事件仍可回查 | 保留对话和调用关系，减少旧结果反复占用。仍然超限时才总结更早的讨论 |

## 上下文工程参考

2026-12-14 源码调研。更多对照见[提示词与技能研究](<2026-12-14-storyboard-prompt-research.md>)。

| 项目 | 查到的做法 | 可供 Storyboard 讨论的启发 |
| --- | --- | --- |
| [Aider RepoMap](https://aider.chat/docs/repomap.html) | 用仓库符号关系图作为精简代码库概览，按预算挑选相关定义。源码 [aider/repomap.py](https://github.com/Aider-AI/aider/blob/main/aider/repomap.py)。 | 专业工程上下文可先给文件／类型地图，再由模型读具体源码。长生成工程不必每轮全部塞入上下文。 |
| [Continue Context Providers](https://github.com/continuedev/continue/tree/main/core/context/providers) | 文件、打开文件、代码库检索等提供器将不同来源统一为可发现、可检索的上下文项；代码库提供器按 query 做检索。例子：[CodebaseContextProvider.ts](https://github.com/continuedev/continue/blob/main/core/context/providers/CodebaseContextProvider.ts)、[FileContextProvider.ts](https://github.com/continuedev/continue/blob/main/core/context/providers/FileContextProvider.ts)。 | 宿主状态、谱面区间、当前帧、选中对象、素材和分析结果适合成为不同的按需上下文工具；每项应带来源与身份。 |
| [Continue Markdown Skills](https://github.com/continuedev/continue/blob/main/core/config/markdown/loadMarkdownSkills.ts) | 从全局和工作区技能目录发现 SKILL.md，验证 name 与 description，再读取技能正文及目录附属文件。 | 适合参考“短说明供发现、详细指引按需读、辅助程序和资料放在技能目录”的分层。技能数量变多时需要搜索与冲突显示。 |
| [OpenAI Codex 项目指引](https://github.com/openai/codex/blob/main/docs/agents_md.md) 与[配置说明](https://github.com/openai/codex/blob/main/docs/config.md) | 项目指引描述工作区约定；配置另行管理运行行为与权限。 | Storyboard 的项目创作约定、Skill 工作流和宿主权限应分层表达。自然语言要求不能替代宿主对工具的授权决定。 |
