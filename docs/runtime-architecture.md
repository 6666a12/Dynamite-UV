# 游戏运行时

本页说明场景如何交接数据、判定帧的执行顺序和修改时需要保留的行为。依赖与源码入口见[模块地图](<module-map.md>)，判定与计分见[玩法规格](<gameplay-spec.md>)，页面操作见[本体界面](<game-ui.md>)。

## 场景与会话

[首页](<../client/scripts/Main.cs>)展开后进入普通选曲或商店。设置可从首页或选曲打开，校准和配色返回设置。演奏、暂停和结算共用游玩场景。返回曲库时恢复浏览状态，同曲重开新建一局。

| 状态 | 持有者与生命周期 |
| --- | --- |
| 菜单 | [MenuRuntime](<../client/scripts/ui/common/MenuRuntime.cs>)保存本次启动的页面来源、曲库浏览位置、主题资源和在途任务。跨启动偏好由 [MenuPreferences](<../client/scripts/ui/settings/MenuPreferences.cs>) 保存。 |
| 本机游戏 | [GameSession](<../client/scripts/game/session/GameSession.cs>)持有设置、成绩、曲库、预加载与已提交选择。浏览另一首歌不改写本局选择。 |
| 联网 | [OnlineSession](<../client/scripts/game/session/OnlineSession.cs>)持有服务器、进程内会话和安装服务。[GameplayOnlineRun](<../client/scripts/game/gameplay/GameplayOnlineRun.cs>)固定本局来源与账号。 |
| 本局 | [GameplayMain](<../client/scripts/game/GameplayMain.cs>)持有播放、判定引擎、持续状态、结算资格和导航。展示层读取快照，不回写成绩。 |

