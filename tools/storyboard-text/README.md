# Storyboard 富文本作者工具

这是独立的 **作者侧**模块。C# `DynamiteUniverse.Storyboard.Text` 调用同一套本地 HarfBuzz / FreeType / Pillow 栅格器，输出裁紧的 PNG。C# 和 C++ 场景只把这些图作为普通 Sprite 放置；游戏无需安装字体、Python 或新增 UVSB 指令。没有手写 UVSB 或工程 DSL，也未接入图形化编辑器。本切片不增加新歌词动画、字形选择器、交替落点或字幕容器。现有 [Type Study](<../storyboard-demo/README.md#type-study-title-typewriter-word-highlight-and-karaoke>)是先前独立的样片，不属于本工具 API。

## 本机跑通

从仓库根目录运行；例子用仓库已经记录来源的思源黑体 Regular/Bold 和 Space Grotesk Medium。可以在 `--typography <python>` 后加三条自己的 **本地静态 `.ttf`/`.otf`** 路径（正文、粗体、英文字体）；前两款需覆盖样片里的中文。不要把没有分发权限的字体放进共享作者工程。生成的谱包只带纹理和 UVSB，不打包原字体、文字描述及烘焙清单，字体对作品输出的使用仍须符合许可。

```powershell
python -m venv .tmp/uv-text-venv
$py = (Resolve-Path .tmp/uv-text-venv/Scripts/python.exe).Path
& $py -m pip install -r tools/storyboard-text/requirements.txt
& $py -B tools/storyboard-text/test_bake.py
dotnet run --project tools/storyboard-sdk-demo -- .tmp/typography-gallery --typography $py
dotnet run --project tools/core-tests -- --storyboard-typography .tmp/typography-gallery
```

Lumen Type Foundry 绑定到该独立包中的 `switchyard` 差分。六种文字能力对照加一段绘制顺序演示，完整生成逻辑在[作者样例](<../storyboard-sdk-demo/TypographyGallery.cs>)。

## 在自己的 C# 项目中用

引用 [StoryboardText.csproj](<StoryboardText.csproj>)。字体路径相对同一个作者工程根，使用 `/`，不通过系统已安装字体名称查找。登记相对路径的 `FontFace`、`TypeStyle` 和不可变 `PaintStack`；行内片段可单独替换字设和外观。字号、字距、基线偏移、笔画半径都是逻辑 px，正基线偏移向下。`Alignment` 的锚点根据排版 advance，裁切根据实际字墨；外阴影加大不重定位整行。

```csharp
using DynamiteUniverse.Storyboard.Text;
using DynamiteUniverse.Storyboard.Sdk;

var regular = new TypeStyle(new FontFace("fonts/Book-Regular.otf"), 46);
var display = new TypeStyle(new FontFace("fonts/Display.ttf"), 92, Tracking: 3, BaselineOffset: -8);
var look = PaintStack.BackToFront(
    PaintLayer.Shadow("shadow", new(15, 25, 65, 230), 6, 9, 4),
    PaintLayer.Stroke("edge", new(120, 100, 230), 5),
    PaintLayer.Fill("face", new(240, 251, 255)));
var title = new TextLine("intro", regular, look,
    new("caption", "在这里 "),
    new("mark", "LUMEN", display, look.Replace("face", PaintLayer.Gradient(
        "face", new(86, 240, 220), new(188, 154, 255)) with { Independent = true })))
    { Alignment = TextAlignment.Center, RasterScale = 2 };
var baked = await TextBake.RunAsync(projectDirectory, "generated", toolchain, [title]);
// 在 StoryboardBuild.Run 的同步正文中：
var placed = baked.Place(context.Assets, scene.Media, "intro", "opening", new(960, 400),
    MediaMs.At(0), MediaMs.At(4000));
placed.Layer(TextLayerKey.InSpan("mark", "face")).Opacity(0)
    .Fade(MediaMs.At(400), MediaMs.At(850), 0, 1, Ease.SineOut);
```

`TextToolchain` 显式提供本地 Python 和受信任的 [bake.py](<bake.py>)绝对路径；`TextBake.RunAsync` 在工程根的私有暂存中烘焙，成功才新建指定生成子目录，不覆盖旧文件。烘焙后时间、落点和独立图层的普通 UVSB 属性可调整，不必重烘像素；当前没有跨构建持久缓存。单个烘焙目录内按最终像素哈希复用 PNG；场景资源 ID 为 `text-png:` 加上原格式项目相对 PNG 路径（含目录、`/` 和扩展名）的 UTF-8 SHA-256 小写十六进制，不折叠大小写、不包含工程绝对位置。不同烘焙目录可同时使用相同像素；目录名不能是 `AUX`、`COM1` 等保留设备名。返回的文字组及其子图层均遵循 `[from, until)`。静态相邻层在允许的情况下预合成；`Independent` 阻止它被合入，代价是独立纹理和绘制项。整行 `Back`/`Front` 以整行字墨为源；局部层以片段（或可合并片段）为源。辉光默认不是给上一层的成品再加光。局部渐变每段重启，行渐变在相同 advance 坐标连续。整组移动属于普通组变换；当前不提供离屏组透明度。

