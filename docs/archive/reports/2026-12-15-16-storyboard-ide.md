# Storyboard IDE 开发版验证 · 2026-12-15 至 16

> 从验证页归档。执行结果、包身份和用户反馈只适用于文中标明的版本。路径按仓库根目录理解，本机产物不随克隆提供。现行状态与复验入口见[验证记录](<../../verification.md>)。

<a id="storyboard-ide-desktop"></a>

## 2026-12-16 Storyboard IDE · 舞台工具、Shader、3D 和视频

- **执行**　Windows 源码工作树，Godot 4.7.1 Mono、Vulkan、Electron 隔离配置，未启动游戏。项目目录内 `npm.cmd test` 通过 28 项 Node 测试及离屏交互，覆盖视频片段的起止边界、源偏移、材质与 3D 关键帧、A/B 和失败保留。工作区根目录 `python -B tools/verify.py --no-restore` 通过。日志在 `.tmp/studio-tools.log` 和 `.tmp/ide-stage-tools-verify.log`。
- **原生验证**　指定本机 `E:\msys2\ucrt64\bin\ffmpeg.exe` 后 `npm.cmd run test:stage` 通过独立舞台与内嵌交互。独立舞台在 1.750 秒选择第 42 帧，前进至第 48 帧再退回，第 42 帧的合成像素完全相同。逐层移除光环、晶体、视频均改变输出。清空解码器配置后单独运行 `node tests/stage.mjs`，视频提示缺少配置，其他图层通过。内嵌检查了窗口交接、缩放、辅助线、性能栏边界、PNG 与原生窗口恢复、原生检查、换稿和换差分。日志在 `.tmp/ide-native-tools.log` 与 `.tmp/ide-no-ffmpeg.log`。
- **本机产物**　`builds/Storyboard-IDE-20261216/` 内有 `showcase/`、`Launch-Showcase.cmd`、`Storyboard-IDE.mp4` 和 `stage-export.png`。视频 SHA-256 为 `AFBD1A0F8508C968D717AADA14946B83B5BC4DB55948CF5245AF39D3E110F595`，PNG 为 `C75D17A73FC4F1CFA99D85B8F5705B479405ACB6E7DD851492BB74545C76F4E2`。FFprobe 核对 H.264、1600×900、25 fps、81.44 秒和 AAC，抽查八个时刻。纯演出 PNG 为 1920×1080。
- **录制方式与边界**　[录制脚本](<../../../storyboard-ide/src/recordDemo.ts>)在屏幕外自动操作真实 Electron 工作区，采集 1794 张页面图像。录制时用检查模式的 Godot 回传帧合成页面，按采集时间编码，分七节附中文操作提示。配乐使用示例录音连续播放。验证素材包括 Canvas 和 Spatial Shader、旋转立方体和 H.264 视频，未覆盖全部 GLB、滤镜、HEVC、AV1 和 GPU 组合。录屏后微调了 HUD 参考标签、截图暂停、提示与退出清理。未发布，用户验收待定。

## 2026-12-16 Storyboard IDE · 分栏拖动与原生窗口交接

- Windows 源码隔离副本 `.tmp/ide-resize/`，沿用本机依赖，保留用户已打开的 IDE。Godot 4.7.1 Mono、RTX 4060 Laptop GPU、Vulkan，屏幕外静音 Electron 测试。未启动游戏。副本的 `npm.cmd test` 通过 27 项 Node 测试与软件离屏交互，`npm.cmd run test:stage` 通过独立和内嵌回归。日志见副本内 `regression.log` 和 `native.log`。另按 Electron 强制缩放 1 和 1.5 复测内嵌通过，见 `scale-1.log`、`scale-1.5.log`。
- [原生窗口测试](<../../../storyboard-ide/src/nativeSmoke.ts>)按下后连续移动分隔条，每组取样 16 次。打开 Generator.cs、代码树和属性面板后往左拖，暂停画面有 16 个宽度。在播放时往右拖并撤销，最终一轮取得 16 个宽度与 16 个媒体时间。检查窗口移出父窗口可见范围、拖动中保持原生尺寸、页面画面有亮像素且位于预览区内、16:9 比例、控制条高度和控件间距，结束后核对原生尺寸。
- 覆盖快速松手与取消、方向键连按、双击复位、文件树拖动失焦、时间轴释放捕获、笔记栏、属性面板及窄窗。检查了副本 `storyboard-ide/dist/` 中的 `drag-code.png`、`drag-editor.png`、`drag-properties.png`、`drag-notes.png` 和 `split.png`。拖动截图包含页面显示的 Godot 临时压缩帧，未测逐帧显示延迟、真实跨屏 DPI 或用户主观手感。未重新执行全仓回归，未发布。

