# Dynamite Universe 当前交接

> 代码决定实现，专题文档定义规则，验证记录说明实际执行和验收。接手只需通读本页；定位代码查[模块地图](<module-map.md>)，其他内容从[专题索引](<README.md>)按任务查阅。

## 1. 必须遵守的约束

- 游戏本体固定以移动端触屏为首要目标。接手本体工作先看[触屏约束](<../AGENTS.md#game-touch-contract>)和[本体界面设计](<game-ui.md>)。
- 项目是 clean-room 社区音游。Public 不得含原版素材或谱面；整个 `client/testdata/` 仅限受控开发/Internal。Public 必须按[发布流程](<releasing.md>)从干净工作树导出并通过最终验包；Internal 也须验包，不得公开分发。
- 游戏和 Windows 制谱器是独立项目。游戏与舞台使用 Godot 4.7.1 Mono、C#、.NET 9；Avalonia Shell 和服务端使用 .NET 10。制谱器主线为 `editor/shell` + Godot 原生舞台，不引用 client。
- 游玩画布固定 1920×1080，使用 `canvas_items` 等比缩放黑边。改几何数值前查[玩法规格](<gameplay-spec.md>)、[像素标定](<pixel-calibration.md>)和[视频测量依据](<video-geometry-analysis.md>)。
- `shared` 拥有谱面格式、精确时间、判定、计分、成绩身份和安全写包规则；`presentation` 只提供共用 Godot 展示组件，不读取两端应用会话或设置。模块入口见[地图](<module-map.md>)。
- 改动前检查本仓库 Git 状态；保留已有改动，不用 reset、checkout、清理或覆盖无关工作。历史报告的状态、路径和待办不是当前基线。
- 普通修改后不代替用户启动游戏目测。需要运行或采集时按[启动、截图和录屏](<#62-启动截图和录屏>)操作，先结束残留 Godot 进程。
- Penpot 游戏设计以[当前功能页和对象 ID](<editor-ui-design.md#11-当前页面与功能拆分>)为准；旧 Editor UI 页仅供历史参考。设计稿操作前读[UI 设计与施工](<editor-ui-design.md>)。
- 原创代码和资产目前没有项目级 LICENSE；第三方归属见[通知](<../THIRD_PARTY_NOTICES.md>)。签名凭据和带 token 的 URL 不入库。

## 2. 当前能力概览

### 2.1 游戏

首页、选曲、三轨游玩、结算、设置与校准已接入；Hold/Mixer、Mirror/Auto、Standard/Hardcore 和 BLEED 可用。Auto 不写成绩；BLEED 已接真实血量与失败流程。结果字标前奏和 HUD 已接入，结果音效、部分选曲功能及完整声音资产链路仍缺。详细规则看[玩法规格](<gameplay-spec.md>)、[HUD](<gameplay-hud-v8.md>)、[结算设计](<result-v2-design.md>)；执行与未测范围见[验证记录](<verification.md>)。

### 2.2 谱面、判定与存档的重要边界

- v2 与 v3 是独立主版本；v3 目前限 Editor/Internal 本地工作流，不进 Public、商店或视频导出。格式合同分别见[v2](<chart-format-v2.md>)、[v2.1](<chart-format-v2.1.md>)和[v3](<chart-format-v3.md>)。
- v2 严格读取失败即拒绝；普通 legacy 优先转换到 v2。手工谱包、商店安装来源和 Public/Internal 导出范围按[玩法规格](<gameplay-spec.md>)及[发布流程](<releasing.md>)处理。
- Godot `res://` 必须经虚拟文件系统，不引入 `System.IO` 读取资源。PCK 分支与真实文件分支的音频 Digest 语义不同，见[加载适配](<../client/scripts/game/charts/V2Integration.cs>)。
- legacy `Position` 是左缘，v2 使用中心坐标。精确 `BarTime` 不经显示秒值往返；舞台预览、命中和提交遵守[编辑器交互准则](<../AGENTS.md#editor-interaction-contract>)。
- 判定、输入批次锁、帧顺序、成绩身份及校准偏移均有冻结边界；细节以[玩法规格](<gameplay-spec.md>)、[运行时架构](<runtime-architecture.md>)和 shared 实现为准，不从旧报告恢复规则。

### 2.3 制谱器

Avalonia Shell 已接本地目录包的新建、打开、保存、差分管理、Note/路径/时序编辑、撤销重做和舞台预览；v3 运动轨道可在本地工作流编辑。文件与命令由 `EditorDocumentSession`、ChartEditor.Core 和 shared 持有，Godot 舞台负责投影、输入和预览。当前源码中，左／中／右及平展为原始拍位的编辑投影；全特效使用真实游戏效果。工作台底栏共用拍尺，可调整高度并编辑 Note 时间、全局 Scroll 和局部运动轨；普通字段在所属组按 Enter 提交。

单面舞台按游戏几何映射，推荐位置 `[0,5]` 之外仍可编辑。对照截图时需匹配差分、视图、小节高度和播放头。不要关闭用户正在编辑的窗口或向其发送输入。

Agent 与内置音频分析台尚未实现，当前 Agent 阶段、已定方向、方案状态和未完成事项见[路线总览](<storyboard-ide-roadmap.md>)。没有公开第三方插件 API。Windows 固定测试包身份与覆盖范围见[验证记录](<verification.md#当前-windows-编辑器测试包基线>)。能力边界、快捷键、文件规则及视频导出说明集中在[制谱器专题](<dyna-maker-uv.md>)。

### 2.4 网络服务

仓内独立 ASP.NET Core / .NET 10 + PostgreSQL 服务提供账号、曲库发布/下载和符合条件的单局成绩上传。登录不影响离线游玩；服务端保存客户端上报值，不做反作弊重算。接口见[API](<../server/API.md>)，首阶段身份和范围见[网络专题](<network-services-phase1.md>)。开发功能不代表生产部署验收。

## 3. 验证与验收

[验证状态与操作](<verification.md>)是唯一的执行、产物身份、测试包、用户确认和未覆盖项记录入口。静态检查、自动回归、真实窗口、设备验收和公开发行是不同证据，不能互相代替。

当前 Windows 用户验收边界与 Android 未测项目以验证页为准。性能数据不代表低端帧率达标；历史通过记录也不代表当前工作区刚刚复验。

## 4. 仍需处理

这里记录尚存缺口与暂缓决定，不构成实施授权或排期。最新验证状态仍以[验证记录](<verification.md>)为准。

### 功能缺口（不是本轮实施授权或排期）

- 制谱器原生 Auto 回归退出清理失败仍未修；测试包公开发行前须完成许可、干净可复现构建和干净机器验证。媒体、差分及设备边界见[制谱器说明](<dyna-maker-uv.md>)。
- 游戏仍缺结果音效/音乐淡出、选曲筛选排序和完整声音资产链路；BLEED 失败暂复用普通结算页。
- 网络生产部署、数据库最小权限与备份恢复未验证；Android 触屏、跨设备安装等专项未验。排行榜、更新删除已安装包、段位、多人和反作弊不属首阶段。
- Windows 修复后的托管 CI 尚无通过记录；网站本地检查不证明远端发布。发行基线和当前候选见[验证状态](<verification.md>)与[站点说明](<website.md>)。

### 待决策、暂缓与静态疑点

- 网络发布审查 [H2/H4](<network-services-phase1.md#暂缓的发布审查>)暂缓、未排期；当前协议保持不变。
- Mixer 是否增加尾判是玩法决策。低端设备性能和 UI 每帧分配优化由用户暂缓，不自动启动专项。
- Storyboard 已接 Editor／Internal 本地演出、Windows 单轨视频、[材质与 3D](<storyboard-stage.md>)、双语言 SDK 和 Godot 校验。[收尾审查的七项问题](<storyboard-wiring-audit.md#review-20261215>)已修复。[独立 IDE 开发版](<../storyboard-ide/README.md>)有双工作区、只读谱包、Godot 合成／演出／谱面预览、原生拾取与截图、Shader、3D、静音 MP4、UVSB 草稿、单差分作者工程和 C# 生成与诊断。仅运行可信生成器，单独运行 npm 测试。接手先读[决策摘要](<storyboard-ide-decisions.md>)。P1 暂缓，商店、Public 和 DynaMaker 正式录制未接入。
- 原生对象磁吸因坐标偏差停用；不要恢复旧开启偏好。封面制作和 BPM 导入是内置工具，不代表开放插件 API。
- Android 本轮未测新版首页触屏、试听切换、后续 HUD 调整和联网流程。Mixer 暂停恢复、多指取消/失焦、多屏/DPI、长谱性能及更广环境播放仍需专项。

### 后续方向与未覆盖专项

- 游戏面向移动端，Windows 用于开发。选曲页支持[本地 ZIP 导入](<gameplay-spec.md#local-zip>)，Android 导出、验包与[集中真机回归](<verification.md#android-真机集中回归待安排>)待做。
- 游戏以视觉调整为主，制谱器继续完善；新功能另行确定。
- 低端性能仍未验收，用户暂缓；密集曲线和 Smooth 路径重建也不据旧数据宣称达标。

## 5. 工作区与源码入口

- 产品仓库是本目录；外层也有独立 Git，不用外层提交判断产品基线。接手时以本仓库 `git status --short --branch` 和 `git log -1 --oneline` 为准。
- 目录职责、依赖方向和新功能落点见[模块地图](<module-map.md>)；所有文档入口见[文档索引](<README.md>)。
- 外层 `_rev/`、XAPK、引擎、录像、截图、工具环境，以及 `design/`、`.tmp/`、`builds/` 不作为产品发行内容。忽略目录中的候选包和证据以[验证记录](<verification.md>)为准。

## 6. 构建、运行与验证

### 6.1 非图形验证

从 community 根目录运行：

```powershell
python -B tools/verify.py
# 已还原依赖时可加：python -B tools/verify.py --no-restore
```

统一脚本检查结构，构建游戏、Godot 编辑器、Shell、UVSB CLI 与 C# SDK 样例，并运行核心、编辑器、网络、Shell 无窗口、发布工具等回归。默认不连接真实 PostgreSQL、不启动 Godot 窗口、不出包。分项命令见[验证说明](<verification.md#非图形复验命令>)；构建须为 0 error，结构检查不能代表完整验证。

### 6.2 启动、截图和录屏

仅在用户要求运行或确需视觉验证时操作。启动前结束残留的两个 Godot Mono 进程，再选择游戏或编辑器；不要使用旧 editor 工作台启动参数。具体命令、受控截图/录屏和 headless 限制见[运行操作](<verification.md#运行截图和录屏>)。不要代替用户宣布视觉或真机验收。

## 7. 资产与安全

- 曲绘由社区谱师随包提供，不使用 AI 生成；公开客户端缺图用 clean-room 占位。生成研究工具只输出仓库外本地目录，不写入 `client/assets/`；这不限制已批准的原创 Blender 评级管线。
- Public `com.dynamiteuniverse.game`，Internal `com.dynamiteuniverse.game.internaltest`。签名凭据只放忽略的 Godot credentials 或环境变量；历史暴露的 debug keystore 不得用于产品签名。
- 发布前查[发布流程](<releasing.md>)、[资产来源](<../release/asset-provenance.json>)和[第三方通知](<../THIRD_PARTY_NOTICES.md>)。原版研究和历史报告不授权分发素材或恢复旧规则。
