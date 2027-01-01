# UV Storyboard SDK 首版 API 规格

本文以托管 C# API 为主，并列出部分 C++ 对应接口。C++ 作者程序通过[独立工作进程入口](<../tools/storyboard-sdk-cpp/README.md>)复用同一组构建、预检及交付操作。

> [C# SDK](<../tools/storyboard-sdk/README.md>) 和 [C++ SDK](<../tools/storyboard-sdk-cpp/README.md>) 均可离线生成 [UVSB](<storyboard-script-spec.md>)。材质、3D 与组滤镜见[舞台扩展](<storyboard-stage.md>)。另见[作者样例](<../tools/storyboard-sdk-demo/README.md>)和[短方法评估](<storyboard-editor-plan.md#作者短方法评估>)。

## 1. 入口与生命周期

首版目标 `net9.0`，SDK 命名空间为 `DynamiteUniverse.Storyboard.Sdk`；依赖 Godot-free shared，不依赖客户端或制谱器。作者将普通 C# 方法交给宿主。一次调用只生成一份演出。**不设 `ctx.Params`、参数 JSON、工程级素材表或隐式当前层。** 复用效果靠普通函数和类型化参数；谱面与素材是宿主输入，亮度、位置、效果次数等是作者代码的选择。

```csharp
public delegate void StoryboardGenerator(BuildContext ctx, SceneBuilder scene);

public sealed record ChartBinding(string PackDirectory, string ChartId);
public sealed record BuildRequest(
    string ProjectDirectory,
    string DestinationDirectory,
    ulong Seed = 0,
    ChartBinding? Binding = null);

public static class StoryboardBuild
{
    // 宿主入口；表中只列签名，不展示实现体。
    public static BuildResult Run(
        BuildRequest request,
        StoryboardGenerator generator,
        CancellationToken cancellationToken = default);
}
```

| 输入 | 含义和限制 |
| --- | --- |
| `ProjectDirectory: string` | 已存在的绝对本地目录，是素材相对路径的唯一基准。SDK 不要求里面存在清单，不根据源码文件位置或进程工作目录猜根。 |
| `DestinationDirectory: string` | 不存在的绝对本地目录，父目录已存在。目标不得位于作者工程或输入谱包内；不覆盖既有文件／目录。暂存目录与目标同一父目录。交付要求系统和文件系统支持原子不覆盖的目录移动；不支持时失败，不回退到覆盖或逐文件发布。 |
| `Seed: ulong` | SDK 随机数种子；缺省为 `0`，不取时间或系统随机数。 |
| `Binding: ChartBinding?` | `null` 表示只交付演出附件；否则 `PackDirectory` 是已存在的绝对本地 strict v2 目录，`ChartId` 为精确区分大小写的差分 ID。未知 ID 失败，不默认选第一张。 |
| `generator: StoryboardGenerator` | 已由作者编译并显式传入的可信本地方法。SDK 不从目录扫描、下载或编译生成器。可用普通 .NET 控制台项目调用宿主入口。 |
| `cancellationToken: CancellationToken` | 由宿主传入；长循环可用 `ctx.ThrowIfCancelled()` 协作取消，写出阶段也检查。首版不承诺强杀不响应的本地代码。 |

每次构建新建 `BuildContext`、`SceneBuilder` 和素材登记表。构建器与句柄不可跨调用、跨线程或跨构建复用；同一次 `Build` 内可保存并继续使用返回的构建器。`Action<T>` 正文同步调用一次；生成器和正文不接受 `async void`。正文抛出异常后，即使生成器捕获，构建也不会发布部分结果。不存在隐式的“当前组”。生成器只生成数据，不调用游戏节点，也没有 `SaveToPack`。普通 C# 仍有进程权限，这不是执行不可信工程的沙箱。

## 2. 公共值和句柄

下文用 `T` 表示时间点类型、`D` 表示配对的时长类型。`RootScope<T,D>`、`BodyScope<T,D>`、`GroupBuilder<T,D>` 是密封类型、无公开构造器；宿主只创建 **`(MediaMs, MsDuration)`** 和 **`(BarTime, BarDuration)`** 两种配对，不提供扩展时钟的接口。其他构建器、上下文和句柄也只能经文中列出的入口获取。签名中的 `X<T,D>` 是同名泛型类型；返回 `Self` 表示返回**同一个具体构建器实例**，不是父类、不新建对象。值类型不可变；集合类型返回只读快照，不暴露内部数组。`Backdrop`、`Ease` 是没有公开构造器的不可变值对象；`Frame`、`Sequence`、`Gradient` 也只能从列出的工厂获取。

| 值类型 | 公开构造／读取 | 单位与合法范围 |
| --- | --- | --- |
| `MediaMs` | `static MediaMs At(int value)`；`int Value { get; }`；`MediaMs operator +(MediaMs at, MsDuration duration)` | 媒体位置，`0..86_400_000`，从录音开头算。 |
| `MsDuration` | `static MsDuration Of(int value)`；`int Value { get; }` | 毫秒时长，`0..86_400_000`；用于片段、重复或帧时要求大于 `0`。 |
| `BarTime` | `static BarTime At(long bar, long numerator = 0, long denominator = 1)`；`long Bar/Numerator/Denominator { get; }`；`BarTime operator +(BarTime at, BarDuration duration)`；`string ToString()` | 非负精确小节位置。构造时分子满足 `0 <= numerator < denominator`；约分后写成 `8` 或 `8+1/4`。`ToString()` 固定返回这种与区域设置无关的文本，可用于拍格 ID。 |
| `BarDuration` | `static BarDuration Fraction(long numerator, long denominator)`；`long WholeBars/Numerator/Denominator { get; }` | 非负精确小节时长；允许假分数输入（如 `5/4`），内部转成约分后的混合分数，`Numerator/Denominator` 表示小数部分。用于片段或重复时要求大于 `0`。 |
| `Point2` | `Point2(double X, double Y)` | 空间位置或路径控制点用逻辑像素；渐变端点另按归一化坐标解释。不能用它传小节位置。 |
| `Rgb` / `Rgba` | `Rgb(byte R, byte G, byte B)` / `Rgba(byte R, byte G, byte B, byte A)` | 非预乘 sRGB 字节；`Rgb` 用于染色和底色，渐变色标用 `Rgba`，`A=255` 不透明。 |
| `BlendMode` / `SamplingMode` | 枚举 `Normal, Add`／`Linear, Nearest` | 静态混合与采样，不占属性轨。 |
| `Rounding` | 枚举 `Floor, Ceiling, NearestEven` | 显式拍转毫秒时使用；`NearestEven` 恰好半个毫秒时取偶数。 |

拍点和拍时长复用 shared 的精确有理数运算；不得以 `double` 相加再还原。两种拍值的整部和约分后的分母都不能超过 `9_007_199_254_740_991`，以便 `ChartView` 原样表示 strict v2 的拍位。例如，Note 尾点超过 `1_000_000` 小节也仍可查询；**提交给演出构建器**的位置、时长及重复后的终点才应用 UVSB 的 `1_000_000` 小节上限。两个位置类型、两个时长类型的 `default` 都是有效的零值，拍值零的分母读作 `1`；约分后相同的值相等。四个类型都公开 `int CompareTo(同类型 other)`，依其精确值排序；`BarDuration.ToString()` 也返回规范混合分数。相加先精确计算再检查返回类型的界限。越界、构造分母为零或不符约束时抛范围／参数异常，不截断。零时长不能提交给需要正时长的操作。

| 句柄 | 由谁返回 | 可以传给谁 |
| --- | --- | --- |
| `ImageRef` | `AssetRef` 和 `RegionRef` 的不可由作者构造的共同基类；公开 `string Id { get; }`。 | `Sprite`、`Frame.Of` 和 `Emitter` 接任一种。 |
| `AssetRef : ImageRef` | `Assets.Register`、`Assets.Image` | 还可以传给 `Assets.Info` 和 `SceneBuilder.Region`。 |
| `RegionRef : ImageRef` | `SceneBuilder.Region` | 不能作为再次裁切的源。 |
| `FragmentRef<T>` | `RootScope<T,D>.Fragment`；公开 `string Id { get; }`。 | 同时钟的 `Place`；不能改正文或当作已放置对象。 |

## 3. `BuildContext` 方法

```csharp
AssetRegistry Assets { get; }
ChartView? Chart { get; }
BuildRandom Random { get; }
void ThrowIfCancelled();
```

`Chart` 和素材信息是本次输入，不跟随播放头或之后的文件变更。`ThrowIfCancelled()` 正常时无返回值；取消时抛 `OperationCanceledException`，由宿主转换成 `BuildStatus.Cancelled`。

### 3.1 `AssetRegistry`

| 签名 | 返回／行为 |
| --- | --- |
| `AssetRef Register(string id, string relativePath)` | 注册整图并返回句柄。`relativePath` 是工程根下使用 `/` 的相对 `.png` 路径。用现有[本地文件规则](<../shared/Storyboard/StoryboardLocalFiles.cs#L18-L95>)验证；拒绝绝对路径、`..`、反斜杠、符号链接／reparse point、设备路径、路径大小写碰撞。复用共享 PNG 头规则（单文件最多 16 MiB，每边最多 4096 像素）。登记后暂存的是同一份已预检的字节，输出不重新读取实时工作区文件。 |
| `AssetRef Image(string id)` | 只在本次登记表按精确 ID 查整图。未知 ID 报错；不查图集裁口，也不扫描目录。 |
| `ImageInfo Info(AssetRef image)` | 返回 `readonly record struct ImageInfo(int Width, int Height)`，单位为像素。外来句柄报错；不做 PNG 像素解码。 |
| `VideoRef RegisterVideo(string id, string relativeMp4)` | 注册相对作者工程根的 `.mp4` 并返回视频句柄。复用本地路径规则及[静音单轨 MP4 合同](<storyboard-script-spec.md#24-windows-本地单轨视频>)，离线流式暂存并检查该快照；不运行 FFmpeg，不解码或转码。 |
| `VideoInfo Info(VideoRef video)` | 读取已验证的编码、像素宽高、精确帧率、帧数和时长；只接受本次构建的句柄。 |

相同 ID 和规范路径重复注册是幂等操作，返回同一个句柄；同一个 ID 对应不同路径则报冲突。不同 ID 可指向同一个路径，共用该路径首次成功预检时的字节与尺寸快照，导出只复制一次。素材 ID 存在作者源码调用和最终的 UVSB `asset` 声明中；不写回作者工程。写出时从所有场景节点以及全部 `fragment` 定义（包括未放置的定义）收集静态精灵、序列帧和发射器的 `ImageRef`；引用是裁口则同时保留裁口和它指向的整图。未被依赖链覆盖的裁口、整图 ID 和 PNG 不交付。登记与裁口声明的有效性仍在调用时检查，不会因最终被省略而绕过。

视频素材 ID 独立于图像和裁口 ID。同一视频 ID／路径对重复登记返回同一 `VideoRef`；不同 ID 指向同一路径时复用同一份快照。视频登记也会验证未使用的输入，但只有剪段实际引用的视频才会写出 `video-asset` 并进入素材清单。视频句柄不能用于精灵、序列或裁口。

### 3.2 `ChartView`

| 签名 | 返回／行为 |
| --- | --- |
| `string Id { get; }` | 本次选中的精确差分 ID，不是显示难度名。 |
| `IReadOnlyList<PlannedNote> NotesIn(BarTime from, BarTime until)` | 返回起点落在 `[from, until)` 的所有父 Note（包含 `Mine`／`BarLine`；两者如不需要，由调用方按类型过滤）。先按精确 `Time`，相同时间按 `Id` 序数升序。不会把 Hold/Mixer 路径节点列成 Note。范围起末相同返回空；反向范围报错。 |
| `IReadOnlyList<BarTime> BeatGrid(BarTime from, BarTime until, int subdivisions = 1)` | 返回 `[from, until)` 内从小节 `0` 锚定的均匀拍格，间隔为 `1 / (4 × subdivisions)` 小节。`subdivisions >= 1`；空、反向范围规则同 `NotesIn`。BPM 切点不重置网格。不需要另外的网格 ID，使用 `BarTime.ToString()`。单次查询最多返回 12,000 点，超限报错，不截断。 |
| `double BpmAt(BarTime at)` | 当前差分在该拍位的 BPM；切点恰好取新段。不从玩家速度设置取值。 |
| `MediaMs ToMediaMs(BarTime at, Rounding rounding)` | 先用 [v2 的精确 BPM／偏移映射](<../shared/Chart/V2/Evaluation.cs#L70-L88>)求录音位置并转为精确毫秒，再按指定规则取整。精确毫秒为负或大于 `86_400_000` 时拒绝，不钳位；此方法不是音频区间裁切。 |

```csharp
public sealed record PlannedNote(
    string Id, V2NoteType Type, Track Track, BarTime Time, BarTime EndTime);
```

`V2NoteType`、`Track` 复用 shared 枚举。`EndTime`：Hold/Mixer 取末路径节点的谱面时间，其他类型等于 `Time`。查询的是计划数据，不接判定、命中事件、落速或输入。也不能靠把跨 BPM 轨道的两个端点都调用 `ToMediaMs` 就获得等价动画；要保持按拍插值，应直接使用拍时钟。

### 3.3 `BuildRandom`

| 签名 | 返回／行为 |
| --- | --- |
| `RandomStream ForKey(string key)` | 返回以本次构建种子和非空、有效 UTF-8 键派生的**新序列**。同键再次调用会从头开始，不查询共享游标。键按原文本区分大小写、不做 Unicode 归一化。 |
| `double RandomStream.NextUnit()` | 返回 `[0, 1)`。对「大端 8 字节 `Seed`、大端 8 字节计数器（初值 `0`）、键的 UTF-8 字节」依次拼接做 SHA-256，把摘要首 53 位按大端无符号数解释，再除以 `2^53`；调用后增加计数器，不回卷。 |

推荐用 `note.Id` 或明确的对象键分流，避免增加一颗粒子后改变其他对象的随机结果。SDK 不保证作者直接读系统时间或调用其他随机库的程序可重现。

## 4. `SceneBuilder`、作用域与子对象

```csharp
RootScope<MediaMs, MsDuration> Media { get; }
RootScope<BarTime, BarDuration> Bars { get; }
void Backdrop(Backdrop value);
RegionRef Region(string id, AssetRef image, int x, int y, int width, int height);
void Video(string id, VideoRef video, MediaMs at, MediaMs until, MediaMs sourceIn = default);
```

值类型 `Backdrop` 提供 `static Backdrop Keep { get; }` 和 `static Backdrop Replace(Rgb color)`。`Backdrop.Keep` 是缺省；`Replace` 使用不透明 `Rgb`，一份演出最多设置一次。`Region` 的原点是源图左上角，像素矩形为 `[x,x+width) × [y,y+height)`；`x/y >= 0`、`width/height > 0` 且不能越过通过预检的 PNG 尺寸。返回裁口句柄；裁口和整图的 ID 同一命名空间。

`Video` 声明一个顶层剪段，`[at, until)` 相对歌曲音频开头，`sourceIn` 相对源视频开头，缺省为零。例如 `scene.Video("intro", reel, MediaMs.At(1200), MediaMs.At(3200), sourceIn: MediaMs.At(500))` 在歌曲 1.2–3.2 秒使用源 0.5–2.5 秒。剪段不得重叠或越过源视频；同一素材可重复用于不重叠的剪段。剪段 ID 与普通场景对象共用，不支持组、片段正文、按拍时钟或独立音轨。

| 接收者 | 签名 | 创建内容和返回值 |
| --- | --- | --- |
| 根、组、片段正文 | `SpriteBuilder<T> Sprite(string id, ImageRef image, int order = 0)` | 静态图像精灵；返回可写其属性和轨道的精灵构建器。 |
| 根、组、片段正文 | `SpriteBuilder<T> AnimatedSprite(string id, Sequence sequence, int order = 0)` | 序列帧精灵；返回同一种精灵构建器，不能再设静态图。 |
| 根、组、片段正文 | `ShapeBuilder<T> Rect(string id, double width, double height, int order = 0)` / `Ellipse`（同签名） | 矩形／内接椭圆；宽高是正逻辑像素，返回形状构建器。 |
| 根、组、片段正文 | `GroupBuilder<T,D> Group(string id, int order = 0)` | 创建空间、绘制排序和可见性容器；继续在返回的组上创建子对象。 |
| 根、片段正文**之外**的组 | `PlacementBuilder<D> Clip(string id, T at, D duration, Action<BodyScope<T,D>> body, int order = 0)` | 创建内联片段并立即调用 `body`。返回的放置构建器用于设置重复，不用于写正文属性。 |
| 仅根 | `FragmentRef<T> Fragment(string id, D duration, Action<BodyScope<T,D>> body)` | 定义非空的可复用正文，返回引用；未 `Place` 不产生可见对象。 |
| 根、片段正文**之外**的组 | `PlacementBuilder<D> Place(string id, FragmentRef<T> fragment, T at, int order = 0)` | 放置同一构建、同一时钟的定义。放置继承定义的时钟及长度，没有覆盖字段。 |
| `PlacementBuilder<D>` | `PlacementBuilder<D> Repeat(int count, D period)` | 设置一次有限重复，返回当前放置。`count >= 1`、`period >= duration > 0`；总次数包含首轮，未调用则播一次。 |

`BodyScope<T,D>` 就是 `Clip` 或 `Fragment` 回调接收的作用域。正文只允许精灵、形状、组；正文的组也不能放 `Clip`／`Place`，经组方法尝试时拒绝。根作用域分别选择时钟，组继承父时钟，**只有片段正文把时间变为局部 `0`**。所有后代的键与活动区间不得越过正文长度；末键允许等于长度。重复第 `i` 次起点为 `at + i × period`（`i` 从零起），同一个放置各轮不重叠；不同放置可以重叠。

普通场景（包括内联片段正文以及 `Place`）的对象 ID 跨全树唯一；每份复用定义另有局部对象 ID 空间，定义名在文件内唯一。ID 用现有 UVSB 长度和字符规则、按序数比较，大小写不同可区分。SDK 不自动加编号。顶层按拍和按秒对象同池排序，同级按 `(order, id)` 升序；子对象不能穿过父组与另一个组直接抢层。

### 按稳定锚点放置片段

根作用域及非片段正文内的组可调用 `PlaceAnchors(string idPrefix, IEnumerable<AnchoredPlacement<T>> placements)`，或 `PlaceAnchors(string idPrefix, FragmentRef<T> fragment, IEnumerable<PlacementAnchor<T>> anchors, int order = 0)` 给整批指定同一片段和顺序。`PlacementAnchor<T>(string Key, T Time)` 用于自定义键；`PlacementAnchor.Beat(BarTime at)` 用规范精确拍位（例如 `4+1/8`）为键，`PlacementAnchor.Note(PlannedNote note)` 用原 Note ID 为键、取 Note 头部时间。`AnchoredPlacement<T>(PlacementAnchor<T> Anchor, FragmentRef<T> Fragment, int Order = 0)` 可逐项挑选片段及绘制顺序。C++ 对应 `place_anchors`、`placement_anchor<T>`、`placement_anchor<bar_time>::beat/note`、`anchored_placement<T>`，批量参数接受 C++20 输入范围或初始化列表。

```csharp
scene.Bars.PlaceAnchors("pulses", chart.BeatGrid(from, until).Select(at =>
    new AnchoredPlacement<BarTime>(PlacementAnchor.Beat(at), chart.BpmAt(at) < 140 ? slow : fast)));
scene.Bars.PlaceAnchors("notes", flash, chart.NotesIn(from, until)
    .Where(note => note.Type is not (V2NoteType.Mine or V2NoteType.BarLine))
    .Select(PlacementAnchor.Note), order: 5);
```

筛选、BPM 分支和顺序由作者决定；SDK 不自动读取谱面或挑选 Note。每项相当于一次 `Place`，使用同一时钟的原始时间和 `prefix:key` ID（前缀和键均非空，合成 ID 遵守普通对象规则且不得冲突）。输入按给定顺序枚举一次，可以为空；重排或插入其他键不改现有 ID，实际绘制仍用 `(order, id)`。同刻不同键保留，重复键报错；不换算时钟、不裁动画、不合并成 `Repeat`。遇到单批第 4,097 项时两端立即报错，不再枚举后面的项；跨批、普通 `Place` 和所有 `Repeat` 仍合计受整份 UVSB 的 4,096 次播放上限约束。

### v1 二维粒子发射器

C# 在 `scene.Media` 或 `scene.Bars` 根作用域调用 `Emitter(string id, ImageRef? asset = null, int order = 0, int? seed = null, BlendMode? blend = null, ParticleLook? look = null)`。用 `scene.ParticleTemplate(string id, ImageRef? asset = null, int? seed = null, BlendMode? blend = null, ParticleLook? look = null)` 定义子粒子类型；模板没有独立顺序和时钟。示例中火花在媒体 1.5 秒出生，受限时力场影响，死后带出两颗光环：

```csharp
scene.Media.Emitter("edge-sparks", order: 10, seed: 17, look: ParticleLook.Spark)
    .Active(MediaMs.At(1000), MediaMs.At(2000)).Burst(MediaMs.At(1500), 6)
    .Origin(320, 740).Velocity(-65, 24, 100, 240)
    .Lifetime(350, 800).Size(6, 14).Spin(-30, 30, -90, 90).Stretch(0.004, 2.5)
    .Field("curl", 360, 680, "-2*y", "2*x", radius: 160, strength: 0.5, fromMs: 1250, untilMs: 2200)
    .OnDeath("ember-ring", 2, delayMs: 120, inheritVelocity: 0.25);
scene.ParticleTemplate("ember-ring", blend: BlendMode.Add, look: ParticleLook.Ring)
    .Lifetime(180, 350).Size(3, 6).Glow(4, 0.6, new Rgb(255, 130, 60))
    .Life(0, 1, new Rgb(255, 179, 101), 0.8).Life(1, 0.4, new Rgb(255, 105, 64), 0);
```

C++ 的同一写法如下。根作用域 `sb.media()`／`sb.bars()` 支持 `.emitter(id, options)` 或 `.emitter(id, image, options)`，用 `emitter_options` 设 `order`、`seed`、`blend`、`look`。模板在 `sb` 上定义：`sb.particle_template(id, options)` 或 `sb.particle_template(id, image, options)`，用 `particle_template_options` 设 `seed`、`blend`、`look`。

```cpp
sb.media().emitter("edge-sparks", {.order = 10, .seed = 17, .look = particle_look::spark})
    .active(media_ms{1000}, media_ms{2000}).burst(media_ms{1500}, 6)
    .origin(320, 740).velocity(-65, 24, 100, 240)
    .lifetime(350, 800).size(6, 14).spin(-30, 30, -90, 90).stretch(0.004, 2.5)
    .field("curl", 360, 680, "-2*y", "2*x", 160, 0.5, 1250, 2200)
    .on_death("ember-ring", 2, 120, 0.25);
sb.particle_template("ember-ring", {.blend = blend_mode::add, .look = particle_look::ring})
    .lifetime(180, 350).size(3, 6).glow(4, 0.6, rgb{255, 130, 60})
    .life(0, 1, {255, 179, 101}, 0.8).life(1, 0.4, {255, 105, 64}, 0);
```

- 只有发射器能调用 `Active`／`Burst`（C++ `active`／`burst`）和 `Rate`（`rate`）。前两者的参数用根作用域的时钟；发射频率始终按媒体秒，`Lifetime` 和死亡延迟始终按媒体毫秒，力场窗始终用歌曲开头起算的绝对媒体毫秒。
- 发射器和模板共用 `Origin`、`AreaPoint`／`AreaRect`／`AreaCircle`、`Velocity`、`Lifetime`、`Size`、`Physics`、`Life`、`Spin`、`Stretch`、`Glow`、`Field` 和 `OnDeath`，C++ 用对应的小写下划线命名。`OnDeath` 可引用稍后定义的模板；分支声明顺序会写入 UVSB。字段范围、公式、引用关系及共享工作量由同一个 UVSB 预检器校验，见[脚本规范](<storyboard-script-spec.md#26-v1-二维粒子发射器>)。
- `asset`（同一构建的整图或裁口）与 `look` 二选一；缺省为柔边圆点。`seed` 与作者侧的构建随机数种子独立。交付文件仍包括模板引用的素材，以保证定义完整；运行时只为从发射器可达的模板计入纹理需求。

实现入口见 [C# 构建器](<../tools/storyboard-sdk/Scene/EmitterBuilder.cs>)和 [C++ 头文件](<../tools/storyboard-sdk-cpp/include/storyboard/emitter.hpp>)；双语言示例见 [C#](<../tools/storyboard-sdk-cpp/examples/managed/Program.cs#L143-L164>)／[C++](<../tools/storyboard-sdk-cpp/examples/parity_worker.cpp#L181-L201>)，完整效果见 [AFTERLIGHT 粒子样片](<../tools/storyboard-demo/particles/README.md>)。

### 原生游玩界面

```csharp
using DynamiteUniverse.Shared.Storyboard;

scene.Hud(StoryboardHudTarget.JudgmentLineLeft, MediaMs.At(0), MediaMs.At(4000))
    .Opacity(0)
    .Tint(new Rgb(96, 198, 255))
    .TrackOpacity(t => t.Key(MediaMs.At(2500), 0, Ease.SineOut)
                        .Key(MediaMs.At(3500), 1));
```

`SceneBuilder.Hud(StoryboardHudTarget target, MediaMs from, MediaMs until)` 返回 `HudBuilder<MediaMs>`；两个端点改用 `BarTime` 则返回 `HudBuilder<BarTime>`。构建器提供 `Opacity(double)`、`Tint(Rgb)`、`TrackOpacity(Action<TrackBuilder<T,double>>)` 与 `TrackTint(Action<TrackBuilder<T,Rgb>>)`，都返回同一构建器。可用的目标是 `JudgmentStats`、`BleedHealth`、`JudgmentLineLeft`、`JudgmentLineCenter`、`JudgmentLineRight`、`DifficultyLabel`；写成现有 `.uvsb` 的 [`hud` 块](<storyboard-script-spec.md#25-原生游玩界面覆盖>)。

必须指定非空活动窗和至少一个颜色或透明度设置。`Key` 用对应时钟，支持原有 `Ease`，可等于活动窗终点作为插值端点；窗口在运行时仍然不含终点。只交付附件时检查同钟相交，绑定差分后还检查跨时钟相交。该接口不暴露样式、布局、节点操作或游戏状态。

### 序列帧和渐变的值工厂

| 签名 | 返回／约束 |
| --- | --- |
| `Frame.Of(ImageRef image, MsDuration duration)` / `Frame.Of(ImageRef image, SequenceMs duration)` | 返回不可变帧；时长必须为正，即使所属精灵按拍，也使用媒体毫秒。`SequenceMs.Fraction(numerator, denominator)` 可以精确写出每帧时长，如 `1000/3` 毫秒。 |
| `Sequence.Loop(params Frame[] frames)` / `OnceHold`；也可传 `SequenceMs phase` 作为首参数 | 返回不可变序列，复制输入数组、保留顺序、至少一帧；相位和总时长不超过 86,400,000 ms。图像须来自本次构建且裁后尺寸一致。`Loop` 播完循环，`OnceHold` 停在末帧；从精灵每次自身出现点起算，用媒体经过时间加上指定相位查帧。省略相位行为不变。 |
| `GradientStop(double At, Rgba Color)` | 不可变色标，`At` 是 `0..1` 的位置（不是时间）。 |
| `static Gradient Linear(Point2 from, Point2 to, params GradientStop[] stops)` | 返回不可变静态填充，复制色标数组、保留顺序。两端坐标为形状内部的归一化坐标；要求至少两根色标、首尾 `0` 与 `1`，不得自动排序或补色标。端点距离、色标间距及线性 RGB 插值沿用[现有规格](<storyboard-script-spec.md#gradients>)。 |

### 规则图集转序列

`SceneBuilder.GridSequence(string idPrefix, AssetRef image, GridSheet grid, ReadOnlySpan<int> indices, SequenceMs frameDuration, SequencePlayback playback, SequenceMs phase = default)` 返回普通 `Sequence`。`GridSheet(int X, int Y, int CellWidth, int CellHeight, int Columns, int Rows, int GapX = 0, int GapY = 0)` 以源 PNG 左上角为原点；起点表示左／上外边距，间距只在相邻格之间，整块网格必须落在图内。网格尺寸和格宽高必须为正，起点和间距不得为负。

```csharp
var blink = scene.GridSequence("blink-cells", atlas, new GridSheet(1, 0, 1, 1, 3, 2, 1, 1),
    [4, 0, 4], SequenceMs.Fraction(1000, 3), SequencePlayback.OnceHold);
```

C++ 对应 `sb.grid_sequence`、`grid_sheet` 和 `sequence_playback::loop/once_hold`（C# `SequencePlayback.Loop/OnceHold`）。格号从零起，逐行自左向右，不要求按顺序取用。每个选中格通过普通 `Region`、`Frame` 生成，裁口 ID 为 `prefix:index`；同一次调用重复的格号复用裁口、仍占一个完整帧，未选格不生成。可把返回的 `Sequence` 交给多个 `AnimatedSprite`。空序列、索引越界、无效源图、裁口 ID 冲突、零帧长和总时长超限报错；不缩放、不推断帧、不跳过坏格。每帧采用同一精确媒体时长（无论精灵时钟），可指定精确相位，规则与普通 `Sequence.Loop`／`OnceHold` 相同。

C# 和 C++ 的网格助手每次最多接收 **262,144 个索引项**（重复也算一项），其中最多 **250,000 个不同格号**。前者约束助手构造的帧表，不改变显式 `Frame` 序列或已有 UVSB 的读取；后者是已选裁口单独就不能突破的编译纹理使用量。两项都在生成裁口前检查。整份场景仍要做共享预算检查；这两个数既不是源 PNG 张数，也不是播放时预取区间的个数。

## 5. 构建器属性、轨道和路径

### 5.1 基础方法

下表 `Self` 对组是 `GroupBuilder<T,D>`、对精灵是 `SpriteBuilder<T>`、对形状是 `ShapeBuilder<T>`。没有列到的对象不提供对应方法。

| 接收者 | 签名 | 意义、默认值或约束 |
| --- | --- | --- |
| 三者 | `Self Active(T from, T until)` | 声明 `[from, until)`，`from < until`；精灵、形状必填，组可省略。组写了会裁可见区间，不移动时间、不重置序列。单个对象的轨道键可落在自身 `until`，但不能越过。 |
| 三者 | `Self Position(double x, double y)` | 设置 X/Y 基值，默认 `(0,0)`。组是局部原点，绘制对象是枢轴在父坐标系的位置。 |
| 三者 | `Self Scale(double x, double y)` | 设置非负两轴倍率，默认 `(1,1)`。镜像用翻转，不用负缩放。 |
| 三者 | `Self Rotation(double degrees)` | 设置角度基值，默认 `0`，正值为顺时针。不取模、不自动选短弧。 |
| 三者 | `Self Visible(bool value)` | 设置基值，默认 `true`；组不可见时隐藏子树。 |
| 精灵、形状 | `Self Opacity(double value)` / `Self Tint(Rgb color)` | 基值分别在 `0..1`（默认 `1`）、sRGB 染色（默认白）。染色不改 Alpha。 |
| 精灵、形状 | `Self FlipX(bool value)` / `Self FlipY(bool value)` | 各自默认 `false`。沿自身枢轴翻转，不改位置和顺序。 |
| 精灵、形状 | `Self Pivot(double u, double v)` / `Self Blend(BlendMode mode)` | 静态设置，枢轴各分量 `0..1`、默认中心；混合默认 `Normal`。 |
| 精灵 | `SpriteBuilder<T> Sampling(SamplingMode mode)` | 静态设置；默认 `Linear`，可选 `Nearest`。 |
| 形状 | `ShapeBuilder<T> Fill(Gradient gradient)` | 设置一次静态填充；省略为白色填充，可用 `Tint` 染色。 |
| 组 | `ClipRectBuilder<T> ClipRect(double x, double y, double width, double height)` | 设置唯一的空间裁口，返回裁口构建器写它自己的轨道。单位是组局部逻辑像素；从左上角量，宽高可为零、不可为负。每层裁切取交集，不改变子对象时间。 |

同一个基属性或静态设置不得赋两次；`Position`、`Scale` 分别占两个分量。组没有整体 `Opacity`／`Tint`／`Blend`，不会假装逐子物件淡出等价于离屏合成后的整体淡出。

### 5.2 区间助手

下列每个方法返回 `Self`；省略 `ease` 等于 `Ease.Linear`。`start`、`end` 用所属对象的时钟，要求 `start < end`；不会声明、扩大或裁短 `Active`。

| 接收者 | 签名 | 写入属性 |
| --- | --- | --- |
| 组、精灵、形状 | `Self Move(T start, T end, Point2 from, Point2 to, Ease? ease = null)` | `position.x` 和 `position.y`。 |
| 组、精灵、形状 | `Self MoveX(T start, T end, double from, double to, Ease? ease = null)` / `MoveY`（同签名） | 单轴位置。 |
| 组、精灵、形状 | `Self ScaleTo(T start, T end, double from, double to, Ease? ease = null)` | 相同倍率写入两轴。非等比缩放用两个单轴方法。 |
| 组、精灵、形状 | `Self ScaleXTo(T start, T end, double from, double to, Ease? ease = null)` / `ScaleYTo`（同签名） | 单轴倍率。 |
| 组、精灵、形状 | `Self Rotate(T start, T end, double from, double to, Ease? ease = null)` | 顺时针度数；不取最短弧。 |
| 精灵、形状 | `Self Fade(T start, T end, double from, double to, Ease? ease = null)` | `opacity`。 |
| 精灵、形状 | `Self TintTo(T start, T end, Rgb from, Rgb to, Ease? ease = null)` | `tint`，按现有 UVSB 色彩规则求值。 |

同一属性可多次调用区间助手，最终按起点排序并写成 `segment`。重叠一律报错；相接时可用不同值做硬切，间隙保持前段的终值，直到下一段起点。想裁短并保留原缓动进度，用下面的 `Segment`。

### 5.3 显式轨和缓动

| 签名 | 返回／行为 |
| --- | --- |
| `Self Track<TValue>(Property<TValue> property, Action<TrackBuilder<T,TValue>> body)` | 在组、精灵或形状上写一条非空轨，返回对象自身。`Props` 是只读属性令牌表，不接受字符串字段名；组只接受位置、缩放、旋转和显隐。 |
| `ClipRectBuilder<T> Track(ClipProperty property, Action<TrackBuilder<T,double>> body)` | 写一条裁口轨；令牌从 `ClipProps` 取，返回同一个裁口构建器。不是对象位置／缩放。 |
| `TrackBuilder<T,TValue> Key(T at, TValue value, Ease? easeToNext = null)` | 追加一个键并返回轨构建器；时刻必须严格递增。省略缓动时数值／颜色线性，布尔和混合模式阶跃。末键不得带出向缓动。 |
| `TrackBuilder<T,TValue> Segment(T from, T until, TValue startValue, TValue endValue, Ease? ease = null, double progressFrom = 0, double progressUntil = 1)` | 追加一个半开区间并返回轨构建器。同轨不能混写 `Key`；按时间追加，可相接、留空，不可重叠。用 `progressFrom`／`progressUntil` 选择原缓动区间；离散属性只接受阶跃。 |
| `static Ease Custom(string expression)` | 返回受限公式缓动值，交给共享规则校验；不收 C# 委托、不外部求值。 |

| 令牌 | 值类型 | 写出的名字 |
| --- | --- | --- |
| `Props.PositionX`、`PositionY`、`ScaleX`、`ScaleY`、`Rotation`、`Opacity` | `public static Property<double> … { get; }` | `position.x`、`position.y`、`scale.x`、`scale.y`、`rotation`、`opacity` |
| `Props.Visible`、`FlipX`、`FlipY` | `public static Property<bool> … { get; }` | `visible`、`flip-x`、`flip-y` |
| `Props.Tint` | `public static Property<Rgb> Tint { get; }` | `tint` |
| `Props.Blend` | `public static Property<BlendMode> Blend { get; }`（`Normal`／`Add`） | `blend` |
| `ClipProps.X`、`Y`、`Width`、`Height` | `public static ClipProperty … { get; }`；轨值固定为 `double` | `x`、`y`、`width`、`height` |

`Props` 和 `ClipProps` 都是 `public static class`；`Property<TValue>` 与 `ClipProperty` 是不可由作者构造的密封令牌。每个属性只收一条显式轨，且不能和同属性的区间助手混用。基值可共存：首键／首段前用基值，踩到键或段的起点用该处的值，末键后或段间空档持有终值。所有命名缓动都是 `public static Ease … { get; }`。除 `Ease.Step`、`Ease.Linear` 外，其余按 `Ease.SineIn`、`Ease.SineOut`、`Ease.SineInOut` 的规则提供 `Sine`、`Quad`、`Cubic`、`Quart`、`Quint`、`Expo`、`Circ`、`Back`、`Elastic`、`Bounce` 三个变体。公式、超调和数值边界沿用[共享规则](<storyboard-script-spec.md#easing>)，SDK 不额外钳值。

### 5.4 路径

| 签名 | 返回／行为 |
| --- | --- |
| `Self Path(Action<PathBuilder<T>> body)` | 组、精灵、形状可写一次；返回对象自身。路径独占两轴位置动画（与 `Move`、`MoveX/Y` 或显式 X/Y 轨冲突），但可共存静态 `Position`。 |
| `PathBuilder<T> Start(T at, Point2 point)` | 第一个键；只能先调用一次。返回同一个路径构建器。 |
| `PathBuilder<T> LineTo(T at, Point2 to, Ease? ease = null)` | 从上个点连接直线到新点；`ease` 属于这段而非新点的出向段。 |
| `PathBuilder<T> CubicTo(T at, Point2 to, Point2 control1, Point2 control2, Ease? ease = null)` | 从上个点用两个父坐标系控制点连接到新点，返回同一个路径构建器。 |

点严格按时间递增，省略段缓动为线性。写出器将段参数写回**上一个键**；不会给末键写控制点。逻辑像素沿用 1920×1080 舞台，画外位置合法；曲线参数进度不代表沿曲线等速，朝向仍单独用旋转控制。

## 6. 返回结果、诊断和落盘

```csharp
public enum BuildStatus { Succeeded, Failed, Cancelled }
public enum BuildPhase { Input, Generate, Serialize, SourceCheck, PackCheck, Publish, Cleanup }
public enum OutputScope { AttachmentPreflight, BoundChartPreflight }

public sealed record SourceCall(string File, int Line);
public sealed record BuildDiagnostic(
    BuildPhase Phase,
    StoryboardDiagnostic Detail,
    SourceCall? AuthorCall,
    SourceCall? RelatedAuthorCall);

public sealed record OutputAsset(
    string Id, string SourceRelativePath, string ScriptRelativePath);

public sealed record BuildOutput(
    OutputScope Scope,
    string RootDirectory,
    string ScriptRelativePath,
    string? ChartId,
    IReadOnlyList<OutputAsset> Assets,
    StoryboardWorkingSet? WorkingSet);

public sealed record BuildResult(
    BuildStatus Status,
    BuildOutput? Output,
    IReadOnlyList<BuildDiagnostic> Diagnostics);
```

`StoryboardDiagnostic` 与 `StoryboardWorkingSet` 直接复用[现有契约](<../shared/Storyboard/StoryboardDocument.cs#L28-L48>)和[工作集结构](<../shared/Storyboard/StoryboardTexturePlan.cs#L3-L5>)。`AuthorCall` 是作者项目相对源码文件与一基行号；查不到给 `null`，不伪造作者列号。冲突能定位两次调用时写 `RelatedAuthorCall`。共享校验的原代码、文件名、行列、差分 ID、JSON 指针、对象／片段／重复位置留在 `Detail`；若未定位到行列，宿主诊断用 `0` 表示未知。API 合同错误抛 `StoryboardAuthoringException : Exception`，公开 `BuildDiagnostic Diagnostic { get; }`；同一次失败只记录一次，捕获构建器错误也不能让有错的草稿进入写出。普通生成器异常返回失败。仅宿主令牌确实被取消，才把 `OperationCanceledException` 归为 `Cancelled`；作者自行抛取消异常而宿主未取消，视为生成失败。不把调试用物理绝对路径写入谱包。

SDK 自己产生的诊断代码按下表归类：`UVSDK001`–`005` 为 `Error`，`UVSDK006` 为清理警告；共享校验器的诊断保留原有 `UVSB` 代码和严重性。`Cancelled` 用状态表示，不制造一个 UVSB 格式错误。

| 代码 | `BuildPhase` | 含义 |
| --- | --- | --- |
| `UVSDK001` | `Input` | 请求、目标位置或输入谱包不合法；包括复制／建暂存失败。谱面的 v2 JSON 指针保留。 |
| `UVSDK002` | `Generate` | 素材注册、本次作用域／句柄、类型值或者提交操作违反作者 API 合同。 |
| `UVSDK003` | `Generate` | 普通生成器异常。 |
| `UVSDK004` | `Serialize` | 构建收尾发现轨道冲突、缺声明、超额或写出失败。 |
| `UVSDK005` | `Publish` | 校验通过但交付目标不可用，例如被另一个进程先创建。 |
| `UVSDK006` | `Cleanup` | 暂存清理失败的警告，含遗留路径；不覆盖原有构建结果。 |

| 情形 | `BuildResult` 与磁盘行为 |
| --- | --- |
| 没有绑定 | 成功时 `Scope=AttachmentPreflight`、`ScriptRelativePath="scene.uvsb"`、`ChartId=null`、`WorkingSet=null`。用 `CheckSourceText` 检查源码，另检查注册 PNG 头、裁口、序列尺寸、MP4 容器和源视频剪段窗口；**不执行整场上下文编译**，不承诺依赖精灵尺寸的世界几何或相对歌曲音频的时间窗通过，拍轨照常可生成。 |
| 绑定有效差分 | 输入谱包必须没有 `storyboard/`；暂存时检查全树为本地普通文件／目录且无链接、路径碰撞。运行 `Build` 前在副本严格解码 `meta.json`，通过 `ValidatePackStructure` 检查**全部声明**的封面、差分文件和解析到的音频是否存在；只深验所选差分及其音频时长，以它的 BPM／偏移建立 `ChartView`，不深验其他差分。新副本的脚本在 `storyboard/scene.uvsb`，索引只绑定该 ID；写出后再用 `CheckPack(stagingDirectory, chartId)`，全包报告无错误且该差分为 `Valid` 才交付 `BoundChartPreflight`。`ChartId` 和 `WorkingSet` 非空。 |
| 有预算警告但无错误 | `Succeeded`，保留警告；不是像素解码、视觉或设备性能通过证明。 |
| 有错误、无效状态、异常或目标已存在 | `Failed`、`Output=null`；不发布暂存产物，不改原谱包或之前交付的目录。已有演出的谱包首版**不合并、不删除原有演出**，明确拒绝。 |
| 发布前取消 | `Cancelled`、`Output=null`，清理本次私有暂存；目标成功生效后返回 `Succeeded`，不再回滚已交付目录。 |

**C# 写出器。** 输出 `storyboard 0`、UTF-8 无 BOM、LF、四空格缩进、末尾一个换行，无多余空行。按头、底色、图像素材、视频素材、裁口、片段定义、普通场景、视频剪段、HUD 块写出。两类素材、裁口与片段定义分别按 ID 序数排序；场景同级按 `(order,id)`，视频剪段按歌曲起点排序，HUD 块按目标名序数、时钟（媒体在前）、起止时间排序。对象内按 `active`、按名称排的 `base`、按名称排的 `track`、`path`、`sequence`、`linear-gradient`、`clip-rect`、子对象的次序写出存在的部分；片段正文有 `repeat` 时先写它。键或区间按时间，序列帧按声明顺序；分数以约分后的值写出，整数不加引号。单文件不再设 2 MiB 或 12,000 节点门槛。连续数用 `double.ToString("R", InvariantCulture)` 后将科学记数法展开为普通十进制，移除末尾小数零，负零写 `0`；颜色为大写十六进制。交给共享语义作最终检查，不用静默降精度来救非法值。同样输入、种子和确定性生成器得到相同脚本字节与素材清单。

**路径基准。** `BuildOutput.RootDirectory` 是已交付目标根，`BuildOutput.ScriptRelativePath` 相对它。`OutputAsset.SourceRelativePath` 相对作者工程，`OutputAsset.ScriptRelativePath` 则**相对生成脚本所在目录**；素材清单按 ID 序数排序；PNG 和 MP4 可以同 ID，此时 PNG 在前，可用路径区分。例如源为 `art/lamp.png`，落盘路径就是脚本旁的 `assets/art/lamp.png`。输出路径也必须通过共享附件约束。源码、SDK、编译产物、作者路径、调试记录和构建结果对象都不写进谱包。

## 7. 用法：普通函数复用，无参数清单

```csharp
static void Build(BuildContext ctx, SceneBuilder scene)
{
    AssetRef orange = ctx.Assets.Register("orange", "art/orange.png");
    AssetRef blue = ctx.Assets.Register("blue", "art/blue.png");

    AddPulse(scene.Bars, "left", BarTime.At(8), orange, 0.8);
    AddPulse(scene.Bars, "right", BarTime.At(10), blue, 0.4);
}

static void AddPulse(RootScope<BarTime, BarDuration> bars,
    string id, BarTime at, ImageRef image, double strength)
{
    BarDuration duration = BarDuration.Fraction(1, 4);
    BarTime zero = BarTime.At(0);
    BarTime end = zero + duration;

    FragmentRef<BarTime> pulse = bars.Fragment($"{id}:pulse", duration, body =>
    {
        body.Sprite("glow", image)
            .Position(960, 300)
            .Active(zero, end)
            .Fade(zero, end, strength, 0, Ease.SineOut);
    });

    PlacementBuilder<BarDuration> placement = bars.Place(id, pulse, at);
    placement.Repeat(4, duration);
}
```

两处使用不同图像和亮度，所以生成两份定义；定义内部都可叫 `glow`。如果图像、数值、正文完全相同，作者可定义一次、多次调用 `Place`。这两种都不需要 `ctx.Params`，也不改变游戏端格式。

下面是按秒对象：标题位置用 `MoveX` 简写，透明度用显式轨。`Key` 的缓动属于到下一个键的区间，因此标题在 `[12400, 14000)` 内保持不透明，到 `14000` 瞬间切成 `0.6` 后再淡出。

```csharp
static void AddTitle(SceneBuilder scene, ImageRef image)
{
    SpriteBuilder<MediaMs> title = scene.Media.Sprite("title", image)
        .Position(-180, 220)
        .Opacity(0)
        .Active(MediaMs.At(12000), MediaMs.At(14600))
        .MoveX(MediaMs.At(12000), MediaMs.At(12400), -180, 960, Ease.CubicOut);

    title.Track(Props.Opacity, t => t
        .Key(MediaMs.At(12000), 0, Ease.SineOut)
        .Key(MediaMs.At(12400), 1, Ease.Step)
        .Key(MediaMs.At(14000), 0.6, Ease.SineIn)
        .Key(MediaMs.At(14600), 0));
}
```

## 8. C++ 入口与后续扩展

[C++ SDK](<../tools/storyboard-sdk-cpp/README.md>) 和 C# SDK 各自生成完整的 UVSB。共同入口接收最终源码，按实际素材声明匹配已登记的快照，做现有预检、绑定与发布。宿主不把 C++ 源码重放到 C# Builder，不改脚本排版；相同夹具按共享采样结果对照，而非要求两种写出器文本相同。游戏端仍只有一个播放器。

| 后续路径 | 复用什么、在哪一层加 | 验收边界 |
| --- | --- | --- |
| **独立 GUI：重生成与错误跳转** | 工作台持有项目修订和生成任务版本，只接受当前版本且通过校验的结果。`BuildDiagnostic.AuthorCall` 非空即可跳作者代码。要在失败时跳生成 UVSB，工作台需接在「写出后、发布前」，保留该任务的只读文本／源映射；首版 `BuildResult` 不返回失败产物。失败保留上次成功预览，标成过期，不默认交付它。 | 编辑期间旧任务迟到不会覆盖新结果；打开项目预览已有产物不运行代码。GUI 不解析 CLI 输出，也不需要通用参数字典。 |
| **独立 GUI：单项覆写／分离** | 覆写挂在「生成完成、规范化写出前」的作者数据上，不反写源码。普通对象用稳定 ID；`Place` 中的对象用原始 `(放置 ID, 从零起的重复索引, 局部对象 ID)`。编辑某轮时，可把该放置分为前段、单轮、后段，保留各轮原起点和兄弟绘制顺序；拆出的 UVSB ID 不回写作者身份。身份缺失或对象类型变化则标为孤立。不对内联 `Clip(...).Repeat(...)` 提供逐轮覆写：现有播放身份不区分它的重复轮次。 | 重生成、删目标、改类型和分离可重开复验；逐轮改动不重排兄弟绘制或改变未编辑轮次，不为此引入运行时覆盖字段。 |
| **库级效果与离线分析** | 网格、圆环、粒子可以用普通函数返回位置／生成普通轨道；音频分析作为作者侧输入产生有时刻的频带值，由效果函数决定映射到高度、位置还是颜色。最终只提交普通 `Track` 或区间助手可表达的键。 | 音频分析与渲染分离；稠密键简化只能显式选择，按同一时刻的属性误差检查，保护阶跃、事件和片段边界。玩家端不运行分析。首版不公开频谱方法或采样格式。 |

首版验收使用原创 Motion Study、Fragment Study 和一套计划 Note 生成场景。比较手写／生成版本在 BPM 切点、重复边界、序列换帧及正倒跳转的取样，检查确定性输出、错误诊断、取消和不覆盖；只改演出不改变 Gameplay Digest。已执行的自动回归和未覆盖边界分别见[接线审计](<archive/reports/2026-12-03-15-storyboard-wiring-audit.md>)与[验证记录](<verification.md>)；这不代表独立 GUI、正式录制或公开发布已经验收。
