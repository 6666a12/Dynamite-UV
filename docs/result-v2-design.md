# 游玩结束与结算

[GameplayMain.ShowResults](<../client/scripts/game/gameplay/GameplayMain.Presentation.cs>)在判定结束后冻结一次成绩。[ResultFlow](<../client/scripts/ui/results/ResultFlow.cs>)根据局内结果、结算展示偏好和界面动效决定是否播放前奏与屏风。判定、分数和评级见[玩法规格](<gameplay-spec.md#82-clear-与评级>)。

## 正常完成

正常局等到音频自然结束、已挂载的 Storyboard 到达编排终点，并且判定时钟至少达到 `JudgePlan.Plan.EndTime + 2` 秒。完成最后一帧判定扫尾后结算。演出先结束时恢复原背景和 HUD，音频先结束时允许静音尾奏。未挂载演出时跳过对应条件，不等待图片或视频后台任务。

[GameplayEndCondition](<../client/scripts/game/gameplay/GameplayEndCondition.cs>) 在音频 EOF 后从录音时长与最后已知位置的较晚者接上静音时钟，从下一帧起每帧最多补 0.5 秒。演出用媒体秒，判定和 HUD 用叠加校准的判定秒。暂停冻结两者，恢复静音段不会重启音频。固定帧和无音频设备的 headless 时钟只等谱末与已挂载演出，真实设备缺少可靠录音长度时从最后位置继续。

<a id="2-bleed-耗尽已实现"></a>

## BLEED 耗尽

当帧先完成判定和 Mixer 收尾，再暂停音频并调用 `ShowResults(stageFailure: true)`。不等谱末、音频或演出结束。结果归为 STAGE FAILURE，在同一结算页显示「挑战失败」和歌曲进度。CLEAR 仍按全谱计算，回血与扣血见[游玩模式](<gameplay-spec.md#43-游玩模式>)。

## 成绩快照与分类

先读取当前谱面和模式的上次最佳，再按[本局资格](<../client/scripts/game/gameplay/GameplayScoreEligibility.cs>)尝试更新 BEST。AUTO、验证、录制和发生调试跳转的局不写 BEST。BLEED 失败仍按本地规则比较成绩，但不显示新纪录盖印且不上传。展示或跳过动画不会重复计分。

[ResultOutcome.Classify](<../client/scripts/ui/results/ResultOutcome.cs>) 按下表从上到下取第一项。页内 ALL PERFECT 对应 AP，FULL COMBO 与 ONE GOOD 对应 FC。AUTO 另标「自动演示 · 不计成绩」。

| 类别 | 条件 | 字标文件 |
| --- | --- | --- |
| STAGE FAILURE | BLEED 耗尽标记为真 | `stage-failure.png` |
| 无字标 | 成绩为空或总判定数无效 | — |
| ALL PERFECT | Perfect 等于总判定数，Great、Good、Miss 均为 0 | `all-perfect.png` |
| DOUBLE ONE | Good = 1 且 Miss = 1 | `double-one.png` |
| ONE GOOD | Good = 1 且 Miss = 0 | `one-good.png` |
| ONE MISS | Miss = 1，已排除 DOUBLE ONE | `one-miss.png` |
| FULL COMBO | Miss = 0 且 Max Combo 不低于总判定数 | `full-combo.png` |
| TRACK COMPLETE | 其他有效正常完成 | `track-complete.png` |

<a id="结果前奏"></a>

## 前奏、屏风与跳过

「设置 → 界面与动效 → 结算展示」决定播放范围。

- **完整**　按全局动效档位播放。
- **仅特殊成绩**　新纪录，或上表中除无字标、TRACK COMPLETE 外的结果按全局档位播放。其他局走精简流程。
- **精简**　跳过字标前奏。全局完整档降为减弱档，其余档位保持不变。

| 实际动效 | [前奏](<../client/scripts/ui/results/ResultPreludeTimeline.cs>) | [成绩揭晓](<../client/scripts/ui/results/ResultRevealTimeline.cs>) |
| --- | --- | --- |
| 完整 | 有字标 1.55 秒，无字标 0.68 秒 | 从揭晓起算，0.60 秒合拢，保持至 0.92 秒，1.40 秒揭开并开始评级，2.65 秒完成。 |
| 减弱 | 静态淡入 0.26 秒 | 淡入 0.26 秒，使用静态评级。 |
| 关闭 | 跳过 | 直接显示稳定页面。 |

[前奏](<../client/scripts/ui/results/ResultOutcomePrelude.cs>)和[结算页](<../client/scripts/ui/results/ResultScreen.cs>)分别处理轻点跳过。完整档等待评级图集时停在屏风闭合阶段，提前跳过也要等资源就绪。图集加载失败回退到静态图。页面交接、跳过与揭晓完成后有 [120 ms 输入保护](<../client/scripts/ui/results/ResultInputGuard.cs>)，避免触点落到新按钮。

## 页面与操作

左侧显示评级，失败时补充到达时间与歌曲总长。右侧显示曲绘、曲名、曲师、难度、游玩模式、分数、CLEAR、最大连击和四项判定。左侧「分析」抽屉按已判定总数计算各类占比，列出上次最佳、分数变化和谱师。尚无判定时比例显示为破折号。

- **返回选曲 / 再来一次**　更换曲目回到曲库。同曲重开走[精简进歌](<ui-motion.md#22-track-relay>)。
- **保存成绩图**　[ScoreCard](<../client/scripts/ui/results/ScoreCard.cs>) 使用独立的 1920×1080 视口渲染 PNG。[保存位置](<../client/scripts/ui/results/ScoreImageStorage.cs>)在桌面为「图片 / Dynamite Universe」，Android 通过系统选择器取得写入位置，iOS 请求添加到相册。取消或失败在本页反馈。
- **上传状态**　[开局身份与成绩资格](<../client/scripts/game/gameplay/GameplayOnlineRun.cs>)允许时自动尝试一次。[状态控件](<../client/scripts/ui/results/ResultUploadControl.cs>)可查看原因，在允许的时间重试同一结果，或在本页重新登录原服务器和账号。上传、存图均不改变 BEST。接口限制见[网络服务](<network-services-phase1.md>)。

## 资产与验收

[评级加载](<../client/scripts/ui/results/ResultGradeArt.cs>)只取本局评级。完整档图集为 6×5 格，每格 512²，共 30 帧，按 24 fps 揭晓。静态图和八级评级的重建见 [Blender 管线](<blender-pipeline.md>)。七张字标位于 [outcomes](<../client/assets/results/outcomes/>)，由[字标生成器](<../tools/grade-assets/build_runtime_outcomes.py>)维护。按[资产来源](<../release/asset-provenance.json>)和[发布流程](<releasing.md>)验包。

[历史版式与验收](<archive/art/2026-10-11-result-and-palette.md>)只覆盖当时版本。当前证据与真机缺口见[验证记录](<verification.md#client-ui-integration>)。字标专用音效和音乐淡出尚未接入。
