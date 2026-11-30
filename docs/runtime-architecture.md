# Dynamite Universe 运行时架构

> 本文描述当前社区客户端的职责边界与重构不变量。它不是玩法规格；判定与布局的权威规则仍见
> `gameplay-spec.md`、`chart-format-v2.md` 和 `GameplayMain.cs` 顶部的测量注释。

## 1. 分层与依赖方向

```text
client Godot scenes / UI / gameplay ──► presentation ──► shared
client services / input / audio ─────────────────────► shared
editor Godot ──► presentation + chart-editor-core ────► shared
editor shell ──► chart-editor-core + shared
editor shell ◄── JSON-lines IPC / Win32 HWND ──► editor Godot
chart-tool / core tests ─────────────────────────────► shared
```

- `shared/` 不依赖 Godot，拥有谱面模型、legacy/v2 语义、精确时间线、判定计划、判定规则、
  分数 identity、Gameplay Digest 和确定性 v2 JSON。
- `client/` 是 Godot 适配层：读取本地包、创建节点和音频播放器、归一化输入、驱动 shared
  判定、保存用户设置与成绩、展示各场景。
- `presentation/` 是共用 Godot 视觉程序集：字体、基础 UI、音符外观和舞台。它不引用 client/editor，
  不读取其全局设置/会话；由调用方传入视觉参数。资源路径保持，两端各自提供资源。
- `tools/chart-editor-core/` 是纯 C# 的可编辑文档、命令、文档会话、画布投影及草稿模型。
- `tools/` 与 `tools/chart-editor*` 使用 shared 作为格式和规则来源；客户端不得引用 editor 项目。

## 2. 场景与会话流

```text
main.tscn ── PLAY ──> song_select.tscn ── START ──> gameplay.tscn
     ↑                     ↑                         │
     └──── settings.tscn ──┴──── result / pause ──────┘
```

- 场景文件是轻量入口；`Main`、`SongSelect`、`SettingsScreen` 和 `GameplayMain` 在运行时创建
  控件。
- `GameSession` 管本地设置、成绩、曲库、已提交的谱面选择与预加载；`OnlineSession` 单独管理服务器条目、进程内账号会话和安装服务。首页账号入口无需先登录；商店入口要求已登录，首次安装后可定位到选曲页。
- `SongSelect` 的浏览状态不等于已提交选择；START 才把当前选择交给游玩。预加载使用 `(LibraryId, chartId)`，不把浏览中的另一首歌隐式设为已选。本地显式 v2 谱面重新进入选曲、重选或切差分时重新读取录音；已经就绪的选择到 START、实际游玩和本局重开使用同一份录音与成绩身份，不随外部同名替换改变。

## 3. 谱面加载与格式边界

`ChartCatalog` 分两步合成曲库。先枚举手工目录：游戏在 Godot 编辑器/Internal 下先读 `res://testdata/packs` 再读 `user://charts`，同 id 的用户包覆盖开发包；Public 与未分类导出只枚举后者。再从安装器读取已完成安装的凭据，核对谱包 id 后追加到列表。商店包使用独立 `LibraryId`，可与同 id 的手工包或其他来源的商店包并存，不改变 Public 的 testdata 禁令。

`ChartLoadService` 是加载模式边界：

- 显式 v2：必须走 shared 严格解码、跨文件校验与 Digest 路径，失败即拒绝。文件系统录音只捕获一次字节；音频时长、缓存匹配和成绩身份均由这次快照产生，试听和实际游玩使用同一个已解码音频流。`res://` 继续使用 Godot VFS 与导入资源，沿用空音频 Digest 约定；
- normal legacy：先尝试 legacy → v2 语义转换；成功转为 v2 的本地录音也使用同一字节快照。转换不适用时保留 legacy-direct 兼容路径；
- explicit legacy-direct：仅供兼容/一致性验证，不能替代显式 v2 的 fail-closed 行为。

