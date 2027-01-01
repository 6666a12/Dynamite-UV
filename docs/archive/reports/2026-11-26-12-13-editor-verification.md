# DynaMaker UV 与谱面格式验证 · 2026-11-26 至 12-13

> 从验证页归档。执行结果、包身份和用户反馈只适用于文中标明的版本。路径按仓库根目录理解，本机产物不随克隆提供。现行状态与复验入口见[验证记录](<../../verification.md>)。

## 2026-12-13 · 单颗编辑补丁、舞台区间索引和外壳刷新

- Windows 工作树 Debug 的 统一回归（`.tmp/uv-applied-probe-1213/final-verify.log`） 通过，命令为 `python -B tools/verify.py --no-restore`。Shell 有 5 项既有 AVLN3001 警告。队列阻塞测试核对直接补丁及其前一版不被合并。新增 82 组 v2、v2.1、v3 发布结果与完整快照对照，覆盖增删改、轨道与节点、连续撤销重做、漏版和命令外改动。另验证 v3 非法运动键原地修改仍触发回滚，拍尺 128 次变更与全量构建的同拍顺序、密度、节点及终点一致。
- Godot 4.7.1 Mono 无窗口的 `--verify-stage-views`、`--verify-gestures`、`--verify-bar-guides`、`--verify-context`、`--verify-hud` 和 `--verify-v3-authoring` 均通过。五视图（`.tmp/uv-applied-probe-1213/stage-views.log`） 覆盖连续插入、拿起与冲突、编辑身份和全特效重编号、返回后撤销及运动键回退。160 次有序与随机变更，每 8 次对照整谱构建，核对 5 个窗口的几何、命中、屏外标记及跨越百万小节的 Hold。
- Windows 五视图专项（`.tmp/uv-local-live-1213/desktop-results.txt`） 通过，早于最后一轮拍尺和属性面板优化。完整桌面测试第一次（`.tmp/uv-local-desktop-1213/desktop-results.txt`） 的点击仍使用旧游戏判定线与行程。统一回归之后只改测试的单面坐标期望，按顶栏 48、位置尺 52、底栏 60 计算。重建 Shell 后完整桌面流程（`.tmp/uv-local-desktop-aligned-1213/desktop-results.txt`） 通过，覆盖真实拖动与调宽、撤销、Hold 放置与插点、两侧操作、PAN、播放中编辑及音频连续性、保存重读、浮动关闭、Dock 与工作区恢复。
- 本机单线程测量（`.tmp/uv-applied-probe-1213/timings.csv`） 沿用下节的合成谱、Debug 库和 .NET 10 Release 驱动，直接链接当前轨道索引、场景与投影。每组预热 3 次，测 20 次，核对命中、长条及最终编码。5 万颗谱的移动命令、补丁生成、编解码、局部适配和可见几何合计中位数分别为 v2 6.07 ms、v2.1 7.42 ms、v3 11.16 ms。未含首轮整谱校验、控件、管道、绘制或切换全特效。
- 本机真实窗口计时（`.tmp/uv-applied-window-1213/final/desktop-results.txt`） 在 Shell 隔离副本加入计时，连接工作树舞台，使用上轮 v2 混合合成谱和临时用户目录。每档 6 次去首轮取 5 次中位数，1 千、1 万、5 万颗的单选分别为 1.57、3.69、15.99 ms，移动至后续音频快照响应分别为 9.44、20.18、84.19 ms。5 万颗 UI 处理为 82.91 ms，属性面板、拍尺和可变文档核对仍有随总量增长的工作。上轮 5 万颗仅测一次，不能据此断言固定加速比。计时早于将相同的入队参数提取为 `PostDocument` 和修正桌面测试坐标。未测显示器呈现、用户实谱或多屏 DPI，未出包或作用户验收。

## 2026-12-13 · 单音符更新的规模与密度对照（隔离实验）

- 本机探针（`.tmp/uv-local-probe-1213/Program.cs`）使用 .NET 10 Release 驱动，引用工作树 Debug 的 shared、制谱核心、presentation 及 GodotSharp，链接编辑器投影、场景源码。固定第 10 小节和 1.6 小节平展视窗，混合 Tap、Hold、Mixer，v2.1 含一条自定义路径，v3 未加运动键。未改产品实现。只测单线程数据处理，未含控件、实际管道、绘制及屏幕呈现。
- 阶段分解（`.tmp/uv-local-probe-1213/stages.csv`）各预热 2 次、测 5 次，单位 ms。5 万颗 v2、v2.1、v3 各阶段中位数分别为命令执行 3.94、241.58、435.31，生成快照 138.51、146.42、150.48，查找差异 30.01、31.19、29.64，适配 406.63、405.51、600.63，建立场景 60.84、71.12、66.38。该路径逐步调用核心函数，包含合并后完整校验，不代表端到端耗时。
- 索引实验（`.tmp/uv-local-probe-1213/indexed.csv`）预建按小节覆盖的索引，移出、移回、删除和恢复同一 Tap。每组首轮 4 次与整谱场景核对可见音符位置、中心命中、含跨窗长条的路径片段和屏外标记，另计 60 次并核对最终编码。窗口候选 35～36 个，1 千、1 万、5 万颗下中位数 v2 为 0.530、0.670、0.540 ms，v2.1 为 1.250、1.340、1.464 ms，v3 为 0.493、0.709、0.673 ms。包括单条变更编解码、索引维护、窗口提取、局部适配和几何生成，不含索引初建、文档命令、全局预算验证、运行时编号保持或全特效。另向 5 万颗谱第 48 小节插入按 ID 排在最前的 Tap，原 56,250 个运行时 ID 全部变化。
- 密度对照（`.tmp/uv-local-probe-1213/density.csv`）固定 v2 一万颗，窗口候选上限 36、164、548、2084，局部重建中位数依次 0.518、1.638、4.652、20.477 ms。按小节复制长条引用仅用于短基准，不能外推超长路径、复杂运动、用户实谱或真机交互效果。

