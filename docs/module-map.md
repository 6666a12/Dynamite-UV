# 模块地图与职责边界

查执行顺序看[运行时架构](<runtime-architecture.md>)，查操作和格式看[专题索引](<README.md>)，查验证命令看[工具索引](<../tools/README.md>)。

## 工作区与工程关系

| 模块 | 职责与入口 |
| --- | --- |
| [shared](<../shared/>) | 无 Godot 依赖。拥有谱面格式、精确时间、输入与判定规则、计分、成绩身份和安全包读写。 |
| [presentation](<../presentation/>) | 游戏与制谱舞台共用的 [Godot 展示](<../presentation/game/>)、[HUD](<../presentation/game/hud/>) 和[音频适配](<../presentation/audio/>)。接收快照和样式，不读取应用全局状态。 |
| [client](<../client/>) | [本体页面](<game-ui.md>)、游戏会话、场景导航、音频与输入适配、判定帧协调。 |
| [editor](<../editor/README.md>) | DynaMaker UV 的 Windows Avalonia Shell 与独立 Godot 舞台。 |
| [chart-editor-core](<../tools/chart-editor-core/>) | 作者文档、撤销历史、命令、时间和画布模型。 |
| [Storyboard IDE](<../storyboard-ide/README.md>) | Electron / React 工作区、本地预览服务、Roslyn 分析、单次生成进程与独立 Godot 预览。 |
| [server](<../server/README.md>) | ASP.NET Core / PostgreSQL 服务。客户端通过 HTTP 调用。 |
| [site](<../site/>) | 独立静态网站，维护和部署见[网站说明](<website.md>)。 |

### 直接项目引用

```text
client                         → presentation + shared
editor（Godot 舞台）            → presentation + chart-editor-core + shared
editor/shell                   → chart-editor-core + shared
presentation、chart-editor-core、server → shared
storyboard-ide/bridge          → shared
storyboard-ide/author          → shared + storyboard-sdk
storyboard-ide/stage           → presentation + chart-editor-core
storyboard-sdk                 → shared
storyboard-text                → storyboard-sdk
core-tests                     → shared + storyboard-sdk + storyboard-text
chart-editor-tests             → chart-editor-core + shared
server-tests                   → server
chart-tool、storyboard-tool、store-browse-tests → shared
```

[结构策略](<../tools/architecture/policy.json>)另行检查包依赖和显式源码链接。IDE 的 bridge 与 author 共用语言资源和 `Messages.cs`，author 从 .NET SDK 引用 Roslyn。[IDE 舞台项目](<../storyboard-ide/stage/StoryboardStage.csproj>)链接编辑器的 `EditorAutoPreview`、`EditorPathBodyHit` 和游戏的 `StoryboardFfmpeg`、`StoryboardVideoDecoder`，不引用这两个应用程序集。

## 常用源码入口

### 游戏

- [Main](<../client/scripts/Main.cs>)与 [ui](<../client/scripts/ui/>)管理菜单、曲库、设置、账号和商店。正式主题位于 [assets/ui](<../client/assets/ui/>) 与 [shaders/ui](<../client/shaders/ui/>)。
- [game](<../client/scripts/game/>)按 `charts`、`session`、`settings`、`gameplay` 等职责组织。[GameplayMain](<../client/scripts/game/GameplayMain.cs>)协调启动和[演奏帧](<runtime-architecture.md#演奏帧顺序>)。游玩布局修改先查[标定](<pixel-calibration.md>)。
- [Storyboard 合同](<../shared/Storyboard/>)拥有脚本、绑定、预检和时间表。本局管理资源，展示层绘制。[作者工具](<README.md#制谱器与-storyboard>)产出数据，游戏不执行生成器。

### 制谱器与独立 IDE

- [Shell](<../editor/shell/>)拥有文件交互、Dock、本地化、快捷键、时间轴选区和草稿。通过 HWND 嵌入 Godot，JSON-lines IPC 传递快照、请求和回执。`ShellChartEditor` 把编辑意图转成[可撤销命令](<../tools/chart-editor-core/Commands/>)。
- [文档核心](<../tools/chart-editor-core/Documents/>)管理会话、修改状态和历史。写包调用 shared，确认保存成功才清除修改状态。[Canvas](<../tools/chart-editor-core/Canvas/>)负责投影、时间反查和放置草稿。
- [原生舞台](<../editor/scripts/stage/>)通过 `EditorAuthoredProjection` 和 `EditorAuthoredCanvas` 处理四种线性投影，`EditorStagePreview` 接入全特效、Auto 与 HUD。`EditorPreviewController` 持有预览时钟。预览、命中和提交遵守[同一编辑意图](<../AGENTS.md#editor-interaction-contract>)。
- [独立 IDE 舞台](<../storyboard-ide/stage/>)通过标准输入输出接收当前差分快照。Electron 管理录音时钟、窗口生命周期与遮挡。实现边界见[IDE 路线](<storyboard-ide-roadmap.md>)。

## 网络服务边界

- [客户端网络层](<../client/scripts/network/>)负责传输、安装与上传，`OnlineSession` 管理进程内账号。符合条件的单局自动尝试上传一次，允许重试时只能在当前结果页复用原身份和请求。[本机 BEST 与上传](<network-services-phase1.md#本机最佳成绩与结算上传>)互相独立。
- [服务端](<../server/>)由 `Hosting` 装配 HTTP、配置和路由，`Accounts`、`Catalog`、`Records` 分别处理账号、曲库与成绩，`Persistence` 管 PostgreSQL 事务与迁移。协议见 [API](<../server/API.md>)。
- [服务端测试](<../tools/server-tests/>)默认覆盖客户端协议和回环 HTTP。真实 PostgreSQL、生产部署与设备联网分别验收。

## 结构维护

改目录或引用时，同步 `.uid`、场景、测试、[结构策略](<../tools/architecture/README.md>)与现行文档。拆分按状态归属、输入输出、生命周期、依赖方向和行为回归判断。`partial` 文件共享宿主状态。运行 `python -B tools/architecture/check.py --report` 查静态边界与规模，行数只供定位。完整检查见[非图形验证](<verification.md#非图形复验命令>)。
