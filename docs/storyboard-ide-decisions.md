# Storyboard IDE 设计决策

**当前进度**　UVSB、C#／C++ SDK、Godot 本地演出和制作端渲染校验已接通。[独立 IDE 开发版](<../storyboard-ide/README.md>)已搭建 Electron、React 和 TypeScript 双工作区，支持只读谱包、2D 草图、创作笔记和本机 UVSB 草稿。专业区已接单差分作者工程、C# 与 UVSB 实时诊断、可信 C# 生成器和预览对照。Windows 已内嵌 Godot 原生舞台，提供合成、演出和谱面三种模式，支持原生拾取、Shader、3D、视频和单帧 PNG。Agent、写包与谱包导出未接入。先看[舞台用法](<storyboard-stage.md>)、[已测范围](<verification.md#storyboard-ide-desktop>)。以下是 2026-12-14 至 16 日确认的产品方向，专题中的技术提案仍可调整。

## 两种创作方式，一个工程

| 工作区 | 作者看到什么 | 怎么完成创作 |
| --- | --- | --- |
| 普通 | 舞台、音乐导航、对话和可播放的候选 | 描述愿望、提供素材、看效果、继续提意见。Agent 处理素材、编写生成器、调效果并检查。无需看源码或手调参数，工具调用和结果可展开 |
| 专业 | 代码、生成器、素材、预览、诊断与来源 | 直接编写和调试，也可让 Agent 协助。能接手普通工作区产出的可编辑工程 |

两种工作区有各自的布局和氛围，产品风格与 DynaMaker UV 分开。切换延续同一首歌、工作进度和对话。[切换与资源库](<storyboard-ide-library.md>)、[段落实例](<storyboard-ide-creative-review.md>)和[专业工作区参考](<storyboard-editor-plan.md>)分别描述交互提案。

## 从愿望到采用

1. **固定引用。** 每条消息记录工程、精确差分、预览版本、播放状态、媒体时间、拍位和选区。作者可附加画面、区域、区间、对象、历史版本或外部媒体。继续播放后，“这里”仍指发送时的位置。
2. **按需观察。** Agent 可读文件、处理音视频、查谱面和向宿主取帧。宿主按模型能力转换媒体，截图按需提供。后台舞台独立试渲染，前台保留作者的播放位置。
3. **制作。** 在同一对话中讨论方案、试做片段或完成全曲。试做没有独立模式。类似 `/goal` 的持续目标允许 Agent 自主检查和迭代。每工程同时只有一个主会话，可调用子代理。
4. **等待。** 前台任务只阻塞发起它的 Agent，界面仍可用。允许原任务转后台，Agent 随即继续。后台任务不设统一数量上限。任务是否等待和画面在哪个舞台显示相互独立。
5. **交付。** Agent 展示可预览的候选，用户决定采用。草稿迭代不逐次提交 Git。普通作者用自然语言管理本地历史。采用、留档和写入目标差分的谱包分别处理。详见[会话与作品历史](<storyboard-ide-sessions.md>)和[写包边界](<storyboard-ide-implementation.md>)。

## 权限与长期积累

- **Ask** 询问创作意图，允许文字、图片、试听选项和自由回答。**Approval** 授权具体操作，说明影响范围，支持本次允许、工程内记住或拒绝。
- 权限分级，参考只读、按需批准、自动审核和完整访问。允许按权限联网、访问工作区外文件、执行命令和脚本、调用桌面应用。默认档位、审核机制与授权记忆范围待定。
- Agent 可维护工程内的 Markdown，记录构思、段落意图、取舍和须保护的内容。**Agent 主动积累跨工程记忆、效果或 Skill 必须先 Ask**，完整访问也适用。未同意就不保存。
- 个人库独立于谱包。宿主离线登记、检索、导入和导出效果及素材，支持独立实时预览，无需预录视频。用 Skill 约定效果目录和提取流程。暂不做在线服务。

## 宿主与技术路线

## Agent 阶段实施起点