## 2026-12-13 · 工作台性能优化与同步一致性

- 工作树 Debug 通过 `python -B tools/verify.py --no-restore`。之后增加自定义曲线、删除和 Scroll 对照，隔离补丁解码缓存，重建舞台和 Shell 并重跑 Shell 无窗口测试通过。26 组完整加载和补丁对照核对规范 JSON、运行时映射、同步高亮和展开后的 Note。核心测试另核对 v2、v3 跨轨同拍 Mixer 精确判定点和数量。Shell 有 5 项既有 AVLN3001 警告。
- 后续增量维护修正了换轨时拍尺仍留在旧轨的情况，并给批量编辑和类型转换替换的 Note 重新接入变更跟踪与索引失效。否则后续几何改动可能不更新属性风险统计。扩展的 128 次拍尺增量／完整重建对照及全部 Shell 无窗口回归通过；随后完整 `python -B tools/verify.py --no-restore` 得到 `VERIFICATION PASS`。结果保存在本机忽略目录 `.tmp/uv-shell-iter-1213/unified.log`，未重测真实窗口性能。
- 随后的编辑器静态审查发现，增删 Hold/Mixer 路径节点的命令改动了节点列表，却没有通知拍尺的版本缓存。命令现会发布父 Note 的结构变更，回归覆盖插入、删除和撤销。完整 `python -B tools/verify.py --no-restore` 得到 `VERIFICATION PASS`，日志在本机忽略目录 `.tmp/uv-editor-final-audit-1213/verify.log`。本轮未做真实窗口或用户目测验收。
- 原生五视图、手势、拍线、右键菜单、HUD 和 v3 编辑专项均通过。新增时序回归覆盖前一笔回执插入第二颗调宽、拿起期间运行时编号变化、源对象冲突、补丁版本不匹配。五视图退出码 0，仍报告 DummyTexture RID 和 ObjectDB 残留。
- Windows 正式工程五视图真实窗口专项首次在高度调整后按 Down 未切换左轨拍线，首次记录（`.tmp/uv-perf-live-1213/desktop-results.txt`）。同构建复测一（`.tmp/uv-perf-repeat-1213/desktop-results.txt`）和复测二（`.tmp/uv-perf-check-1213/desktop-results.txt`）通过，偶发失败原因未定位。
- 复用 12 月 12 日的合成谱、Debug 和音频快照响应口径，在隔离副本加入计时，测量早于补丁曲线缓存隔离。按测量记录（`.tmp/probe-size-1213/desktop-results.txt`），1 千、1 万颗各去首轮后取三次中位数，选中 3.40、12.38 ms，移动至响应 26.67、160.50 ms。5 万颗单次选中 112.66 ms，移动至响应 762.34 ms，控制台记录该补丁 1620 字节。Shell 仍生成全谱快照，舞台合并后仍整谱校验、适配。时间不含最终画面呈现。
- 窗口探针（`.tmp/probe-dock-1213/desktop-results.txt`）在单屏 125% 测得左右及底栏分隔条定位中位耗时 22.90、17.97、24.11 ms，移动失败 0 次。8 轮浮动返回成功，浮动纵向偏差仍为 1 物理像素。未覆盖多屏和混合 DPI，未更新分发包。

## 2026-12-12 · 编辑器响应探测（隔离副本）

- Windows 2560×1440 单屏、125% 缩放，Debug Shell 与 Godot 4.7.1 Mono。探针在本机 `.tmp/uv-probe-1212`，查表对照另用 `.tmp/uv-probe-shared-1212`。使用合成谱、独立用户目录。实验未并入产品，未发包，未作用户验收。
- 原生五视图测试追加时序探针。第二颗调宽预览 1.05 时插入上一颗的同谱 update，捕获与预览消失，松手发出 0 次放置，对照发出 1 次。双击拿起遇到同目标更新也被取消。使用可控回执时序，未测自然触发率。
- 桌面操作（`.tmp/probe-dock-1212/desktop-results.txt`）覆盖三面板图钉、菜单和附加 8 轮浮动返回，主窗口边界吻合，浮动纵向偏差 1 物理像素。拆分计时（`.tmp/probe-dock2-1212/desktop-results.txt`）中左右及底栏各模拟 120 步拖动，MoveWindow 加 ShowWindow 中位数 28.95、29.81、29.97 ms。异步定位且跳过重复显示（`.tmp/probe-dock3-1212/desktop-results.txt`）分别为 21.84、18.23、23.80 ms，未拆分两项改动的独立收益。未覆盖多屏、混合 DPI 或长期稳定性。
- 混合谱（`.tmp/probe-size2-1212/desktop-results.txt`）沿用 StagePipeBenchmark 分布，约 1/16 Mixer、1/16 Hold，Shell 验证入口选中并移动单个对象，经真实管道发送，计至后续音频快照响应，未测屏幕呈现。1 千和 1 万颗各 4 次，去首轮后取 3 次中位数，选中分别为 24.42、189.03 ms，移动至响应为 88.15、1015.11 ms。5 万颗首次刷新超过探针默认 5 秒等待，副本改为 60 秒后完成，单次选中 883.83 ms、移动至响应 12124.86 ms，其中判定计划 9001.44 ms。
- 改用 Hold 对照（`.tmp/probe-nomixer-1212/desktop-results.txt`）和原谱按 ID 查表对照（`.tmp/probe-index-1212/desktop-results.txt`）中 5 万颗各测一次移动，判定计划分别为 26.22、106.14 ms，移动至响应为 3153.14、3293.13 ms。判定计划分项来自 Godot 计时控制台输出。未做判定等价性验证，不能外推不同谱型和发布构建。

