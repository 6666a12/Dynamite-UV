# 旧结算版式与音符配色验收记录

> 2027-01-02 整理。旧版结果页坐标、字标设计和测试清单可用于比对。现行说明见[结算](<../../result-v2-design.md>)与[音符配色](<../../note-colors-v2.md>)。文中的“当前”“已接入”和验收结论限于原稿所述阶段。本机路径从仓库根目录起算。

## 结算动画

### 字标前奏（Full）

| 相对前奏开始 | 画面 |
| --- | --- |
| 0–0.30s | 全屏压暗至 0.80 不透明度，底层游玩与 HUD 仍可辨 |
| 0.04–0.28s | 中央斜纹区淡入并扫过 |
| 0.20–0.60s | 字标 1.58 倍拍入至 1.0（`easeOutBack`, `c1=1.35`）；0.20–0.29s 淡入，能量 0.18→2.25 |
| 0.52s | 字标辉光与斜纹区同步提亮至冲击峰值 |
| 0.60s 起 | 能量按 `exp(-(t−0.60)×7)` 向 1.0 衰减，字标短暂停留 |
| 1.55s | 交付屏风；前奏等到屏风完全遮住舞台后才隐藏 |

字标源图 1600×400，以 80% 显示为 1280×320，左上角 (320,380)，以自身中心 (960,540) 缩放。斜纹区按原预览坐标统一偏移 (192,108) 并缩放 0.80，原坐标斜纹步距为 72px。`wordmark_diffuse.gdshader` 通过 `u_energy`、`u_glow`、`u_halo_color` 保持原预览近／远两级弥散光及各类光晕色；Reduced 的能量和辉光保持静态。

### 屏风、评级与信息揭晓（Full）

| 相对屏风开始 | 画面 |
| --- | --- |
| 0–600ms | 双扇合拢；完全遮住后才隐藏游玩舞台、音符、HUD 及前奏 |
| 600–920ms | 全闭合停顿 320ms，置入不透明结算背景；本次评级图集未就绪时在此等待 |
| 920–1400ms | 两扇沿原路打开，只露出结算空背景 |
| 1400–1780ms | v5 评级先入场（24fps、30 帧，约 1692ms 到第 8 帧）；其它信息仍隐藏 |
| 1780–2040ms | 曲目信息、模式标记和 CLEAR 向上 18px 淡入 |
| 1940–2180ms | 分数与纪录信息淡入；SCORE 从 0 计到终值（550ms `CubicOut`），NEW RECORD 章 1.25→1.0 回弹（180ms `easeOutBack`） |
| 2080–2420ms | 成就／Max Combo 后揭示判定分布；整条从左缘擦入 350ms，四档计数各 250ms、错峰 60ms |
| 2360–2600ms | 底部操作区最后淡入；揭晓完成前不可操作 |
| 2650ms | 揭晓完成；只剩评级末尾帧约 7fps 往返，保留低强度表面电流 |

表中信息段时间是分组淡入区间，组内计数／擦入均由 `ResultScreen.ApplyDataMotion` 按 `ResultRevealTimeline.Elapsed` 独立求值。跳过落终值；Reduced/Off 直接显示最终数字。评级图集不可用时回退静态评级，不透出半成品。

### 跳过与节点职责

前奏或揭晓进行中，左键按下、触摸按下、Enter／Space／Escape 可跳过当前阶段；该事件被 `SetInputAsHandled()` 消费，`ResultInputGuard` 的 120ms 间隔阻止按压穿透到结算按钮。跳过前奏只交付屏风，不一并跳过揭晓；屏风在资产未就绪时收到跳过请求，仍等图集或静态回退就绪再落终值。返回、下一首、再来一次沿用原导航，下一首无可用目标时禁用。

[ResultFlow](<../../../client/scripts/ui/results/ResultFlow.cs>) 调度前奏节点、屏风与结算页；纯逻辑 `ResultRunSequence` 拦住重复计时／跳过回调，配合外层 `_finished`，每局只交付一次结果。前奏用独立 `_Process` 和 `ResultPreludeTimeline`（结算后游玩帧逻辑不再前进）。前奏层 Z=90，在结算页（100）以下、HUD（20）以上，且作为后加入的兄弟节点先接收 `_Input`。

## 5. 结算页与屏风布局

固定 1920×1080。左侧约 40% 显示评级与 CLEAR，右侧为成绩及统计，不用大弹窗包住整页。深蓝黑底、青粉点色、左上／右下切角，沿用 Space Grotesk。下表保留旧版设计坐标。现行布局见 [ResultScreen](<../../../client/scripts/ui/results/ResultScreen.cs>)。

