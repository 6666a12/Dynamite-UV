# 游戏、构建、网络与网站验证 · 2026-11-26 至 12-13

> 从验证页归档。执行结果、包身份和用户反馈只适用于文中标明的版本。路径按仓库根目录理解，本机产物不随克隆提供。现行状态与复验入口见[验证记录](<../../verification.md>)。

## 2026-12-13 双语网站

本地 `site/` 的中英文首页、游戏入门及制谱手册通过站点检查和 8 项网站回归。Edge 无头浏览器在 320、360、768、1366 像素宽度下检查六页加载及整页横向溢出，并在两种指南上检查目录搜索、空结果、清空和切换语言保留章节。三张工作台 WebP 均解码为 1600 × 1000，来源与哈希见[清单](<../../../tools/site/assets.json>)。本地浏览器证据在 `.tmp/uv-site-review-1213/`。未部署 Pages，未做手机真机、打印或用户验收。

## 2026-12-13 移动端 ZIP 导入

选曲页通过 Godot 4.7.1 的 DisplayServer.FileDialogShow 打开系统文件选择器，Android 使用内置 SAF 支持，沿用原有非 Gradle 导出预设。客户端 Debug 构建 0 警告，服务端回归通过。ZIP 测试覆盖根目录、单层目录、目录外文件、多包、重复项及商店默认模式拒绝外层目录。尚未验证 Android 导出、验包和真机操作，设备用例已并入上方集中回归清单。

## 2026-12-10 · 游戏内外观用户验收

- 用户确认本 session 当日完成的游戏内外观改动均通过，包括选曲卡片与滚动过渡、菜单顶栏局部流光、首页和设置页视觉调整。此项记录用户确认，不替代各功能条目中注明的自动验证或未覆盖范围。

## 2026-12-10 · 菜单顶栏流光

- 复用的顶部斜纹与局部流光已接入首页、设置、选曲、商店／账号、校准和配色页；完整模式流动，减弱／关闭模式静止，失焦暂停。`dotnet build client/DynamiteUniverse.csproj --no-restore` 通过，0 警告、0 错误；`git diff --check` 通过。
- 检查时 Godot 编辑器已打开选曲页，未启动第二个实例；Godot 着色器解析、GPU像素及六页实机观感未验，需在当前编辑器刷新后查看。

## 2026-12-10 · 选曲展开、换位与滚动联动

- Windows Godot 4.7.1 Mono 隔离窗口 逐帧选曲回归（`.tmp/production-migration-qa/runs/20261210-124803-song-layout-d2d0529c/result.json`）通过：首次展开及完整收起后重开有中间高度，直接换曲时卡片保持高度并与相邻行同时滑动，最后一首随原生滚动渐进露出整张卡；覆盖键盘反向、收起回焦点及筛选。既有曲库及试听窗口回归（`.tmp/production-migration-qa/runs/20261210-124823-library-010f3397/player.log`）通过。未验 Android 真机手感。
- 客户端 Debug 构建零警告、零错误；核心测试、架构检查和 9 项菜单 QA 离线门禁通过。

## 2026-12-10 · 游戏设置强调色、弧轨回弹与返回键

- Windows `python -B tools/verify.py --no-restore` 返回 `VERIFICATION PASS`；游戏构建 0 警告、0 错误。核心回归覆盖弧轨两端阻力、只加行间距、回弹收敛、滚轮反馈及可见位置的逆变换。菜单 QA 离线门禁通过 9 项。
- [设置弧轨窗口专项](<../../../tools/client-menu-qa/README.md>)已通过 `--prepare-only`。检测到已有 Godot 编辑器窗口，未启动实帧专项或关闭该窗口；着色器像素、六页返回键观感和移动设备手感未验。

## 2026-11-30 · 工具目录整理（Windows）

- 全仓非图形验证（`.tmp/tools-cleanup-verify.log`） `python -B tools/verify.py --no-restore` 退出 0；包含旧谱统计 5 项和 Storyboard profile 5 项，APK/Windows 发布辅助回归只用合成夹具，不出候选包。发布测试减少的 2 项仅对应退役的旧谱打包和分段下载脚本。
- [工具索引与档案](<../../../tools/README.md>)已核对本地链接、标题锚点和现行调用方；剔除[退役文件](<../../../tools/docs/retired-tools.md>)后未发现悬空现行引用。历史归档不改；没有打开 Godot 窗口、实际录制、重生成公开资产、读受控语料或部署。

## 2026-11-30 · ZIP 预检、Storyboard 帧表与启动器（Windows）

