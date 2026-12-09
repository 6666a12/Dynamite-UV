# Dynamite Universe 当前交接

> 本文面向**当前工作区**；实现以源码和项目引用为准，是否已构建、出包或验收须另查验证记录。
> 本轮实际检查与历史构建、出包、用户验收分别记录在 [验证状态与操作](<verification.md>)，不能互相替代。
> 接手顺序：本文 → [模块地图](<module-map.md>) → 与任务有关的 [专题文档](<README.md>)；找可执行命令用[工具索引](<../tools/README.md>)。归档不作为当前待办。
> **当前 Storyboard 范围：** 已按用户要求接入 Windows 本地视频基础播放；DynaMaker 录制、移动端与发布准入不在本轮。其他功能/验收另行指定。

## 1. 项目约束

- clean-room 社区音游；Public 不能含原版素材/谱面，整个 `client/testdata/` 只限受控开发/Internal。Public 发布必须按 [发布流程](<releasing.md>) 从 clean worktree 导出并通过最终验包；Internal 可以从受控开发目录导出，但仍须验证内部身份与数据且不得公开分发。
- Godot **4.7.1 Mono** / C# / `net9.0`；[游戏](<../client/>) 与 [Windows 制谱器](<../editor/>) 是独立项目、场景、程序集和导出 preset，互不启动，编辑器不进入 Android 包。
- 游玩固定 **1920×1080 + canvas_items 等比黑边**，不做自适应布局。当前侧轨距离尺度保留 `691/790`；改几何前读 [玩法规格](<gameplay-spec.md>)、[像素标定](<pixel-calibration.md>) 与 [视频依据](<video-geometry-analysis.md>)。
- [shared](<../shared/>) 拥有格式、精确时间、判定、计分、成绩身份和包写入语义，不依赖 Godot；[presentation](<../presentation/>) 是共用 Godot 视觉层，不读取两端全局会话/设置。editor 引用 ChartEditor.Core，不再链接 client 源码。
- 修改前先看 **community 自己的 Git 状态**。不得 reset、checkout、清理或覆盖无关改动，不为提交便利回退现有功能。旧报告的数量、路径和“下一步”不代表当前基线。
- 默认中文交流；普通修改后不代替用户启动游戏目测。确需运行/采集时按 [§6.2](<#62-启动截图和录屏>)，先结束残留 Godot。
- 原创代码与资产目前没有项目级 LICENSE，保留所有权利；第三方归属见 [通知](<../THIRD_PARTY_NOTICES.md>)。签名材料与带 token 的工具 URL 不入库。
- Penpot 游戏设计以[当前功能页与对象 ID](editor-ui-design.md#11-当前页面与功能拆分)为准；旧 `Editor UI` 页已删除，不按旧页施工。选曲、设置、校准及调色的 [v3 外观](editor-ui-design.md#16-v3-游戏外观接入当前工作区)已接入，不改变原行为。

## 2. 当前实现

### 2.1 游戏

| 区域 | 已接入 | 能力边界 |
| --- | --- | --- |
| 主流程 | 首页 → 选曲 → 游玩 → 结算；暂停/继续、重开、下一首 | 首页保留 V3 纵向菜单、端口母线和真实 Mk VI；原按钮尺寸、间距与滚动窗口不变；“段位模式”“联机大厅”接在谱面商店之后，标注“未开放”，不能点击或获得焦点；设置放在菜单最底部。账号通行证与登录状态一致；从商店发起并完成的登录才续回商店。沿用正式旧切屏，不用 V3 截屏动画 |
| 选曲 | 曲名/曲师/谱师实时搜索、展开卡、难度切换、最佳成绩、试听、QUICK SETTINGS | 筛选/排序占位；进场收起、不试听，展开才自动试听，切歌/收起/离页/START 停止，进度只读且不循环 |
| 玩法 | 三轨鼠标/多点触摸、Hold/Mixer、Mirror/Auto、Standard/Hardcore、BLEED | Auto 全 Perfect 且不写成绩；BLEED 已有真实扣血（100 血，Miss −2/−4、Perfect +0.2/+0.1、Great/Good +0.05/不回血），耗尽当帧暂停并立即进入 STAGE FAILURE 字标前奏，仍复用普通结算页；v8 HUD 已接真实血量/统计/暂停，模式固定蓝/深红、Full/Reduced/Off 分档，用户已确认本体实际效果满意，见 [游戏 HUD](<gameplay-hud-v8.md>) |
| 设置/校准 | 四 tab 设置与持久化、偏移/落速/特效/音量；120BPM 合成节拍试打、统计与 APPLY | 校准原流程有 Android 用户验收；完整 Hit/UI 声音资产链路未完成 |
| 结算 v2 | 不透明双屏风、Ω/Ψ/X/S/A/B/C/D 八评级、AP/FC、判定分布、纪录增量和分档动效 | 正常完成等音频与已挂载 Storyboard **较晚自然结束**，同时保留谱末 +2 秒及最后判定扫尾；屏风前新增七类字标前奏（普通完成为 TRACK COMPLETE），三档动效与跳过已接入，见 [结果前奏](<result-v2-design.md#结果前奏>)。用户已确认首页与结果字标完成；结果音效仍待处理 |
| 音符配色 v2 | 六类真实样张、调色与可读性观察双状态；20 步撤销/重做、十槽库、草稿/显式应用 | 不改玩法、不污染游玩全局预览；对比/色差只提醒、不钳色、不代表可读性认证；用户已确认音符配色 v2 完成，见 [专题](<note-colors-v2.md>) |

首页、选曲、设置、账号、商店与校准以 V3 为视觉参照；原版控制器继续负责转场、滚动与试听、难度、采样和写盘。配色是明确的例外：主工作台保留宽松双列、横向 Hue 与 RGB 弹窗，增强的是原色/草稿的真实样张对照以及外框反馈。裁切弧带保留原生控件树，每个可见列表共用一次 GPU 画布拷贝，不为行创建视口；移动设备成本未验。

当前性能实现包括轨道窗口扫描、按连续 Smooth 段缓存路径斜率、Note/连接体/特效池、音频缓存、谱面预加载 LRU×4、详情/试听异步及成绩延后保存。**已经做过这些优化不等于低端帧率达标**；不按旧审查重新实施同一修复。

### 2.2 谱面、判定与存档的重要边界

完整规则以 [玩法规格](<gameplay-spec.md>)、[v2 合同](<chart-format-v2.md>) 与 shared 为准；以下是接手时不能误改的边界：

- 显式 v2 严格解码/跨文件校验/Digest，失败拒绝；普通 legacy 优先转 v2，不适用才保留 legacy-direct。手工目录：开发/Internal 先读 `res://testdata/packs` 再读 `user://charts`，同 id 用户包覆盖；Public/未分类导出只读后者。商店另按已完成的安装登记纳入曲库，不覆盖手工包。
- [v3 积分流速与 Note 运动](<chart-format-v3.md>)走独立主版本和成绩身份，v2 不改语义、两代不互转。v3 目前限 Editor/Internal 的本地曲库与 DynaMaker 源码工作台；不进 Public／商店，也不支持视频导出。线外不显示、不补预告，绘制裁切不决定判定。
- **res:// 必须走 Godot 虚拟文件系统，不可引入 System.IO**：导出后原资源可能在 PCK/导入 remap 中。此分支 Digest 按空音频字节计算；user:// /绝对路径的真实文件分支含音频字节，两者不可混同。见 [加载适配](<../client/scripts/game/charts/V2Integration.cs>)。
- legacy `Position` 是左缘；v2 用 `center + width`。现行制谱舞台的放置、预览和文档命令使用中心坐标；精确 BarTime 不经显示秒值往返。
- v2 父 Note 可用 `scrollSpeedMultiplier` 在全局 Scroll 与玩家落速之上逐 Note 调整视觉倍率，缺省为 1；Hold/Mixer 全路径共用父倍率，命中秒与判定不变，非默认值进入 Digest。Scroll/路径曲线已扩至 Quad、Cubic、Sine 常用族，`smooth` 仍为路径专用 PCHIP。[v2.1](chart-format-v2.1.md) 在 Scroll 和持续音符的出向段上支持 `custom` + `customExpr`；严格校验的折线同时供制谱器和游戏使用，未升级的 2.0 差分保留原成绩身份。
- 游戏和原生制谱舞台共用 [Godot 原始音频适配](<../presentation/audio/GodotRawAudioLoader.cs>)：WAV/MP3/Ogg Vorbis 直接加载，FLAC 由 shared 托管解码为 16-bit PCM 后包装为 WAV 流。游戏仍优先加载 `res://` 导入资源；编辑器写包 Probe 另做结构与时长校验，FLAC 输入限 64 MiB，逐帧解析子帧并验证 CRC-8/CRC-16，WAV chunk 不得越过 RIFF 声明边界，Opus/M4A/AAC 明确拒绝。
- 普通判定按固定 150BPM 换算；Standard 依难度选预设，Hardcore 使用 Hard 窗 ×0.5；Hold 首次断触冻结宽限 deadline，Mixer 则为实际音乐时间的 1/8 chart bar 宽限。当前 Mixer 无额外尾判。
- 输入批次锁是精确 double 同刻锁，任何普通输入结算均可武装，Mine 不检查也不武装；触点可复用、跨轨投影可重叠。未知 id 的 Move 忽略，失焦清触点。短 Hold 保留头的晚判窗口，以带时间戳的联系快照处理同帧短点/换指。
- 每帧音频时钟、视图、输入、持续状态、sweep、Mixer 收尾、HUD、结算的顺序不可重排；音频位置单次播放单调过滤，暂停/恢复下限保留。详见 [运行时架构](<runtime-architecture.md>)。
- 分数归一化 1,000,000；HUD ACC 分母为已判理论满分，结算 CLEAR 分母为全谱理论满分。未舍入评级：Ω=100，Ψ≥99，X≥97，S≥95，A≥90，B≥80，C≥60，否则 D；Ψ 的资源/存档键为 Y。
- 成绩写 `user://scores.json`。当前使用Standard/Hardcore外层分区，区内v2/成功转换仍用 `(packId, chartId, rulesetId, gameplayDigest)`，legacy-direct保留 `packId:diff`。迁移前复制原文件，旧结果保留为未分类历史、不猜模式；BLEED/Mirror记录实际状态但暂不各自拆BEST。写盘暂时失败时保留内存 BEST，按 1／3／10 秒重试；仍失败则由下一次符合写入条件的结算重新触发，无须再次破纪录。
- Auto、验证、录制或发生调试跳转的本局不写 BEST、不上传。JudgeEngine 的原版研究 Health/Boost 虽有内部计算，无对应 HUD/GameOver/Buff/EX Boost；它们不同于已接 HUD 的独立 BleedHealth。原版研究数学不驱动社区 HUD/存档。
- [校准建议偏移](<gameplay-spec.md#10-设置音频与持久化>)由不含 `userOffset` 的原始样本计算；同样的样本不会因重复应用而累加修正。手写循环 WAV 保留 loop_end 后 1 个静音保护帧，避免 Android 混音边界越界。

### 2.3 制谱器

- 2026-11-02 正式路线改为 `editor/shell` 的 Avalonia 12 外壳（Dock.Avalonia + Ursa + Suki Motion），通过 Win32 HWND 嵌入现有 Godot 4.7.1 Mono 项目；不引用 client，也不依赖 `.tmp` 中的 UI 源码。无项目时仅显示起始页；首次成功新建草稿或打开目录包后才挂接 Dock、恢复浮窗并启动 Godot。舞台启动时以 `--wid` 建立原生宿主关系，初始尺寸 1×1 且关闭 boot splash；Shell 清除 Godot 初始 popup owner 后转为子窗口，嵌入完成后再显示和调整尺寸，避免独立窗口与启动灰帧。顶层激活与舞台键盘焦点分离，不对 child 调用 `Window.GrabFocus()`；任务栏恢复已获用户确认修复。
- 已接真实 v2 目录工作包新建/打开、保存/另存为及独立的严格可播放性校验、添加/切换/复制/删除/重排差分、dirty、包与差分设置、资源替换、Note 多选整组拖动/批量调速/步进/删除、单选精确几何/轨道/类型、BPM/Scroll 事件面板、Hold 节点判定和撤销/重做；文件与写包语义继续由 `EditorDocumentSession`/shared 拥有。
- Godot 舞台使用 shared v2 RuntimeAdapter、BPM/Scroll 与游戏几何；支持 WAV/MP3/Ogg/FLAC 预览、播放/seek、Q/E 玩家流速（0.1–2.0）与 W/S 音乐倍率（0.2–2.0）。后两者只影响预览，不修改谱面。同差分编辑走带 revision 的 `update`，保留播放/播放头/选择，按内容而非单靠文件名复用音频；切包、切差分或换音频完整 `load`。空差分可保存为实际目录工作包并重开，游戏、商店和视频快照仍用 strict 合同；根控制器补收全局左键松开并转换到舞台局部坐标以完成放置/路径手势，单条 IPC 命令异常通过 `error` 事件隔离。
- 已有中英文即时切换与统一快捷键入口。放置工具支持七类 Note、真实 hover ghost、精确吸附读数、跨轨导引、对齐标记、宽度记忆及 Hold/Mixer 两段式创建；SELECT 支持当前轨道谱面位置/时间框选（按住可随播放跨屏，Shift 追加，右键/Esc 取消）、拖动、边缘调宽与整体移动，PATH 支持双击插点、拖动头/节点及出向曲线，PAN 支持预览时间与横向视图。偏好与Dock布局持久化、基础复制粘贴已接入，具体窗口证据与多屏/DPI边界见verification；[内置音频分析台和 Agent](<dyna-maker-uv.md#6-尚未完成>)均暂不实现、未排期；不计划公开第三方插件接口；Storyboard 另立独立编辑器，不属于当前制谱工作台。合并桌面候选包已实现，正式发布检查尚未完成。
- 播放预览已接共用游戏音符/残影/命中及 Hold/Mixer 持续视觉；seek/播放中编辑静默重建当前状态，普通暂停冻结、继续不重判；滚轮向前导航触发跨线命中/残影，向后静默恢复，暂停滚轮不启动音频。编辑器默认 Full，可通过空白处右键面板调预览音量与特效，不改游戏档位；本轮用户已确认这批制谱器功能整体满意、可收尾；具体自动证据与设备/性能覆盖边界见 verification。
- 编辑态最小HUD保留标题/顶部进度/蓝线，顶部中央新增大播放/暂停按钮；游戏效果预览 UI 入口按用户决定保持隐藏；「文件 → 导出谱面视频」使用独立录制组件和正式游戏场景，不依赖编辑舞台。视频内测候选不替代固定测试基线，详见 [制谱器说明](<dyna-maker-uv.md#导出谱面视频windows-内测候选>)。只读展示组件共用 presentation，编辑器 Auto 统计独立、不写成绩；隐藏的完整 HUD／Auto 预览不在本次 Windows 补验范围。曲线采样点不再画闭合横线；阶跃使用左极限端点减少运行时对象，低端性能未验收；原生Auto回归退出清理失败见verification。
- Windows编辑器已确定当前测试包基线，用户确认暂固定 `windows-x64-test-v1`：双托管裁剪、兼容系统.NET优先/包内兜底、已验证精简模板及便携卸载。当前包身份/hash和剩余覆盖见[测试基线](verification.md#当前-windows-编辑器测试包基线)，不自动继续瘦身，也不等同公开发行批准。
- 保存由会话取不可变快照、后台提交，期间新编辑仍为未保存。两个会话按打开／保存的磁盘基线核对，支持三方合并或明确覆盖；打开时恢复、读文件和建立基线共用包级锁，并复核实际采纳的谱面和索引字节。只触碰受管变更。未提交的写包由日志恢复，已提交清理警告不等于失败。独占录音永久删除需两次核对并截断旧历史；默认保留。每个窗口另有私有恢复稿，不替代保存。见[编辑器文件边界](<dyna-maker-uv.md#5-文件与格式边界>)和[本轮作者数据、舞台及长谱回归](<verification.md#editor-authoring-repairs>)。
- X2 纳入本轮正式改动，对所有谱面默认启用，不按音符数另设开关。Shell 在后台编码并发送舞台快照；静态预览复用视窗内可能用到的显示节点，跨屏选择仍使用完整谱面。只有[性能基准](<verification.md#editor-authoring-repairs>)需要单独运行，长谱测量不代表普通谱面的实机帧率。
- 核心入口与保存错误语义见 [制谱器说明](<dyna-maker-uv.md>)。

### 2.4 网络服务

独立[服务端](../server/README.md)使用 ASP.NET Core / .NET 10 与 PostgreSQL。目标包括第三方自部署；仓库外层的 C++ 骨架不是产品后端。以下是已接入的开发功能，不代表生产环境已部署：

| 环节 | 当前行为 |
| --- | --- |
| 账号 | 首页 LOGIN / ACCOUNT 进入账号页，支持发现与确认服务器、注册、登录、查询本人和退出。令牌只驻内存；本机只持久化非秘密的服务器条目。离线游玩不依赖账号。 |
| 曲库 | 管理员可预检、发布和下架谱包；发布时校验媒体，并提供封面及展示信息。游戏内登录后可浏览、筛选本机已安装项、下载或取消，首次安装成功后可定位到选曲页。安装凭据（receipt）与本机安装 ID 区分来源，同 `packId` 可并存；旧发布缺少所需媒体校验标记时不能安装。 |
| 成绩 | 开局绑定账号与谱包来源。登录且同源安装的谱面正常完成后，结算页自动上传一次，并显示状态；需重试时仅可用原身份。Auto、验证、seek、失败及手工包不上传，无后台补传。本机 BEST 仍按 §2.2 归档，不绑定账号；服务端保存客户端上报值，不做反作弊重算。 |

现行接口见 [API](../server/API.md)，来源隔离与决策依据见[第一阶段设计](network-services-phase1.md)。回环 HTTP、隔离 PostgreSQL 专项与 Godot 窗口/设备覆盖应分别看[验证记录](verification.md#最近验证记录)。

## 3. 验证与验收现状

详见 [验证状态与操作](<verification.md>)，当前摘要与历史证据索引在那里维护；品牌扫描现已排除本地嵌套 worktree，完整 verify 的最新结果以该页执行记录为准，不沿用旧结果。

- 构建与自动回归、原生对象回归、真实窗口操作、截图目视和用户实机验收分别记录；任何一层通过都不自动证明其他层通过。
- [2026-11-27 Windows 补验](verification.md#2026-11-27-windows-用户验收)已获用户确认：游戏背景与 HUD 后续调整、首页与选曲试听、制谱器日常工作流和工具、账号与商店基础流程通过。**Android 相关项本轮未测试**，也不更换 Windows 测试包基线。
- 游戏早期主题、UI 和操作反馈保留，不能外推为所有设备与异常路径通过。11 月 13 日的[编辑器修复](archive/reports/2026-11-13-ocr-review.md#2026-11-13-授权修复范围)未单独逐项用户复验；日常工作流通过不代表原生焦点、退出等异常路径均已覆盖。

## 4. 仍需处理

### 功能缺口（不是本轮实施授权或排期）

- 制谱器：原生 Auto 回归退出时的清理失败未修。现有测试包要转为公开发行，仍需复核许可证、建立干净可复现的构建基线，并验证无兼容 .NET 的干净机器。见[制谱器说明](dyna-maker-uv.md)与[测试包基线](verification.md#当前-windows-编辑器测试包基线)。
- 制谱器的差分、媒体和选区相关修复范围，以及仍需核对的边界，见[差分建谱与编辑一致性审查](dyna-maker-uv.md#差分与媒体的专项复验)；日常建差分和保存流程不再列为 Windows 待验收项。
- 游戏：BLEED 耗尽仍复用普通结算页。结果字标有视觉前奏，尚无配套音效与音乐淡出（`Pause()` 立即停流）；选曲筛选/排序、搜索清除增强及完整声音资产链路仍缺。见[结果前奏](result-v2-design.md#结果前奏)。
- 网络：生产部署、数据库最小权限、备份恢复仍待验证；不能把本机回环或隔离数据库专项当作公网运营验收。Windows 账号与商店基础流程已通过，Android 触屏、跨设备下载安装与结果页重登仍单列。商店更新/删除、排行榜、段位、多人联机及反作弊不在第一阶段范围。
- 工程与发布：[Windows 产品验证](<../.github/workflows/product-verification.yml>)已有一次托管运行失败，修复后本机全套通过，尚无[修复后托管通过记录](verification.md#2026-11-26--windows-ci-的便携版卸载回归)；不含打包或部署。可复现发行基线、本地设计源备份与生成物保留策略仍待完善。独立的 [Pages 工作流](<../.github/workflows/pages.yml>)只检查并发布静态站点；[网站与制谱教程](website.md)有本地验证记录，不能据此确认远端部署成功。

### 待决策、暂缓与静态疑点

- **网络发布审查 H2、H4 暂缓（2026-11-30，未排期）。** H2：发布校验与客户端商店展示上限未对齐，历史不兼容条目或过大的响应仍可能影响整页浏览。重新评估时一起定历史条目的处理、实际 UTF-8 响应预算及旧客户端的分页兼容；不自动下架历史发布。H4：现有媒体验证仍用独立工具自动探测输入；协议限制不等于子进程只可读待验文件。重新评估时一起定独立容器校验、解码进程权限和部署要求；目前未做隔离验收，不把现状视为隔离完成。此次不改服务端发布及商店协议。
- 先前暂缓的 Hold 无输入移动路径采样已针对**含自定义段的 Hold**复现并修复；其帧内穿越与宽限截止前的中间判定见[复验记录](archive/reports/2026-11-09-25-verification.md#6047-fixes)。legacy、2.0 以及没有自定义段的 Hold 保留原接触采样，不把这次结果外推到它们。
- Mixer 原版有命中率尾判，社区当前没有；是否增加是玩法决策，不是默认补做事项。
- 制谱器：对象磁吸因坐标偏差已隐藏并强制停用（忽略旧开启偏好），不列手感验收。已在源码接入 [插件 → 导入 BPM](dyna-maker-uv.md#导入-bpm-与音频对轨)，只改当前差分的 BPM/音频偏移；左侧扩展的[封面制作](<dyna-maker-uv.md#封面制作>)可在独立窗口取景、排布和导出 PNG，不改谱包或舞台。它的徽章吸附与谱面对象磁吸无关。内置工具不代表已开放插件 API。
- Internal 当前验证过的流程使用 `--export-debug`，历史 Release 配置探针曾改善低端卡顿。政策 `debuggable=true` 是 APK manifest 约束，不单独证明 .NET 编译/JIT 配置；替代配置需基准和政策核查，见 [发布说明](<releasing.md>)。
- UI 每帧分配/首页核心渲染预算优化（原“批次 D”）用户暂缓，不按旧建议自动实施。
- 首页分区启灯只是设计探索。Storyboard 已接 Editor/Internal 本地 v2 谱包的[游玩 A1–A3](<storyboard-runtime.md>)及 [PNG 流式驻留](<storyboard-runtime.md#流式驻留>)：KDL 2.0 子集、1,024 声明、128／256 MiB 两档均最多 128 槽。资源晚到或超预算只退回静态底，不暂停游玩；非 RD 兼容渲染仍用原背景。开发指令未冻结，未接商店／公开发行。已接[内置／自定义缓动、矩形裁切动画和片段复用](<storyboard-script-spec.md>)，有[共享只读 UVSB 检查器](<../tools/storyboard-tool/README.md>)供 CLI 和未来 GUI 使用；[C# SDK](<storyboard-sdk-v1.md>)和[可信本地 C++ 作者入口](<../tools/storyboard-sdk-cpp/README.md>)均可离线生成并预检后交付新目录，已提供稳定锚点放置和规则图集序列。[错峰](<../tools/storyboard-sdk-demo/README.md#试用错峰和脉冲>)及[文字](<../tools/storyboard-demo/README.md#type-study-title-typewriter-word-highlight-and-karaoke>)先在作者样片里使用现有轨道。游戏以默认 50% 的[背景压暗](<storyboard-runtime.md#如何试用>)替换旧演出亮度；作者覆盖、阶段自动调整和独立 GUI 尚未接入。Windows [本地单轨视频及共享预算](<storyboard-runtime.md#windows-本地视频>)已接；配置、实测与 1440p／移动端覆盖边界分别见运行说明及验证记录。超大图切片、低档素材和正式制谱器录制仍未接。旧制谱器内方案只作[历史追溯](<archive/proposals/storyboard-editor-proposal.md>)。

### 后续方向与未覆盖专项

- 游戏本体以视觉微调为主，制谱器继续完善；具体新功能另定。既有用户确认和本次 Windows 补验见 [§3](#3-验证与验收现状)，不再重复列为待验收。
- Android 本轮未测：新版首页触屏滚动、快速切曲／收卡／离页时的试听、游玩背景与 HUD 后续调整，以及联网流程。此前 Android 校准等实机反馈仍保留。
- 单列专项：Mixer 暂停恢复／原异常段落、多指取消与失焦边界，以及制谱器的多屏／DPI、长谱性能和更广环境的播放顺滑度。
- **低端性能未验收，用户暂缓**：华为平板等低端帧率、密集曲线及 Smooth 路径重建性能，不自动启动专项或宣称达标。

## 5. 工作区与源码入口

- 产品仓库是 [community](<../>)；外层也有独立 Git，不能用外层旧提交判断产品技术栈。
- 当前分支、HEAD 与未提交文件以接手时 `git status --short --branch` 和 `git log -1 --oneline` 为准；不要把历史盘点中的提交、文件数量或旧路径当作当前基线。保留已有未提交功能与文档改动。
- 目录职责、依赖图、场景入口、剩余大类与新功能落点见 [模块地图](<module-map.md>)；完整导航见 [文档索引](<README.md>)。
- 外层 `_rev/`、XAPK、引擎、录像、截图、工具环境，以及 `design/`、`.tmp/`、`builds/` 不作为产品发行内容。[本机构建产物索引](<verification.md#本机构建产物与留证>)区分当前测试包、候选、历史证据与已归档实验。

## 6. 构建、运行与验证

### 6.1 非图形验证

从 community 根目录：

```powershell
python -B tools/verify.py
# 已还原依赖时可用：python -B tools/verify.py --no-restore
```

[统一脚本](../tools/verify.py)检查结构，构建游戏、Godot 编辑器、Shell、UVSB CLI 与 C# SDK 样例，运行谱面转换 CLI 自测、UVSB 命令行冒烟，以及核心、编辑器、网络、商店、Shell 无窗口、谱面统计输出、发布工具和菜单 QA 门禁回归，再检查 diff。默认不连接真实 PostgreSQL，也不启动 Godot 或出包；分项命令与证据见[验证说明](verification.md#非图形复验命令)。构建必须 0 error；仅做结构检查不能宣称全套通过。

### 6.2 启动、截图和录屏

只在用户要求运行或确需视觉验证时操作；先结束残留两个 Mono Godot 进程，再择一启动游戏/编辑器，不用旧 editor 工作台启动参数。
具体命令、受控截图/录屏、开发定位和 headless 限制见 [运行操作](<verification.md#运行截图和录屏>)。不要代替用户宣布视觉或真机验收。

## 7. 资产与安全

- 曲绘由社区谱师随包提供，不使用 AI 生成；公开客户端不内置 AI 曲绘，缺图用 clean-room 占位。AI/曲绘研究生成工具只输出仓库外本地目录，不得向 `client/assets/` 写图。这不限制已批准的原创 Blender 评级管线。
- Public `com.dynamiteuniverse.game` / Internal `com.dynamiteuniverse.game.internaltest`；签名凭据仅放忽略的 Godot credentials 或环境变量，历史暴露的 debug keystore 绝不能用于产品签名。
- [发布流程](<releasing.md>)、[资产来源](<../release/asset-provenance.json>)、[第三方通知](<../THIRD_PARTY_NOTICES.md>) 是发布必读；原版研究/历史报告不授权分发素材或回退现有规则。