| 元素 | 几何与层级 |
| --- | --- |
| 封面 | (72,64)，128×128；取当前包封面，缺图用 clean-room NO COVER 占位。封面不铺满背景 |
| 曲目信息 | 曲名左锚 x=234、中心 y=98、46px；曲师 y=145；难度标签 (236,176)、高 36px，宽随文字在 142–450px 内变化；谱师随标签右移，y=194 |
| 模式与分隔 | HARDCORE／BLEED／MIRROR 仅显示启用项，右对齐 x=1848、y=163、高 38；分隔 x=72..1848、y=236，左端 128px 青线 |
| 评级与 CLEAR | 八级评级共用 (104,204,624×624)，留白及发光由资产提供。CLEAR 中心 x=416，标签 y=834、17px，数值 y=882、52px |
| 分数与纪录 | 主分数左锚 (890,380)，132px，百万分改 120px；SCORE (900,285)，BEST (902,446)，NEW RECORD (1328,265,214×40)，增量右锚 (1848,285) |
| 成就与 Max Combo | 共用 AP／FC 位 (900,506,530×104)，64×64 徽记，AP 粉色冠形、FC 青色双勾。Max Combo 标签 (1484,523)，数值 (1480,575)、50px；总量随实际数值宽度再留 12px |
| 判定分布 | (900,702,860×10)，按实际数分配，不画零值假段；四列从 x=900 起、步距 246，标签 y=755、17px，计数 y=809、42px |
| 底部操作 | y=964、高 80；返回 x=72／宽 380，下一首 x=1104／宽 324，再来一次 x=1452／宽 396，主按钮实心青。上传状态按需使用 (960,972,76×64)，重登留在本场景和本局快照内，见 [UI 施工约定](<../../editor-ui-design.md#17-结算上传功能补充2026-11-14>) |

[ResultShutter](<../../../client/scripts/ui/results/ResultShutter.cs>) 沿用 Signal Lock 的深色斜纹和错位分片：底色 `#070B16`，斜纹步距 170、横向倾斜 380，分片宽 116、色 `#101A2F`。中缝 x=922／960／998，接缝斜切 34px；两扇各平移 `1020 × (1−coverage)`，闭合时完整遮挡。青边为 5px 实线加 1px 浅色内芯与薄辉光，不使用透明擦除蒙版，也不在闭合时加说明文字。

早／晚偏移直方图不在现行主屏；专用失败页不由这些布局示例定义。

- **设计源**：`design/result-outcomes/surge/` 保存七种 SVG／PNG、1920×1080 预览、独立 Godot 工程、`contact.png` 对照及原创 `build_surge.py`；脚本中的 `rsvg-convert` 路径是本机配置。`ap-fc/`、`judgements/`、`failure/`、`family/`、`expressive/` 及旧效果参考仅用于追溯。`design/` 被 Git 忽略，不保证随克隆取得。

### Penpot 画板与历史示例

当前在「Dynamaker UV UI design」的 **Game UI — Results** 页，按[当前页面索引](<../../editor-ui-design.md#11-当前页面与功能拆分>)找 `Game — Result v2 · 01–06`，不要用迁移前 `Game UI` 平铺页的 y=5120、对象 ID 或旧脚本闸门操作当前稿。原稿的文案、按钮、数据和边框为可编辑图层，评级为透明 PNG。原构建 JS、helpers、fixup 在 `design/result-v2/source/`，旧 `penpot_boards.json` 和 `.tmp/penpot_result_v2.py` 仅供追溯。若获授权重建，先按现行文件／页／对象闸门验证目标，上传素材再改板，检查尺寸、文字边界、零计数和非目标对象未变；不得按旧脚本直接删除当前板。

六板后缀依次为 `01 Shutter Close 300ms`、`02 Shutter Hold 800ms`、`03 Shutter Open 1250ms`、`04 Grade First 1750ms`、`05 Settled`、`06 All Perfect`。`design/result-v2/` 的 `closing.png`、`closed.png`、`opening.png`、`grade.png`、`result.png`、`ap.png`、`storyboard.png` 和 `timing-preview.mp4` 是设计分镜与预览，不是 Godot 实机。预览播放真实评级 PNG 帧和透明 UI 图层，末尾停留仅为展示。

原主板示例是 920 Perfect、80 Great、零 Good／Miss，CLEAR 97.60%、976,000 分、1000 Combo、FC，旧纪录 962,500，增量 +13,500；现行评级为 **X**，不是旧板上的 S。AP 示例为 1000 Perfect、100.00%、1,000,000 分、Ω，旧纪录 976,800，增量 +23,200。画板为手动游玩示例，不定义评级门槛或 AUTO 行为。

## 7. 复验入口与历史证据

[验证记录](<../../verification.md>)维护实际执行和用户验收；[非图形复验命令](<../../verification.md#非图形复验命令>)是复跑方式，不是本次通过声明。核心入口 `GameplayEndConditionTests` 覆盖两种先后顺序、时钟冻结、单调锁存、长帧上限和回退；`ResultOutcomeTests` 覆盖分类与徽章同源；`ResultPreludeTimelineTests` 覆盖三档、跳过、防穿透、只交付一次；`ResultRevealTests` 覆盖双扇顺序、图集慢加载闭合等待、跳过与 Reduced/Off。

- **2026-10-03／07**：屏风结算接入，旧版结算流程于 10 月 7 日通过用户实机验收；替换过程见[历史快照](<../2026-10-07-cleanup/result-v2-design.before.md>)。10 月 26 日只校正评级来源和示例，不改几何／时序。
- **2026-10-28**：核心回归（当时新增 `[22]`–`[24]`）和原揭晓用例通过；客户端构建 0 warning／0 error，`tools/architecture/check.py --report` 及 `tools/verify.py --no-restore` 通过。Godot 4.7.1 Mono 当时完成七张字标的 `.ctex` 导入和窗口对照，无着色器编译错误。同一短谱 Full／Reduced／Off 的 AUTO 均为 `P=6 / M=0 / outcome=AllPerfect`，BLEED 耗尽为 `StageFailure`；关闭 AUTO 的普通完成对照为 `P=0 / M=6 / outcome=TrackComplete`。窗口实录 `tmp_shots/result-{ap,failure,reduced,off,track-complete}-client.mp4` 检查了 80% 比例、弥散光、屏风衔接和 Off 无前奏帧。该轮未测 Android／触控、Public 导出验包、坏音频包、音效、失败专用页或血条。
- **2026-11-07**：[用户确认](<../../verification.md#用户反馈与验收边界>)首页与结果字标视觉完成，不等同所有设备或音效验收。血条的后续接入及验收另见 [HUD v8](<../../gameplay-hud-v8.md>)。

当前仍缺失败／成功字标音效、音乐淡出及专用 BLEED 失败页。`SongClock.Pause()` 立即停流，不能把暂停当淡出；以后配套音效应与 Music 通道分离。若独立演出将来要求在音频结束后延续，是否新增结束条件另行决定。

## 2026-10-20 音符配色验证

以下为当时执行命令和结果；最近核对及历史警告边界统一见 [验证记录](<../../verification.md>)。从 community 根目录执行：

```powershell
dotnet build client/DynamiteUniverse.csproj --no-restore
dotnet run --project tools/core-tests/CoreTests.csproj --no-restore
dotnet run --project tools/chart-editor-tests/ChartEditorTests.csproj --no-restore
dotnet build editor/DynaMakerUv.Editor.csproj --no-restore
python -B -m unittest discover -s tools/release/tests -p "test_*.py"
```

客户端 0 error，既有 SongSelect.cs:1223 CS8604 警告保留；编辑器 0 error/0 warning；core-tests 和 chart-editor-tests 通过。
新增配色草稿覆盖隔离、非法输入、手势、20步历史、分叉、应用/放弃/原基准、预设管理；设置文件回归覆盖首次保存、覆盖、编码失败、发布失败及临时文件清理。
发布测试最终 37 项全部通过（含新增空配色资源拒绝和编辑器材质依赖/副本一致性）；`git diff --check` 无空白错误。构建及测试均为桌面非图形验证，不代表 Godot shader 实机效果或 Android 触控通过。

## 音符配色实机验收清单（历史）

用户已整体确认完成，以下保留原核对范围，不再作为当前未完成任务；复验其他设备时可复用，未勾选不代表撤回用户确认。

- [ ] 首次进入，六类样张/材质与 Hold 条身都可见；字号、中文回退、边距无裁切。
- [ ] SV/Hue 拖动实时变化；在控件外松开、两指交替、窗口切走回来不会继续拖或产生大量撤销步。
- [ ] HEX/RGB 合法输入生效，非法输入不污染颜色；一次拖动可一次撤销，重做正确。
- [ ] 按住对比在主态/观察态均生效，松开和失焦恢复当前草稿。
- [ ] 观察态六类型、三背景、最近/手选比较均正确；返回保留草稿。
- [ ] 新建、重命名、恢复、清空、十槽满额；未应用换预设/离开三种选择可理解且无丢失。
- [ ] 应用后返回设置再进入颜色仍在；重启验证持久化。
- [ ] 测试命中随类型、Burst 跟随和 Full/Reduced/Off 设置变化；无整屏闪白。
- [ ] Android 横屏触控与软键盘、系统返回键；桌面键盘焦点不穿透模态。
- [ ] APK 导出后复验新增场景及材质资源。本轮未生成新 APK。