[TouchPage](<../client/scripts/ui/common/TouchPage.cs>)负责菜单命中、轻点和拖动互斥、失焦和取消。演奏另用多指输入缓冲。[MenuRuntime](<../client/scripts/ui/common/MenuRuntime.cs>)根据可见页面与转场选择[菜单采样](<game-ui.md#sampling>)，恢复倒数与演奏沿用舞台采样。

## 从浏览到开局

1. [LibraryVisit 与 LibraryList](<../client/scripts/ui/song_select/LibraryList.cs>)按曲库身份和差分恢复浏览，结合搜索、等级及当前模式的 BEST 过滤。尚未核对身份的差分不能算未玩。[TempoList](<../client/scripts/ui/song_select/TempoList.cs>)按可见区域补充速度信息。
2. [Audition](<../client/scripts/ui/song_select/Audition.cs>)发起带代次、`LibraryId` 和 `chartId` 的请求。重选或切差分时丢弃过期结果。本地严格谱包重新选择时要重新核对音频，即使文件名相同。录制专用流程使用预检固定的数据。
3. [SongSelect](<../client/scripts/ui/song_select/SongSelect.cs>)只接受当前包和差分的已准备结果。在 [TransitionDirector](<../client/scripts/ui/transitions/TransitionDirector.cs>) 切场景前提交选择、交接封面并释放菜单模型缓存。进歌或重开可缩短展示，仍需等待场景就绪。
4. 游玩入口核对选择与判定预设。已准备的本地严格谱面在试听、开局和本局重开使用同一次录音快照及成绩身份。新局重新确定成绩资格。载入失败时回退到可操作页面。

## 3. 谱面加载与格式边界

[ChartCatalog](<../client/scripts/game/charts/ChartCatalog.cs>)先扫描目录，再追加安装凭据完整且包 ID 一致的商店谱包，最后按标题和 `LibraryId` 排序。

- Godot Editor 或带 `internal_testdata` 的构建先扫 `res://testdata/packs`，再扫 `user://charts`。同 ID 的手工包覆盖开发包。Public 与未分类导出只扫用户目录。Public 禁止打入或加载测试数据。
- 商店包有独立 `LibraryId`，可以与同 ID 手工包或其他来源的安装并存。手工 [ZIP 导入](<gameplay-spec.md#local-zip>)走独立暂存和校验，不生成商店凭据。
- [ChartPack](<../client/scripts/game/charts/ChartPack.cs>)和 `ChartDiff` 是目录元数据。[ChartLoadService](<../client/scripts/game/charts/ChartLoadService.cs>)通过 [V2Integration](<../client/scripts/game/charts/V2Integration.cs>)加载，返回供游玩使用的 `LoadedChart`。

| 来源 | 处理规则 |
| --- | --- |
| 显式 [v2](<chart-format-v2.md>) / [v2.1](<chart-format-v2.1.md>) | 严格解码并跨文件校验，生成 Gameplay Digest。校验失败即拒绝。 |
| [v3](<chart-format-v3.md>) | 只接受 Editor / Internal 合规本地扫描目录，重验来源和路径。拒绝商店安装、普通 ZIP 导入及 v2 专用加载模式。当前不接 Storyboard 或制谱视频导出。 |
| 普通 legacy | 优先在内存中转换到 v2 语义。默认模式下转换遇到 `InvalidDataException` 时回到 legacy-direct，如空 BPM 时间线。 |
| 强制 legacy-direct | 用于兼容性与一致性验证。拒绝显式 v2 / v3 包。 |

本地严格加载或成功转换时，录音时长、解码流与内容身份来自同一次字节快照。`res://` 通过 Godot VFS 与导入资源访问，沿用虚拟资源的音频摘要约定。禁止把导出后的虚拟路径当作普通系统文件。

## 演奏帧顺序

[GameplayMain._Process](<../client/scripts/game/GameplayMain.cs>)在等待开局、暂停或结算时不推进普通帧。固定时钟验证等待授权帧时丢弃待处理输入。活跃帧保持下列顺序。

1. [SongPlayback](<../client/scripts/game/gameplay/SongPlayback.cs>) 推进播放，采样媒体秒和判定秒。[结束条件](<../client/scripts/game/gameplay/GameplayEndCondition.cs>)处理音频 EOF 后的补时。
2. 按媒体秒更新 Storyboard，按有效判定秒取得当前 BarTime。
3. [GameplayNoteRenderer](<../presentation/game/GameplayNoteRenderer.cs>)生成音符，更新视图、连接体和延后视觉。
4. `FlushPendingInputs` 形成帧触点快照，再执行 `UpdateSustainStates`。
5. `SweepJudges` 按统一判定顺序结算单元，随后 `FinalizeEndedMixers` 收尾。不能按 Mixer 分组提前改动分数和 Combo。
6. 如 BLEED 耗尽，先发布零血 HUD 快照，再暂停音频、进入失败结算并返回，跳过普通帧 trace。
7. 否则刷新 HUD，写入已启用的验证 trace。验证达到目标帧可直接退出。
8. 正常局须同时满足[谱末、音频与演出终点](<result-v2-design.md#正常完成>)并扫完全部判定单元，才能结算。

### 时钟与输入

[SongClock](<../client/scripts/audio/SongClock.cs>)先保持原始音频位置单调，再加玩家校准。输入时间戳和帧时钟共享下限，暂停恢复保留下限，显式播放或跳转才重置。读数回退时等音频追上。演出用未校准媒体秒，谱面、输入和尾段判定按[偏移公式](<gameplay-spec.md#10-设置音频与持久化>)换算。

[shared](<../shared/>)拥有判定计划、输入保护、持续规则、路径求值与滚动数学。[Mixer 适配](<../client/scripts/game/gameplay/GameplayMain.Mixer.cs>)处理投影、早头授权和视图，接收头按时间戳推进，独立于手指存活。详见 [Mixer 规则](<mixer-receiver.md>)。

### 暂停、结算与验证

[暂停面板](<../client/scripts/game/gameplay/GameplayPauseOverlay.cs>)管理覆盖层和恢复倒数，宿主清理输入并控制播放。结算前只生成一次成绩快照和本机更新结果。[ResultFlow](<../client/scripts/ui/results/ResultFlow.cs>)协调可选前奏和成绩页，页面自行推进动画。[本机 BEST](<gameplay-spec.md#本机数据与成绩>)与[联网结果](<network-services-phase1.md#本机最佳成绩与结算上传>)互相独立。

改动时保留固定 1920×1080 演奏几何，先查[标定](<pixel-calibration.md>)。结构与核心用例见[非图形验证](<verification.md#非图形复验命令>)，涉及加载和帧顺序时可补做 Internal 确定性 trace 与帧哈希比较。此前[职责拆分](<archive/reports/2026-10-25-modularization-phase2.md>)和[共享展示验证](<archive/reports/2026-10-25-modularization-phase3.md>)保留当时的条件。