2026-12-16 决定开始 Agent 阶段。IDE 已具备接入所需的稳定创作表面：普通／专业工作区、版本化原生舞台、对象与源码关联、时间和选区、UVSB 草稿、F5 预览及已有的 Shader／3D／视频资源。舞台的设备覆盖与少量交互细节记在[后续清单](<storyboard-ide-plugin-research.md#原生舞台后续>)，不作为 Agent 开工门槛。

第一步做一个窄的端到端切片：在普通工作区发起一轮可流式回答的 Agent 会话，把消息发出时的工程、精确差分、预览版本、媒体时间和选区冻结成引用；Agent 先只使用只读的工程／谱面查询和舞台观察；回答与工具调用都能在 UI 展开，切换到专业区仍保留同一会话。用可替换的模型适配接口和确定性模拟适配器验证运行、取消、异常恢复及界面状态，不在此步启用写文件、Shell 或持久授权。第一轮验收以引用不会漂移、后台观察不移动前台播放头、流式取消不丢消息为准。

切片通过后，按顺序增加 Ask 与单项 Approval、沙盒内的草稿读写和预览构建、候选对照与作者采用。写入谱包、任意 Shell、联网扩展、持续自主目标、跨工程记忆及多 Agent 调度各自单独设计和验收。已有 19 个工具清单仍是产品目标，不要求一次接完。

接真实模型前仍要确定供应商／模型、密钥保管、数据是否发往远端、默认权限档位与授权记忆范围。这些决定不妨碍先建无凭据的会话、事件协议和 UI 垂直切片；模型试用或在本机保存密钥前再确认。

| 已选方向 | 具体边界 |
| --- | --- |
| Electron 桌面应用 | 外壳使用 React 与 TypeScript。[预览舞台](<storyboard-ide-library.md#web-preview>)共用游戏绘制，Canvas 保留给对象检查和后备草图。Web 与 Agent 探针留在临时目录。DynaMaker UV 迁移和浏览器制谱器单独评估 |
| 按能力组合 Agent 框架 | [候选与许可](<storyboard-ide-library.md#harness>)逐项核对版本和再分发条件。优先复用可独立更新的组件。[调度提案](<storyboard-ide-harness.md>)尚未引入正式依赖 |
| [19 个常驻工具](<storyboard-ide-tools.md>) | 7 个通用、4 个协作、4 个观察、4 个创作交付。长结果沿用原入口分段读取。常用操作直接提供工具，Demucs 等大型分析能力按需安装 |
| [提示词与 Skills](<storyboard-ide-prompt.md>) | 默认模型有创作能力。系统提示词只放短而关键的通用约定。优先补工具，专门知识按需加载。初始上下文目标约 5–7k token，库规模增大时也要复测 |
| Godot 实机渲染 | 随包交付自包含 `.gdshader` 源码，由设备端编译和预热。[Shader 平台依据](<storyboard-ide-shader.md>)与[3D 烘焙分工](<storyboard-ide-3d.md#bake>)分开维护 |

## 暂缓与未决

- **P1 留待后续。** 多动作、形态键、多机位、环境光、扩展 Shader 参数、3D 粒子与流式资源优化。更深的音乐和谱面驱动稍后评估，暂缓新增玩法、判定线和 HUD 联动、骨骼编辑、实时 IK 与物理模拟。
- **接近公开发布再评估定制 Chromium。** 开发期使用官方 Electron。届时分平台比较下载、安装与更新量，复验 WebGL 2、WASM、音视频、输入法、无障碍、GPU 回退及跟进上游更新的成本。[包体探针](<verification.md#electron-size-probe>)
- 2026-12-16 确认[本轮工具和后续清单](<storyboard-ide-plugin-research.md>)。署名笔记随作者工程保存，支持多人异步交接。待工程稳定后评估内置功能开关和用户自行添加功能，第三方插件接口与可编程宿主 API 留待评估。产品命名、Plan／Auto 切换、断点续行、候选保留和 Git 提交时机待定。

## 上下文工程参考

2026-12-14 源码调研。更多对照见[提示词与技能研究](<storyboard-ide-prompt-research.md>)。

| 项目 | 查到的做法 | 可供 Storyboard 讨论的启发 |
| --- | --- | --- |
| [Aider RepoMap](https://aider.chat/docs/repomap.html) | 用仓库符号关系图作为精简代码库概览，按预算挑选相关定义。源码 [aider/repomap.py](https://github.com/Aider-AI/aider/blob/main/aider/repomap.py)。 | 专业工程上下文可先给文件／类型地图，再由模型读具体源码。长生成工程不必每轮全部塞入上下文。 |
| [Continue Context Providers](https://github.com/continuedev/continue/tree/main/core/context/providers) | 文件、打开文件、代码库检索等提供器将不同来源统一为可发现、可检索的上下文项；代码库提供器按 query 做检索。例子：[CodebaseContextProvider.ts](https://github.com/continuedev/continue/blob/main/core/context/providers/CodebaseContextProvider.ts)、[FileContextProvider.ts](https://github.com/continuedev/continue/blob/main/core/context/providers/FileContextProvider.ts)。 | 宿主状态、谱面区间、当前帧、选中对象、素材和分析结果适合成为不同的按需上下文工具；每项应带来源与身份。 |
| [Continue Markdown Skills](https://github.com/continuedev/continue/blob/main/core/config/markdown/loadMarkdownSkills.ts) | 从全局和工作区技能目录发现 SKILL.md，验证 name 与 description，再读取技能正文及目录附属文件。 | 适合参考“短说明供发现、详细指引按需读、辅助程序和资料放在技能目录”的分层。技能数量变多时需要搜索与冲突显示。 |
| [OpenAI Codex 项目指引](https://github.com/openai/codex/blob/main/docs/agents_md.md) 与[配置说明](https://github.com/openai/codex/blob/main/docs/config.md) | 项目指引描述工作区约定；配置另行管理运行行为与权限。 | Storyboard 的项目创作约定、Skill 工作流和宿主权限应分层表达。自然语言要求不能替代宿主对工具的授权决定。 |
