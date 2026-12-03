# 制谱、Storyboard 与回归工具

命令从 `community` 根目录运行。本文索引可运行入口和参数；格式、操作步骤和已有验证结果分别查对应专题及[验证记录](<../../docs/verification.md>)。默认非图形检查用 [verify.py](<../verify.py>)，不会启动 Godot 或连接真实 PostgreSQL；本页另列不在默认检查内的专项和窗口工具。C# 入口用 `dotnet run --project <项目> -- <程序参数>`（不是 `dotnet test`）；项目目标通常为 `net9.0`，服务端回归为 `net10.0`。`-c Release` 用于性能测量；依赖已还原可加 `--no-restore`，已有对应构建可用 `--no-build`。Python 工具按 `python -B <脚本> …` 运行。

合成夹具与手工制作的 `.uvsb` 也要按正式流程审查，不能据此认定可发行。第三方研究素材、`client/testdata/` 及由它们生成的谱包和录像仅限受控开发/Internal；不要提交、上传商店或混入 Public。会启动引擎的查[运行约定](<../../docs/verification.md#运行截图和录屏>)，先关闭残留 Godot，再执行明确授权的本机运行。

## 谱包命令

项目：[ChartTool.csproj](<../chart-tool/ChartTool.csproj>)。CLI 分派和退出码见 [Program.cs](<../chart-tool/Program.cs#L11-L117>)；格式以 [v2](<../../docs/chart-format-v2.md>)、[v2.1](<../../docs/chart-format-v2.1.md>) 为准。正常或帮助为 `0`，数据或执行错误为 `1`，参数错误为 `2`。帮助：`--help`、`-h` 或 `help`。

| 程序参数 | 用途、输出与限制 |
| --- | --- |
| `audit-legacy <pack-dir>` | 只读审核本地 legacy 目录包，报告包和各差分的可转换状态、判定数、同押、BPM 连续性及跨 BPM 持续音；任何阻塞使整个包失败。 |
| `convert-legacy <pack-dir> --out <dir> [--revision N]` | 写出 v2 元数据、谱面并复制包内录音和可选封面。修订号默认 `1`，须是正的 JSON 安全整数。目标必须不存在、不能在源包内，父目录必须存在；先写同级暂存目录，再改名，不覆盖源包或已有目标。见[写包](<../chart-tool/V2Writer.cs#L136-L204>)。 |
| `validate-v2 <pack-dir>` | 只读验证本地 v2 目录包，输出包标识、差分及判定数。拒绝链接和大小写路径冲突；仅探测 RIFF/WAVE 时长，其他音频保留未探测警告，不是解码、演出或发行验证。 |
| `digest <pack-dir> --chart <chart-id>` | 按精确 ID，在同一包校验后读该差分的录音字节，输出算法、包和差分 ID、规则集、音频 SHA-256、Gameplay Digest；不写盘。见[校验与摘要](<../chart-tool/V2Commands.cs#L5-L82>)。 |
| `self-test` | 默认 `verify.py` 调用；只用仓库中的[合成 legacy 谱包](<../chart-tool/Fixtures/legacy-v1-synthetic-pack/>)和临时输出，检查确定性、失败不发布、校验和 Digest，不用真实素材。解析、转换模型和写出类不是独立 CLI。 |

制谱器的 [ChartEditor.Core.csproj](<../chart-editor-core/ChartEditor.Core.csproj>) 是库，供原生舞台、Avalonia Shell 和测试引用；没有 CLI。它承载文档命令、包保存/恢复、对轨/时间及舞台模型。工作流与包边界见[制谱器说明](<../../docs/dyna-maker-uv.md>)。

## 默认非图形回归与可选专项

| 入口 | 默认覆盖和资源边界 |
| --- | --- |
| [CoreTests.csproj](<../core-tests/CoreTests.csproj>) | 断言式可执行回归，检查 shared、局部纯 C# 客户端模型、谱面、玩法、存档、音频和 Storyboard；默认用合成夹具，打印 `ALL TESTS PASSED` 或失败并非零退出。 |
| [ChartEditorTests.csproj](<../chart-editor-tests/ChartEditorTests.csproj>) | 文档、命令、精确时序、媒体、写包和恢复、预览模型与舞台索引；默认合成夹具、自建临时目录及测试子进程，成功打印 `EDITOR TESTS PASS`。不启动 Shell 或 Godot。 |
| [ServerTests.csproj](<../server-tests/ServerTests.csproj>) | 默认测试客户端网络、上传状态、媒体验证边界和真实 Kestrel HTTP；只绑定 `127.0.0.1` 随机端口，不连接实际数据库、生产或外网。不启动 Godot；打印 `PASS`/`FAIL` 并以退出码判定。 |
| [StoreBrowseTests.csproj](<../store-browse-tests/StoreBrowseTests.csproj>) | 无程序参数；只用内存中的包记录、收据和伪 transport 任务，覆盖分页、筛选、来源隔离及迟到响应。成功打印 `STORE BROWSE TESTS PASS`；不访问示例 URL。 |
| [谱面统计输出回归](<../chart-stats-tests/test_chart_stats.py>) | `python -B -m unittest discover -s tools/chart-stats-tests -p test_chart_stats.py`。Python 标准库 + Git；用临时仓库和合成谱，不执行真实语料统计。检查显式输出、新文件、允许位置及不修改受跟踪摘要。实际报告入口是 [chart_stats.py](<../chart_stats.py>)。 |
| [菜单 QA 门禁回归](<../client-menu-qa/test_run.py>) | `python -O -B -m unittest discover -s tools/client-menu-qa -p test_run.py`。模拟进程和输出，覆盖 AVI 和客户端结果门禁；不会启动 Godot。窗口及无窗口生效行为另见[下节](<#客户端菜单-qa>)。 |

**CoreTests**（[参数入口](<../core-tests/Program.cs#L17-L63>)）：`--storyboard-only` 只跑纯数据演出回归；`--storyboard-benchmark` 独立生成合成场景，打印解析、编译、乱序采样耗时和分配量，不测 GPU；`--dev-testdata <packs-dir>` 在默认测试之上增加本地开发谱的只读计数，不能作公开门禁。三个选项互斥。见[演出复跑](<../../docs/storyboard-runtime.md#样片与复跑>)。

**ChartEditorTests**（[参数入口](<../chart-editor-tests/Program.cs#L8-L45>)）：不带参数跑默认全套，定向开关单独使用。

| 程序参数 | 定向用途 |
| --- | --- |
| `--editable-save`、`--writer-recovery`、`--author-recovery`、`--author-intent` | 分别测合并/保存冲突、写包事务中断、未保存稿恢复、作者意图与删除/绑定。恢复回归启动并强杀自己创建的夹具子进程。 |
| `--preview-audio`、`--stage-static-tests`、`--curve-cache-tests` | 分别测预览音频、更改后静态舞台候选与显示槽、公式缓存与无效输入；不测实际听感、窗口或 GPU。 |
| `--timing-import`、`--video-export-snapshot`、`--difficulty-workflow` | 分别测离线时序导入、视频导出所用谱包快照（不录制）、差分工作流及媒体历史。 |
| `--persistence-output <new-dir>` | 只跑保存生命周期，保留合成包、媒体和 `expected.json`，必须指定新目录；见[专项复验](<../../docs/verification.md#谱包保存读取专项复验>)。 |
| `--curve-cache-benchmark`、`--stage-static-benchmark` | 两个独立、建议 Release 的 CPU 基准。前者打印 64/65/128 条曲线的文档命令、快照编解码/适配耗时和编译计数；后者打印 1 千/1 万/5 万音符的索引、查询和显示槽模拟结果。都没有窗口、IPC、GPU 或统一性能合格线。 |

`--writer-crash-child <fixture-dir> <point>`、`--author-recovery-child <fixture-root> <phase>` 和 `--verify-persistence-child <package> <manifest>` 是上述测试自启的内部协议，不用于手工运行或指向真实谱包。当前没有通用帮助或严格未知参数拒绝，不要将任意旗标与 `PASS` 当作相应专项已执行。测试类、`*TestSupport` 和 fixture 只被回归入口调用。

[原生编辑舞台时钟冒烟](<../chart-editor-tests/native_clock_ipc_smoke.py>)：`--godot <Mono console>`，先构建 Debug 原生舞台，沿用正常 .NET 环境。Python 标准库生成临时 PCM/谱面，启动真实 **headless** Godot，经 IPC 检查 BPM、暂停、后跳、曲尾与音频复用。其他 Godot 在运行时拒绝启动，只结束自己启动的进程；独立于默认回归，不替代窗口流畅度验收。

**ServerTests**（[参数入口](<../server-tests/Program.cs#L12-L44>)）：`--store-login-intent` 只跑商店登录意图及前置配置拒绝；`--postgres` 用 `DYNA_TEST_POSTGRES` 指定专用回环 PostgreSQL/`CREATEDB` 测试角色，新建随机数据库并在结束时删掉测试自建数据库，媒体集成另需本机 FFmpeg/FFprobe。`--local-mock-download` 应通过经明确授权的 `python server/dev.py mock-download` 调用；仅允许 `127.0.0.1:55432/dynamite` 本机开发库，会写入/复用合成发布，保留禁用的临时测试账号和审计，不是无副作用回归。两者不要用于生产，详见[服务端说明](<../../server/README.md>)。`--media-cancellation-worker <marker-path>` 是媒体验证的内部模拟进程，写入 PID 标记并等待，不能当公开命令。不要组合这些模式；当前未识别旗标可落入默认测试。

## UVSB 工具与作者 SDK

| 入口 | 参数、边界与权威说明 |
| --- | --- |
| [StoryboardTool.csproj](<../storyboard-tool/StoryboardTool.csproj>) | `check <file.uvsb> [--json]` 只查源；`check-pack <pack-dir> [--chart <exact-id>] [--json]` 检查本地 v2 绑定、声明和预算。不写输入或运行作者程序；未绑定差分不是错误。`--help`/`-h`（可在子命令后用）及顶级 `help`。结构化输出、退出码和未覆盖的完整解码见 [CLI README](<../storyboard-tool/README.md>)。 |
| [CLI 冒烟](<../storyboard-tool/smoke_cli.py>) | `--configuration Debug\|Release`（默认 `Debug`）。要求先构建相同配置的 CLI；用临时合成包检查输出、退出码、诊断位置和输入不变，已在默认验证中运行。 |
| [StoryboardSdk.csproj](<../storyboard-sdk/StoryboardSdk.csproj>) | .NET 库，无 CLI；可信作者宿主调用 `StoryboardBuild.Run` 等 API，离线交付新附件目录或新绑定谱包，不改输入、不转码/执行谱包内代码。见 [C# README](<../storyboard-sdk/README.md>)和[完整 API](<../../docs/storyboard-sdk-v1.md>)。 |
| [StoryboardSdkDemo.csproj](<../storyboard-sdk-demo/StoryboardSdkDemo.csproj>) | `<new-output-directory> [--hud\|--sweep]` 或 `--help`/`-h`。Switchyard 使用原创合成谱、音频和图集，生成一个新绑定包，目标父目录须已存在。`--hud` 增加游玩界面轨道，`--sweep` 增加错峰与脉冲样例，均不启动 Godot。见 [Switchyard README](<../storyboard-sdk-demo/README.md>)。 |
| [富文本作者工具](<../storyboard-text/README.md>) | 在同一作者程序用 `<new-output> --typography <python> [regular bold display]` 生成 Lumen Type Foundry；`--typography-plan` 输出供 C++ 复用的 PNG 与内部清单。Python 依赖可选；核心默认测试不启动 Python。`CoreTests --storyboard-typography <gallery-pack>` 检查已生成的严格谱包。`--typography-materials <python> <variable-font> <texture.png>` 生成 Chromatic Type Lab，亦可用 `--typography-materials-plan` 交接；`CoreTests --storyboard-typography-materials <pack>` 验证新样片。 |
| [StoryboardCppHost.csproj](<../storyboard-sdk-cpp/host/StoryboardCppHost.csproj>) | `<worker-executable> <project-directory> <new-output-directory> [--pack <dir> --chart <exact-id>] [--seed <uint64>] [--timeout-ms <1..300000>]`，亦可 `--help`/`-h`。两个绑定参数须成对。仅运行明确选择并信任的作者 worker（拥有当前用户权限，**没有沙箱**）；不编译、下载或执行谱包附带的程序。输出新附件目录或绑定副本。头文件及 [CMake](<../storyboard-sdk-cpp/CMakeLists.txt>) 的 `du::storyboard` 是接口库；`-DDU_STORYBOARD_CPP_BUILD_EXAMPLE=ON` 可选编译双语言夹具 worker。见 [C++ README](<../storyboard-sdk-cpp/README.md>)及[协议](<../storyboard-sdk-cpp/PROTOCOL.md>)。 |
| [双语言对照](<../storyboard-sdk-cpp/examples/run_parity.py>) | `--work-dir <new-or-empty> --cxx <C++20 compiler> [--dotnet <command>]`。依赖 Python、C++20 和 .NET SDK；编译两端，比较共享采样和非脚本文件，保留工作目录。其 [ParityManaged](<../storyboard-sdk-cpp/examples/managed/Program.cs>) 可执行助手接 `prepare <pack>`、`build <project> <pack> <new-output>` 或 `verify <managed-pack> <cpp-pack>`；无需直接运行原生 worker。 |
| [C++ 宿主传输回归](<../storyboard-sdk-cpp/tests/check_transport.py>) | `--compiler <clang++/g++> [--configuration Debug\|Release] [--no-build]`，默认 `Release`。临时目录中编译并运行仓库的协议/作者语义夹具；`--no-build` 只跳过构建托管宿主，仍编译 C++。两套 C++ 回归均不需要 Godot 或 FFmpeg。 |
| [Omega ProtocoL 样例](<../storyboard-sdk-cpp/examples/omega-protocol/README.md>) | `prepare.py --pool <local-zip> --work-dir <ignored-dir>` 校验本地官方赛事输入，输出 `author`/`base-pack`，再将该专用 C++ 作者 worker 交给宿主生成 `result`。独立 [OmegaProbe](<../storyboard-sdk-cpp/examples/omega-protocol/verification/Program.cs>) 接 `<generated-v2-pack-root>`，按共享采样器核对全曲。需 Python、Pillow 或 FFmpeg、C++20、.NET；不下载官方素材，不将成果用于 Public、商店或公开样例。 |

[作者产物集成回归](<../storyboard-sdk-demo/check_authoring.py>)从空目录生成 Type／Sweep／Typography／Materials 四份样片，再按正式读取流程采样；[原生文字对等检查](<../storyboard-sdk-cpp/tests/check_text_parity.py>)比较 C++ 与托管放置行为。两项在独立的 `storyboard-authoring` CI 作业中运行，不给默认无图形验证增加字体依赖。

## Storyboard 测试素材、对照与测量

[Prism Relay README](<../storyboard-demo/README.md>)集中维护原创建包、差分 ID、播放观测点和视频复跑步骤；[运行说明](<../../docs/storyboard-runtime.md>)解释预算、画面和采样限制。这里的生成结果、日志、影音都放忽略的本机目录，通常为 `.tmp/`。

### 原创谱包生成（不启动 Godot）

| 脚本 | 参数与产物 |
| --- | --- |
| [generate.py](<../storyboard-demo/generate.py>) | `[--output <new-or-empty-pack-dir>]`，默认 `.tmp/storyboard-demo/prism-relay`。Python 3.10+、Pillow。合成音频、图像、绑定及六个差分（含 100/500/1500 同屏压力）；不读外部素材，不覆盖文件。 |
| [generate_motion_fixture.py](<../storyboard-demo/generate_motion_fixture.py>)、[generate_fragment_fixture.py](<../storyboard-demo/generate_fragment_fixture.py>) | 各接 `[--output <new-or-empty-pack-dir>]`，默认 `.tmp/storyboard-demo/` 下 `motion-fixture`、`fragment-fixture`。同 Python/Pillow 环境；复用原创谱面/音频与仓库手写 UVSB，各产独立包。 |
| [generate_text_fixture.py](<../storyboard-demo/generate_text_fixture.py>) | `[--output <new-or-empty-pack-dir>] [--font <licensed-otf-or-ttf>]`。使用与富文本烘焙相同的整行整形和字墨栅格化后端生成独立文字谱包，只交付 PNG 和 UVSB，不拷贝字体。与 Switchyard `--sweep` 一起跑 `CoreTests --storyboard-author-samples <type-pack> <sweep-pack>`，见 [Type Study](<../storyboard-demo/README.md#type-study-title-typewriter-word-highlight-and-karaoke>)。 |
| [generate_streaming_fixture.py](<../storyboard-demo/generate_streaming_fixture.py>) | `[--output <new-pack-dir>]`，默认 `.tmp/storyboard-demo/streaming-fixture` 且不能已存在。只用 Python 标准库，生成五个合成差分，供[驻留原生场景](<../../client/scenes/verification/storyboard_residency.tscn>)检查槽位、内存压力和降级。 |
| [generate_video_fixture.py](<../storyboard-demo/generate_video_fixture.py>) | `--output <new-or-empty-pack-dir> [--ffmpeg <exe>]`，默认找 PATH。另需 Pillow 和本机 FFmpeg 的 `libx264`、`libx265`、`libaom-av1` 编码器；只从合成输入写 720p30/1080p60 的静音 MP4 及严格 v2 包。 |

### Windows Godot 专项

需要已构建且导入资源的 Debug 客户端及 Windows Godot Mono 控制台程序。前两项使用正式 `client` 工程，不像菜单 QA 那样复制客户端和隔离整个用户数据；用本机开发夹具和受控设置，不在实际玩家环境运行。Godot 路径可用 `--godot <exe>` 覆盖。

- [verify_windows.py](<../storyboard-demo/verify_windows.py>)：`bench` 或 `capture`，均须 `--pack <prism-relay> --output <new-or-empty-dir>`，可 `--gpu-index` 和 `--no-batch`。`bench` 用固定压力差分和 Off 控制组，支持 `--rounds`（默认 3）及 `--compare-batch`；后者与 `--no-batch` 互斥。`capture` 用 `--chart`（默认 `demo-replace`）、`--frames`（默认 1218、60 FPS）、`--off`，产生 AVI 和日志。
- [profile_windows.py](<../storyboard-demo/profile_windows.py>)：真实 framebuffer / GPU 对照，必传 `--pack --chart --seek --from --until --output`（时间为原始媒体秒，输出路径须新建）。`--flat` 提供同身份零精灵对照包；可重复 `--case` 指定对照，常用 `off`、`flat`、`on`、`redraw-hits`、`legacy-inputs`、`retained-links`、`cached-stage`、`flat-stage`。`--resolution --screen --gpu-index --fullscreen --cap --fall-speed-level --rounds` 控制现场条件；`--render-thread safe|separate`，`--phases` 仅配 `safe`。`--nvidia-monitor` 另用 PATH 上的 `nvidia-smi` 输出设备级 CSV。每轮写日志并检查实际目标、谱身份和样本，非发布门禁。`atlas` 已从现行入口移除，仅见[旧 eager 版实验](<../../docs/archive/reports/2026-11-storyboard-high-refresh.md#复跑要点>)。`video`/`video-low` 配 `--video-file`/`--video-low-file` 对照[历史 Theora](<../../docs/storyboard-runtime.md#历史-theora-视频试验>)，不测当前声明式 MP4。现行玩法对照见[验证说明](<../../docs/verification.md#游玩渲染试验开关>)。
- [verify_video_windows.py](<../storyboard-demo/verify_video_windows.py>)：`--pack <video-fixture> --output <new-dir> --ffmpeg <exe> [--chart <exact-id>]… [--headless]`。选差分可重复（默认全选）；隔离 AppData，记录固定时钟步进/回跳和实时日志。`--headless` 仍启动 Godot，只跳过 GPU 读回及实时游玩，不替代窗口或设备结果。见 [MP4 复跑](<../storyboard-demo/README.md#windows-mp4-video-fixture>)。

- [背景压暗像素回归](<../storyboard-demo/check_dim_pixels.py>)：`python -B tools/storyboard-demo/check_dim_pixels.py --output <new-dir>`。隔离用户目录，在正式游玩场景抓入场和稳态的 0／50／100% 帧，自动检查替换底、加色对象和前景判定线。依赖有实际 framebuffer 的 Windows Godot Mono 和 Pillow，不是 headless 或主观目测。

### 私有 Twin Bloom 对照与 AFTERLIGHT 独立样片

- [4K 本地谱转换](<../storyboard-demo/mania_local_chart.md>)：`mania_local_chart.py <osu> [--audio <local-file>] [--output <new-pack>] [--start-ms N --end-ms N] [--audit-only]`。专用玩法负载，保持原始毫秒与完整音频，时间窗口仅审计，不截取。转换需本机 `ffprobe`；审计只输出，不需录音。
- [本地 OSB 片段转换](<../storyboard-demo/twin_bloom_local_osb.md>)：`twin_bloom_local_osb.py [--osb <local-file>] [--chart-pack <base-pack>] [--output <new-pack>] [--start-ms N] [--end-ms N] [--line-width N] [--preview-budget] [--audit-only]`。用 Python/Pillow，从允许的 `.tmp/` 输入生成有限时长片段、PNG 和转换报告，不是通用 OSB 导入器；`--audit-only` 不写盘。
- [UVSB 本地片段检查](<../storyboard-demo/uvsb-local-check/UvsbLocalCheck.csproj>)：`<generated-excerpt-pack> [measurement-start-ms] [--preview-budget]`，独立只读探针。检查转换报告、PNG 头、UVSB 编译和逐毫秒对象计数，不等同通用 `check-pack`。转换和探针的 `--preview-budget` 只复现旧 eager 预算，不是现行流式档位。
- [驻留离线估算](<../storyboard-demo/residency_audit.py>)：`[--osb <local-file>] [--duration-ms N] [--decode]`，Python/Pillow，从本地 OSB/图像估算窗口和预算，打印 JSON；`--decode` 加串行 Pillow 解码计时。不写包、不开 Godot、不测 GPU。输入与基准见 [Twin Bloom 历史报告](<../../docs/archive/reports/2026-11-storyboard-twin-bloom.md>)。
- [AFTERLIGHT](<../storyboard-demo/particles/README.md>)：`demo.py prepare [--bundle <dir>]` 生成/重写原创 UVSB、PNG、WAV 和检查点（默认 `.tmp/afterlight-particles/bundle`）。`demo.py verify [--bundle <dir>] [--video <mp4>] [--ffmpeg <exe>] [--ffprobe <exe>] [--slice START COUNT]` 验证录制和原生帧，写 JSON 和检查点拼图；两者不启动 Godot，依赖以[样片 requirements](<../storyboard-demo/particles/requirements.txt>)为准。另有只读 [ParticlesCheck](<../storyboard-demo/particles/check/ParticlesCheck.csproj>) 接 `<generated-bundle>`；[独立 Capture 工程](<../storyboard-demo/particles/capture/project.godot>)由可见 Godot Mono 启动，`--` 后接 `<bundle> <ffmpeg-exe> <new-output.mp4> [start-frame count]`，写 MP4 与原生检查点，不启动正式客户端。

Storyboard demo 下的 `artwork.py`、`music.py`、`storyboard.py` 和粒子编舞是生成器实现，不是用户命令；`fixtures/` 存手写 UVSB。离线回归用 `python -B -m unittest discover -s tools/storyboard-demo -p "test_*.py"`；范围包括夹具、转换、驻留估算和 Windows 日志断言，不启动真实 Windows 窗口。全部发现会到达 [片段探针测试](<../storyboard-demo/test_uvsb_local_check.py>)：它在有 `dotnet` 时会构建 Release 检查器；只要某个 Python 专项，用 `-p` 指定单个 `test_*.py` 文件。默认 [verify.py](<../verify.py>)只运行 [Windows profile 的合成日志与参数回归](<../storyboard-demo/test_profile_windows.py>)，不会运行整套或打开窗口。

## 客户端菜单 QA

[菜单 QA README](<../client-menu-qa/README.md>)是复跑入口。`run.py --godot <Mono console>` 配 `--suite home|library|store|palette|calibration|song-load|all`（默认 `palette`）、`--prepare-only`、`--record`、`--fps`（默认 30）和 `--timeout`（默认 150 秒）。`all` 不含 `song-load`；`song-load` 单独 headless、拒绝 `--record`，可用 `--song-load-motion reduced|full`（默认 `reduced`）。`home` 不录制时也是 headless；其它单项默认开窗口。`--prepare-only` 仍会写隔离工程和夹具，但不会启动引擎或构建。

需要当前 Debug 程序集及已导入的正式资产。工具校验来源清单、生成原创夹具，在新 AppData / `user://` 下跑，商店只访问本次启动的回环服务；不读取 `client/testdata/`。输出 `.tmp/production-migration-qa/runs/` 下的 `manifest.json`、结果、日志和截图；录制校验 AVI，PATH 有 FFmpeg 才额外转换 MP4。只使用隔离测试凭据，不共享整个临时目录。`fixture.py` 和 `qa_driver.gd` 分别是夹具/模拟服务和注入的临时 Godot 驱动，不是单独命令。