## 2026-12-12 · 三面平展全幅坐标

- Windows 工作树 Debug 重建 Godot 舞台和 Shell，Shell 仍有 5 项 AVLN3001 警告。Godot Mono 的 `--verify-stage-views`、`--verify-gestures`、`--verify-bar-guides`、`--verify-context`、`--verify-hud`、`--verify-v3-authoring` 均通过。五视图回归覆盖三轨六个端点的命中与移动、宽音符分列裁切、屏外提示、缩放锚点、按列平移、失焦回退、拿起期间锁定取景。Shell 另用隔离输出运行无窗口回归通过。网站检查、8 项网站测试与 `git diff --check` 通过。
- Windows `DYNA_VERIFY_STAGE_VIEWS_ONLY=1` 真实窗口专项通过，覆盖五视图、音频、原生窗口、小节高度、浮动及停靠。嵌入窗口（`.tmp/uv-range-live-1212/03-unfolded.png`）可见六个扩展区音符。另复看隔离驱动的全幅与跨区 Hold（`.tmp/uv-range-1212/flat.png`）和推荐区方向提示（`.tmp/uv-range-1212/Recommended.png`）。新增缩放和平移手势由原生对象测试驱动，尚未实鼠验收。未更新分发包。

## 2026-12-12 · 编辑舞台放置、切面与拿起

- Windows 工作树 Debug 运行 `python -B tools/verify.py --no-restore` 得到 `VERIFICATION PASS`。覆盖路径整体平移及一次撤销、菜单连续切面时的回执隔离、底栏临时三轨和参照线。另跑网站检查与 8 项网站测试，均通过。Shell 仍有 AVLN3001 构建警告。
- 当前工程 Godot Mono 运行 `--verify-stage-views`、`--verify-context`、`--verify-bar-guides`、`--verify-gestures`、`--verify-v3-authoring`、`--verify-hud`，断言均通过。五视图测试退出码 0，但 headless 清理报告一项 DummyTexture RID 和一个 Image 未释放，原因待查。独立 Auto 回归不在本轮范围。
- `DYNA_VERIFY_STAGE_VIEWS_ONLY=1` Windows 实窗专项通过，五视图切换、调整小节高度、辅助线、底栏缩放与浮动停靠保留原生窗口、时钟和音频。工作台截图目录（`.tmp/uv-views-live-1212`）。未进行真实鼠标连续制谱、跨 DPI 及听感验收。
- 隔离工程用合成谱采集 1280×720 画面，检查读数与边缘布局。中面（`.tmp/uv-placement-1212/center.png`）、右上边缘（`.tmp/uv-placement-1212/edge.png`）、定尾（`.tmp/uv-placement-1212/tail.png`）、平展（`.tmp/uv-placement-1212/flat.png`）、右键菜单（`.tmp/uv-placement-1212/menu.png`）。没有更新测试包或新增用户验收。

## 2026-12-12 · 代码清理与时间轴草稿

- Windows 当前工作树执行 `python -B tools/verify.py --no-restore --configuration Release`，结果为 `VERIFICATION PASS`。覆盖结构检查、游戏和编辑器构建、核心与制谱命令、服务端、Shell 无窗口回归及发布工具等。构建仍有 Avalonia 的 AVLN3001 警告。
- 修改前，Shell 无窗口测试复现了换面后拖动预览丢失、外部新增同拍 Scroll 后草稿未提示冲突。修改后验证换面返回保留同一预览，冲突时保留输入并阻止提交，移除冲突后草稿重新生效。见 [TimelineRhythmVerification](<../../../editor/shell/TimelineRhythmVerification.cs>)。
- 统一回归后又删除了旧配色控件遗留的三个辅助方法。游戏及 Godot 编辑器分别以 Release、`--no-restore` 复建，均为 0 警告、0 错误。现行 Markdown 中检查的 938 处仓内相对链接路径存在，未检查锚点、外链或本机忽略产物。
- 本次未启动 Godot 或真实嵌入窗口，未验证原生 Auto 退出清理、设备或用户操作。没有更新测试包。

## 2026-12-12 · 辅助横线改为十六分音符间隔

