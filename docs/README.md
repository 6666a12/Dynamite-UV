# 项目文档

接手先读 [当前交接](<handoff.md>)。其余按任务查阅：定位代码用[模块地图](<module-map.md>)，查命令用[工具索引](<../tools/README.md>)，查执行结果、用户确认和测试包用[验证状态与操作](<verification.md>)。[历史归档](<archive/README.md>)只用于追溯。

## 游戏、谱面与界面

| 要查什么 | 入口 |
| --- | --- |
| 游戏会话、加载与帧顺序 | [运行时架构](<runtime-architecture.md>) |
| 本体触屏操作、美术基线、材质反馈与首页方向 | [本体界面设计](<game-ui.md>) |
| 判定、计分、Legacy 与 Mixer | [玩法规格](<gameplay-spec.md>) · [Mixer 接触与宽限](<mixer-receiver.md>) · [原版研究证据](<original-judgement-analysis.md>) |
| 严格谱包、曲线与 Note 运动 | [冻结 v2 规格](<chart-format-v2.md>) · [v2.1](<chart-format-v2.1.md>) · [v3 积分流速与 Note 运动](<chart-format-v3.md>) · [v2 Schema 与 golden pack](<../schemas/chart-format-v2/>) |
| 固定舞台的坐标与由来 | [像素标定](<pixel-calibration.md>) · [视频测量依据](<video-geometry-analysis.md>) |
| Penpot 页面、UI 施工与 MCP 安全 | [UI 设计与施工](<editor-ui-design.md>) · [动效与打击反馈](<ui-motion.md>) |
| 界面行为与资产 | [HUD v8](<gameplay-hud-v8.md>) · [结算：结束、前奏与屏风](<result-v2-design.md>) · [音符配色](<note-colors-v2.md>) · [评级资产 Blender 管线](<blender-pipeline.md>) |

## 制谱器与 Storyboard

| 要查什么 | 入口 |
| --- | --- |
| DynaMaker UV 文件、对轨、预览、工作流及限制 | [制谱器说明](<dyna-maker-uv.md>) · [运行入口](<../editor/README.md>) · [UI 回归覆盖](<verification.md#制谱器-ui-回归覆盖>) |
| 生成与播放 | [运行与回退](<storyboard-runtime.md>) · [UVSB 规格](<storyboard-script-spec.md>) · [C# SDK](<storyboard-sdk-v1.md>) · [C++ SDK](<../tools/storyboard-sdk-cpp/README.md>) |
| 材质、滤镜和 3D | [舞台语法与限制](<storyboard-stage.md>) · [可运行样例](<../tools/storyboard-sdk-demo/README.md>) · [静态检查和 Godot 校验](<../tools/storyboard-tool/README.md>) |
| 接手 Storyboard | [代码审查与修复](<storyboard-wiring-audit.md#review-20261215>) · [实绘证据](<verification.md#storyboard-ensemble>) · [IDE 决策摘要](<storyboard-ide-decisions.md>) |

### Storyboard IDE 设计资料

独立 IDE 已有 [Windows 开发版](<../storyboard-ide/README.md>)。接手先读[决策摘要](<storyboard-ide-decisions.md>)，按需查下表。

阶段状态与未完成事项集中见[Storyboard IDE 路线总览](<storyboard-ide-roadmap.md>)。

| 主题 | 设计与调研 |
| --- | --- |
| 工作区和交付 | [打开、生成、写包与导出](<storyboard-ide-implementation.md>) · [会话、候选与 Git](<storyboard-ide-sessions.md>) · [个人库与 Web 预览](<storyboard-ide-library.md>) |
| 作者交互 | [专业工作区与短方法](<storyboard-editor-plan.md>) · [循环、溯源、版本对照](<storyboard-ide-creative-review.md>) · [早期原型](<ui-mock/storyboard-ide.html>) |
| IDE 插件调研 | [已接入的创作工具、署名笔记、后续功能与自定义扩展清单](<storyboard-ide-plugin-research.md>) |
| Agent | [运行时组合](<storyboard-ide-harness.md>) · [19 个工具与长结果](<storyboard-ide-tools.md>) · [系统提示词与 Skills](<storyboard-ide-prompt.md>) · [开源对照与评估](<storyboard-ide-prompt-research.md>) |
| 制作与渲染 | [文字效果](<storyboard-typography-plan.md>) · [Shader 设备端编译](<storyboard-ide-shader.md>) · [3D 烘焙与实时分工](<storyboard-ide-3d.md#bake>) |

## 网络、网站与分发

| 要查什么 | 入口 |
| --- | --- |
| 游戏账号、免费曲库与结算上传 | [现行范围与身份](<network-services-phase1.md>) · [服务端操作](<../server/README.md>) · [HTTP 接口](<../server/API.md>) |
| 双语项目页、游戏入门与制谱手册 | [站点与 Pages 发布](<website.md>) |
| Android / Windows 构建与可分发条件 | [Android 发布门禁](<releasing.md>) · [Windows 便携包](<../tools/editor-release/README.md>) · [当前测试包与留证](<verification.md#当前-windows-编辑器测试包基线>) |
| 授权与内容边界 | [第三方通知](<../THIRD_PARTY_NOTICES.md>) · [APK policy](<../release/apk-policy.json>) · [资产来源](<../release/asset-provenance.json>) |

网页 UI 参考在 [ui-mock](<ui-mock/>)。本机 `design/`、`builds/` 和 `.tmp/` 多数不随克隆取得；设计稿、原型和本机产物都不是产品或真机验收证据。旧审查／重建跳转页仅用于兼容原链接。

## 工具与命令

[仓库工具索引](<../tools/README.md>)按任务列出命令、输入、输出和副作用，包含非图形回归、专项验证、素材生成、Windows 候选包、Android 门禁、站点和退役脚本的替代入口。

## 维护约定

- **同一事实只设一个维护入口。** 当前交接写关键约束和缺口；模块地图写职责；专题写操作和合同；验证页写执行、包身份、未测项和用户确认。其他地方链接到对应章节。
- **区分实现、证据和提案。** 自动回归、设备验收和公开发布各有条件。日期旧不等于失效：冻结格式、测量证据、原版 UNKNOWN、clean-room、签名和施工安全仍以现行专题为准。
- **归档时保留当时的条件和失败记录。** 迁移完成的阶段报告、基准和不再做的设计；把仍有效的结论抽回当前专题。修正引用与锚点，不改不可变原文快照，不改发布白名单。
