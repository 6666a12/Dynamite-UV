# 本体 UI 迁入正式工程 · 2027-01-02

> 从验证页归档。执行结果、包身份和用户反馈只适用于文中标明的版本。路径按仓库根目录理解，本机产物不随克隆提供。现行状态与复验入口见[验证记录](<../../verification.md>)。

<a id="client-ui-integration"></a>

## 2027-01-02 本体 UI 迁入正式工程

本轮在 Windows 上验证 [client](<../../../client/project.godot>) 工作树，基于 `332b639`，Godot 4.7.1 Mono、.NET 9、RTX 4060 Laptop。所有测试使用临时用户目录。开发期按用户决定不做旧存档兼容、转换或隔离档导入，未操作玩家数据。舞台几何、判定和计分保持原实现。未发布，尚无本轮用户验收结论。

### 构建与运行

- `python -X utf8 -B tools/verify.py --no-restore` 通过。包含架构检查、客户端与编辑器构建、核心、服务端、商店、Shell、谱面、Storyboard 回归，另有 73 项发布、6 项录制构建、6 项启动器、9 项菜单门禁、5 项演出日志和 5 项结构统计测试。`git diff --check` 通过。
- `RunGame.cmd --prepare-only` 本机准备通过，客户端构建 0 错误、0 警告。正式 Debug 的 `DynamiteUniverse.dll` SHA-256 为 `5dc032bfb183c3e35a923c07a824bfa274cc50d9a59992e2ec2cea4610172398`，无本机评审驱动。快捷入口检查资源时间和实际导入文件，缓存有效时无需打开编辑器。直接对含 Android 可运行预设的工程执行 `--import`，Godot 有时在资源导入完成、编辑器退出后报 `EditorSettings not instantiated yet`（Android SDK / ADB）。保留原设备运行设置。冷导入仍需留意引擎退出状态。
- [仓内菜单套件](<../../../tools/client-menu-qa/README.md>) 使用上述普通 Debug、屏外窗口或无窗口、独立 AppData 和自制夹具。`home`、`library`、`store`、`palette`、`calibration`、`settings-rail`、`song-layout`、`song-load`（完整及减弱）均通过。另跑 `home --record`，AVI 检查和 MP4 转换通过。商店只连接本机回环服务，验证取消续转后登录留在账号页、从商店再次登录、展开与收起原行、筛选、安装、试听及开局。抽屉下的难度键不误触。同名同长度 WAV 被替换后，新选择重新载入，已准备好的 START 使用刚试听的 PCM。
- 按[原生对象入口](<../../verification.md#原生对象回归入口>)运行 `gameplay_hud.tscn`，HUD、演出 HUD 和背景压暗均通过。`--headless --path client -- --verify-v3-motion-visuals` 在本机开发夹具上通过，直接加载缺少本地来源的 v3 包产生预期拒绝警告。

### 画面、触摸与演奏

本机附加检查仅在专项 Debug 构建中引入外部测试驱动，完成后重新构建普通 Debug。专项 38/38 通过，日志位于本机 `E:\CodexArtifacts\DU-ClientUI-20270102\full-b.log` 和 `verify-quhkqb3j/`。屏外 Vulkan Mobile 与 OpenGL Compatibility，Dummy 音频、固定 60 Hz 步进、关闭垂直同步。

- 触摸覆盖多指、取消、失焦、系统返回、原生文本框聚焦、滚动与轻点、ZIP 导入、快速切换主题和 844×390 模拟安全区。未游玩筛选异步重建后，跨设置返回保持第 8 行、列表位置 848.3 和相同差分。校准有 8 个有效样本，暖身、越窗和同拍重复不计入。
- 三档动效均验证暂停和恢复倒数期间媒体冻结，菜单采样在倒数前还原。触摸测试谱 FC 940,000 分，重开 AP 1,000,000 分。分析和桌面成绩图通过，AUTO 不记成绩，BLEED 失败进入结算。
- [抗锯齿](<../../game-ui.md#sampling>)以同一斜边的平均绝对偏差计，单位为物理像素。节能到高档，宽 1408 为 0.2516 → 0.0297，1920 为 0.2496 → 0.0309，844 为 0.2472 → 0.0331。OpenGL 宽 1408 为 0.2516 → 0.0146。确认 24 张主题贴图带 mipmap。四主题运动矩阵最大绝对差 `3.8147×10⁻⁶`，8 张参考层的 RGB 平均绝对差 0.868–2.325（0–255），遮罩分歧最多 0.242%。
- 大曲绘滚动 200 帧，帧间隔中位数 2.79 ms、P95 5.55 ms、最大 9.83 ms。此数据只描述本机测试条件。`client-ui.jpg` 为六屏拼图，`verify-quhkqb3j/shots/client-review.mp4` 为 1920×1080、60 fps、3,718 帧的无声实录，SHA-256 为 `22167c9d556857a6d5f14f2e92d7b13226b8d935bb6849c868ca0239da5db74e`。

### 导出与跟踪范围

- 从独立临时索引构造无 `testdata` 的验证工程。Android ARM64 仅执行 `--export-pack`，PCK 362 项，SHA-256 为 `f25bd20333655c27e7c11b655c9e0359aa8738e637e6c1c41614c3a89016036c`。66 个导入文件与下述 Windows 包和 [Public 清单](<../../../release/apk-policy.json>) 逐一一致，另核对 12 个原始文件的哈希和 57 项包内非空要求。APK 外层、平台启动图标、原生库、签名及安装未验。iOS 仅做 `GODOT_IOS` 条件编译。
- Windows 录制组件原生 CTest 1/1，`client/tests/verify-video-capture.ps1` 通过。一次冷导入在编辑器退出时出现 `0xc0000005`，换新临时工程完整复跑通过。`capture-f` 的 PCK 有 189 项，98 个必需根资源齐全，字节、依赖与挂载加载通过，SHA-256 为 `e728aa3892a015bd5f2c7c298da5b2e0984c55792001160cf214517a60a43304`。以 72、0、61 帧试听录制，原生管道和 FFmpeg 全程解码通过。有效视频依次 732、1,577、1,650 帧，每声道 585,600、1,261,600、1,320,000 个采样。三次均无玩家设置或成绩写入。
- 本机旧稿、评审工具、临时文档和双击入口均不在 Git 索引。原稿和预览副本转存至 `E:\CodexArtifacts\DU-ClientUI-20270102\retired\workspace`，1,887 个文件（250,388,862 字节）逐一核对哈希。`before-integration.zip` 184 项，SHA-256 为 `8f8857730b656a9d4da903e14688bb073c9f898c420d1d2f49237de8e48dbb23`。保留设计源和当前核对用的矩阵及图层，旧过程帧转存，已核对的重复解包文件去重。本机证据不参与构建。D 盘可用空间从约 0.45 GiB 增至 6.70 GiB。旧稿批量删除被自动审批拒绝，已改为可恢复的转存。E 盘另有 7,301 个相同内容的临时测试副本（逻辑体积约 2.13 GiB），自动审批拒绝删除，原样保留，清单见同一证据目录的 `qa-duplicate-files.json`。
- **待验范围**　Android / iOS 真机横屏握持与遮挡、安全区、多指、软键盘、系统返回及切后台、ZIP 授权、成绩图保存与拒绝授权、帧耗和音频延迟。未连接生产服务器验证上传，未做正式发布验包。舞台进一步主题化、首页音乐和界面音效留到后续。