## 2026-12-16 Storyboard IDE · 独立 Godot 舞台与 Electron 内嵌

- Windows 本地工作树，未打包。先跑独立舞台再接入 Electron。最终 `npm.cmd run test:stage` 的独立及内嵌回归均通过，日志在本机 `.tmp/ide-native-preview.log`。使用 Godot 4.7.1 Mono、Vulkan Mobile、NVIDIA GeForce RTX 4060 Laptop GPU，测试前检查无残留 Godot，均为屏幕外静音窗口。没有启动游戏或打开用户作品。
- 独立测试使用内置 Tidal Orbit 的 lunar 差分。0.72 秒合成、演出、谱面截图分别为本机 `storyboard-ide/dist/stage-game.png`、`stage-show.png`、`stage-chart.png`。核对 Auto 命中、暂停、同秒跳转、回拖、压暗、无绑定与镜像设置。1.04 秒命中后回到 0.72 秒，旧判定消失，超过 10 级的通道差异为 0。基于示例另构造 Hold 和 Mixer，越过尾部再回到 1.12 秒，最后一次运行有 6 个通道差异超过 10 级，低于 0.5% 阈值。另见 `stage-hit.png`、`stage-pause.png`、`stage-paths.png` 和 `stage-paths-seek.png`。
- Electron 使用隔离配置和真实父子 HWND，按 Godot 回报核对挂载、可见性、物理尺寸、场景版本、音符数和媒体秒。覆盖播放、三模式、普通与专业工作区、拖动编辑器分隔条（820×461 到 905×509）、窄窗、命令面板和拾取遮挡、C# 生成、固定 A 与 B、手写稿 F5、失败保留、草图往返、切到 empty 差分和退出。Chromium 截图不含原生子窗口。
- 首次加载和快速换版曾遇到窗口等待，线程栈显示 Godot 停在输出音符池日志，Electron 等待子窗口。管道收发改由独立工作线程处理。连续 5 次启动，每次 6 轮 A/B 往返均通过，见 `.tmp/ide-stage-stress-1.log` 至 `ide-stage-stress-5.log`。将 `STORYBOARD_GODOT` 指向不存在的文件，以 `--native-smoke-test --expect-missing-stage` 验证自动回退、重试和草图播放，见 `.tmp/ide-stage-fallback.log`。
- `npm.cmd test` 的 27 项 Node 测试和 Electron 软件离屏回归通过，含预览版本、过期快照拒绝和图片筛选。笔记冲突报错是预期的拒绝保存用例。根目录 `python -B tools/verify.py --no-restore` 通过。日志在 `.tmp/ide-preview-regression.log` 和 `.tmp/ide-preview-verify.log`。
- 未做可见窗口的用户验收、跨屏 DPI、真实听感、长谱性能或游戏画面的逐像素比对。自定义 Shader、3D 和视频未接入 IDE。Auto 无打击音，不写入成绩。对象拾取、过滤与高亮仍使用同帧 2D 草图。

## 2026-12-16 Storyboard IDE · 实例检查、UVSB 创作、行差异和署名交接

