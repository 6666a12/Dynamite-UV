# Dynamite Universe 当前客户端玩法与 Legacy 格式

本文说明客户端的 legacy 读取、判定、计分和演奏布局。格式以[冻结 v2](<chart-format-v2.md>)、[v2.1](<chart-format-v2.1.md>) 和 [v3](<chart-format-v3.md>) 为准。默认读取 legacy 时先尝试转换，显式声明的严格格式失败即拒绝。参见[加载边界](<runtime-architecture.md#3-谱面加载与格式边界>)、[原版研究](<original-judgement-analysis.md>)和[几何测量](<video-geometry-analysis.md>)。

## 1. 当前 Legacy 谱面数据

客户端当前读取的社区谱面 JSON 沿用逆向得到的三轨结构，由 `DynamixChartLoader` 解析。

### 1.1 顶层字段

| 字段 | 类型 | 当前用途 |
| --- | --- | --- |
| `name` | string | 解析标题与原始难度号 |
| `Baked_TotalMainNote` | int | 旧格式兼容字段；当前主判定总数由 `JudgePlan` 重算 |
| `TimeLine.BakedBarSections` | array | BPM 时间线 |
| `NoteSystem__DropSpeeds` | array | `{BarTime, Value}` 视觉速度事件 |
| `NotesLeft` / `NotesCenter` / `NotesRight` | array | 三轨音符 |
| `get_type` | 任意 | 导出器附加字段，loader 忽略 |

### 1.2 音符字段

| 字段 | 类型 | 当前语义 |
| --- | --- | --- |
| `Id` | int | 谱内唯一 id |
| `SubNoteId` | int | 同轨下一路径节点；`-1` 表示结束 |
| `Type` | 1..9 | 见 [音符类型](<#3-type-19-权威语义>) |
| `Baked_SyncNote` | int | 多押视觉标记；运行时只判断是否非零 |
| `BarTime` | float | 小节时间，1 bar = 4 拍 |
| `Position` | float | 条的左缘 P |
| `Width` | float | 条宽 W；实际范围为 `[P,P+W]` |
| `Baked_Second` | float | 烘焙命中秒；空 BPM 时间线时使用 |

Position 不是中心点。渲染中心必须使用 `P+W/2`，空间判定必须使用完整范围
`[P,P+W]`。

### 1.3 谱面包

谱面包目录包含：

```text
meta.json
chart_<diff>.json
<audio file>
<optional cover file>
```

`meta.json` 提供 `id/title/artist/charter/audio/cover/charts[]`。Godot 编辑器或 Internal 先扫描 `res://testdata/packs`，再扫描 `user://charts`。同 ID 的手工包覆盖开发包。Public 与未分类导出不扫描内部目录。商店安装按完成凭据纳入曲库，见[加载边界](<runtime-architecture.md#3-谱面加载与格式边界>)。

<a id="local-zip"></a>

**本地 ZIP 导入**　[选曲页](<../client/scripts/ui/song_select/SongSelect.cs>)顶部点「导入 ZIP」，用系统选择器打开一个不超过 128 MiB 的 legacy 或 v2 谱包。`meta.json` 须在根目录或唯一顶层文件夹。[导入器](<../client/scripts/game/charts/LocalZipChartImporter.cs>)检查全部差分和音频后安装到 `user://charts`，保留原 ZIP，拒绝重复 ID。成功后清空搜索与筛选并定位到新曲。Android 使用系统授予的文件访问权限，[真机验证待做](<verification.md#android-真机集中回归待安排>)。[v3](<chart-format-v3.md>)仅限 Editor / Internal 扫描合规的本地目录。

### 1.4 与正式 v2 的边界

正式格式见 [v2 规格](<chart-format-v2.md>)。它使用 `dynamite-uv-pack` /
`dynamite-uv-chart`、精确有理 BarTime、`center+width`、内嵌 Hold/Mixer nodes、Hold `judge`、
严格正向 Scroll 和 Gameplay Digest。v2 为无损迁移既有谱面允许三轨 Mixer 和超出推荐 `[0,5]`
安全区的有限 center/正 width；消费者不得擅自 clamp。同步 Tap 金框由精确时间与异轨按下型
父 Note 派生，不保存 `Baked_SyncNote`。本节的 float BarTime、左缘 Position、`SubNoteId` 与烘焙字段只描述 legacy-direct 输入。
当前客户端已支持 strict v2，并默认尝试 legacy→v2 转换；适配器在内部保留兼容 Note 图，同时携带精确时间、路径 evaluator 和判定元数据。

Hold 首次失联时冻结宽限截止时间。Mixer 头按四档判定，后续点按 Perfect / Miss 结算。v2 Hold 的 `judge:false` 节点只塑形，legacy 路径节点保留原主判定口径。成绩身份见[本机数据与成绩](<#本机数据与成绩>)。

## 2. 时间、BPM 与变速

### 2.1 BarTime 与秒互转

每个 BPM 段包含 `BPM`、`BarTime` 和 `Seconds`。对任意 bar：

```text
i = 最后一个满足 sections[i].BarTime <= bar 的段
sec = sections[i].Seconds + (bar - sections[i].BarTime) * 240 / sections[i].BPM
bar = sections[i].BarTime + (sec - sections[i].Seconds) * sections[i].BPM / 240
```

时间线存在时，loader 使用该公式统一重算所有 note 的 `Second`；时间线为空时使用
`Baked_Second`。默认 BPM 查询回退值为 150。

### 2.2 DropSpeeds

`NoteSystem__DropSpeeds` 只影响视觉位置，不改变命中秒。

- 同一 BarTime 的后一个事件覆盖前一个。
- 首事件之前和末事件之后使用端点值。
- 相邻事件之间按 BarTime 线性插值，不使用阶跃。
- 每帧先把歌曲秒换算为 `currentBar`，以便在 BarTime 轴上采样当前谱面流速；移动距离则按音频秒计算：

  ```text
  visualDistancePx =
      (note.Second - currentSecond)
      * speed(currentBar)
      * playerScale
      * noteScrollSpeedMultiplier
      * 1026px/s
  ```

  `noteScrollSpeedMultiplier` 是 v2 父 Note 的可选字段，缺省为 1；legacy-direct 恒为 1。Hold/Mixer
  的头、全部路径点和连接体共用父 Note 倍率，Miss 下穿速度同样乘以该值。它只改变视觉，不改变
  命中秒、判定窗口、路径求值或计分。

- 使用当前流速乘完整剩余音频秒，不对历史流速积分；升速时 note 仍可暂时远离判定线，
  再随剩余时间缩短而折返，已生成 note 回退出屏时不销毁。
- 玩家落速倍率为 `FallSpeedLevel/10`，与谱面速度相乘。
- Lv10、DropSpeed=1 的二维标尺恒为 150 BPM 基准的 `1026px/s`，不随谱面 BPM 改变。
  BPM 只负责 BarTime/秒换算和命中时刻。
- Center/Side 的可见行程保持 790px/691px；Side 的屏幕移动距离额外乘 SideDistScale
  （当前保留行程比 `691/790 ≈ 0.8747`，2026-10-17 用户实机反馈基本通过）；
  位置直接映射到现有二维轨道，不做透视投影。
- 空 BPM 时间线直接使用 `Baked_Second` 作为 note 命中秒，仍使用同一套固定秒速模型。

## 3. Type 1–9 权威语义

| Type | 名称 | 判定 | 当前视觉 |
| --- | --- | --- | --- |
| 1 | Tap | 普通输入 | 蓝色切角渐变、上缘高光和受控辉光；SyncNote 非零时金色描边 |
| 2 | Drag | 接触判定，按住经过即可 | 绿色切角渐变和方向纹 |
| 3 | HoldHead | Hold 起点输入 | 琥珀切角渐变头、半透明连接体和亮侧边 |
| 4 | HoldNode | Hold 路径节点/尾 | 中间控制节点隐藏；尾节点保留琥珀材质 |
| 5 | ExTap | 当前窗口倍率 1.0，Good 窗内 Perfect，否则输入 Miss | 冰蓝切角渐变和虚线芯 |
| 6 | MixerHead | Mixer 起点输入 | 粉色纹理头；接上后在线上显示动态头 |
| 7 | MixerNode | Mixer 路径节点/尾 | 控制节点隐藏，只显示节点间细连线 |
| 8 | Mine | 危险窗内触碰为 Miss，未触碰为 Perfect | 暗红危险斜纹 |
| 9 | BarLine | 无判定单元 | 低亮中性扫描线 |

T3/T4 和 T6/T7 通过 `SubNoteId` 组成同轨路径。构建路径时按 id 跟随到 `-1`；
悬空引用、环和无有效尾节点均安全终止。

`Baked_SyncNote != 0` 表示同一 BarTime 在其他轨存在按下型 note。当前只在 T1 Tap
上绘制金色多押描边；其他类型保留数据但不画框。SyncNote 不影响判定。

## 4. 难度与判定窗口

### 4.1 预设映射

| 难度键 | 判定预设 |
| --- | --- |
| `casual` | Casual |
| `normal` | Normal |
| `tutorial` | Tutorial（仅当前内置/legacy；v2 社区包禁止） |
| 其他键（含 hard/mega/giga） | Hard |

### 4.2 窗口

普通 Perfect/Great/Good/Miss 窗固定按 `StandardBPM=150` 换算：

| 窗口 | Casual/Tutorial | Normal | Hard |
| --- | --- | --- | --- |
| Perfect | ±100ms | ±62.5ms | ±62.5ms |
| Great | ±150ms | ±150ms | ±112.5ms |
| Good | ±200ms | ±200ms | ±162.5ms |
| Miss 候选范围 | ±250ms | ±250ms | ±250ms |

当前 EX-Tap 窗口倍率 `1.0`（与 Tap 同窗），判定为二值 —— `|Δ| ≤ Good` 一律
Perfect，落在输入窗内但超出 Good 窗（早侧或晚侧）立即按输入 Miss 结算，无触点直到超时才
是 AutoMiss；该类型与其他类型一样参与同帧时间锁。

### 4.3 游玩模式

| 模式 | 判定预设 | 说明 |
| --- | --- | --- |
| Standard（缺省） | 按难度映射（[预设映射](<#41-预设映射>)） | 与既有行为一致 |
| Hardcore | 强制 Hardcore 实例 | Hard 窗口 ×0.5：Perfect ±31.25ms / Great ±56.25ms / Good ±81.25ms / Miss ±125ms（`barTime` = Hard × 0.5，×240/150 换算）。对**任何难度**生效；Holding 断触宽限沿用 Hard 值 0.125 bar |

在选曲「游玩配置」或设置中的「游玩设置」选择模式，存入 `user://settings.json` 的 `gameplayMode` 字段，默认 `standard`。

BLEED 是独立修饰项，`bleedEnabled` 默认关闭。Standard 下可自行切换，Hardcore 下强制开启并锁定，切回 Standard 恢复原选择。血量初始值与上限均为 100，按[真实判定](<../shared/Judge/BleedHealth.cs>)结算。

| 判定 | Standard（`BleedEnabled`） | Hardcore（强制开启） |
| --- | --- | --- |
| Miss | −2 | −4 |
| Perfect | +0.2 | +0.1 |
| Great / Good | +0.05 | 不回血 |
| Mine | 不参与 | 不参与 |

血量钳制在 [0,100]。降到 0 时在当帧暂停音乐并进入[失败结算](<result-v2-design.md#2-bleed-耗尽已实现>)。分类为 STAGE FAILURE，是否播放字标取决于展示设置。正常完成则等待谱末、音频和已挂载演出结束。
血条与反馈见[游戏 HUD](<gameplay-hud-v8.md>)。Mine 走 `_engine.ApplyMine`，不经 `ApplyUnit`，不参与 BLEED 扣血。
Hold 中途断触/头 Miss 的批量结算在 shared 规则内部落判定，客户端在两处批量结果上同样各计一次。

`GameSettings.MirrorEnabled`（`mirrorEnabled`，默认 false，选曲页的 `Mirror` 开关）开启后游玩
画面左右镜像。它只改**屏幕映射**，判定窗口、Position、Note 数据一律不变：侧轨 Left↔Right 互换
（含输入触点归属、判定线侧轨、note 视觉与粒子朝向），中轨水平坐标关于**面板中轴 2.5** 反射、
宽度不变。中轨 note 中心的实际范围是 `[0,5]`（全部发行谱面实测），故中轴 `x=963` 而不取
`[0,4]` 左缘带的中点 2.0（`x=826.4`，会让中轨镜像整体左移 136.6px）。映射本体是 shared 的
`GameplayStageGeometry.MirroredDisplay` / `MirroredTrack`，自反，
因此屏幕 → 谱面的输入触点反查复用同一函数（`GameplayMirror` 只负责读设置）。
判定侧的逆映射有且只有一个入口：`GameplayMain.ChartTouchOf` / `ChartPointOf`——先
`DisplayPositionOf`（屏幕 → 显示空间，不镜像）再 `GameplayMirror.Display`（显示 → 谱面）镜像
一次；在别处再镜像一次会因自反抵消，触点会退回显示坐标而判不上镜像后的 note。

所有窗口都从当前难度的 JudgeSettings 实例读取，客户端不再硬编码扫描窗或接触窗。
判定预设统一由客户端在加载时按「难度 + 游玩模式」解析（`V2Integration.PresetFor`），
v2 包/转换产物里的 `entry.JudgePreset` 只反映语义难度、不含运行时模式；legacy→v2 转换时
Hardcore 按 Hard、Tutorial 按 Casual 归档。切换模式后，缓存读取与游玩入口都会核对当前 Preset，不匹配就重新加载。判定预设与成绩分区是两回事：本机 BEST 在内容身份之外按运行模式分区，不靠改变 Digest 区分模式（见 [本机数据](<#本机数据与成绩>)）。

Hold 的断触宽限为：

```text
0.125 * 240 / clamp(currentBpm, 120, 200)
```

因此 BPM≤120 时为 250ms，BPM=150 时为 200ms，BPM≥200 时为 150ms。首次失去全部覆盖时计算一次并冻结 deadline；此后 BPM 改变不移动 deadline，接回清除此状态。
该数值只用于确认 Hold 断触，不生成 Hold 判定点。Mixer 判定网格见 [Mixer](<#63-mixer>)。

## 5. 输入与候选选择

### 5.1 屏幕区域

在 1920×1080 设计坐标中：

```text
y > 811  -> 包含 Center
x < 400  -> 包含 Left
x > 1520 -> 包含 Right
均不命中 -> 回退 Center
```

同一触点可以投影到多个轨道，不是互斥分区。屏幕坐标转换为显示空间 Position（镜像时再经唯一逆映射）：

```text
Center: (x - 280) / 273.2
Side:   (880 - y) / 115
```

### 5.2 触点状态

客户端从全局 `_Input` 接收 `ScreenTouch`/`ScreenDrag`，避免触摸被 HUD `Control` 截断；
键盘和鼠标仍由 `_UnhandledInput` 接收，防止点击 HUD 被当作游玩输入。项目关闭
`pointing/emulate_mouse_from_touch`，同一根手指不会同时生成触摸和模拟鼠标两份输入。
触摸取消（若平台有投递）与窗口失焦会清空触点状态和待处理输入；Move 只更新本局已 Press 的 id，未知 id 直接忽略。暂停按钮所占触摸 id 不进入游玩输入，暂停时清空所有触点和待处理事件。

每根有效触点按 id 独立保存 Track、Position 和 phase：

- `Began=1`
- `Moved=2`
- `Stationary=3`

一帧内先形成包含全部有效触点 id 的完整快照。首个成功结算的普通输入（Perfect/Great/Good/输入 Miss，早晚侧均包括）将每帧批次锁定为该 note 的精确 double 秒值；同时间的多押继续放行，异时候选在本批次保持 Pending，等待后续帧或超时。Mine 是独立观测者，不检查也不武装批次锁。EX-Tap 与 Tap 一样参与锁。判定触点不被消费，可复用于多个空间重叠的普通 Note。

### 5.3 空间重叠

普通 note、持续音符的开始头判及 Hold 接触使用 `[P,P+W]`，并在两侧各扩展一半
`CommunityTouchWidth=0.40`（每侧扩边 `0.20`）。每颗 Note 独立扫描本帧触点；同轨同刻且空间重叠的普通 Note 可以共享同一触点，触点不会被消费。Mine 使用精确范围，
不应用触摸宽度扩边。
Mixer 放置和持续接收单独使用 [Mixer](<#63-mixer>) 的接收头范围，不复用普通触摸扩边。

### 5.4 Drag 与 Mine phase

- Drag：Perfect 窗早侧外半段只接受 Began；早侧内半段和晚侧接受 Began/Moved/Stationary。
- Mine：只在到点前 Perfect 窗内危险；外 3/4 只接受 Began，最后 1/4 接受三种 phase。
- Mine 到点仍未触发时安全结算为 Perfect。

## 6. Hold 与 Mixer

### 6.1 路径

legacy-direct 的 `SustainPath.BoundsAt(time)` 对相邻节点左右缘做线性插值；v2 使用自身路径 evaluator 和精确元数据，保留 curve 与 `judge:false` 塑形节点。
Hold 判定来自实际判定节点，Mixer 从头部相位按 `1/8 chart bar` 派生。空 BPM legacy 时间线使用路径 BarTime/烘焙秒做局部插值回退。

### 6.2 Hold

- 头判命中后进入 Holding。
- 短 Hold 的尾和中间节点均等待头判完成，不在头仍处于 Late 候选窗口时提前 Miss。
  若合法接头时尾已经过去，头按实际偏差评级，尾直接 Perfect；头 Miss/超时仍一次性批量 Miss，
  不扩大既有判定窗，也不能复活已经失败的 Hold。
- Hold 的判定与 Body 裁剪相互独立：头时刻过后但仍在有效 Late 窗口内时，玩家仍可按
  实际时间差正常判定并接起；Body 过判定线的部分始终裁掉，未判定头部按 [判定反馈](<#91-note-材质与判定反馈>) 下穿。
- 成功判定无论 Early、Exact 或 Late，Hold 头、瞬时爆发和持续接触效果都锚定判定线。
  已接起的头部沿线位置和宽度每帧随当前路径插值更新，不再使用起点的固定几何。
  Early 接起时，第一段 Body 的近端提前连接到判定线，直到谱面头实际到线后再恢复常规
  连续裁剪。
- Hold 判定由 shared `HoldContactFrame` 按输入时间戳重放完整触点快照，在各事件及尾/帧边界查询路径范围；
  同刻事件合成一个快照，只检查成功接头之后、尾时刻之前（含尾）的事件，支持同帧 Press/Release 与换指。
  渲染仍使用帧末触点；路径因自身运动产生的无输入断触在帧边界采样。
- 首次失去全部覆盖时按当时 BPM 冻结宽限 deadline，之后不逐帧重算；恢复覆盖清除本次失联状态。
- legacy 头部和每个实际路径节点为主判定；v2 只对头和 `judge:true` 节点判定，其他节点仍塑形，尾必须判定。
- 头部 Miss 时，全部未结算节点在同一帧批量 Miss；之后不能重新接回，也不会在未来
  到线时重复结算。整条 Hold 的头、Body、描边和尾在退场期间继续下落，Body 继续按判定线裁剪，从各自当前透明度
  开始在 180ms 内同步渐淡后回收；暂停时渐淡也冻结，尚未入场的后续节点不再生成。
- 抬手只在完整快照已无其它覆盖时记录实际 release 时刻；若另一根同轨触点仍覆盖当前条体，
  则不建立断触。冻结 deadline 前重新覆盖可清除断触，deadline 已在尾之前耗尽则不可接回，
  即使耗尽和再次接触发生在同一个渲染帧内也如此。
- 确认提前断开时，尚未结算的中间节点判 Miss，Hold 尾按
  `Judge(tailTime, releaseTime)` 的普通窗口评级，而不是按宽限耗尽时刻评级。
  确认断开后同样将整条渐淡后回收；宽限内的暂时断触仍保留恢复机会。
- 持有到尾为 Perfect；尾时刻之后才到达的 release 事件钳到尾时刻，因此不会把已经完整
  持有的 Hold 误判为 Late/Miss。

### 6.3 Mixer

- Mixer Body 始终按路径正常渲染；中间节点和尾节点不渲染实体。
- 静态头只作入场提示；到线或提前成功头判后回收。动态头一旦放置，保留到路径结束，松手和漏接都不隐藏。
- 短按可以直接重新放置；控制指可以滑动。候选头位置只有能接住当前身体中心线才被接受，否则保留最后有效位置，不钳到身体边缘。
- 接收半宽为当前路径 width/2；数值比较容差为 `1e-10` 谱面单位。显示皮肤的 0.95 内缩与光晕不参与判定，不增加普通触摸扩边。
- 有效新按下接管；当前控制指的有效移动更新位置。头已经接住时，其余静止指不抢占；头未放置或接不住时，从可接住的静止/移动触点选距旧头最近者，等距按 id 升序。触点不消费，同次输入可以同时判普通 Note 与放置一个或多个 Mixer。
- 松手只解除控制，头在原位继续接收。身体真正离开头范围时开始 `1/8 chart bar` 宽限，沿实际谱面时间推进、跨 BPM 不冻结秒数或钳 BPM；重新接住清除本次宽限。
- 持续节点在接住或宽限内判 Perfect；达到宽限结束且仍未接住判 Miss，不追溯撤销旧节点。漏接不是永久失败，后续可以重接。
- 成功的提前 MixerStart 可以初始化头；未获准的开始前短按不能放置。漏掉 MixerStart 不阻止开始后的接入，未放置时不自动生成可得分的头。
- 输入、路径边界和节点按时间戳重放；同刻输入先于节点。线性/二次/三次/PCHIP 按多项式边界求根，`easeInSine`/`easeOutSine`/`easeInOutSine` 按单调进度二分，Hold 曲线跳变显式分段，避免漏接计时取决于渲染帧。
- Mixer 不使用普通 Note 的 Miss 下穿：头判 Miss 时静默回收静态头，不生成下穿或打击
  爆发；Body、动态头和随时重接逻辑不受影响。
- 判定点为 `head + k * 1/8 chart bar`，从 `k=0` 的 Mixer 头开始，只保留不晚于路径尾的
  点。非网格尾不补判；持续 1 bar 时共有 9 次判定。
- 每个八分点都是独立主判定，依据该时刻接收/宽限状态结算，也不再
  汇总命中率生成额外尾判（原版另有 100%/70%/50% 尾判，见[原版 Mixer 分析](<original-judgement-analysis.md#55-mixer放置宽限解释已据用户实测修正>)；社区是否
  对齐待拍板）。

## 7. 判定单元与统计口径

`JudgePlan` 将谱面展开为按时间排序的最小判定单元：

- Tap、Drag、EX-Tap、Mine 各一个主判定。
- Hold 包含头和实际判定节点（legacy 全部路径节点、v2 resolved `judge:true` 节点），尾必判。
- Mixer 从头开始每 `1/8 chart bar` 产生一个主判定，非网格尾不补判。
- BarLine 不生成判定单元。

Hold 节点和 Mixer 八分点都进入 Combo、P/Great/Good/Miss、Score、Health、Boost 和
CLEAR。`HeadlineUnitCount` 与 `TheoreticalMax` 均由展开后的判定单元重算，不采用旧格式
`Baked_TotalMainNote` 的口径。

`JudgeResolution` 保留 Pending、AutoMiss、InputMiss、Good、Great、Perfect；UI 将其映射为
Perfect/Great/Good/Miss 四档。Perfect 统一显示 `PERFECT`，不显示 E/L；Great 和 Good
保留 E/L，供玩家校准时序。

## 8. 计分、CLEAR、Health 与 Boost

### 8.1 原始得分

| 类别 | Perfect | Great | Good | Miss |
| --- | --- | --- | --- | --- |
| Tap/Drag/Mine、Hold 头与节点、Mixer 八分点 | 100 | 70 | 50 | 0 |
| Chain（保留类别） | 50 | 35 | 25 | 0 |

显示和存档分数统一为：

```text
round(RawScore / TheoreticalMax * 1,000,000)
```

结果钳制在 0..1,000,000，全 Perfect 必须严格等于 1,000,000。

### 8.2 CLEAR 与评级

- HUD 实时 ACC = 当前 RawScore / 已判定单元的理论满分，显示值钳制在 0..100%。
- 结算 CLEAR = 最终 RawScore / 全谱 TheoreticalMax。
- 评级（从高到低、未舍入 CLEAR）：Ω=100、Ψ≥99、X≥97、S≥95、A≥90、B≥80、C≥60，否则 D。
  Ψ 使用内部键 Y；显示舍入成 100.00% 不代表 Ω。旧成绩按持久化 Acc 重算等级，不改变原成绩数据。
- 存档字段 `acc` 为兼容旧格式保留，实际内容是结算 CLEAR。

### 8.3 Health 与 Boost

Health 使用资产基础值后按 `floor(value*600/HeadlineUnitCount)` 缩放，默认上限 10,000；
Boost 按 `floor(value*100/HeadlineUnitCount)` 缩放并钳制到 0..3000。

当前只计算和钳制这两个值，不显示 UI，也不触发 GameOver 或 EX Boost。
`OriginalJudgeMath` 中的原版 Combo 倍率、raw score 和 CLEAR 公式仅作策略参考，不接入
社区版显示与存档。

## 9. 1920×1080 布局

Godot viewport 固定 1920×1080，stretch mode 为 `canvas_items`，比例不符时保留黑边；游玩布局不做自适应重排。当前判定线、行程、偏移和旧 Mixer 装饰边界统一见 [像素标定](<pixel-calibration.md#三轨判定几何>)。输入到判定空间的投影仍以 [屏幕区域](#51-屏幕区域) 为准。

连接体作为刚性形状整体下落，过判定线部分被连续裁剪。远端允许出屏，不钳制；侧轨
Hold 不做远端缩窄，只按接近判定线的距离提高填充和描边 alpha。

游玩与制谱器预览共用程序化舞台背景。默认「离子余辉」在中央保留暗色与冷青，判定线外略偏紫，不裁切越界音符，不参与布局和触控。内部版可叠加[谱面演出](<storyboard-runtime.md>)。完整结算等屏风完全遮住后再隐藏舞台、音符和 HUD。减弱或关闭动效时由结果页直接接管，详见[结算时间线](<result-v2-design.md#结果前奏>)。

### 9.1 Note 材质与判定反馈

- 可见 Note 使用 `client/shaders/note_material.gdshader`：与 `design/note-light-v1` 的 WebGL
  实现逐像素对照通过的单色程序化材质（九宫格遮罩的体面明暗 + 发光核心 + 外光晕，`u_kind`
  区分 EX 端标、Mixer 徽章、Mine 叉标）；左右侧轨由 mesh 子节点旋转 90° 复用同一套参数与
  同一份遮罩（遮罩 PNG 字节内嵌在 `NoteMask.cs`，运行期解码，不走导入管线）。BarLine 继续
  使用旧的 `note_surface.gdshader` 切角渐变材质。
- 尺寸：Center 的 Tap/EX/Drag/Mine/Mixer 为 24px、Hold 26px、BarLine 6px，侧轨厚 17px。
  Mixer 本体由 40px 改为 24px，使 38px 徽章按 `u_size.y/24` 只外扩 7px。
- 成功判定按 Note 类型生成 12 帧式程序化爆发，并按 Note 宽度和轨道方向适配；统一亮度
  系数为 1.55，并叠加 GPU 火花/余烬层，参数见 [命中粒子规格](<ui-motion.md#95-已接入游戏的打击粒子规格编辑器复用目标>)。
- Hold 与侧轨 Mixer 接通时使用 12 帧循环接触效果。亮度仅在接通后的 0.28 秒内从零爬升
  到亮度系数 0.72，随后保持不变，只有内部纹理继续循环；松开后立即消失。中心轨 Mixer 不显示
  这层侧面接触效果。

「音符与特效」控制下列表现，不参与判定或计分。

| 设置 | 行为 |
| --- | --- |
| 命中效果 | 完整档含爆发、火花、余烬和接触效果。减弱档减少火花并去掉余烬。关闭档停用爆发和持续效果。与界面动效独立。 |
| 音符亮度 | 80–140%，步长 5%，默认 130%。同比缩放下落、接触和残影峰值。 |
| 爆发尺度 | 60–150%，步长 5%，默认 100%。按比例调整爆发半径与展开范围。 |
| 闪光 | 默认开启，关闭时隐藏 `GameplayHitBloom` 闪光层。 |
| 命中残影 | 关闭、0.20、0.30 或 0.45 秒，默认 0.30 秒。 |

「游玩界面」另设判定浮字与早晚提示，条件见 [HUD](<gameplay-hud-v8.md#判定反馈>)。视觉生命周期与逻辑判定窗口独立。

| 类型 | 到线及越线 | 判定反馈 |
| --- | --- | --- |
| Tap / EX-Tap / Drag | 未判定时立即连续越线；0–24px 满亮，随后 40px 淡出，累计 64px 回收；完整 Late 窗仍有效 | 命中时本体当帧消失，判定线上生成残影（默认 0.30s，设置可调；峰值亮度 = 2.57 × 音符亮度，约 0.115s 指数衰减叠加线性淡出）与爆发；early/late 的残影也固定在判定线，不跟随命中瞬间的本体位置；最终 Miss 不回线、不重启动画 |
| Hold | 未判定头部沿用普通下穿；Body 线外部分持续裁剪，Late 窗仍可接起 | Early/Exact/Late 命中后头部沿线跟随当前路径的位置和宽度；暂时断触时可恢复地下穿并淡出，宽限内接回则立即回线；正式 Miss / 确认断开后继续下落和裁剪，同时在 180ms 内渐淡回收，后续节点不再入场 |
| Mixer | Body 正常渲染，不使用普通下穿 | 已放置动态头保留到尾，松手/漏接不隐藏，宽度随路径更新；接收特效只在实际接住时播放，宽限保分不冒充接触；Miss 不生成爆发 |
| Mine | 不使用普通下穿 | 危险窗内触发时生成红色爆发并回收；安全到线直接回收，无爆发和残留 |
| BarLine | 到线立即回收，不下穿、不停留 | 无判定 |

## 10. 设置、音频与持久化

「游玩设置」中的判定偏移范围为 ±300 ms，手调步长为 ±10 或 ±100 ms。落速范围为 1–20，默认 10，倍率为 `level / 10`。音乐、打击音和界面音量范围均为 0–100，写入对应音频总线。完整打击音与界面音效资源仍待补齐。

[节拍校准](<../client/scripts/ui/calibration/CalibrationSampling.cs>)先热身两拍，再收集 8–32 个有效样本，每档 4 个，默认 16。采样中锁定目标数，偏差绝对值超过 150 ms 的样本不计入。[建议值](<../client/scripts/ui/calibration/CalibrationStats.cs>)与当前读数分别显示。

正常音频播放时，`SongClock` 使用以下时间。

```text
player.GetPlaybackPosition()
+ AudioServer.GetTimeSinceLastMix()
- AudioServer.GetOutputLatency()
+ userOffset
```

headless 模式改用系统计时器。暂停会记录当前位置并停止流，恢复时从记录位置重新播放。
判定偏差按 `inputTime − noteTime` 计算，正值表示晚按。游玩时的 inputTime 含
`+userOffset`。校准采样用同一时钟公式但不叠加 `userOffset`，得到的是原始偏差。
建议偏移 = **−原始偏差中位数** → 5ms 步进（半档远离零）→ ±300 钳制。当前设置只用于对照显示，
不参与有效样本的建议计算；相同样本重复校准不会累加修正。

### 本机数据与成绩

- [设置](<../client/scripts/game/settings/GameSettings.cs>)与配色写入 `user://settings.json`。[菜单偏好](<../client/scripts/ui/settings/MenuPreferences.cs>)单独使用 `user://menu.json`。界面主题、画质、试听、HUD、闪光等的操作入口见[本体设置](<game-ui.md#settings>)。
- [本机 BEST](<../client/scripts/game/session/ScoreStore.cs>)写入 `user://scores.json`，按 Standard / Hardcore 分区。严格格式和成功转换的成绩以 `(packId, chartId, rulesetId, gameplayDigest)` 为键，legacy-direct 沿用 `packId:diff`。BLEED 和 Mirror 不另拆分区。
- 开发期不新增旧存档兼容、迁移或隔离档导入。[设置解码](<../client/scripts/game/settings/GameSettingsCodec.cs>)仍有旧特效字段回退。[成绩分区](<../shared/Score/ModeScoreStore.cs>)仍会在改写旧格式前备份，旧记录保留为未分类历史，不推测模式或账号。
- AUTO、录制、验证和发生调试跳转的局不写 BEST，也不上报。非零起点和 F12 跳转只对 Editor / Internal 非录制游玩开放。重开是独立新局。BLEED 失败可按本机规则比较成绩，不能上传。[联网结算](<network-services-phase1.md#本机最佳成绩与结算上传>)只上报符合条件的单局，不同步 BEST。

## 11. 验证边界

多指输入、短 Hold、对象池和侧轨距离比例有[历史用户反馈](<verification.md#用户反馈与验收边界>)。仍需在真机确认三指以上的触点 ID、事件完整性、系统取消、失焦与恢复。当前触点批次和同刻命中规则见 [输入与候选选择](<#5-输入与候选选择>)。

[原版研究](<original-judgement-analysis.md>)仍保留设备触宽、BPM 切段调度、角色 MaxHealth、类型分派、Buff / EX Boost 和空 BPM 时间线的未知项。社区版断触宽限已按首次失联冻结。空 BPM 的旧谱可按 `Baked_Second` 读取。

复验见[非图形命令](<verification.md#非图形复验命令>)和[真机清单](<verification.md#android-真机集中回归待安排>)。核心用例覆盖加载与精确时间、镜像、Auto、输入窗口与批次锁、Hold / Mixer、归一化计分与成绩身份。
