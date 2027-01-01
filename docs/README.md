# 项目文档

接手先读[当前交接](<handoff.md>)。查代码看[模块地图](<module-map.md>)，查命令看[工具索引](<../tools/README.md>)，查执行结果、待测范围、用户确认和包身份看[验证记录](<verification.md>)。阶段报告与旧方案见[历史归档](<archive/README.md>)。

## 游戏、谱面与界面

| 任务 | 入口 |
| --- | --- |
| 修改本体 UI | [横屏触控约束](<../AGENTS.md#game-touch-contract>) · [正式工程页面与操作](<game-ui.md>) · [画质与抗锯齿](<game-ui.md#sampling>) · [迁入验证](<verification.md#client-ui-integration>) |
| 查页面表现 | [动效与打击反馈](<ui-motion.md>) · [HUD](<gameplay-hud-v8.md>) · [结算](<result-v2-design.md>) · [音符配色](<note-colors-v2.md>) · [评级资产制作](<blender-pipeline.md>) |
| 改会话与判定 | [运行时与帧顺序](<runtime-architecture.md>) · [玩法规格](<gameplay-spec.md>) · [Mixer](<mixer-receiver.md>) · [原版研究](<original-judgement-analysis.md>) |
| 调整舞台几何 | [像素标定](<pixel-calibration.md>) · [视频测量](<video-geometry-analysis.md>) |
| 查谱包格式 | [冻结 v2](<chart-format-v2.md>) · [Schema 与 golden pack](<../schemas/chart-format-v2/>) · [v2.1](<chart-format-v2.1.md>) 与[曲线示例](<../schemas/chart-format-v2.1/examples/README.md>) · [v3 积分流速与 Note 运动](<chart-format-v3.md>) 与[校验资源](<../schemas/chart-format-v3/README.md>) |

## 制谱器与 Storyboard

| 任务 | 入口 |
| --- | --- |
| 修改 DynaMaker UV | [启动工作台](<../editor/README.md>) · [操作与文件边界](<dyna-maker-uv.md>) · [交互准则](<../AGENTS.md#editor-interaction-contract>) · [UI 回归](<verification.md#制谱器-ui-回归覆盖>) |
| 操作设计稿 | [Penpot 页面与 MCP 安全](<editor-ui-design.md>) · [网页原型](<ui-mock/>) |
| 编写和播放演出 | [运行与回退](<storyboard-runtime.md>) · [UVSB 规格](<storyboard-script-spec.md>) · [材质、滤镜与 3D](<storyboard-stage.md>) |
| 生成和检查 | [C# SDK](<storyboard-sdk-v1.md>) · [C++ SDK](<../tools/storyboard-sdk-cpp/README.md>) · [样例](<../tools/storyboard-sdk-demo/README.md>) · [静态与渲染校验](<../tools/storyboard-tool/README.md>) |
| 使用独立 IDE | [Windows 开发版](<../storyboard-ide/README.md>) · [已接入功能与缺口](<storyboard-ide-roadmap.md>) · [决策摘要](<storyboard-ide-decisions.md>) · [验证范围](<verification.md#其他模块最近证据>) |

### Storyboard IDE 设计资料

以下专题含未实现的设计。Agent 尚未接入运行时。

- **工作区与交付**　[工程与写包](<storyboard-ide-implementation.md>)、[会话、候选与 Git](<storyboard-ide-sessions.md>)、[个人库与预览](<storyboard-ide-library.md>)。
- **作者交互**　[专业工作区](<storyboard-editor-plan.md>)、[循环、溯源与对照](<storyboard-ide-creative-review.md>)、[早期原型](<ui-mock/storyboard-ide.html>)。
- **Agent 提案**　[运行时组合](<storyboard-ide-harness.md>)、[工具与长结果](<storyboard-ide-tools.md>)、[提示词与 Skills](<storyboard-ide-prompt.md>)。
- **制作与渲染**　[文字效果](<storyboard-typography-plan.md>)、[Shader 设备端编译](<storyboard-ide-shader.md>)、[3D 烘焙与实时分工](<storyboard-ide-3d.md#bake>)。

## 网络、网站与分发

| 任务 | 入口 |
| --- | --- |
| 接入账号、曲库与成绩 | [首阶段范围](<network-services-phase1.md>) · [服务端操作](<../server/README.md>) · [HTTP 接口](<../server/API.md>) |
| 维护双语文档站 | [网站与 Pages 发布](<website.md>) |
| 构建和验包 | [Android 发布](<releasing.md>) · [Windows 便携包](<../tools/editor-release/README.md>) · [测试包基线](<verification.md#当前-windows-编辑器测试包基线>) |
| 核查许可与内容 | [第三方通知](<../THIRD_PARTY_NOTICES.md>) · [APK 规则](<../release/apk-policy.json>) · [资产来源](<../release/asset-provenance.json>) |

## 维护约定

交接只写当前约束和缺口。操作与规则在专题维护，执行证据写入验证页。过期过程移入归档，保留失败条件和原文快照，迁移时检查链接与锚点。冻结规格、测量依据、研究中的未知项和发布限制继续有效。本机 `design/`、`builds/` 和 `.tmp/` 中的材料不保证随克隆提供。
