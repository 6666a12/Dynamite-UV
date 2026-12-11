# 工程架构审计：谱包、单局成绩与发布边界

> 历史归档。文中的源码与行号对应审计时点；后续制谱器修复见[验证记录](<../../verification.md#editor-authoring-repairs>)。

**2026-11-28，审计对象：`community` 的 `main` 工作树，HEAD `7b5a046` 加当时未提交的修改和新文件。** 包含当日的 Storyboard SDK、CLI 及 Windows 本地视频代码；不把 HEAD、当前工作树、11 月 12 日的 Windows 测试包当成同一份产品。本文是审计快照，不是修复记录或新的功能排期。

## 判断与范围

项目已经是五个能各自出问题的部分：可离线游玩的 Godot 客户端、Avalonia 外壳与 Godot 子进程组成的 Windows 制谱器、独立的账号/曲库/成绩服务、本地 Storyboard 作者工具，以及静态网站。**编译依赖的大方向是对的；当下最危险的是调用双方对同一件事有不同理解：文件归谁、哪个版本已保存、输入属于哪张谱、一次游玩何时算完整。** 拆小类或把服务端拆成微服务，都不能直接解决这些问题。

| 先作什么决定 | 理由 |
| --- | --- |
| 下一个给谱师使用的测试包，先修 E1–E4、E7 | 其中三项已经用普通文档命令测出：用户可以收到“保存成功”，自己的其他工作却丢了。 |
| 对外依赖个人成绩之前，先修 G1、G2；扩大曲库之前，先修 X1、N1、N2 | 成绩上传的前提、内容可运行的前提、安装完成的前提，目前都存在不一致。 |
| 保留离线游戏、独立舞台、严格格式、只读演出工具和现有 Android 发布保护 | 这些边界已经挡住了真实的耦合。收紧合同和恢复路径即可，不值得推倒重来。 |

**证据口径：**「实测」指本次使用版本化[合成谱包](<../../../schemas/chart-format-v2/examples/golden-pack/>)的独立副本，调用当前文档核心、真实文件系统或只读预检观察到的结果，不是操作 Windows 窗口。「静态」指能指出触发条件和源代码路径，未在设备或数据库上复现。「发布条件」指不满足就不应扩大分发，不表示已经发生事故。P1 应优先于同模块继续扩功能；P2 可按影响面排期，标为上线门槛的，在该渠道上线前仍须解决。

依据是[当前交接](<../../handoff.md>)、[模块地图](<../../module-map.md>)、[帧顺序合同](<../../runtime-architecture.md#L52-L90>)、[制谱器说明](<../../dyna-maker-uv.md>)、[网络合同](<../../network-services-phase1.md>)与实际源码。此次非图形执行及未覆盖范围见[本次验证记录](<../../verification.md#architecture-audit-20261128>)。不将历史归档、用户已确认的日常操作或一台机器的吞吐量外推为当前全平台结论。

## E · 制谱器：先保护作者的工作

### E1 · P1 · 两个会话顺序保存，后者可以无提示撤销前者的工作【实测】

A、B 打开同一个包。A 只改曲名并保存；B 在自己的旧文档上只改曲师再保存。两次保存都成功，重读磁盘时曲师是 B 的，曲名却退回原值。**不需要两个写入操作同时发生。** [打开文档](<../../../tools/chart-editor-core/Documents/PackageRepository.cs#L8-L30>)没有留下磁盘基线；[保存快照](<../../../tools/chart-editor-core/Documents/EditorDocumentSession.cs#L84-L126>)的 `ChangeVersion` 只对本会话有效。[写包器](<../../../shared/Chart/V2/V2PackageWriter.cs#L79-L99>)虽然重新读了磁盘包头，却用它识别[待删除的旧谱和媒体](<../../../shared/Chart/V2/V2PackageWriter.cs#L385-L424>)，没有用来检测外部修改。因此 A 如果新增了差分，风险也不止于一个标题。

**修复及验收：** 打开和最近一次保存时记录受管文件的指纹；在同包写者互斥的提交点再比较。冲突保留内存草稿，提供重新打开或另存，不能静默覆盖。测试必须用两个独立会话；只测试保存中继续编辑并不能覆盖此例。

### E2 · P1 · 删除差分、保存、再撤销：谱回来了，独占录音没回来【实测】

在已经落盘的双差分包中给 B 独占一个音频文件。删除 B 后原地保存，音频消失且 `CanUndo` 仍为真；撤销恢复了 B 的音频路径，却没有恢复文件，再保存得到 `/charts/1/audio` 缺文件错误。[删除命令](<../../../tools/chart-editor-core/Commands/ChartCommands.cs#L96-L115>)保留的是文档对象，[资源清理](<../../../shared/Chart/V2/V2PackageWriter.cs#L400-L424>)只认当前包里还有没有引用，[预览解析](<../../../tools/chart-editor-core/Documents/EditorDocumentSession.cs#L138-L146>)又要求文件存在。

这不是要求“换录音”进入撤销历史。换媒体不撤销是[已定规则](<../../dyna-maker-uv.md#L28-L32>)；这里撤销的是本来就支持撤销的**差分删除**。让撤销历史持有独占媒体的临时副本或引用，历史释放后再回收。验收：没有外部源文件时，删→存→撤→存→重开，音频哈希不变；共享录音不得被重复移走。

### E3 · P1 · 合法的谱文件改名，能覆盖包里不属于编辑器的文件【实测】

包里预先放一个未声明为谱面的作者笔记 JSON，再把当前差分的文件名改为这个名字。保存成功；原笔记内容消失，该文件现在能解码为谱面。[设置表单](<../../../editor/shell/PackageSettingsDialog.axaml.cs#L78-L91>)允许改路径，[改名校验](<../../../tools/chart-editor-core/Commands/ChartCommands.cs#L213-L229>)检查差分元数据；[写入暂存包](<../../../shared/Chart/V2/V2PackageWriter.cs#L224-L232>)却直接截断目标，随后验证的是**覆盖后的有效新谱**。安全相对路径和合法 JSON 都不能证明编辑器拥有原文件。

**修复及验收：** 在 writer 而不只在表单建立路径归属：包头、声明的差分、受管媒体、其他文件。对未经授权的占用拒绝改名，保留可另选文件名的草稿。将“目标笔记、封面或附件不变；合法新名可保存”列入回归。

### E4 · P1 · 原地保存能回滚普通异常，不能保证崩溃后还有一整代可读的包【静态】

[原地发布](<../../../shared/Chart/V2/V2PackageWriter.cs#L235-L288>)逐文件先移到随机备份名，再移入新文件，撤销顺序只存在进程内列表里。中途终止时，`catch` 不会运行；同时读取的另一个进程也可能看到中间态。反过来，[提交完成后清理失败](<../../../shared/Chart/V2/V2PackageWriter.cs#L291-L318>)会抛异常，[会话](<../../../tools/chart-editor-core/Documents/EditorDocumentSession.cs#L77-L82>)就不会确认保存，尽管磁盘已是新版本。磁盘上可能还有备份，不能据此承诺自动恢复，也不能说断电一定全丢。

**修复及验收：** 定义唯一提交点、可恢复的操作清单，以及“未提交／已提交但清理待办”两个返回结果。可采用版本目录与原子指针，或保持现有目录格式并用持久化日志恢复。对每个提交边界用隔离子进程中断；下次打开必须辨认旧代或新代，不能把混合文件静默当成成功，也不能因清理失败鼓励重复保存。现有[生命周期测试说明](<../../verification.md#谱包保存读取专项复验>)已经明确不测断电。

### E5 · P2 · “另存为”接受源包的空子目录，暂存目录会落进复制源【静态】

[目标检查](<../../../shared/Chart/V2/V2PackageWriter.cs#L443-L460>)只分同目录与不存在/为空；[复制](<../../../shared/Chart/V2/V2PackageWriter.cs#L620-L634>)先建目标旁的 staging，再递归枚举源树并在 staging 重建。若目标在原包内，枚举就可能不断遇到自己新建的子树，直至 I/O 失败。这不涉及断电，也不是已修复的尾分隔符问题。应在首次创建目录前按规范化路径组件拒绝此关系；测试直属及深层子目录在**零写入**时失败，同目录保存及相邻目录另存照常。此次没有执行自复制。

### E6 · P2 · 作品“可继续编辑”和“可作为谱包发布”共用一条保存通道【已知设计风险】

新加的空差分允许预览，但只要其中一张未达到 strict 规则，整个文档都不能写包，即使其他差分已经有值得保留的修改。[舞台发送快照](<../../../editor/shell/MainWindow.axaml.cs#L614-L626>)允许没有计分音符；[writer](<../../../shared/Chart/V2/V2PackageWriter.cs#L143-L162>)逐差分强校验。[制谱器说明](<../../dyna-maker-uv.md#L134-L140>)已记录没有独立工作草稿。这是作者遇到崩溃时能否找回劳动的问题，不是“放宽空谱规则”的理由。建议让恢复草稿能保存未完成状态及媒体引用，与游戏/商店永不枚举的发布目录分开。验收：一张空谱加一张有效谱，重启后可续编，但仍不能作为 strict 包交付。

### E7 · P1 · 舞台的旧编辑动作，可能改到 Shell 刚切换的新差分【静态】

舞台给时钟和部分按键带版本，但[放置、选区、移动、调宽等事件](<../../../editor/scripts/stage/EditorStageIpc.cs#L79-L152>)的[通用信封](<../../../editor/scripts/stage/EditorStageIpc.cs#L200-L216>)只有模态窗口代号。事件[异步进入 UI 队列](<../../../editor/shell/StageFrameDispatch.cs#L13-L27>)；[Shell 编辑入口](<../../../editor/shell/MainWindow.axaml.cs#L410-L456>)使用派发时的 `CurrentDocument`。普通[切换差分](<../../../editor/shell/MainWindow.axaml.cs#L597-L637>)不是模态开关。若 A 的放置动作在切到 B 后才派发，B 可被添音符；若两谱恰有同名 Note，陈旧的编辑更难察觉。已有的[模态屏障](<../../../editor/shell/Dialogs/WorkbenchModalHost.cs#L105-L113>)和时钟版本没有覆盖这个方向。

**修复及验收：** Shell 是文档的唯一写者。每条文档动作携带舞台会话、差分身份和加载代号；需要几何前提的动作再携带基线版本。Shell 一开始切换就拒绝旧目标，不因同一差分发生无关修改而一概丢输入。可不用 HWND 先测试：把 A 的动作排队，切 B，再派发；B 的内容和撤销栈必须都不变。

### E8 · P2 · 改差分 ID 能让已经可用的 Storyboard 悄悄失去绑定【实测】

用最小合法本地脚本绑定 `hard`，预检为 `Valid`。在文档核心把差分改名为 `renamed` 后保存，脚本仍在；新差分为 `NotBound`，预检整体仍成功，仅有 `UVSB104` 警告。[改名动作](<../../../tools/chart-editor-core/Commands/ChartCommands.cs#L191-L223>)处理差分自身；[游戏按精确 ID 查附件](<../../../client/scripts/game/gameplay/GameplayStoryboardLoader.cs#L9-L22>)；[预检对孤立绑定报警、无绑定跳过](<../../../shared/Storyboard/StoryboardValidation.cs#L100-L130>)，各自都按自己的合同做事。

DynaMaker 不需要因此接管演出制作。先在改名/删除时识别已有绑定并提示；如果支持改绑，就把变更与谱面放在同一保存事务内，复制差分是否共享演出另行确认。验收：绑定不会在作者无确认时消失，且不改变 Gameplay Digest 或 Public/商店准入。

### E9 · P2 · 负音频偏移下，播放中回到谱头可能留着旧声音【静态】

[格式允许](<../../chart-format-v2.md#L294-L303>)小节 0 在录音开头之前。舞台正在播放时若定位到这个负秒数，[Seek](<../../../editor/scripts/stage/EditorPreviewController.cs#L311-L328>)只在新位置非负时才停止并重启旧流；[逐帧过零](<../../../editor/scripts/stage/EditorPreviewController.cs#L90-L103>)只在播放器已停时启动。结果可能是画面从谱头开始，耳机仍播跳转前的段落。应让跳转先撤销旧传输，负秒为明确的静音预备段，过零只启动一次。用带可辨认声标的合成音验证负秒回跳、正秒回跳、暂停和变速；不是要求修改当前游玩校准公式。

## G · 游戏：一次成绩到底代表什么

### G1 · P1 · “本局使用过定位”没有从传输层传到成绩层【静态】

[游玩输入](<../../../client/scripts/game/gameplay/GameplayMain.Input.cs#L53-L72>)里的局中调试定位直接改变播放位置，没有把事实记在本局；[起播定位](<../../../client/scripts/game/GameplayMain.cs#L202-L215>)另有自己的入口。[结算](<../../../client/scripts/game/gameplay/GameplayMain.Presentation.cs#L193-L223>)却以“起播秒数是否大于零”作为 `usedSeek`，本机 BEST 入口只排 Auto；[上传构造](<../../../client/scripts/game/gameplay/GameplayOnlineRun.cs#L35-L48>)完全依赖这个判断。于是从零开局、途中发生定位、最后满足其他条件的局，可能按普通完成局上报。它与[明确不上传 seek 局的约定](<../../network-services-phase1.md#L30-L35>)冲突；服务器拒绝**已经标记**的定位局，不能弥补客户端漏记。非 Auto 的开发验证局也可能动到本机 BEST。

**修复及验收：** 开局创建不可逆的 `RunEligibility` 状态；所有非正常定位/验证入口共同标记。Public 关闭开发入口；本机 BEST 与云成绩分别显式决定资格，保留两者的有意差异。验证正常局、Auto、验证、起播定位、局中定位和重开的本机/云端矩阵。这里不要求反作弊，更不声称服务器已收到过错误成绩。

### G2 · P1 · 谱末等待结束，不代表最后的判定已经结清【静态】

[帧循环](<../../../client/scripts/game/GameplayMain.cs#L289-L305>)用校准后的音频时间推进判定；若音频先结束、读数停住，[结束锁存](<../../../client/scripts/game/gameplay/GameplayEndCondition.cs#L43-L66>)却可独自靠真实帧间隔继续前进，[随后直接结算](<../../../client/scripts/game/GameplayMain.cs#L333-L338>)。靠近音频尾部的一颗未打 Tap，其 Miss 要等判定窗过期才落账，见[判定条件](<../../../client/scripts/game/gameplay/GameplayMain.Judgement.cs#L184-L200>)。合法谱甚至可以使用 50 ms 编码容差；负校准或最后一次采样偏早也会放大两条时间的差距。这样可能得到“已完成”，而各判定计数之和仍小于应计数。现有[冻结时钟测试](<../../../tools/core-tests/Gameplay/GameplayEndConditionTests.cs#L25-L59>)证明不死锁，没有连上判定计划检查这一点。

**修复及验收：** 保留“音频结束、谱末 +2 秒取晚”和帧内既有判定顺序；在正常结果前加入终止结清合同。只推进允许的收尾逻辑，不让 Storyboard 延长歌曲，不凭空奖励命中。冻结末帧时分别放 Tap、短 Hold、Mixer；正常结果须无未决主判定，计数与计划相等；BLEED 失败另走原规则。对应的[冻结谱面合同](<../../chart-format-v2.md#L333-L338>)明确要求这一点。

### G3 · P1 · 磁盘内容、成绩摘要和真正播放的音频可能不是同一版【静态】

对真实文件，[shared 从磁盘读取音频计算身份](<../../../shared/Chart/V2/Integration.cs#L100-L112>)；游戏接着[用 Godot 探测音频与时长](<../../../client/scripts/game/charts/V2Integration.cs#L47-L78>)，但[音频缓存只以路径命中](<../../../client/scripts/game/common/Res.cs#L35-L75>)。[重扫曲库](<../../../client/scripts/game/session/GameSession.cs#L40-L52>)会清谱面预加载，不会清该音频缓存。若用户在游戏运行中原路径替换了录音，重新加载时就可能按新字节算 Digest，却试听、验证时长或播放旧流。编辑器有独立的同类问题：即使显式重新打开了同一包，[舞台也只在路径改变时重载音频](<../../../editor/scripts/stage/EditorPreviewController.cs#L239-L256>)。这不是 `res://` 的缺陷；[PCK 分支的空音频摘要](<../../../client/scripts/game/charts/V2Integration.cs#L81-L106>)是明确隔离的开发合同，不应改成读操作系统路径。

**修复及验收：** 让一次加载得到包含媒体版本/指纹的快照，Digest、时长和流引用绑定到该快照；重开与文件替换更换媒体身份，未变的同录音差分继续复用。测试同一路径 20 秒录音换为 40 秒后重扫/重开：听到的内容、时长、摘要都更新；切换共享录音的差分不会重复解码。

### G4 · P2 · 新纪录只成功写进了内存，也会显示为 NEW RECORD【静态】

[结算先更新内存，再在刷新 BEST 时安排保存](<../../../client/scripts/game/gameplay/GameplayMain.Presentation.cs#L193-L211>)；[写盘失败](<../../../client/scripts/game/session/ScoreStore.cs#L50-L61>)只有警告，没有待写状态或重试。若磁盘暂时不可写，此后没再破纪录便退出，重启后新纪录可能消失。[现有原子写盘](<../../../shared/IO/SettingsFilePersistence.cs#L23-L35>)保护旧文件，不等于新记录落盘。让成绩库拥有 dirty/已确认版本，在安全生命周期点重试，并区分“破纪录”与“未能保存”。验收：注入一次写失败，恢复后不必再次破纪录也能重启读回，云上传仍只尝试一次。

## X · 格式、负载与实时性

### X1 · P1 · 限制了谱包字节数，没有在展开之前限制它会生成多少判定【静态】

[格式校验](<../../../shared/Chart/V2/Validation.cs#L110-L117>)已经用大整数累计主判定数，却只检查是否为零；[核对时长](<../../../shared/Chart/V2/Validation.cs#L461-L500>)还会逐个枚举 Mixer 的派生刻点。进入游戏时，[构造判定计划](<../../../shared/Judge/JudgeEngine.cs#L714-L735>)又为每个刻点分配对象，为每条 Mixer 重新扫描源 Note。服务端的[谱包审核](<../../../server/Catalog/PackageInspector.cs#L20-L29>)也使用同一模型；[发布流程](<../../../server/Catalog/CatalogService.cs#L63-L83>)同一实例一次只容许一个发布。一个时间尺度录错的小谱包，就可能让客户端准备曲目或管理端发布长时间不返回；文件大小、解码器超时、整数类型上限都代替不了**将要执行多少工作**的预算。这里没有构造极端输入或对服务压测。

**修复及验收：** 保留精确有理数和冻结格式。对可播放/可发布的内容分别规定资源预算，在枚举和分配之前使用[现成的精确计数](<../../../shared/Chart/V2/Evaluation.cs#L797-L815>)判断；单调区间尽量只验证端点，长任务接受取消。用刻意调小的测试预算即可验证：超限不进入展开，取消释放发布席位，既有正常谱的 Digest、主判定数和顺序不变。

### X2 · P2 · 编辑器的“增量更新”保住了播放头，却没有减少对整首歌的工作【静态；未测帧率】

改单颗 Note，[Shell 仍编码全谱](<../../../editor/shell/MainWindow.axaml.cs#L614-L637>)，再[同步写入并刷新子进程管道](<../../../editor/shell/GodotStageService.cs#L72-L103>)。舞台[逐条排队、逐帧一直取到队列为空](<../../../editor/scripts/stage/EditorStageIpc.cs#L12-L49>)；[应用新图](<../../../editor/scripts/stage/EditorStagePreview.cs#L189-L208>)会让[静态绘制层](<../../../presentation/game/GameplayStageRenderer.cs#L160-L203>)释放并重建全谱 Note 和路径段节点。播放时只是[隐藏静态层](<../../../editor/scripts/stage/EditorStagePreview.cs#L273-L278>)。长谱上，一次编辑的花费取决于整首歌，而不是一处改动或当前视窗；子进程忙时还可能拖住 Shell 输入。不能由此声称已有具体掉帧率。

**修复及验收：** 先量相同视口下 1k、10k、50k Note 的单次编辑延迟、管道等待、创建/销毁节点数。保留跨屏选区与完整文档索引，只按可见区维护几何；允许同代未消费的**显示快照**合并，不重排编辑动作、切谱或播放边界。长 Hold 中部入窗不能被漏画。

### X3 · P2 · 日常操作的开销仍随历史内容总量增长【静态；容量验收未做】

| 路径 | 成本与验收办法 |
| --- | --- |
| 每一帧游玩 | [开局保存全曲持续音符状态](<../../../client/scripts/game/GameplayMain.cs#L172-L189>)；[推进](<../../../client/scripts/game/gameplay/GameplayMain.Sustain.cs#L57-L75>)与[Mixer 收尾](<../../../client/scripts/game/gameplay/GameplayMain.Sustain.cs#L111-L121>)每帧各扫一遍；某些断 Hold 还把全判定表传入批处理。已有输入游标应保留。固定同屏活动条数，增加远处或已结束的长条，比较每帧访问数；再决定按活跃集合/头 ID 建索引，比较改造前后的判定轨迹而不只比 FPS。 |
| 曲库与商店 | [扫描整个本地库](<../../../client/scripts/game/charts/ChartCatalog.cs#L11-L37>)并逐个读收据、包头；[商店获取安装清单](<../../../client/scripts/ui/store/StoreScreen.cs#L42-L72>)也在 UI 路径。另有[缩略图队列](<../../../client/scripts/ui/store/StoreThumbnails.cs#L14-L40>)虽限制两个请求，却为 96×96 缩图取得完整封面，在主线程建原尺寸纹理、读回并缩放。按库大小测打开/返回/安装完成的尾延迟；用带版本的索引更新安装变动，缩略图直解到目标或由服务器提供审核过的小图。 |
| 音频内存 | [缓存上限是四个对象](<../../../client/scripts/game/common/Res.cs#L11-L20>)，不是总字节；[文件哈希](<../../../shared/Chart/V2/Integration.cs#L100-L112>)与[原始音频解码](<../../../presentation/audio/GodotRawAudioLoader.cs#L25-L51>)另有缓冲。对大录音切曲时，同时计压缩字节、PCM 与原生流，区分常驻和峰值；在不改摘要定义的前提下流式哈希、按字节和生命周期回收。不把现有单文件上限误称为全应用预算。 |

这三条是给将来的容量验收提供可测指标，不推翻 Windows 已通过的日常工作流，也不重启用户暂缓的低端设备专项。

### X4 · P2 · 可选演出在首帧前仍有一段绕过等待预算的同步工作【静态】

[开局先准备演出，稍后才给纹理预热 750 ms](<../../../client/scripts/game/GameplayMain.cs#L202-L205>)（[计时起点](<../../../client/scripts/game/GameplayMain.cs#L245-L253>)）。[挂载过程](<../../../client/scripts/game/gameplay/GameplayStoryboardSession.cs#L30-L49>)同步读入后才判渲染器兼容性；其中包括[读脚本、扫 PNG 头及视频预检](<../../../shared/Storyboard/StoryboardAttachment.cs#L105-L154>)和[编译轨道、构造驻留计划](<../../../shared/Storyboard/StoryboardAttachment.cs#L190-L197>)。因此 750 ms 不是“按下开始到能播放”的上限。不应把故障均归于 GPU 或 FFmpeg，错误附件最终回落也不能退还已经花在主线程的时间。

**修复及验收：** 先检查是否能显示；纯 CPU/I/O 预检移到可取消、可按包版本缓存的准备阶段；Godot/GPU 对象仍由正确线程提交。分开记录读取、编译、GPU 预热和首个音频时刻，做慢盘与切曲取消测试。现行严格本地 Editor/Internal 范围、按预算回落及[已记录的 Windows 原型结果](<../../verification.md#2026-11-28--storyboard-windows-本地-mp4>)都应保留，不据此外推移动端或商店。

## N · 联网：合同、安装与恢复

### N1 · P1 · 服务端允许上架的内容，客户端可能连所在的那一页都打不开【静态】

[发布预检](<../../../server/Catalog/PackageInspector.cs#L30-L58>)接收严格谱包的差分、署名；[列表](<../../../server/Catalog/CatalogService.cs#L21-L34>)一次返回最多 50 条，带完整展示信息。客户端则对[单项](<../../../client/scripts/network/CatalogProtocol.cs#L24-L39>)限制 128 张差分、每张最多 64 个署名，并对[整页](<../../../client/scripts/network/CatalogTransport.cs#L16-L39>)限定 1 MiB，任一条不合格即整页失败。有两个不同问题：一条合法谱包可能不合商店合同；即使每条单独合规，加在一起也可能传不完。一个发布因此会拖累邻项。

**修复及验收：** 保留客户端防护；把**商店**上限和序列化预算用在预检、发布和消费三处，不修改 strict v2。列表采用小摘要，详情按需取，按字节截页必须给出能继续前进的游标。验证单项边界与合计边界，普通相邻曲目仍可浏览。

### N2 · P1 · 收据能证明曾安装，不能证明现在还能玩，也不能证明未安装【静态；现有测试证实识别口径】

[安装清单](<../../../client/scripts/network/CatalogInstaller.cs#L30-L61>)接受合法收据加一个空包目录；[现有阳性夹具](<../../../tools/server-tests/StoreClientTests.cs#L45-L58>)正是这样。缺包头时[曲库会跳过](<../../../client/scripts/game/charts/ChartCatalog.cs#L30-L37>)，但商店认为已安装，[跳转找不到就返回](<../../../client/scripts/ui/store/StoreScreen.cs#L97-L111>)，而[安装入口](<../../../client/scripts/network/CatalogInstaller.cs#L73-L79>)又因“已存在”跳过。反方向上，扫描遇 I/O 错误返回部分结果时，不能用“这次没看到”证明允许创建另一个安装 ID。首次安装本身有[暂存、检查和原子改名](<../../../client/scripts/network/CatalogInstaller.cs#L83-L109>)，不要拆掉这一层。

**修复及验收：** 安装状态分健康、损坏、缺失、无法判断；浏览可降级，写操作不能把未知当缺失。允许按原来源＋原 release 定向修复。验证空目录、缺引用和暂时不可读后，都不会假报成功或重复安装；同名别服内容和设备 BEST 不受影响。这不是要求做版本更新或卸载。

### N3 · P2 · 服务器名单读失败后，正常的重新确认能永久换掉来源身份【静态】

[OnlineSession](<../../../client/scripts/game/session/OnlineSession.cs#L39-L85>)在实际读取前设置“已载入”。遇到损坏、暂时读失败或超限时当作空名单，不再尝试；[正常确认](<../../../client/scripts/ui/online/OnlineServerPicker.cs#L64-L69>)可写回新条目和新 GUID。收据与成绩用的是[本机条目 ID、规范地址、实例 ID](<../../../client/scripts/network/CatalogProtocol.cs#L1-L12>)的联合身份；所以账号重新登录同一服务，旧谱仍在本机，却可能失去[同源上传资格](<../../../client/scripts/game/gameplay/GameplayOnlineRun.cs#L23-L32>)。这是身份表，不是可随时重置的偏好。

首次确实不存在才可新建；读取失败应保留旧文件、允许重试或从备份恢复，并阻止无提示覆盖。用两个来源、多条收据及一次瞬时 I/O 失败验证，不能按名字或单独的实例 ID 自动跨地址合并。

### N4 · P2 · 下架与两次交叠的上传，可能让一条已经保存的成绩收到永久拒绝【静态；真实 PG 未复现】

[记录服务](<../../../server/Records/RecordService.cs#L42-L70>)先查账号＋`playId`，再用另一条语句查版本是否仍可接纳；第二步不可用时没有再查已有记录。如果第一次读取时另一个相同请求尚未提交，随后该请求提交、版本随即下架，则本请求可能返回 422。[客户端](<../../../client/scripts/network/PlayUpload.cs#L39-L54>)将这类结果当永久失败。数据库唯一约束仍能防止重复写入，问题是回执与事实矛盾。已有测试[分别覆盖并发和已下架重试](<../../../tools/server-tests/CatalogTests.cs#L137-L157>)，未固定这三者的交叠顺序。

按账号＋局 ID 决定唯一接纳结果，或在不可接纳时复核已存记录。用受控数据库事务验证：已存同内容 200、已存异内容 409、真正的新局 422，库中仍只有一行。

### N5 · P2 · 个人成绩上传借用了曲库能力合同【静态；影响分项启停的自部署】

[开局与上传](<../../../client/scripts/game/gameplay/GameplayOnlineRun.cs#L24-L54>)检查个人记录合同号，却从[曲库访问入口](<../../../client/scripts/network/AccountConnection.cs#L34-L44>)取得凭据，不检查成绩能力是否开启。对分项启停的可信服务，可能“关闭成绩仍发送”“只关闭曲库反而不上传”。[内置实现](<../../../server/Hosting/ServerApplication.cs#L106-L115>)目前同步开关，不能说它已出现上述症状。让每种操作独立检查对应能力和合同，继续沿用单局绑定的来源、账号和令牌约束；测四种开关组合以及重登录后不跨账号重试。

### N6 · P2／有真实曲库后为上线门槛 · 数据库与文件卷不是同一个恢复单位【发布条件】

[发布事务](<../../../server/Catalog/CatalogService.cs#L83-L117>)先落 ZIP/封面后提交数据库，提交结果不明确时保留文件，这个选择是正确的；但进程中止可留下孤儿，两卷不同时间点恢复也可能出现“发布行存在，实物缺失”。[就绪检查](<../../../server/Hosting/ServerApplication.cs#L86-L115>)只证业务库可用，[下载](<../../../server/Catalog/CatalogService.cs#L131-L148>)才核对文件内容。这与[API 对开发部署的声明](<../../../server/API.md#L49-L55>)一致，不能让运营人员把绿色 readiness 当成曲库完整性证明。

第一步是**只读对账**：按 release 列出缺件、错误哈希、未登记文件和暂存；再建立成套备份、恢复清单、权限与容量监测，演练错点及一致快照。不要默认删除孤儿，也不要在每次健康请求上全库哈希。公网前另验 TLS、最小 DB 权限、按来源限额和下载/存储配额；不必先拆分数据库或服务。

## R · 分发、依赖与验证门槛

### R1 · P1／对外分发前 · clean-room 规则尚未覆盖每个可导出渠道【静态；无已泄漏证据】

[Android Public](<../../../client/export_presets.cfg#L7-L17>)有显式资源白名单和 testdata 排除，是正确路径。但[可运行预设清单](<../../../client/export_presets.cfg#L1-L5>)还把名称中性的 iOS 配置列为入口；[该配置](<../../../client/export_presets.cfg#L468-L477>)选择 `all_resources`、无排除，也不标 Internal。导出工作树内若有受控测试资源，不在运行时枚举它们**不等于没有打进包里**。此外，[APK 检查器](<../../../tools/release/check_apk.py#L422-L430>)只要求目标渠道位存在，未拒绝 Public 和 Internal 位同时存在；[客户端](<../../../client/scripts/game/charts/ChartCatalog.cs#L5-L17>)见 Internal 位就开放开发能力。[源码测试](<../../../tools/release/tests/test_release_contract.py#L78-L86>)要求账号/商店场景，[成品必需项](<../../../release/apk-policy.json#L45-L69>)却没有同样要求两者。几项防线各自存在，规则没有闭合。

**修复及验收：** 所有可导出渠道显式分类，未分类默认不可分发；尚无清洁打包流程的预设禁用或明确限内测。不要求现在交付 iOS。Public 成品断言渠道位互斥、可达的动态场景齐全、无禁用来源及其派生产物；从干净检出核验最终产物。此次没有出包或检查任何现存 APK/iOS 产物，因此不作泄漏认定。

### R2 · P1／扩大桌面分发前 · 固定测试包内置的 .NET 9 舞台已过上游支持期【配置＋官方生命周期】

[桌面测试基线](<../../verification.md#L14-L21>)的 Shell 为 .NET 10，舞台是**自包含** .NET 9；[固定配置](<../../../tools/editor-release/test-profile.json#L2-L10>)明确钉住舞台运行时 `9.0.18`。按[微软官方生命周期表](https://learn.microsoft.com/en-us/lifecycle/products/microsoft-net-and-net-core)，.NET 9 已于 2026-11-10 结束支持。`RollForward` 或测试机装有较新 .NET 不能更新已经分发的自包含舞台。这是补丁供应问题，不是声称该包存在某个已利用漏洞；[游戏的 net9.0 目标](<../../../client/DynamiteUniverse.csproj#L1-L14>)本身也不能证明每个移动成品的实际运行时版本。

保持 11 月 12 日基线可追溯，不覆盖旧证据。为**下一份候选**先验证 Godot SDK、导出模板、裁剪与受支持运行时的组合，生成运行时物料清单和升级节奏；实际包中查版本，并在没有系统 .NET 的干净机器验启动、IPC、声音及卸载。

### R3 · P2／公开运营前 · 结构通过、源码通过、真实发行通过是三套证据【发布条件】

- [结构检查](<../../../tools/architecture/check.py#L15-L39>)核对策略里**列出**的项目/引用，[源码边界](<../../../tools/architecture/check.py#L45-L65>)用显式规则检查。这对阻止 client 与 editor 反向引用很有用，却发现不了 E1、G1 或 N1。已存在的共享程序集还把[全部 internal](<../../../shared/DynamiteUniverse.Shared.csproj#L9-L14>)开放给客户端和 SDK。下次边界变动时应给具体接口和合同测试，不必立刻分裂所有程序集。新生产项目须显式归类，避免“没列入策略”被误读为已检查。
- [Windows CI](<../../../.github/workflows/product-verification.yml#L35-L44>)运行[非图形脚本](<../../../tools/verify.py#L18-L34>)：构建、纯核心、回环 HTTP、无窗口 Shell、发布工具单测。它不渲染最终游戏，不连接真实 PostgreSQL，也不构建验证最终安装包。Shell 的[同一成品入口](<../../../editor/shell/Program.cs#L10-L22>)还兼任 QA 宿主。建议分层：每次改动跑快测；持久化/协议改动加隔离 PG 与进程间故障测试；候选包用独立宿主检验干净构建、真实窗口、渠道与平台，不把每个重测试塞进每次提交。
- 当前 Windows [固定基线及保留边界](<../../verification.md#L14-L30>)有包名和哈希，但复用了先前导出的 PCK，包未签名，许可/notice、无兼容 .NET 的机器、可复现性等未过发行验收；11 月 27 日的[Windows 日常操作确认](<../../verification.md#2026-11-27-windows-用户验收>)也没提供当日构建 ID。给每个候选绑定源码/资源提交及脏状态、模板、依赖、运行时、授权、产物哈希和各平台验收记录，不能只写“本地通过”。

## 保留的设计与处理顺序

- **保留现行规则所有者。** 谱面精确时间、判定和 Digest 由共用核心掌握，Godot 展示与 Avalonia 外壳各自做适配。不要为上述修复迁移已有成绩身份、重排帧顺序、改固定游玩画布或推翻已验收的离线体验。录制路径已经有[生产者/编码器联动取消](<../../../editor/shell/VideoExport/VideoExportStream.cs#L39-L73>)及[验证后才发布且不覆盖](<../../../editor/shell/VideoExport/VideoExportService.cs#L70-L96>)，适合作为其他边界的参照。
- **保留来源隔离。** 登录令牌只在内存，联网不决定本机 BEST；数据库主键、归档防护和暂存发布都应保留。官网[只检查并发布静态站点目录](<../../../.github/workflows/pages.yml#L24-L35>)；本次未发现应让网站与账号、素材仓或游戏共用部署的理由。Storyboard SDK [运行可信本地作者代码、交付数据](<../../storyboard-sdk-v1.md#L29-L38>)，不是游戏插件加载器；不把尚未接入 Public、商店、正式录制列为缺陷。

| 次序 | 最小交付 | 可以结束这一步的证据 |
| --- | --- | --- |
| 1 · 先保护现有作者 | 制谱核心拥有文件归属、磁盘基线、历史媒体；Shell 拒绝旧差分动作；定义提交与恢复 | 将 E1–E3、E8 的四个小包固化为回归；补旧 IPC、进程中断、另存目标测试。冲突及失败时用户工作仍在。 |
| 2 · 再稳定成绩与内容合同 | 单局统一资格与末尾结清；媒体版本贯通；商店/游戏各有可运行预算 | 等价正常局结果不变，异常局不能当正常局提交；小预算可测超限；发布者发出的每一页客户端都能读，损坏安装可以修复。 |
| 3 · 最后扩大分发 | 运行时升级、渠道互斥、干净成品和数据库/文件成套恢复 | 每个目标渠道都有对应成品与清单；新机、还原演练及真实平台记录可重查。内部候选、公开发行、生产运营三者分别签收。 |

以上是当前可追到代码或实测的主要风险，不是穷举所有缺陷或安全认证。没有为审计修改玩法、格式、服务实现或发布策略。
