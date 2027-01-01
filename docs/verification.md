# 验证状态与操作

[当前交接](<handoff.md>) · [本体 UI](<#client-ui-integration>) · [待测设备](<#android-真机集中回归待安排>) · [制谱器测试包](<#当前-windows-编辑器测试包基线>) · [复验命令](<#非图形复验命令>) · [运行和采集](<#运行截图和录屏>) · [历史证据](<#历史证据索引>)

## 最近验证记录

### 2027-01-02 Windows CI 文字对照工具链

托管日志显示，`storyboard-authoring` 的最后一步使用独立安装的 `clang++`，MSVC 14.52.37025 标准库要求 Clang 22 或更新版本，编译 `worker.cpp` 时报 `STL1000`。前一次本机检查使用 MSYS2 Clang 22.1.7，未覆盖该组合。[工作流](<../.github/workflows/product-verification.yml>)现通过 `vswhere` 选择带 x64 C++ 工具的 Visual Studio，加载其开发环境并用配套的 `cl.exe` 执行[文字专项](<../tools/storyboard-sdk-cpp/README.md#双语言回归>)。

在 `93d3196` 加本次修改的 Windows 工作树中，直接执行工作流的 PowerShell 步骤通过。另在 CRLF 签出和 8.3 短路径临时目录下连续执行作者样例与文字专项，32 项文字测试、三组样例检查、C++ 与 C# 排版及 PNG 字节对照、原生文字示例均通过。使用 Python 3.12.10、.NET SDK 10.0.302 和 MSVC 14.51.36231。尚未在 GitHub 托管环境复验。

### 2027-01-02 Windows CI 失败复现与修复

在 Windows 从 `f36b077` 重新签出，启用 `core.autocrlf=true`，使用 Python 3.12.10 和 .NET SDK 10.0.302。修复前复现了 [Product verification](<../.github/workflows/product-verification.yml>) 日志中的四处失败。

- **作者工具**　把 `TEMP` 和 `TMP` 设为同一目录的 8.3 短路径，两个直接调用 `parse_request` 的测试将已解析为长路径的字体误判为工程外文件。测试改用烘焙入口的 `abs_path` 解析工程根目录后，`python -B tools/storyboard-sdk-demo/check_authoring.py` 通过，含 32 项文字测试和三组样例检查。`python -B tools/storyboard-sdk-cpp/tests/check_text_parity.py --compiler clang++` 通过。
- **核心测试**　CRLF 签出使 HUD 预期字节带入回车，也使 v3 样例的字符串替换失效。只将 HUD 预期文本统一为 LF，实际输出仍逐字节核对。v3 测试按 JSON 字段设置 `-0.001`。CRLF 与 LF 下的 Debug CoreTests 均通过，LF 工作树使用长路径复跑 32 项文字测试也通过。
- **总验证**　CRLF 签出和短路径临时目录下，`python -B tools/verify.py` 输出 `VERIFICATION PASS`。Shell 构建有 5 条 `AVLN3001` 警告。新签出缺少可选的 DynaMaker 参考快照，跳过的 1 项发布测试已在原工作树单独补跑通过。以上均为本机结果，未重跑 GitHub Actions。

### 2027-01-02 文档核对

在 Windows 工作树（`332b639` 加本地改动）核对下列记录。未重发产品、启动生产服务或新增用户验收。

- **本地总验证**　`python -X utf8 -B tools/verify.py --no-restore` 通过。临时盘不生成 8.3 短文件名，SDK 别名用例跳过。改用支持短名的用户临时目录补跑 `dotnet run --project tools/core-tests/CoreTests.csproj -c Debug --no-build -- --storyboard-only`，全部通过，无跳过。
- **文档与网站**　18 份材料归档。现行 Markdown 和新增归档的仓库内链接、章节锚点检查通过。旧档中的失效链接见[源码路径对照](<archive/README.md#旧源码路径对照>)。19 段 PowerShell 示例只做语法检查。网站静态检查、8 项网站测试与脚本语法检查通过。本地 Edge 检查中英文六页的手机竖屏、横屏、桌面和禁用脚本模式，24 组均无整页横向溢出、字体或脚本错误。另测游戏入门搜索、章节跳转、语言切换和问答展开。未做真机测试或部署。
- **制谱器原生舞台**　Debug 构建 0 错误、0 警告。Godot 4.7.1 Mono 在独立临时用户目录中连续三次执行 `--verify-auto`，均打印通过并以 0 退出。`--verify-stage-views`、`--verify-gestures`、`--verify-context`、`--verify-bar-guides`、`--verify-hud`、`--verify-v3-authoring` 各执行一次，均退出 0。九次日志均未见错误、警告或泄漏提示。历史退出码 132 在本轮未复现，原因未定。此次未测真实 HWND 输入或 GPU 画面。
- **制谱器提示差异**　[编辑投影](<../editor/scripts/stage/EditorAuthoredProjection.cs>)在小节高度 100% 时显示 1.6 小节，手册和测试与之相符。中英文 `Stage.BarHeightHint` 仍写 4 小节，本轮未改应用资源。
- **包身份**　重新读取下述 Windows 基线 ZIP 和历史 Internal APK，大小与 SHA-256 均和原记录一致。未重新安装、签名或验包。
- **托管记录**　查询 GitHub 的 `main` 记录，最近可见的两条工作流均对应 `681c50e`（2026-12-13）。[Pages 构建与部署](<https://github.com/6666a12/Dynamite-UV/actions/runs/49090596779>)成功。中英文首页、游戏入门和制谱手册共六页均返回 HTTP 200，统一换行后与该提交的 HTML 一致，尚未包含本地修订的入门文案。[Windows 产品验证](<https://github.com/6666a12/Dynamite-UV/actions/runs/49090596852>)的 `verify` 与 `storyboard-authoring` 分别在非图形总验证和作者包生成检查失败，公开注释只标明退出码 1。未据此推定根因，未重跑远端任务。

<a id="client-ui-integration"></a>

### 2027-01-02 本体 UI 迁入正式工程

[完整执行记录与产物哈希](<archive/reports/2027-01-02-client-ui-integration.md>) · [菜单复验入口](<../tools/client-menu-qa/README.md>) · [采样规则](<game-ui.md#sampling>)

| 对象与条件 | 实际结果 |
| --- | --- |
| Windows 正式工程 | `python -B tools/verify.py --no-restore`、本机 `RunGame.cmd --prepare-only`、普通 Debug 的 8 组菜单套件、HUD 与 v3 原生对象检查通过。商店使用本机回环服务。 |
| 专项 Debug | 额外 38 项通过。覆盖触摸取消与失焦、文本框、模拟安全区、曲库恢复、ZIP、校准、暂停、成绩与四主题。完成后已恢复普通 Debug，正式程序集不含专项驱动。 |
| 抗锯齿 | Vulkan Mobile 在 1408、1920、844 三种宽度下，斜边平均绝对偏差从节能档约 0.25 物理像素降到高档 0.030–0.033。OpenGL 宽 1408 为 0.015。数据限 Windows 测试机。 |
| 导出 | Android ARM64 资源 PCK 与 Windows 录制组件的 66 项导入资源哈希一致。三组 1080p60 录制全程解码通过。iOS 只做条件编译。未生成签名 APK 或 iOS 应用。 |
| 环境问题 | 启用 Android 可运行预设时，Godot 偶在导入退出阶段报告编辑器设置错误。录制工具另有一次冷导入异常退出，新临时工程完整复跑通过。 |

尚无本轮用户验收。没有改动玩家数据、实测生产服务器上传或更新下方固定测试包。

### 其他模块最近证据

| 范围 | 阅读边界 |
| --- | --- |
| [Windows 制谱工作台](<archive/reports/2026-11-26-12-13-editor-verification.md>) | 2026-12-13 最后一次完整桌面流程包括五视图、编辑及播放连续性、保存重读和 Dock 恢复。使用当时源码。 |
| [Storyboard IDE](<archive/reports/2026-12-15-16-storyboard-ide.md#storyboard-ide-desktop>) | 2026-12-16 Windows Node、Electron 离屏及 Godot 独立和内嵌检查。演示不覆盖全部解码器、模型和 GPU。 |
| [Storyboard 运行与 SDK](<archive/reports/2026-11-27-12-15-storyboard-verification.md#storyboard-ensemble>) | 2026-12-15 Ensemble 双 SDK 取样、独立画布实绘和渲染校验。未测手机帧耗与显存峰值。 |
| [服务端](<../server/README.md>) | 默认回归用本机回环 HTTP。[历史数据库与网络证据](<archive/reports/2026-11-09-25-verification.md>)不证明生产权限、备份恢复或部署通过。 |

## Android 真机集中回归（待安排）

2026-12-14 决定集中进行真机回归。新界面尚未完成 Android 或 iOS 设备验收。记录设备、系统、屏幕、安全区、音频输出、构建身份及验包结果，分列自动断言与人工体验。

| 场景 | 要确认的结果 |
| --- | --- |
| 横握与系统返回 | 只用手指走完首页、选曲、设置、账号、商店、游玩和返回。检查遮挡、触区、软键盘、折叠屏或异形屏、滚动与轻点、取消、第二指和切后台。 |
| 选曲与 ZIP | 核对空库和搜索结果。配置展开时右侧可换曲，遮住的试听和难度区不可操作。收回后可切难度，旧试听不回响。系统选择器取消不改状态。根目录或单层包可导入、试听、开局和重启后重读。损坏、重复、超限不破坏现有曲库。 |
| 游玩与成绩 | HUD、Mixer 暂停恢复、倒数、多指中断、校准与音频延迟。核对 AUTO 不写成绩，图片保存、取消和拒绝授权有明确结果。 |
| 联网与设备 | 登录续转、跨设备安装、重登及上传。另测帧耗、热稳和显存，低端性能专项仍暂缓。 |

## 当前 Windows 编辑器测试包基线

用户于 2026-11-12 确认 `windows-x64-test-v1` 作为测试基线。下列包保留该日期的功能，不含随后全部源码变更。

| 项目 | 固定身份 |
| --- | --- |
| ZIP | `builds/editor-test-20261112.zip`，70,411,893 字节，Windows x64，`0.1.0-preview` |
| SHA-256 | `165f8f7728031fa0487452c9550805947439066b46a3bab041a8779dc43bcc62` |
| 使用与构建 | `DynaMakerUV.exe`，关闭后用 `Uninstall.cmd`。见[配置](<../tools/editor-release/test-profile.json>)与[构建说明](<../tools/editor-release/README.md>)。 |

### 基线中的修复与保留边界

基线含首次保存、后台快照、资源归属及卸载修复。旧包的跨保存媒体撤销限制与[现行工作台行为](<dyna-maker-uv.md#5-文件与格式边界>)有差异。后续 v2.1 和流式视频候选未替换基线。尚未完成签名、许可复核、干净构建与干净机器验收。

## 本机构建产物与留证

`builds/`、`client/builds/`、`.tmp/` 和 `tmp_shots/` 为本机目录。清理前核对清单及依赖，部分候选仍引用其他候选的源目录。详见[旧包、目录及反馈](<archive/reports/2026-10-12-builds-and-acceptance.md>)。

### 最近有记录的 Internal 测试包

2026-10-14 的 `client/builds/internal/dynamite-universe-internal-testdata.apk`，`com.dynamiteuniverse.game.internaltest`，`0.1.2-internal-testdata`、code 4、ARM64，185,406,710 字节。SHA-256 为 `235dc36bc64214e1ff67978168346f900ae2453e6e5f26ed661b77867d904e82`。仅限受控测试，**禁止公开分发**。新 UI 未在此包中验证。发布前按[发布流程](<releasing.md>)重新导出并验包。

## 用户反馈与验收边界

### 2026-11-27 Windows 用户验收

用户确认当时的游戏背景、进度条和判定线预告、首页和试听、制谱器编辑与预览、BPM 导入、封面制作、视频导出、账号与首次安装流程通过。Android 未测，未提供构建号。2026-12-10 又确认当时的[菜单外观](<archive/reports/2026-11-26-12-13-product-verification.md#2026-12-10--游戏内外观用户验收>)。这两次确认均早于现行 UI。其他确认按[原始覆盖范围](<archive/reports/2026-10-12-builds-and-acceptance.md#用户反馈与验收边界>)读取。

## 非图形复验命令

在仓库根目录运行。需要 Git、Python 3、.NET 9 和 10 SDK 及相应依赖。

```powershell
git status --short --branch
python -B tools/verify.py
```

依赖已还原时可加 `--no-restore`。分项与顺序以[脚本](<../tools/verify.py>)为准，见[工具索引](<../tools/README.md>)。核心、编辑器和服务回归使用 `dotnet run`。遇失败记录命令、退出码和条件，所有步骤成功才打印 `VERIFICATION PASS`。

默认不连接真实 PostgreSQL、打开 Godot 窗口或出包。开发语料需显式传 `dotnet run --project tools/core-tests/CoreTests.csproj -- --dev-testdata client/testdata/packs`。独立 [IDE 回归](<../storyboard-ide/README.md#回归>)、[作者工具专项](<../tools/storyboard-sdk-demo/README.md>)和[真实数据库](<../server/README.md>)分开运行。

## 运行、截图和录屏

普通修改不启动游戏目测。用户要求运行或确需验证时，先确认并结束残留 Godot 进程。保留用户正在编辑的窗口。先构建对应工程，使用 Godot 4.7.1 Mono。以下是本机 Windows 路径，其他环境将 `$godot` 设为实际控制台程序。

```powershell
Get-Process -Name 'Godot*' -ErrorAction SilentlyContinue | Select-Object Id, ProcessName, Path
$godot = (Resolve-Path '..\godot\Godot_v4.7.1-stable_mono_win64\Godot_v4.7.1-stable_mono_win64_console.exe').Path
dotnet build client/DynamiteUniverse.csproj -c Debug
# 首次运行或资源有变动时导入，检查成功后再运行
& $godot --headless --path client --import
& $godot --path client
```

直接启动使用本体玩家目录。回归优先用[隔离菜单套件](<../tools/client-menu-qa/README.md>)或独立临时用户目录。DynaMaker 从 [Avalonia Shell](<../editor/README.md#构建与启动>) 启动，`--path editor` 仅调试舞台。结束本次启动的进程后再做下一次采集。

只采集目标窗口。用 FFmpeg `gdigrab` 时核准窗口位置和尺寸，把 `-frames:v 1` 放在 `-i` 后，视频 `yuv420p` 的宽高取偶数。输出到 `tmp_shots/` 的新目录，不录入真实凭据。Editor/Internal 非录制游玩的 `DYNAMITE_UNIVERSE_START_SEC` 和 F12 跳转会使本局失去成绩及上传资格。

## 原生对象回归入口

沿用上节的进程约定及 `$godot`。无窗口检查验证节点和状态，GPU 像素、实际听感与触屏需分别验证。

```powershell
& $godot --headless --path client res://scenes/verification/gameplay_hud.tscn --quit-after 120
dotnet build editor/DynaMakerUv.Editor.csproj -c Debug
& $godot --headless --path editor -- --verify-stage-views
& $godot --headless --path editor -- --verify-auto
```

[舞台独立入口](<../editor/scripts/StandaloneEditorMain.cs>)另提供 `--verify-gestures`、`--verify-context`、`--verify-bar-guides`、`--verify-hud`、`--verify-v3-authoring`。客户端 `--verify-v3-motion-visuals` 依赖开发夹具 `client/testdata/packs/v3-polarity-lab`。

## 制谱器 UI 回归覆盖

Shell 无窗口回归覆盖菜单、Dock、差分表单、参数提交、BPM 导入和封面制作。原生检查覆盖投影、手势与对象。嵌入、拖动、跨视口、浮动还原和文件往返用 [Windows 窗口专项](<../editor/README.md#验证>)。系统选择器、IME、不同 DPI、多屏、失焦与长谱组合仍需单独验证。见[逐项历史矩阵](<archive/reports/2026-11-26-12-13-editor-verification.md#制谱器-ui-回归覆盖>)。

## 谱包保存/读取专项复验

[生命周期回归](<../tools/chart-editor-tests/Packages/PackageLifecycleTests.cs>)已进默认流程。保留自制三差分包供窗口复验时，输出用新目录。以下 PowerShell 示例应在专用终端运行，截图功能依赖本机 `.tmp/ui-research/capture_frame.py`。

```powershell
$run = [guid]::NewGuid().ToString('N')
dotnet run --project tools/chart-editor-tests/ChartEditorTests.csproj -- --persistence-output "builds/persistence-$run"
if ($LASTEXITCODE -ne 0) { throw 'Fixture creation failed' }
$env:DYNA_VERIFY_PERSISTENCE_PACK = (Resolve-Path "builds/persistence-$run/搬移后 Portable").Path
try {
    dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -- --smoke "tmp_shots/persistence-$run"
} finally {
    Remove-Item Env:DYNA_VERIFY_PERSISTENCE_PACK
}
```

### 游玩渲染试验开关

[Windows 基准脚本](<../tools/storyboard-demo/profile_windows.py>)用 `--case off` 表示默认材质与投影。`legacy-inputs`、`retained-links`、`flat-stage`、`cached-stage` 各改一个因素。核对实际 framebuffer、谱面身份、P95/P99、错过刷新和热稳状态。[开关行为与当时测量](<archive/reports/2026-11-26-12-13-product-verification.md#游玩渲染试验开关>)。

## 历史证据索引

<a id="architecture-audit-20261128"></a>
<a id="editor-authoring-repairs"></a>

- [架构审计反例](<archive/reports/2026-11-28-29-architecture-verification.md#architecture-audit-20261128>)与[作者数据修复](<archive/reports/2026-11-28-29-architecture-verification.md#editor-authoring-repairs>)分别记录问题和复验。

<a id="2026-11-28--storyboard-windows-本地-mp4"></a>
<a id="2026-11-28--storyboard-审查修复与流式驻留"></a>

- Storyboard 的 [Windows MP4](<archive/reports/2026-11-27-12-15-storyboard-verification.md#2026-11-28--storyboard-windows-本地-mp4>)与[流式驻留](<archive/reports/2026-11-27-12-15-storyboard-verification.md#2026-11-28--storyboard-审查修复与流式驻留>)保留当时的设备和预算条件。
- 其他批次见[归档索引](<archive/README.md>)。新增记录写明日期、版本、环境、命令、结果及未覆盖项。用户确认和发布授权分别记录。