- Windows 本地工作树。[独立 IDE](<../../../storyboard-ide/README.md>) 的 `npm.cmd test` 通过，两项 .NET Release 构建、TypeScript 检查、26 项 Node 测试和隔离配置下的 Electron 静音软件离屏回归。日志见本机 `.tmp/storyboard-ide-tools-test.log`，其中 `project` 报出的同条笔记冲突是主动制造并验证的拒绝保存用例。仓库根目录 `python -B tools/architecture/check.py` 和 `git diff --check` 通过。
- 内置生成器从 64 个实例筛出 pulse-10，定位到 5 秒，切换快照或修改源码时撤下旧入口。检查 C# 行差异、UVSB 预览失败后保留差异、更新 B 后回看 A、行尾增删和 CRLF。六种模板在小节分数、录音毫秒和默认区间下通过项目编译器，离屏验证取消、插入淡入淡出、Tab、撤销、重做、F5 和补全。
- 临时工程核对两位作者署名、区间笔记重开循环、编辑人、不同条目合并、删除、同条修改冲突、重新打开并另存本机副本。旧工程缺少笔记文件、损坏数据与错配录音有独立回归。截图在本机 `storyboard-ide/dist/` 下的 `instances.png`、`changes.png`、`gallery.png`、`completion.png`、`handoff.png` 和 `handoff-small.png`。
- 测试替代了原生工程选择与部分确认对话框。未测跨机器同步、断电恢复、硬件加速可见窗口或真实听感。未重跑全仓验证，未做用户验收。

## 2026-12-15 Storyboard IDE · 对象排序、文件标签和布局

- Windows 本地工作树，[独立 IDE](<../../../storyboard-ide/README.md>) 的 `npm.cmd test` 通过。两项 .NET Release 构建、TypeScript、21 项 Node 回归及 Electron 静音软件离屏交互，日志在本机 `.tmp/storyboard-ide-layout-test.log`。仓库根目录 `python -B tools/architecture/check.py` 与 `git diff --check` 通过。
- 场景树与代码树核对 64 个 pulse 的编号、嵌套分组、原始索引、拾取和定位。关闭全部标签后设置、恢复并清除背景。新建两份本机 UVSB，检查同名拦截、预览、关闭后跳回来源、错误定位、中键关闭、重载恢复、取消与确认删除，确认删除当前预览稿后返回谱包。
- 六处分隔线均以指针拖动，覆盖 Esc、失捕获、失焦、键盘调整、单项和整区复位、切换工作区、专注、最小窗口及放大与重载后的尺寸恢复。截图在本机 `storyboard-ide/dist/split.png` 和 `dist/empty.png`。
- 背景图由测试构造文件，删除确认由测试替代原生对话框。未测系统选择框、硬件加速可见窗口和跨屏 DPI，未做用户验收。本轮未重跑全仓验证。

## 2026-12-15 Storyboard IDE · 元素拾取、编辑器与界面语言

- Windows 本地工作树。[独立 IDE](<../../../storyboard-ide/README.md>) 的 `npm.cmd test` 通过，含两项 .NET Release 构建、TypeScript 检查、19 项 Node 回归和 Electron 静音软件离屏交互。见本机 `.tmp/storyboard-ide-inspect-test.log`。仓库根目录 `python -B tools/verify.py --no-restore` 通过，见 `.tmp/storyboard-ide-inspect-verify.log`，该入口不含独立 IDE 测试。
- 原窗口占用旧版 DLL，未结束窗口。新版构建改用 `storyboard-ide/dist/bridge` 和 `dist/author`。示例生成 64 个光带并反查创建行，检查重复片段的不同放置、未出场对象、源文件变更时停用跳转、A/B 切换、从列表跳到 31.5 秒、隐藏、独显、Esc 与失焦。叠放矩形及带旋转裁切的椭圆，检查悬停命中与选中行。截图见本机 `dist/inspector.png` 和 `dist/picked.png`。
- 对比补全标签、签名与编辑区的计算字体、字号、字形和行高。回车覆盖普通语句、循环体、连续方法调用与链末尾。C# 检查字段、局部函数、同名参数的引用区分与 Shift+F12 导航。核对语言资源键、占位符、无效语言回退、诊断语言、窗口内切换及重载保留偏好、草稿与笔记。
- 未验证硬件加速可见窗口、跨屏 DPI、超大场景交互性能或用户验收。粒子在树中按发射器显示，重复片段按放置归组。上游诊断和作者日志可能保留原文。

