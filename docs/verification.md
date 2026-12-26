# 验证状态与操作

> 维护原则：**执行日期、对象、条件、结果、未覆盖范围**一起写。静态核对、自动检查、导出验包、用户验收是四种证据，不能合并为“全通过”。
> 当前功能与待办以 [交接](<handoff.md>) 为准；这里统一维护最近验证记录、测试包身份与操作命令，避免各 README 重复漂移。

<a id="storyboard-ide-desktop"></a>

## 2026-12-16 Storyboard IDE · 舞台工具、Shader、3D 和视频

- **执行**　Windows 源码工作树，Godot 4.7.1 Mono、Vulkan、Electron 隔离配置，未启动游戏。项目目录内 `npm.cmd test` 通过 28 项 Node 测试及离屏交互，覆盖视频片段的起止边界、源偏移、材质与 3D 关键帧、A/B 和失败保留。工作区根目录 `python -B tools/verify.py --no-restore` 通过。日志在 `.tmp/studio-tools.log` 和 `.tmp/ide-stage-tools-verify.log`。
- **原生验证**　指定本机 `E:\msys2\ucrt64\bin\ffmpeg.exe` 后 `npm.cmd run test:stage` 通过独立舞台与内嵌交互。独立舞台在 1.750 秒选择第 42 帧，前进至第 48 帧再退回，第 42 帧的合成像素完全相同。逐层移除光环、晶体、视频均改变输出。清空解码器配置后单独运行 `node tests/stage.mjs`，视频提示缺少配置，其他图层通过。内嵌检查了窗口交接、缩放、辅助线、性能栏边界、PNG 与原生窗口恢复、原生检查、换稿和换差分。日志在 `.tmp/ide-native-tools.log` 与 `.tmp/ide-no-ffmpeg.log`。
- **本机产物**　`builds/Storyboard-IDE-20261216/` 内有 `showcase/`、`Launch-Showcase.cmd`、`Storyboard-IDE.mp4` 和 `stage-export.png`。视频 SHA-256 为 `AFBD1A0F8508C968D717AADA14946B83B5BC4DB55948CF5245AF39D3E110F595`，PNG 为 `C75D17A73FC4F1CFA99D85B8F5705B479405ACB6E7DD851492BB74545C76F4E2`。FFprobe 核对 H.264、1600×900、25 fps、81.44 秒和 AAC，抽查八个时刻。纯演出 PNG 为 1920×1080。
- **录制方式与边界**　[录制脚本](<../storyboard-ide/src/recordDemo.ts>)在屏幕外自动操作真实 Electron 工作区，采集 1794 张页面图像。录制时用检查模式的 Godot 回传帧合成页面，按采集时间编码，分七节附中文操作提示。配乐使用示例录音连续播放。验证素材包括 Canvas 和 Spatial Shader、旋转立方体和 H.264 视频，未覆盖全部 GLB、滤镜、HEVC、AV1 和 GPU 组合。录屏后微调了 HUD 参考标签、截图暂停、提示与退出清理。未发布，用户验收待定。

## 2026-12-16 Storyboard IDE · 分栏拖动与原生窗口交接

- Windows 源码隔离副本 `.tmp/ide-resize/`，沿用本机依赖，保留用户已打开的 IDE。Godot 4.7.1 Mono、RTX 4060 Laptop GPU、Vulkan，屏幕外静音 Electron 测试。未启动游戏。副本的 `npm.cmd test` 通过 27 项 Node 测试与软件离屏交互，`npm.cmd run test:stage` 通过独立和内嵌回归。日志见副本内 `regression.log` 和 `native.log`。另按 Electron 强制缩放 1 和 1.5 复测内嵌通过，见 `scale-1.log`、`scale-1.5.log`。
- [原生窗口测试](<../storyboard-ide/src/nativeSmoke.ts>)按下后连续移动分隔条，每组取样 16 次。打开 Generator.cs、代码树和属性面板后往左拖，暂停画面有 16 个宽度。在播放时往右拖并撤销，最终一轮取得 16 个宽度与 16 个媒体时间。检查窗口移出父窗口可见范围、拖动中保持原生尺寸、页面画面有亮像素且位于预览区内、16:9 比例、控制条高度和控件间距，结束后核对原生尺寸。
- 覆盖快速松手与取消、方向键连按、双击复位、文件树拖动失焦、时间轴释放捕获、笔记栏、属性面板及窄窗。检查了副本 `storyboard-ide/dist/` 中的 `drag-code.png`、`drag-editor.png`、`drag-properties.png`、`drag-notes.png` 和 `split.png`。拖动截图包含页面显示的 Godot 临时压缩帧，未测逐帧显示延迟、真实跨屏 DPI 或用户主观手感。未重新执行全仓回归，未发布。

## 2026-12-16 Storyboard IDE · 独立 Godot 舞台与 Electron 内嵌

- Windows 本地工作树，未打包。先跑独立舞台再接入 Electron。最终 `npm.cmd run test:stage` 的独立及内嵌回归均通过，日志在本机 `.tmp/ide-native-preview.log`。使用 Godot 4.7.1 Mono、Vulkan Mobile、NVIDIA GeForce RTX 4060 Laptop GPU，测试前检查无残留 Godot，均为屏幕外静音窗口。没有启动游戏或打开用户作品。
- 独立测试使用内置 Tidal Orbit 的 lunar 差分。0.72 秒合成、演出、谱面截图分别为本机 `storyboard-ide/dist/stage-game.png`、`stage-show.png`、`stage-chart.png`。核对 Auto 命中、暂停、同秒跳转、回拖、压暗、无绑定与镜像设置。1.04 秒命中后回到 0.72 秒，旧判定消失，超过 10 级的通道差异为 0。基于示例另构造 Hold 和 Mixer，越过尾部再回到 1.12 秒，最后一次运行有 6 个通道差异超过 10 级，低于 0.5% 阈值。另见 `stage-hit.png`、`stage-pause.png`、`stage-paths.png` 和 `stage-paths-seek.png`。
- Electron 使用隔离配置和真实父子 HWND，按 Godot 回报核对挂载、可见性、物理尺寸、场景版本、音符数和媒体秒。覆盖播放、三模式、普通与专业工作区、拖动编辑器分隔条（820×461 到 905×509）、窄窗、命令面板和拾取遮挡、C# 生成、固定 A 与 B、手写稿 F5、失败保留、草图往返、切到 empty 差分和退出。Chromium 截图不含原生子窗口。
- 首次加载和快速换版曾遇到窗口等待，线程栈显示 Godot 停在输出音符池日志，Electron 等待子窗口。管道收发改由独立工作线程处理。连续 5 次启动，每次 6 轮 A/B 往返均通过，见 `.tmp/ide-stage-stress-1.log` 至 `ide-stage-stress-5.log`。将 `STORYBOARD_GODOT` 指向不存在的文件，以 `--native-smoke-test --expect-missing-stage` 验证自动回退、重试和草图播放，见 `.tmp/ide-stage-fallback.log`。
- `npm.cmd test` 的 27 项 Node 测试和 Electron 软件离屏回归通过，含预览版本、过期快照拒绝和图片筛选。笔记冲突报错是预期的拒绝保存用例。根目录 `python -B tools/verify.py --no-restore` 通过。日志在 `.tmp/ide-preview-regression.log` 和 `.tmp/ide-preview-verify.log`。
- 未做可见窗口的用户验收、跨屏 DPI、真实听感、长谱性能或游戏画面的逐像素比对。自定义 Shader、3D 和视频未接入 IDE。Auto 无打击音，不写入成绩。对象拾取、过滤与高亮仍使用同帧 2D 草图。

## 2026-12-16 Storyboard IDE · 实例检查、UVSB 创作、行差异和署名交接

- Windows 本地工作树。[独立 IDE](<../storyboard-ide/README.md>) 的 `npm.cmd test` 通过，两项 .NET Release 构建、TypeScript 检查、26 项 Node 测试和隔离配置下的 Electron 静音软件离屏回归。日志见本机 `.tmp/storyboard-ide-tools-test.log`，其中 `project` 报出的同条笔记冲突是主动制造并验证的拒绝保存用例。仓库根目录 `python -B tools/architecture/check.py` 和 `git diff --check` 通过。
- 内置生成器从 64 个实例筛出 pulse-10，定位到 5 秒，切换快照或修改源码时撤下旧入口。检查 C# 行差异、UVSB 预览失败后保留差异、更新 B 后回看 A、行尾增删和 CRLF。六种模板在小节分数、录音毫秒和默认区间下通过项目编译器，离屏验证取消、插入淡入淡出、Tab、撤销、重做、F5 和补全。
- 临时工程核对两位作者署名、区间笔记重开循环、编辑人、不同条目合并、删除、同条修改冲突、重新打开并另存本机副本。旧工程缺少笔记文件、损坏数据与错配录音有独立回归。截图在本机 `storyboard-ide/dist/` 下的 `instances.png`、`changes.png`、`gallery.png`、`completion.png`、`handoff.png` 和 `handoff-small.png`。
- 测试替代了原生工程选择与部分确认对话框。未测跨机器同步、断电恢复、硬件加速可见窗口或真实听感。未重跑全仓验证，未做用户验收。

## 2026-12-15 Storyboard IDE · 对象排序、文件标签和布局

- Windows 本地工作树，[独立 IDE](<../storyboard-ide/README.md>) 的 `npm.cmd test` 通过。两项 .NET Release 构建、TypeScript、21 项 Node 回归及 Electron 静音软件离屏交互，日志在本机 `.tmp/storyboard-ide-layout-test.log`。仓库根目录 `python -B tools/architecture/check.py` 与 `git diff --check` 通过。
- 场景树与代码树核对 64 个 pulse 的编号、嵌套分组、原始索引、拾取和定位。关闭全部标签后设置、恢复并清除背景。新建两份本机 UVSB，检查同名拦截、预览、关闭后跳回来源、错误定位、中键关闭、重载恢复、取消与确认删除，确认删除当前预览稿后返回谱包。
- 六处分隔线均以指针拖动，覆盖 Esc、失捕获、失焦、键盘调整、单项和整区复位、切换工作区、专注、最小窗口及放大与重载后的尺寸恢复。截图在本机 `storyboard-ide/dist/split.png` 和 `dist/empty.png`。
- 背景图由测试构造文件，删除确认由测试替代原生对话框。未测系统选择框、硬件加速可见窗口和跨屏 DPI，未做用户验收。本轮未重跑全仓验证。

## 2026-12-15 Storyboard IDE · 元素拾取、编辑器与界面语言

- Windows 本地工作树。[独立 IDE](<../storyboard-ide/README.md>) 的 `npm.cmd test` 通过，含两项 .NET Release 构建、TypeScript 检查、19 项 Node 回归和 Electron 静音软件离屏交互。见本机 `.tmp/storyboard-ide-inspect-test.log`。仓库根目录 `python -B tools/verify.py --no-restore` 通过，见 `.tmp/storyboard-ide-inspect-verify.log`，该入口不含独立 IDE 测试。
- 原窗口占用旧版 DLL，未结束窗口。新版构建改用 `storyboard-ide/dist/bridge` 和 `dist/author`。示例生成 64 个光带并反查创建行，检查重复片段的不同放置、未出场对象、源文件变更时停用跳转、A/B 切换、从列表跳到 31.5 秒、隐藏、独显、Esc 与失焦。叠放矩形及带旋转裁切的椭圆，检查悬停命中与选中行。截图见本机 `dist/inspector.png` 和 `dist/picked.png`。
- 对比补全标签、签名与编辑区的计算字体、字号、字形和行高。回车覆盖普通语句、循环体、连续方法调用与链末尾。C# 检查字段、局部函数、同名参数的引用区分与 Shift+F12 导航。核对语言资源键、占位符、无效语言回退、诊断语言、窗口内切换及重载保留偏好、草稿与笔记。
- 未验证硬件加速可见窗口、跨屏 DPI、超大场景交互性能或用户验收。粒子在树中按发射器显示，重复片段按放置归组。上游诊断和作者日志可能保留原文。

## 2026-12-15 Storyboard IDE · 专业工作区与生成器

- Windows 本地工作树，[独立 IDE](<../storyboard-ide/README.md>) 运行 `npm.cmd test` 通过。两个 .NET 10 Release 工程零警告、零错误，TypeScript、14 项 Node 回归与 Electron 离屏交互通过。仓库根目录 `python -B tools/architecture/check.py`、`python -B tools/verify.py --no-restore` 和 `git diff --check` 通过。全仓日志在本机 `.tmp/storyboard-ide-author-verify.log`，Electron 测试单独运行。
- 工程测试覆盖谱包内拒建、精确差分、重开、并发保存冲突。Roslyn 覆盖入口示例、错误行、符号和成员补全。UVSB 诊断覆盖语法错误与两个缺图位置。Tidal Orbit 的 lunar 差分使用打开时的输入生成 64 次光带，检查延迟发布、A/B 固定、PNG 快照与释放、编译失败和 SDK 异常源码行。
- Electron 45.7.0 隔离配置、软件绘制、静音。验证问题定位、撤销后清除标记、Ctrl+P、Ctrl+G、F12、Ctrl+Space、F8、取消再生成、只读输出和返回谱包后保留手写稿。工程路径由测试替代原生文件选择框，实际新建、Ctrl+S 保存和重开临时工程。截图见本机 `storyboard-ide/dist/author.png`。
- 自动化仅对内置示例跳过执行确认。未测可见窗口、系统选择框和确认框、30 秒超时、第三方工程、实际声画效果或用户验收。生成进程没有系统沙箱。

## 2026-12-15 Storyboard IDE · 选段与版本对照

- [独立 IDE](<../storyboard-ide/README.md>) 执行 `npm.cmd test`，.NET 构建零错误、TypeScript 检查、9 项回归及 Electron 离屏交互通过。根目录结构检查和 `git diff --check` 通过。此轮未复跑全仓验证。
- 在 120 → 160 BPM、录音偏移 125 ms 的夹具检查 `2+1/4` 对应 4.5 秒。覆盖跨变速移动选区、逆向框选、留拍、缩放边界、短演出后录音继续、静音尾奏、固定 A 后重编译 B、失败和解除固定时的取样。原始输入文件内容复核不变。
- Electron 静音、软件绘制。鼠标拖选后切工作区，验证循环回跳、模拟失焦保留选区、区间笔记恢复和编辑、切换 A/B、诊断定位、切文件后撤销重做和搜索入口。见本机 `storyboard-ide/dist/comparison.png`。未验实际听感、硬件加速窗口或跨显示器交互。
- 用户认可首个工作区的视觉方向。本轮新增操作尚未获用户验收。

## 2026-12-15 Storyboard IDE · Windows 首个工作区

- 本地工作树，Node 24.13.0、.NET 10 SDK、Electron 45.7.0。npm 下载运行时缓慢，本机使用此前校验的同版官方 Windows x64 运行时副本。未验证全新机器安装。仓库根目录 `python -B tools/verify.py --no-restore` 通过，见 `.tmp/storyboard-ide-verify.log`。此命令不执行 Electron 回归。
- [独立 IDE](<../storyboard-ide/README.md>) 目录执行 `npm.cmd test` 通过，包含 .NET 构建、TypeScript 检查和四项只读回归。核对精确差分、倒跳、草稿失败保留、恢复绑定、未绑定仍验谱、坏索引和坏图片，比较输入树文件内容。
- 隔离本机配置，Electron 离屏软件绘制、静音。Tidal Orbit 样例播放时切换工作区，创建草稿并注入 UVSB 错误，检查保留画面的采样像素、诊断、时间笔记、切差分隔离和重开后草稿不自动应用。截图在 `storyboard-ide/dist/{normal,pro,narrow}.png`。硬件加速离屏截图缩放后出现过空白画布，画布读回有数据。软件绘制复核通过。未验可见窗口的 DPI、实际听感、原生舞台一致性、安装包和用户视觉验收。

<a id="storyboard-review-20261215"></a>

## 2026-12-15 Storyboard · 收尾审查与修复

