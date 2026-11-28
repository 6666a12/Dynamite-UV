# 2026-11-27 · Prism Relay Windows 性能与像素基线

> 归档：流式接入前的历史样片、逐项数据和像素对照。 当前入口见[运行时](<../../storyboard-runtime.md>)。

## Windows 样片与性能

下方 2026-11-27 表格与像素对照是流式接入**前**的历史证据；流式回归见[验证记录](<../../verification.md#2026-11-28--storyboard-审查修复与流式驻留>)。样片为原创合成音乐与原创图形。同一首 20.4 秒音乐、同一谱面，分别用 `title-only`、`demo-keep` 和 `demo-replace` 看标题入场、背景差异、带节拍的加色脉冲、路径、图集换帧和倾斜裁切；用 100／500／1500 个同时活动的 18×18 同纹理旋转 Sprite 看扩展成本。截图与录屏走真实 Gameplay 场景，Auto 不写成绩；固定 60 FPS 的视频仅用于看画面，不作为真实帧率数据。

### 复跑

先按[运行约定](../../verification.md#运行截图和录屏)结束残留两个 Mono Godot 进程。确认设置中 Storyboard 与完整动效已开。测试程序只通过已有 Editor/Internal 验证入口选谱；Off 对照增加一次局部跳过，不写玩家偏好。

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

### 实测，2026-11-27

Ryzen 9 7940HX、RTX 4060 Laptop GPU；Windows、Godot 4.7.1 Mono Debug、Vulkan Forward Mobile、1280×720 窗口（舞台逻辑 1920×1080）、关闭 VSync 和 FPS 上限。每档三次独立进程，取各次统计量的中位数；不是同一帧内 GPU 单独耗时。

| 同屏 Sprite | 平均 FPS 的中位数 | 帧间隔 P95 的中位数 | Storyboard 更新 P95 的中位数 | 脚本字节 | KDL 解析 P50 / 编译 P50 |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 0（关闭） | 481.31 | 3.20 ms | 无 | 不读 | 不执行 |
| 100 | 400.13 | 3.63 ms | 0.14 ms | 21,238 | 38.98 / 20.12 ms |
| 500 | 321.70 | 4.41 ms | 0.50 ms | 105,548 | 54.94 / 23.57 ms |
| 1500 | 196.09 | 6.63 ms | 1.70 ms | 316,229 | 98.72 / 26.82 ms |

完整 `demo-replace` 一次本地单独截图进程的冷加载：8,758 字节，读取＋UTF-8 0.44 ms、KDL 解析与校验 47.62 ms、素材预检 6.46 ms、编译 24.38 ms、PNG 解码及 Godot 纹理创建约 59.90 ms（含独立裁口的纹理）；数字包含各阶段首轮 JIT，不是 KDL 解释器的热态单独速度。在桌面机上，本批 1500 个小 Sprite 的吞吐较 Off 中位数约低 59%，不能外推到手机，也不能外推到大量大图透明叠加、很多材质切换或复杂裁切。Off 和 On 的底纹不同；比较三个 On 档位时底色、素材尺寸与图层模式相同。图集为避免串色在加载阶段裁成独立纹理，和根素材一同计入像素预算。

### 优化后的 A/B

纯采样优化以 5 次 Release 交错运行复测：**101.86 → 82.95 µs/sample（−18.6%）**，仍为 0 managed bytes、相同 8,174,880 draw items 和 checksum。真实 Godot A/B 使用同一 1280×720、Vulkan Mobile、关闭 VSync／FPS 上限、100% 演出亮度；`verify_windows.py bench --compare-batch --rounds 3` 将逐 Sprite 和批绘交错执行，且验证实际实例数与批次数。批绘仅在 Forward Mobile 启用：整个相邻状态段至少 32 个、同纹理、普通 Alpha、无裁切才生效；Add、形状、裁切、混合纹理段和短片段保留直接绘制。实例容量不超过最大绘制项数的两倍，超预算回退。

| 同屏 Sprite | FPS：直接 → 批绘 | 帧间隔 P95：直接 → 批绘 | Storyboard 更新 P95：直接 → 批绘 |
| ---: | ---: | ---: | ---: |
| 关闭（普通舞台参考） | 476.46 | 3.21 ms | — |
| 100 | 431.73 → 441.45 | 3.50 → 3.41 ms | 0.108 → 0.153 ms |
| 500 | 338.08 → 369.00 | 4.18 → 3.94 ms | 0.416 → 0.616 ms |
| 1500 | 208.20 → 242.51 | 6.29 → 5.60 ms | 1.383 → 2.035 ms |

每列为每次统计量的三次独立进程中位数，两种绘制都使用优化后的求值器。1500 档在三组直接/批绘中均提速，FPS 中位数增 **16.5%**，帧间隔 P95 降 **10.9%**。更新更贵，因为它现在也打包并提交缓冲；整帧仍更快。该场景的 Sprite 同纹理且都较小，不能外推到 Android、复杂裁切或大面积透明重叠。

这一批的 Off 不是逐项 Storyboard 渲染，而是普通游戏背景；因此它只适合作为整场设备吞吐参考，不把差值全部归因于 Storyboard。`STORYBOARD_BENCH` 的 FPS 是由相邻 `_Process` 的真实间隔计算的整局吞吐，无法分离 GPU 和脚本；`update_p95_ms` 只计更新，批绘时还计入打包和提交实例缓冲。后续若要定位 GPU 时间，需补 viewport Canvas draw calls／GPU measured time，以及背景一致的零 Sprite 对照。

实例批绘资源在离场时释放；单位四边形与每实例颜色保留变换、色调和透明度。Windows 同帧像素专项用两段各 48 个着色、旋转、翻转及半透明重叠的 Sprite，两段分别用双线性／最近点采样，中间穿插 Add 图形；在 100% 与 45% 亮度时，取覆盖两段的 1000×270 ROI，直接与实例路径逐像素一致。另验证 0% 的替换底色仍全黑不透、`keep` 的默认背景及判定线的取样点不受亮度影响。

普通玩法渲染下一步先测密集 Note／Hold，而不是从本样本的六个 Active Note 推断。优先候选是将每帧不变的 BPM／Scroll 投影输入从每个 Note/连段提取出来，以及避免已保持接触的 Hold 重复提交相同 shader 参数；本轮没有改这两条路径。

统计 `STORYBOARD_LOAD` 分别记录读取／UTF-8 解码、KDL 解析和语义校验、图片预检、时间／图集编译和 PNG／纹理创建提交的墙钟时间。GPU 实际上传可能在后续，不从这些数字推断显存上传时间。`STORYBOARD_BENCH` 从媒体 4.25 到 15.75 秒记录真实 `_Process` 间隔及 Storyboard 更新 P95；后者不包含随后由 Godot 调度的 `_Draw` 与 GPU 工作。帧间隔反映完整游戏的吞吐，不是孤立的 GPU 耗时。日志中的 `max_items` 是采样出的同时活动项，`max_runs` 是相邻混合/过滤组，不是 GPU draw call 数量。
