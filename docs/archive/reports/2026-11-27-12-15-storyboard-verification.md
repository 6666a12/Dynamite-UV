# Storyboard 运行和制作工具验证 · 2026-11-27 至 12-15

> 从验证页归档。执行结果、包身份和用户反馈只适用于文中标明的版本。路径按仓库根目录理解，本机产物不随克隆提供。现行状态与复验入口见[验证记录](<../../verification.md>)。

<a id="storyboard-review-20261215"></a>

## 2026-12-15 Storyboard · 收尾审查与修复

- **修复前**　Ensemble 的 GLB 动作名含孤立 UTF-16 代理项时，Debug CLI 异常退出且没有 JSON。Clang C++20 worker 请求 3 个实例，作者捕获第二次回调异常后，Release host 返回 0，交付完整的 `copy0` 和空的 `copy1`。两份复现在 `.tmp/storyboard-review-kwmkpyf2/`。其余五项见[审查清单](<2026-12-03-15-storyboard-wiring-audit.md#review-20261215>)。
- **原样复测**　重新构建后两例都返回 1。`check-pack --json` 返回 `UVSB100`，定位 `gem`、`scene.uvsb` 第 338 行第 34 列。worker 报 `UVSDK002` 且未创建输出目录。见 `.tmp/storyboard-review-14hfe7ai/` 的 `check.txt` 和 `worker.txt`。
- **回归**　全仓 `python -B tools/verify.py --no-restore` 通过，日志 `.tmp/review-verify.log`。`CoreTests --storyboard-only`、`smoke_cli.py` 和 `smoke_render.py` 通过，覆盖挂载和预览损坏输入、父级缩放和缓动超调、播放快照、C# 捕获异常、预检与试绘时长字段。Clang C++20 传输回归通过，非 void 实例回调编译失败符合预期。双 SDK 含大写扩展名与回调改写字符串的对照通过，725 个采样点及 10 个非脚本文件一致。见 `.tmp/review-core.log`、`.tmp/review-render.log`、`.tmp/review-final-transport.log` 和 `.tmp/review-final-parity.log`。
- **独立实绘**　Windows、Godot 4.7.1 .NET、Vulkan Forward Mobile、RTX 4060 Laptop GPU。滤镜内同源 PNG 的两个相同裁片与一个不同裁片占 2 个纹理槽，清空后为 0，下一时段整图占 1 个，结束后归零。画布存活时 GLB 副本弱引用已失效，预览仍保留独立快照。四档画质各测直出和滤镜，8 组通过。`tmp_shots/ensemble-fix1/` 与修复前 `tmp_shots/ensemble4/` 的 5 张 PNG 逐字节一致。见 `.tmp/ensemble-fix1.log` 和 `.tmp/quality-review.log`。
- **边界**　检查的是缓存对象与托管引用，未测驱动显存峰值。游戏共用挂载路径已测，未启动完整游戏观察回退、早停或结算，未做移动端真机验收。

<a id="storyboard-ensemble"></a>

## 2026-12-15 Storyboard · 离屏组、实例、材质与制作端校验

- **自动回归**　`python -B tools/verify.py --no-restore` 通过，日志 `.tmp/p0-final-verify.log`。覆盖滤镜顺序与嵌套区间、子项结束后的滤镜时长、父子关系、共享几何体、材质继承和覆盖、错误引用及过量 pass。Clang C++20 传输测试和双 SDK 对照通过，725 个采样点、10 个非脚本文件一致，见 `.tmp/p0-transport.log` 和 `.tmp/stage-parity5.log`。
- **实绘**　Windows、Godot 4.7.1 .NET、Vulkan Forward Mobile、RTX 4060 Laptop GPU。按[独立取帧命令](<../../../tools/storyboard-sdk-demo/README.md>)生成 Ensemble。用一份 GLB 同时运行两个方向相反的动作。0.25 秒两者中心纵坐标为 629、454，5.625 秒为 445、628。五次取帧检查滤镜顺序、组外参照线、裁切、父节点旋转、网格与材质参数、图片比例和回跳像素。额外的单帧连续跳转曾触发旧绘制范围越界，失活时清除旧命令后通过，取帧器会捕获 Godot 错误。见 `.tmp/ensemble4.log`。
- **一致性**　四档画质分别在直出与恒等滤镜下检验透明度、加色和父层淡入，8 组通过，见 `.tmp/p0-blend.log`。旧样片 Meridian 重新取帧，`tmp_shots/meridian10/` 与 `tmp_shots/meridian8/` 的 9 张同位置 PNG 逐字节一致。
- **制作端**　`python -B tools/storyboard-tool/smoke_render.py` 用真实 Godot 验证成功样例、双材质槽、Shader 文件与第 6 行编译错误、uniform 类型不符、越界材质槽和 GLB 导入失败，见 `.tmp/p0-render.log`。纯 CLI 测试另覆盖无绑定时拒绝宣告渲染通过。
- **产物身份**　谱包 `.tmp/ensemble4/`，差分 `switchyard`。取帧和视频在 `tmp_shots/ensemble4/`。FFprobe 确认 `Ensemble.mp4` 为 1920×1080、60 fps、720 帧、12 秒，H.264 与 AAC，SHA-256 为 `8A36976B53DDE59AC5CFC96506978E6EB28D64B5E8B7BFAF329BF462CAE49889`。
- **验收范围**　独立画布自动检查。没有启动完整游玩流程做目测，未验证 Android、iOS 真机效果、显存与帧时间，尚无用户视觉验收。P1 留待后续。

<a id="storyboard-quality"></a>

## 2026-12-15 Storyboard · 3D 分辨率和透明合成

- **自动回归**　`python -B tools/verify.py --no-restore` 通过，日志 `.tmp/quality-verify.log`。覆盖设置迁移和保存、带父组的缩放动画、黑边、重复放置和总像素限制。
- **执行**　在 Windows、Godot 4.7.1 .NET、Vulkan Forward Mobile、RTX 4060 Laptop GPU 上复跑[独立取帧器](<../../../tools/storyboard-sdk-demo/README.md>)。`--check-stage-quality` 使用有色背景和半透明旋转平面，核对四档视口与 MSAA，逐帧检查普通混合、加色、对象淡出、父层进场淡入、全透明与回跳。初测发现父层淡入时 RGB 偏亮，改为在顶点阶段计入继承透明度后通过，见 `.tmp/quality-blend.log`。
- **同帧对照**　旧版 Meridian 3D 层为 1280×720、无 MSAA。对原脚本按节能、标准、离线三档各取 9 帧，实际目标为 1280×720 2×、1920×1080 4×、3840×2160 4×。每档跳回 2.125 秒时两次原始图像相同，动作停留与倒放通过。1.65 秒三处局部对照保存在 `tmp_shots/meridian8/comparison.png`。高档由独立合成用例传入 2560×1440 输出尺寸验证。
- **产物**　`.tmp/meridian8/storyboard/scene.uvsb` 和上一版脚本 SHA-256 一致。新版 `tmp_shots/meridian8/Meridian.mp4` 的 SHA-256 为 `faa8678ad7ed2ec58593c42fd97eef576135ed96d15e000e8806a2f24f4f5291`。ffprobe 核对 H.264、1920×1080、60 fps、720 帧、AAC、12 秒。
- **待验收**　未运行完整游玩和设置界面，未测 Android/iOS 真机性能和显存，用户尚未验收画面。后续真机批测补充多视口、进场淡入、密集演出和各档耗时。

<a id="storyboard-meridian"></a>

## 2026-12-15 Storyboard · Meridian 可控动画和材质

- **执行**　`python -B tools/verify.py --no-restore` 通过，日志 `.tmp/stage-verify2.log`。核心测试含跨 BPM、进度倒放与停留、区间裁切端点超调、重复和重叠放置、资源快照、非法属性和视口上限。C++ 的 `run_parity.py --cxx clang++ --work-dir .tmp/stage-parity3` 比较 725 个采样时刻与 10 个非脚本文件，通过。`check_transport.py --compiler clang++` 通过。
- **预检与取帧**　按[样例步骤](<../../../tools/storyboard-sdk-demo/README.md>)生成 `.tmp/meridian6`，`check-pack` 报差分 `switchyard` 有效，录音 12 秒，演出结束于 11.625 秒。Windows、Godot 4.7.1 .NET、Vulkan Forward Mobile、RTX 4060 Laptop GPU。独立场景经隐藏预热后对 0.25、2.125、4.125、5.625、6.125、7.125、10.125、2.125 秒取帧。中心区域琥珀色像素的纵坐标均值取整为 638、574、505、437、437、437、574、574。两次 2.125 秒原始图像逐字节一致，见 `.tmp/meridian6.log`。此前用临时副本分别注入错误着色器、错误 uniform 类型、动作缺失、GLB 长度不符和 URI，均报错退出，见 `.tmp/meridian-test1-*.log`。
- **产物**　脚本 `.tmp/meridian6/storyboard/scene.uvsb` 的 SHA-256 为 `55c73a5f8c2bdd7e5ef2f33b1535ef4227cd86b9974fca0367691fb7d24585ab`。本地 `tmp_shots/meridian6/Meridian.mp4` 的 SHA-256 为 `1ec4b704a51fb3d5a409adee0dec80ee4a5036136de3e5c87cdac20b619811db`。ffprobe 核对 H.264、1920×1080、60 fps、720 帧、AAC 和 12 秒时长。录制采样帧率不代表实时设备性能。
- **范围与验收**　客户端编译和独立 Godot 取帧已验证。未启动完整游玩流程、未验收手机、商店或 Public，也未测设备缓存命中率、稳定帧时间与显存峰值。用户尚未验收画面。后续真机批测沿用下节清单，另加 GLB 的动作端点、重叠实例、退歌释放与演出失败后的原生背景。

<a id="storyboard-shader-platforms"></a>

## 2026-12-15 Storyboard Shader · Godot 移动端编译与缓存调查

静态核对 [Godot 4.7 官方文档和 4.7.1-stable 源码](<../../storyboard-ide-shader.md>)，节选留在忽略目录 `.tmp/harness-probe-1214/godot47/`。当前 [client 工程](<../../../client/project.godot>)选择 Mobile，[两个 Android 预设和 iOS 预设](<../../../client/export_presets.cfg>)均关闭 Shader Baker。默认 Android Vulkan 与 iOS Metal 使用不同中间表示，GPU 管线仍依赖硬件和驱动。Vulkan 后端验证缓存设备身份，Metal 后端当前关闭引擎的管线缓存创建。尚未在手机或导出应用中验证动态材质加载。

后续真机批测用相同谱包记录原生驱动与实际渲染器，分别覆盖 Android 不同 GPU 和 iOS。对比首次加载、同进程重开、重启应用、改源码、只改参数、缺失缓存与编译失败。区分引擎缓存和系统缓存。进歌前与正式播放分别记录 Canvas、Mesh、Surface、Draw 管线编译计数和首次出现时刻。覆盖副歌才出现的 2D 材质及带材质覆写的蒙皮模型、暂停倒拖、跳转和失败回退。后续按实际帧时间统一分析性能。

<a id="storyboard-wiring-verification"></a>

## 2026-12-03 · 独立 Storyboard 编辑器开工前全链路复验

覆盖判定和缺口见[功能接线矩阵](<2026-12-03-15-storyboard-wiring-audit.md>)。本节仅记录当前工作树的执行结果，不代替设备或发行验收。

- 最终全仓非图形日志（`.tmp/sb-wiring-verified.log#L2130`）（空间充足、仓库外的临时盘）：`python -B tools/verify.py --no-restore` 退出 0。只读 CLI 冒烟通过；重建Prism／Motion／Fragment（`.tmp/sb-wiring-packs-5ef7d3a5`）共 10 个差分，逐一 `Valid`。源稿声明 `.jpg` 素材修前错误通过，修后在第 2 行声明处报 `UVSB031`；绑定预览测试含大小写不同的差分、零对象替换底、坏 PNG 头、拍时钟及过音频结尾的视频。
- 真实作者样片（`.tmp/sb-wiring-editor-preview.log`）从空目录生成 Type、Sweep、Lumen、Chromatic，再通过公开的 `OpenBoundPreview` 入口采样；Python 32/32。Clang／托管正式绑定产物（`.tmp/sdk-audit-parity-20261203-1524`）的 725 个播放样点及 8 个非脚本文件一致；文字正文对等与原生 worker 传输／取消／拒绝用例通过。共享粒子专项在修复前分两次得到 13 个失败断言，修复后 `--storyboard-only` 全部通过，覆盖图与有效 ID／错误定位边界。
- 完整复跑有两个环境前提：录制快照测试所在卷至少保留 64 MiB 安全余量，发行工具暂存必须在仓库外。一次系统临时盘只剩 60 MiB（`.tmp/sb-wiring-final-verify.log#L1571`），一次暂存错放在仓库内（`.tmp/sb-wiring-final-d-verify.log#L2038-L2045`），两次均被原有门禁拦下；未放宽阈值或跳过测试。
- DynaMaker 四项定向日志（`.tmp/storyboard-bindings-6c6601737d3143d7987127548df1e601`）：`--author-intent`、`--writer-recovery`、`--author-recovery`、`--video-export-snapshot` 均退出 0。实际 Windows 保存和强杀恢复；不是录制演出视频，也不是 UI 手势验收。
- Windows 真实帧证据（`.tmp/sampler-chain-gates-1203final`）：82 个活动项，对照强制直绘（0 个实例批次）和 2 个实例批次。测试包含独立的已知颜色／裁切检查和两条路径的区域比较；同一时刻、倒跳、暂停期间回收闲置纹理均保住冻结画面，结束后恢复判定线。保存为 Reduced、Off 或禁用演出均不挂载；GL Compatibility 回到原生背景且仍用保存的 Dim。+300 ms 校准时判定读数 `.55/.80`，序列按媒体 `.25/.50` 分别为红／绿，关闭 HUD 覆盖不隐藏演出。已挂载的晚段 PNG 随后不可读时，延迟失败回归（`.tmp/sampler-chain-gates-1203final/missing/console.log`）验证撤回替换底、恢复 HUD。复跑入口：[绘制与门禁](<../../../tools/storyboard-demo/check_draw_chain.py>)。
- **本机视频、驻留：** Godot 4.7.1 Mono／Vulkan Forward Mobile，RTX 4060 Laptop。H.264 720p30（`.tmp/sampler-chain-video-1203final`）、H.265 1080p60 与 AV1 720p30（`.tmp/sampler-chain-video-other-1203`）均验证底色→视频→透明 PNG 合成和倒跳。两秒实时窗分别提交 60／109／60 帧，视频不可用 tick 为 0；这不等于逐帧零跳过或全曲性能达标。两档驻留与原生 HUD（`.tmp/sampler-chain-residency-1203`）复跑通过。未测其他系统／GPU、移动设备、长时间热稳或公开包；未运行远端 CI、未创建 Git 提交。

## 2026-12-03 · `5827e04` 作者工具审查修复复验

- **本机非图形：** 全仓验证（`.tmp/5827-verify-final.utf8.log`） `python -B tools/verify.py --no-restore` 退出 0。独立的样片生成与采样（`.tmp/5827-authoring-final.utf8.log`）从空目录重建 Type、Sweep、Lumen、Chromatic，全部通过；Python 文字测试 32/32。五幕 Chromatic 演出到 31 秒，最后一个音符在 31 秒前，音频 32 秒。PNG 超过 16 MiB 会在烘焙时拒绝并回滚，不等到放进场景才报错。
- **作者 SDK：** [文字对等回归](<../../../tools/storyboard-sdk-cpp/tests/check_text_parity.py>)在两个烘焙目录使用相同 PNG，真实运行 C# 和 C++ 产物、比较 ID／组生命周期／采样并搬移作者根目录；CMake 原生文字样例构建通过。Clang 传输／语义回归通过；常规双语言样例 725 个播放采样一致，8 个非脚本文件逐字节相同。新[独立 CI 作业](<../../../.github/workflows/product-verification.yml>)已配置，本机运行不代表远端 CI 已通过。
- **实际渲染：** [像素脚本](<../../../tools/storyboard-demo/check_dim_pixels.py>)在 Windows、Godot Mono 4.7.1、Vulkan Forward Mobile／RTX 4060 Laptop 上，从隔离用户目录加载正式游玩场景。稳态 Dim 0／50／100 的加色块 RGB 为 `(160,144,128)`／`(80,72,64)`／`(0,0,0)`，同一判定线均为 `(29,30,32)`；入场半途的替换底和加色块在 100% 下也为纯黑。帧图及日志（`.tmp/review-5827-dim-final`）保留于本机。无窗口 HUD、Storyboard HUD、背景层级三项通过。窗口进程正常退出，仍有既有的 2 个 ObjectDB 实例未释放提示；未测移动端、未出发行包、不是用户实机验收。

## 2026-12-03 · 字芯材质与可变字体轴

- 全仓非图形验证（`.tmp/chromatic-full-verify.log`） `python -B tools/verify.py --no-restore` 退出 0；可选文字套件 25 项通过，覆盖多色标／方向像素、内描边内外覆盖、PNG 适配与边界、内置纹理的确定性、字体轴同步和失败清理。显式将 `wght=400` 用于静态字体时，托管 CLI 报行、片段、字体、轴，并且不发布目标目录。
- [Chromatic Type Lab 复跑](<../../../tools/storyboard-text/README.md#chromatic-type-lab-复跑>)：实际 Orbitron variable 以 400／650／900 出三种字重；思源黑体中文另测 `650.25`，字墨有变化且固定 advance 未变，恢复默认得到相同 PNG。新五幕谱包通过 `check-pack` 及共享采样，C# 绑定包与 C++ 附件的 42 张 PNG 逐字节一致，旧七幕的 51 张 PNG 亦逐字节不变。对照图（`tmp_shots/chromatic-type-lab/Chromatic-Type-Lab.png`）由交付纹理离线拼成，不是游戏截图或录屏；本轮未启动 Godot、未做真机验收。

## 2026-12-03 · 富文本作者工具与七幕实录（Windows）

- 全仓非图形验证（`.tmp/typography-integrated-verify.log`） `python -B tools/verify.py --no-restore` 退出 0；其后包含 PNG 尺寸核对的最终托管适配重新生成谱包，七幕专项采样再通过。
- [作者端栅格回归](<../../../tools/storyboard-text/test_bake.py>) 11 项通过，覆盖真实字体混排、字距、连字边界、前后及独立层、渐变坐标、像素复验和输出上限；命令行也用显式指定的不同字体跑通。C++20 适配经 GCC／Clang 严格警告构建，真实 C++ 附件与 C# 绑定包的 51 张 PNG 逐字节一致（不是两份整场脚本等价）。[演出集成采样](<../../../tools/core-tests/Storyboard/StoryboardTypographyTests.cs>)核对七幕的独立透明度、绘制顺序、倒跳和半开区间，包不含原字体或中间清单。
- **实际窗口录制**：Lumen Type Foundry（`tmp_shots/lumen-type-foundry/Lumen-Type-Foundry.mp4`）用原创曲谱与合成音频、Godot Mono／Vulkan Forward Mobile、Auto、背景 Dim 50%，1920×1080／60 FPS，38.9 秒（2,334 帧），立体声；通过完整解码。预检活动峰值 13 槽／1,750,528 B；录制账本（`tmp_shots/lumen-type-foundry/capture.log`）记到 51 次贴图上传、0 资源缺帧，退出有 2 个 ObjectDB 未释放警告。固定帧录制不是实时 FPS、物理显存、移动端或用户验收。未使用参考曲或素材，未导出产品包。

## 2026-12-01 · Storyboard 作者工具与背景压暗（Windows）

- 全仓非图形验证（`.tmp/storyboard-authoring-verify.log`） `python -B tools/verify.py --no-restore` 退出 0；客户端、Godot 制谱舞台与 Shell 构建 0 错误。发布辅助回归使用夹具，未导出发行包。
- [SDK 核心用例](<../../../tools/core-tests/Storyboard/StoryboardSdkTests.cs>)及 C++ 作者／传输回归通过。Clang 和 GCC 的[双语言对照](<../../../tools/storyboard-sdk-cpp/examples/run_parity.py>)分别比较 725 个共享采样时刻及 8 个相同的非脚本文件，覆盖精确锚点、同刻独立身份、重复格、乱序序列；拒绝非法格号、越界与超限。不要求 C# 与 C++ 的 UVSB 字节相同。
- [Type Study 与 Sweep Study](<../../../tools/core-tests/Storyboard/StoryboardAuthorSampleTests.cs>)通过 `--storyboard-author-samples`；同一录音位置倒跳重现文字裁口与灯光，文字出现区间和逐词切换边界正确，连续填色两侧裁口互补。Type Study 的五张 PNG 已本地解码核对，`check-pack` 无诊断，预检峰值 2 个纹理槽、192,000 字节；不把估算当作实测显存或整首歌词预算。
- [Godot 无窗口 HUD 场景](<../../../client/scenes/verification/gameplay_hud.tscn>)报告 `GAMEPLAY_BACKGROUND_DIM_NATIVE`、`STORYBOARD_HUD_NATIVE`、`GAMEPLAY_HUD_NATIVE` 通过，核对 0／50／100%、背景和视频下层以及音符／判定线／HUD 上层，含回退。这一项不覆盖 GPU 像素。
- **用户要求录制后的窗口补验**：Windows Godot 4.7.1 Mono／Vulkan Forward Mobile（RTX 4060 Laptop），隔离用户配置，用正式游玩场景、Auto 与固定录制帧率采集原创 Type Study 和 Switchyard。演示剪辑（`tmp_shots/storyboard-authoring-20261201/UV-Storyboard-Authoring-Demo.mp4`）为 1920×1080／60 FPS、29.47 秒、H.264／立体声 AAC，通过完整解码。Dim 同帧对照中，背景像素 RGB 从 `(16,33,54)` 降为 `(8,16,26)` 与 `(0,0,0)`，判定线、音符、特效和 HUD 可见。四次均完整写出录像；片段结束退出时记录了 2 个 ObjectDB 实例未释放的警告。未测实时性能、Android、发行包或用户实机验收。

## 2026-11-30 · UVSB 粒子收尾与 AFTERLIGHT 展示

- [粒子图和力场核心回归](<../../../tools/core-tests/Storyboard/StoryboardParticleGraphTests.cs>)通过：多级分支、死亡接点、速度继承、延迟、乱序 seek、素材尾段、预算、无效公式与环检测。Windows Clang 和 GCC 的[双 SDK 对照](<../../../tools/storyboard-sdk-cpp/examples/run_parity.py>)各匹配 707 个采样时刻与 8 个非脚本文件，重建后的 worker v3 协议回归和全仓非图形验证（`.tmp/afterlight-particles/repository-verify.log`）通过。
- [AFTERLIGHT 样片](<../../../tools/storyboard-demo/particles/README.md>)通过独立采样探针的 2,160 帧和 8 个倒序时点。使用 Godot 4.7.1 Mono／Vulkan Forward Mobile 的实际 Storyboard 画布，在 RTX 4060 Laptop GPU 上以固定媒体时刻录制36 秒、1080p60、H.264＋立体声 AAC（`.tmp/afterlight-particles/AFTERLIGHT - UVSB Particle Studies 1080p60.mp4`），原生录制无 shader 错误；视频检查（`.tmp/afterlight-particles/AFTERLIGHT - UVSB Particle Studies 1080p60-verification.json`）核对解码、时间戳、帧数和八帧内容。旋转前后两个裁口检查点均检测到发光，未检测到洋红邻格串色。演示用独立画布，预载素材并按游戏方式裁切，不是整局游戏或低端设备性能验收。

## 2026-11-30 · UVSB 二维粒子发射器 v1 第一切片

- [核心测试](<../../../tools/core-tests/Storyboard/StoryboardEmitterTests.cs>)通过：双时钟、半开出生和存活边界、变速、重力／风／近零线性阻力、生命周期曲线、乱序采样、绘制顺序、纹理存活尾段、跨发射器并发预算与长时低密度调度。文档的[无素材样例](<../../storyboard-script-spec.md#26-v1-二维粒子发射器>)通过 CLI `check`。
- Clang 与 GCC 的双语言回归及 v3 协议（`.tmp/uvsb-emitter-parity-final.log`）通过：各匹配 C#／C++ UVSB 的 691 个共享采样时刻及 7 个非脚本交付文件，包括仅由粒子引用的 PNG。全仓非图形验证（`.tmp/uvsb-emitter-v1-final-verify.log`）通过。没有启动 Godot 验收画面或测量 GPU 帧率；并发保护值不是帧率承诺。

## 2026-11-29 · C++ 直接生成 UVSB

- Windows Clang 与 GCC 的双语言回归（`.tmp/storyboard-cpp-v3-final-parity.log`）通过：两份独立写出的 UVSB 经共享编译/采样核对 **679 个时刻**，并比较纹理使用、底色、视频和绑定；其余六个交付文件逐字节相同。未使用的裁口及其独占 PNG 不交付。不是 GPU 像素对照。
- Clang v3 协议回归（`.tmp/storyboard-cpp-v3-clang.log#L79-L85`）与 GCC v3 协议回归（`.tmp/storyboard-cpp-v3-gcc.log`）通过：保持合法的 CRLF、制表符和 Unicode 源码字节，拒绝未注册或路径不符的素材，保留坏帧、超时、取消、交付回滚和超过 4 MiB 的单文件覆盖。全仓非图形验证（`.tmp/storyboard-cpp-v3-verify.log`）通过。旧 worker 重编，现有 UVSB 版本、绑定与播放器不变。
- 用原 SEV-26 配方生成完整单文件 UVSB（`.tmp/sev26/compiled-single-v3/part000/scene.uvsb`），11,123,542 字节；附件预检和 CLI `check` 通过。赛事素材仍在本地忽略目录；本轮没有启动 Godot、重录或声称游戏实机验证。

## 2026-11-29 · Storyboard 区间硬切、帧相位与大型单文件（当时使用 v2 worker）

- [轨道测试](<../../../tools/core-tests/Storyboard/StoryboardTrackSegmentTests.cs>)对照同刻硬切左右、区间空档、局部缓动、跨 BPM、倒拖与 `blend` 变更时序列不断相位。[序列时钟测试](<../../../tools/core-tests/Storyboard/StoryboardSequencePhaseTests.cs>)对照整数旧序列、分数帧边界、循环/末帧保持、片段重复、精确舍入及采样和驻留窗口一致性。`python -B tools/verify.py --no-restore` 和 Storyboard 核心专项均通过；客户端及 Godot 编辑器构建 0 错误。
- Windows Clang 生成的 C++ / C# 绑定演出 UVSB（`.tmp/cpp-storyboard-track-final/cpp-out/storyboard/scene.uvsb`）与其余 6 个文件逐字节相同。C++ worker 协议 v2 的 64 KiB UTF-8 分块传输验证了大于 4 MiB、12,010 键的单份输出和坏帧／超时／取消。C# SDK 与普通本地读入也验证了大于 2 MiB、12,010 键。旧 v1 worker 要重新编译；普通 UVSB 旧脚本不需要改。仅移除字节和语法节点总上限，重复／编译工作限制保持，未新增分片合同。
- 原 SEV-26 本地配方全曲（`.tmp/sev26/README.md`）经现有 C++ SDK 与预检生成一份 UVSB（`.tmp/sev26/compiled-single-sdk/part000/scene.uvsb`）（11,123,542 字节，218,018 个语法节点、170,811 个关键帧）；单次 Windows 离线全链路约 15.7 秒，含 C++ worker 编译、素材处理和预检，不是游戏加载耗时。保留之前的录制近似，未重录、未启动 Godot，不作为实时纹理或游玩验收；赛事媒体留在本地忽略目录。

## 2026-11-29 · Omega ProtocoL 全曲本地转录

- [本地作者样例](<../../../tools/storyboard-sdk-cpp/examples/omega-protocol/README.md>)从官方赛事包准备素材，保留原音频，以原创三轨练习谱承载，不转录 7K 玩法。C++ 用现有 SDK 生成，Clang/GCC 的 74 个产物逐字节一致（`.tmp/omega-protocol/final-verification.log#L1-L3`）；由另一新目录从官方输入复跑同一脚本哈希。绑定预检（`.tmp/omega-protocol/check-pack.json#L5-L20`）无诊断：估计活动纹理峰值 7 槽、52.8 MiB，两种峰值出现在不同时刻。
- 共享采样断言（`.tmp/omega-protocol/final-verification.log#L4-L6`） 124/124，通过逐毫秒全曲扫描及翻转枢轴、序列相位、循环硬切、顺序、淡入淡出重点核对；181 个原本应该可见的对象均出现。未启动 Godot、未做像素或实机验收，赛事素材和产物只在受控本地忽略目录。

## 2026-11-29 · Storyboard C++ 作者 SDK

- Windows Clang 22.1.7（`.tmp/storyboard-cpp-evidence/final-clang.log#L35`） 与 GCC 16.1（`.tmp/storyboard-cpp-evidence/final-gcc.log#L35`） 各跑一次独立 C++ 与 C# 生成器；绑定索引、脚本、PNG、原始 MP4、谱面和音频等七个生成文件逐字节一致。夹具含两种时钟、片段、裁切、路径、缓动、HUD、视频和共享的音符／节拍查询及 RNG。CMake/Ninja 样例目标亦构建成功。未启动 Godot、未验证实际画面。
- 进程与作者错误回归（`.tmp/storyboard-cpp-evidence/transport-final.log`）覆盖版本和帧错误、无效 UTF-8、超长输入、非法素材、输出后崩溃、超时、真实控制台取消、宽位有理时间和捕获异常时不交付部分产物。全仓非图形验证（`.tmp/storyboard-cpp-evidence/verify.log#L1997`）通过。Ubuntu 22.04 WSL 的 GCC 11 通过头文件、样例编译和 mock host 测试；完整托管／原生互通只在 Windows 验证。这个入口运行受信本地原生 worker，不提供 WASM 沙箱；未试 MSVC 端到端。

## 2026-11-29 · Storyboard 原生游玩界面覆盖

- 完整非图形验证（`.tmp/storyboard-hud-native/verify.log#L2004`）和 [Storyboard 核心专项](<../../../tools/core-tests/Storyboard/StoryboardHudTests.cs>)通过；包括六目标、半开窗口与跳转、跨 BPM 和混合时钟相交、过渡缓动、玩家偏好独立保存及无目标的旧演出。用 [Switchyard `--hud`](<../../../tools/storyboard-sdk-demo/README.md#试用原生游玩界面轨道>)生成的独立谱包经既有索引通过 UVSB `check-pack`，估算仍为 2 张活动纹理槽。
- Windows Godot 4.7.1 Mono 无窗口原生断言（`.tmp/storyboard-hud-native/native-final.log`）通过，核对真实 HUD 节点、BLEED shader 参数、三线物理位置与 Mirror、原生暂停、半开边界和还原。固定 120 FPS 下，同一个 Switchyard 差分各跑 900 帧，允许覆盖（`.tmp/storyboard-hud-native/hud-on/trace.jsonl`）与关闭覆盖（`.tmp/storyboard-hud-native/hud-off/trace.jsonl`）的时刻、音符、判定和成绩记录逐字节相同。无窗口测试不等于实机画面或玩家目测；未接入录制，也未更改发布、商店或谱包格式。

## 2026-11-29 · Storyboard C# SDK 视频素材

- 完整非图形验证（`.tmp/sdk-video-bound-smoke/verify.log`）通过；原有 Switchyard 纯 PNG 样例实际生成，CLI 仍判为 `Valid`。[SDK 回归](<../../../tools/core-tests/Storyboard/StoryboardSdkTests.cs>)覆盖 `video-asset` 和 `video` 写出、剪段重叠与源／歌曲越界、外来句柄与 ID 冲突、素材快照、未使用素材、64 素材／512 剪段上限及取消。带差分绑定的交付仍使用 `storyboard/index.json`，验证 `meta.json` 原样保留。
- 独立样片验证（`.tmp/sdk-video-bound-smoke/Program.cs`）用 H.264／HEVC／AV1 各一份 720p30 与 1080p60 的原创素材运行 SDK。六份生成包都经共享 `CheckPack` 验证；注册后改写工程源文件，导出 MP4 的 SHA-256 仍与原快照一致。本轮未启动 Godot，未验证画面，也未改播放渠道或 DynaMaker 录制。

## 2026-11-29 · Storyboard OCR 修复

- 完整非图形验证（`.tmp/storyboard-evidence/ocr-fixes-verify.log`）和 40 项 Storyboard Python 工具测试通过。新增回归覆盖媒体时钟精确帧边界、提前关闭的动画裁切、异步视频预检、MP4 显示几何、CLI 无效 Unicode JSON、共享坏音频和 16 MiB 上传警告；SDK 在 Windows 验证了异步回调和嵌套失败不交付、序列化上限、真实 8.3 短名及锁文件清理。Unix 专有分支本轮未实跑。
- Windows Vulkan 128 MiB 档复跑六个 720p30／1080p60 样片。同一源时刻的 GPU 回读相等，新增测试覆盖 100 ms PNG 在预取阶段让视频释放预算、视频不逐出当前图片、上传围栏、以及用模拟卡顿检查限频追帧策略。实时门槛要求双端可见、2 秒内至少提交源帧数的 75%，且不可见 tick 不多于 4；这是冒烟门槛，不是显示帧率保证。详见实时和固定时钟日志（`.tmp/storyboard-evidence/ocr-fixes-vulkan`）。未接 DynaMaker 录制、移动或发版，也未加 MP4 文件身份锁定。

## 2026-11-28 · Storyboard Windows 本地 MP4

- 原创 [Video Frame Study 生成与复跑命令](<../../../tools/storyboard-demo/README.md#windows-mp4-video-fixture>)：H.264／HEVC／AV1，各 720p30 与 1080p60。六个严格 v2 差分都通过 CLI；[核心回归](<../../../tools/core-tests/Storyboard/StoryboardVideoContractTests.cs>)覆盖 60 FPS 上限、CFR／重排、音轨拒绝、片段重叠、越界与视频独立降级。完整非图形验证（`.tmp/storyboard-evidence/storyboard-video-verify-final.log`）同时覆盖现有游戏、制谱器和工具链。
- Windows 11、Godot 4.7.1 Mono、Vulkan Mobile、RTX 4060 Laptop、FFmpeg 8.1.1，128 MiB 档。六个原生对象用例读取真实 GPU 纹理，逐步播放、暂停、倒跳和另一剪段在同一源时刻的 SHA-256 相等；验证预算不足、无 FFmpeg 仍显示 PNG，以及停止后的 GPU／worker 退役。各个人工倒跳在本机约 140–280 ms。 H.264 1080p60（`.tmp/storyboard-evidence/video-final-vulkan/video-h264-1080p60-fixed.log`） · HEVC 1080p60（`.tmp/storyboard-evidence/video-final-vulkan/video-h265-1080p60-fixed.log`） · AV1 1080p60（`.tmp/storyboard-evidence/video-final-vulkan/video-av1-1080p60-fixed.log`）。
- 最终串行实测的 2 秒真实游玩窗口，1080p60 分别提交 **118／106／119** 张新视频纹理，720p30 分别提交 **60／60／60**，六例未记录视频不可见 tick。此前一轮与构建并行时，720p30 H.264 有 8 个不可见 tick。这里测的是游戏更新和纹理提交，不是显示器实际呈现帧，也不是稳定 60 帧保证。原型用小型 stdio 管道时 1080p60 曾大量降级；换私有 1 MiB 管道后才得到上述结果。只测原创短素材和这台 Windows 样机，未验证 1440p 实时、HDR、移动、Public、商店、制谱器录制或用户视觉验收。

## 2026-11-28 · Storyboard C# SDK 首版

- Windows 上 `dotnet run -c Release --project tools/core-tests/CoreTests.csproj --no-restore -- --storyboard-only` 通过；[SDK 回归](<../../../tools/core-tests/Storyboard/StoryboardSdkTests.cs>)通过生成稿重建 Motion Study、Fragment Study，并与各自手写稿对照 BPM、重复／换帧边界和正倒跳转。另覆盖精确差分查询、随机黄金向量、PNG 快照与裁口裁剪、诊断、取消、目标不覆盖及 Gameplay Digest 不变。
- Release [Switchyard 样例](<../../../tools/storyboard-sdk-demo/README.md>)生成独立本地谱包；UVSB CLI 对 `switchyard` 判定 `Valid`。峰值估算为 `0.625 s` 时 2 槽、8192 字节；记录的是纹理活动集，不是 GPU 测量。样例 UVSB 共 408 行，15 个片段放置。
- 完整非图形验证（`.tmp/storyboard-demo/sdk-v1-verify.log`） `VERIFICATION PASS`，包括结构、游戏／编辑器／Shell、CLI、SDK 示例构建（各 0 错误）及全套回归。未启动 Godot、未做渲染或实机验收；Linux/macOS 原子交付分支未在本轮执行。

## 2026-11-28 · UVSB 检查器与共享预检

- 完整非图形验证（`.tmp/storyboard-demo/uvsb-validator-verify.log`）通过，游戏、制谱舞台、Shell 和 CLI 构建均为 0 错误。[Release Storyboard 校验回归](<../../../tools/core-tests/Storyboard/StoryboardValidationTests.cs>)通过，覆盖未保存源码、严格 UTF-8、索引错误和精确 ID、共用脚本按不同差分 BPM／偏移分别检查、PNG 头和裁口、无绑定及预算警告。[CLI 冒烟](<../../../tools/storyboard-tool/smoke_cli.py>)通过，验证帮助、退出码、结构化 JSON 及输入谱包文件不变。
- 实跑 CLI：Fragment Study 源码及两个绑定差分通过，Motion Study 的 `animated-window` 差分通过 PNG 元数据与时间线编译，静态估算于 3.000 s 峰值为 1 槽、829,440 字节。未将估算当作 VRAM 或设备结果；未启动 Godot、未验证真实图片解码／渲染或出包。

## 2026-11-28 · Storyboard 片段复用

- 完整非图形验证（`.tmp/storyboard-demo/fragment-verify.log`）通过；游戏、制谱舞台和 Shell 构建均 0 错误。Release Storyboard 专项和 38 项现有 Storyboard Python 工具测试通过。[片段回归](<../../../tools/core-tests/Storyboard/StoryboardFragmentTests.cs>)核对引用与内联片段的有序绘制项、裁切及素材使用区间，覆盖 BPM 变化、重复空档、倒跳、局部 ID、实例诊断、未放置定义、渐变共享，以及 4,096 次播放、120,000 个展开节点和合并深度 16 的边界。
- [Fragment Study](<../../../tools/storyboard-demo/README.md#fragment-fixture-reference-vs-manual-expansion>)已生成。本地探针（`.tmp/storyboard-demo/fragment-probe/Program.cs`）通过严格 v2 校验，两版的 Gameplay Digest 一致；引用版与手工展开版在 **20,401 个逐毫秒样点及 9 个倒序边界样点**的有序绘制属性一致（不比较实例与对象 ID）。样片为纯形状；纹理等价性由核心回归覆盖。未启动 Godot、未做窗口像素或实机验收，未出包。

## 2026-11-28 · Storyboard 缓动与可动画矩形裁切

- 完整非图形验证（`.tmp/storyboard-demo/motion-verify-final.log`）通过；游戏、制谱舞台和 Shell 构建均 0 错误。Release Storyboard 专项通过。[动画回归](<../../../tools/core-tests/Storyboard/StoryboardAnimationTests.cs>)覆盖 21 个新增命名缓动、复用谱面公式折线、跨 BPM、精确键／回跳、超调限界、贝塞尔切线延伸、重复片段内裁切、零尺寸、祖先精确边界和保守素材区间。现有 Storyboard Python 工具 38 项通过。
- [Motion Study](<../../../tools/storyboard-demo/README.md#motion-fixture-easing-and-animated-window>)两次生成字节一致；本地探针（`.tmp/storyboard-demo/motion-probe/Program.cs`）通过严格 v2 谱包校验并解析、编译、采样两个实际 `.uvsb`。`cross-bpm-easing` 在 9.100 s 取得中心 `(655,410)`、旋转 `81.577°`、不透明度 `1.0`，回跳一致；`animated-window` 的宽／高闭合和重新打开符合预期，精灵变换不变，显示时保留两层不同角度的裁切。未启动 Godot、未做窗口像素或实机验收，未出包。

## 2026-11-28 · Storyboard 审查修复与流式驻留

- 修正本地附件异常回退、时间精度和裁切/渐变、视频快进/跑分窗口，以及离线工具的输入边界。Core 回归检查 1,024/1,025 声明、祖先精度和序列时点；38 项 Storyboard 工具测试通过。游戏 Debug 0 警告、0 错误；Godot HUD 无窗口（`.tmp/storyboard-evidence/streaming-hud.log`）通过，覆盖实际三轨舞台的 keep/replace、回落原背景和编辑舞台不变。
- [原创五谱夹具](<../../../tools/storyboard-demo/generate_streaming_fixture.py>)经严格 v2 校验。无窗口 128（`.tmp/storyboard-evidence/streaming-pressure-headless-128.log`）／256（`.tmp/storyboard-evidence/streaming-pressure-headless-256.log`） 与 Windows Forward Mobile Vulkan 1280×720、限 60 FPS 的低档（`.tmp/storyboard-evidence/streaming-pressure-Vulkan-128.log`）／标准档（`.tmp/storyboard-evidence/streaming-pressure-Vulkan-256.log`）均通过：两档都未超过 128 槽，129 张过载只保留静态底并能恢复；八张各 16 MiB 的切场低档降级、标准档全就绪；两档字节账本峰值约 **112.0／224.0 MiB**。原生回归还覆盖退役额度回收至零、重复跳转/音频结束后回跳、内存压力保住当前图、裁口别名、1,024 个声明只驻留所需集合。headless 不是 GPU 证据，字节账本不是 RSS/实测 VRAM。
- 实际游戏窗口单次冒烟：原创 Prism Relay（`.tmp/storyboard-evidence/streaming-prism-final/on-1.log`） 1280×720，256 档没有缺图；私有 Twin Bloom 原尺寸片段（`.tmp/storyboard-evidence/streaming-twin-native/on-1.log`） 2560×1440 全屏、1.4× 落速、256 档／2 秒候选窗，16 张成功提交，未记录缺图，帧间隔 P95 **11.68 ms**，不是 144 Hz 达标。另用 120 FPS 固定引擎 delta 与媒体时钟，对原创 Prism Relay 的 Off（`.tmp/storyboard-evidence/streaming-fixed-parity-off.jsonl`）／On（`.tmp/storyboard-evidence/streaming-fixed-parity-on.jsonl`） 各 1,920 帧的时刻、音符位置、判定与成绩轨迹比较，字节一致。仅固定媒体时钟的先行检查有一帧残影视图生命周期差异，判定和成绩始终一致；不把其当作像素测试。私有 720p（`.tmp/storyboard-evidence/streaming-video-retune/video-1.log`）／360p（`.tmp/storyboard-evidence/streaming-video-retune/video-low-1.log`） 各一轮验证了真全屏、同 Replace 底、8 秒窗口实际提交 **242／241** 张视频纹理，均仅启动时 seek 一次。视频不算入图片封套，不能把该窗口的吞吐外推到密集混合场景。
- 完整非图形验证（`.tmp/storyboard-evidence/verify-streaming-final.log`）与补丁检查通过。未出包，未验 Android/iPad、OpenGL 流式支持或高刷新率实呈现；未重做全曲像素对照、RSS／显存采样或长时间热稳。后续范围见[驻留专题](<../../storyboard-runtime.md#流式驻留>)。

## Storyboard A1–A3 Windows 验证（2026-11-27）

- 工程：执行 `python -B tools/verify.py --no-restore` 成功（含客户端／制谱器构建、core／editor／server／store 回归、结构检查）。原生 HUD 小场景输出 `GAMEPLAY_HUD_NATIVE PASS`，覆盖原背景位置、层级、替换模式屏幕裁切与输入穿透。
- 真实游玩：原创 [Prism Relay](<../../../tools/storyboard-demo/README.md>) 在 Windows Vulkan Forward Mobile 正式游玩场景播放，取到标题、两个底图模式、节拍重复、加色、序列、曲线、渐变裁口和高密度 Sprite 画面。可见设置页 Storyboard 项已截图。以固定验证时钟完整跑同一差分：开、关均为 `rawScore=13200`、132 Perfect、100%、`newRecord=False`，且 Gameplay Digest 一致。错误脚本输出带位置的诊断并恢复默认背景；用实际场景取像素。无窗运行到结算时，结算前奏着色器会报告 headless-only 诊断，因此结算对照以可见 Vulkan 运行结果为准。
- 采集：样片是本地 Editor/Internal 验证模式下正式游戏画面，1920×1080、60 FPS、约 20.3 秒、双声道；不是专用公开视频导出构建。另用不启用固定时钟的可见窗口，各跑三次 Off、100、500、1500 个同步 Sprite；环境、耗时与局限见 [Storyboard 实测](<2026-11-27-storyboard-prism-relay.md#实测2026-11-27>)。没有 Android、发行配置或用户目测验收。

### 游玩渲染优化复验

同一 Windows／Vulkan Mobile 场景用 `--compare-batch --rounds 3` 跑了 21 个交错进程，基准断言实际 0／100／500／1500 活动项、启用实例化时 1 批、关闭或直接绘制时 0 批。1500 档 **208.20 → 242.51 FPS**，帧间隔 P95 **6.29 → 5.60 ms**；[完整对照与复跑方法](<2026-11-27-storyboard-prism-relay.md#优化后的-ab>)。已验证独立亮度设置的序列化及范围、原生 HUD 回归、100%／45% 两组直接与批绘透明重叠像素一致、0% 替换底色不透、保留原背景的取样不变。两条渲染路径及关闭均取得同一差分 132 Perfect、100%、同一 Digest。一次用极短的强制退出截断结算转场时，开启 Storyboard 的两个路径均报原生纹理 RID 退出诊断；改为固定逻辑帧让结算跑完后再退出，三种 Storyboard 样本均不再重现。结果限于当前 Windows 后端与固定素材，未外推到手机、全屏透明过绘或更密的 Note/Hold。

### Twin Bloom 真实素材 1440p 复验

[详细数据与复跑方法](<2026-11-storyboard-twin-bloom.md>)。现行官方 4K 难度的 6,478 个 Tap／Hold 经时间与列号审计，转为正面四列、9,533 个 UV 判定单位；两个官方 Storyboard 原素材片段加载到实际游玩场景。RTX 4060 Laptop 样机确认实际 framebuffer 2560×1440，Vulkan Mobile，1.4× 音符流速、1× 歌曲速度，Off／同黑底／开启各三轮。分别记录帧间隔、脚本、viewport CPU/GPU 时间与 Canvas 调用；原素材及生成包没有进入版本库或发布流程。未在 Android 平板做设备验收，也未完整复刻片头视频或整首演出。

### 高刷、预算及视频试验

[高刷实测、视频与预算记录](<2026-11-storyboard-high-refresh.md>)。修改后的命中爆发在原生 Vulkan 小场景通过 228 帧对，Twin Bloom 高叠层的实际帧间隔 P95 **14.80 → 10.66 ms**（Windows 1440p），仍未达到 144 FPS 帧时门槛。小图集减少调用但不默认启用。固定时钟验证默认纹理预算拒绝原尺寸片段、96 MiB 内部档通过且 Digest 不变。旧 Theora 帧间测试样片花屏并作废；重编码的两个样片完成独立严格解码，720p 在 Godot 回读了正确纹理且验证了暂停／恢复。媒体试验限 `.tmp/` 和验证进程；尚无 Public、iPadOS 或 Android 高刷／视频验收。

### 三轨游玩渲染复验

见 [三轨游玩渲染性能](<2026-11-gameplay-render-performance.md>)。Windows Vulkan 1440p 的《MVURBD [Tech]》关闭 Storyboard，15 个交错进程分别单项测量。重复材质／投影去重默认启用，Note 阶段 P95 **0.098→0.057 ms**；保留连接和缓存背景仍为验证选项。真实谱固定帧轨迹一致；合成曲线谱的同输入实测覆盖 Hold 提前接头、断触、恢复、释放失败，判定、计分和位置轨迹一致。背景缓存做了全屏与比例窗口、继承调制像素对照。`tools/verify.py --no-restore`、16 项本地转换／驻留模型用例通过；无移动设备、实际呈现或公开包验收。