- **修复前**　Ensemble 的 GLB 动作名含孤立 UTF-16 代理项时，Debug CLI 异常退出且没有 JSON。Clang C++20 worker 请求 3 个实例，作者捕获第二次回调异常后，Release host 返回 0，交付完整的 `copy0` 和空的 `copy1`。两份复现在 `.tmp/storyboard-review-kwmkpyf2/`。其余五项见[审查清单](<storyboard-wiring-audit.md#review-20261215>)。
- **原样复测**　重新构建后两例都返回 1。`check-pack --json` 返回 `UVSB100`，定位 `gem`、`scene.uvsb` 第 338 行第 34 列。worker 报 `UVSDK002` 且未创建输出目录。见 `.tmp/storyboard-review-14hfe7ai/` 的 `check.txt` 和 `worker.txt`。
- **回归**　全仓 `python -B tools/verify.py --no-restore` 通过，日志 `.tmp/review-verify.log`。`CoreTests --storyboard-only`、`smoke_cli.py` 和 `smoke_render.py` 通过，覆盖挂载和预览损坏输入、父级缩放和缓动超调、播放快照、C# 捕获异常、预检与试绘时长字段。Clang C++20 传输回归通过，非 void 实例回调编译失败符合预期。双 SDK 含大写扩展名与回调改写字符串的对照通过，725 个采样点及 10 个非脚本文件一致。见 `.tmp/review-core.log`、`.tmp/review-render.log`、`.tmp/review-final-transport.log` 和 `.tmp/review-final-parity.log`。
- **独立实绘**　Windows、Godot 4.7.1 .NET、Vulkan Forward Mobile、RTX 4060 Laptop GPU。滤镜内同源 PNG 的两个相同裁片与一个不同裁片占 2 个纹理槽，清空后为 0，下一时段整图占 1 个，结束后归零。画布存活时 GLB 副本弱引用已失效，预览仍保留独立快照。四档画质各测直出和滤镜，8 组通过。`tmp_shots/ensemble-fix1/` 与修复前 `tmp_shots/ensemble4/` 的 5 张 PNG 逐字节一致。见 `.tmp/ensemble-fix1.log` 和 `.tmp/quality-review.log`。
- **边界**　检查的是缓存对象与托管引用，未测驱动显存峰值。游戏共用挂载路径已测，未启动完整游戏观察回退、早停或结算，未做移动端真机验收。

<a id="storyboard-ensemble"></a>

## 2026-12-15 Storyboard · 离屏组、实例、材质与制作端校验

- **自动回归**　`python -B tools/verify.py --no-restore` 通过，日志 `.tmp/p0-final-verify.log`。覆盖滤镜顺序与嵌套区间、子项结束后的滤镜时长、父子关系、共享几何体、材质继承和覆盖、错误引用及过量 pass。Clang C++20 传输测试和双 SDK 对照通过，725 个采样点、10 个非脚本文件一致，见 `.tmp/p0-transport.log` 和 `.tmp/stage-parity5.log`。
- **实绘**　Windows、Godot 4.7.1 .NET、Vulkan Forward Mobile、RTX 4060 Laptop GPU。按[独立取帧命令](<../tools/storyboard-sdk-demo/README.md>)生成 Ensemble。用一份 GLB 同时运行两个方向相反的动作。0.25 秒两者中心纵坐标为 629、454，5.625 秒为 445、628。五次取帧检查滤镜顺序、组外参照线、裁切、父节点旋转、网格与材质参数、图片比例和回跳像素。额外的单帧连续跳转曾触发旧绘制范围越界，失活时清除旧命令后通过，取帧器会捕获 Godot 错误。见 `.tmp/ensemble4.log`。
- **一致性**　四档画质分别在直出与恒等滤镜下检验透明度、加色和父层淡入，8 组通过，见 `.tmp/p0-blend.log`。旧样片 Meridian 重新取帧，`tmp_shots/meridian10/` 与 `tmp_shots/meridian8/` 的 9 张同位置 PNG 逐字节一致。
- **制作端**　`python -B tools/storyboard-tool/smoke_render.py` 用真实 Godot 验证成功样例、双材质槽、Shader 文件与第 6 行编译错误、uniform 类型不符、越界材质槽和 GLB 导入失败，见 `.tmp/p0-render.log`。纯 CLI 测试另覆盖无绑定时拒绝宣告渲染通过。
- **产物身份**　谱包 `.tmp/ensemble4/`，差分 `switchyard`。取帧和视频在 `tmp_shots/ensemble4/`。FFprobe 确认 `Ensemble.mp4` 为 1920×1080、60 fps、720 帧、12 秒，H.264 与 AAC，SHA-256 为 `8A36976B53DDE59AC5CFC96506978E6EB28D64B5E8B7BFAF329BF462CAE49889`。
- **验收范围**　独立画布自动检查。没有启动完整游玩流程做目测，未验证 Android、iOS 真机效果、显存与帧时间，尚无用户视觉验收。P1 留待后续。

<a id="storyboard-quality"></a>

## 2026-12-15 Storyboard · 3D 分辨率和透明合成

- **自动回归**　`python -B tools/verify.py --no-restore` 通过，日志 `.tmp/quality-verify.log`。覆盖设置迁移和保存、带父组的缩放动画、黑边、重复放置和总像素限制。
- **执行**　在 Windows、Godot 4.7.1 .NET、Vulkan Forward Mobile、RTX 4060 Laptop GPU 上复跑[独立取帧器](<../tools/storyboard-sdk-demo/README.md>)。`--check-stage-quality` 使用有色背景和半透明旋转平面，核对四档视口与 MSAA，逐帧检查普通混合、加色、对象淡出、父层进场淡入、全透明与回跳。初测发现父层淡入时 RGB 偏亮，改为在顶点阶段计入继承透明度后通过，见 `.tmp/quality-blend.log`。
- **同帧对照**　旧版 Meridian 3D 层为 1280×720、无 MSAA。对原脚本按节能、标准、离线三档各取 9 帧，实际目标为 1280×720 2×、1920×1080 4×、3840×2160 4×。每档跳回 2.125 秒时两次原始图像相同，动作停留与倒放通过。1.65 秒三处局部对照保存在 `tmp_shots/meridian8/comparison.png`。高档由独立合成用例传入 2560×1440 输出尺寸验证。
- **产物**　`.tmp/meridian8/storyboard/scene.uvsb` 和上一版脚本 SHA-256 一致。新版 `tmp_shots/meridian8/Meridian.mp4` 的 SHA-256 为 `faa8678ad7ed2ec58593c42fd97eef576135ed96d15e000e8806a2f24f4f5291`。ffprobe 核对 H.264、1920×1080、60 fps、720 帧、AAC、12 秒。
- **待验收**　未运行完整游玩和设置界面，未测 Android/iOS 真机性能和显存，用户尚未验收画面。后续真机批测补充多视口、进场淡入、密集演出和各档耗时。

<a id="storyboard-meridian"></a>

## 2026-12-15 Storyboard · Meridian 可控动画和材质

- **执行**　`python -B tools/verify.py --no-restore` 通过，日志 `.tmp/stage-verify2.log`。核心测试含跨 BPM、进度倒放与停留、区间裁切端点超调、重复和重叠放置、资源快照、非法属性和视口上限。C++ 的 `run_parity.py --cxx clang++ --work-dir .tmp/stage-parity3` 比较 725 个采样时刻与 10 个非脚本文件，通过。`check_transport.py --compiler clang++` 通过。
- **预检与取帧**　按[样例步骤](<../tools/storyboard-sdk-demo/README.md>)生成 `.tmp/meridian6`，`check-pack` 报差分 `switchyard` 有效，录音 12 秒，演出结束于 11.625 秒。Windows、Godot 4.7.1 .NET、Vulkan Forward Mobile、RTX 4060 Laptop GPU。独立场景经隐藏预热后对 0.25、2.125、4.125、5.625、6.125、7.125、10.125、2.125 秒取帧。中心区域琥珀色像素的纵坐标均值取整为 638、574、505、437、437、437、574、574。两次 2.125 秒原始图像逐字节一致，见 `.tmp/meridian6.log`。此前用临时副本分别注入错误着色器、错误 uniform 类型、动作缺失、GLB 长度不符和 URI，均报错退出，见 `.tmp/meridian-test1-*.log`。
- **产物**　脚本 `.tmp/meridian6/storyboard/scene.uvsb` 的 SHA-256 为 `55c73a5f8c2bdd7e5ef2f33b1535ef4227cd86b9974fca0367691fb7d24585ab`。本地 `tmp_shots/meridian6/Meridian.mp4` 的 SHA-256 为 `1ec4b704a51fb3d5a409adee0dec80ee4a5036136de3e5c87cdac20b619811db`。ffprobe 核对 H.264、1920×1080、60 fps、720 帧、AAC 和 12 秒时长。录制采样帧率不代表实时设备性能。
- **范围与验收**　客户端编译和独立 Godot 取帧已验证。未启动完整游玩流程、未验收手机、商店或 Public，也未测设备缓存命中率、稳定帧时间与显存峰值。用户尚未验收画面。后续真机批测沿用下节清单，另加 GLB 的动作端点、重叠实例、退歌释放与演出失败后的原生背景。

<a id="storyboard-shader-platforms"></a>

## 2026-12-15 Storyboard Shader · Godot 移动端编译与缓存调查

静态核对 [Godot 4.7 官方文档和 4.7.1-stable 源码](<storyboard-ide-shader.md>)，节选留在忽略目录 `.tmp/harness-probe-1214/godot47/`。当前 [client 工程](<../client/project.godot>)选择 Mobile，[两个 Android 预设和 iOS 预设](<../client/export_presets.cfg>)均关闭 Shader Baker。默认 Android Vulkan 与 iOS Metal 使用不同中间表示，GPU 管线仍依赖硬件和驱动。Vulkan 后端验证缓存设备身份，Metal 后端当前关闭引擎的管线缓存创建。尚未在手机或导出应用中验证动态材质加载。

后续真机批测用相同谱包记录原生驱动与实际渲染器，分别覆盖 Android 不同 GPU 和 iOS。对比首次加载、同进程重开、重启应用、改源码、只改参数、缺失缓存与编译失败。区分引擎缓存和系统缓存。进歌前与正式播放分别记录 Canvas、Mesh、Surface、Draw 管线编译计数和首次出现时刻。覆盖副歌才出现的 2D 材质及带材质覆写的蒙皮模型、暂停倒拖、跳转和失败回退。后续按实际帧时间统一分析性能。

<a id="storyboard-large-results"></a>

## 2026-12-14 Storyboard 超长工具结果 · 模拟日志

在 `.tmp/harness-probe-1214/` 运行 `node large-results.mjs`。构造 10,000 行英文日志，唯一一条模拟 C# 报错位于第 5,000 行。调用 Pi 的 `truncateHead` 和 `truncateTail`，另用 DSH [默认字符数和标记](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/compaction/compaction-tool-result-pruner/src/config.ts#L6-L14)模拟单段文本保留首尾。用固定错误格式筛出诊断，附上状态、位置和日志引用。以 js-tiktoken 的 `o200k_base` 估算各段文本开销。

| 该样本的返回内容 | token | 能否看到第 5,000 行错误 |
| --- | ---: | --- |
| 原文 | 119,013 | 能 |
| Pi 默认取头部 | 13,940 | 不能 |
| Pi 默认取尾部 | 14,627 | 不能 |
| 模拟保留前 4,096 和后 1,024 字符 | 1,428 | 不能 |
| 诊断与引用 JSON | 84 | 能 |
| 另取第 4,998–5,002 行 | 72 | 能 |

脚本断言了上述节选中错误的去留和补读位置，并按每页 250 行读取临时文件，40 页拼回原文一致。见 `mock-build.log` 与 `large-results.json`。这里比较的是不同文本节选方式。未执行 DSH 运行时、实际编译器、宿主或真实模型，也未测试任意日志的诊断识别率。结果用于[工具返回设计](<storyboard-ide-tools.md#large-results>)，不代表固定预算或各 Agent 的实际任务表现。

<a id="storyboard-tools-budget"></a>

## 2026-12-14 Storyboard 宿主工具定义开销

沿用[二稿条件指令场景](<#storyboard-prompt-budget>)的同一消息、快照与本地 Pi 模拟请求。用 js-tiktoken 的 `o200k_base` 估算序列化 JSON。保留 7 个真实通用工具，其余按[工具提案](<storyboard-ide-tools.md>)给出模拟函数描述、必选与可选字段、时间范围、枚举和引用。检查实际发出的工具名称与参数属性。各行累计增加工具。

| 工具组合 | 工具定义 token | 整份请求 token |
| --- | ---: | ---: |
| 7 个通用 | 1,111 | 1,886 |
| 11 个，加入 4 个协作工具 | 1,439 | 2,214 |
| 19 个，加入 8 个创作工具 | 2,436 | 3,211 |
| 24 个，再加入亮度扫描、分轨、性能分析、导出和效果登记 | 2,861 | 3,636 |

临时材料在 `.tmp/harness-probe-1214/`，执行 `node tool-budget.mjs`，定义和结果见 `tool-shapes.mjs`、`tool-budget.json` 与 `tool-19.json`。未执行模拟工具，未向真实模型发请求。数字不含工具返回、额外工程资料、图片、视频和后续对话，不能据此确定最佳数量或推算计费。

<a id="storyboard-prompt-budget"></a>

## 2026-12-14 Storyboard 系统提示词草案的首轮开销

取[草案](<storyboard-ide-prompt.md>)前两个文本块作为固定指令和消息快照，附加「这里的碎片太亮，别动第一次副歌，也别改重聚的节奏。」沿用 [Pi 临时探针](<verification.md#harness-probe>)的本地模拟响应、7 个真实工具和 8 个简化工具定义，以 js-tiktoken 的 `o200k_base` 估算 token。示例快照 98，工具定义 1,533。整份请求 JSON 含转义、结构与短用户消息，分项不能直接相加。

| 场景 | 系统段 | 整份请求 | 额外塞入 100 条 Pi 格式个人目录后的整份请求 |
| --- | ---: | ---: | ---: |
| 一稿固定指令 | 613 | 2,337 | 9,303 |
| 二稿固定指令 | 369 | 2,087 | 9,053 |
| 二稿加三条条件指令与两个内置 Skill 摘要 | 579 | 2,308 | 未测 |

三条条件指令选普通工作区、持续目标运行中、模型收不到音频且宿主提供分析工具，合计约 96 token。两个名称与发现描述约 114 token。探针显式选择段落，断言实际请求不含专业工作区、目标受阻和中断恢复三段。模拟个人库分别含 0、100、10,000 条 Skill，保留同一个搜索入口，每种场景的首轮请求在三种库规模下重新序列化后逐字节一致。

未加载完整工程约定、个人偏好、图片、正式工具参数或长会话摘要，未测真实模型调用质量、检索命中率或供应商计费。实验材料在 `.tmp/harness-probe-1214/`。一稿文本备份为 `study/prompt-v1.md`，结果见 `prompt-budget.json`。二稿在该目录运行 `node prompt-v2.mjs`，结果见 `prompt-v2.json`。下一步可按[同题对照方案](<storyboard-ide-prompt-research.md>)评估创作质量。

<a id="electron-size-probe"></a>

## 2026-12-14 Electron 桌面包体临时探针

**Windows x64**　[Electron 45.7.0](https://github.com/electron/electron/releases/tag/v45.7.0) 官方 ZIP 校验 SHA-256 为 `911cf1d9f6f0af55971f53a3e316b5c22706eaba6c54095f976446932c3cfd82`。复核本机 DynaMaker UV 旧测试 ZIP 与下方基线哈希一致。下表按 MiB 统计文件内容，解压列不计文件系统分配、运行缓存和用户数据。

| 测量对象 | ZIP | 7z | 解压后 |
| --- | ---: | ---: | ---: |
| DynaMaker UV 2026-11-12 完整测试包，含 Avalonia 和 Godot | 67.15 | 未测 | 168.11 |
| Electron 官方运行时 | 151.17 | 104.41 | 357.58 |
| 仅保留简中、繁中、美式英文并移除默认示例 | 142.91 | 97.15 | 310.35 |
| 精简运行时加 React、Pi 和 Web 舞台小样 | 147.47 | 101.00 | 321.58 |

前两行 ZIP 使用原件，后两行用 DEFLATE 6，压缩参数未统一。7z 为 7-Zip 24.09、`-mx=7 -mmt=2`，小样追加到运行时归档。语言和示例裁剪在同一 7z 设置下节省 7.26 MiB，解压后节省 47.23 MiB。主程序自身 239.16 MiB。保留图形、媒体、软件渲染回退和 Chromium 许可文件。ZIP、7z 小样通过归档完整性检查。

**运行范围**　React 19.3.1 挂载测试元素，esbuild 0.28.2 按入口打包 Pi 1.10.0 核心、一个模型适配器与指定文件和 PowerShell 工具。使用[舞台探针](<verification.md#web-stage-probe>)首帧实际引用的 WASM、脚本和图片。精简 Electron 在隐藏窗口以 zh-CN 启动，运行 Pi、构造读取工具并实际写入临时文件。RTX 4060 Laptop 上 WebGL 2 绘制 AFTERLIGHT 17.3 秒的 85 项并读回画布，GL 无错误。日志回调有旧签名弃用提示。

**边界**　这是临时小样，React 只验证挂载。未包含完整版工作区、完整 Agent、样片音频、Git、编译工具链、安装器和更新系统。未验低端 GPU、其他系统语言、真实模型和第三方分发条款。7z 大小不能当作最终安装包承诺。脚本与测量记录在 Git 忽略的 `.tmp/electron-probe-1214/`，包括 `README.md`、`metrics.json`、`runtime.log` 和 `probe-result.json`。大型实验归档可由脚本重建。没有发布或引入产品依赖。

<a id="harness-probe"></a>

## 2026-12-14 Storyboard Agent 临时探针

**条件与证据**　Windows，Node 24.13.0，Pi agent-core、pi-ai、pi-coding-agent 1.10.0。上游版本与研究范围见[组合建议](<storyboard-ide-harness.md>)。实验代码、上游源码和 npm 依赖均在 Git 忽略的 `.tmp/harness-probe-1214/`。本地 HTTP 服务按脚本返回模拟模型流，真实 Pi 循环及 Chat Completions 适配器向回环地址发请求。未调用线上模型。用 `node test.mjs`、`node --experimental-transform-types repair.mjs`、`node imports.mjs` 复测，证据在 `tests.log`、`budget.json`、`repair.log`、`run.jsonl`、`imports.json`。未启动完整 DSH、OpenCode、Codex 或正式 IDE。

| 场景 | 观察与断言 |
| --- | --- |
| 授权等待 | 同批模拟导出与读帧。在 Pi 的 `beforeToolCall` 等决定时，读帧尚未开始。移至独立工具执行入口后，读帧先完成，下一次模型请求仍等整批结束。拒绝和取消后迟到的批准均写入 0 次，允许时写入 1 次。取消用例预期报告 `Request aborted`。 |
| 收藏同意 | 模拟宿主检查内容版本并消费一次同意。拒绝、同意、同意后版本改变三种情况下，即使脚本连续尝试保存两次，分别写入 0、1、0 次。没有测试通用终端写入或完整权限体系。 |
| 前台转后台 | 模拟任务等待期间补充消息，转后台后下一次请求同时含原任务 ID、进度和补充消息。单次启动，用户读日志不消耗模型游标。实际 DSH OutputRing 淘汰旧数据时标明丢失并保留完整中文字符。另用本地 Promise 模拟两种完成顺序共 100 次，通知各一次。未测试真实长进程、子代理或跨进程竞态。 |
| Web 舞台 | 前台改到 9 秒，独立 Edge 页面按引用获取 17.3 秒 AFTERLIGHT 帧，和原画布 PNG 一致，前台仍为 9 秒。初次、取图后、切到模拟纯文本模型的请求体分别为 501、3,535,319、814 字节。第三次保留文字引用，历史仍有原图。该帧缩至 960 × 540、WebP 质量 0.9 后数据 URI 约 37.8 KB，仅比较传输量。 |
| 文件与恢复 | 真实 Pi 工具在临时文件中完成写入、替换、回读。另在写入完成后立即取消，工具报取消但文件存在。独立子进程写入样例文件后在记录成功前退出。将模拟事件交给 DSH 原始 `interruptedTurnClosers`，已完成读取不补写，导出标为结果未知，未启动收藏标为未开始，补齐中断记录。再次恢复无新增事件。未接入完整存储提供者。 |
| 模块加载 | 两组各六个新 Node 进程交替运行，测动态导入耗时与前后 RSS 差。Pi 核心和一个模型适配器中位约 346 ms、24 MiB，再导入完整 coding-agent 后合计约 2,035 ms、87.5 MiB。未打包，不能外推桌面应用首屏耗时。 |

**首轮输入**　以 js-tiktoken 1.0.21 的 `o200k_base` 估算重新序列化的请求 JSON，包含短用户消息、简短系统说明、7 个真实 Pi 文件和 PowerShell 工具定义及 8 个简化的创作工具定义。定义约 1,533 token，整次请求约 1,630 token。仅提供检索入口，0、100、10,000 条模拟收藏的首轮请求逐字节相同。另用两个工具在一万条模拟记录中按名称返回前三条，再按 ID 读取第二条。选择由脚本指定，没有测模型召回率。

用 Pi 的 `formatSkillsForPrompt` 格式化 100 条模拟 Skill，目录文本约 6,460 token，加进同一短请求后完整 JSON 约 8,596 token。10,000 条仅在本地格式化目录，约 658,060 token。条目用固定中文描述和模拟路径，结果随内容、转义和分词器变化。上述估算不等于服务商计费，尚未验证完整系统提示、工具参数、真实长对话压缩后或换供应商后是否满足 5–7k 目标。

<a id="web-stage-probe"></a>

## 2026-12-14 Web 舞台临时探针

**结论**　四组 UVSB 样片可在本地静态网站独立播放。原样复用 C# 解析与采样，TypeScript 用 WebGL 2 绘制。适合继续验证[独立效果库](<storyboard-ide-library.md#web-preview>)。没有迁移正式工程或发布站点。

**条件**　Windows，Edge 158.0.4370.45 无头，ANGLE D3D11，RTX 4060 Laptop，1920 × 1080。基线逐字节核对了 `shared` 和 `tools/chart-editor-core` 的 167 个 C# 与工程文件副本。用 .NET 10.0.302 SDK、Release、非 AOT、未装可选 wasm-tools，引用原 net9.0 库。临时桥每帧传一批数值。浏览器只访问本地静态文件，另测了 `/community/stage/` 子路径。Godot 参照来自已有 4.7.1 Mono 录制帧，本轮未启动 Godot。

### 正确性

- Switchyard、Motion Study 跨 BPM 缓动和旋转裁切、AFTERLIGHT 分别按 60 Hz 对照 480、780、780、2,160 帧。桌面 .NET 与浏览器共比对 123,960 个绘制项、836 条裁切数据。每帧数量、枚举、探针标识摘要和裁切一致。三组有浮点差异，变换后角点最大偏差 0.000245 px 以内。各组在浏览器内按步长 127 乱序重取，和顺序结果逐字节一致。
- AFTERLIGHT 第 97、155、556、718、1038、1471、1764、1941 帧对照原生 PNG。改用与原生相同的 64 × 64 蒙版取样规则后，八帧 RGB 单通道绝对差最大 3/255，单帧全图平均绝对差最高 0.000703 个 8 位色阶。其余样片只做浏览器截图与数据对照，未做原生像素比对。
- 桌面和浏览器执行真实 ChartEditor.Core 加 Note、撤销、重做，数量 13 → 14 → 13 → 14，舞台快照保留精确时间 `0+7/12`。未测试编辑器 UI、导入导出或完整制谱流程。
- 静态服务缺少 Range 时，媒体元素从 17.3 秒起播会退回开头。样片在首次播放时读取整个 WAV 并创建 Blob URL，切换时释放。检查指定位置起播、暂停、拖动后步进及续播、播放中切换、13 秒区间循环、重叠加载只显示最后一次选择。未测大音频流式读取或听感。

### 性能与对照

同一浏览器进程开五个新上下文，基线导航至首帧读回为 423–727 ms，中位 436 ms。首个上下文 727 ms，其余可受进程预热影响。首帧资源响应体约 6.92 MB（不含 HTML 和延迟加载的音频），其中框架与程序集 17 个请求共 5.24 MB，发布目录对应 Brotli 文件合计 1.67 MB。实测服务未启用压缩，不能据此外推公网加载速度。

另在独立副本按粒子类型、初始状态与出生时间缓存每 16 个完整积分步的状态，每类型达到 4,096 项即清空。四组 4,200 帧的浏览器输出与基线逐字节一致，乱序复测通过。下表单位为毫秒。同步读回一个像素包含 GPU 等待，无法代表输入到屏幕显示的全部延迟。

| 场景 | 原样基线 P50 / P95 | 加积分缓存 P50 / P95 |
| --- | --- | --- |
| AFTERLIGHT 8.4 秒起，密集段 450 次采样、绘制与读回 | 0.9 / 1.4 | 0.9 / 1.3 |
| 16.5 秒起，力场段 200 次采样含跨语言传输 | 7.6 / 8.7 | 1.2 / 1.8 |
| 同一力场段含绘制与读回 | 8.5 / 9.8 | 1.7 / 2.3 |
| 跨片段 240 次模拟定位到读回 | 0.7 / 8.1 | 0.6 / 2.1 |
| 音频驱动约 36 秒回放，15–21 秒浏览器动画回调间隔 | 9.7 / 11.9 | 7.0 / 7.4 |

两次整段回放分别记录 4,969 和 5,183 个回调间隔，最大 15.3 和 8.8 ms。回调频率不等于显示器实际出帧率。定位和力场微测有重复访问，缓存版定位 P99 仍达 8.0 ms。尚未验证任意输入、跨工程失效、全局内存上限或长时资源释放。

**切换成本**　四组各轮转 12 次，另做一次预热。重回 AFTERLIGHT 的中位总耗时 96.55 ms，其中纹理重建阶段中位 63.95 ms，解析和编译 25.7 ms，其他三组总耗时中位 12–13 ms。单独保留 AFTERLIGHT 纹理时重回中位 28.55 ms，按 RGBA8 尺寸估算需常驻约 63.5 MiB，未测实际显存。两种方式切回同一时刻的画布均与首次一致。

**证据与边界**　临时目录 `.tmp/web-probe-1214/` 内有 `preview.cmd`、复测说明、`diff.txt`、`pixels.log`、`compare0.png`、`compare1.png`、`metrics.json`、`playback.json`、`profile.json`、`pin.json`，积分缓存对照在 `cached/`。均由 Git 忽略，清理临时目录后需重建。只画样片用到的功能，渐变针对样片，裁切最多两层。未验证完整 UVSB、Note 与 HUD 合成、视频、React 外壳、桌面容器、其他浏览器、移动设备、GitHub Pages 部署或用户验收。

## 2026-12-13 双语网站

本地 `site/` 的中英文首页、游戏入门及制谱手册通过站点检查和 8 项网站回归。Edge 无头浏览器在 320、360、768、1366 像素宽度下检查六页加载及整页横向溢出，并在两种指南上检查目录搜索、空结果、清空和切换语言保留章节。三张工作台 WebP 均解码为 1600 × 1000，来源与哈希见[清单](<../tools/site/assets.json>)。本地浏览器证据在 `.tmp/uv-site-review-1213/`。未部署 Pages，未做手机真机、打印或用户验收。

## Android 真机集中回归（待安排）

2026-12-14 暂缓零散真机测试，后续集中做一轮设备自动化。以下是待测清单，尚未编写设备脚本或执行真机验证。执行时记录设备型号、Android 版本、安装包身份及验包结果，区分自动断言与需要人工复核的手感和画面。

| 场景 | 自动化候选与预期 |
| --- | --- |
| 本地 ZIP 导入 | 在空库和搜索结果中打开系统选择器。取消后原选曲和搜索不变。分别导入根目录和单层文件夹谱包，检查新歌选中、试听、开局、重启后仍存在、原 ZIP 保留。重复 ID、损坏或超限时，检查曲库不变且可再次导入。 |
| 首页与选曲 | 触屏进入、展开、连续换曲、收起、返回，检查焦点和当前曲目，确认旧试听不会在切换后重新响起。 |
| 游玩与恢复 | 检查 HUD、Mixer 暂停恢复、多指取消及失焦切回后是否残留按压。 |

## 2026-12-13 移动端 ZIP 导入

选曲页通过 Godot 4.7.1 的 DisplayServer.FileDialogShow 打开系统文件选择器，Android 使用内置 SAF 支持，沿用原有非 Gradle 导出预设。客户端 Debug 构建 0 警告，服务端回归通过。ZIP 测试覆盖根目录、单层目录、目录外文件、多包、重复项及商店默认模式拒绝外层目录。尚未验证 Android 导出、验包和真机操作，设备用例已并入上方集中回归清单。

## 当前 Windows 编辑器测试包基线

**2026-11-12 用户确认：当前配置“问题不大”，可作为现有测试包基线。** 后续测试与问题定位以本节身份为准，不继续使用早期同名candidate实验包。此确认不是所有设备、保存边界或公开发行检查全部通过的声明。

| 字段 | 当前基线 |
| --- | --- |
| ZIP | [editor-test-20261112.zip](<../builds/editor-test-20261112.zip>)（本地忽略产物，不随克隆取得） |
| 解压目录 | [editor-test-20261112-uninstall](<../builds/editor-test-20261112-uninstall/>) |
| 大小 / SHA-256 | 约67.15MiB / `165f8f7728031fa0487452c9550805947439066b46a3bab041a8779dc43bcc62` |
| 平台 / 版本 | Windows x64 / `0.1.0-preview`；版本号未区分所有历史候选，须同时核对包名和hash |
| 导出配置 | `windows-x64-test-v1`；定义在 [test-profile.json](../tools/editor-release/test-profile.json)，操作见 [打包说明](../tools/editor-release/README.md) |
| 运行时 | Shell优先系统兼容.NET 10，包内裁剪自包含应用兜底；Godot舞台使用裁剪自包含.NET 9 |
| 原生模板 | 保留3D API的精简Godot 4.7.1；模板hash及运行时版本由profile检查 |
| 启动 / 卸载 | `DynaMakerUV.exe` / 关闭编辑器后运行 `Uninstall.cmd` 并确认；保留额外谱包、修改文件和用户偏好 |
| 资源来源 | PCK 显式复用 [transport 候选](<../builds/editor-candidate-20261111-transport/>)；托管代码重新发布，来源/hash记录在包内distribution.json，不称本轮全新导出 |
| 自动证据 | 最终包双运行时Shell回归、卸载只读预检、发布47项及ZIP校验；细节见[阶段验证归档](<archive/reports/2026-11-09-25-verification.md>)的 11 月 12 日记录 |

### 基线中的修复与保留边界

- 已包含目录尾分隔符首次保存修复、保存快照版本/dirty修复、文本框保存快捷键、成功发布资源解除外部依赖、保存期间关闭保护，以及便携卸载入口。
- 保存修复版真实窗口首次保存和三差分持久化见阶段验证归档；加卸载后的最终包未重复可见窗口专项。用户确认单独记录，不把前一包证据冒称为后一包重新执行。
- 此 11 月 12 日基线仍有跨保存的历史媒体恢复限制；现行源码自 11 月 26 日起将换录音、换封面及录音继承移出谱面撤销历史，见[现行回归记录](#2026-11-26--制谱器媒体撤销边界与-windows-产品-ci)。独立原生 Auto 回归退出 132、用户暂缓的 headless 结算问题未修。
- 精简模板缺ANGLE回退、WinRT TTS、AccessKit，原生图标/版本资源未重新应用；跨GPU、DPI、低端性能、无.NET/不兼容.NET干净机器尚未全面覆盖。
- 未签名，许可证/notice复核与干净可复现发布基线未完成；包内`local-candidate-not-cleared-for-publication`不因本次文档确认自动改变。没有安装器、自动更新或自动录制。
- 导出参数暂时固定，不自动继续裁剪。运行时安全更新或模板变更须更新profile并复验；旧版本不是永久冻结。早期包仅作历史证据，不回写其失败结论。

## 本机构建产物与留证

[builds](<../builds/>) 是 Git 忽略目录，不随克隆取得。以下候选与留证不替换测试基线，不能当作可分发产物。

| 用途 | 当前位置 | 状态 |
| --- | --- | --- |
| 较新的 Windows 制谱器候选 | [v2.1 原候选](<../builds/win-custom-expr-20261120-d13d0c4e/>) · [v2.1 审查修复候选](<../builds/win-v21-fix-20261120-2034/>) | 仍未替代 11 月 12 日基线。验包清单引用前一候选的 `scratch` 和修复候选的 `src`，不能只留下 ZIP、拆走这些目录。 |
| Windows 视频导出内测候选 | [流式导出 ZIP](<../builds/DynaMakerUV-video-streaming-win-x64.zip>) · [构建目录](<../builds/win-video-streaming-20261122/>) | 无中间 AVI、外置 FFmpeg；仅 Windows 内测，不替代固定测试基线。上一份 [AVI 磁盘门槛修正版](<../builds/DynaMakerUV-video-export-win-x64-low-space.zip>) 留作对照。 |
| 正式客户端菜单证据 | [整理后的实录、截图与证据](<../builds/official-v3-migration/>) · [早期原始录屏与日志](<../builds/formal-ui-migration/>) | 11 月 21 日菜单迁移的 Windows 验证，早于后续审查修复；不是 APK 或 Android 实测。 |
| 其他历史验证 | [65 条曲线的复测包](<../builds/qa-6047a15-curves/>) · [持久化专项](<../builds/persistence-lifecycle-20261111-final/>) | 旧候选、日志及仍有文档引用的证据保留原位。 |

移动或清理前检查包内清单和历史引用；[11 月 21 日归档与清理](<archive/reports/2026-11-21-build-artifacts.md>)单独留档。公开 APK 仍须走[发布流程](<releasing.md>)。

## 原生对象回归入口

先构建对应项目，再按下方运行约定结束残留 Godot。以下为入口，不代表本次重新执行。

游戏 HUD（不加载歌曲）：

```powershell
<Godot-Mono> --headless --path client res://scenes/verification/gameplay_hud.tscn --quit-after 120
```

制谱器手势：

```powershell
<Godot-Mono> --headless --path editor -- --verify-gestures
```

该入口直接驱动 `EditorStageAuthoring` 的 press/motion/release，创建真实 `NoteView`/连接体并检查精确读数；覆盖三轨、3/5/4/12 网格和 SELECT/PATH 的 Hold/Mixer 中间节点身份。它不是可见窗口截图测试，也不验证 Draw 回调的 GPU 像素或原生 HWND 输入投递。

五视图、真实特效与交互回执：`<Godot-Mono> --headless --path editor -- --verify-stage-views`。工作台的真实 HWND、底栏高度和浮动／停靠另见 [Windows 专项入口](<../editor/README.md#验证>)。

Auto 预览对象回归：`<Godot-Mono> --headless --path editor -- --verify-auto`。覆盖实际共用渲染器/特效节点及舞台播放切换，不是截图或音频回归；同样遵守启动前结束残留 Godot 的约定。

右键面板对象回归：`<Godot-Mono> --headless --path editor -- --verify-context`。检查菜单请求、选中状态、视口边缘和关闭/取消手势；不证明实际 HWND 输入、GPU 像素或音量听感。

2026-11-11 首个 Windows x64 编辑器候选包、运行时探针及真实窗口验证见[阶段验证归档](<archive/reports/2026-11-09-25-verification.md>)；不替代[现行测试包基线](<#当前-windows-编辑器测试包基线>)。

## 制谱器 UI 回归覆盖

这份清单维护回归的覆盖层级，具体执行日期与结果见[近期记录](#最近验证记录)和[历史证据](#历史证据索引)。用户已确认 2026-11-09 的基础编辑与预览批次，并通过[2026-11-27 Windows 补验](verification.md#2026-11-27-windows-用户验收)。下表保留未穷尽的边界，不撤回已确认的工作流。

| 层级 | 交互／状态转换 | 当前覆盖 |
| --- | --- | --- |
| 无项目起始页 | 取消新建或选目录、坏包、成功新建空草稿、打开有效谱包、启动失败后重试 | 无窗口测试以实际按钮和快捷键驱动，替换系统选择器和进程启动；另检查起始页退出时保留浮动布局。真实冷启动嵌入仍需桌面验证 |
| 原生宿主 | 启动隐藏、嵌入、浮动、关闭还原、重复还原、IPC 连续 | 既有真实窗口回归 |
| Dock 工具面板 | tools/timing/properties 收起、预览、收回、再展开、固定、关闭恢复 | 无窗口生命周期回归通过；真实鼠标两轮收起／展开／固定通过，布局无舞台重叠 |
| 动态面板 | 添加、关闭后重新添加、重复恢复不复制对象 | 无窗口生命周期回归通过 |
| 顶层菜单 | File/Edit 打开与关闭，Help 打开与 Escape 退出 | 无窗口鼠标／键盘通过；真实窗口鼠标打开菜单、打开／关闭 Help 通过 |
| 舞台右键菜单 | 指针停在弹出点：轨道和音量不变、左轨无预选；移动切三轨、横移调音量、点击选工具或特效；Tab / Shift+Tab 进入键盘导航，Esc / 右键 / 外点关闭不穿透；手势先取消 | 新版 Windows 使用已获确认；`--verify-context` 另覆盖对象输入。停靠、浮动和不同 DPI 的组合未穷尽 |
| 工具按钮 | PLACE/PATH/PAN/SELECT 鼠标切换 | 无窗口鼠标通过 |
| 创建弹窗 | 无效表单保持打开并报错、自定义难度字段显隐、取消无结果 | 无窗口输入／控件状态回归通过 |
| 主窗内差分表单 | 从工具栏进入；主窗和浮动舞台禁用、Esc/取消、晚到的舞台事件与音频检查、确认后一次撤销 | Avalonia Headless、合成 IPC 和真实核心写包回归；真实 HWND、多屏和系统文件选择器须另验 |
| 插件／导入 BPM | 打开预览、错误不修改、默认吸附与原始模式、Malody 手填偏移、单差分替换与一次撤销／重做 | Avalonia Headless 使用内存源，核心另测解析与精度；未覆盖 Windows 文件选择器和原生舞台听感 |
| 工具／扩展／封面制作 | 打开独立窗口、方形取景、宽幅徽章排布、吸附与 PNG 导出 | Avalonia Headless 指针及 Skia 像素回归；未覆盖 Windows 系统选择器或实机 DPI 下的拖动 |
| 属性／时序面板 | 精确几何、曲线、类型、速度、BPM/Scroll；Enter 提交、Esc 还原、删除／撤销 | Shell 无窗口键盘与命令回归；系统 IME 与浮窗键盘需另验 |
| 五视图与底栏 | 循环／直接选择、等待回执、平展移动权限、全特效冻结画布、共用拍尺和事件 | Shell 无窗口、原生对象及实 HWND 专项；见 12 月 11 日记录 |
| 编辑舞台 | 三轨放置、选择、拖动、调宽、路径、PAN、撤销；当前轨道跨屏时间范围框选 | 既有真实窗口和 Godot 无窗口输入回归；框选新增播放推进/回退/已判定父 Note 保留，真实按住鼠标播放跨屏与删除/撤销，执行记录见 verification |
| 任务栏恢复 | popup owner 清理、顶层激活与子窗口键盘焦点分离 | 2026-11-08 用户确认修复；不以旧强制置前测试代替此确认，不外推所有浮动/DPI 组合 |
| 文件／差分 | 创建、打开、保存、另存、复制／删除／重排 | 既有临时包集成回归；系统文件选择器尚未逐路径覆盖 |
| 焦点 | 文本输入期间快捷键隔离、弹出菜单与原生子窗口焦点交接 | 需要继续专项，不宣称完整覆盖 |
| 环境变化 | DPI、多屏、窗口最小尺寸、所有浮动工具组合、布局重启恢复 | 布局持久化与浮动舞台重启恢复已有回归；DPI、多屏、最小尺寸及浮窗组合未穷尽 |

### 维护边界

- 自动回归不能代替全部设备/窗口组合，用户整体确认也不自动补齐未测平台。
- 已完成的实现流水见 [历史实施切片](archive/reports/2026-11-07-editor-ui-implementation.md)。
- Auto 预览已接游戏共用视觉；`--verify-auto` 验证对象状态，不是 GPU 像素、听感或所有真实窗口输入。

## 最近验证记录

### 2026-12-13 · 单颗编辑补丁、舞台区间索引和外壳刷新

- Windows 工作树 Debug 的 [统一回归](<../.tmp/uv-applied-probe-1213/final-verify.log>) 通过，命令为 `python -B tools/verify.py --no-restore`。Shell 有 5 项既有 AVLN3001 警告。队列阻塞测试核对直接补丁及其前一版不被合并。新增 82 组 v2、v2.1、v3 发布结果与完整快照对照，覆盖增删改、轨道与节点、连续撤销重做、漏版和命令外改动。另验证 v3 非法运动键原地修改仍触发回滚，拍尺 128 次变更与全量构建的同拍顺序、密度、节点及终点一致。
- Godot 4.7.1 Mono 无窗口的 `--verify-stage-views`、`--verify-gestures`、`--verify-bar-guides`、`--verify-context`、`--verify-hud` 和 `--verify-v3-authoring` 均通过。[五视图](<../.tmp/uv-applied-probe-1213/stage-views.log>) 覆盖连续插入、拿起与冲突、编辑身份和全特效重编号、返回后撤销及运动键回退。160 次有序与随机变更，每 8 次对照整谱构建，核对 5 个窗口的几何、命中、屏外标记及跨越百万小节的 Hold。
- [Windows 五视图专项](<../.tmp/uv-local-live-1213/desktop-results.txt>) 通过，早于最后一轮拍尺和属性面板优化。完整桌面测试[第一次](<../.tmp/uv-local-desktop-1213/desktop-results.txt>) 的点击仍使用旧游戏判定线与行程。统一回归之后只改测试的单面坐标期望，按顶栏 48、位置尺 52、底栏 60 计算。重建 Shell 后[完整桌面流程](<../.tmp/uv-local-desktop-aligned-1213/desktop-results.txt>) 通过，覆盖真实拖动与调宽、撤销、Hold 放置与插点、两侧操作、PAN、播放中编辑及音频连续性、保存重读、浮动关闭、Dock 与工作区恢复。
- [本机单线程测量](<../.tmp/uv-applied-probe-1213/timings.csv>) 沿用下节的合成谱、Debug 库和 .NET 10 Release 驱动，直接链接当前轨道索引、场景与投影。每组预热 3 次，测 20 次，核对命中、长条及最终编码。5 万颗谱的移动命令、补丁生成、编解码、局部适配和可见几何合计中位数分别为 v2 6.07 ms、v2.1 7.42 ms、v3 11.16 ms。未含首轮整谱校验、控件、管道、绘制或切换全特效。
- [本机真实窗口计时](<../.tmp/uv-applied-window-1213/final/desktop-results.txt>) 在 Shell 隔离副本加入计时，连接工作树舞台，使用上轮 v2 混合合成谱和临时用户目录。每档 6 次去首轮取 5 次中位数，1 千、1 万、5 万颗的单选分别为 1.57、3.69、15.99 ms，移动至后续音频快照响应分别为 9.44、20.18、84.19 ms。5 万颗 UI 处理为 82.91 ms，属性面板、拍尺和可变文档核对仍有随总量增长的工作。上轮 5 万颗仅测一次，不能据此断言固定加速比。计时早于将相同的入队参数提取为 `PostDocument` 和修正桌面测试坐标。未测显示器呈现、用户实谱或多屏 DPI，未出包或作用户验收。

### 2026-12-13 · 单音符更新的规模与密度对照（隔离实验）

- 本机[探针](<../.tmp/uv-local-probe-1213/Program.cs>)使用 .NET 10 Release 驱动，引用工作树 Debug 的 shared、制谱核心、presentation 及 GodotSharp，链接编辑器投影、场景源码。固定第 10 小节和 1.6 小节平展视窗，混合 Tap、Hold、Mixer，v2.1 含一条自定义路径，v3 未加运动键。未改产品实现。只测单线程数据处理，未含控件、实际管道、绘制及屏幕呈现。
- [阶段分解](<../.tmp/uv-local-probe-1213/stages.csv>)各预热 2 次、测 5 次，单位 ms。5 万颗 v2、v2.1、v3 各阶段中位数分别为命令执行 3.94、241.58、435.31，生成快照 138.51、146.42、150.48，查找差异 30.01、31.19、29.64，适配 406.63、405.51、600.63，建立场景 60.84、71.12、66.38。该路径逐步调用核心函数，包含合并后完整校验，不代表端到端耗时。
- [索引实验](<../.tmp/uv-local-probe-1213/indexed.csv>)预建按小节覆盖的索引，移出、移回、删除和恢复同一 Tap。每组首轮 4 次与整谱场景核对可见音符位置、中心命中、含跨窗长条的路径片段和屏外标记，另计 60 次并核对最终编码。窗口候选 35～36 个，1 千、1 万、5 万颗下中位数 v2 为 0.530、0.670、0.540 ms，v2.1 为 1.250、1.340、1.464 ms，v3 为 0.493、0.709、0.673 ms。包括单条变更编解码、索引维护、窗口提取、局部适配和几何生成，不含索引初建、文档命令、全局预算验证、运行时编号保持或全特效。另向 5 万颗谱第 48 小节插入按 ID 排在最前的 Tap，原 56,250 个运行时 ID 全部变化。
- [密度对照](<../.tmp/uv-local-probe-1213/density.csv>)固定 v2 一万颗，窗口候选上限 36、164、548、2084，局部重建中位数依次 0.518、1.638、4.652、20.477 ms。按小节复制长条引用仅用于短基准，不能外推超长路径、复杂运动、用户实谱或真机交互效果。

### 2026-12-13 · 工作台性能优化与同步一致性

- 工作树 Debug 通过 `python -B tools/verify.py --no-restore`。之后增加自定义曲线、删除和 Scroll 对照，隔离补丁解码缓存，重建舞台和 Shell 并重跑 Shell 无窗口测试通过。26 组完整加载和补丁对照核对规范 JSON、运行时映射、同步高亮和展开后的 Note。核心测试另核对 v2、v3 跨轨同拍 Mixer 精确判定点和数量。Shell 有 5 项既有 AVLN3001 警告。
- 后续增量维护修正了换轨时拍尺仍留在旧轨的情况，并给批量编辑和类型转换替换的 Note 重新接入变更跟踪与索引失效。否则后续几何改动可能不更新属性风险统计。扩展的 128 次拍尺增量／完整重建对照及全部 Shell 无窗口回归通过；随后完整 `python -B tools/verify.py --no-restore` 得到 `VERIFICATION PASS`。结果保存在本机忽略目录 `.tmp/uv-shell-iter-1213/unified.log`，未重测真实窗口性能。
- 随后的编辑器静态审查发现，增删 Hold/Mixer 路径节点的命令改动了节点列表，却没有通知拍尺的版本缓存。命令现会发布父 Note 的结构变更，回归覆盖插入、删除和撤销。完整 `python -B tools/verify.py --no-restore` 得到 `VERIFICATION PASS`，日志在本机忽略目录 `.tmp/uv-editor-final-audit-1213/verify.log`。本轮未做真实窗口或用户目测验收。
- 原生五视图、手势、拍线、右键菜单、HUD 和 v3 编辑专项均通过。新增时序回归覆盖前一笔回执插入第二颗调宽、拿起期间运行时编号变化、源对象冲突、补丁版本不匹配。五视图退出码 0，仍报告 DummyTexture RID 和 ObjectDB 残留。
- Windows 正式工程五视图真实窗口专项首次在高度调整后按 Down 未切换左轨拍线，[首次记录](<../.tmp/uv-perf-live-1213/desktop-results.txt>)。同构建[复测一](<../.tmp/uv-perf-repeat-1213/desktop-results.txt>)和[复测二](<../.tmp/uv-perf-check-1213/desktop-results.txt>)通过，偶发失败原因未定位。
- 复用 12 月 12 日的合成谱、Debug 和音频快照响应口径，在隔离副本加入计时，测量早于补丁曲线缓存隔离。按[测量记录](<../.tmp/probe-size-1213/desktop-results.txt>)，1 千、1 万颗各去首轮后取三次中位数，选中 3.40、12.38 ms，移动至响应 26.67、160.50 ms。5 万颗单次选中 112.66 ms，移动至响应 762.34 ms，控制台记录该补丁 1620 字节。Shell 仍生成全谱快照，舞台合并后仍整谱校验、适配。时间不含最终画面呈现。
- [窗口探针](<../.tmp/probe-dock-1213/desktop-results.txt>)在单屏 125% 测得左右及底栏分隔条定位中位耗时 22.90、17.97、24.11 ms，移动失败 0 次。8 轮浮动返回成功，浮动纵向偏差仍为 1 物理像素。未覆盖多屏和混合 DPI，未更新分发包。

### 2026-12-12 · 编辑器响应探测（隔离副本）

- Windows 2560×1440 单屏、125% 缩放，Debug Shell 与 Godot 4.7.1 Mono。探针在本机 `.tmp/uv-probe-1212`，查表对照另用 `.tmp/uv-probe-shared-1212`。使用合成谱、独立用户目录。实验未并入产品，未发包，未作用户验收。
- 原生五视图测试追加时序探针。第二颗调宽预览 1.05 时插入上一颗的同谱 update，捕获与预览消失，松手发出 0 次放置，对照发出 1 次。双击拿起遇到同目标更新也被取消。使用可控回执时序，未测自然触发率。
- [桌面操作](<../.tmp/probe-dock-1212/desktop-results.txt>)覆盖三面板图钉、菜单和附加 8 轮浮动返回，主窗口边界吻合，浮动纵向偏差 1 物理像素。[拆分计时](<../.tmp/probe-dock2-1212/desktop-results.txt>)中左右及底栏各模拟 120 步拖动，MoveWindow 加 ShowWindow 中位数 28.95、29.81、29.97 ms。[异步定位且跳过重复显示](<../.tmp/probe-dock3-1212/desktop-results.txt>)分别为 21.84、18.23、23.80 ms，未拆分两项改动的独立收益。未覆盖多屏、混合 DPI 或长期稳定性。
- [混合谱](<../.tmp/probe-size2-1212/desktop-results.txt>)沿用 StagePipeBenchmark 分布，约 1/16 Mixer、1/16 Hold，Shell 验证入口选中并移动单个对象，经真实管道发送，计至后续音频快照响应，未测屏幕呈现。1 千和 1 万颗各 4 次，去首轮后取 3 次中位数，选中分别为 24.42、189.03 ms，移动至响应为 88.15、1015.11 ms。5 万颗首次刷新超过探针默认 5 秒等待，副本改为 60 秒后完成，单次选中 883.83 ms、移动至响应 12124.86 ms，其中判定计划 9001.44 ms。
- [改用 Hold 对照](<../.tmp/probe-nomixer-1212/desktop-results.txt>)和[原谱按 ID 查表对照](<../.tmp/probe-index-1212/desktop-results.txt>)中 5 万颗各测一次移动，判定计划分别为 26.22、106.14 ms，移动至响应为 3153.14、3293.13 ms。判定计划分项来自 Godot 计时控制台输出。未做判定等价性验证，不能外推不同谱型和发布构建。

### 2026-12-12 · 三面平展全幅坐标

- Windows 工作树 Debug 重建 Godot 舞台和 Shell，Shell 仍有 5 项 AVLN3001 警告。Godot Mono 的 `--verify-stage-views`、`--verify-gestures`、`--verify-bar-guides`、`--verify-context`、`--verify-hud`、`--verify-v3-authoring` 均通过。五视图回归覆盖三轨六个端点的命中与移动、宽音符分列裁切、屏外提示、缩放锚点、按列平移、失焦回退、拿起期间锁定取景。Shell 另用隔离输出运行无窗口回归通过。网站检查、8 项网站测试与 `git diff --check` 通过。
- Windows `DYNA_VERIFY_STAGE_VIEWS_ONLY=1` 真实窗口专项通过，覆盖五视图、音频、原生窗口、小节高度、浮动及停靠。[嵌入窗口](<../.tmp/uv-range-live-1212/03-unfolded.png>)可见六个扩展区音符。另复看隔离驱动的[全幅与跨区 Hold](<../.tmp/uv-range-1212/flat.png>)和[推荐区方向提示](<../.tmp/uv-range-1212/Recommended.png>)。新增缩放和平移手势由原生对象测试驱动，尚未实鼠验收。未更新分发包。

### 2026-12-12 · 编辑舞台放置、切面与拿起

- Windows 工作树 Debug 运行 `python -B tools/verify.py --no-restore` 得到 `VERIFICATION PASS`。覆盖路径整体平移及一次撤销、菜单连续切面时的回执隔离、底栏临时三轨和参照线。另跑网站检查与 8 项网站测试，均通过。Shell 仍有 AVLN3001 构建警告。
- 当前工程 Godot Mono 运行 `--verify-stage-views`、`--verify-context`、`--verify-bar-guides`、`--verify-gestures`、`--verify-v3-authoring`、`--verify-hud`，断言均通过。五视图测试退出码 0，但 headless 清理报告一项 DummyTexture RID 和一个 Image 未释放，原因待查。独立 Auto 回归不在本轮范围。
- `DYNA_VERIFY_STAGE_VIEWS_ONLY=1` Windows 实窗专项通过，五视图切换、调整小节高度、辅助线、底栏缩放与浮动停靠保留原生窗口、时钟和音频。[工作台截图目录](<../.tmp/uv-views-live-1212/>)。未进行真实鼠标连续制谱、跨 DPI 及听感验收。
- 隔离工程用合成谱采集 1280×720 画面，检查读数与边缘布局。[中面](<../.tmp/uv-placement-1212/center.png>)、[右上边缘](<../.tmp/uv-placement-1212/edge.png>)、[定尾](<../.tmp/uv-placement-1212/tail.png>)、[平展](<../.tmp/uv-placement-1212/flat.png>)、[右键菜单](<../.tmp/uv-placement-1212/menu.png>)。没有更新测试包或新增用户验收。

### 2026-12-12 · 代码清理与时间轴草稿

- Windows 当前工作树执行 `python -B tools/verify.py --no-restore --configuration Release`，结果为 `VERIFICATION PASS`。覆盖结构检查、游戏和编辑器构建、核心与制谱命令、服务端、Shell 无窗口回归及发布工具等。构建仍有 Avalonia 的 AVLN3001 警告。
- 修改前，Shell 无窗口测试复现了换面后拖动预览丢失、外部新增同拍 Scroll 后草稿未提示冲突。修改后验证换面返回保留同一预览，冲突时保留输入并阻止提交，移除冲突后草稿重新生效。见 [TimelineRhythmVerification](<../editor/shell/TimelineRhythmVerification.cs>)。
- 统一回归后又删除了旧配色控件遗留的三个辅助方法。游戏及 Godot 编辑器分别以 Release、`--no-restore` 复建，均为 0 警告、0 错误。现行 Markdown 中检查的 938 处仓内相对链接路径存在，未检查锚点、外链或本机忽略产物。
- 本次未启动 Godot 或真实嵌入窗口，未验证原生 Auto 退出清理、设备或用户操作。没有更新测试包。

### 2026-12-12 · 辅助横线改为十六分音符间隔

- 用户截图为左面、400% 小节高度。先前的正面 100% 截图使用合成谱，两图不能直接比较。未取得用户实际 v2 谱包，两颗 Note 的轨道与拍位仍待核实。

- 对照 `dynamaker-modified` 修正细辅助线节距：启用辅助线时，单面和平展的全宽横线按 `2/32 = 1/16` 小节绘制；原先单面用 `4/32 = 1/8`，平展则把每个 `1/32` 采样点都画成横线。整小节、整拍层级、关闭时只显示整小节线及更细的左尺短刻线保留。
- Godot Debug 构建通过；`--verify-stage-views`、`--verify-bar-guides`、`--verify-gestures`、`--verify-context`、`--verify-v3-authoring`、`--verify-hud` 均通过，断言单面及三面平展线位每两格对齐且无 32 分横线。[400% 左面](<../.tmp/stage-guides-16th/left.png>)、[400% 正面](<../.tmp/stage-guides-16th/center-full.png>)和[400% 平展](<../.tmp/stage-guides-16th/unfolded.png>)已复看。本轮未重跑 Shell 或嵌入窗口鼠标专项。

### 2026-12-12 · 按游戏几何铺开正面和侧面范围

- 纠正单面横坐标统一套用 `−0.3…5.3` 的错误。正面按游戏中心轨 `X=280+273.2×center` 映射，整屏可见 `−1.025…6.003`；左右侧面按游戏侧轨沿舞台高度的 `115px/单位` 映射到单面宽度，整屏可见 `−2.087…7.304`。推荐区仍为 `[0,5]`，可见区内推荐范围以外的坐标也保持可编辑。三面平展保留三条实际相对宽度与窄轨缝、共用对齐拍线和无小节数字。
- Godot Debug 构建通过。`--verify-stage-views`、`--verify-bar-guides`、`--verify-gestures`、`--verify-context`、`--verify-v3-authoring`、`--verify-hud` 均通过，检查三种单面的屏幕边缘位置投影、放置预览／提交／命中／拖动。Shell Debug 构建与无窗口回归通过，739 项 PASS；另通过结构门禁、双语站点检查、8 项网站测试和 `git diff --check`。
- 用合成谱生成[正面全尺寸](<../.tmp/stage-screen-range/center-full.png>)、[左侧面](<../.tmp/stage-screen-range/left.png>)、[右侧面](<../.tmp/stage-screen-range/right-off.png>)、[紧凑正面](<../.tmp/stage-screen-range/center-compact.png>)、[三面平展](<../.tmp/stage-screen-range/unfolded.png>)和[全特效](<../.tmp/stage-screen-range/effects.png>)独立截图并复看。本轮未重跑嵌入窗口的鼠标专项或重新打包。

### 2026-12-12 · 编辑舞台刻度与底部读数

- Godot 舞台 Debug 构建与 `--verify-stage-views`、`--verify-bar-guides`、`--verify-hud`、`--verify-gestures`、`--verify-context`、`--verify-v3-authoring` 通过。覆盖 100% 显示 1.6 小节、淡亮档对齐、缩小时减少细分、准确命中提交、标题卡在编辑面与全特效间换位。Shell 无窗口回归、结构门禁、双语站点检查和 8 项站点测试通过。Shell 仍有 5 项已有 `AVLN3001` 警告。
- 用合成谱渲染独立 Godot 舞台，复看[左面亮档](<../.tmp/stage-ruler-review/left.png>)、[紧凑中面淡档](<../.tmp/stage-ruler-review/center-compact.png>)、[右面关闭](<../.tmp/stage-ruler-review/right-off.png>)、[三面平展](<../.tmp/stage-ruler-review/unfolded.png>)和[全特效](<../.tmp/stage-ruler-review/effects.png>)。本轮未重跑嵌入窗口的全量鼠标专项，也未打包。

### 2026-12-12 · 单面铺宽与辅助小节线

- 舞台和 Shell Debug 构建通过，Shell 有 5 项已有 `AVLN3001` 警告。[Shell 无窗口回归](<../.tmp/workbench-single-rail-shell.log>)通过。Godot `--verify-stage-views`、`--verify-bar-guides` 通过，覆盖三种单面等宽、逆向命中、平展比例、原生方向键转发、淡亮档同拍位及缩小时的分度取舍。原生菜单、手势与 v3 编辑兼容探针也通过。
- [真实窗口专项](<../.tmp/workbench-single-rail-delivery.log>)通过，以实际键盘事件在 200% 高度的左面循环「淡 → 亮 → 关」。复看[左面亮档](<../.tmp/workbench-single-rail-delivery/12-left-guides-bright.png>)、[中面](<../.tmp/workbench-single-rail-delivery/01-center.png>)、[右面](<../.tmp/workbench-single-rail-delivery/02-right.png>)及[三面平展](<../.tmp/workbench-single-rail-delivery/03-unfolded.png>)。谱面、音频和原生窗口身份通过五视图专项断言。未出包，未跑全量桌面鼠标编辑流程。
- 双语教程检查、8 项站点测试及 `git diff --check` 通过。

### 2026-12-11 · 右键菜单、原音符材质与编辑面高度

- [Release 全仓回归](<../.tmp/workbench-feedback-release-final.log>)返回 `VERIFICATION PASS`，覆盖三端构建、核心、Shell、保存重开和发布门禁。双语教程已同步高度、倍率、比例和菜单入口，站点检查及 8 项测试通过。Shell 保留 5 项已有 `AVLN3001` 构造器警告。测试临时目录设在仓库外的 D 盘，避开 C 盘低剩余空间，同时满足发行构建隔离约束。
- [最终 Shell 无窗口回归](<../.tmp/workbench-feedback-shell-final.log>)通过，增加高度偏好保存／旧偏好默认值／非法值、组合框路由、Shift 滚轮每格四分之一小节，以及退役右键切面事件的覆盖。舞台栏默认高度由八小节改为四小节，100% 对应四小节，25%～400% 显示十六至一小节。
- [原生专项及兼容检查](<../.tmp/workbench-feedback-native-pass.log>)五个入口均退出 0，覆盖共享 NoteView shader 与遮罩、侧轨 115px／中轨 273.2px、平展 `575∶1366∶575` 位置跨度、缩放后预览／命中／提交一致、改高保留长条草稿、各缩放和 Effects 下每格 100px 的原滚轮换算、四项时间与倍率读数、负零和科学记数格式，以及右键鼠标／键盘和四边翻转。
- [Windows 五视图与高度专项](<../.tmp/workbench-feedback-views-final.log>)通过，复看了[真实材质和平展比例](<../.tmp/workbench-feedback-views-final/03-unfolded.png>)、[高度菜单](<../.tmp/workbench-feedback-views-final/09-bar-height-menu.png>)和[200% 高度](<../.tmp/workbench-feedback-views-final/10-bar-height-200.png>)。五视图、200% 高度、紧凑／展开底栏、浮动／停靠保持同一子 HWND、谱面代次、暂停位置及音频解码／重启计数。下拉展开期间沿用 Shell 原生窗口遮挡策略，收起后恢复舞台。
- [真实右键键鼠专项](<../.tmp/workbench-feedback-context-focus.log>)退出 0，悬停保持原轨／工具／谱面，Esc 关闭后空格可播放／暂停，切中文后重新右击并用 Tab＋Enter 选择 TAP。复看[英文](<../.tmp/workbench-feedback-context-focus/context-en.png>)和[中文](<../.tmp/workbench-feedback-context-focus/context-zh.png>)，四项读数计入 viewport stretch，缩小嵌入时仍约 16px。原测试会在菜单打开后激活 Shell、切语言后沿用旧菜单状态，已调整测试焦点序列。
- [最终五视图原生复验](<../.tmp/workbench-feedback-native-complete.log>)退出 0，无退出时纹理泄漏记录。测试中读取遮罩的临时 Variant 已显式释放。实际输入法、多屏／混合 DPI、长谱性能、全量全局鼠标编辑流程和听感验收仍未覆盖。

### 2026-12-11 · 五视图、共用拍尺与 Enter 提交

- 当前工作树从 `63dac3e` 开始，未重新打包或改变公开范围。[Release 全仓验证](<../.tmp/workbench-20261211-verification-final.log#L2241>) `VERIFICATION PASS`，覆盖三端构建、核心、v2／v3 保存重开、Shell 和发布门禁；Shell 有 5 项已有 Avalonia 构造器警告。双语教程的[站点检查及 8 项测试](<../.tmp/workbench-20261211-site.log>)通过。
- [原生五视图专项](<../.tmp/workbench-20261211-native-final.log>)退出 0：按原轨绘制和命中，三种单面共用固定八小节投影；平展不能创建、改宽、拆点、跨面拖或通过原生键删除；全特效验证 v3 的真实位置轨、无旧残影和精确时钟。还验释放最终坐标、失捕获、旧回执、已定头尾点跨视图恢复和几何预览等待／拒绝。[四项兼容原生探针](<../.tmp/workbench-20261211-compatibility.log>) `--verify-gestures`、`--verify-context`、`--verify-v3-authoring`、`--verify-auto` 均退出 0；这些兼容入口也会驱动旧独立对象装配，不能代替五视图测试。
- [Windows 实 HWND 专项](<../.tmp/workbench-20261211-desktop-final/desktop-results.txt>)退出 0：五项回执、直接选择、暂停位置和音频解码／重启计数保持不变，96／228 DIP 布局都保持嵌入，浮动／停靠不换进程和子 HWND。复看了[三面平展](<../.tmp/workbench-20261211-desktop-final/03-unfolded.png>)、[全特效](<../.tmp/workbench-20261211-desktop-final/04-effects.png>)、[视图选择菜单](<../.tmp/workbench-20261211-desktop-final/06-view-menu.png>)和[紧凑底栏](<../.tmp/workbench-20261211-desktop-final/07-timeline-compact.png>)。专项用临时合成谱包，未动用户谱面；窗口里的视图选择和改高由测试路由驱动，不是人工手势验收。
- [最终 Shell 无窗口回归](<../.tmp/workbench-20261211-shell-final.log>)通过 732 项，覆盖精确 `1/3` 小节拖动、捕获中断、节点越序、紧凑布局、v3 有符号锚点，以及对轨／属性的 Enter、Esc、下拉框、预编辑／按键重复、打开时的草稿保护。另走主窗口右侧 Scroll 字段的实际 Enter 路由，验证全特效下底栏仍能写谱、一次撤销，删除键不会落到原 Note。实际输入法、多屏／混合 DPI、长谱性能和手感仍需人工复看。

### 2026-12-10 · 游戏内外观用户验收

- 用户确认本 session 当日完成的游戏内外观改动均通过，包括选曲卡片与滚动过渡、菜单顶栏局部流光、首页和设置页视觉调整。此项记录用户确认，不替代各功能条目中注明的自动验证或未覆盖范围。

### 2026-12-10 · 菜单顶栏流光

- 复用的顶部斜纹与局部流光已接入首页、设置、选曲、商店／账号、校准和配色页；完整模式流动，减弱／关闭模式静止，失焦暂停。`dotnet build client/DynamiteUniverse.csproj --no-restore` 通过，0 警告、0 错误；`git diff --check` 通过。
- 检查时 Godot 编辑器已打开选曲页，未启动第二个实例；Godot 着色器解析、GPU像素及六页实机观感未验，需在当前编辑器刷新后查看。

### 2026-12-10 · 选曲展开、换位与滚动联动

- Windows Godot 4.7.1 Mono 隔离窗口 [逐帧选曲回归](<../.tmp/production-migration-qa/runs/20261210-124803-song-layout-d2d0529c/result.json>)通过：首次展开及完整收起后重开有中间高度，直接换曲时卡片保持高度并与相邻行同时滑动，最后一首随原生滚动渐进露出整张卡；覆盖键盘反向、收起回焦点及筛选。既有[曲库及试听窗口回归](<../.tmp/production-migration-qa/runs/20261210-124823-library-010f3397/player.log>)通过。未验 Android 真机手感。
- 客户端 Debug 构建零警告、零错误；核心测试、架构检查和 9 项菜单 QA 离线门禁通过。

### 2026-12-10 · 游戏设置强调色、弧轨回弹与返回键

- Windows `python -B tools/verify.py --no-restore` 返回 `VERIFICATION PASS`；游戏构建 0 警告、0 错误。核心回归覆盖弧轨两端阻力、只加行间距、回弹收敛、滚轮反馈及可见位置的逆变换。菜单 QA 离线门禁通过 9 项。
- [设置弧轨窗口专项](<../tools/client-menu-qa/README.md>)已通过 `--prepare-only`。检测到已有 Godot 编辑器窗口，未启动实帧专项或关闭该窗口；着色器像素、六页返回键观感和移动设备手感未验。

### 2026-12-09 · 舞台提示、右键菜单与下拉箭头

- 右键菜单默认在指针右下方 24px 打开，边缘翻转后仍留间隔，受限视口保持完整可见；放置时间、候选、错误、待提交及空间风险等整块提示统一移到舞台左上角，顺序不变。
- 全局 ComboBox 使用真实 `DropDownGlyph` 和 `:dropdownopen` 状态：展开绕中心旋转 180°、收起恢复，TransformOperations 过渡跟随标准 120ms／精简 60ms／最小 0ms。专项验证实际模板、开合目标角度和动态时长资源。
- Windows 全仓 `python -B tools/verify.py --no-restore` 返回 `VERIFICATION PASS`。Godot 无窗口 `--verify-context` 与 `--verify-gestures` 均退出 0，覆盖四边翻转、受限视口、菜单输入和既有放置手势；未启动可见窗口，位置与动画观感仍需用户复看。

### 2026-12-09 · v3 多匹配放置与零速边界

- 新 Note 放置现在按播放头由近及远列出真实拍点候选，ghost 显示序号，`Tab / Shift+Tab` 正反向循环；Tap、Hold 头／尾都验证提交与当前预览一致，原生 Tab 不会泄漏成 Shell 快捷键。超过 32 个根时回退到时间轴精确锚点，不构造超长候选列表。零速平台保留真实边界候选并显示连续区间提示，平台内其他拍点仍先 seek 再在线上放置；格式和 ingame 零速语义未改。框选及既有 Note retime 继续走唯一分支反查。
- Windows 全仓 `python -B tools/verify.py --no-restore` 返回 `VERIFICATION PASS`，包含结构、三端构建、核心／编辑器／Shell 等既有非图形门禁。Godot 4.7.1 Mono 无窗口 `--verify-v3-authoring`、`--verify-gestures`、`--verify-auto` 均退出 0；新增覆盖三根默认／循环、提交分支、Hold 头尾阶段、零速边界和控制器按键接线。未启动可见窗口，未验真实 HWND 手感、GPU 像素或出包。

### 2026-12-09 · v3 关键帧列表与 TIMING 对齐

- 右侧 v3「流速／位置」改为与 TIMING 一致的「事件标题＋新增 → 三列只读可选列表 → 选中帧参数区」，不再把每个列表单元格都做成输入框；整条轨一次应用、失败保留草稿和 stale 拦截不变。同步输入继续使用 `PropertyChanged`，专项先复现了延迟 `TextChanged` 在立即切页时丢失最后输入的问题，修正后通过。
- Windows 源码工作树 `dotnet build editor/shell/DynaMakerUv.Editor.Shell.csproj --no-restore` 为 0 错误、10 项已有警告；`--headless --v3-motion` 17 项通过，完整 `--headless` Shell 无窗口回归 677 项通过。未启动可见窗口，实际宽度、双语换行和手感仍需用户复看。

### 2026-12-09 · DynaMaker 内联关键帧与保存状态

Release 全仓 `python -B tools/verify.py --configuration Release --no-restore` 退出 0（[日志](../.tmp/v3-ui-save-final.log)）。Shell v3 专项验证进度弹层显示和完成后收起；核心及 Editor Release 全套验证取消在暂存/校验阶段不会改变包代次，原子提交开始后会等待完成。

### 2026-12-09 · v3 反向 Hold 条身修正

本体和制谱舞台 Debug 构建均为零警告、零错误；架构、Release 核心全套及制谱 `--v3-authoring` 通过。Godot 无窗口 [本体专项](../.tmp/v3-hold-client.log)验证 4 秒头到线、条长由 1 伸至 2 后收至 0，不画线外折返；[制谱专项](../.tmp/v3-hold-editor.log)验证静态、Auto 的 PATH 拾取对应同一可见条身。未启动可见窗口，请用开发版样谱复看。

### 2026-12-09 · 谱面 v3 本地运动与游玩

- [最终 Release 非图形全仓复验](../.tmp/v3-verify-final.log)：`python -B tools/verify.py --configuration Release --no-restore` 退出 0，游戏、舞台、Shell 均零构建错误；包含服务端拒绝发布 v3、制谱器拒绝会重塑节点运动的 PATH 拆点，以及既有 v2 与发布门禁测试。仓库外临时目录用于测试隔离。
- [原创样谱](chart-format-v3.md#数值工具与发布边界)的生成器 `--check` 逐字节通过；严格预检发现 1 个差分、34 个主判定并探测了 WAV。v3 Schema 和独立 JCS 摘要向量、冻结 v2.0／v2.1 向量通过。开发曲库 `res://` 走原有空音频字节 Digest 约定，与文件系统包结果不同，规则集 ID 相同。
- **真实 Godot 本体，无窗口：** [VFS 与渲染对象回归](../client/scripts/game/verification/V3MotionVisualVerification.cs)通过 `--verify-v3-motion-visuals`：验证本地来源限制、反向 Hold 的可见根、线外裁切、反向晚判、结算后不回卷复活、镜像和校准时间。真实游玩场景以 120 Hz 固定拍运行 2,976 帧，Auto 得 **34 Perfect / 0 Miss / 1,000,000**。另用 [Viewport 触点驱动](../tools/verification/v3_motion_game_driver.gd)在 13.025 秒按下右轨反向 Note（Perfect），14.425 秒按在横移 Tap 当时范围内、最终范围外（Great）；未注入其余 Note。日志分别为[对象](../.tmp/v3-native-client.log)、[Auto](../.tmp/v3-native-auto.log)、[触点](../.tmp/v3-native-touch.log)。
- **制谱器：** 文档 `--v3-authoring`、Shell `--headless --v3-motion`、Godot 舞台 `--headless -- --verify-v3-authoring` 均退出 0。覆盖版本保留、读写与撤销、剪贴板拒绝跨主版、位置轨输入校验、静态／Auto 裁切后的 PATH 拾取、原分支拖动与精确播放头放置。现有 `--verify-gestures` 和 `--verify-auto` 也复跑退出 0。
- 未启动可见窗口，未验 GPU 实际像素、真实触屏／HWND 手感、密集 v3 谱性能、Android 或生产数据库；未出包。v3 暂不进入 Public、商店、Storyboard 或视频导出。

<a id="editor-place-judgement"></a>

### 2026-12-04 · DynaMaker UV 放置过线回归

- Windows 源码工作树（`afe3874` 加当前未提交修改）。Release `python -B tools/verify.py --configuration Release --no-restore` 返回 `VERIFICATION PASS`；游戏、舞台和 Shell 构建零错误，Shell 仍有 10 项已有警告。没有制作测试包。
- Godot 4.7.1 Mono 无窗口 `--verify-gestures`、`--verify-context`、`--verify-auto` 均退出 0。[三轨 PLACE 回归](<../editor/scripts/stage/EditorPlacementVerification.cs#L31>)走真实滚轮处理：正向命中、倒滚无特效地恢复并复用原生池、再滚触发、暂停冻结、同代更新不复活本体。另验幽灵端点与条身分别过线、过线候选不提交、8／16 小节 Hold/Mixer、同代快照与放置回执。命令与倍率 tick 在同进程以实际 IPC 编码检查，不等同于实机管道时延测试。
- [PATH 与窄 Tap](<../editor/scripts/stage/EditorPathAndNarrowTapVerification.cs>)覆盖阶跃曲线、左右／中轨实际条身、裁切、不同 Scroll 的 Auto 投影及 Z 精确插点。[Shell](<../editor/shell/StageBoundaryVerification.cs>)验证选区迟到与多选拖动的成员不串；[seek 队列](<../editor/shell/StageCommandOutboxVerification.cs>)和[倍率](<../editor/shell/PreviewClockVerification.cs>)验证拖动去重、顺序屏障及旧 tick 不回写新倍率。Core 覆盖 PAN 首尾往返，音频模型核对无位移不重启。本轮未验真实 HWND 鼠标手感、GPU 帧率、混音听感或混合 DPI。

### 2026-12-04 · DynaMaker UV 跨屏放置与提交

- Windows 源码工作树（`afe3874` 加本轮改动），不是 11 月 12 日测试包。最初 Debug 整仓检查在 Shell 输出被正在运行的编辑器占用时中止，未强关用户进程；之后两个 Debug 编辑器项目构建均通过。Release `python -B tools/verify.py --configuration Release --no-restore` 返回 `VERIFICATION PASS`，各项目零构建错误，Shell 仍有既有警告。
- Godot 4.7.1 Mono 无窗口 `--verify-gestures`、`--verify-context` 和 `--verify-auto` 均退出 0。[跨屏手势回归](<../editor/scripts/stage/EditorPlacementVerification.cs>)在三轨各验证 8／16 小节 Hold/Mixer：定头松手后滚轮可用、正反滚动尾点更新、头离屏而条身仍在、相同节点复用、非法点击不丢头、尚未确认的预览不消失、拒绝后恢复草稿。另验定头后改变 Z 状态不改头拍。
- [Shell 无窗口用例](<../editor/shell/StageBoundaryVerification.cs#L116-L138>)用新版消息提交 `3/8` 到 `16+1/3`，核对 Shell 网格不二次吸附、重复消息不加历史、非法尾不改文档、一次撤销恢复整条。回归是对象/文档层证据；未运行真实嵌入窗口压测，未测鼠标输入到出画的延迟、实机滚轮手感或混合 DPI，不出包。

<a id="storyboard-wiring-verification"></a>

### 2026-12-03 · 独立 Storyboard 编辑器开工前全链路复验

覆盖判定和缺口见[功能接线矩阵](<storyboard-wiring-audit.md>)。本节仅记录当前工作树的执行结果，不代替设备或发行验收。

- [最终全仓非图形日志](<../.tmp/sb-wiring-verified.log#L2130>)（空间充足、仓库外的临时盘）：`python -B tools/verify.py --no-restore` 退出 0。只读 CLI 冒烟通过；重建[Prism／Motion／Fragment](<../.tmp/sb-wiring-packs-5ef7d3a5/>)共 10 个差分，逐一 `Valid`。源稿声明 `.jpg` 素材修前错误通过，修后在第 2 行声明处报 `UVSB031`；绑定预览测试含大小写不同的差分、零对象替换底、坏 PNG 头、拍时钟及过音频结尾的视频。
- [真实作者样片](<../.tmp/sb-wiring-editor-preview.log>)从空目录生成 Type、Sweep、Lumen、Chromatic，再通过公开的 `OpenBoundPreview` 入口采样；Python 32/32。Clang／托管[正式绑定产物](<../.tmp/sdk-audit-parity-20261203-1524/>)的 725 个播放样点及 8 个非脚本文件一致；文字正文对等与原生 worker 传输／取消／拒绝用例通过。共享粒子专项在修复前分两次得到 13 个失败断言，修复后 `--storyboard-only` 全部通过，覆盖图与有效 ID／错误定位边界。
- 完整复跑有两个环境前提：录制快照测试所在卷至少保留 64 MiB 安全余量，发行工具暂存必须在仓库外。一次[系统临时盘只剩 60 MiB](<../.tmp/sb-wiring-final-verify.log#L1571>)，一次[暂存错放在仓库内](<../.tmp/sb-wiring-final-d-verify.log#L2038-L2045>)，两次均被原有门禁拦下；未放宽阈值或跳过测试。
- [DynaMaker 四项定向日志](<../.tmp/storyboard-bindings-6c6601737d3143d7987127548df1e601/>)：`--author-intent`、`--writer-recovery`、`--author-recovery`、`--video-export-snapshot` 均退出 0。实际 Windows 保存和强杀恢复；不是录制演出视频，也不是 UI 手势验收。
- [Windows 真实帧证据](<../.tmp/sampler-chain-gates-1203final/>)：82 个活动项，对照强制直绘（0 个实例批次）和 2 个实例批次。测试包含独立的已知颜色／裁切检查和两条路径的区域比较；同一时刻、倒跳、暂停期间回收闲置纹理均保住冻结画面，结束后恢复判定线。保存为 Reduced、Off 或禁用演出均不挂载；GL Compatibility 回到原生背景且仍用保存的 Dim。+300 ms 校准时判定读数 `.55/.80`，序列按媒体 `.25/.50` 分别为红／绿，关闭 HUD 覆盖不隐藏演出。已挂载的晚段 PNG 随后不可读时，[延迟失败回归](<../.tmp/sampler-chain-gates-1203final/missing/console.log>)验证撤回替换底、恢复 HUD。复跑入口：[绘制与门禁](<../tools/storyboard-demo/check_draw_chain.py>)。
- **本机视频、驻留：** Godot 4.7.1 Mono／Vulkan Forward Mobile，RTX 4060 Laptop。[H.264 720p30](<../.tmp/sampler-chain-video-1203final/>)、[H.265 1080p60 与 AV1 720p30](<../.tmp/sampler-chain-video-other-1203/>)均验证底色→视频→透明 PNG 合成和倒跳。两秒实时窗分别提交 60／109／60 帧，视频不可用 tick 为 0；这不等于逐帧零跳过或全曲性能达标。[两档驻留与原生 HUD](<../.tmp/sampler-chain-residency-1203/>)复跑通过。未测其他系统／GPU、移动设备、长时间热稳或公开包；未运行远端 CI、未创建 Git 提交。

### 2026-12-03 · `5827e04` 作者工具审查修复复验

- **本机非图形：** [全仓验证](<../.tmp/5827-verify-final.utf8.log>) `python -B tools/verify.py --no-restore` 退出 0。独立的[样片生成与采样](<../.tmp/5827-authoring-final.utf8.log>)从空目录重建 Type、Sweep、Lumen、Chromatic，全部通过；Python 文字测试 32/32。五幕 Chromatic 演出到 31 秒，最后一个音符在 31 秒前，音频 32 秒。PNG 超过 16 MiB 会在烘焙时拒绝并回滚，不等到放进场景才报错。
- **作者 SDK：** [文字对等回归](<../tools/storyboard-sdk-cpp/tests/check_text_parity.py>)在两个烘焙目录使用相同 PNG，真实运行 C# 和 C++ 产物、比较 ID／组生命周期／采样并搬移作者根目录；CMake 原生文字样例构建通过。Clang 传输／语义回归通过；常规双语言样例 725 个播放采样一致，8 个非脚本文件逐字节相同。新[独立 CI 作业](<../.github/workflows/product-verification.yml>)已配置，本机运行不代表远端 CI 已通过。
- **实际渲染：** [像素脚本](<../tools/storyboard-demo/check_dim_pixels.py>)在 Windows、Godot Mono 4.7.1、Vulkan Forward Mobile／RTX 4060 Laptop 上，从隔离用户目录加载正式游玩场景。稳态 Dim 0／50／100 的加色块 RGB 为 `(160,144,128)`／`(80,72,64)`／`(0,0,0)`，同一判定线均为 `(29,30,32)`；入场半途的替换底和加色块在 100% 下也为纯黑。[帧图及日志](<../.tmp/review-5827-dim-final/>)保留于本机。无窗口 HUD、Storyboard HUD、背景层级三项通过。窗口进程正常退出，仍有既有的 2 个 ObjectDB 实例未释放提示；未测移动端、未出发行包、不是用户实机验收。

### 2026-12-03 · 字芯材质与可变字体轴

- [全仓非图形验证](<../.tmp/chromatic-full-verify.log>) `python -B tools/verify.py --no-restore` 退出 0；可选文字套件 25 项通过，覆盖多色标／方向像素、内描边内外覆盖、PNG 适配与边界、内置纹理的确定性、字体轴同步和失败清理。显式将 `wght=400` 用于静态字体时，托管 CLI 报行、片段、字体、轴，并且不发布目标目录。
- [Chromatic Type Lab 复跑](<../tools/storyboard-text/README.md#chromatic-type-lab-复跑>)：实际 Orbitron variable 以 400／650／900 出三种字重；思源黑体中文另测 `650.25`，字墨有变化且固定 advance 未变，恢复默认得到相同 PNG。新五幕谱包通过 `check-pack` 及共享采样，C# 绑定包与 C++ 附件的 42 张 PNG 逐字节一致，旧七幕的 51 张 PNG 亦逐字节不变。[对照图](<../tmp_shots/chromatic-type-lab/Chromatic-Type-Lab.png>)由交付纹理离线拼成，不是游戏截图或录屏；本轮未启动 Godot、未做真机验收。

### 2026-12-03 · 富文本作者工具与七幕实录（Windows）

- [全仓非图形验证](<../.tmp/typography-integrated-verify.log>) `python -B tools/verify.py --no-restore` 退出 0；其后包含 PNG 尺寸核对的最终托管适配重新生成谱包，七幕专项采样再通过。
- [作者端栅格回归](<../tools/storyboard-text/test_bake.py>) 11 项通过，覆盖真实字体混排、字距、连字边界、前后及独立层、渐变坐标、像素复验和输出上限；命令行也用显式指定的不同字体跑通。C++20 适配经 GCC／Clang 严格警告构建，真实 C++ 附件与 C# 绑定包的 51 张 PNG 逐字节一致（不是两份整场脚本等价）。[演出集成采样](<../tools/core-tests/Storyboard/StoryboardTypographyTests.cs>)核对七幕的独立透明度、绘制顺序、倒跳和半开区间，包不含原字体或中间清单。
- **实际窗口录制**：[Lumen Type Foundry](<../tmp_shots/lumen-type-foundry/Lumen-Type-Foundry.mp4>)用原创曲谱与合成音频、Godot Mono／Vulkan Forward Mobile、Auto、背景 Dim 50%，1920×1080／60 FPS，38.9 秒（2,334 帧），立体声；通过完整解码。预检活动峰值 13 槽／1,750,528 B；[录制账本](<../tmp_shots/lumen-type-foundry/capture.log>)记到 51 次贴图上传、0 资源缺帧，退出有 2 个 ObjectDB 未释放警告。固定帧录制不是实时 FPS、物理显存、移动端或用户验收。未使用参考曲或素材，未导出产品包。

### 2026-12-01 · Storyboard 作者工具与背景压暗（Windows）

- [全仓非图形验证](<../.tmp/storyboard-authoring-verify.log>) `python -B tools/verify.py --no-restore` 退出 0；客户端、Godot 制谱舞台与 Shell 构建 0 错误。发布辅助回归使用夹具，未导出发行包。
- [SDK 核心用例](<../tools/core-tests/Storyboard/StoryboardSdkTests.cs>)及 C++ 作者／传输回归通过。Clang 和 GCC 的[双语言对照](<../tools/storyboard-sdk-cpp/examples/run_parity.py>)分别比较 725 个共享采样时刻及 8 个相同的非脚本文件，覆盖精确锚点、同刻独立身份、重复格、乱序序列；拒绝非法格号、越界与超限。不要求 C# 与 C++ 的 UVSB 字节相同。
- [Type Study 与 Sweep Study](<../tools/core-tests/Storyboard/StoryboardAuthorSampleTests.cs>)通过 `--storyboard-author-samples`；同一录音位置倒跳重现文字裁口与灯光，文字出现区间和逐词切换边界正确，连续填色两侧裁口互补。Type Study 的五张 PNG 已本地解码核对，`check-pack` 无诊断，预检峰值 2 个纹理槽、192,000 字节；不把估算当作实测显存或整首歌词预算。
- [Godot 无窗口 HUD 场景](<../client/scenes/verification/gameplay_hud.tscn>)报告 `GAMEPLAY_BACKGROUND_DIM_NATIVE`、`STORYBOARD_HUD_NATIVE`、`GAMEPLAY_HUD_NATIVE` 通过，核对 0／50／100%、背景和视频下层以及音符／判定线／HUD 上层，含回退。这一项不覆盖 GPU 像素。
- **用户要求录制后的窗口补验**：Windows Godot 4.7.1 Mono／Vulkan Forward Mobile（RTX 4060 Laptop），隔离用户配置，用正式游玩场景、Auto 与固定录制帧率采集原创 Type Study 和 Switchyard。[演示剪辑](<../tmp_shots/storyboard-authoring-20261201/UV-Storyboard-Authoring-Demo.mp4>)为 1920×1080／60 FPS、29.47 秒、H.264／立体声 AAC，通过完整解码。Dim 同帧对照中，背景像素 RGB 从 `(16,33,54)` 降为 `(8,16,26)` 与 `(0,0,0)`，判定线、音符、特效和 HUD 可见。四次均完整写出录像；片段结束退出时记录了 2 个 ObjectDB 实例未释放的警告。未测实时性能、Android、发行包或用户实机验收。

### 2026-11-30 · 工具目录整理（Windows）

- [全仓非图形验证](<../.tmp/tools-cleanup-verify.log>) `python -B tools/verify.py --no-restore` 退出 0；包含旧谱统计 5 项和 Storyboard profile 5 项，APK/Windows 发布辅助回归只用合成夹具，不出候选包。发布测试减少的 2 项仅对应退役的旧谱打包和分段下载脚本。
- [工具索引与档案](<../tools/README.md>)已核对本地链接、标题锚点和现行调用方；剔除[退役文件](<../tools/docs/retired-tools.md>)后未发现悬空现行引用。历史归档不改；没有打开 Godot 窗口、实际录制、重生成公开资产、读受控语料或部署。

### 2026-11-30 · ZIP 预检、Storyboard 帧表与启动器（Windows）

- [Windows 全仓非图形验证](<../.tmp/review-batch-5-final-verify.log>) `python -B tools/verify.py --no-restore` 退出 0，含新增启动器 6 项和共享 ZIP 安装回归。H2/H4 暂缓项见[交接](<handoff.md#待决策暂缓与静态疑点>)，未改相关实现。
- [ZIP 回归](<../.tmp/review-batch-5-zip-tests.log#L32-L40>)在 Windows／.NET 10 验证普通 ZIP（含最大长度注释）、单盘 ZIP64 与 1,024 项可正常提取；1,025 项、零项、声明与实际数量不符、目录字段越界或预检取消时不创建提取目录。没有改变解压大小预算或安装协议。单独的 net9.0 探针可编译，本机未装独立 .NET 9 运行时，[未运行 .NET 9 专项](<../.tmp/review-batch-5-net9/verify.log>)。
- [Storyboard 隔离 Release 测试](<../.tmp/m7-core-tests/storyboard-tests.log>)通过。96 次放置同一个 1,024 帧序列只保留一份帧表，并仍生成 98,304 个精确纹理使用区间；验证不同绑定不混用、各实例的播放锚点／绘制 ID／顺序不变。未做画面、GPU 或设备性能验收。
- [Windows 启动器合成用例](<../tools/editor-release/test_launcher.py>) 6 项通过。覆盖无日志环境、目录或文件打不开、实际写入故障、运行时优先级和真实 Win32 进程错误。原生 GUI 目标用 MinGW x64 搭配发布脚本参数编译通过；测试不弹窗，未验证真实发行包、无 .NET 干净机器或 MSVC 工具链。

### 2026-11-30 · Mixer 时长、Smooth 路径与同名录音（Windows）

- [Windows 全仓非图形验证](<../.tmp/review-batch-4-final-verify.log>)退出 0，最终客户端构建 0 警告、0 错误。核心测试覆盖相同文件名、大小和时间戳仍能识别差异，以及录音路径在解码回调中被替换时校验、PCM 和 Digest 仍来自同一份字节。
- [隔离 Release 核心回归](<../.tmp/review-batch-4-isolated-core/verify.log>)通过：Mixer 的音频边界校验跨 BPM、覆盖不对齐的尾、50 ms 容差及合成超长路径；没有新增判定硬上限，极端长谱在游玩仍会展开。Smooth 的采样数值、接触边界、Digest 和 Mixer 实际判定回放与旧版一致；合成 16,384 段路径专项的 5 次中位数构造约 397 → 11 ms，校验约 2,255 → 6 ms。数字不代表整首加载或实机帧率。
- [无窗口选曲旧版反证](<../.tmp/production-migration-qa/runs/20261130-225144-song-load-a7229aba/result.json>)：同路径且等大小的合成 WAV 被替换后，重新展开选中差分仍试听旧 PCM，功能断言失败。修复后 [Reduced](<../.tmp/production-migration-qa/runs/20261130-230125-song-load-0c7ee8bc/result.json>) 和 [Full](<../.tmp/production-migration-qa/runs/20261130-230141-song-load-c5304086/result.json>) 均通过：已准备的试听不变，重选拿到新 PCM，再次替换文件后 START 仍把准备好的 PCM 交给游玩播放器。无窗口游玩使用回退时钟，不输出游戏录音；未做设备听感、其他编码格式或发布包复验。测试运行在独立 `user://`，不读取受控曲库。

### 2026-11-30 · 制谱数据完整性、早判显示与工具门禁（Windows）

- [全仓非图形验证](<../.tmp/review-batch-3-final-verify.log>) `python -B tools/verify.py --no-restore` 退出 0。编辑器合成夹具验证了合作写入在读盘期间被排除、外部程序临时替换又还原时，实际读入的 meta／谱面／Storyboard 索引不能混进旧基线；[失败的包设置](<../tools/chart-editor-tests/Documents/EditorRecoveryTests.cs#L277-L313>)保留旧导入代，恢复时仍取已保护的 WAV。未做真实断电或外部程序锁定验收。
- [早判 Godot 无窗口回归](<../.tmp/review-batch-3-red-e74b0482/early-views.log>)在修复前因 Tap 重生退出 1；[修复后](<../.tmp/review-batch-3-native-0d345dd2/early-views.log>)退出 0，两种落速路径均验证 Tap 不重生、Hold 本体唯一且连线仍正常生成。两份 BLEED 着色器哈希一致，负坐标平方改为乘法；未做真实 GPU 像素对比。调试跳转的本机／在线资格用纯 C# 回归核对，未在发布包上演练 F12。
- 谱面统计 4 项回归通过：不默认输出、不覆盖摘要或已有文件，只写仓库外或忽略的本地目录；仅使用合成输入。谱面 CLI 自测通过，WAV 采用生产共享探测器，RIFF 报错和音频长度一致。未碰受控原始数据、未开可见窗口、未出包或改其他平台。

### 2026-11-30 · 游玩自然收尾、写盘重试与选曲修复（Windows）

- [全仓非图形验证](<../.tmp/review-batch-2-verify.log>) `python -B tools/verify.py --no-restore` 退出 0，客户端构建 0 警告、0 错误。[尾段核心回归](<../tools/core-tests/Gameplay/GameplayEndConditionTests.cs>)覆盖音频、Storyboard、谱末 +2 秒各自最后结束，EOF 位置归零、校准、静音 Tap／Hold／Mixer 及固定帧回退；附带 SDK／视频容器用例验证允许超出录音范围的无声片段、仍拒绝源片越界。[BEST 持久化回归](<../tools/core-tests/IO/ScoreFilePersistenceTests.cs>)覆盖临时失败、重试耗尽后较低分重新触发，及损坏原件逐字节备份。
- 最终客户端的 Godot 无窗口选曲 [Reduced](<../.tmp/production-migration-qa/runs/20261130-220513-song-load-3182081c/result.json>)／[Full](<../.tmp/production-migration-qa/runs/20261130-220525-song-load-76e6ef18/result.json>)均通过：卡片折叠不影响 START 就绪，不擅自试听；Full 动效收完恢复普通歌曲行。[HUD 原生节点](<../.tmp/review-batch-2-native-094736ee/gameplay_hud.log>)和[演出驻留](<../.tmp/review-batch-2-native-094736ee/storyboard_residency.log>)也通过；后者用模拟 EOF 驱动实际 Godot 演出画布，验证录音末尾之后的 8 张纹理、演出半开末端与跳回。没有可见窗口、真实音频设备 EOF 和暂停听感测试、GPU 视频像素验收、出包或其他平台验证。

### 2026-11-30 · 仓库审查首批修复（Windows）

- [全仓非图形验证](<../.tmp/review-batch-1-verify.log>) `python -B tools/verify.py --no-restore` 退出 0，游戏、原生舞台和 Shell 构建均 0 错误。统一检查现包含 [chart-tool 自测](<../tools/chart-tool/Program.cs#L220-L284>)：合成包有差分失败、包级冲突时，审核和转换都返回失败、保留诊断且不写目标；有效谱包仍可转换、严格验证并计算 Digest。
- [菜单 QA 离线回归](<../tools/client-menu-qa/test_run.py#L85-L116>) 9 项通过，覆盖录像头有效但客户端失败、无窗口专用日志例外和商店请求序列。Shell 无窗口验证[谱师署名](<../editor/shell/PackageSettingsVerification.cs#L174-L212>)与[冒烟夹具隔离](<../editor/shell/Verification.cs#L707-L733>)通过。没有启动 Godot 或可见编辑器、没有出包或测其他平台；不据此追认历史窗口 QA 的 `PASS`。

### 2026-11-30 · 重复校准不累加偏移

- Windows [核心回归](<../tools/core-tests/Ui/CalibrationStatsTests.cs#L101-L120>)先在旧公式下验证三项新增断言失败（重复早按、重复晚按、已有偏移但原始样本无偏差），修正后 `python -B tools/verify.py --no-restore` 退出 0，游戏构建 0 错误。未启动游戏、未做设备试打或 Android 回归；已有校准设置不迁移。

### 2026-11-30 · UVSB 粒子收尾与 AFTERLIGHT 展示

- [粒子图和力场核心回归](<../tools/core-tests/Storyboard/StoryboardParticleGraphTests.cs>)通过：多级分支、死亡接点、速度继承、延迟、乱序 seek、素材尾段、预算、无效公式与环检测。Windows Clang 和 GCC 的[双 SDK 对照](<../tools/storyboard-sdk-cpp/examples/run_parity.py>)各匹配 707 个采样时刻与 8 个非脚本文件，重建后的 worker v3 协议回归和[全仓非图形验证](<../.tmp/afterlight-particles/repository-verify.log>)通过。
- [AFTERLIGHT 样片](<../tools/storyboard-demo/particles/README.md>)通过独立采样探针的 2,160 帧和 8 个倒序时点。使用 Godot 4.7.1 Mono／Vulkan Forward Mobile 的实际 Storyboard 画布，在 RTX 4060 Laptop GPU 上以固定媒体时刻录制[36 秒、1080p60、H.264＋立体声 AAC](<../.tmp/afterlight-particles/AFTERLIGHT - UVSB Particle Studies 1080p60.mp4>)，原生录制无 shader 错误；[视频检查](<../.tmp/afterlight-particles/AFTERLIGHT - UVSB Particle Studies 1080p60-verification.json>)核对解码、时间戳、帧数和八帧内容。旋转前后两个裁口检查点均检测到发光，未检测到洋红邻格串色。演示用独立画布，预载素材并按游戏方式裁切，不是整局游戏或低端设备性能验收。

### 2026-11-30 · UVSB 二维粒子发射器 v1 第一切片

- [核心测试](<../tools/core-tests/Storyboard/StoryboardEmitterTests.cs>)通过：双时钟、半开出生和存活边界、变速、重力／风／近零线性阻力、生命周期曲线、乱序采样、绘制顺序、纹理存活尾段、跨发射器并发预算与长时低密度调度。文档的[无素材样例](<storyboard-script-spec.md#26-v1-二维粒子发射器>)通过 CLI `check`。
- [Clang 与 GCC 的双语言回归及 v3 协议](<../.tmp/uvsb-emitter-parity-final.log>)通过：各匹配 C#／C++ UVSB 的 691 个共享采样时刻及 7 个非脚本交付文件，包括仅由粒子引用的 PNG。[全仓非图形验证](<../.tmp/uvsb-emitter-v1-final-verify.log>)通过。没有启动 Godot 验收画面或测量 GPU 帧率；并发保护值不是帧率承诺。

### 2026-11-29 · C++ 直接生成 UVSB

- Windows Clang 与 GCC 的[双语言回归](<../.tmp/storyboard-cpp-v3-final-parity.log>)通过：两份独立写出的 UVSB 经共享编译/采样核对 **679 个时刻**，并比较纹理使用、底色、视频和绑定；其余六个交付文件逐字节相同。未使用的裁口及其独占 PNG 不交付。不是 GPU 像素对照。
- [Clang v3 协议回归](<../.tmp/storyboard-cpp-v3-clang.log#L79-L85>)与 [GCC v3 协议回归](<../.tmp/storyboard-cpp-v3-gcc.log>)通过：保持合法的 CRLF、制表符和 Unicode 源码字节，拒绝未注册或路径不符的素材，保留坏帧、超时、取消、交付回滚和超过 4 MiB 的单文件覆盖。[全仓非图形验证](<../.tmp/storyboard-cpp-v3-verify.log>)通过。旧 worker 重编，现有 UVSB 版本、绑定与播放器不变。
- 用原 SEV-26 配方生成[完整单文件 UVSB](<../.tmp/sev26/compiled-single-v3/part000/scene.uvsb>)，11,123,542 字节；附件预检和 CLI `check` 通过。赛事素材仍在本地忽略目录；本轮没有启动 Godot、重录或声称游戏实机验证。

### 2026-11-29 · Storyboard 区间硬切、帧相位与大型单文件（当时使用 v2 worker）

- [轨道测试](<../tools/core-tests/Storyboard/StoryboardTrackSegmentTests.cs>)对照同刻硬切左右、区间空档、局部缓动、跨 BPM、倒拖与 `blend` 变更时序列不断相位。[序列时钟测试](<../tools/core-tests/Storyboard/StoryboardSequencePhaseTests.cs>)对照整数旧序列、分数帧边界、循环/末帧保持、片段重复、精确舍入及采样和驻留窗口一致性。`python -B tools/verify.py --no-restore` 和 Storyboard 核心专项均通过；客户端及 Godot 编辑器构建 0 错误。
- Windows Clang 生成的 C++ / C# 绑定演出 [UVSB](<../.tmp/cpp-storyboard-track-final/cpp-out/storyboard/scene.uvsb>)与其余 6 个文件逐字节相同。C++ worker 协议 v2 的 64 KiB UTF-8 分块传输验证了大于 4 MiB、12,010 键的单份输出和坏帧／超时／取消。C# SDK 与普通本地读入也验证了大于 2 MiB、12,010 键。旧 v1 worker 要重新编译；普通 UVSB 旧脚本不需要改。仅移除字节和语法节点总上限，重复／编译工作限制保持，未新增分片合同。
- 原 [SEV-26 本地配方全曲](<../.tmp/sev26/README.md>)经现有 C++ SDK 与预检生成[一份 UVSB](<../.tmp/sev26/compiled-single-sdk/part000/scene.uvsb>)（11,123,542 字节，218,018 个语法节点、170,811 个关键帧）；单次 Windows 离线全链路约 15.7 秒，含 C++ worker 编译、素材处理和预检，不是游戏加载耗时。保留之前的录制近似，未重录、未启动 Godot，不作为实时纹理或游玩验收；赛事媒体留在本地忽略目录。

### 2026-11-29 · Omega ProtocoL 全曲本地转录

- [本地作者样例](<../tools/storyboard-sdk-cpp/examples/omega-protocol/README.md>)从官方赛事包准备素材，保留原音频，以原创三轨练习谱承载，不转录 7K 玩法。C++ 用现有 SDK 生成，Clang/GCC 的 [74 个产物逐字节一致](<../.tmp/omega-protocol/final-verification.log#L1-L3>)；由另一新目录从官方输入复跑同一脚本哈希。[绑定预检](<../.tmp/omega-protocol/check-pack.json#L5-L20>)无诊断：估计活动纹理峰值 7 槽、52.8 MiB，两种峰值出现在不同时刻。
- [共享采样断言](<../.tmp/omega-protocol/final-verification.log#L4-L6>) 124/124，通过逐毫秒全曲扫描及翻转枢轴、序列相位、循环硬切、顺序、淡入淡出重点核对；181 个原本应该可见的对象均出现。未启动 Godot、未做像素或实机验收，赛事素材和产物只在受控本地忽略目录。

### 2026-11-29 · Storyboard C++ 作者 SDK

- Windows [Clang 22.1.7](<../.tmp/storyboard-cpp-evidence/final-clang.log#L35>) 与 [GCC 16.1](<../.tmp/storyboard-cpp-evidence/final-gcc.log#L35>) 各跑一次独立 C++ 与 C# 生成器；绑定索引、脚本、PNG、原始 MP4、谱面和音频等七个生成文件逐字节一致。夹具含两种时钟、片段、裁切、路径、缓动、HUD、视频和共享的音符／节拍查询及 RNG。CMake/Ninja 样例目标亦构建成功。未启动 Godot、未验证实际画面。
- [进程与作者错误回归](<../.tmp/storyboard-cpp-evidence/transport-final.log>)覆盖版本和帧错误、无效 UTF-8、超长输入、非法素材、输出后崩溃、超时、真实控制台取消、宽位有理时间和捕获异常时不交付部分产物。[全仓非图形验证](<../.tmp/storyboard-cpp-evidence/verify.log#L1997>)通过。Ubuntu 22.04 WSL 的 GCC 11 通过头文件、样例编译和 mock host 测试；完整托管／原生互通只在 Windows 验证。这个入口运行受信本地原生 worker，不提供 WASM 沙箱；未试 MSVC 端到端。

### 2026-11-29 · Storyboard 原生游玩界面覆盖

- [完整非图形验证](<../.tmp/storyboard-hud-native/verify.log#L2004>)和 [Storyboard 核心专项](<../tools/core-tests/Storyboard/StoryboardHudTests.cs>)通过；包括六目标、半开窗口与跳转、跨 BPM 和混合时钟相交、过渡缓动、玩家偏好独立保存及无目标的旧演出。用 [Switchyard `--hud`](<../tools/storyboard-sdk-demo/README.md#试用原生游玩界面轨道>)生成的独立谱包经既有索引通过 UVSB `check-pack`，估算仍为 2 张活动纹理槽。
- Windows Godot 4.7.1 Mono [无窗口原生断言](<../.tmp/storyboard-hud-native/native-final.log>)通过，核对真实 HUD 节点、BLEED shader 参数、三线物理位置与 Mirror、原生暂停、半开边界和还原。固定 120 FPS 下，同一个 Switchyard 差分各跑 900 帧，[允许覆盖](<../.tmp/storyboard-hud-native/hud-on/trace.jsonl>)与[关闭覆盖](<../.tmp/storyboard-hud-native/hud-off/trace.jsonl>)的时刻、音符、判定和成绩记录逐字节相同。无窗口测试不等于实机画面或玩家目测；未接入录制，也未更改发布、商店或谱包格式。

### 2026-11-29 · Storyboard C# SDK 视频素材

- [完整非图形验证](<../.tmp/sdk-video-bound-smoke/verify.log>)通过；原有 Switchyard 纯 PNG 样例实际生成，CLI 仍判为 `Valid`。[SDK 回归](<../tools/core-tests/Storyboard/StoryboardSdkTests.cs>)覆盖 `video-asset` 和 `video` 写出、剪段重叠与源／歌曲越界、外来句柄与 ID 冲突、素材快照、未使用素材、64 素材／512 剪段上限及取消。带差分绑定的交付仍使用 `storyboard/index.json`，验证 `meta.json` 原样保留。
- [独立样片验证](<../.tmp/sdk-video-bound-smoke/Program.cs>)用 H.264／HEVC／AV1 各一份 720p30 与 1080p60 的原创素材运行 SDK。六份生成包都经共享 `CheckPack` 验证；注册后改写工程源文件，导出 MP4 的 SHA-256 仍与原快照一致。本轮未启动 Godot，未验证画面，也未改播放渠道或 DynaMaker 录制。

### 2026-11-29 · Storyboard OCR 修复

- [完整非图形验证](<../.tmp/storyboard-evidence/ocr-fixes-verify.log>)和 40 项 Storyboard Python 工具测试通过。新增回归覆盖媒体时钟精确帧边界、提前关闭的动画裁切、异步视频预检、MP4 显示几何、CLI 无效 Unicode JSON、共享坏音频和 16 MiB 上传警告；SDK 在 Windows 验证了异步回调和嵌套失败不交付、序列化上限、真实 8.3 短名及锁文件清理。Unix 专有分支本轮未实跑。
- Windows Vulkan 128 MiB 档复跑六个 720p30／1080p60 样片。同一源时刻的 GPU 回读相等，新增测试覆盖 100 ms PNG 在预取阶段让视频释放预算、视频不逐出当前图片、上传围栏、以及用模拟卡顿检查限频追帧策略。实时门槛要求双端可见、2 秒内至少提交源帧数的 75%，且不可见 tick 不多于 4；这是冒烟门槛，不是显示帧率保证。详见[实时和固定时钟日志](<../.tmp/storyboard-evidence/ocr-fixes-vulkan/>)。未接 DynaMaker 录制、移动或发版，也未加 MP4 文件身份锁定。

### 2026-11-28 · Storyboard Windows 本地 MP4

- 原创 [Video Frame Study 生成与复跑命令](<../tools/storyboard-demo/README.md#windows-mp4-video-fixture>)：H.264／HEVC／AV1，各 720p30 与 1080p60。六个严格 v2 差分都通过 CLI；[核心回归](<../tools/core-tests/Storyboard/StoryboardVideoContractTests.cs>)覆盖 60 FPS 上限、CFR／重排、音轨拒绝、片段重叠、越界与视频独立降级。[完整非图形验证](<../.tmp/storyboard-evidence/storyboard-video-verify-final.log>)同时覆盖现有游戏、制谱器和工具链。
- Windows 11、Godot 4.7.1 Mono、Vulkan Mobile、RTX 4060 Laptop、FFmpeg 8.1.1，128 MiB 档。六个原生对象用例读取真实 GPU 纹理，逐步播放、暂停、倒跳和另一剪段在同一源时刻的 SHA-256 相等；验证预算不足、无 FFmpeg 仍显示 PNG，以及停止后的 GPU／worker 退役。各个人工倒跳在本机约 140–280 ms。 [H.264 1080p60](<../.tmp/storyboard-evidence/video-final-vulkan/video-h264-1080p60-fixed.log>) · [HEVC 1080p60](<../.tmp/storyboard-evidence/video-final-vulkan/video-h265-1080p60-fixed.log>) · [AV1 1080p60](<../.tmp/storyboard-evidence/video-final-vulkan/video-av1-1080p60-fixed.log>)。
- 最终串行实测的 2 秒真实游玩窗口，1080p60 分别提交 **118／106／119** 张新视频纹理，720p30 分别提交 **60／60／60**，六例未记录视频不可见 tick。此前一轮与构建并行时，720p30 H.264 有 8 个不可见 tick。这里测的是游戏更新和纹理提交，不是显示器实际呈现帧，也不是稳定 60 帧保证。原型用小型 stdio 管道时 1080p60 曾大量降级；换私有 1 MiB 管道后才得到上述结果。只测原创短素材和这台 Windows 样机，未验证 1440p 实时、HDR、移动、Public、商店、制谱器录制或用户视觉验收。

### 2026-11-28 · Storyboard C# SDK 首版

- Windows 上 `dotnet run -c Release --project tools/core-tests/CoreTests.csproj --no-restore -- --storyboard-only` 通过；[SDK 回归](<../tools/core-tests/Storyboard/StoryboardSdkTests.cs>)通过生成稿重建 Motion Study、Fragment Study，并与各自手写稿对照 BPM、重复／换帧边界和正倒跳转。另覆盖精确差分查询、随机黄金向量、PNG 快照与裁口裁剪、诊断、取消、目标不覆盖及 Gameplay Digest 不变。
- Release [Switchyard 样例](<../tools/storyboard-sdk-demo/README.md>)生成独立本地谱包；UVSB CLI 对 `switchyard` 判定 `Valid`。峰值估算为 `0.625 s` 时 2 槽、8192 字节；记录的是纹理活动集，不是 GPU 测量。样例 UVSB 共 408 行，15 个片段放置。
- [完整非图形验证](<../.tmp/storyboard-demo/sdk-v1-verify.log>) `VERIFICATION PASS`，包括结构、游戏／编辑器／Shell、CLI、SDK 示例构建（各 0 错误）及全套回归。未启动 Godot、未做渲染或实机验收；Linux/macOS 原子交付分支未在本轮执行。

### 2026-11-28 · UVSB 检查器与共享预检

- [完整非图形验证](<../.tmp/storyboard-demo/uvsb-validator-verify.log>)通过，游戏、制谱舞台、Shell 和 CLI 构建均为 0 错误。[Release Storyboard 校验回归](<../tools/core-tests/Storyboard/StoryboardValidationTests.cs>)通过，覆盖未保存源码、严格 UTF-8、索引错误和精确 ID、共用脚本按不同差分 BPM／偏移分别检查、PNG 头和裁口、无绑定及预算警告。[CLI 冒烟](<../tools/storyboard-tool/smoke_cli.py>)通过，验证帮助、退出码、结构化 JSON 及输入谱包文件不变。
- 实跑 CLI：Fragment Study 源码及两个绑定差分通过，Motion Study 的 `animated-window` 差分通过 PNG 元数据与时间线编译，静态估算于 3.000 s 峰值为 1 槽、829,440 字节。未将估算当作 VRAM 或设备结果；未启动 Godot、未验证真实图片解码／渲染或出包。

### 2026-11-28 · Storyboard 片段复用

- [完整非图形验证](<../.tmp/storyboard-demo/fragment-verify.log>)通过；游戏、制谱舞台和 Shell 构建均 0 错误。Release Storyboard 专项和 38 项现有 Storyboard Python 工具测试通过。[片段回归](<../tools/core-tests/Storyboard/StoryboardFragmentTests.cs>)核对引用与内联片段的有序绘制项、裁切及素材使用区间，覆盖 BPM 变化、重复空档、倒跳、局部 ID、实例诊断、未放置定义、渐变共享，以及 4,096 次播放、120,000 个展开节点和合并深度 16 的边界。
- [Fragment Study](<../tools/storyboard-demo/README.md#fragment-fixture-reference-vs-manual-expansion>)已生成。[本地探针](<../.tmp/storyboard-demo/fragment-probe/Program.cs>)通过严格 v2 校验，两版的 Gameplay Digest 一致；引用版与手工展开版在 **20,401 个逐毫秒样点及 9 个倒序边界样点**的有序绘制属性一致（不比较实例与对象 ID）。样片为纯形状；纹理等价性由核心回归覆盖。未启动 Godot、未做窗口像素或实机验收，未出包。

### 2026-11-28 · Storyboard 缓动与可动画矩形裁切

- [完整非图形验证](<../.tmp/storyboard-demo/motion-verify-final.log>)通过；游戏、制谱舞台和 Shell 构建均 0 错误。Release Storyboard 专项通过。[动画回归](<../tools/core-tests/Storyboard/StoryboardAnimationTests.cs>)覆盖 21 个新增命名缓动、复用谱面公式折线、跨 BPM、精确键／回跳、超调限界、贝塞尔切线延伸、重复片段内裁切、零尺寸、祖先精确边界和保守素材区间。现有 Storyboard Python 工具 38 项通过。
- [Motion Study](<../tools/storyboard-demo/README.md#motion-fixture-easing-and-animated-window>)两次生成字节一致；[本地探针](<../.tmp/storyboard-demo/motion-probe/Program.cs>)通过严格 v2 谱包校验并解析、编译、采样两个实际 `.uvsb`。`cross-bpm-easing` 在 9.100 s 取得中心 `(655,410)`、旋转 `81.577°`、不透明度 `1.0`，回跳一致；`animated-window` 的宽／高闭合和重新打开符合预期，精灵变换不变，显示时保留两层不同角度的裁切。未启动 Godot、未做窗口像素或实机验收，未出包。

### 2026-11-28 · Storyboard 审查修复与流式驻留

- 修正本地附件异常回退、时间精度和裁切/渐变、视频快进/跑分窗口，以及离线工具的输入边界。Core 回归检查 1,024/1,025 声明、祖先精度和序列时点；38 项 Storyboard 工具测试通过。游戏 Debug 0 警告、0 错误；[Godot HUD 无窗口](<../.tmp/storyboard-evidence/streaming-hud.log>)通过，覆盖实际三轨舞台的 keep/replace、回落原背景和编辑舞台不变。
- [原创五谱夹具](<../tools/storyboard-demo/generate_streaming_fixture.py>)经严格 v2 校验。[无窗口 128](<../.tmp/storyboard-evidence/streaming-pressure-headless-128.log>)／[256](<../.tmp/storyboard-evidence/streaming-pressure-headless-256.log>) 与 Windows Forward Mobile Vulkan 1280×720、限 60 FPS 的[低档](<../.tmp/storyboard-evidence/streaming-pressure-Vulkan-128.log>)／[标准档](<../.tmp/storyboard-evidence/streaming-pressure-Vulkan-256.log>)均通过：两档都未超过 128 槽，129 张过载只保留静态底并能恢复；八张各 16 MiB 的切场低档降级、标准档全就绪；两档字节账本峰值约 **112.0／224.0 MiB**。原生回归还覆盖退役额度回收至零、重复跳转/音频结束后回跳、内存压力保住当前图、裁口别名、1,024 个声明只驻留所需集合。headless 不是 GPU 证据，字节账本不是 RSS/实测 VRAM。
- 实际游戏窗口单次冒烟：原创 [Prism Relay](<../.tmp/storyboard-evidence/streaming-prism-final/on-1.log>) 1280×720，256 档没有缺图；私有 [Twin Bloom 原尺寸片段](<../.tmp/storyboard-evidence/streaming-twin-native/on-1.log>) 2560×1440 全屏、1.4× 落速、256 档／2 秒候选窗，16 张成功提交，未记录缺图，帧间隔 P95 **11.68 ms**，不是 144 Hz 达标。另用 120 FPS 固定引擎 delta 与媒体时钟，对原创 Prism Relay 的 [Off](<../.tmp/storyboard-evidence/streaming-fixed-parity-off.jsonl>)／[On](<../.tmp/storyboard-evidence/streaming-fixed-parity-on.jsonl>) 各 1,920 帧的时刻、音符位置、判定与成绩轨迹比较，字节一致。仅固定媒体时钟的先行检查有一帧残影视图生命周期差异，判定和成绩始终一致；不把其当作像素测试。私有 [720p](<../.tmp/storyboard-evidence/streaming-video-retune/video-1.log>)／[360p](<../.tmp/storyboard-evidence/streaming-video-retune/video-low-1.log>) 各一轮验证了真全屏、同 Replace 底、8 秒窗口实际提交 **242／241** 张视频纹理，均仅启动时 seek 一次。视频不算入图片封套，不能把该窗口的吞吐外推到密集混合场景。
- [完整非图形验证](<../.tmp/storyboard-evidence/verify-streaming-final.log>)与补丁检查通过。未出包，未验 Android/iPad、OpenGL 流式支持或高刷新率实呈现；未重做全曲像素对照、RSS／显存采样或长时间热稳。后续范围见[驻留专题](<storyboard-runtime.md#流式驻留>)。

### 2026-11-27 · 离子余辉对比与外场分色

- [共用 shader](<../presentation/game/GameplayBackdrop.cs>)用两层低频扰动提升能量明暗和轮廓变化，左右外侧及底线下方渐变为紫色。颜色边界取自真实判定线坐标，只着色背景，不裁切越界音符。用户试过高对比外场后，改成同一层雾的轻微紫偏色，取消独立紫底和提亮，并加宽渐变。游戏／制谱舞台 Debug 构建均 0 警告、0 错误，补丁检查通过；未另起 Godot 实际渲染或截图。

### 2026-11-26 · 静态游玩背景「离子余辉」

- 按用户反馈移除舱框、退台和舱口，改为[单层静态 shader](<../presentation/game/GameplayBackdrop.cs>)。冷青和低饱和紫色侧场往中央及上下缘衰减；不采样屏幕、不读时间、不改舞台布局或触控。游戏及制谱舞台 Debug 均构建通过（0 警告、0 错误），架构和补丁检查通过。无窗口 Godot 检查因已有用户游戏窗口而未执行；未关闭该窗口、未截图或出包。

### 2026-11-26 · 静态游玩背景「静默偏转舱」

- [共享背景](<../presentation/game/GameplayBackdrop.cs>)改为一次生成、跨场景复用的静态纹理。原透视线、同心圆和地板网格撤去；判定线、HUD、音符、落速和触控路径未改。游戏与制谱舞台 Debug 构建均为 0 警告、0 错误；架构和差异检查通过。
- [Godot HUD 无窗口检查](<../.tmp/deflection-chamber-hud.log>)通过，覆盖背景装配、原顶部留量、层级与无逐帧处理，以及既有判定线和 HUD 对象检查。用户反馈第一版偏素后，增加远处内舱、两侧退台和遮挡前方的厚舱框，仍不加动效；游戏与制谱舞台重新构建均为 0 警告、0 错误，[无窗口复验](<../.tmp/deflection-chamber-depth-hud.log>)通过。未启动可见游戏、未截图或打包，实际读谱观感留给用户进游戏确认。

### 2026-11-26 · 首页滚动菜单与禁用入口

- 保留原 735 × 387 滚动区域、130 行高与 17 间距。菜单依次为游玩、谱面商店、段位模式（未开放）、联机大厅（未开放）、设置；移除重复的页脚占位。
- [隔离 Godot 窗口回归](<../.tmp/production-migration-qa/runs/20261126-231339-home-8fa6fd06/player.log#L7-L47>)通过：鼠标滚轮和触摸拖动都能滚动；鼠标点击和触摸轻点不能激活灰色行，Tab 跳过两行，滑到底可进入设置，游玩及未登录商店路由不变。[首屏](<../tmp_shots/home-scroll-final-20261126/home-initial.png>) · [下滑预览](<../tmp_shots/home-scroll-final-20261126/home-scrolled.png>)。[全套非图形验证](<../.tmp/home-menu-final-20261126.log#L1644>)通过；未重新出包，也未验 Android 真机触屏。

### 2026-11-26 · 游戏、制谱器和网站统一中文字体

- 接入 Adobe 思源黑体 2.005R 中国区域字库；英文与数字继续优先 Space Grotesk。Godot 4.7.1 两端导入同一 WOFF2 得到相同 `.fontdata` SHA-256；[游戏](<../.tmp/source-han/client-shaping.log#L3-L4>)、[制谱舞台](<../.tmp/source-han/editor-shaping.log#L3-L4>)用无窗口 TextServer 实际确认混排汉字为思源黑体 400、英文和数字为 Space Grotesk。校对了游戏/舞台源码和 Shell 简体资源的 939／514 个汉字，内置字体无缺字。
- Shell 用真正的 Regular/Bold OTF；无窗口 glyph-run 测试核对主窗口、封面工具及封面预览／导出使用的内嵌字体，另有[工作台控件渲染](<../tmp_shots/source-han-20261126/workbench-layout.png>)。网页子集约 1 MB，覆盖当前中英文站的 749 个汉字／中文标点码位，重建字节一致。[完整非图形验证](<../.tmp/source-han/full-verify.log#L1603-L1643>)通过（含 73 项发布工具测试）；未部署网站，未输出新 APK 或桌面候选包，也未作可见窗口或 Android 设备验收。

### 2026-11-26 · Windows CI 的便携版卸载回归

- 提交 `a1407b0` 的 [Windows 产品验证](https://github.com/6666a12/Dynamite-UV/actions/runs/45812877119/job/139884977858#step:7:1) 在发布工具测试中失败：卸载脚本所在的 Windows PowerShell 无法解析 `Get-FileHash`。在测试进程内屏蔽该命令，[修改前预检和卸载都失败](<../.tmp/portable-uninstall-before.log>)；改用 .NET 流式 SHA-256 后，[卸载专项 5 项通过](<../.tmp/portable-uninstall-after.log>)，预检和删除前的校验均保留，已修改文件和额外谱面仍保留。Windows 本地用 Python 3.12.13 按 CI 命令运行[完整非图形验证](<../.tmp/portable-uninstall-verify.log#L1603-L1624>)通过（含 72 项发布工具测试）；未重跑远端 CI 或更新既有候选包。

### 2026-11-26 · 制谱器第二批排版与编辑状态

- [Shell Release 构建](<../.tmp/ui-layout-second-build.log>)和 [Shell 无窗口回归](<../.tmp/ui-layout-second-headless.log>)通过。对轨断言覆盖实际鼠标切换标签、固定偏移与新增入口、事件表列对齐、精确小节/数值、行选择/滚动位置与草稿保留、局部校验和尾段限制；属性断言覆盖空选的真实风险、父/节点身份、Hold 尾节点只读、批量操作和选择切换后的公式恢复；包设置覆盖真正继承值、未设置、暂时关/开覆盖保留输入以及未更改数值的原始精度。结构、差异、站点静态检查与 7 项网站测试通过。
- 预览来自当前控件：[工作台侧栏](<../tmp_shots/ui-layout-second-pass/workbench-layout.png>)、[Scroll 标签页](<../tmp_shots/ui-layout-second-pass/timing-scroll.png>)、[包与差分设置](<../tmp_shots/ui-layout-second-pass/package-settings.png>)。未启动可见窗口、Godot 或重新出包，未做系统 DPI 或真实文件选择器验收。

### 2026-11-26 · 制谱器首批排版整理

- [Shell Release 构建](<../.tmp/ui-layout-release-build.log#L16-L30>)与 [Shell 无窗口回归](<../.tmp/ui-layout-headless.log>)退出 0；构建 0 错误，保留 10 条既有警告。回归覆盖中英文等宽工具网格与窄栏回单列、选中与键盘焦点、32 DIP 字段和 36 DIP 底栏、表单错误不移动按钮，以及属性几何、类型/轨道、流速的操作边界。架构与 diff 检查通过。
- `DYNA_WORKBENCH_LAYOUT_PREVIEW` 可从无窗口回归输出[侧栏组合](<../tmp_shots/ui-layout-first-pass/workbench-layout.png>)、[添加差分](<../tmp_shots/ui-layout-first-pass/add-difficulty-layout.png>)和 [BPM 导入](<../tmp_shots/ui-layout-first-pass/bpm-import-layout.png>)的真实 Avalonia 控件渲染。图片用合成谱面，不覆盖 Windows 原生窗口、Godot 舞台或系统 DPI 的实机表现；未打开可见窗口或重新出包。

### 2026-11-26 · 制谱器行内悬停帮助

- [Shell Release 构建与无窗口回归](<../.tmp/ui-inline-help-headless.log#L326-L333>)退出 0。验证标题与 `ⓘ` 同行、不点击即可悬停显示、移出立即关闭、紧凑提示框边角与图标对齐、中英文即时切换、空格打开和 Esc 关闭。封面工具栏原有操作控件仍垂直对齐。架构检查、站点检查、7 项网站测试及差异检查通过；未打开可见窗口或重新出包。

### 2026-11-26 · 制谱器双语文案清理

- [Release 全量非图形验证](<../.tmp/ui-copy-verify-release.log#L1653>)退出 0。三端编译 0 错误（Shell 保留 10 条既有警告）；核心、制谱、回环网络、商店、Shell 无窗口、71 项发布工具、4 项录制构建和 6 项录制门禁通过。初次 Debug 验证遇到正在运行的未保存草稿占用可执行文件，改用 Release 构建，没有关闭或操作该窗口。
- [Shell 无窗口回归](<../.tmp/ui-copy-verify-release.log#L1360-L1367>)覆盖 `ⓘ` 的鼠标/键盘打开、正文和无障碍名称随语种更新、零风险不显示说明、包试听未设置及显式修改后的标签和提交值；另覆盖添加差分的试听输入错误、封面帮助随模式切换和视频无试听时的提示；去掉最后一处底栏调试输出后，[Shell Release 构建与无窗口回归](<../.tmp/ui-copy-shell-headless.log>)再次退出 0。两份教程的站点检查和 7 项网站测试通过；核对本地化键、格式参数及既有操作控件的尺寸位置未变。未启动可见窗口或 Godot、做 DPI/实机验收或出包。

### 2026-11-26 · 制谱器媒体撤销边界与 Windows 产品 CI

- [制谱器专项](<../tools/chart-editor-tests/Documents/EditorMediaHistoryTests.cs>)和 `python -B tools/verify.py --no-restore` 退出 0。核心验证媒体独立 dirty、混合设置原子回滚、撤销与重做保留媒体、保存并重开的录音和封面字节、差分创建/复制重做后的录音。[Shell 无窗口回归](<../editor/shell/SaveInteractionVerification.cs>)另验证后台保存捕获旧快照时，同一包内路径的新媒体在下一次保存才生效；设置页的 Ctrl+Z/Y 不改媒体。三端 Debug 构建 0 错误（Shell 10 条既有警告）；71 项发布工具、4 项录制构建和 6 项录制门禁通过。未启动 Godot 或出包。
- [产品验证工作流](<../.github/workflows/product-verification.yml>)的 YAML 与 PowerShell 静态检查通过；[来源快照](<../release/provenance-sources/README.md>)和[换行属性](<../.gitattributes>)使干净检出不依赖本机设计目录，并保持原有 SHA-256。Windows 换行设置下的隔离 Git 检出通过发布工具和录制检查（1 项可选本地参考跳过），关闭自动换行后发布合同也通过。本项隔离验证用本机 Python 3.14，未运行 GitHub 托管工作流或冷还原 .NET 依赖，也未改 Pages、提交或推送。

### 2026-11-26 · 取消源码行数门禁

- `python -B tools/architecture/check.py --report` 和 `python -B tools/verify.py --no-restore` 退出 0。结构检查覆盖 484 个 C# 文件，保留项目依赖、源码链接和显式源码边界。新增[回归](<../tools/release/tests/test_reviewed_tools.py>)用 1100 行单文件和 1300 行类族验证大小只作统计，再引入渲染对判定的禁止依赖，验证仍报错。
- 三端本机 Debug 增量构建均为 0 错误；核心、制谱、回环网络、商店、Shell 无窗口及 Python 回归（71 项发布工具、4 项录制构建、6 项录制门禁）通过。未启动 Godot、连接 PostgreSQL、导出或接入 GitHub Actions。媒体替换不进入撤销历史只记录为后续交互方向，未改变制谱器行为。

11 月 25 日及更早的执行细节，见[阶段验证归档](<archive/reports/2026-11-09-25-verification.md>)，含制谱器、站点、v2.1、网络和 OCR。

## 历史证据索引

| 记录 | 现状与阅读边界 |
| --- | --- |
| [2026-11-09—25 阶段验证](<archive/reports/2026-11-09-25-verification.md>) | 制谱器、格式、网站、网络及 OCR 的分批执行与未覆盖项 |
| [2026-11-02—08 制谱器/格式验证](archive/reports/2026-11-02-08-editor-verification.md) | 保留各轮构建、失败/重试、对象与真实窗口证据。用户已确认这批功能整体满意，可收尾；不外推全部 DPI/设备/性能 |
| [2026-10 游戏与结构验证](archive/reports/2026-10-verification.md) | 旧构建/素材/拆分/布局/规则实施证据，不覆盖最新源码 |
| [BLEED/HUD 设计过程](archive/art/2026-11-08-09-bleed-hud-design.md) | 已被本体 v8 替代的独立方案与预览；不再作为未接入待办 |
| [应用图标候选](archive/art/2026-11-08-app-icon-candidates.md) | 2026-11-08 的旧候选（A/B/C 环与字母），未采纳；现行图标见 `design/app-icons-v2/`。原文不改动，归档不等于批准发布 |
| [更早原文快照](archive/2026-10-26-cleanup/README.md) | 原始记录保留，不回写历史验证结论 |

## 用户反馈与验收边界

### 2026-11-27 Windows 用户验收

用户确认本次补验清单在 **Windows** 上均通过，**Android 相关项本轮未测试**。这是用户的使用确认；未提供构建号、包哈希或设备配置，不据此变更测试包基线，也不等同于本轮重跑了自动回归。

| 范围 | Windows 用户确认通过的内容 |
| --- | --- |
| 游戏画面 | 最终版「离子余辉」背景的读谱观感、顶部 4px 进度条、三轨判定线预告启灯。 |
| 首页与选曲 | 新版首页菜单滚动、两个禁用入口、滑到底进入设置；选曲快速切换、收卡或离页时的试听行为。 |
| 制谱器日常工作流 | 新版添加差分、换录音或复制对轨、保存重开；底栏播放头、O/P 对轨、新版舞台右键菜单及属性／时序面板。 |
| 制谱器工具 | v2.1 自定义曲线、导入 BPM、封面制作、谱面视频导出。 |
| 账号与商店 | Windows 客户端的账号和谱面商店基础流程，包括首次下载安装。 |

未覆盖 Android 触屏与对应游戏、联网流程。Mixer 暂停恢复及原异常段落、多指取消与失焦边界、跨设备安装、结果页重登、不同 DPI／多屏／长谱性能仍单列；低端性能继续暂缓。生产部署、公开发行、干净机器验证及已知原生 Auto 回归退出问题的状态不变。

### 此前的用户反馈

- **2026-11-12 基线确认**：用户明确当前导出配置可作为现有测试包基线；身份见[当前基线](#当前-windows-编辑器测试包基线)。不是仅计划固定，也不外推完整发布验收。

- **2026-11-12 用户反馈**：save-safety最小包“不错”，要求增加卸载入口后交给他人测试，并暂时固定这套导出配置。记录为对该候选的积极试用反馈，不外推全部保存边界/设备/正式发行许可；固定配置为windows-x64-test-v1。

- **2026-11-11 用户决定**：处理本地worktree污染品牌扫描的问题；headless结算shader兼容与验证退出问题暂不处理。保留诊断证据，不将其称为已修复，也不作为当前制谱器首发的自动新增任务。

- **2026-11-09 用户确认**：游戏 HUD v8 本体实际效果满意；音符材质与命中特效（侧轨旋转、Mixer 徽章、默认亮度和残影）、Standard→Hardcore→Standard 模式切换基本通过。当时的确认不覆盖后来接入的 BEST 分模式存档。
- **2026-11-09 用户确认**：制谱器当时这一批功能整体满意、可以收尾，范围包括放置/拖动/调宽/路径编辑、播放预览与滚轮命中特效、右键面板、跨屏框选、Dock 面板与窗口恢复。无需再把这一批整体列为待验收；设备/DPI/长谱性能等未覆盖边界仍保留。
- **后续方向（非自动实施授权）**：在游戏本体上继续视觉微调，以及继续完善制谱器；具体新功能待后续任务。结果音效、BLEED 专用失败页等保留缺口，不自动排期。

- 2026-11-08：用户确认任务栏恢复问题已修复。此前屏幕矩形框选在播放跨屏时丢失已判定对象，不能用其静态框选测试宣称跨屏能力通过；现行规则见制谱器专题。

- 2026-11-07：用户确认**音符配色 v2、首页与结果字标已完成**；不再作为整体待验收事项。低端性能仍未验收，**暂缓**；未提供逐项设备记录，不外推到所有平台，也不把结果音效或未实现功能视为完成。

- 2026-10-07：既有结算 v2 原流程通过用户实机验收。
- 2026-10-14：用户认可已接入客户端的 X/Ψ/D；Mixer 初步反馈“目前看来没什么问题”，不扩大为全部边界通过。
- 2026-10-17：多指输入、短 Hold 手感、对象池修复、侧轨 `691/790` 基本通过。侧轨保留现值；不再把这些整体列为未验收，也不推定设备/指数量/所有边界均已覆盖。
- 校准页已有 Android 采样/统计/APPLY 全流程验收记录；10-25 拆分并未重新进行设备验收。
- 未覆盖设备/性能、密集曲线、快速切曲和暂停恢复专项仍按 [交接 §4](<handoff.md#4-仍需处理>) 跟踪。

## 最近有记录的 Internal 测试包

**这是历史产物身份，不是“与当前源码同步”的承诺。** 2026-10-26 未重新哈希、验包或检查安装；使用前须重新核对现有文件。

| 字段 | 2026-10-14 导出/10-17 反馈时的记录 |
| --- | --- |
| 本地路径 | `client/builds/internal/dynamite-universe-internal-testdata.apk`（忽略，不随克隆取得） |
| 版本 | `0.1.2-internal-testdata` / code 4 / ARM64 |
| 身份与用途 | Internal / Debug 流程 / `com.dynamiteuniverse.game.internaltest`；**DO NOT DISTRIBUTE** |
| 大小 | 185406710 bytes |
| SHA-256 | `235dc36bc64214e1ff67978168346f900ae2453e6e5f26ed661b77867d904e82` |
| 覆盖 | 短 Hold、八评级、Mixer 放置/宽限、音频回退、此前异步卡/池修复及侧轨比例；当时 APK gate PASS |
| 不覆盖 | 10-20 配色及 10-25 拆分；从当时未提交工作区导出，不能只凭 HEAD 独立重建 |

Release 性能探针不等于合法的正式 Internal 测试包。Public 包只有按 [发布流程](<releasing.md>) 从 clean worktree 导出并通过最终 checker 才能分发。

## 非图形复验命令

从 **community 根目录**执行；以下是复验流程，不是本次已经执行的声明。

```powershell
git status --short --branch
python -B tools/verify.py
# 已还原依赖：python -B tools/verify.py --no-restore
```

统一脚本串起以下步骤，任何非零退出即停止：

```powershell
python -B tools/architecture/check.py
dotnet build client/DynamiteUniverse.csproj
dotnet build editor/DynaMakerUv.Editor.csproj
dotnet build editor/shell/DynaMakerUv.Editor.Shell.csproj
dotnet build tools/storyboard-tool/StoryboardTool.csproj
dotnet build tools/storyboard-sdk-demo/StoryboardSdkDemo.csproj
dotnet build tools/storyboard-sdk-cpp/host/StoryboardCppHost.csproj
python -B tools/storyboard-tool/smoke_cli.py
dotnet run --project tools/chart-tool/ChartTool.csproj -- self-test
dotnet run --project tools/core-tests/CoreTests.csproj
dotnet run --project tools/chart-editor-tests/ChartEditorTests.csproj
dotnet run --project tools/server-tests/ServerTests.csproj
dotnet run --project tools/store-browse-tests/StoreBrowseTests.csproj
dotnet run --no-build --project editor/shell/DynaMakerUv.Editor.Shell.csproj -- --headless
python -B -m unittest discover -s tools/release/tests -p "test_*.py"
python -B -m unittest discover -s tools/editor-release -p test_capture_build.py
python -B -m unittest discover -s tools/editor-release -p test_launcher.py
python -O -B -m unittest discover -s tools/client-menu-qa -p test_run.py
python -B -m unittest discover -s tools/storyboard-demo -p test_profile_windows.py
python -B -m unittest discover -s tools/chart-stats-tests -p test_chart_stats.py
git diff --check
```

- 核心、编辑器与网络回归均使用 `dotnet run`，不能仅跑 `dotnet test` 后认定执行过。默认网络回归启动隔离的本机回环 HTTP 服务，不连接实际 PostgreSQL；真实数据库专项与环境要求见[服务端运行说明](../server/README.md)。统一脚本不启动 Godot 窗口，也不导出发行包。
- 构建要求 0 error；遇环境 warning/离线 restore 必须写明条件和实际结果，失败不能跳过后继续宣称通过。
- 核心默认只用版本化 clean-room fixture。官方开发语料需显式传参，且不能代替公开门禁：

```powershell
dotnet run --project tools/core-tests/CoreTests.csproj -- --dev-testdata client/testdata/packs
```

- 结构门禁只检查项目依赖、源码链接和显式源码边界，不是语义、编译、行为或性能证明；行数仅是可选统计。
- `.tmp/modularize*/` 的快照/探针被忽略，可能不随克隆取得，不能当成已接入 CI 的稳定回归入口。涉及行为变化时应补版本化用例，不能只引用旧 headless 哈希。
- 严禁为通过检查而放宽发布白名单、品牌历史允许计数或把内部语料变为默认依赖。

## 谱包保存/读取专项复验

`tools/chart-editor-tests/Packages/PackageLifecycleTests.cs` 已接入默认编辑器核心回归。它通过 `EditorDocumentSession` 和文档命令创建原创合成谱包：三差分、每差分252个父Note（共756）、三轨七类对象、Hold/Mixer多节点、精确分数拍、BPM/Scroll及曲线、逐Note差速、包/差分试听与独立音频。用独立子进程重开并比对完整规范编码、媒体哈希及Digest；覆盖另存为源包不变、外部资源失效后的可移植性、资源替换/差分删除、Windows文件占用失败、Undo/Redo和重复保存字节稳定性。不使用原版语料，不测试断电恢复或发行包安装环境。

如需保留样本供真实窗口/游戏验证，输出目录必须不存在：

```powershell
dotnet run --project tools/chart-editor-tests/ChartEditorTests.csproj -- --persistence-output builds/persistence-<unique-run>
# 按下节约定先结束残留 Godot，再运行；截图目录同样使用新的运行名。
$env:DYNA_VERIFY_PERSISTENCE_PACK = (Resolve-Path "builds/persistence-<unique-run>/搬移后 Portable").Path
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -- --smoke tmp_shots/persistence-<unique-run>
Remove-Item Env:DYNA_VERIFY_PERSISTENCE_PACK
```

该专项 `--smoke` 使用真实Avalonia窗口、Godot子窗口和IPC，逐差分等待revision回执，检查音频播放位置推进、Inspector修改、快捷键入口、保存与重开，并采集截图。文件路径通过现有验证入口注入，**不覆盖系统文件选择对话框或全部原生键鼠操作**；声音推进不等于听感验收。截图仍依赖本机 `.tmp/ui-research/capture_frame.py`，不随克隆取得。默认完整非图形verify不会启动该窗口专项。

## 运行、截图和录屏

只在用户要求运行或确需视觉验证时使用 **Mono** 版 Godot。先结束残留窗口，无进程时 taskkill 提示未找到属预期：

```powershell
taskkill /F /IM Godot_v4.7.1-stable_mono_win64_console.exe
taskkill /F /IM Godot_v4.7.1-stable_mono_win64.exe

# 游戏；编辑器从 Avalonia Shell 启动并嵌入 Godot
& "..\godot\Godot_v4.7.1-stable_mono_win64\Godot_v4.7.1-stable_mono_win64_console.exe" --path client
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj

# 制谱器真实窗口回归（分窗口隔离，会启动/结束本次 Godot 并保存截图）
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -- --smoke-empty builds/editor-shell-empty-smoke
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -- --smoke builds/editor-shell-smoke
```

制谱器直接使用 Godot `--path editor` 仅用于原生舞台调试，不包含文件菜单和 Avalonia 工作台。
在同一受控操作中启动、采集、结束本次进程；输出放被忽略的 `tmp_shots/`，不残留窗口污染下次截图。

以下仅以窗口位于 (0,0)、1600×900 为例，实际需调整 gdigrab 偏移和尺寸：

```powershell
ffmpeg -y -f gdigrab -offset_x 0 -offset_y 0 -video_size 1600x900 -i desktop -frames:v 1 tmp_shots/shot.png
ffmpeg -y -f gdigrab -offset_x 0 -offset_y 0 -video_size 1600x900 -framerate 30 -i desktop -t 45 -c:v libx264 -pix_fmt yuv420p -preset veryfast tmp_shots/demo.mp4
```

`-frames:v` 放在 `-i` 后；yuv420p 尺寸须为偶数。Esc 暂停。只有 Editor/Internal 的非录制游玩可用 `DYNAMITE_UNIVERSE_START_SEC` 指定非零起点，或按 F12 跳至谱尾前 3 秒；用过任一跳转的本局不写 BEST 或上传。
headless SongClock 使用系统计时器/固定验证时钟，不代替窗口音频结束、真实 I/O、听感、GPU 像素或真机触控验证。

## Storyboard A1–A3 Windows 验证（2026-11-27）

- 工程：执行 `python -B tools/verify.py --no-restore` 成功（含客户端／制谱器构建、core／editor／server／store 回归、结构检查）。原生 HUD 小场景输出 `GAMEPLAY_HUD_NATIVE PASS`，覆盖原背景位置、层级、替换模式屏幕裁切与输入穿透。
- 真实游玩：原创 [Prism Relay](../tools/storyboard-demo/README.md) 在 Windows Vulkan Forward Mobile 正式游玩场景播放，取到标题、两个底图模式、节拍重复、加色、序列、曲线、渐变裁口和高密度 Sprite 画面。可见设置页 Storyboard 项已截图。以固定验证时钟完整跑同一差分：开、关均为 `rawScore=13200`、132 Perfect、100%、`newRecord=False`，且 Gameplay Digest 一致。错误脚本输出带位置的诊断并恢复默认背景；用实际场景取像素。无窗运行到结算时，结算前奏着色器会报告 headless-only 诊断，因此结算对照以可见 Vulkan 运行结果为准。
- 采集：样片是本地 Editor/Internal 验证模式下正式游戏画面，1920×1080、60 FPS、约 20.3 秒、双声道；不是专用公开视频导出构建。另用不启用固定时钟的可见窗口，各跑三次 Off、100、500、1500 个同步 Sprite；环境、耗时与局限见 [Storyboard 实测](archive/reports/2026-11-27-storyboard-prism-relay.md#实测2026-11-27)。没有 Android、发行配置或用户目测验收。

### 游玩渲染优化复验

同一 Windows／Vulkan Mobile 场景用 `--compare-batch --rounds 3` 跑了 21 个交错进程，基准断言实际 0／100／500／1500 活动项、启用实例化时 1 批、关闭或直接绘制时 0 批。1500 档 **208.20 → 242.51 FPS**，帧间隔 P95 **6.29 → 5.60 ms**；[完整对照与复跑方法](archive/reports/2026-11-27-storyboard-prism-relay.md#优化后的-ab)。已验证独立亮度设置的序列化及范围、原生 HUD 回归、100%／45% 两组直接与批绘透明重叠像素一致、0% 替换底色不透、保留原背景的取样不变。两条渲染路径及关闭均取得同一差分 132 Perfect、100%、同一 Digest。一次用极短的强制退出截断结算转场时，开启 Storyboard 的两个路径均报原生纹理 RID 退出诊断；改为固定逻辑帧让结算跑完后再退出，三种 Storyboard 样本均不再重现。结果限于当前 Windows 后端与固定素材，未外推到手机、全屏透明过绘或更密的 Note/Hold。

### Twin Bloom 真实素材 1440p 复验

[详细数据与复跑方法](<archive/reports/2026-11-storyboard-twin-bloom.md>)。现行官方 4K 难度的 6,478 个 Tap／Hold 经时间与列号审计，转为正面四列、9,533 个 UV 判定单位；两个官方 Storyboard 原素材片段加载到实际游玩场景。RTX 4060 Laptop 样机确认实际 framebuffer 2560×1440，Vulkan Mobile，1.4× 音符流速、1× 歌曲速度，Off／同黑底／开启各三轮。分别记录帧间隔、脚本、viewport CPU/GPU 时间与 Canvas 调用；原素材及生成包没有进入版本库或发布流程。未在 Android 平板做设备验收，也未完整复刻片头视频或整首演出。

### 高刷、预算及视频试验

[高刷实测、视频与预算记录](<archive/reports/2026-11-storyboard-high-refresh.md>)。修改后的命中爆发在原生 Vulkan 小场景通过 228 帧对，Twin Bloom 高叠层的实际帧间隔 P95 **14.80 → 10.66 ms**（Windows 1440p），仍未达到 144 FPS 帧时门槛。小图集减少调用但不默认启用。固定时钟验证默认纹理预算拒绝原尺寸片段、96 MiB 内部档通过且 Digest 不变。旧 Theora 帧间测试样片花屏并作废；重编码的两个样片完成独立严格解码，720p 在 Godot 回读了正确纹理且验证了暂停／恢复。媒体试验限 `.tmp/` 和验证进程；尚无 Public、iPadOS 或 Android 高刷／视频验收。

### 三轨游玩渲染复验

见 [三轨游玩渲染性能](<archive/reports/2026-11-gameplay-render-performance.md>)。Windows Vulkan 1440p 的《MVURBD [Tech]》关闭 Storyboard，15 个交错进程分别单项测量。重复材质／投影去重默认启用，Note 阶段 P95 **0.098→0.057 ms**；保留连接和缓存背景仍为验证选项。真实谱固定帧轨迹一致；合成曲线谱的同输入实测覆盖 Hold 提前接头、断触、恢复、释放失败，判定、计分和位置轨迹一致。背景缓存做了全屏与比例窗口、继承调制像素对照。`tools/verify.py --no-restore`、16 项本地转换／驻留模型用例通过；无移动设备、实际呈现或公开包验收。

### 游玩渲染试验开关

| 路径 | 状态 | 行为边界 |
| --- | --- | --- |
| [投影公共输入](<../presentation/game/GameplayNoteRenderer.Projection.cs>)和 [Note 材质](<../presentation/game/NoteView.cs>) | 默认启用 | 相同时间、Bar 与 timing offset 复用原 BPM/Scroll 算式的公共输入；不重排运算、不改变判定用时间。仅材质参数确实改变时上传；入池重置后首次完整上传。仍支持断触重接、尺寸与亮度差。验证 `DUV_VERIFY_VISUAL_INPUTS=0` 保留整套原提交。 |
| [Hold/Mixer 连段](<../presentation/game/GameplayNoteRenderer.cs>) | 验证环境 `DUV_VERIFY_RETAIN_LINKS=1` | 原 `Polygon2D` 和描边原序，只在常规同轨、同流速倍率、未过线的形状可用**同一个位移精确恢复两个原端点**时复用坐标；裁切、提前锚定、失败淡出、阶跃退化、不能精确还原或池复用回原来写点。不改持续接触亮度和物理时间，也未降低动画帧数。颜色变化仍走原路径，跳过点上传不等于不重绘。 |
| [默认背景](<../presentation/game/GameplayBackdrop.cs>) | 验证环境 `DUV_STORYBOARD_BACKDROP=cache`，`flat` 是可见内容不同的对照 | 根窗口 SDR、匹配物理像素的离屏纹理只画一次，继续使用原 shader、保持原图层和父级调制；改变尺寸先回退原 shader。运行条件不合适也回退，不动原来的透明演出／Note／HUD。1440p 测试实际缓存 2560×1494，包含顶部填充，单 RGBA8 颜色面约 14.59 MiB（不含驱动额外分配）。 |

复跑：用 [Windows 基准脚本](<../tools/storyboard-demo/profile_windows.py>)，选择 `--case legacy-inputs --case off --case retained-links --case flat-stage --case cached-stage`。`off` 是当前默认材质与投影；后 3 组各只更改一个因素。验证结果核对 chart/ruleset/Digest、实际窗口与 framebuffer、缓存就绪和确有连段复用。窗口条件、媒体内容和发行级别不变。仅本地开发验证，未改公开素材范围。

以设备实际刷新率为准：60 Hz 为 16.67 ms、120 Hz 为 8.33 ms、144 Hz 为 6.94 ms。验收看 P95/P99、错过刷新、尾延迟、热稳和触控，主循环平均吞吐不等于实际呈现。

## 文档维护检查

文档移动后检查活跃文档与新归档的相对链接和锚点；旧不可变快照的链接以原位置解释，不能为“修链接”重写历史正文。

**2026-11-28 文档整理**：根目录 Markdown 由 42 份减为 29 份（含 3 份旧链接跳转页）。核对迁走的报告与阶段验证正文，旧快照未改；涉及文档的本地链接和锚点、4 项发布品牌门禁及 `git diff --check` 通过。本轮未重新构建或运行产品、出包、部署或增加设备验收。

**2026-11-18 文档核对**：按当前源码和项目引用同步入口、专题与操作说明。已检查改动文档的本地链接和锚点、`git diff --check`；比对确认上方历史执行记录与 v2 规范正文未改，分项复验命令与统一脚本默认顺序一致（仅比对，未执行该脚本）。另跑站点离线载荷检查及 4 项网页测试，均通过。未启动游戏、编辑器或服务端，未连接数据库、出包、检查远端部署或取得新的设备验收。
2026-11-09 整理范围见 [本次整理说明](archive/reports/2026-11-09-documentation-cleanup.md)；更早的字节快照与哈希仍见 [2026-10-26 归档说明](archive/2026-10-26-cleanup/README.md)。

<a id="architecture-audit-20261128"></a>

## 2026-11-28 · 架构审计的执行证据

对象为 `main` 在 `7b5a046` 加当时未提交修改的 Windows 工作树，不是 11 月 12 日的桌面测试包。判断、源码链及验收建议见[历史架构审计](<archive/reports/2026-11-28-architecture-audit.md>)；后续修复见[作者数据、舞台归属与长谱预览](<#editor-authoring-repairs>)。

- `python -B tools/verify.py --configuration Release --no-restore` 通过：游戏、原生舞台、Shell、Storyboard CLI/SDK 示例构建 0 错误，Shell 有 10 条既有警告；核心、制谱、回环网络、商店、无窗口 Shell 与发布工具回归通过。另跑结构 `--report`（550 个 C# 源文件）、站点检查和 chart-tool `self-test`，均通过。
- 在[原创 golden pack](<../schemas/chart-format-v2/examples/golden-pack/>)的独立临时副本上调用 `EditorDocumentSession`。四项观察：① 两个会话分别改曲名与曲师，后者保存成功却恢复了旧曲名；② 删除独占录音的差分并保存后，Undo 恢复路径但不恢复文件，再保存被 strict writer 拒绝；③ 把差分文件名改成包内已有的额外 JSON 后保存成功，额外文件原文被谱面替换；④ 带本地演出的差分改 ID 后，预检从 `Valid` 变为 `NotBound`，整体仍成功并报 `UVSB104`。这是四个**反例**，不是四个修复通过项。[本地探针](<../.tmp/architecture-review-20261128-probe/Program.cs>)与[原始输出](<../.tmp/architecture-review-20261128-probe/results-with-storyboard.txt>)仅供本机追溯，未纳入默认 CI；各操作条件已写入审计正文。
- 未启动 Godot、未做真实 HWND/听感/设备或性能验收、未连真实 PostgreSQL、未做进程断电或恢复演练、未导出或验收本轮安装包，亦未验证远端部署。没有修改产品代码。

<a id="editor-authoring-repairs"></a>

## 2026-11-29 · DynaMaker 作者数据、舞台归属与长谱预览

对象是 Windows 本地 `main`（`e8bfbde` 加本轮工作树），不是 11 月 12 日的测试包。下列专项使用原创临时谱包和录音。没有启动 Godot、打包、部署或进行用户实机验收。

最终整仓 `python -B tools/verify.py --configuration Release --no-restore` 退出 0，输出 `VERIFICATION PASS`。结构检查覆盖 590 个 C# 源文件；游戏、编辑器舞台、Shell、Storyboard CLI 和 SDK 示例均构建成功，Shell 有 10 条既有警告。核心、制谱、回环网络、商店、Avalonia 无窗口、发布工具三组 Python 回归（73＋4＋6）及 `git diff --check` 全部通过。

| 行为 | 验证与结果 |
| --- | --- |
| E1、E3、E5：多窗口和文件归属 | [保存冲突回归](<../tools/chart-editor-tests/Packages/EditorConflictTests.cs>)：两个独立会话分别改曲名、曲师及音符，三方合并保留双方改动；争同一字段则指出冲突。覆盖只认本次核对的磁盘代，保留外部新增差分及其录音。取消、选中已有文件的目录、写入失败均不使原草稿失去撤销历史；覆盖时发生的新编辑仍为 dirty。合法相对路径不能覆盖陌生手稿。写包专项还检查另存到源的后代在首次写入前拒绝。 |
| E2、E8：删除与绑定 | [作者意图](<../tools/chart-editor-tests/Documents/EditorAuthorIntentTests.cs>)和 [18 项实际 Avalonia 控件检查](<../editor/shell/Dialogs/ChartAuthorImpactVerification.cs>)：普通删差分 → 存 → 撤销 → 存 → 重开，录音 SHA-256 不变。勾选永久删除后，取消最终确认没有改变包内路径、哈希或时间戳；核对通过并提交，才限制旧 Undo/Redo。已绑定差分改 ID 后原脚本仍能预检；复制不继承、删除不动共享脚本。 |
| E4：提交中断与未保存工作 | [事务断点](<../tools/chart-editor-tests/Packages/WriterRecoveryTests.cs>)在比较代、准备、备份、安装、提交决议和清理等 **15 个位置真实强杀子进程**，随后重新打开；另验损坏备份、外部改写、伪造和重放的清单。与包分开的[自动恢复稿](<../tools/chart-editor-tests/Documents/EditorRecoveryTests.cs>)实测在原子发布前后两个点强杀，以及两窗口隔离、上次完整代回退、原始媒体丢失、永久删除后不复活、同名同长度同修改时间的录音被明确重选。[恢复宿主](<../editor/shell/Recovery/WorkbenchRecoveryVerification.cs>)无窗口执行恢复／保留／丢弃选择。结论限本机进程中止，不是断电或任意外部读者的多文件瞬时快照保证。 |
| E6：工作的保存与可玩性 | 空差分、音符超出录音、录音字节暂不可解码，都能作为真实目录工作包保存并重开。对同一份当前工作显式校验会失败且不写盘；严格解码和视频导出仍拒绝对应不可玩输入。 |
| E7、E9、编辑器侧 G3：舞台与录音 | [Shell 无窗口事件](<../editor/shell/StageBoundaryVerification.cs>)用相同音符／节点 ID 排队，覆盖 A→B→A、舞台重启、同代连续放置、固定边变化及撤销。[音频专项](<../tools/chart-editor-tests/Preview/EditorPreviewAudioTests.cs>) 27 项：无效 WAV 或摘要不符时清除旧声音，只在完整加载或换录音时重试；可辨识的合成 PCM 20 秒换 40 秒，等长度且等 mtime 换内容，跨差分不重复解码；进入负秒立即停旧流，过零仅启动一次，PAN、暂停及变速不绕过它。没有把事件或解码回调等同于实机听感。 |

### X2 · 长谱测量（静态模型）

[基准](<../tools/chart-editor-tests/Preview/EditorStaticStageBenchmark.cs>)使用相同的 1920×1080 视口、播放头 10 秒、倍率 1；修改一颗可见 Hold 的头部中心。先补完实际 V2 运行图，再测新快照建索引、查窗与整数显示槽；耗时为 Release 预热后 7 次中位数。节点需求按现有本体/子节点、连接体/外框的结构计数，不含常驻根、原生提交和 GPU。

| 源父音符 | 运行时点 | 旧模型每改一次创建／释放 | 新模型冷建 | 新模型同次创建／释放 | 新索引＋查询＋槽（ms） | 已建索引 seek 查询（ms） |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1,000 | 1,126 | 2,441／2,441 | 179 | 0／0 | 0.768 | 0.089 |
| 10,000 | 11,250 | 24,375／24,375 | 179 | 0／0 | 2.637 | 0.141 |
| 50,000 | 56,250 | 121,875／121,875 | 179 | 0／0 | 15.530 | 0.338 |

三组都是 82 个本体和 10 条路径段候选。[差分对照](<../tools/chart-editor-tests/Preview/EditorStaticStageTests.cs>)覆盖长 Hold/Mixer 只有中段入窗、变速、黑边、双轴 PAN、跨屏选区，以及 6,000 颗音符全部同屏不硬裁。新图仍要复制并适配全谱、重建 CPU 索引；这些数值不是按键到屏幕的延迟或帧率。[停滞写端测试](<../editor/shell/StageCommandOutboxVerification.cs>)验证队列只合并同一加载代未消费的相邻显示更新，不跨 seek、模态或切谱命令。

### X2 · Windows 匿名管道（无舞台进程）

[管道基准](<../editor/shell/StagePipeBenchmark.cs>)在同一进程的两个线程间使用真实匿名管道。两组走相同的文档命令、完整快照和实际舞台消息编码，逐字节核对收到的 JSON 及换行。一组在调用线程编码、写入、刷新；另一组走实际后台队列。各发一条消息，不借用合并收益。下表为 Windows x64／.NET 10 Release，读端在开始写入后故意等待 30 ms，三对交替采样的中位数；另有首读不延迟的对照。

| 源父音符 | 消息（字节） | 调用线程返回：同步 → 队列（ms） | 从开始编辑到读完换行：同步 → 队列（ms） |
| ---: | ---: | ---: | ---: |
| 1,000 | 416,022 | 47.4 → 2.0 | 47.4 → 46.3 |
| 10,000 | 4,151,281 | 111.3 → 7.2 | 111.3 → 123.5 |
| 50,000 | 20,795,685 | 389.4 → 50.5 | 389.4 → 416.2 |

50k 时，单次入队约 0.016 ms，但调用线程仍花时间制作全谱快照。后台写入到收到完整换行约 105 ms，含人为等待、调度和读取。**解除调用线程等待，不代表谱面更快显示。** 这个读端不解析谱面、不渲染、没有原生窗口。

复现：

```powershell
python -B tools/verify.py --configuration Release --no-restore
dotnet run --project tools/chart-editor-tests -c Release --no-build -- --stage-static-benchmark
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -c Release --no-build -- --stage-pipe-benchmark
```

定向制谱回归还可使用 `--editable-save`、`--writer-recovery`、`--author-recovery`、`--author-intent`、`--preview-audio`、`--stage-static-tests`。这些正确性用例进入默认回归；耗时测量没有作为机器间通用的合格线。
