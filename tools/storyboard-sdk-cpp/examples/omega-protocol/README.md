# Omega ProtocoL · 全曲本地转录

[MWC 7K 2026 Grand Finals Hybrid 3：Genesis — Omega ProtocoL（Remuring）](https://osu.ppy.sh/beatmapsets/2508606#mania/5525535) 的背景演出。这里的 C++20 作者程序只针对赛事版这一首，不是通用 OSB 转换器。官方源码、音乐、图像和生成包不随代码分发，不用于 Public、商店或公开样例。请从 [赛事官方下载页](https://osu.ppy.sh/wiki/en/Tournaments/MWC/2026_7K#grand-finals) 取得原包。

## 本地复跑

以下命令在仓库根目录运行。需要 .NET SDK、C++20 和 Python 3.10+；用已安装的 Pillow（优先）或 PATH 上的 FFmpeg 把 8 张 JPEG 转为 PNG，不改尺寸。赛事 ZIP 自行保存到忽略目录。复跑请换一个没有 `author`、`base-pack` 或 `result` 子目录的工作目录。

```powershell
$work = '.tmp/omega-rehearsal-run'
$pool = '.tmp/osu-storyboard-candidates/mwc7k-gf.zip'
$example = 'tools/storyboard-sdk-cpp/examples/omega-protocol'
python -B "$example/prepare.py" --pool $pool --work-dir $work
clang++ -std=c++20 -O2 -Wall -Wextra -Wpedantic -I tools/storyboard-sdk-cpp/include "$example/author.cpp" -o "$work/omega-worker.exe"
dotnet run -c Release --project tools/storyboard-sdk-cpp/host -- `
  "$work/omega-worker.exe" "$work/author" "$work/result" --pack "$work/base-pack" --chart omega-rehearsal
dotnet run --project tools/storyboard-tool -- check-pack "$work/result" --chart omega-rehearsal
dotnet run --project "$example/verification" -- "$work/result"
```

[准备脚本](<prepare.py>)按官方内层 OSZ 的 SHA-256 核对来源，输出作者素材和严格 v2 基础包。[C++ 作者程序](<author.cpp>)使用同一个 SDK 输出、绑定、预检。结果目录可作为受控本地差分包使用。试听与演出都用原音频；为方便游玩，另写了一张跟随原 BPM（190 BPM、1.270 秒起拍）的简易三轨练习谱，**没有转录 7K 音符或玩法**。脚本采用歌曲毫秒，不因练习谱的拍点或用户判定偏移而重新定时。

## 对照说明

- 181 个有指令的源对象全部保留。三个空声明不绘制，其中一个按 [osu! 的背景替换规则](https://github.com/ppy/osu/blob/master/osu.Game/Storyboards/Storyboard.cs)隐藏原生曲绘，所以用黑底。首个对象 1.263 秒出现，最后一帧淡出在 171.789 秒完成；保留音频直到自然结尾（约 173.166 秒）。
- 使用原有 Background 层的声明顺序；单个组把宽屏源坐标映射到 1920×1080。把 OSB 度量转换为 UVSB 枢轴、度数、缩放和透明度轨；`P` 的加色和翻转在本曲都于可见前生效，不需新增动态混合。保留 [osu! 的属性初值](https://github.com/ppy/osu/blob/master/osu.Game/Storyboards/StoryboardSprite.cs) 和 [首帧相位](https://github.com/ppy/osu/blob/master/osu.Game/Storyboards/Drawables/DrawableStoryboardAnimation.cs)。
- 两条滑动条带在循环边界需要瞬时重置坐标，用不重叠的几段精灵保留同刻断点，不用重复关键帧。连续往返的缩放和位置循环保留常规出向缓动。30 帧骷髅序列按原来的 30 ms/帧循环，各精灵独立起算。一个片段在最终透明端点还有一次染色跳变，此不可见值不单独表达。
- [独立检查](<verification/Program.cs>)在运行时采样器断言坐标、线性 RGB、缓动、半开边界、循环和掉帧无关的序列相位，并逐毫秒扫描可见对象覆盖。它不能代替 Godot 像素对照或玩家目测。原音频与图像只能保存在经过控制的本地测试环境。
