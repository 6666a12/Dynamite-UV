# 玩法场景布局标定

本文记录社区客户端采用的 1920×1080 设计坐标。演奏常量见 [GameplayMain](<../client/scripts/game/GameplayMain.cs>)，测量依据见[视频几何分析](<video-geometry-analysis.md>)。菜单、暂停和结算的触控与安全区另见[本体界面](<game-ui.md>)。

## 画布

- viewport：1920×1080。
- stretch mode：`canvas_items`。
- 非 16:9 窗口保持比例并留黑边。
- 演奏舞台与 HUD 使用固定设计坐标。

## 三轨判定几何

共享基准仍为 Center `y=861`、Side `y=840`。客户端游玩舞台与下方 HUD 整体下移 40px，
顶部统计与暂停按钮独立下移 8px；判定栏位于 `y=20..60`，顶部模式色细线为 `y=72`。
制谱器的[全特效舞台](<../editor/scripts/stage/EditorStagePreview.cs#L162-L180>)也使用共享基准 +40 px 和延伸判定线。四个线性编辑视图见[工作台说明](<dyna-maker-uv.md#3-预览与快捷键>)。校准页使用独立试打布局。

| 项目 | 客户端当前值 |
| --- | --- |
| Center 判定线 | `y=901` |
| Center 轨中心 | `x=960` |
| Center 左缘映射 | `x=280+273.2·P` |
| Center 视觉宽 | `W·273.2·0.95` |
| Left/Right 判定线 | `x=184/1736` |
| Side 命中 y | `880−115·(P+W/2)` |
| Side note 长度 | `W·102·0.95px` |
| Side BarLine 长度 | `W·190·0.95px` |
| Center 可见行程 | 790px |
| Side 可见行程 | 691px |
| Side 距离尺度 | `691/790 ≈ 0.8747`（当前保留的行程比；2026-10-17 用户实机反馈基本通过） |

下列 P/Position 指 legacy 条左缘，v2 文档使用 center+width，不可混用。Center 渲染中心为：

```text
x = 280 + 273.2 * (P + W/2)
```

Side 渲染中心为：

```text
Left:  x = 184 + remainingDistance * SideDistScale
Right: x = 1736 - remainingDistance * SideDistScale
SideDistScale = 691/790 ≈ 0.8747
y = 880 - 115 * (P + W/2)
```

## 输入区域

| 屏幕范围 | Track |
| --- | --- |
| `y>811` | 加入 Center |
| `x<400`（不限 y） | 加入 Left |
| `x>1520`（不限 y） | 加入 Right |
| 三条件均不满足 | 回落 Center |

这些条件独立叠加，不是互斥分区：下方角落可同时属于 Center 与侧轨。权威实现为 [InputJudgeRules.ProjectedTrackMask](<../shared/Judge/InputJudgeRules.cs>)，客户端在调用时传入下移后的 Center 阈值，并同步偏移 Side 的纵向反查。

转换后的触点 Position 与 note 的 `[P,P+W]` 做重叠判定。普通 note 使用
`CommunityTouchWidth=0.40` 扩边（每侧 `0.20`），Mine 不扩边。

## 固定舞台元素

- 原 Mixer 粉色条是静态装饰，不是判定线。游戏和制谱舞台均使用 [延伸判定线](<../presentation/game/GameplayStageRenderer.cs#L52-L65>)，不绘制该装饰；游戏真实血条见 [HUD v8](<gameplay-hud-v8.md>)。
- 本体的[判定反馈](<../client/scripts/game/gameplay/GameplayHudFeedback.cs#L106-L116>)以 x=960 居中，判定文字中心 y=674，早晚读数 y=724。共享 HUD 的旧标签顶边 y=736 在本体隐藏，仅保留文字与显示时序。
- [下方 HUD](<../presentation/game/hud/GameplayHud.cs>) 计入 +40 px 后，Combo 数字框顶边 y=912，`COMBO` 小字 y=984，右下分数 y=919。左下曲名卡顶边 y=924，曲名和状态行顶边分别为 936 和 984。
- 侧判定线从 `y=72` 延伸到 Center 判定线（游戏端接顶部模式色线）；底线跨 `x=0..1920`。仅改变线条绘制范围，不改判定或输入映射。

## 默认音符视觉

| Type | 颜色/形态 |
| --- | --- |
| Tap | 蓝色横条/侧轨竖条 |
| Drag | 绿色条 |
| Hold | 琥珀半透明面板，亮色描边 |
| EX-Tap | 浅蓝色条 |
| Mixer | 粉色连接体 |
| Mine | 暗红色条 |
| BarLine | 暗灰细线 |

Hold/Mixer 连接体作为刚性形状整体运动，过判定线部分连续裁剪。侧轨 Hold 只调整远近
alpha，不缩窄、不钳制远端。本文只规定几何；材质、残影/接触特效和设置倍率统一见 [玩法 §9.1](<gameplay-spec.md#91-note-材质与判定反馈>) 与 [动效规格](<ui-motion.md>)，不沿用早期固定辉光时长。

## HUD 与结果层

[完整 HUD 与极简 HUD](<gameplay-hud-v8.md>)共用暂停入口、标题和分数。完整档额外显示四项判定、实时 ACC 和最大连击。实时 ACC 与结算 CLEAR 的分母见[计分规格](<gameplay-spec.md#82-clear-与评级>)。结算布局和屏风交接见[结算页](<result-v2-design.md#结果前奏>)。
