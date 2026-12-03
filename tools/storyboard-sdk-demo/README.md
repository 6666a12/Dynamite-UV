# Switchyard — Storyboard SDK 作者样例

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