- 用户截图为左面、400% 小节高度。先前的正面 100% 截图使用合成谱，两图不能直接比较。未取得用户实际 v2 谱包，两颗 Note 的轨道与拍位仍待核实。

- 对照 `dynamaker-modified` 修正细辅助线节距：启用辅助线时，单面和平展的全宽横线按 `2/32 = 1/16` 小节绘制；原先单面用 `4/32 = 1/8`，平展则把每个 `1/32` 采样点都画成横线。整小节、整拍层级、关闭时只显示整小节线及更细的左尺短刻线保留。
- Godot Debug 构建通过；`--verify-stage-views`、`--verify-bar-guides`、`--verify-gestures`、`--verify-context`、`--verify-v3-authoring`、`--verify-hud` 均通过，断言单面及三面平展线位每两格对齐且无 32 分横线。400% 左面（`.tmp/stage-guides-16th/left.png`）、400% 正面（`.tmp/stage-guides-16th/center-full.png`）和400% 平展（`.tmp/stage-guides-16th/unfolded.png`）已复看。本轮未重跑 Shell 或嵌入窗口鼠标专项。

## 2026-12-12 · 按游戏几何铺开正面和侧面范围

- 纠正单面横坐标统一套用 `−0.3…5.3` 的错误。正面按游戏中心轨 `X=280+273.2×center` 映射，整屏可见 `−1.025…6.003`；左右侧面按游戏侧轨沿舞台高度的 `115px/单位` 映射到单面宽度，整屏可见 `−2.087…7.304`。推荐区仍为 `[0,5]`，可见区内推荐范围以外的坐标也保持可编辑。三面平展保留三条实际相对宽度与窄轨缝、共用对齐拍线和无小节数字。
- Godot Debug 构建通过。`--verify-stage-views`、`--verify-bar-guides`、`--verify-gestures`、`--verify-context`、`--verify-v3-authoring`、`--verify-hud` 均通过，检查三种单面的屏幕边缘位置投影、放置预览／提交／命中／拖动。Shell Debug 构建与无窗口回归通过，739 项 PASS；另通过结构门禁、双语站点检查、8 项网站测试和 `git diff --check`。
- 用合成谱生成正面全尺寸（`.tmp/stage-screen-range/center-full.png`）、左侧面（`.tmp/stage-screen-range/left.png`）、右侧面（`.tmp/stage-screen-range/right-off.png`）、紧凑正面（`.tmp/stage-screen-range/center-compact.png`）、三面平展（`.tmp/stage-screen-range/unfolded.png`）和全特效（`.tmp/stage-screen-range/effects.png`）独立截图并复看。本轮未重跑嵌入窗口的鼠标专项或重新打包。

## 2026-12-12 · 编辑舞台刻度与底部读数

- Godot 舞台 Debug 构建与 `--verify-stage-views`、`--verify-bar-guides`、`--verify-hud`、`--verify-gestures`、`--verify-context`、`--verify-v3-authoring` 通过。覆盖 100% 显示 1.6 小节、淡亮档对齐、缩小时减少细分、准确命中提交、标题卡在编辑面与全特效间换位。Shell 无窗口回归、结构门禁、双语站点检查和 8 项站点测试通过。Shell 仍有 5 项已有 `AVLN3001` 警告。
- 用合成谱渲染独立 Godot 舞台，复看左面亮档（`.tmp/stage-ruler-review/left.png`）、紧凑中面淡档（`.tmp/stage-ruler-review/center-compact.png`）、右面关闭（`.tmp/stage-ruler-review/right-off.png`）、三面平展（`.tmp/stage-ruler-review/unfolded.png`）和全特效（`.tmp/stage-ruler-review/effects.png`）。本轮未重跑嵌入窗口的全量鼠标专项，也未打包。

## 2026-12-12 · 单面铺宽与辅助小节线

- 舞台和 Shell Debug 构建通过，Shell 有 5 项已有 `AVLN3001` 警告。Shell 无窗口回归（`.tmp/workbench-single-rail-shell.log`）通过。Godot `--verify-stage-views`、`--verify-bar-guides` 通过，覆盖三种单面等宽、逆向命中、平展比例、原生方向键转发、淡亮档同拍位及缩小时的分度取舍。原生菜单、手势与 v3 编辑兼容探针也通过。
- 真实窗口专项（`.tmp/workbench-single-rail-delivery.log`）通过，以实际键盘事件在 200% 高度的左面循环「淡 → 亮 → 关」。复看左面亮档（`.tmp/workbench-single-rail-delivery/12-left-guides-bright.png`）、中面（`.tmp/workbench-single-rail-delivery/01-center.png`）、右面（`.tmp/workbench-single-rail-delivery/02-right.png`）及三面平展（`.tmp/workbench-single-rail-delivery/03-unfolded.png`）。谱面、音频和原生窗口身份通过五视图专项断言。未出包，未跑全量桌面鼠标编辑流程。
- 双语教程检查、8 项站点测试及 `git diff --check` 通过。

## 2026-12-11 · 右键菜单、原音符材质与编辑面高度

