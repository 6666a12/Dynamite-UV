# 构建、录制、发布与站点工具

命令以 `community` 根目录为起点。下文列出可直接运行的入口；导出策略、包身份和验收证据分别见[发布流程](<../../docs/releasing.md>)和[验证记录](<../../docs/verification.md>)。本地工具不会发版、上传附件或审批分发。唯一会部署的流程是独立的 [GitHub Pages 工作流](<../../.github/workflows/pages.yml>)，只部署静态网站，不创建产品 Release。

## 日常验证与结构门禁

| 入口 | 输入、结果与边界 |
| --- | --- |
| [`python -B tools/verify.py`](<../verify.py>) | 产品非图形总入口；需要 Python、Git、.NET 9/10 SDK 和 NuGet 依赖。`--configuration Debug\|Release` 默认 Debug，依赖已还原可加 `--no-restore`。构建客户端、舞台、Shell、Storyboard CLI、C# 示例及 C++ SDK 的托管测试宿主；运行文档列出的回归与 `git diff --check`，遇第一个非零退出即停，全部完成才打印 `VERIFICATION PASS`。会写常规构建/临时产物，默认回归会开隔离的本机回环 HTTP，但不连接真实 PostgreSQL、不启动 Godot、不导出或部署。覆盖以 [Windows 产品 CI](<../../.github/workflows/product-verification.yml>)和[分项命令](<../../docs/verification.md#非图形复验命令>)为准；原生启动器测试需要 Windows x64 工具链，便携卸载测试需要 Windows PowerShell。 |
| [`python -B tools/architecture/check.py [--report]`](<../architecture/check.py>) | Python 标准库；读[策略](<../architecture/policy.json>)列出的 `.csproj`、显式源码链接和 C# 源目录，输出门禁结果；`--report` 另列行数，不设行数上限。只读，不启动引擎；见[结构检查说明](<../architecture/README.md>)。 |

## Windows x64 制谱器候选包

[打包 README](<../editor-release/README.md>)维护当前固定测试 profile、裁剪选项、模板、卸载和可选录制组件。候选包不是公开发行批准，已有测试包不因本工具存在而换版。

| 入口 | 输入、结果与边界 |
| --- | --- |
| [`python -I tools/editor-release/build.py`](<../editor-release/build.py>) | Windows x64；Python 3.11+、Godot 4.7.1 Mono 与 Windows 导出模板、.NET 9/10 SDK、MinGW-w64 x64。传 `--godot`、`--dotnet-root`、`--cxx` 和不存在的 `--output`；执行导出、托管发布及资源检查，生成本地候选目录（Shell、舞台、启动器、清单/hash 和许可），失败可能留下部分产物。固定测试基线须显式选 `--profile windows-x64-test-v1` 并提供匹配的 `--stage-template`；默认不是精简 profile。`--with-video-export --capture-native <dir>` 添加可选录制组件；QA 变体还须显式 `--capture-qa`，且**候选输出**在仓库的 `.tmp/` 下。不会安装、签名或上传。 |
| [`python -I tools/editor-release/build_template.py <source>`](<../editor-release/build_template.py>) | 用 Git 核验独立的 Godot 4.7.1 源码 checkout 的固定 revision 和已跟踪文件状态，再用隔离 Python/SCons 环境（`--python`）及 MinGW-w64 构建 Windows x64 定制 Mono 模板。产物在上游 build 树；不安装或替换全局模板，不能用不可信的上游源码。 |
| `DynaMakerUV.exe`（[启动器源码](<../editor-release/launcher.cpp>)） | 从完整候选目录启动 Windows 编辑器；优先探测可用系统 .NET 10 x64，再试随包兜底。`--launcher-check` 仅探测，`--bundled-runtime` 强制包内，`--launcher-wait` 等待 Shell；可能写 `%LOCALAPPDATA%/DynaMakerUV/logs/launcher.log`。不安装或自动更新。 |
| [`python -I tools/editor-release/verify_launcher.py <candidate>`](<../editor-release/verify_launcher.py>) | 需要完整 Windows 候选包、包外兼容 .NET 10 x64，以及可写的启动日志目录。读取包身份和新增日志，启动两条运行时选择路径并跑 Shell 无窗口回归；不证明无 .NET 干净机器可用。 |
| [`python -I tools/editor-release/verify_stage.py <stage.exe>`](<../editor-release/verify_stage.py>) | 启动已导出 Windows 舞台及同目录依赖，发送 stdin IPC `audioSnapshot`，检查 ready、匹配的回包和干净退出。也是定制/裁剪 stage 的构建子步骤；不替代 HWND/GPU 验收。 |
| [`python -I tools/editor-release/measure.py <candidate> […]`](<../editor-release/measure.py>) | Python 标准库，无 Windows/引擎依赖；读取一个或多个解包目录，打印分组和总大小的 JSON（含 DEFLATE level 6 的实际 payload 字节，不计 ZIP 头）。不写归档。 |
| [`Uninstall.cmd`](<../editor-release/Uninstall.cmd>) / [`uninstall.ps1`](<../editor-release/uninstall.ps1>) | **在目标候选包内**关闭编辑器后执行。需 Windows PowerShell，遵守系统执行策略；读取 `distribution.json` 与 `files.sha256.json`，确认后移除符合清单和哈希的程序文件，不移除包根、额外或已修改文件和用户配置。`-CheckOnly` 只预检；`-ConfirmRemoval` 仅用于可抛弃测试夹具。无需提权，不改注册表。 |
| `python -B -m unittest discover -s tools/editor-release -p test_capture_build.py`（[用例](<../editor-release/test_capture_build.py>)） | 合成暂存目录/导出输入覆盖资产、PCK 和原生变体/hash 校验；不调用 Godot 导出。总验证会运行。 |
| `python -B -m unittest discover -s tools/editor-release -p test_launcher.py`（[用例](<../editor-release/test_launcher.py>)） | Windows x64；用 MinGW-w64 或 MSVC 把[测试宿主](<../editor-release/launcher_test_host.cpp>)编译到临时目录，再执行合成 Win32 子进程及日志故障回归，不需要真实包、界面或 .NET 安装。总验证会发现；Windows CI 缺工具链时失败。 |