`ChartPack` / `ChartDiff` 是 UI 的稳定目录元数据模型；`LoadedChart` 是供 gameplay 使用的
运行时图、时间线、scroll、同步描边、成绩身份与派生统计的只读载体。

## 4. GameplayMain 的协调顺序（不可重排）

每帧的执行顺序是行为合同：

1. 读取/推进 `SongClock`，在录音 EOF 后由 `GameplayEndCondition` 继续时钟，按未校准媒体秒采样 Storyboard；
2. 计算当前 BarTime；
3. 生成音符视图；
4. 更新音符、连接体与延后视觉；
5. 将 Godot 输入归一化为帧触点快照；
6. 更新 Hold/Mixer sustain 状态；
7. sweep 尚未结算的判定单元；
8. 收尾已结束的 Mixer；
9. 刷新 HUD 并写 Internal verification trace；
10. 判断结束并展示结算。

第 10 步在谱末 +2 秒、音频自然结束、已挂载的 Storyboard 自然结束均满足，且所有判定已处理后才 `ShowResults`。音频 EOF 后用真实帧 `delta`（单帧上限 0.5 秒）给判定和演出续时；回退／固定帧时钟不要求不可观察的音频 EOF。
BLEED 耗尽在本帧第 8 步之后单独短路：先发布0血 HUD 快照，再 `Pause()` 并以 `stageFailure` 进结算，不写普通帧 trace，也不延迟失败。

`JudgePlan`、`JudgeEngine`、`InputJudgeRules`、`V2InputProtection`、
`SustainJudgementRules`、`VisualScrollMath` 和 `DropSpeedMap` 是 shared 权威规则，客户端
只编排它们，不复制规则。

Mixer 的 `MixerRuntime` / `MixerContactGeometry` / `MixerTimeline` 位于 shared：输入按时间戳推进，
接收头独立于手指存活，路径边界用 evaluator 多项式求根。`GameplayMain.Mixer.cs` 负责输入投影、
早头授权和视图更新，缓存 tick 结果给第 7 步统一应用，不能提前按 Mixer 分组修改 Score/Combo。

需要区分两种时间：

- **song-clock time**：音频播放、判定和普通 legacy 显示使用；
- **chart/audio time**：v2 timeline/scroll 查询使用，按现有用户 timing offset 换算。

不要借由重构调整这两者的算式。

实时音频补偿读数在 SongClock 通过 `MonotonicSongPosition` 保证单次播放周期不回退；
输入时间戳与帧时钟共享下限，恢复保留暂停下限，显式 Play/Seek 才重置。回退期间等待音频追上，
不累加假时间，用户校准仍在原始音频位置过滤后叠加。Mixer 另对迟到输入作顺序容错。

## 5. 展示、成绩与发布不变量

- `GameplayStageRenderer`、`GameplayHud`、Pause 和 Result 是展示层；HUD 接收显示值快照，成绩计算/写入仍由 gameplay 在显示
  Result 前执行。结算的展示顺序是 `ResultFlow`（前奏 → 结算页）：`ResultOutcomePrelude`
  以压暗/斜纹区/结果字标做 1.55s（Reduced 0.26s、Off 0）前奏，自带 `_Process`，因为
  `ShowResults` 之后游玩场景不再推进帧逻辑；随后现有 Result v2 用两扇不透明屏风合拢才隐藏舞台，
  屏风背后先铺不透明结算背景，再拉开、播放评级帧、浮现各组信息。封面只在顶部小图中显示，
  缺图使用 clean-room placeholder。Reduced/Off 同样先接管不透明背景，不能让游玩层透出。
  `ResultScreen` 展示数据（含与字标同源的 AP/FC 徽章）和本局上传状态/重试入口，不计算成绩；`ResultRevealTimeline` 管理屏风时序/加载等待/跳过，
  `ResultPreludeTimeline` 管理前奏时序，`ResultOutcome` 是唯一分类器，
  `GameplayMain.ShowResults` 继续拥有成绩快照与保存职责，并且只执行一次。
