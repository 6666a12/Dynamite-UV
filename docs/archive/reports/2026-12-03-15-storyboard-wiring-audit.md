# Storyboard 接线与代码审查

> 归档调研与审查。结论限于文中版本。现行功能见 [IDE 使用说明](<../../../storyboard-ide/README.md>)和[演出运行说明](<../../storyboard-runtime.md>)，后续取舍见[路线总览](<../../storyboard-ide-roadmap.md>)。

<a id="review-20261215"></a>

## 2026-12-15 · 本地演出与作者工具

七项均已修复。复现样例、回归结果和未覆盖范围见[验证记录](<2026-11-27-12-15-storyboard-verification.md#storyboard-review-20261215>)。

| 原问题 | 当前行为 |
| --- | --- |
| 损坏的 GLB 动作名中断预检 | [GLB 读取](<../../../shared/Storyboard/StoryboardStage.cs>)将无效字符串转成带文件、部件和行列的 `UVSB100`，游戏端可按原有挂载失败路径跳过演出 |
| 捕获批量生成异常后仍能交付半成品 | [C++](<../../../tools/storyboard-sdk-cpp/include/storyboard/scene.hpp>)固定跨回调的字符串并记录回调失败。[C#](<../../../tools/storyboard-sdk/Scene/StageBuilder.cs>)也记录负数数量错误。作者捕获异常仍会阻止交付 |
| 别名和跨帧取样重复占用纹理 | [试绘](<../../../tools/storyboard-demo/particles/capture/RenderValidation.cs>)按 PNG 路径与裁片复用纹理，每次绘制后先清命令再释放 |
| 父子变换逐级溢出 | [范围检查](<../../../shared/Storyboard/StoryboardGeometryBounds.cs>)计入缓动超调和各级缩放，超限报 `UVSB054` |
| 长期持有舞台原始字节 | [画布](<../../../presentation/game/storyboard/StoryboardStageDrawing.cs>)仅构造时读取，[游玩会话](<../../../client/scripts/game/gameplay/GameplayStoryboardSession.cs>)与视频预检不保留输入快照 |
| SDK 拒绝大写扩展名 | [素材登记](<../../../tools/storyboard-sdk/Assets.cs>)仅规范化扩展名分派，保留路径拼写 |
| 试绘失败仍返回时长 | [CLI](<../../../tools/storyboard-tool/README.md#exit-codes-and-json>)对无效和未绑定差分统一返回两个空时长 |

---

## 2026-12-03 · 开工前接线基线（历史）

审计基线：2026-12-03，`5827e04` 加当前工作树（包含同日的文字作者工具修复）。范围是本地开发合同，不是单个提交的差异。判断标准是**写得出、查得出、按约定播得出，失败时也有定义的结果**。单独能解析、静态看到一个方法、或 `check-pack` 返回成功都不等于画面验收。具体执行、设备和未测项见[本轮验证](<2026-11-27-12-15-storyboard-verification.md#storyboard-wiring-verification>)。

### 接线矩阵

| 能力 | 写出／输入 → 消费 | 核验依据与边界 |
| --- | --- | --- |
| 本地谱包绑定、未保存文本、差分选择 | [索引、路径及附件准备](<../../../shared/Storyboard/StoryboardAttachment.cs>) → [只读检查／绑定预览](<../../../shared/Storyboard/StoryboardValidation.cs>) → [游戏加载门禁](<../../../client/scripts/game/gameplay/GameplayStoryboardLoader.cs>) | [验证用例](<../../../tools/core-tests/Storyboard/StoryboardValidationTests.cs>)区分未绑定、无效、可编译，覆盖同稿绑定大小写不同的两张谱、不同 BPM／偏移、嵌套素材路径。`CheckSourceText` 不读文件；严格绑定预检读 PNG 头／MP4 元数据，不解码画面。 |
| 可信 C#／C++ 作者、谱面查询与交付 | [托管构建](<../../../tools/storyboard-sdk/StoryboardBuild.cs>)与[原生宿主](<../../../tools/storyboard-sdk-cpp/host>)把两种写出的 UVSB 交给同一预检；素材登记快照后向新目录发布 | [宿主回归](<../../../tools/storyboard-sdk-cpp/tests/check_transport.py>)及[绑定包对等检查](<../../../tools/storyboard-sdk-cpp/examples/run_parity.py>)覆盖有／无谱上下文、精确拍点、计划 Note／随机种子、取消／故障。无谱上下文不能证明跨 BPM 的实际采样；worker 不是第三方代码沙箱。 |
| 普通对象、组、层序、变换／枢轴／翻转、显隐、混合、基础值 | [类型化写出](<../../../tools/storyboard-sdk/Scene>) → [严格解码](<../../../shared/Storyboard/StoryboardDecoder.cs>) → [编译](<../../../shared/Storyboard/StoryboardCompiler.cs>)与[采样](<../../../shared/Storyboard/StoryboardSampler.cs>) → [Godot 画布](<../../../presentation/game/storyboard/StoryboardCanvas.cs>) | [基础用例](<../../../tools/core-tests/Storyboard/StoryboardTests.cs>)与两端样例。组控制子树的空间、显隐、排序和窗口，不是离屏整组淡出。 |
| 媒体／小节时钟、关键帧／区间、内置／自定义缓动、路径 | [拍时钟](<../../../shared/Storyboard/StoryboardBarClock.cs>)、[缓动](<../../../shared/Storyboard/StoryboardEasing.cs>)及[轨道](<../../../shared/Storyboard/StoryboardTrackCurve.cs>) → 共享采样，游戏取未校准媒体秒 | [精度](<../../../tools/core-tests/Storyboard/StoryboardPrecisionTests.cs>)、[区间轨](<../../../tools/core-tests/Storyboard/StoryboardTrackSegmentTests.cs>)、[动画](<../../../tools/core-tests/Storyboard/StoryboardAnimationTests.cs>)检查跨 BPM、跳回、区间接缝和裁口；不声称穷举所有缓动×属性。 |
| 内联片段／复用定义、重复、计划锚点 | [场景作者接口](<../../../tools/storyboard-sdk/Scene/SceneBuilder.cs>) → 局部时间、实例身份、展开预算 → 求值和资源窗口 | [片段用例](<../../../tools/core-tests/Storyboard/StoryboardFragmentTests.cs>)、Fragment 引用和手工展开样片。稳定的复用实例身份可引用；内联重复的每一轮没有单独可保存的覆写身份。 |
| PNG／裁片、规则图集和分数帧序列、相位、循环／末帧保持 | [网格助手](<../../../tools/storyboard-sdk/Scene/GridSequenceBuilder.cs>) → [帧时钟](<../../../shared/Storyboard/StoryboardSequenceTiming.cs>) → [使用窗口](<../../../shared/Storyboard/StoryboardUsageBuilder.cs>)／[驻留](<../../../client/scripts/game/gameplay/StoryboardTextureStore.cs>) → 普通或相邻合批绘制 | [序列边界](<../../../tools/core-tests/Storyboard/StoryboardSequencePhaseTests.cs>)、[纹理用量](<../../../tools/core-tests/Storyboard/StoryboardUsageTests.cs>)与播放样例。PNG 物理裁片和使用区间均按选中图像求出；预算估算不是实测显存。 |
| 形状、渐变、旋转／嵌套／动画裁切 | 矩形、椭圆、线性渐变与 clip-rect → 共享变换、裁切快照 → [几何](<../../../presentation/game/storyboard/StoryboardGeometry.cs>)和[渐变页](<../../../presentation/game/storyboard/StoryboardGradientPage.cs>) | Motion 两差分预检；采样断言与图形回归分开。有限多边形／渐变纹理不是解析几何，也不是跨 GPU 固定像素合同。 |
| 粒子发射、模板／死亡分支、力场、外观／辉光 | 作者的 emitter、场与模板 → [有界图](<../../../shared/Storyboard/StoryboardParticleGraph.cs>)、[出生与寿命](<../../../shared/Storyboard/StoryboardEmitter.cs>) → 共享 draw／PNG 窗／演出终点 → Godot 粒子与普通图形同层排序 | [发射器](<../../../tools/core-tests/Storyboard/StoryboardEmitterTests.cs>)、[公式](<../../../tools/core-tests/Storyboard/StoryboardParticleFormulaTests.cs>)、[图与毫秒边界](<../../../tools/core-tests/Storyboard/StoryboardParticleGraphTests.cs>)。固定毫秒的后代与倒跳可复验，不把随机寿命都承诺为有理数精度。 |
| 六个原生 HUD 目标 | 作者 HUD 对象／颜色和透明度 → [共享 HUD 窗口](<../../../shared/Storyboard/StoryboardHud.cs>) → [游戏 HUD 适配](<../../../client/scripts/game/gameplay/GameplayStoryboardHud.cs>) → 退出／禁用时恢复原生状态 | [HUD 回归](<../../../tools/core-tests/Storyboard/StoryboardHudTests.cs>)、[原生节点用例](<../../../client/scripts/game/verification/GameplayHudVerification.cs>)。只作用于统计、血条、三条判定线和难度标签；禁用 HUD 覆盖不等于关闭背景。 |
| Windows 本地单轨视频 | video-asset／video、裁入和起止 → [MP4 元数据](<../../../shared/Storyboard/StoryboardMp4Probe.cs>)、[帧选择](<../../../shared/Storyboard/StoryboardVideo.cs>) → 游戏视频播放与恢复 | [视频合同](<../../../tools/core-tests/Storyboard/StoryboardVideoContractTests.cs>)覆盖 trim、帧格、坏资产和尾奏。严格作者预检拒绝坏媒体；播放端按合同可只跳过坏视频。只读预览返回准备好的 clip，不启动解码器；不能推断每种系统解码器可用。 |
| 离线富文本与素材 | [字体整形、材质及图层烘焙](<../../../tools/storyboard-text/README.md>) → PNG＋作者交接 → [托管放置](<../../../tools/storyboard-text/BakedText.cs>)／[原生放置](<../../../tools/storyboard-sdk-cpp/include/storyboard/text.hpp>) → 普通组、精灵和轨道 | [四个实际生成样片](<../../../tools/storyboard-sdk-demo/check_authoring.py>)与[正文／跨目录双端回归](<../../../tools/storyboard-sdk-cpp/tests/check_text_parity.py>)。输入字体、绘制配方不进游戏；C++ 消费烘焙结果，不是第二套排版或可逆文字工程。 |
| 播放生命周期、开关、内存压力和尾奏 | [会话](<../../../client/scripts/game/gameplay/GameplayStoryboardSession.cs>)协调首帧、跳转、暂停、纹理／视频准备、回退及离场；游戏仍拥有判定、成绩和结算 | 画面、HUD、视频三条生命周期不等同。Full 且获准的本地谱才尝试挂载；Reduced／Off 不读附件。背景 Dim 是独立玩家设置。录音结束不等于演出结束；纯背景附件没有对象尾奏也可显示到录音结束。 |
| 谱包维护、录制和发布 | [DynaMaker 绑定维护](<../../../tools/chart-editor-core/Documents/EditorStoryboardBindings.cs>) → [写包事务](<../../../shared/Chart/V2/V2WriterPlan.cs>)；[录制快照](<../../../tools/chart-editor-core/Documents/EditorExportSnapshot.cs>)和[商店清单](<../../../server/Catalog/PackageInspector.cs>)各守自己的范围 | 改名／删除维护已知绑定、复制不继承。已测同改／异改、保存中断与恢复；制谱器不是演出作者。正式录制快照排除附件；Public／商店安装包不获得本地开发播放资格。 |

### 当时的实证修复

| 原症状 | 修复与防回归 |
| --- | --- |
| 源稿检查让 `.jpg` 图片声明通过，放进包却必然失败；同一资源路径还可同时声明为文件／目录。 | 源稿与包预检共用纯路径合同，跨 PNG／MP4 检查拼写及文件角色；未保存文本不需要读盘就能定位问题。保留同一文件的合法别名与 Unicode 文件名。 |
| 工作台只能拿到 `CheckPack` 状态。要播放一张已保存的谱，调用方不得不自己重读索引、裁片、视频和 BPM。 | 新增 `StoryboardValidation.OpenBoundPreview(packDirectory, exactChartId)`：直接返回这次严格预检使用的 sampler、时间轴、音频、素材根、视频帧选择和作者／显示终点。无绑定不报错但不返回预览；坏资源不返回半成品。CLI 也区分录音和演出尾奏。 |
| 原生作者在裁片未使用时能静默通过非法 ID；含大量制表符的合法缓动表达式却被拒绝。部分 KDL 错误没有所属对象，补充平面的不可见格式字符也未被正确识别。 | 两端按 Unicode 标量校验 ID；C++ 写出正确的短转义。对恰好 1,024 与超出一个码元的 token 验证不同结果；词法错误保留 fragment、emitter、粒子模板及视频声明／片段的 ID。 |
| C++ 能直接把烘焙文字放入内联片段／复用定义的正文，C# 无对应入口。 | 托管 `BakedText.Place` 支持 `BodyScope`；不新增游戏指令。双端真实导出后按正文窗口两端采样。 |
| 0 ms 爆发、寿命 1 ms、死亡延迟 8 ms 的子粒子在精确 9 ms 不出现，可能与贴图驻留窗及尾奏相差一个浮点边界。 | 固定毫秒偏移以同一出生原点求值；粒子显示、后代、PNG 窗和尾奏共享边界。媒体／拍时钟及倒跳回归要求在 `[9,27)` ms 可见。 |
| Windows 能打开非小写拼写的索引却不能保存改名；两窗口已完成完全相同的绑定变更仍可能误报冲突。 | 保存沿用实际索引路径；已落盘的相同修改不重复应用，异写不覆盖。事务强杀回归检查 chart、index 和脚本在同一代；没有扩大对未知附件的写权限。 |
| 暂停时回收闲置纹理会清掉仍然有效的整帧绘图命令；首次直绘内置粒子可能在绘制回调中创建纹理。 | 游戏端保留已显示的采样时刻，按需恢复冻结绘图；内置外观在绘制之前准备。验证要求暂停不推进时钟、恢复后的图形与原帧一致，而非只检查节点仍存在。 |

### 当时的开工条件及未接入部分

1. **可开工：只读 Windows 工作台。** 从磁盘选择精确差分，使用 `OpenBoundPreview`，在一条线程上用未校准媒体秒调用 `Sample`，同时读取当次裁切快照、HUD 和视频。用同一画布／帧选择器，不另写轨道插值或毫秒换算。`CheckSourceText` 适合正在编辑的文本，不是草稿已完成绑定／媒体预检的证明。
2. **首版 IDE 先打通代码和预览，再开放专用附件提交。** 按[实施计划](<../../storyboard-ide-implementation.md>)接 C# 优先的代码／AI、采样与诊断；原谱只允许显式更新经预检的演出附件，通用谱面写入 API 不作捷径。手摆标题、关键帧、生成器公开参数和单次覆写不作为首版门槛。后续可视化应由作者文档持有稳定 ID／树／轨道及编辑历史，编译为只读预览或发布产物：[播放文档](<../../../shared/Storyboard/StoryboardDocument.cs#L149-L167>)虽公开素材、裁片、背景和视频，根对象、片段、HUD 声明的解析树仍在内部，逐帧 draw list 也不包含完整对象树、关键帧或源码注释。不要反向扫描播放帧来拼场景树；若需导入手写 UVSB，应单独约定源位置及往返保真。播放生成物不保证能从 PNG 还原可编辑文字、从扁平生成稿反推作者代码，`BuildResult` 也不保证保存失败任务的源码。要开放实际覆盖写，仍需有迟到任务和两个进程异写的回归；本地 C++ 作者入口仍只用于可信输入。
3. **不是缺线、不得默开：** DynaMaker 原生制谱舞台、正式视频导出、商店／Public、移动视频与第三方代码隔离均不属于当前演出合同。将来接录制还需确定媒体快照身份：目前若另一窗口替换已提交的音频／封面，录制请求可能读取新字节，不是与旧会话媒体指纹绑定的快照。本轮不修改通用录制器。
4. **证据边界：** 本次按现有能力族走查并测试了关键正向、错误及交界；不是每个缓动、混合、图形、编码、节奏与设备的笛卡尔积穷举。Windows 固定帧与桌面编译结果不等于移动帧率、所有 GPU／解码器兼容、无障碍光闪审计、可分发或用户验收。
