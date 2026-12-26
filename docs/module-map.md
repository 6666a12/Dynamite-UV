# 模块地图与拆分边界

本文回答两件事：源码在哪个模块，新增职责应由谁拥有。当前实现以项目引用、运行入口和源码为准；功能规则查[玩法规格](<gameplay-spec.md>)、[谱面合同](<chart-format-v2.md>)及对应专题，执行和验收证据查[验证记录](<verification.md>)。

## 工作区与工程关系

| 路径 | 职责 |
| --- | --- |
| `client/` | Godot 游戏场景、UI、输入、音频和运行适配 |
| `editor/` | Windows Avalonia Shell 与独立 Godot 原生舞台；不引用 client |
| `storyboard-ide/` | 独立 Electron 工作区、React 界面、作者工程管理、本地 .NET 预览服务、Roslyn 分析与单次生成进程。运行见[开发说明](<../storyboard-ide/README.md>) |
| `shared/` | 不依赖 Godot 的谱面格式、精确时间、判定、计分、成绩身份和安全包读写 |
| `presentation/` | 游戏和编辑器舞台共用的 Godot 展示组件及音频适配；不读取两端应用会话或设置 |
| `tools/chart-editor-core/` | 编辑器文档、命令、时间/画布模型和作者工作流核心 |
| `server/` | 独立 ASP.NET Core / PostgreSQL 后端 |
| `site/` | 可独立部署的静态网站 |
| `tools/*-tests/` | 核心、编辑器和服务端回归；细分入口见[工具索引](<../tools/README.md>) |

直接项目依赖：

```text
client                → presentation + shared
editor（Godot 舞台）  → presentation + chart-editor-core + shared
editor/shell           → chart-editor-core + shared
storyboard-ide/bridge  → shared
storyboard-ide/stage   → presentation + chart-editor-core + shared，链接 editor 的 EditorAutoPreview 和 EditorPathBodyHit
storyboard-ide/author  → shared + storyboard-sdk + .NET SDK Roslyn
storyboard-ide/bridge 与 author 共同链接 storyboard-ide/src/locales/Messages.cs，嵌入界面语言资源
presentation、chart-editor-core、server → shared
core-tests、chart-tool → shared
chart-editor-tests     → chart-editor-core + shared
server-tests           → server
```

游戏通过 HTTP 调用服务端，不引用服务端程序集。Shell 通过 HWND 嵌入 Godot 舞台；JSON-lines IPC 将谱面快照与播放命令发给舞台，把舞台编辑意图和预览状态回传给 Shell。两端没有程序集引用。测试另有受控源码链接，具体项目边界由[结构策略](<../tools/architecture/README.md>)维护。

Storyboard IDE 通过标准输入和输出驱动独立 [Godot 子窗口](<../storyboard-ide/stage/>)。Electron 负责录音时钟、遮挡和窗口生命周期。舞台使用当前差分快照，无需引用 client 或打开原谱包。

旧 Godot 编辑器外壳、旧画布模型和旧 Penpot Editor 页面已退役，不作为当前模块或新功能落点。外层 `server/` C++ 起步骨架、引擎、录像、截图、`design/`、`.tmp/` 与 `builds/` 是研究或本地产物，不属于产品发布内容。

## 模块职责

| 能力 | 权威所有者 | 调用方保留 |
| --- | --- | --- |
| 谱面格式、精确时间、判定与成绩身份 | `shared/` | Godot 负责输入和运行适配，UI 不复制合同 |
| 游戏场景和每帧协调 | `client/` | 保留游戏会话、设置、导航及固定帧顺序 |
| 共用音符、HUD、特效和舞台展示 | `presentation/` | 只接收数据与样式，不读取应用全局状态 |
| 编辑器文档、dirty、撤销历史与写命令 | `tools/chart-editor-core/` + `shared/` writer | Shell 装配界面、路径和异步操作；舞台发出意图，不写文档 |
| 编辑器文件、Dock、快捷键和本地化 | `editor/shell/` | 不持有谱面规则或舞台投影算法 |
| 编辑器投影、拾取、手势与预览 | `editor/scripts/stage/` + `tools/chart-editor-core/Canvas/` | 预览、命中和提交使用同一解析意图；Shell 负责验证与一次性提交 |
| 联网账号、曲库与成绩上传 | `client/scripts/network/`、游戏会话及独立 `server/` | 客户端固定来源和单局身份；服务端管理协议与持久化 |
| Storyboard 合同、预检与播放 | `shared/Storyboard/`、客户端会话、`presentation/` | 作者 SDK/工具产出数据，不作为游戏插件或任意代码加载入口 |