支持横排 LTR、显式单行、简体中英混排、静态字面和有 `fvar` 轴的独立 TTF／OTF；可放置多个行形成双行布局。无系统字体回退、自动折行、RTL、竖排、表情彩字和字体集合。字号 1–512 px，烘焙 1×/2×，每份最多 128 行、每行 64 片段、每栈 16 层；每张输出 PNG 编码后不得超过 16 MiB，超限时整批不发布。切换字体、字号或轴之前先检查整行字素边界（含印度文字的辅音连缀），同一整形段再按 HarfBuzz 的字形簇检查跨样式连字。无法安全拆分时会指出片段，不切半个字。字体风险和授权按可信本地作者输入处理，这个构建不是沙箱。

## 字芯材质与可变字体轴

| API | 行为 |
| --- | --- |
| `Gradient(id, vector, space, stops...)` | 2–32 个 RGBA 色标，必须从 0 到 1 严格递增。向量用归一化字面框的两个点（左上为 0,0），沿行或片段的排版 advance 与字体纵向度量取坐标；端点之外延用端色。不依赖裁切后的贴图范围。老的双色 API 仍为水平渐变。 |
| `InnerStroke(id, color, width)` | 以逻辑像素向字芯内部画边，包括字母 `O` 的孔边，但不进孔、也不扩大字墨。通常放在填充之后；原 `Stroke` 仍是外描边。 |
| `Bitmap(id, projectRelativePng, fit, space)` | 取项目内单帧 PNG 的 RGBA，按字芯 Alpha 裁切。`Cover` 等比铺满再居中裁切；`Contain` 等比完整显示、留边透明，可由底层填色；`Stretch` 拉伸。源图单张 ≤4096 px 每边、≤8 Mi 像素、文件 ≤16 MiB；每次烘焙还受总量限制。 |
| `Pattern(id, kind, baseColor, accent, period, strength, space)` | 内置细颗粒 `Grain`、拉丝 `Brushed`、网点 `Dots`、扫描线 `Scanlines`、窄高光 `Glint`；可以调主色、辅色、逻辑间距与强度，不需要源图。是静态烘焙纹理，不是运行时 Shader，颗粒可重复生成。 |
| `type.WithAxes(new FontAxis("wght", 650))` | 按字体真实设计坐标整形和栅格化。可一次设置多个轴，支持小数，未指定的用字体默认值，不需要它有任何特定轴。此处改变轴需要重烘，不能给已生成的 PNG 动态改轴。 |

**严格轴行为**：仅不指定轴时使用默认实例。显式轴用在静态字体上，即使值写成常见的 `400`，也会失败。未知标签、重复、非有限数和超出字体声明的范围同样拒绝，不猜轴、不钳制、不静默回退；字体相关的诊断标出行、片段、字体路径和轴。失败不发布生成目录。OpenType 的作者开关（连字、等宽数字、风格组、语言本地化等）依然[暂缓](<../../docs/storyboard-typography-plan.md#字体输入与字重>)，默认整形不变。

### Chromatic Type Lab 复跑

可直接传自己的 variable TTF／OTF（样例固定对照 `wght` 400／650／900，故须覆盖这三个值）和静态项目 PNG。也可用仓库已有的 OFL Orbitron 做默认试片；本地解包 WOFF2 仅是准备示例，不给生产烘焙器增加对 WOFF2 或 `fontTools` 的依赖。

```powershell
& $py -m pip install -r tools/storyboard-text/requirements-test.txt 'brotli==1.2.0'
& $py -B -m unittest discover -s tools/storyboard-text -p 'test_*.py'
& $py -B tools/storyboard-sdk-demo/material_inputs.py .tmp/chromatic-inputs
dotnet run --project tools/storyboard-sdk-demo -- .tmp/chromatic-type-lab --typography-materials $py .tmp/chromatic-inputs/Orbitron-Variable.ttf .tmp/chromatic-inputs/circuit-foil.png
dotnet run --project tools/core-tests -- --storyboard-typography-materials .tmp/chromatic-type-lab
```

样例段落依次对照水平与斜向多色标、无边／内边／外边、三种图片适配、五种内置质感及三个真实字重。`--typography-materials-plan` 只输出 C++ 可接的烘焙目录。带有相同内容和设置的 C++ 交付无需改 worker 协议。两种构建都不会把源图、字体或栅格请求发送到游戏包。

## C++ 复用同一烘焙

当前 C++ 适配层消费同一个烘焙产物，而不是重新实现字体整形或 C++ 声明构建器。作者目录中的 `layers.tsv` 是内部交接，不由用户维护。先用 C# 作者端 `--typography-plan`（或自己的 `TextBake.RunAsync`）输出 PNG 和交接清单，再走现有 C++ worker 构建。

```powershell
New-Item -ItemType Directory -Path .tmp/typography-cpp -Force | Out-Null
dotnet run --project tools/storyboard-sdk-demo -- .tmp/typography-cpp/generated --typography-plan $py
clang++ -std=c++20 -I tools/storyboard-sdk-cpp/include tools/storyboard-sdk-cpp/examples/text_worker.cpp -o .tmp/text-worker.exe
dotnet run --project tools/storyboard-sdk-cpp/host -- .tmp/text-worker.exe .tmp/typography-cpp .tmp/typography-cpp-result
```

见 [C++ 适配头](<../storyboard-sdk-cpp/include/storyboard/text.hpp>)和[作者示例](<../storyboard-sdk-cpp/examples/text_worker.cpp>)。现有 C++ worker 协议未改；宿主仍做同一套资源登记、预检和不覆盖发布。