- 本机 BEST 先按 Standard/Hardcore 分区；区内 strict v2/成功转换以 `(packId, chartId, rulesetId, gameplayDigest)` 为键，legacy-direct 保留 `packId:diff`。旧成绩备份后保留为未分类历史；AUTO 不写本地成绩也不上传。联网时由 `GameplayOnlineRun` 捕获开局来源，结算上传不改变本地保存、判定或帧顺序。
- 玩法坐标固定为 1920×1080。不能引入自适应游玩布局，且改布局数值前必须先更新相应测量依据。
- Public APK 绝不扫描、加载或打包 `client/testdata/`，也不得包含任何非 clean-room 素材或谱面。

## 6. 当前编辑器适配边界

- `editor/shell` 的 Avalonia 进程拥有文件对话框、i18n、Dock 和快捷键；现有 Godot `editor` 进程通过 JSON-lines IPC 接收 Chart 快照并回传选择/时钟/按键，Win32 HWND 嵌入 Dock 文档。
- `EditorDocumentSession` 管理打开/草稿/保存；`EditorPackageRepository.Open` 做本地 strict v2 目录包打开。Shell 负责文件交互，`ShellChartEditor` 把舞台、Inspector 与 Timing 意图转换为核心文档命令；窗口不拥有格式或判定规则。
- Godot 预览通过 `V2RuntimeAdapter`、`V2BpmTimeline`、`V2ScrollMap` 和 `VisualScrollMath` 使用游戏几何；音频预览支持 WAV/MP3/Ogg/FLAC。玩家流速、音乐倍率、预览音量与特效档位只影响当前预览，不写谱面或游戏设置。仅预览调用显式豁免空草稿的计分 Note 要求，默认 strict 与写包不变。
- `EditorStageAuthoring` 拥有 SELECT/PLACE/PATH/PAN 手势，`EditorStagePlacement` 拥有轨道投影、吸附与时间反查；根控制器补收全局左键松开。手势提交经 Shell 转成可撤销命令，不直接修改权威文档。双击插点使用 shared 路径采样，精确时间编辑保留原始 BarTime。
- `EditorMarqueeSelection` 拥有当前轨道的谱面位置/时间框选状态；按下固定起点，播放与 seek 更新终点，完整父 Note 数据参与范围判断，不依赖 Auto 视图是否可见/已回收。舞台只投影选框和数量，控制器经既有 selection IPC 提交身份；框选本身不写文档、不进入撤销栈。
- 同差分编辑通过带 revision 的 `update` 保留播放状态、播放头和选择；切包/差分/音频来源走完整 `load`。`EditorPreviewController` 拥有音频与 IPC，`EditorAutoTimeline`/`EditorAutoPreview` 驱动共用渲染器；seek/编辑静默重建、普通暂停冻结，不补播历史命中；滚轮向前导航单独派发跨过的 Auto 判定，向后静默重建并重新允许命中，暂停滚轮仅推进视觉而不启动音频。
- `EditorContextMenu` 只拥有舞台内右键控件和输入消费；工具请求回到 Shell，音量与特效交给预览控制器。不会成为第二个文档写入口。
- `EditorGameplayDigest` 保持纯核心；工作台保存链路通过文档会话调用 shared 的 `V2PackageWriter.Write/Create`。保存成功才 MarkSaved，失败保留 dirty 与内存文档；磁盘发布后的清理异常不等于完全回滚。完整能力与限制见 [DynaMaker UV](<dyna-maker-uv.md>)，启动入口见 [editor README](<../editor/README.md>)。

## 7. 回归层级