- Windows 全仓非图形验证（`.tmp/review-batch-5-final-verify.log`） `python -B tools/verify.py --no-restore` 退出 0，含新增启动器 6 项和共享 ZIP 安装回归。H2/H4 暂缓项见[交接](<../../handoff.md#待决策暂缓与静态疑点>)，未改相关实现。
- ZIP 回归（`.tmp/review-batch-5-zip-tests.log#L32-L40`）在 Windows／.NET 10 验证普通 ZIP（含最大长度注释）、单盘 ZIP64 与 1,024 项可正常提取；1,025 项、零项、声明与实际数量不符、目录字段越界或预检取消时不创建提取目录。没有改变解压大小预算或安装协议。单独的 net9.0 探针可编译，本机未装独立 .NET 9 运行时，未运行 .NET 9 专项（`.tmp/review-batch-5-net9/verify.log`）。
- Storyboard 隔离 Release 测试（`.tmp/m7-core-tests/storyboard-tests.log`）通过。96 次放置同一个 1,024 帧序列只保留一份帧表，并仍生成 98,304 个精确纹理使用区间；验证不同绑定不混用、各实例的播放锚点／绘制 ID／顺序不变。未做画面、GPU 或设备性能验收。
- [Windows 启动器合成用例](<../../../tools/editor-release/test_launcher.py>) 6 项通过。覆盖无日志环境、目录或文件打不开、实际写入故障、运行时优先级和真实 Win32 进程错误。原生 GUI 目标用 MinGW x64 搭配发布脚本参数编译通过；测试不弹窗，未验证真实发行包、无 .NET 干净机器或 MSVC 工具链。

## 2026-11-30 · Mixer 时长、Smooth 路径与同名录音（Windows）

- Windows 全仓非图形验证（`.tmp/review-batch-4-final-verify.log`）退出 0，最终客户端构建 0 警告、0 错误。核心测试覆盖相同文件名、大小和时间戳仍能识别差异，以及录音路径在解码回调中被替换时校验、PCM 和 Digest 仍来自同一份字节。
- 隔离 Release 核心回归（`.tmp/review-batch-4-isolated-core/verify.log`）通过：Mixer 的音频边界校验跨 BPM、覆盖不对齐的尾、50 ms 容差及合成超长路径；没有新增判定硬上限，极端长谱在游玩仍会展开。Smooth 的采样数值、接触边界、Digest 和 Mixer 实际判定回放与旧版一致；合成 16,384 段路径专项的 5 次中位数构造约 397 → 11 ms，校验约 2,255 → 6 ms。数字不代表整首加载或实机帧率。
- 无窗口选曲旧版反证（`.tmp/production-migration-qa/runs/20261130-225144-song-load-a7229aba/result.json`）：同路径且等大小的合成 WAV 被替换后，重新展开选中差分仍试听旧 PCM，功能断言失败。修复后 Reduced（`.tmp/production-migration-qa/runs/20261130-230125-song-load-0c7ee8bc/result.json`） 和 Full（`.tmp/production-migration-qa/runs/20261130-230141-song-load-c5304086/result.json`） 均通过：已准备的试听不变，重选拿到新 PCM，再次替换文件后 START 仍把准备好的 PCM 交给游玩播放器。无窗口游玩使用回退时钟，不输出游戏录音；未做设备听感、其他编码格式或发布包复验。测试运行在独立 `user://`，不读取受控曲库。

## 2026-11-30 · 制谱数据完整性、早判显示与工具门禁（Windows）

- 全仓非图形验证（`.tmp/review-batch-3-final-verify.log`） `python -B tools/verify.py --no-restore` 退出 0。编辑器合成夹具验证了合作写入在读盘期间被排除、外部程序临时替换又还原时，实际读入的 meta／谱面／Storyboard 索引不能混进旧基线；[失败的包设置](<../../../tools/chart-editor-tests/Documents/EditorRecoveryTests.cs#L277-L313>)保留旧导入代，恢复时仍取已保护的 WAV。未做真实断电或外部程序锁定验收。
- 早判 Godot 无窗口回归（`.tmp/review-batch-3-red-e74b0482/early-views.log`）在修复前因 Tap 重生退出 1；修复后（`.tmp/review-batch-3-native-0d345dd2/early-views.log`）退出 0，两种落速路径均验证 Tap 不重生、Hold 本体唯一且连线仍正常生成。两份 BLEED 着色器哈希一致，负坐标平方改为乘法；未做真实 GPU 像素对比。调试跳转的本机／在线资格用纯 C# 回归核对，未在发布包上演练 F12。
- 谱面统计 4 项回归通过：不默认输出、不覆盖摘要或已有文件，只写仓库外或忽略的本地目录；仅使用合成输入。谱面 CLI 自测通过，WAV 采用生产共享探测器，RIFF 报错和音频长度一致。未碰受控原始数据、未开可见窗口、未出包或改其他平台。

## 2026-11-30 · 游玩自然收尾、写盘重试与选曲修复（Windows）

- 全仓非图形验证（`.tmp/review-batch-2-verify.log`） `python -B tools/verify.py --no-restore` 退出 0，客户端构建 0 警告、0 错误。[尾段核心回归](<../../../tools/core-tests/Gameplay/GameplayEndConditionTests.cs>)覆盖音频、Storyboard、谱末 +2 秒各自最后结束，EOF 位置归零、校准、静音 Tap／Hold／Mixer 及固定帧回退；附带 SDK／视频容器用例验证允许超出录音范围的无声片段、仍拒绝源片越界。[BEST 持久化回归](<../../../tools/core-tests/IO/ScoreFilePersistenceTests.cs>)覆盖临时失败、重试耗尽后较低分重新触发，及损坏原件逐字节备份。
- 最终客户端的 Godot 无窗口选曲 Reduced（`.tmp/production-migration-qa/runs/20261130-220513-song-load-3182081c/result.json`）／Full（`.tmp/production-migration-qa/runs/20261130-220525-song-load-76e6ef18/result.json`）均通过：卡片折叠不影响 START 就绪，不擅自试听；Full 动效收完恢复普通歌曲行。HUD 原生节点（`.tmp/review-batch-2-native-094736ee/gameplay_hud.log`）和演出驻留（`.tmp/review-batch-2-native-094736ee/storyboard_residency.log`）也通过；后者用模拟 EOF 驱动实际 Godot 演出画布，验证录音末尾之后的 8 张纹理、演出半开末端与跳回。没有可见窗口、真实音频设备 EOF 和暂停听感测试、GPU 视频像素验收、出包或其他平台验证。

## 2026-11-30 · 仓库审查首批修复（Windows）

- 全仓非图形验证（`.tmp/review-batch-1-verify.log`） `python -B tools/verify.py --no-restore` 退出 0，游戏、原生舞台和 Shell 构建均 0 错误。统一检查现包含 [chart-tool 自测](<../../../tools/chart-tool/Program.cs#L225-L289>)：合成包有差分失败、包级冲突时，审核和转换都返回失败、保留诊断且不写目标；有效谱包仍可转换、严格验证并计算 Digest。
- [菜单 QA 离线回归](<../../../tools/client-menu-qa/test_run.py#L85-L116>) 9 项通过，覆盖录像头有效但客户端失败、无窗口专用日志例外和商店请求序列。Shell 无窗口验证[谱师署名](<../../../editor/shell/PackageSettingsVerification.cs#L174-L212>)与[冒烟夹具隔离](<../../../editor/shell/Verification.cs#L746-L773>)通过。没有启动 Godot 或可见编辑器、没有出包或测其他平台；不据此追认历史窗口 QA 的 `PASS`。

## 2026-11-30 · 重复校准不累加偏移

- Windows [核心回归](<../../../tools/core-tests/Ui/CalibrationStatsTests.cs#L101-L120>)先在旧公式下验证三项新增断言失败（重复早按、重复晚按、已有偏移但原始样本无偏差），修正后 `python -B tools/verify.py --no-restore` 退出 0，游戏构建 0 错误。未启动游戏、未做设备试打或 Android 回归；已有校准设置不迁移。

## 2026-11-27 · 离子余辉对比与外场分色

- [共用 shader](<../../../presentation/game/GameplayBackdrop.cs>)用两层低频扰动提升能量明暗和轮廓变化，左右外侧及底线下方渐变为紫色。颜色边界取自真实判定线坐标，只着色背景，不裁切越界音符。用户试过高对比外场后，改成同一层雾的轻微紫偏色，取消独立紫底和提亮，并加宽渐变。游戏／制谱舞台 Debug 构建均 0 警告、0 错误，补丁检查通过；未另起 Godot 实际渲染或截图。

## 2026-11-26 · 静态游玩背景「离子余辉」

- 按用户反馈移除舱框、退台和舱口，改为[单层静态 shader](<../../../presentation/game/GameplayBackdrop.cs>)。冷青和低饱和紫色侧场往中央及上下缘衰减；不采样屏幕、不读时间、不改舞台布局或触控。游戏及制谱舞台 Debug 均构建通过（0 警告、0 错误），架构和补丁检查通过。无窗口 Godot 检查因已有用户游戏窗口而未执行；未关闭该窗口、未截图或出包。

## 2026-11-26 · 静态游玩背景「静默偏转舱」

- [共享背景](<../../../presentation/game/GameplayBackdrop.cs>)改为一次生成、跨场景复用的静态纹理。原透视线、同心圆和地板网格撤去；判定线、HUD、音符、落速和触控路径未改。游戏与制谱舞台 Debug 构建均为 0 警告、0 错误；架构和差异检查通过。
- Godot HUD 无窗口检查（`.tmp/deflection-chamber-hud.log`）通过，覆盖背景装配、原顶部留量、层级与无逐帧处理，以及既有判定线和 HUD 对象检查。用户反馈第一版偏素后，增加远处内舱、两侧退台和遮挡前方的厚舱框，仍不加动效；游戏与制谱舞台重新构建均为 0 警告、0 错误，无窗口复验（`.tmp/deflection-chamber-depth-hud.log`）通过。未启动可见游戏、未截图或打包，实际读谱观感留给用户进游戏确认。

## 2026-11-26 · 首页滚动菜单与禁用入口

- 保留原 735 × 387 滚动区域、130 行高与 17 间距。菜单依次为游玩、谱面商店、段位模式（未开放）、联机大厅（未开放）、设置；移除重复的页脚占位。
- 隔离 Godot 窗口回归（`.tmp/production-migration-qa/runs/20261126-231339-home-8fa6fd06/player.log#L7-L47`）通过：鼠标滚轮和触摸拖动都能滚动；鼠标点击和触摸轻点不能激活灰色行，Tab 跳过两行，滑到底可进入设置，游玩及未登录商店路由不变。首屏（`tmp_shots/home-scroll-final-20261126/home-initial.png`） · 下滑预览（`tmp_shots/home-scroll-final-20261126/home-scrolled.png`）。全套非图形验证（`.tmp/home-menu-final-20261126.log#L1644`）通过；未重新出包，也未验 Android 真机触屏。

## 2026-11-26 · 游戏、制谱器和网站统一中文字体

- 接入 Adobe 思源黑体 2.005R 中国区域字库；英文与数字继续优先 Space Grotesk。Godot 4.7.1 两端导入同一 WOFF2 得到相同 `.fontdata` SHA-256；游戏（`.tmp/source-han/client-shaping.log#L3-L4`）、制谱舞台（`.tmp/source-han/editor-shaping.log#L3-L4`）用无窗口 TextServer 实际确认混排汉字为思源黑体 400、英文和数字为 Space Grotesk。校对了游戏/舞台源码和 Shell 简体资源的 939／514 个汉字，内置字体无缺字。
- Shell 用真正的 Regular/Bold OTF；无窗口 glyph-run 测试核对主窗口、封面工具及封面预览／导出使用的内嵌字体，另有工作台控件渲染（`tmp_shots/source-han-20261126/workbench-layout.png`）。网页子集约 1 MB，覆盖当前中英文站的 749 个汉字／中文标点码位，重建字节一致。完整非图形验证（`.tmp/source-han/full-verify.log#L1603-L1643`）通过（含 73 项发布工具测试）；未部署网站，未输出新 APK 或桌面候选包，也未作可见窗口或 Android 设备验收。

## 2026-11-26 · Windows CI 的便携版卸载回归

- 提交 `a1407b0` 的 [Windows 产品验证](https://github.com/6666a12/Dynamite-UV/actions/runs/45812877119/job/139884977858#step:7:1) 在发布工具测试中失败：卸载脚本所在的 Windows PowerShell 无法解析 `Get-FileHash`。在测试进程内屏蔽该命令，修改前预检和卸载都失败（`.tmp/portable-uninstall-before.log`）；改用 .NET 流式 SHA-256 后，卸载专项 5 项通过（`.tmp/portable-uninstall-after.log`），预检和删除前的校验均保留，已修改文件和额外谱面仍保留。Windows 本地用 Python 3.12.13 按 CI 命令运行完整非图形验证（`.tmp/portable-uninstall-verify.log#L1603-L1624`）通过（含 72 项发布工具测试）；未重跑远端 CI 或更新既有候选包。

## 2026-11-26 · 取消源码行数门禁

- `python -B tools/architecture/check.py --report` 和 `python -B tools/verify.py --no-restore` 退出 0。结构检查覆盖 484 个 C# 文件，保留项目依赖、源码链接和显式源码边界。新增[回归](<../../../tools/release/tests/test_reviewed_tools.py>)用 1100 行单文件和 1300 行类族验证大小只作统计，再引入渲染对判定的禁止依赖，验证仍报错。
- 三端本机 Debug 增量构建均为 0 错误；核心、制谱、回环网络、商店、Shell 无窗口及 Python 回归（71 项发布工具、4 项录制构建、6 项录制门禁）通过。未启动 Godot、连接 PostgreSQL、导出或接入 GitHub Actions。媒体替换不进入撤销历史只记录为后续交互方向，未改变制谱器行为。

11 月 25 日及更早的执行细节，见[阶段验证归档](<2026-11-09-25-verification.md>)，含制谱器、站点、v2.1、网络和 OCR。

## 游玩渲染试验开关

| 路径 | 状态 | 行为边界 |
| --- | --- | --- |
| [投影公共输入](<../../../presentation/game/GameplayNoteRenderer.Projection.cs>)和 [Note 材质](<../../../presentation/game/NoteView.cs>) | 默认启用 | 相同时间、Bar 与 timing offset 复用原 BPM/Scroll 算式的公共输入；不重排运算、不改变判定用时间。仅材质参数确实改变时上传；入池重置后首次完整上传。仍支持断触重接、尺寸与亮度差。验证 `DUV_VERIFY_VISUAL_INPUTS=0` 保留整套原提交。 |
| [Hold/Mixer 连段](<../../../presentation/game/GameplayNoteRenderer.cs>) | 验证环境 `DUV_VERIFY_RETAIN_LINKS=1` | 原 `Polygon2D` 和描边原序，只在常规同轨、同流速倍率、未过线的形状可用**同一个位移精确恢复两个原端点**时复用坐标；裁切、提前锚定、失败淡出、阶跃退化、不能精确还原或池复用回原来写点。不改持续接触亮度和物理时间，也未降低动画帧数。颜色变化仍走原路径，跳过点上传不等于不重绘。 |
| [默认背景](<../../../presentation/game/GameplayBackdrop.cs>) | 验证环境 `DUV_STORYBOARD_BACKDROP=cache`，`flat` 是可见内容不同的对照 | 根窗口 SDR、匹配物理像素的离屏纹理只画一次，继续使用原 shader、保持原图层和父级调制；改变尺寸先回退原 shader。运行条件不合适也回退，不动原来的透明演出／Note／HUD。1440p 测试实际缓存 2560×1494，包含顶部填充，单 RGBA8 颜色面约 14.59 MiB（不含驱动额外分配）。 |

复跑：用 [Windows 基准脚本](<../../../tools/storyboard-demo/profile_windows.py>)，选择 `--case legacy-inputs --case off --case retained-links --case flat-stage --case cached-stage`。`off` 是当前默认材质与投影；后 3 组各只更改一个因素。验证结果核对 chart/ruleset/Digest、实际窗口与 framebuffer、缓存就绪和确有连段复用。窗口条件、媒体内容和发行级别不变。仅本地开发验证，未改公开素材范围。

以设备实际刷新率为准：60 Hz 为 16.67 ms、120 Hz 为 8.33 ms、144 Hz 为 6.94 ms。验收看 P95/P99、错过刷新、尾延迟、热稳和触控，主循环平均吞吐不等于实际呈现。

## 此前的文档核对

文档移动后检查活跃文档与新归档的相对链接和锚点；旧不可变快照的链接以原位置解释，不能为“修链接”重写历史正文。

**2026-11-28 文档整理**：根目录 Markdown 由 42 份减为 29 份（含 3 份旧链接跳转页）。核对迁走的报告与阶段验证正文，旧快照未改；涉及文档的本地链接和锚点、4 项发布品牌门禁及 `git diff --check` 通过。本轮未重新构建或运行产品、出包、部署或增加设备验收。

**2026-11-18 文档核对**：按当前源码和项目引用同步入口、专题与操作说明。已检查改动文档的本地链接和锚点、`git diff --check`；比对确认上方历史执行记录与 v2 规范正文未改，分项复验命令与统一脚本默认顺序一致（仅比对，未执行该脚本）。另跑站点离线载荷检查及 4 项网页测试，均通过。未启动游戏、编辑器或服务端，未连接数据库、出包、检查远端部署或取得新的设备验收。
2026-11-09 整理范围见 [本次整理说明](<2026-11-09-documentation-cleanup.md>)；更早的字节快照与哈希仍见 [2026-10-26 归档说明](<../2026-10-26-cleanup/README.md>)。