构建内部件不当作手动入口：[录制隔离/输入校验](<../editor-release/capture_build.py>)、[PCK 审计](<../editor-release/capture_pck.py>)、[临时项目资源探针](<../editor-release/verify_resources.gd>)、[裁剪 props](<../editor-release/stage-trim.props>)与[targets](<../editor-release/stage-trim.targets>)、[固定测试配置](<../editor-release/test-profile.json>)。

## 谱面视频：Windows 原生录制组件

- **谱面视频导出**：候选编辑器的「文件 → 导出谱面视频」需要按[可选录制组件说明](<../editor-release/README.md#optional-chart-video-export>)打包，且本机有兼容 FFmpeg。编辑器为当前差分准备隔离快照、启动有 GPU 窗口的录制进程并在校验后写 MP4，不安装或分发 FFmpeg；见[制谱器操作与限制](<../../docs/dyna-maker-uv.md#导出谱面视频windows-内测候选>)。
- **维护者构建**：[原生 CMake 项目](<../gameplay-capture/native/CMakeLists.txt>)限 Windows x64。依[原生 README](<../gameplay-capture/native/README.md>)准备固定版本 Godot Mono 的本地 SDK dump、对应 `godot-cpp` checkout、CMake 3.24+、Ninja 和 x64 编译器，再 `cmake -S tools/gameplay-capture/native -B <build> …` / `cmake --build <build>`。输出 DLL、GDExtension 描述和变体/hash 三件套，交给 `build.py --capture-native`；CMake 不下载依赖，也不在普通游戏中注册扩展。
- **原生回归**：`ctest --test-dir <build> --output-on-failure` 执行 `uv_stream_test`（[夹具源码](<../gameplay-capture/native/stream_test.cpp>)）。在 Windows 使用本机命名管道测试背压、帧与音频配对、断开和 EOF，不启动 Godot/GPU。MovieWriter、Matroska/管道/队列实现、构建 profile、GDExtension 描述和变体写入器都是构建内部件，不是另一个录制 CLI。
- 旧 AVI 样片流程已退役；[兼容说明](<../gameplay-capture/README.md>)保留历史入口，不能用旧命令或历史证据当作当前录制组件验收。

## Android APK 门禁与发布回归

| 入口 | 输入、结果与边界 |
| --- | --- |
| [`python -B tools/release/check_apk.py --mode public\|internal --apk <file>`](<../release/check_apk.py>) | 对**已导出**的 APK 做最终只读检查。需要 Python 标准库和 Android SDK `apkanalyzer`（可用 `--apkanalyzer` 指定）；Public 还需 `apksigner` 和环境中的产品证书 SHA-256 pin。按默认 [APK policy](<../../release/apk-policy.json>)或显式 `--policy` 校验、打印身份和 SHA-256，失败返回非零；不构建、不签名、不上传。Public 必须从 clean worktree 导出，Internal 仅限受控测试、不得公开分发，见[发布流程](<../../docs/releasing.md>)。 |
| `python -B -m unittest discover -s tools/release/tests -p "test_*.py"`（[测试目录](<../release/tests/>)） | Python 与 Git；综合源码合同、APK/Android SDK 模拟夹具、品牌和资产来源、架构、桌面裁剪/导出/卸载、站点及服务工具回归。只使用受控夹具/模拟；卸载用例只在有 Windows PowerShell 时执行，不证明最终包已验。由总验证发现，可用 `-p` 选择单个模块；真实签名、导出和数据库/管理员操作不在这一套。 |

[`godot_project.py`](<../release/godot_project.py>)是 APK 门禁使用的 Godot 项目二进制 feature 解析器，不是命令行工具。

## 静态站点

[网站说明](<../../docs/website.md>)维护本地预览、资产来源/hash 和 Pages 流程。普通站点检查无需 npm、字体构建依赖或联网。

| 入口 | 输入、结果与边界 |
| --- | --- |
| [`python -B tools/site/check.py`](<../site/check.py>) | 读[站点公开树](<../../site/>)及[资产清单](<../site/assets.json>)；检查白名单、哈希、二语页面和链接、字体覆盖声明和 WAV 规格，打印 PASS 或失败列表，不写文件。Pages 部署前直接运行；总验证通过[站点测试](<../release/tests/test_website.py>)覆盖该检查。 |
| [`python -B tools/site/generate_practice.py <output.wav>`](<../site/generate_practice.py>) | Python 标准库，不读外部音频；生成 16 秒的原创 120 BPM 单声道 PCM 练习节拍，创建父目录、覆盖同名输出。重建公开资源后核对清单 hash。 |
| [`python -B tools/site/generate_cjk.py [--source <woff2>] [--output <woff2>] [--check]`](<../site/generate_cjk.py>) | 仅重建/深查需要[固定字体依赖](<../site/requirements-fonts.txt>)。根据站点文字与常用字，从固定 hash 的 Adobe 原字体生成站点 WOFF2（默认写并覆盖当前子集），输出 SHA-256 和 `extraCharacters`，由维护者核对并同步清单。`--check` 仅读现有子集，不需要原始字体；普通 Pages 检查不调用该生成器。 |

## v2.1 自定义曲线原生专项

以下回归不属于总验证。使用合成谱和隔离的用户目录；Godot 实跑须按[启动约定](<../../docs/verification.md#运行截图和录屏>)先确认可运行，再显式传 `--ready`。Windows 实跑路径只接受无其它 Godot/编辑器/游戏进程的环境，不代替用户结束它们。

| 入口 | 输入、结果与边界 |
| --- | --- |
| [`python -B tools/verification/custom_curve_native.py`](<../verification/custom_curve_native.py>) | `prepare <new-dir>` 仅创建合成 v2.1 谱、WAV 和独立对照数据，不运行引擎。`run <dir> --ready [--godot <exe>] [--only all\|game\|stage]` 需要已构建/导入的 Debug 游戏或舞台及 Windows Godot 4.7.1 Mono 的实际 EXE（非 `_console.exe` 包装器）；串行执行 Mixer/Auto、Hold 轮廓、Scroll 或舞台更新 IPC，输出新运行目录下的日志、逐帧轨迹、程序集 hash 和状态。 |
| [`python -B tools/verification/custom_hold_contact_native.py <new-dir> --ready`](<../verification/custom_hold_contact_native.py>) | Windows Godot Mono（可用 `--godot` 指定）及已构建/导入的 Debug 客户端；生成回摆 Hold 和直线对照谱与静音 WAV，4/30/60/64 FPS 无窗口串行重放，输出程序集 hash、输入轨迹、判定和日志。 |

两项共享[合成触摸注入驱动](<../verification/custom_curve_game_driver.gd>)，不是独立操作入口；历史数据见[原生曲线与 Hold 回归记录](<../../docs/archive/reports/2026-11-09-25-verification.md#6047-fixes>)。结果不替代可见窗口、GPU 像素、听感或真机触摸验收。