- **构建层**：`cd client && dotnet build` 必须 0 error。
- **shared 行为层**：`tools/core-tests` 覆盖 timing、input、sustain、score、legacy/v2 语义，
  以及结算相关纯逻辑（屏风揭示、字标前奏三档、结果分类、音频／演出／谱末收尾）。
- **格式层**：chart-tool self-test、editor tests 和 schema validator 验证 v2 转换、编码、Digest
  与包安全性。
- **等价层**：涉及 legacy/v2 runtime 行为时，以 Internal deterministic trace / frame hash
  比较作为附加护栏；不用手工启动游戏替代自动回归。

## 8. 当前拆分与结构检查

文件导航与后续对象级拆分见 [模块地图](<module-map.md>)。
`GameplayMain.Input` 注入投影函数给 shared `PointerInputBuffer`，帧快照和指针生命周期由后者维护。
`SongDetailRequest` 与 `SongPreviewPlayer` 各自使用 shared `LatestRequestLoader` 管理详情/试听任务；
主线程消费结果，仍由页面核对当前选择并更新控件。`SongCardMotion` 拥有卡片动画状态，
`SongDetailCard` 拥有卡片控件与展示；页面保留列表、加载身份、缓存和导航。`CalibrationSampling`
拥有采样相位、热身、入样和完成，`CalibrationBeatSource` 拥有合成节拍与零偏移时钟；页面保留展示和设置保存。
`GameplayPauseOverlay` 拥有暂停状态、覆盖层和动效，宿主保留输入清理、播放暂停/恢复与导航。
HUD v8 的 `GameplayHudHeader` 装配统计/暂停/血条；`GameplayHudPlate` 与 `HudLightState` 只表达值变化，`GameplayBleedBar` / `BleedHudState` 只显示真实 BLEED 快照，不拥有判定规则。分档与暂停边界见 [HUD v8](gameplay-hud-v8.md)。
`ResultFlow` 拥有“字标前奏 → 结算页”的交付顺序与“只一次”闸门，`ResultOutcomePrelude` 拥有前奏节点与
自己的 `_Process`，`ResultOutcome` / `ResultPreludeTimeline` / `ResultInputGuard` / `GameplayEndCondition`
是纯 C#（core-tests 直接链接）；`GameplayMain` 只保留成绩快照、归档节奏与导航回调。
editor 使用 ChartEditor.Core 和 Presentation 程序集，已移除所有 client 源码链接。

Godot 页面分部文件仍共享宿主状态，不能以单个入口变短认定整个类已解耦。
[结构检查](<../tools/architecture/check.py>)检查依赖方向和显式源码链接；行数只在可选报告中展示，不是门禁。
[统一非图形回归](verification.md#非图形复验命令)在此基础上构建游戏与两套编辑器宿主，运行核心、编辑器、网络、Shell 无窗口及发布工具回归，最后检查 diff；真实数据库和窗口专项另行执行。

第二轮中 GameplayMain 把渲染与特效生命周期交给 `GameplayNoteRenderer` / `GameplayEffects`，
`SustainRuntime` 仅保存判定状态；渲染只读取 `SustainVisualSnapshot` 值和判定结果。
节点仍挂在原 `_noteRoot`，创建/回收顺序及每帧协调顺序保持。editor 的文档和草稿资源归
`EditorDocumentSession`；现行舞台手势由 `EditorStageAuthoring` 协调，Shell 将提交转换为文档命令。选曲浏览归 `SongBrowseState`。
早期画布已退役；当时的草稿保存修正见 [第二轮行为核对](<archive/reports/2026-10-25-modularization-phase2.md>)。

第三轮的公共视觉、HUD、音源、独立控件、editor 页面与画布模型见 [第三轮行为核对](<archive/reports/2026-10-25-modularization-phase3.md>)。
控件通过 provider 获取当前动效/落速，不保存全局会话；公共视觉无应用级依赖。
无窗口前后轨迹与桌面程序集发布验证不替代 APK 导出和设备视觉、触控、声音验收。