- Release 全仓回归（`.tmp/workbench-feedback-release-final.log`）返回 `VERIFICATION PASS`，覆盖三端构建、核心、Shell、保存重开和发布门禁。双语教程已同步高度、倍率、比例和菜单入口，站点检查及 8 项测试通过。Shell 保留 5 项已有 `AVLN3001` 构造器警告。测试临时目录设在仓库外的 D 盘，避开 C 盘低剩余空间，同时满足发行构建隔离约束。
- 最终 Shell 无窗口回归（`.tmp/workbench-feedback-shell-final.log`）通过，增加高度偏好保存／旧偏好默认值／非法值、组合框路由、Shift 滚轮每格四分之一小节，以及退役右键切面事件的覆盖。舞台栏默认高度由八小节改为四小节，100% 对应四小节，25%～400% 显示十六至一小节。
- 原生专项及兼容检查（`.tmp/workbench-feedback-native-pass.log`）五个入口均退出 0，覆盖共享 NoteView shader 与遮罩、侧轨 115px／中轨 273.2px、平展 `575∶1366∶575` 位置跨度、缩放后预览／命中／提交一致、改高保留长条草稿、各缩放和 Effects 下每格 100px 的原滚轮换算、四项时间与倍率读数、负零和科学记数格式，以及右键鼠标／键盘和四边翻转。
- Windows 五视图与高度专项（`.tmp/workbench-feedback-views-final.log`）通过，复看了真实材质和平展比例（`.tmp/workbench-feedback-views-final/03-unfolded.png`）、高度菜单（`.tmp/workbench-feedback-views-final/09-bar-height-menu.png`）和200% 高度（`.tmp/workbench-feedback-views-final/10-bar-height-200.png`）。五视图、200% 高度、紧凑／展开底栏、浮动／停靠保持同一子 HWND、谱面代次、暂停位置及音频解码／重启计数。下拉展开期间沿用 Shell 原生窗口遮挡策略，收起后恢复舞台。
- 真实右键键鼠专项（`.tmp/workbench-feedback-context-focus.log`）退出 0，悬停保持原轨／工具／谱面，Esc 关闭后空格可播放／暂停，切中文后重新右击并用 Tab＋Enter 选择 TAP。复看英文（`.tmp/workbench-feedback-context-focus/context-en.png`）和中文（`.tmp/workbench-feedback-context-focus/context-zh.png`），四项读数计入 viewport stretch，缩小嵌入时仍约 16px。原测试会在菜单打开后激活 Shell、切语言后沿用旧菜单状态，已调整测试焦点序列。
- 最终五视图原生复验（`.tmp/workbench-feedback-native-complete.log`）退出 0，无退出时纹理泄漏记录。测试中读取遮罩的临时 Variant 已显式释放。实际输入法、多屏／混合 DPI、长谱性能、全量全局鼠标编辑流程和听感验收仍未覆盖。

## 2026-12-11 · 五视图、共用拍尺与 Enter 提交

- 当前工作树从 `63dac3e` 开始，未重新打包或改变公开范围。Release 全仓验证（`.tmp/workbench-20261211-verification-final.log#L2241`） `VERIFICATION PASS`，覆盖三端构建、核心、v2／v3 保存重开、Shell 和发布门禁；Shell 有 5 项已有 Avalonia 构造器警告。双语教程的站点检查及 8 项测试（`.tmp/workbench-20261211-site.log`）通过。
- 原生五视图专项（`.tmp/workbench-20261211-native-final.log`）退出 0：按原轨绘制和命中，三种单面共用固定八小节投影；平展不能创建、改宽、拆点、跨面拖或通过原生键删除；全特效验证 v3 的真实位置轨、无旧残影和精确时钟。还验释放最终坐标、失捕获、旧回执、已定头尾点跨视图恢复和几何预览等待／拒绝。四项兼容原生探针（`.tmp/workbench-20261211-compatibility.log`） `--verify-gestures`、`--verify-context`、`--verify-v3-authoring`、`--verify-auto` 均退出 0；这些兼容入口也会驱动旧独立对象装配，不能代替五视图测试。
- Windows 实 HWND 专项（`.tmp/workbench-20261211-desktop-final/desktop-results.txt`）退出 0：五项回执、直接选择、暂停位置和音频解码／重启计数保持不变，96／228 DIP 布局都保持嵌入，浮动／停靠不换进程和子 HWND。复看了三面平展（`.tmp/workbench-20261211-desktop-final/03-unfolded.png`）、全特效（`.tmp/workbench-20261211-desktop-final/04-effects.png`）、视图选择菜单（`.tmp/workbench-20261211-desktop-final/06-view-menu.png`）和紧凑底栏（`.tmp/workbench-20261211-desktop-final/07-timeline-compact.png`）。专项用临时合成谱包，未动用户谱面；窗口里的视图选择和改高由测试路由驱动，不是人工手势验收。
- 最终 Shell 无窗口回归（`.tmp/workbench-20261211-shell-final.log`）通过 732 项，覆盖精确 `1/3` 小节拖动、捕获中断、节点越序、紧凑布局、v3 有符号锚点，以及对轨／属性的 Enter、Esc、下拉框、预编辑／按键重复、打开时的草稿保护。另走主窗口右侧 Scroll 字段的实际 Enter 路由，验证全特效下底栏仍能写谱、一次撤销，删除键不会落到原 Note。实际输入法、多屏／混合 DPI、长谱性能和手感仍需人工复看。

