# 历史文档归档

> 本目录保存阶段报告、制作记录、调研和原文快照。记录中的“当前”、待办与验收只适用于当时的版本。接手请读[交接](<../handoff.md>)、[文档索引](<../README.md>)和[验证记录](<../verification.md>)。

## 2027-01-02 文档整理

| 追溯主题 | 记录 |
| --- | --- |
| 本体 UI | [v4.1–4.6 设计决策](<art/2026-12-27-2027-01-01-game-ui-decisions.md>) · [原型与隔离评审](<reports/2026-12-27-2027-01-01-ui-review.md>) · [正式工程迁入与清理](<reports/2027-01-02-client-ui-integration.md>) |
| 早期游戏界面 | [Penpot 画板与迁移](<art/2026-11-game-penpot-boards.md>) · [动效与网页演示](<art/2026-10-11-game-motion.md>) · [旧结算版式与配色验收](<art/2026-10-11-result-and-palette.md>) |
| 包身份与验收 | [10 至 12 月本地候选和用户反馈](<reports/2026-10-12-builds-and-acceptance.md>) · [游戏、构建、网络与网站](<reports/2026-11-26-12-13-product-verification.md>) |
| 工作台与基础工程 | [候选包与交互参考](<reports/2027-01-02-editor-reference.md>) · [制谱器和格式验证](<reports/2026-11-26-12-13-editor-verification.md>) · [架构反例、作者数据与长谱测量](<reports/2026-11-28-29-architecture-verification.md>) |
| Storyboard | [接线审查](<reports/2026-12-03-15-storyboard-wiring-audit.md#review-20261215>) · [运行、生成与渲染](<reports/2026-11-27-12-15-storyboard-verification.md>) · [Ensemble 实绘](<reports/2026-11-27-12-15-storyboard-verification.md#storyboard-ensemble>) |
| Storyboard IDE | [宿主和提示词实验](<reports/2026-12-14-storyboard-probes.md>) · [开发版验证](<reports/2026-12-15-16-storyboard-ide.md>) · [宿主、预览与框架对照](<reports/2026-12-storyboard-platform-research.md>) · [提示词调研](<reports/2026-12-14-storyboard-prompt-research.md>) · [插件调研](<reports/2026-12-15-16-storyboard-plugin-research.md>) |

### 旧源码路径对照

既有归档保留原路径与行号。直接打开旧链接找不到文件时，按职责查现行代码。

| 历史引用 | 现行入口 |
| --- | --- |
| `tools/chart-editor-core/EditorDocument.cs` | [Documents/EditorDocument.cs](<../../tools/chart-editor-core/Documents/EditorDocument.cs>) |
| `SongSelect.Loading.cs`、`SongPreviewPlayer.cs` | [选曲与开局](<../../client/scripts/ui/song_select/SongSelect.cs>)、[试听](<../../client/scripts/ui/song_select/Audition.cs>) |
| `HomeUtilityRow.cs`、`HomeActions.cs` | [首页](<../../client/scripts/Main.cs>)、[商店续转](<../../client/scripts/ui/home/HomeStoreRoute.cs>) |

## 2026-11-28 文档整理

| 追溯主题 | 报告与边界 |
| --- | --- |
| 11 月中旬的测试和本地候选 | [11 月 9–25 日阶段验证](<reports/2026-11-09-25-verification.md>) · [11 月 21 日本地产物移动与清理](<reports/2026-11-21-build-artifacts.md>)。没有重新执行；当前测试包仍见 [验证记录](<../verification.md>)。 |
| OCR 的原始结论与授权 | [11 月 13 日全量核实](<reports/2026-11-13-ocr-review.md>) · [11 月 14 日网络十项核实](<reports/2026-11-14-network-ocr-review.md>)。范围不同，不把全部发现当修复清单。 |
| 网络首阶段的设计演变 | [设计、接入顺序与实施流水](<reports/2026-11-network-phase1-history.md>)。当前约束与协议入口见 [网络现行说明](<../network-services-phase1.md>)。 |
| 制谱器 | [11 月 19 日差分和媒体审查](<reports/2026-11-19-editor-difficulty-review.md>) · [停做的内置音频分析／Agent 提案](<proposals/2026-11-26-editor-audio-analysis.md>)。当前边界看 [DynaMaker UV](<../dyna-maker-uv.md#6-尚未完成>)。 |
| Storyboard 参考及实验 | [osu! 格式及作者工具调研](<reports/2026-11-27-storyboard-research.md>) · [Prism Relay 早期 Windows 对照](<reports/2026-11-27-storyboard-prism-relay.md>) · [Twin Bloom 1440p 与全曲离线审计](<reports/2026-11-storyboard-twin-bloom.md>) · [高刷、图集与视频试验](<reports/2026-11-storyboard-high-refresh.md>)。当前档位见 [流式驻留](<../storyboard-runtime.md#流式驻留>)，旧帧时不是实呈现、现行档位或手机验收。 |
| 游戏渲染与结算 | [三轨渲染 A/B](<reports/2026-11-gameplay-render-performance.md>) · [旧结果字标接入与验证](<reports/2026-10-28-result-outcomes.md>)。现行行为见 [结算规格](<../result-v2-design.md>)。 |

## 2026-11-09 归档批次

- [整理说明](reports/2026-11-09-documentation-cleanup.md)：范围、迁移清单与用户确认边界。
- [2026-11-02—08 制谱器/格式验证](reports/2026-11-02-08-editor-verification.md)、[2026-10 游戏/结构验证](reports/2026-10-verification.md)：从当前验证页提取的阶段流水，保留失败与重试。
- [2026-11-07 制谱器审查](reports/2026-11-07-editor-debug-review.md)、[UI 实施切片](reports/2026-11-07-editor-ui-implementation.md)、[2026-10-26 模块化复审](reports/2026-10-26-modularity-review.md)：一次性报告，不是待办。
- [BLEED/HUD 设计过程](art/2026-11-08-09-bleed-hud-design.md)：独立试稿已被本体 v8 替代。
- [旧 Editor UI](art/2026-10-editor-ui-design.md)、[旧 Editor 动效目标](art/2026-10-editor-motion-targets.md)：已删除 Godot 外壳的历史，不覆盖 Avalonia 主线。
- [应用图标候选](art/2026-11-08-app-icon-candidates.md)：2026-11-08 的旧候选（A/B/C 环与字母），未采纳；现行图标见 `design/app-icons-v2/` 并已接入两端。归档不等于批准发布。

## 工程报告与检查点

| 记录 | 用途与限制 |
| --- | --- |
| [2026-11-28 架构审计](<reports/2026-11-28-architecture-audit.md>) | `7b5a046` 加当时工作树的审计快照。关联[审计执行证据](<../verification.md#architecture-audit-20261128>)和[后续制谱器修复](<../verification.md#editor-authoring-repairs>)；发现与建议不直接转为现行待办。 |
| [2026-08-13 判定审计](<reports/2026-08-13-judgement-implementation-audit.md>) | 旧 EX 窗口、时间锁、宽限判断已被后续社区规格覆盖，不能照表再次修复 |
| [2026-08-24 编辑器重建](<checkpoints/2026-08-24-editor-rebuild.md>) | 旧 Avalonia 移除与首版 Godot canvas-first shell 的阶段状态 |
| [2026-09-09 审查与修复](<reports/2026-09-09-code-review-fixes.md>) | 缺陷原始描述、后续修复与当时验证；Required Fixes 不能单独当当前待办 |
| [2026-10-14 工作区盘点](<checkpoints/2026-10-14-workspace-inventory.md>) | 当时的 Git、APK 哈希、源码归属与本地磁盘/验收快照；83 项/源码链接/下一步不是当前基线 |
| [2026-10-25 第二轮模块化](<reports/2026-10-25-modularization-phase2.md>) | 对象边界、草稿资源保留修正、8 组无窗口对比；editor 源码链接已被第三轮移除 |
| [2026-10-25 第三轮模块化](<reports/2026-10-25-modularization-phase3.md>) | 公共视觉、页面/画布模型和 headless/DLL 发布证据；卡片/采样/暂停的剩余边界又被后续续拆更新 |
| [2026-10-25 client 续拆](<reports/2026-10-25-client-followup.md>) | 从整理前 handoff/module-map 提取的采样、卡片、详情请求、暂停与 1980 帧记录；未重新执行 |
| [未注明日期的自动审查原始 JSON](<reports/undated-code-review.json>) | 原根目录 result.json，42 选中项/20 发现的原始报告，按字节搬迁；未逐条建立当前缺陷/修复映射，不能直接当修复清单 |

历史报告中的裸代码路径通常以 community 根目录解释，旧命令/预算/测试计数属于原日期；归档不是恢复旧架构的理由。
原有三个短跳转页和[架构审计原地址](<../audits/2026-11-28-architecture.md>)保留作兼容入口，不列为现行阅读项。2026-12-09 精简前的交接与逐对象模块地图可从 Git 历史复查：`git show 2441952:docs/handoff.md`、`git show 2441952:docs/module-map.md`。

## 已完成美术制作记录

- [2026-10-13 X/Ψ 扩展](<art/2026-10-13-grade-xy-art.md>)、[2026-10-13 D 扩展](<art/2026-10-13-grade-d-art.md>)：造型、分层渲染、交付路径和当时的哈希/预览检查。
- 用户在 2026-10-14 已认可接入客户端的新三档；正文中的“待验收”按制作时点解释。当前八级重建/打包命令集中在 [Blender 管线](<../blender-pipeline.md>)，不要求重新制作资产。
- `design/` 被忽略，源工程/渲染序列必须单独备份；本次只搬文档，不移动或删除图片、Blender 工程和生成脚本。

## 未排期提案

[Storyboard 与编辑器联动提案](<proposals/storyboard-editor-proposal.md>)：首版不做，未来 sidecar 方向和禁用入口决策保留；数据合同未冻结、实施顺序未排期。
现行播放边界见 [Storyboard 运行说明](<../storyboard-runtime.md>)，差分改名、删除和保存时的绑定处理见[制谱器文件边界](<../dyna-maker-uv.md#5-文件与格式边界>)。

## 整理前原文快照

| 批次 | 说明与清单 |
| --- | --- |
| 2026-10-07 | [说明](<2026-10-07-cleanup/README.md>) / [manifest](<2026-10-07-cleanup/manifest.json>)：旧交接、美术比较、编辑器旧能力宣告和历史构建流水 |
| 2026-10-26 | [说明](<2026-10-26-cleanup/README.md>) / [manifest](<2026-10-26-cleanup/manifest.json>) / [迁移清单](<2026-10-26-cleanup/relocations.json>)：本次整理前 31 份文档字节快照及 7 项迁移的哈希 |

原文快照**不回写**，其链接以清单中的 originalPath 解释；不保证在归档位置直接可点。可读报告按专题摘录或迁移，添加历史标识，重定向可用链接。仅有快照的批次可按清单逐字节复核。

## 没有归档的有效依据

[玩法](<../gameplay-spec.md>)、[冻结 v2](<../chart-format-v2.md>)、[原版证据与 UNKNOWN](<../original-judgement-analysis.md>)、[视频几何](<../video-geometry-analysis.md>)、[像素标定](<../pixel-calibration.md>)、[发布安全](<../releasing.md>)、[UI 施工](<../editor-ui-design.md>) 与现行视觉管线仍有效，不因日期旧而失效。
