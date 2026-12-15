# Storyboard 本地演出与资源管理

适用于 Editor／Internal 本地目录包。演出独立于谱面和 Gameplay Digest，暂未接入商店、DynaMaker 正式录制或 Public。查[UVSB 规格](<storyboard-script-spec.md>)、[C# SDK](<storyboard-sdk-v1.md>)、[C++ SDK](<../tools/storyboard-sdk-cpp/README.md>)或[独立 IDE 设计](<storyboard-ide-decisions.md>)。

[Godot 材质与 3D 舞台](<storyboard-stage.md>)已接入本地演出和独立取帧器。进歌时按放置实例加载 GLB 和材质，同一场景内复用模型原型和网格，提交一次离屏预热。显式滤镜组只采集自己的子树。制作端 `validate-render` 使用相同的 Godot 画布。舞台专用资源使用独立上限，尚未计入下方普通图像的流式驻留统计。

## 如何试用

- **Editor/Internal → 设置 → 画面与动效 → Storyboard**，默认开启；Public 无这组设置。关闭、或界面动效设为减弱／关闭时，在读取索引前返回，保留原游戏背景。打击特效设置独立。**演出内存预算**有 128／256 MiB 两档（分别为移动／桌面默认），下局生效；每档最多 128 槽，见[流式驻留](#流式驻留)。
- **演出 3D 画质**在同一页，默认标准。节能以 720p 和 2× MSAA 为基准，标准使用 1080p 和 4× MSAA，高按进歌时窗口可用的 16∶9 像素区和 4× MSAA 采样。该偏好单独保存，下一局生效。它只影响 3D 场景，2D 画布、音符和判定不变。[尺寸换算与上限](<storyboard-stage.md#render-quality>)。
- **允许演出改变游玩界面**默认开启；关掉只锁回原生统计栏、血条、判定线与难度标签，不影响演出背景、图形或视频。它不改变演出总开关及 UI 动效的加载条件。见[六个目标及轨道合同](<storyboard-script-spec.md#25-原生游玩界面覆盖>)。
- **背景压暗（Dim）**在同页提供，Public 也可用。范围 0–100%，默认 50%：0% 不压暗，100% 背景全黑。游戏先合成原生／替换底色、视频和 Storyboard，再叠一层半透明黑色；即使没有演出、关闭演出、减弱／关闭界面动效或回退静态背景，压暗仍生效。音符、判定线、玩法特效和 HUD 不受影响。它不停止演出加载或播放；要减少演出开销，请关闭 Storyboard。旧「演出亮度」的 RGB 数值不迁移。本轮只用固定玩家值，不提供作者压暗轨道，也不在开场或休息段自动调整。以后若开放作者控制，显式值（包括 0%）只在其生效区间暂替玩家值，不叠加、不改设置；与阶段自动调整的关系另定。
- 目前只发现 Editor/Internal 中用户本地的严格 v2 目录谱包，跳过商店安装包和 `res://` 资源。显式绑定放在包内 `storyboard/index.json`，结构为 `{"version":0,"charts":{"精确差分ID":"对应脚本.uvsb"}}`；脚本路径相对 `storyboard/`。图片、视频、着色器及模型路径相对脚本所在目录。用[原创 Prism Relay 生成器](../tools/storyboard-demo/README.md)可重建样片，不需改现有谱。
- DynaMaker 改名或删除差分时会先列出受影响的现有绑定，与差分在同一次显式保存里更新；复制差分不会自动继承演出。它不编辑脚本，不在制谱舞台播放演出，也不把演出带入视频导出。
- 手写或生成脚本后，先用[只读 UVSB 检查器](<../tools/storyboard-tool/README.md>)做 `check`（单文件）或 `check-pack`（按绑定差分检查 PNG／MP4 元数据、Shader 和 GLB 附件与时间线）。通过不等于完整媒体解码或实机验收。
- [Motion Study 样片](../tools/storyboard-demo/README.md#motion-fixture-easing-and-animated-window)另生成一个本地谱包，分别观察跨 BPM 的自定义缓动超调、双层旋转裁切下的开窗与闭合；不改 Prism Relay 原样片或性能基线。
- [Fragment Study 样片](../tools/storyboard-demo/README.md#fragment-fixture-reference-vs-manual-expansion)提供单独的本地谱包。两种差分共用录音和谱面，使用 `fragment`／`clip use` 的版本应与手动展开版同画面；可在变速前后、连续重复边界和两处灯光重合时对照。
- `backdrop mode="keep"` 是默认，演出叠在离子余辉上；`backdrop mode="replace" color="#10131A"` 的不透明底色在索引、脚本、素材头及编译通过后挂载，覆盖整个 1920×1080。预取来不及时保留静态底、不画部分演出；后台发现坏 PNG 则取消演出并恢复原背景。没有 RenderingDevice 的兼容渲染使用原背景。

- [二维粒子发射器](<storyboard-script-spec.md#26-v1-二维粒子发射器>)遵循同一 Storyboard 总开关和完整界面动效条件，绘制后与背景一起压暗。关闭游玩界面覆盖不影响粒子。粒子与普通演出对象一起排序，不新增播放层，也不影响判定。可用 [AFTERLIGHT 独立样片](<../tools/storyboard-demo/particles/README.md>)查看死亡分支、重叠力场、五种内置外观及裁口辉光对照；独立采集不等于游戏内性能或设备验收。

## 实现边界

| 层 | 入口与职责 |
| --- | --- |
| 数据 | [StoryboardDocument](../shared/Storyboard/StoryboardDocument.cs) 读取并严格校验 KDL；[StoryboardCompiler](../shared/Storyboard/StoryboardCompiler.cs) 解析图集尺寸和时间窗；[StoryboardSampler](../shared/Storyboard/StoryboardSampler.cs) 按未校准的媒体秒求任意时刻的绘制状态，无需运行脚本代码。 |
| 资源和局生命周期 | [GameplayStoryboardLoader](<../client/scripts/game/gameplay/GameplayStoryboardLoader.cs>) 判定游戏渠道和本地来源，将绑定与 PNG 头交给[共享预检](<../shared/Storyboard/StoryboardAttachment.cs>)；[纹理调度器](<../client/scripts/game/gameplay/StoryboardTextureStore.cs>)负责窗口、后台解码、主线程提交和退役；[GameplayStoryboardSession](<../client/scripts/game/gameplay/GameplayStoryboardSession.cs>)管理首屏预热、跳转、降级和离场；[SongClock](<../client/scripts/audio/SongClock.cs>)一次读出媒体与判定时刻。 |
| 绘制 | [GameplayStageRenderer](../presentation/game/GameplayStageRenderer.cs) 背景、演出、玩法装饰／Note 分开；[StoryboardCanvas](../presentation/game/storyboard/StoryboardCanvas.cs) 保序合并相邻绘制状态，[StoryboardGeometry](../presentation/game/storyboard/StoryboardGeometry.cs) 将裁切框变换到舞台坐标后裁多边形，不以轴对齐边界凑近似。演出图形不能越过判定线、Note、提示或 HUD。独立的 `hud` 轨道只覆盖六处原生节点的颜色和透明度，由游玩会话采样并在结束或失败时复原；不等待图片或视频就绪，不改变层级。 |

首轮包括组／`clip`／`repeat`、媒体／拍时钟、基础属性轨、加色、图集与序列、矩形／椭圆、线性渐变、祖先矩形裁切以及直线／三次贝塞尔路径。逐场景淘汰不在 1920×1080 内的绘制项。渐变颜色轨和色标先按线性 RGB 求值；首轮交给现有 Godot SDR canvas 混合，不能据此宣称跨渲染器的逐像素线性光合成已冻结。椭圆及渐变分别使用多段几何和纹理查表，边缘不是理想解析曲线。游戏暂停冻结位置。录音先结束时，媒体时钟可继续播到已编排的演出终点；演出到达终点后复原原背景与 HUD。正常结算取演出、录音和谱末 +2 秒中的最晚者，BLEED 失败当帧停止。

片段定义不进入可见场景。只有 `clip use` 放置后，才按各次起点组成运行时窗口，并按放置与重复计入额度。各实例的身份由放置 ID、重复索引和局部对象 ID 组成；同一时刻可见多个放置，也不会共用播放进度。同一次编译里，同一序列与素材绑定只保留一份只读帧表；每次放置独立计算播放锚点、绘制顺序和纹理使用窗口。未放置的定义仍校验，但不会产生绘制项或纹理驻留窗口，也不要求提供该未放置片段的拍时钟。素材声明的包路径及 PNG 头仍按原规则预检；片段复用不改变驻留策略或绕过预算。

粒子由 [共享运行时](<../shared/Storyboard/StoryboardEmitter.cs>)按根出生序号和当前媒体时刻求值；[死亡分支图](<../shared/Storyboard/StoryboardParticleGraph.cs>)提供保守的祖先窗口和预算，[运动求值](<../shared/Storyboard/StoryboardParticleMotion.cs>)只对有自定义力场的类型使用出生锚定的 120 Hz 中点积分。暂停不推进，跳转不回放之前的显示帧。预检的 8192 候选和 400 万积分工作权重是演出级上限，不是实机帧率目标。

五种内置外观各共用一张按需创建的纹理。PNG／裁口沿用流式驻留：只有从根发射器可达的模板才产生纹理窗口，窗口计入分支延迟和预计寿命尾段。[辉光绘制](<../presentation/game/storyboard/StoryboardParticleGlowDrawing.cs>)在原粒子位置合成轮廓光和本体，不创建新的驻留贴图或播放层；图集裁口按独立纹理采样，不读取邻块。

## 流式驻留

### 上限与账本

Editor/Internal 的本地 v2 谱包已接入图片流式驻留。每脚本最多 **1,024 个 PNG 声明**，每图最多 **4096×4096、16 MiB 文件字节**；声明总量不要求能同时驻留。两档的**在途、就绪和待退役纹理合计**都最多 128 槽，渐变页也占一槽。未改变 Public／商店／录制发布边界。Windows 本地 MP4 的排队、上传和纹理也计入同一封套；旧静音 Theora 验证 pilot 单独受限。

| 档位 | 物理纹理槽位 | Storyboard 内存口径 |
| --- | ---: | --- |
| 低（移动平台默认） | 128 | **128 MiB 逻辑封套**，解码、上传和待退役按实际任务预留；不能把整档用作就绪贴图预算。 |
| 标准（桌面默认） | 128 | **256 MiB 逻辑封套**，同一预留规则。两档可在“画面与动效”切换，下局生效。 |

512 MiB、1 GiB 和 256 槽只保留为[离线压力对照](<archive/reports/2026-11-storyboard-twin-bloom.md#twin-bloom-全曲审计>)，不属于拟提供给玩家的档位。

[预算账本](<../client/scripts/game/gameplay/StoryboardResidencyLedger.cs>)跨局追踪**就绪纹理、在途预留、上传暂存与仍待退役的纹理**。图片按无 mip 的 RGBA8、每行向上对齐 256 B 估算；同路径及同裁口别名共享一份底层纹理。裁口目前仍物理复制以保持线性采样边缘，独立计入；不做跨路径内容去重，原 eager 小图集试验不进入流式版。封套是有界资源申请口径，不等于驱动实时 VRAM 或全进程 RSS；编码容器、引擎/系统共用缓存和独立视频 pilot 不能从封套反推。换档不会超前把未退役的旧资源记成已释放；新局按目标档等可用额度。

### 加载、使用、回收

1. **元数据编译，不预解码全集。** [时域表](<../shared/Storyboard/StoryboardSampler.cs>)把 Bar、祖先活动区间、绝对 clip/repeat 和定毫秒序列折成半开媒体区间，合并重叠和相邻记录；不以动态透明度或画外位置收窄。极密序列超出表的细分预算时，用该段全帧素材的保守集合。`STORYBOARD_WORKING_SET` 报告最密时点与素材需求；编辑器接入这些诊断仍待做。
2. **按截止时点预取。** 首屏音频启动前可预热最多 750 ms（外围谱包／脚本预检另计）；播放中不等待资源。通常 1 秒，近期 I/O＋解码／上传偏慢或两秒内待加载资产密集时扩到 2 秒；OS 内存压力收窄到 0.25 秒、取消推测请求并退役未固定缓存。全局一条后台 I/O／PNG 解码通道，先占槽和字节，再做工作；主线程每帧最多提交一张纹理。超过 **16 MiB 对齐字节**的单图仅在首屏预热时提交；后段若仍未就绪，作者需预切片或提供较小图，否则该段静态降级。不是任意 4K 图实时上传保证。
3. **固定当前，按未来使用回收。** 区间边界更新就绪优先级；挤压时先退役无后续用途，再取下次使用最远、同距时更大的图。[画布](<../presentation/game/storyboard/StoryboardCanvas.cs>)先移除指向 RID 的绘制命令；[RD 账本](<../client/scripts/game/gameplay/StoryboardResidencyLedger.cs>)收到后台队列的 GPU 完成回调后才归还额度，不数固定帧。Windows Vulkan 已验；无 RD 的 OpenGL 兼容渲染回落原背景，headless 只用于行为验证。当前集不完整时整层演出停在静态底，不改绘制顺序；损坏 PNG 在后台发现时恢复原背景。`_Draw` 不读文件或创建图片。
4. **显式跳转建新代际。** 旧请求取消，已就绪且目标还需要的图可重用，退役中的额度仍计。暂停不向前排队（已开始的单个解码可完成），回到同一媒体时间继续；演出越界隐藏而非永久销毁，真正结算／离场取消并释放。编排终点不取决于某帧是否可见、贴图是否就绪或视频是否成功解码。预取与视觉降级不进入 Gameplay Digest、判定或分数。

### 验证与剩余工作

- [独立原生回归场景](<../client/scenes/verification/storyboard_residency.tscn>)使用[原创五谱夹具](<../tools/storyboard-demo/generate_streaming_fixture.py>)。在隔离 Godot 进程中设绝对 `DUV_VERIFY_PACK` 与 `DUV_STORYBOARD_MEMORY_MIB=128` 或 `256` 后启动该场景。配合核心测试验证 1024/1025 声明、129 张同屏静态降级、裁口别名、seek、GPU 退役与 8 张 16 MiB 大图压测；见[实际记录](<verification.md#2026-11-28--storyboard-审查修复与流式驻留>)。
- Editor/Internal 性能入口可用 `DUV_STORYBOARD_PREFETCH=1` 或 `2` 固定候选窗。`STORYBOARD_RESIDENCY` 含解码／提交 P95/P99、封套/槽位峰值、重载、资源不足帧和待退役峰值；`STORYBOARD_READY` 另记从挂载到首次可画有内容、上次跳转到目标可画。第一指标包含作者延迟开场，不等于首图 I/O 延迟。两档的完整顺播、多次冷跳、长时间 RSS／graphics counters、动态系统内存回收及真实谱面像素仍待专测。
- 预切片、后台压缩上传和低档素材变体仍待验证。移动端适配和热稳、实呈现、P95/P99、系统回收或 OOM 验收另排工期。视频源最高 60 FPS，和游戏显示器刷新率是两件事。

## Windows 本地视频

Editor/Internal 本地目录包可以按 [单轨视频合同](<storyboard-script-spec.md#24-windows-本地单轨视频>)声明静音 MP4（H.264 / H.265 / AV1）。为当前进程设置 `DUV_STORYBOARD_FFMPEG` 为可信的本地 `ffmpeg.exe` 绝对路径；工具需有 H.264、HEVC 与 `libdav1d` 解码器。不从包里取可执行文件，不扫描 PATH，不自动下载或捆绑 FFmpeg。无配置、缺解码器或非 Windows 时仅不播视频，合法的 PNG 演出照常。损坏容器和越界段也只跳过对应视频并诊断；离线检查仍拒绝，语法错误仍按附件错误处理。

视频容器预检在后台执行，不推迟歌曲开播或 PNG 就绪。解码在单独后台进程，按前置同步样点 seek，核对输出 PTS 和像素尺寸；转换后的 RGBA 帧进入有界队列。游戏用未校准媒体时钟和有理帧边界确定索引；暂停冻结当前画面，跳转先丢掉上一代。短时缺帧先退回静态画面，持续落后时限频追赶，仍不显示未来帧。

视频与 PNG 共用 128／256 MiB 和 128 槽；视频开段预留一份可复用的上传空间，额外在途上传和待退役纹理到 GPU 确认后才释放。临近 PNG 缺额度时，调度器在预取阶段通知视频让位。反过来，视频只回收预取窗口以外的空闲 PNG，不动当前图层。系统内存压力仍优先停视频。FFmpeg 的进程参考帧计费是估算，不是实际 RSS 上限；CLI 静态工作集只统计 PNG 与渐变。

作者侧建议使用 SDR、逐行、方形像素与短关键帧间隔；没有 HDR 色调映射，冷跳延迟随 GOP 长度变化。2560×1440 是实现上限，低档可能放不下首帧上传，实时验证目前只覆盖 720p30 和 1080p60。见[样机结果](<verification.md#2026-11-28--storyboard-windows-本地-mp4>)。

播放仅限 Windows；商店／Public、Android／iOS 与 DynaMaker 正式录制均未接入。后续录制可以复用精确有理时钟的源帧定位，等待正确帧，而不是沿用实时降级行为。

## 历史 Theora 视频试验

仅 Editor/Internal 验证进程可用，包限仓库 `.tmp/`。`DUV_STORYBOARD_VIDEO_FILE` 只接受包 `storyboard/` 内一个本地 `.ogv` 文件名。有音轨、多流及非全帧内文件不收；上限 1280×720、30 FPS、120 秒、32 MiB。视频在底色之上、演出 Sprite 和 Note/HUD 之下，按未校准媒体秒同步，与演出共用裁切，和其他背景内容一起压暗。关闭演出或降低 UI 动效时不加载，失败保留原舞台或替换底色与普通 Sprite。歌曲仍是唯一音源。旧试验不走 MP4 声明、统一预算或后台帧队列，只留作历史对照。

此前帧间试片花屏已作废；先做完整外部解码，再对照实际舞台像素。曾测 720p 同步 seek 约 437 ms，不能用于正式高刷。[编码方法与完整对照](<archive/reports/2026-11-storyboard-high-refresh.md#内部静音视频试验>)留档。

## 样片与复跑

先按[运行约定](verification.md#运行截图和录屏)结束残留两个 Mono Godot 进程。确认设置中 Storyboard 与完整动效已开。测试程序只通过已有 Editor/Internal 验证入口选谱；Off 对照增加一次局部跳过。Windows 对照工具使用仅在验证入口生效的 `DUV_BACKGROUND_DIM=0` 保留未压暗的基线，不写玩家偏好。

```powershell
python -B tools/storyboard-demo/generate.py --output .tmp/storyboard-demo/prism-relay-run

# Debug 是本机直接运行 Godot 项目时使用的 C# 构建。
dotnet build client/DynamiteUniverse.csproj --no-restore -c Debug
python -B tools/storyboard-demo/verify_windows.py bench --pack .tmp/storyboard-demo/prism-relay-run --output .tmp/storyboard-bench --rounds 3
python -B tools/storyboard-demo/verify_windows.py capture --pack .tmp/storyboard-demo/prism-relay-run --output .tmp/storyboard-video --chart demo-replace

# 纯数据回归与采样微基准；不启动 Godot。
dotnet run -c Release --project tools/core-tests/CoreTests.csproj -- --storyboard-only
dotnet run -c Release --project tools/core-tests/CoreTests.csproj -- --storyboard-benchmark
```

早期 [Prism Relay 对照](<archive/reports/2026-11-27-storyboard-prism-relay.md>)和 [Twin Bloom 压力试验](<archive/reports/2026-11-storyboard-twin-bloom.md>)只记录当时的 Windows 数据；流式结果见[验证记录](<verification.md#2026-11-28--storyboard-审查修复与流式驻留>)。