## 2026-12-09 · 舞台提示、右键菜单与下拉箭头

- 右键菜单默认在指针右下方 24px 打开，边缘翻转后仍留间隔，受限视口保持完整可见；放置时间、候选、错误、待提交及空间风险等整块提示统一移到舞台左上角，顺序不变。
- 全局 ComboBox 使用真实 `DropDownGlyph` 和 `:dropdownopen` 状态：展开绕中心旋转 180°、收起恢复，TransformOperations 过渡跟随标准 120ms／精简 60ms／最小 0ms。专项验证实际模板、开合目标角度和动态时长资源。
- Windows 全仓 `python -B tools/verify.py --no-restore` 返回 `VERIFICATION PASS`。Godot 无窗口 `--verify-context` 与 `--verify-gestures` 均退出 0，覆盖四边翻转、受限视口、菜单输入和既有放置手势；未启动可见窗口，位置与动画观感仍需用户复看。

## 2026-12-09 · v3 多匹配放置与零速边界

- 新 Note 放置现在按播放头由近及远列出真实拍点候选，ghost 显示序号，`Tab / Shift+Tab` 正反向循环；Tap、Hold 头／尾都验证提交与当前预览一致，原生 Tab 不会泄漏成 Shell 快捷键。超过 32 个根时回退到时间轴精确锚点，不构造超长候选列表。零速平台保留真实边界候选并显示连续区间提示，平台内其他拍点仍先 seek 再在线上放置；格式和 ingame 零速语义未改。框选及既有 Note retime 继续走唯一分支反查。
- Windows 全仓 `python -B tools/verify.py --no-restore` 返回 `VERIFICATION PASS`，包含结构、三端构建、核心／编辑器／Shell 等既有非图形门禁。Godot 4.7.1 Mono 无窗口 `--verify-v3-authoring`、`--verify-gestures`、`--verify-auto` 均退出 0；新增覆盖三根默认／循环、提交分支、Hold 头尾阶段、零速边界和控制器按键接线。未启动可见窗口，未验真实 HWND 手感、GPU 像素或出包。

## 2026-12-09 · v3 关键帧列表与 TIMING 对齐

- 右侧 v3「流速／位置」改为与 TIMING 一致的「事件标题＋新增 → 三列只读可选列表 → 选中帧参数区」，不再把每个列表单元格都做成输入框；整条轨一次应用、失败保留草稿和 stale 拦截不变。同步输入继续使用 `PropertyChanged`，专项先复现了延迟 `TextChanged` 在立即切页时丢失最后输入的问题，修正后通过。
- Windows 源码工作树 `dotnet build editor/shell/DynaMakerUv.Editor.Shell.csproj --no-restore` 为 0 错误、10 项已有警告；`--headless --v3-motion` 17 项通过，完整 `--headless` Shell 无窗口回归 677 项通过。未启动可见窗口，实际宽度、双语换行和手感仍需用户复看。

## 2026-12-09 · DynaMaker 内联关键帧与保存状态

Release 全仓 `python -B tools/verify.py --configuration Release --no-restore` 退出 0（日志（`.tmp/v3-ui-save-final.log`））。Shell v3 专项验证进度弹层显示和完成后收起；核心及 Editor Release 全套验证取消在暂存/校验阶段不会改变包代次，原子提交开始后会等待完成。

## 2026-12-09 · v3 反向 Hold 条身修正

本体和制谱舞台 Debug 构建均为零警告、零错误；架构、Release 核心全套及制谱 `--v3-authoring` 通过。Godot 无窗口 本体专项（`.tmp/v3-hold-client.log`）验证 4 秒头到线、条长由 1 伸至 2 后收至 0，不画线外折返；制谱专项（`.tmp/v3-hold-editor.log`）验证静态、Auto 的 PATH 拾取对应同一可见条身。未启动可见窗口，请用开发版样谱复看。

## 2026-12-09 · 谱面 v3 本地运动与游玩

