# 项目文档

接手先读 [当前交接](<handoff.md>)。其余按任务查阅：定位代码用[模块地图](<module-map.md>)，查命令用[工具索引](<../tools/README.md>)，查执行结果、用户确认和测试包用[验证状态与操作](<verification.md>)。[历史归档](<archive/README.md>)只用于追溯。

## 游戏、谱面与界面

| 要查什么 | 入口 |
| --- | --- |
| 游戏会话、加载与帧顺序 | [运行时架构](<runtime-architecture.md>) |
| 判定、计分、Legacy 与 Mixer | [玩法规格](<gameplay-spec.md>) · [Mixer 接触与宽限](<mixer-receiver.md>) · [原版研究证据](<original-judgement-analysis.md>) |
| 严格谱包、曲线与 Note 运动 | [冻结 v2 规格](<chart-format-v2.md>) · [v2.1](<chart-format-v2.1.md>) · [v3 积分流速与 Note 运动](<chart-format-v3.md>) · [v2 Schema 与 golden pack](<../schemas/chart-format-v2/>) |
| 固定舞台的坐标与由来 | [像素标定](<pixel-calibration.md>) · [视频测量依据](<video-geometry-analysis.md>) |
| Penpot 页面、UI 施工与 MCP 安全 | [UI 设计与施工](<editor-ui-design.md>) · [动效与打击反馈](<ui-motion.md>) |
| 界面行为与资产 | [HUD v8](<gameplay-hud-v8.md>) · [结算：结束、前奏与屏风](<result-v2-design.md>) · [音符配色](<note-colors-v2.md>) · [评级资产 Blender 管线](<blender-pipeline.md>) |

## 制谱器与 Storyboard

| 要查什么 | 入口 |
| --- | --- |
| DynaMaker UV 文件、对轨、预览、工作流及限制 | [制谱器说明](<dyna-maker-uv.md>) · [运行入口](<../editor/README.md>) · [UI 回归覆盖](<verification.md#制谱器-ui-回归覆盖>) |
| 本地演出播放、流式驻留与样片复跑 | [Storyboard 运行时](<storyboard-runtime.md>) · [UVSB 脚本规格](<storyboard-script-spec.md>) · [只读 CLI 预检](<../tools/storyboard-tool/README.md>) |
| 用 C# 或 C++ 生成 UVSB | [C# SDK 合同](<storyboard-sdk-v1.md>) · [Switchyard 样例](<../tools/storyboard-sdk-demo/README.md>) · [C++ SDK 和双语言回归](<../tools/storyboard-sdk-cpp/README.md>) |
| 独立 Storyboard IDE、后续可视化与高级作者方法 | [首版项目协议与实施顺序](<storyboard-ide-implementation.md>) · [路线、跨领域参考及短方法](<storyboard-editor-plan.md>) · [接线审计](<storyboard-wiring-audit.md>) · [IDE 交互设计稿](<ui-mock/storyboard-ide.html>)；独立 IDE 尚未实现 |
| 文字效果与作者接口怎么组织 | [文字效果清单与 SDK 组织方案](<storyboard-typography-plan.md>)；设计记录 |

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
