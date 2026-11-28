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