- 最终 Release 非图形全仓复验（`.tmp/v3-verify-final.log`）：`python -B tools/verify.py --configuration Release --no-restore` 退出 0，游戏、舞台、Shell 均零构建错误；包含服务端拒绝发布 v3、制谱器拒绝会重塑节点运动的 PATH 拆点，以及既有 v2 与发布门禁测试。仓库外临时目录用于测试隔离。
- [原创样谱](<../../chart-format-v3.md#数值工具与发布边界>)的生成器 `--check` 逐字节通过；严格预检发现 1 个差分、34 个主判定并探测了 WAV。v3 Schema 和独立 JCS 摘要向量、冻结 v2.0／v2.1 向量通过。开发曲库 `res://` 走原有空音频字节 Digest 约定，与文件系统包结果不同，规则集 ID 相同。
- **真实 Godot 本体，无窗口：** [VFS 与渲染对象回归](<../../../client/scripts/game/verification/V3MotionVisualVerification.cs>)通过 `--verify-v3-motion-visuals`：验证本地来源限制、反向 Hold 的可见根、线外裁切、反向晚判、结算后不回卷复活、镜像和校准时间。真实游玩场景以 120 Hz 固定拍运行 2,976 帧，Auto 得 **34 Perfect / 0 Miss / 1,000,000**。另用 [Viewport 触点驱动](<../../../tools/verification/v3_motion_game_driver.gd>)在 13.025 秒按下右轨反向 Note（Perfect），14.425 秒按在横移 Tap 当时范围内、最终范围外（Great）；未注入其余 Note。日志分别为对象（`.tmp/v3-native-client.log`）、Auto（`.tmp/v3-native-auto.log`）、触点（`.tmp/v3-native-touch.log`）。
- **制谱器：** 文档 `--v3-authoring`、Shell `--headless --v3-motion`、Godot 舞台 `--headless -- --verify-v3-authoring` 均退出 0。覆盖版本保留、读写与撤销、剪贴板拒绝跨主版、位置轨输入校验、静态／Auto 裁切后的 PATH 拾取、原分支拖动与精确播放头放置。现有 `--verify-gestures` 和 `--verify-auto` 也复跑退出 0。
- 未启动可见窗口，未验 GPU 实际像素、真实触屏／HWND 手感、密集 v3 谱性能、Android 或生产数据库；未出包。v3 暂不进入 Public、商店、Storyboard 或视频导出。

<a id="editor-place-judgement"></a>

## 2026-12-04 · DynaMaker UV 放置过线回归

- Windows 源码工作树（`afe3874` 加当前未提交修改）。Release `python -B tools/verify.py --configuration Release --no-restore` 返回 `VERIFICATION PASS`；游戏、舞台和 Shell 构建零错误，Shell 仍有 10 项已有警告。没有制作测试包。
- Godot 4.7.1 Mono 无窗口 `--verify-gestures`、`--verify-context`、`--verify-auto` 均退出 0。[三轨 PLACE 回归](<../../../editor/scripts/stage/EditorPlacementVerification.cs#L31>)走真实滚轮处理：正向命中、倒滚无特效地恢复并复用原生池、再滚触发、暂停冻结、同代更新不复活本体。另验幽灵端点与条身分别过线、过线候选不提交、8／16 小节 Hold/Mixer、同代快照与放置回执。命令与倍率 tick 在同进程以实际 IPC 编码检查，不等同于实机管道时延测试。
- [PATH 与窄 Tap](<../../../editor/scripts/stage/EditorPathAndNarrowTapVerification.cs>)覆盖阶跃曲线、左右／中轨实际条身、裁切、不同 Scroll 的 Auto 投影及 Z 精确插点。[Shell](<../../../editor/shell/StageBoundaryVerification.cs>)验证选区迟到与多选拖动的成员不串；[seek 队列](<../../../editor/shell/StageCommandOutboxVerification.cs>)和[倍率](<../../../editor/shell/PreviewClockVerification.cs>)验证拖动去重、顺序屏障及旧 tick 不回写新倍率。Core 覆盖 PAN 首尾往返，音频模型核对无位移不重启。本轮未验真实 HWND 鼠标手感、GPU 帧率、混音听感或混合 DPI。

## 2026-12-04 · DynaMaker UV 跨屏放置与提交

- Windows 源码工作树（`afe3874` 加本轮改动），不是 11 月 12 日测试包。最初 Debug 整仓检查在 Shell 输出被正在运行的编辑器占用时中止，未强关用户进程；之后两个 Debug 编辑器项目构建均通过。Release `python -B tools/verify.py --configuration Release --no-restore` 返回 `VERIFICATION PASS`，各项目零构建错误，Shell 仍有既有警告。
- Godot 4.7.1 Mono 无窗口 `--verify-gestures`、`--verify-context` 和 `--verify-auto` 均退出 0。[跨屏手势回归](<../../../editor/scripts/stage/EditorPlacementVerification.cs>)在三轨各验证 8／16 小节 Hold/Mixer：定头松手后滚轮可用、正反滚动尾点更新、头离屏而条身仍在、相同节点复用、非法点击不丢头、尚未确认的预览不消失、拒绝后恢复草稿。另验定头后改变 Z 状态不改头拍。
- [Shell 无窗口用例](<../../../editor/shell/StageBoundaryVerification.cs#L116-L138>)用新版消息提交 `3/8` 到 `16+1/3`，核对 Shell 网格不二次吸附、重复消息不加历史、非法尾不改文档、一次撤销恢复整条。回归是对象/文档层证据；未运行真实嵌入窗口压测，未测鼠标输入到出画的延迟、实机滚轮手感或混合 DPI，不出包。

## 2026-11-26 · 制谱器第二批排版与编辑状态

- Shell Release 构建（`.tmp/ui-layout-second-build.log`）和 Shell 无窗口回归（`.tmp/ui-layout-second-headless.log`）通过。对轨断言覆盖实际鼠标切换标签、固定偏移与新增入口、事件表列对齐、精确小节/数值、行选择/滚动位置与草稿保留、局部校验和尾段限制；属性断言覆盖空选的真实风险、父/节点身份、Hold 尾节点只读、批量操作和选择切换后的公式恢复；包设置覆盖真正继承值、未设置、暂时关/开覆盖保留输入以及未更改数值的原始精度。结构、差异、站点静态检查与 7 项网站测试通过。
- 预览来自当前控件：工作台侧栏（`tmp_shots/ui-layout-second-pass/workbench-layout.png`）、Scroll 标签页（`tmp_shots/ui-layout-second-pass/timing-scroll.png`）、包与差分设置（`tmp_shots/ui-layout-second-pass/package-settings.png`）。未启动可见窗口、Godot 或重新出包，未做系统 DPI 或真实文件选择器验收。

## 2026-11-26 · 制谱器首批排版整理

- Shell Release 构建（`.tmp/ui-layout-release-build.log#L16-L30`）与 Shell 无窗口回归（`.tmp/ui-layout-headless.log`）退出 0；构建 0 错误，保留 10 条既有警告。回归覆盖中英文等宽工具网格与窄栏回单列、选中与键盘焦点、32 DIP 字段和 36 DIP 底栏、表单错误不移动按钮，以及属性几何、类型/轨道、流速的操作边界。架构与 diff 检查通过。
- `DYNA_WORKBENCH_LAYOUT_PREVIEW` 可从无窗口回归输出侧栏组合（`tmp_shots/ui-layout-first-pass/workbench-layout.png`）、添加差分（`tmp_shots/ui-layout-first-pass/add-difficulty-layout.png`）和 BPM 导入（`tmp_shots/ui-layout-first-pass/bpm-import-layout.png`）的真实 Avalonia 控件渲染。图片用合成谱面，不覆盖 Windows 原生窗口、Godot 舞台或系统 DPI 的实机表现；未打开可见窗口或重新出包。

## 2026-11-26 · 制谱器行内悬停帮助

- Shell Release 构建与无窗口回归（`.tmp/ui-inline-help-headless.log#L326-L333`）退出 0。验证标题与 `ⓘ` 同行、不点击即可悬停显示、移出立即关闭、紧凑提示框边角与图标对齐、中英文即时切换、空格打开和 Esc 关闭。封面工具栏原有操作控件仍垂直对齐。架构检查、站点检查、7 项网站测试及差异检查通过；未打开可见窗口或重新出包。

## 2026-11-26 · 制谱器双语文案清理

- Release 全量非图形验证（`.tmp/ui-copy-verify-release.log#L1653`）退出 0。三端编译 0 错误（Shell 保留 10 条既有警告）；核心、制谱、回环网络、商店、Shell 无窗口、71 项发布工具、4 项录制构建和 6 项录制门禁通过。初次 Debug 验证遇到正在运行的未保存草稿占用可执行文件，改用 Release 构建，没有关闭或操作该窗口。
- Shell 无窗口回归（`.tmp/ui-copy-verify-release.log#L1360-L1367`）覆盖 `ⓘ` 的鼠标/键盘打开、正文和无障碍名称随语种更新、零风险不显示说明、包试听未设置及显式修改后的标签和提交值；另覆盖添加差分的试听输入错误、封面帮助随模式切换和视频无试听时的提示；去掉最后一处底栏调试输出后，Shell Release 构建与无窗口回归（`.tmp/ui-copy-shell-headless.log`）再次退出 0。两份教程的站点检查和 7 项网站测试通过；核对本地化键、格式参数及既有操作控件的尺寸位置未变。未启动可见窗口或 Godot、做 DPI/实机验收或出包。

## 2026-11-26 · 制谱器媒体撤销边界与 Windows 产品 CI

- [制谱器专项](<../../../tools/chart-editor-tests/Documents/EditorMediaHistoryTests.cs>)和 `python -B tools/verify.py --no-restore` 退出 0。核心验证媒体独立 dirty、混合设置原子回滚、撤销与重做保留媒体、保存并重开的录音和封面字节、差分创建/复制重做后的录音。[Shell 无窗口回归](<../../../editor/shell/SaveInteractionVerification.cs>)另验证后台保存捕获旧快照时，同一包内路径的新媒体在下一次保存才生效；设置页的 Ctrl+Z/Y 不改媒体。三端 Debug 构建 0 错误（Shell 10 条既有警告）；71 项发布工具、4 项录制构建和 6 项录制门禁通过。未启动 Godot 或出包。
- [产品验证工作流](<../../../.github/workflows/product-verification.yml>)的 YAML 与 PowerShell 静态检查通过；[来源快照](<../../../release/provenance-sources/README.md>)和[换行属性](<../../../.gitattributes>)使干净检出不依赖本机设计目录，并保持原有 SHA-256。Windows 换行设置下的隔离 Git 检出通过发布工具和录制检查（1 项可选本地参考跳过），关闭自动换行后发布合同也通过。本项隔离验证用本机 Python 3.14，未运行 GitHub 托管工作流或冷还原 .NET 依赖，也未改 Pages、提交或推送。

## 制谱器 UI 回归覆盖

这份清单维护回归的覆盖层级，具体执行日期与结果见[近期记录](<../../verification.md#最近验证记录>)和[历史证据](<../../verification.md#历史证据索引>)。用户已确认 2026-11-09 的基础编辑与预览批次，并通过[2026-11-27 Windows 补验](<../../verification.md#2026-11-27-windows-用户验收>)。下表保留未穷尽的边界，不撤回已确认的工作流。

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
- 已完成的实现流水见 [历史实施切片](<2026-11-07-editor-ui-implementation.md>)。
- Auto 预览已接游戏共用视觉；`--verify-auto` 验证对象状态，不是 GPU 像素、听感或所有真实窗口输入。
