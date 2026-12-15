# Storyboard SDK 作者样例

## Ensemble · 离屏合成与实例

[Ensemble.cs](<Ensemble.cs>) 复用 Meridian 生成的 GLB 和图片。两枚菱形用不同材质槽绑定，按相反的进度播放同一骨骼动作。外圈的 24 枚刻度共用网格，跟随两层父节点旋转。中心是朝向镜头的图片平面。贯穿表盘的轴线经过嵌套滤镜和裁切，左侧独立的青色短线用作组外参照。

生成和校验使用以下命令。先按[运行约定](<../../docs/verification.md#运行截图和录屏>)结束残留 Godot。使用新目录，将 `$godot` 设为 Godot 4.7.1 .NET 控制台程序路径。最后一行可省略 FFmpeg 参数，只运行取帧和像素检查。

```powershell
dotnet run --project tools/storyboard-sdk-demo -- .tmp/ensemble --ensemble
$env:GODOT_BIN = $godot
dotnet run --project tools/storyboard-tool -- validate-render .tmp/ensemble --chart switchyard --json
$project = 'tools/storyboard-demo/particles/capture'
$pack = (Resolve-Path .tmp/ensemble).Path
$out = Join-Path (Get-Location) 'tmp_shots/ensemble'
& $godot --path $project --resolution 640x360 -- --ensemble $pack $out (Get-Command ffmpeg).Source
```

成功时打印 `ENSEMBLE_OK`。检查覆盖五次取帧、单帧内多次跳转、失活后返回时的像素一致性、图片比例、父级旋转、实例动作和着色。带 FFmpeg 时另生成 12 秒的 `Ensemble.mp4`。

## Meridian · 3D 动作与 Godot 材质

```powershell
dotnet run --project tools/storyboard-sdk-demo -- .tmp/meridian --stage
dotnet run --project tools/storyboard-tool -- check-pack .tmp/meridian --chart switchyard
```

使用新的输出目录。样片沿用示例差分 ID `switchyard`，音频长 12 秒。[Meridian.cs](<Meridian.cs>) 生成自包含单关节蒙皮 GLB、程序化表盘和立体刻度。留意菱形在 5.625 秒到 7.125 秒之间停住，指针继续转动。随后菱形倒放。写法见[舞台说明](<../../docs/storyboard-stage.md>)。

要自动核对画面，先按[运行约定](<../../docs/verification.md#运行截图和录屏>)结束残留 Godot，再用同版本 .NET 版 Godot 执行独立取帧器。下例的 `$godot` 指向控制台可执行文件。末尾可选 FFmpeg 路径会额外输出 1080p60 MP4。

```powershell
$project = 'tools/storyboard-demo/particles/capture'
dotnet build $project
$pack = (Resolve-Path .tmp/meridian).Path
$out = Join-Path (Get-Location) 'tmp_shots/meridian'
& $godot --path $project --resolution 640x360 -- --stage $pack $out (Get-Command ffmpeg).Source
```

默认 `--stage` 以离线档对 3D 场景做 3840×2160、4× MSAA 采样，再合成到 1080p。切换为 `--stage-standard` 或 `--stage-economy` 可以按游戏对应档位复跑。每次使用新的输出目录。`stage-7.png` 是 1.65 秒的第 99 帧，`stage-1.png` 与 `stage-8.png` 应逐字节相同。另用以下命令单独检查四档的实际视口和透明合成。

```powershell
& $godot --path $project --resolution 640x360 -- --check-stage-quality
```

## Switchyard

在仓库根目录运行（需要支持 `net9.0` 的 .NET SDK）：

```powershell
dotnet run --project tools/storyboard-sdk-demo/StoryboardSdkDemo.csproj -- ./switchyard-example
```

目标目录须不存在，且其父目录已存在。程序会在临时目录生成自制谱面、PCM 音频和两帧 PNG 图集，调用 SDK 校验并交付一份带演出的谱包。无需 Godot、Python 或已有测试谱包。成功后可以在输出目录的 `storyboard/scene.uvsb` 查看生成脚本；通过预检不等于确认游戏画面或设备性能。

作者方法在 [Switchyard.cs](<Switchyard.cs>)：

- 从 `NotesIn` 读取预定音符。轨道决定信号灯的位置和颜色，Hold／Mixer 的 `EndTime` 决定持续亮条何时消失；Mine 不点灯。这里不读取实际命中或判定。
- `Random.ForKey(note.Id)` 给每个信号独立的运动偏移；增加其他灯不会改变它。精灵运动以小节为时钟，图集序列则始终按录音毫秒换帧。
- 复用两份拍格片段；第 2 小节的 BPM 切点将蓝色扫光换为琥珀色。跨越切点的 Hold 亮条仍按拍求值，另一盏状态灯则用 `ToMediaMs` 对齐后固定亮 480 ms。

[Program.cs](<Program.cs>) 只是 .NET 宿主入口，[DemoInput.cs](<DemoInput.cs>) 只负责生成样例输入。真实项目直接提供自己的作者目录和 strict v2 谱包，无需复用样例造谱或音频代码。

## 试用原生游玩界面轨道

```powershell
dotnet run --project tools/storyboard-sdk-demo/StoryboardSdkDemo.csproj -- ./switchyard-hud --hud
```

[样例轨道](<SwitchyardHud.cs>)让左右判定线在开头错峰淡入，中线换色，统计栏和血条随后出现，难度标签渐隐再回归。用 Editor/Internal 客户端游玩生成的谱包；打开 BLEED 才能看到血条，关闭「允许演出改变游玩界面」可对照默认界面，不会关掉原本的 Switchyard 演出。

## 试用错峰和脉冲

```powershell
dotnet run --project tools/storyboard-sdk-demo/StoryboardSdkDemo.csproj -- .tmp/storyboard-demo/sweep-study --sweep
```

先创建 `.tmp/storyboard-demo` 父目录，目标 `sweep-study` 必须不存在。选 `switchyard` 差分，在录音 1.400–1.940 秒观察三盏灯。[样例](<SweepStudy.cs>)中的 `Stagger` 只给每盏灯增加 80 ms 的启动偏移；`Pulse` 只写“40 ms 亮起、60 ms 保持、280 ms 淡出”的透明度轨。到 1.600 秒三盏灯都还在亮。下标只计算偏移，物件 ID 保留 `left / center / right`；助手不延长活动窗。它们是样例内的普通函数，不是新的 SDK 合同或 UVSB 指令。

## 给自己的演出加视频

Switchyard 默认不带视频。把符合[静音单轨 MP4 合同](<../../docs/storyboard-script-spec.md#24-windows-本地单轨视频>)的素材放在自己的作者工程目录，生成器可以这样声明：

```csharp
static void AddVideo(BuildContext ctx, SceneBuilder scene)
{
    var reel = ctx.Assets.RegisterVideo("reel", "video/reel.mp4");
    scene.Video("opening", reel, MediaMs.At(1200), MediaMs.At(3200),
        sourceIn: MediaMs.At(500));
}
```

这段从歌曲 1.2 秒播到 3.2 秒，不含终点。源视频至少需要覆盖前 2.5 秒；歌曲也必须覆盖剪段。SDK 复制原始 MP4，不转码。FFmpeg 只用于已支持的 Windows 本地播放，SDK 构建本身不需要它。差分绑定仍由原有索引完成。