模块边界以状态拥有者、输入输出、生命周期、依赖方向和行为回归定义。新增对象或 partial 文件本身不代表完成拆分；调用方仍拥有什么、哪些行为需要保持，应在实现说明和回归中写清。

## 常用源码入口

- `client/scripts/game/GameplayMain.cs` 协调游戏启动和帧处理；玩法状态分布在 `client/scripts/game/gameplay/`、`charts/`、`session/` 与 `settings/`。UI 按首页、选曲、结算、设置、校准、调色、账号、商店和转场分组于 `client/scripts/ui/`。
- `presentation/game/` 与 `presentation/game/hud/` 存放共用的展示对象；`presentation/audio/` 存放 Godot 原始音频适配。规则和成绩状态仍由 shared/client 持有。
- [Shell](<../editor/shell/>) 拥有工作区视图、文档绑定、时间轴选区和 Enter 草稿。`StageViewSession` 处理视图请求与回执；`TimelineView` 管拍尺和指针意图，`TimelineEditing` 将其验证为同一套文档命令；`ShellChartEditor` 承接舞台和面板请求。
- [原生舞台](<../editor/scripts/stage/>) 中，`EditorAuthoredProjection`／`EditorAuthoredCanvas` 负责四种线性编辑投影与手势；全特效由 `EditorStagePreview` 接入实际游戏投影、Auto 与 HUD。`EditorPreviewController` 保有唯一的预览时钟，渲染视图不拥有历史或谱面。
- `tools/chart-editor-core/Documents/` 拥有作者文档和命令历史；`Commands/` 按 Pack、Chart、Note、Path、Timing 分类；`Canvas/` 拥有坐标投影、精确时间反查和放置草稿。
- `server/Hosting/` 组装 API；`Accounts/`、`Catalog/`、`Records/` 按业务分区；`Persistence/` 管理 PostgreSQL。详细接口和操作见[服务端说明](<../server/README.md>)与[API](<../server/API.md>)。
- `shared/Storyboard/` 拥有脚本合同、绑定、预检和时间表；客户端处理每局加载和资源生命周期；展示层绘制。Storyboard SDK 与示例入口见[文档索引](<README.md#制谱器与-storyboard>)。

## 网络服务边界

- **服务端：** HTTP、配置和路由由 `server/Hosting/` 装配；账号、曲库、成绩分别由 `Accounts/`、`Catalog/`、`Records/` 拥有；`Persistence/` 负责 PostgreSQL 事务与迁移。谱包严格检查复用 shared，不依赖 Godot。
- **游戏端：** `client/scripts/network/` 负责传输、首次安装及上传；`OnlineSession` 持有进程会话。进局固定账号、模式、内容和来源身份；符合条件的结算只尝试一次上传。本机 BEST 不依赖服务器。
- **验证：** `tools/server-tests/` 默认覆盖客户端协议与回环 HTTP；真实 PostgreSQL 是单独专项。无论本机测试还是回环服务都不代表生产部署验收，详见[验证记录](<verification.md>)。

## 新功能放置原则

- 判定、输入状态、成绩身份、谱面合同和精确数学进入 shared，并用已有行为用例固化边界；页面和绘制对象不拥有这些规则。
- 游戏专属会话、导航和 Godot 生命周期留在 client；两端共用的 Godot 展示放进 presentation，并通过参数传递样式与状态。
- 编辑器修改经 ChartEditor.Core 命令进入文档；新手势由舞台生成解析后的编辑意图，Shell 验证后提交。时间字段用精确 `BarTime`，不经显示秒值来回转换。
- 网络协议、身份和数据存取分别落在客户端网络适配与独立服务端；不因接入联网而让玩法核心依赖服务进程。
- 新测试按主题组织并接入现有测试入口；保持调用顺序，不以移动文件掩盖漏跑。
- 改项目引用、源码链接或物理目录时同步结构策略、场景/测试引用及活跃文档；不可变归档快照不改写。

## 验证与维护

```powershell
# 完整非图形验证；首次运行可省略 --no-restore
python -B tools/verify.py --no-restore

# 仅查看项目依赖和规模
python -B tools/architecture/check.py --report
```

结构门禁检查项目引用、源码链接、包依赖和显式边界；报告中的行数仅供定位，不设硬上限，也不代表模块化评分。最近执行和设备覆盖见[验证状态](<verification.md>)；历史拆分报告收在[归档索引](<archive/README.md>)，不用于判断当前验收。
