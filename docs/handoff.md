# Dynamite Universe 当前交接

[文档索引](<README.md>) · [模块地图](<module-map.md>) · [工具命令](<../tools/README.md>) · [验证与测试包](<verification.md>)

## 当前工作入口

本体 UI 已迁入 [client](<../client/project.godot>)，后续直接在正式工程修改。先读[触屏约束](<../AGENTS.md#game-touch-contract>)、[界面说明](<game-ui.md>)和[迁入验证](<verification.md#client-ui-integration>)。本机可双击 `RunGame.cmd`，使用本体玩家目录。快捷入口、旧隔离工程、评审驱动和设计草稿不进 Git。

- 保留四主题独立机构、横轴伸缩和受限摆动。选曲保留固定折梁、小型试听键与 START 附近的 AUTO 提示。演奏和菜单分别管理采样。
- 后续再讨论舞台主题化、账号和商店的视觉调整。首页音乐留空，界面音效暂缓。开发期不新增旧存档兼容或迁移，不读写隔离版玩家目录。
- 设计和验收以横屏手机触屏为先，桌面只辅助验证。演奏固定 1920×1080、`canvas_items` 等比缩放。改布局常量前先查[标定](<pixel-calibration.md>)和[视频测量](<video-geometry-analysis.md>)。

## 按模块接手

<a id="21-游戏"></a>

- **游戏**　[玩法规格](<gameplay-spec.md>)、[运行时架构](<runtime-architecture.md>)和[结算](<result-v2-design.md>)分别说明判定、帧顺序与成绩。`shared` 拥有谱面、精确时间、判定和计分，`presentation` 提供共用展示，应用会话留在各自工程。
- **谱面**　显式 [v2](<chart-format-v2.md>) 严格加载失败即拒绝，普通 legacy 优先转换。legacy `Position` 取左缘，v2 取中心。保持精确 `BarTime`。区分 [v2.1](<chart-format-v2.1.md>) 与 [v3](<chart-format-v3.md>)，后者只用于 Editor / Internal 本地工作流，不进 Public、商店或视频导出。`res://` 经 Godot VFS 读取。
- **DynaMaker UV**　从 [Avalonia Shell](<../editor/README.md>) 启动。[工作台说明](<dyna-maker-uv.md>)区分编辑投影与全特效预览。遵守[编辑器交互准则](<../AGENTS.md#editor-interaction-contract>)，保留用户窗口与草稿。对象磁吸仍停用。操作 Penpot 前读[页面索引与施工约定](<editor-ui-design.md>)。
- **Storyboard**　[演出](<storyboard-runtime.md>)限 Editor / Internal，独立 [IDE](<../storyboard-ide/README.md>) 仅运行可信生成器。接手先读[路线](<storyboard-ide-roadmap.md>)和[决策](<storyboard-ide-decisions.md>)。Agent 仍在设计阶段，IDE 需单独跑 npm 回归。

<a id="24-网络服务"></a>

- **联网**　[服务端](<../server/README.md>)提供账号、谱包和单局成绩接口。游戏可离线使用，上传不改变本机 BEST。[首阶段范围](<network-services-phase1.md>)、[API](<../server/API.md>)与生产部署验收分开判断。

<a id="4-仍需处理"></a>
<a id="待决策暂缓与静态疑点"></a>

## 待验与暂缓

| 范围 | 当前边界 |
| --- | --- |
| 游戏 | [Android / iOS 触屏、设备和联网专项](<verification.md#android-真机集中回归待安排>)待验。低端性能与逐帧分配优化暂缓。Mixer 是否增加尾判仍待决定。段位和多人未开放。 |
| 制谱器 | 多屏、DPI、长谱和干净机器仍需覆盖。Windows 基线与当前源码不同，详见[包身份](<verification.md#当前-windows-编辑器测试包基线>)。未开放通用插件 API，内置音频分析暂缓。 |
| 服务与分发 | 生产权限、数据库备份恢复、账号与商店跨设备流程未验。[H2/H4](<network-services-phase1.md#暂缓的发布审查>)暂缓。托管 CI、站点和本机验证各有[独立结果](<verification.md#最近验证记录>)。 |

## 构建、运行与发布

以 `community/` 内的 Git 状态为准，外层仓库独立。先看 `git status --short --branch` 与 `git log -1 --oneline`，保留已有改动。工程和 SDK 见[根说明](<../README.md#参与开发>)。

```powershell
python -B tools/verify.py
```

已还原依赖时可加 `--no-restore`。分项及未覆盖范围见[非图形验证](<verification.md#非图形复验命令>)。

<a id="62-启动截图和录屏"></a>

普通改动不代替用户启动游戏目测。确需运行或采集时，先结束残留 Godot，按[运行约定](<verification.md#运行截图和录屏>)操作。执行、产物身份、未测范围及用户确认统一写入验证页。

先查[发布流程](<releasing.md>)、[资产来源](<../release/asset-provenance.json>)与[第三方通知](<../THIRD_PARTY_NOTICES.md>)。Public 从干净工作树导出并验包，禁止打入原版素材、谱面或 `client/testdata/`。Internal 也须验包且禁止公开分发。社区曲绘由谱师提供，不用 AI 生成。原创代码与资产无项目级许可。凭据和带令牌的网址不入库。