## 2026-12-15 Storyboard IDE · 专业工作区与生成器

- Windows 本地工作树，[独立 IDE](<../../../storyboard-ide/README.md>) 运行 `npm.cmd test` 通过。两个 .NET 10 Release 工程零警告、零错误，TypeScript、14 项 Node 回归与 Electron 离屏交互通过。仓库根目录 `python -B tools/architecture/check.py`、`python -B tools/verify.py --no-restore` 和 `git diff --check` 通过。全仓日志在本机 `.tmp/storyboard-ide-author-verify.log`，Electron 测试单独运行。
- 工程测试覆盖谱包内拒建、精确差分、重开、并发保存冲突。Roslyn 覆盖入口示例、错误行、符号和成员补全。UVSB 诊断覆盖语法错误与两个缺图位置。Tidal Orbit 的 lunar 差分使用打开时的输入生成 64 次光带，检查延迟发布、A/B 固定、PNG 快照与释放、编译失败和 SDK 异常源码行。
- Electron 45.7.0 隔离配置、软件绘制、静音。验证问题定位、撤销后清除标记、Ctrl+P、Ctrl+G、F12、Ctrl+Space、F8、取消再生成、只读输出和返回谱包后保留手写稿。工程路径由测试替代原生文件选择框，实际新建、Ctrl+S 保存和重开临时工程。截图见本机 `storyboard-ide/dist/author.png`。
- 自动化仅对内置示例跳过执行确认。未测可见窗口、系统选择框和确认框、30 秒超时、第三方工程、实际声画效果或用户验收。生成进程没有系统沙箱。

## 2026-12-15 Storyboard IDE · 选段与版本对照

- [独立 IDE](<../../../storyboard-ide/README.md>) 执行 `npm.cmd test`，.NET 构建零错误、TypeScript 检查、9 项回归及 Electron 离屏交互通过。根目录结构检查和 `git diff --check` 通过。此轮未复跑全仓验证。
- 在 120 → 160 BPM、录音偏移 125 ms 的夹具检查 `2+1/4` 对应 4.5 秒。覆盖跨变速移动选区、逆向框选、留拍、缩放边界、短演出后录音继续、静音尾奏、固定 A 后重编译 B、失败和解除固定时的取样。原始输入文件内容复核不变。
- Electron 静音、软件绘制。鼠标拖选后切工作区，验证循环回跳、模拟失焦保留选区、区间笔记恢复和编辑、切换 A/B、诊断定位、切文件后撤销重做和搜索入口。见本机 `storyboard-ide/dist/comparison.png`。未验实际听感、硬件加速窗口或跨显示器交互。
- 用户认可首个工作区的视觉方向。本轮新增操作尚未获用户验收。

## 2026-12-15 Storyboard IDE · Windows 首个工作区

- 本地工作树，Node 24.13.0、.NET 10 SDK、Electron 45.7.0。npm 下载运行时缓慢，本机使用此前校验的同版官方 Windows x64 运行时副本。未验证全新机器安装。仓库根目录 `python -B tools/verify.py --no-restore` 通过，见 `.tmp/storyboard-ide-verify.log`。此命令不执行 Electron 回归。
- [独立 IDE](<../../../storyboard-ide/README.md>) 目录执行 `npm.cmd test` 通过，包含 .NET 构建、TypeScript 检查和四项只读回归。核对精确差分、倒跳、草稿失败保留、恢复绑定、未绑定仍验谱、坏索引和坏图片，比较输入树文件内容。
- 隔离本机配置，Electron 离屏软件绘制、静音。Tidal Orbit 样例播放时切换工作区，创建草稿并注入 UVSB 错误，检查保留画面的采样像素、诊断、时间笔记、切差分隔离和重开后草稿不自动应用。截图在 `storyboard-ide/dist/{normal,pro,narrow}.png`。硬件加速离屏截图缩放后出现过空白画布，画布读回有数据。软件绘制复核通过。未验可见窗口的 DPI、实际听感、原生舞台一致性、安装包和用户视觉验收。
