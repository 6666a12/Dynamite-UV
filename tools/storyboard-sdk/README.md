# UV Storyboard C# SDK

在可信本地 .NET 项目中编写生成器，把素材、对象和轨道写成现有的 `.uvsb`。不需要 Godot、工程素材表或参数 JSON；游戏不执行作者程序集。

- [舞台与组滤镜](<../../docs/storyboard-stage.md>) 和 [Ensemble 示例](<../storyboard-sdk-demo/Ensemble.cs>) 包含 `Filter`、`Node`、`Instances`、`ImagePlane`、`Surface` 与 `Slot`。
- [完整 API 与失败合同](<../../docs/storyboard-sdk-v1.md>)
- [可直接运行的原创 Switchyard 示例](<../storyboard-sdk-demo/README.md>)
- [下一阶段短方法评估](<../../docs/storyboard-editor-plan.md#作者短方法评估>)

## 最小调用

让 `net9.0` 或可引用它的控制台项目引用 [SDK 项目](<StoryboardSdk.csproj>)。目标目录必须不存在且父目录已存在；不要把它放在作者工程目录或输入谱包内部。

```csharp
using DynamiteUniverse.Storyboard.Sdk;

var result = StoryboardBuild.Run(
    new BuildRequest(Path.GetFullPath(args[0]), Path.GetFullPath(args[1])),
    (ctx, scene) =>
    {
        var logo = ctx.Assets.Register("logo", "art/logo.png");
        var start = MediaMs.At(1000);
        var end = MediaMs.At(1600);
        scene.Media.Sprite("title", logo)
            .Position(960, 300)
            .Active(start, end)
            .Fade(start, end, 0.8, 0, Ease.SineOut);
    });

foreach (var diagnostic in result.Diagnostics)
    Console.Error.WriteLine($"{diagnostic.Phase}: {diagnostic.Detail}");
if (result.Output is { } output)
    Console.WriteLine(Path.Combine(output.RootDirectory, output.ScriptRelativePath));
return result.Status == BuildStatus.Succeeded ? 0 : 1;
```

上述例子只出一个附件目录，包含脚本和依赖 PNG。传 `Binding: new ChartBinding(absolutePackPath, exactChartId)` 则从无现有演出的 strict v2 本地谱包生成新副本，先按选中差分预检，仍不改原包。发布依赖平台及文件系统提供同目录、原子且不覆盖的移动操作；不可用时失败。首轮验证只在 Windows 执行。

生成器与 `Clip`、`Fragment`、`Track`、`Path` 等正文回调都是同步接口，不接受 `async void`。正文异常即使被外层生成器捕获，构建也不会交付部分草稿。若无法删除私有暂存目录，宿主会收到 `Cleanup` 阶段的 `UVSDK006` 警告及遗留路径，原有成功、失败或取消状态不变。

## 锚点与图集

```csharp
scene.Bars.PlaceAnchors("pulse", flash, chart.BeatGrid(from, until).Select(PlacementAnchor.Beat));
var indicator = scene.GridSequence("indicator", atlas, new GridSheet(12, 8, 32, 32, 4, 2, 2, 2),
    [5, 0, 5], SequenceMs.Fraction(1000, 3), SequencePlayback.Loop);
```

`PlaceAnchors` 也可取 `PlacementAnchor.Note` 或自定义的 `PlacementAnchor<T>`，并用 `AnchoredPlacement<T>` 为每个锚点选择片段和绘制顺序。每个 `prefix:key` 是独立放置，不会自动重复。`GridSequence` 按给定格号播放；重复格号复用裁口，空输入和越界报错。详见[稳定锚点](<../../docs/storyboard-sdk-v1.md#按稳定锚点放置片段>)和[规则图集](<../../docs/storyboard-sdk-v1.md#规则图集转序列>)。

## 原生游玩界面覆盖

`scene.Hud(target, from, until)` 可为统计栏、BLEED 血条、三条判定线和难度标签写透明度或颜色关键帧。支持歌曲毫秒和精确小节时间，窗口结束恢复游戏原样。见[接口与示例](<../../docs/storyboard-sdk-v1.md#原生游玩界面>)。

## 静音 MP4

```csharp
var reel = ctx.Assets.RegisterVideo("reel", "video/reel.mp4");
var info = ctx.Assets.Info(reel); // Codec, Width, Height, exact frame rate, frame count
scene.Video("opening", reel, MediaMs.At(1200), MediaMs.At(3200),
    sourceIn: MediaMs.At(500));
```

`scene.Video` 声明顶层剪段。这里在歌曲 `[1.2, 3.2)` 秒播放视频 `[0.5, 2.5)` 秒。SDK 复用[静音单轨 MP4 校验](<../../docs/storyboard-script-spec.md#24-windows-本地单轨视频>)，不需要 FFmpeg，不做转码。素材路径相对作者工程，生成的脚本通过 `video-asset` 引用随包复制的原始素材。生成带绑定的副本时仍使用 `storyboard/index.json`，不修改 `meta.json`。现有播放平台和限制不变。

预算警告不阻止交付。PNG 只验证头和尺寸，MP4 只验容器，不替代完整解码、Godot 画面或设备性能验收。作者 C# 拥有普通本地代码的权限；SDK 不编译、不沙箱化，也不自动运行第三方工程。
