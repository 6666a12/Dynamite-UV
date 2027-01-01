# UV Storyboard C++ SDK

用 C++ 或 [C#](<../storyboard-sdk/README.md>) 都可以直接生成完整的 `.uvsb`。C++ 作者程序自行写出 UVSB 源码（包括素材声明）；.NET 宿主提供谱面查询、素材登记和随机数服务，收到源码后只做共享预检、素材复制、可选绑定和发布，原样保存源码，不重建 C# Builder。玩家端只读取 UVSB 和素材，不执行 C++，也不需要安装编译器。

## 材质和 GLB 动作

矩形调用 `.scene3d()` 创建独立舞台，`.model(id, file, animation, shader)` 导入模型，`.progress()` 写动作轨。精灵和矩形也可直接用 `.material(path)`。部件通过 `.track()`、`.texture()` 和 `.uniform()` 控制实例。组调用 `.filter(id, shader)` 叠加离屏处理。舞台使用 `.node()`、`.parent()` 组织层级，`.define_mesh()`、`.define_model()`、`.instances()` 复用资源，`.surface()`、`.paint()`、`.slot()` 指定材质。可运行 [parity_worker.cpp](<examples/parity_worker.cpp>)，时间语义和资源限制见[舞台说明](<../../docs/storyboard-stage.md>)。

## 最小例子

```cpp
#include <storyboard/storyboard.hpp>
using namespace storyboard;

int main() {
    return run([](context& ctx, scene& sb) {
        auto logo = ctx.assets().register_image("logo", "art/logo.png");
        sb.media().sprite("intro", logo)
            .position(960, 310)
            .active(media_ms{0}, media_ms{1600})
            .fade(media_ms{1000}, media_ms{1600}, 1, 0, ease::sine_out);
    });
}
```

例如在仓库根下，把文件存为 `author.cpp`，作者目录为 `my-project`（里面有 `art/logo.png`）：

```powershell
clang++ -std=c++20 -O2 -I tools/storyboard-sdk-cpp/include author.cpp -o author.exe
dotnet run --project tools/storyboard-sdk-cpp/host/StoryboardCppHost.csproj -- `
  ./author.exe ./my-project ./my-output
```

CMake 工程也可以用 `add_subdirectory` 引入 [SDK 目录](<./>)，再把作者程序链接到 `du::storyboard` 接口目标；头文件本身没有第三方依赖。

上例只交付演出目录。若还要按差分预检并生成独立谱包，附加 `--pack ./my-pack --chart exact-chart-id`。输入必须是没有 `storyboard/` 的 strict v2 本地谱包；宿主不覆盖任何原目录，在输出中沿用现有 `storyboard/index.json`。可选 `--seed <uint64>`（默认 `0`）和 `--timeout-ms <1..300000>`（默认 `30000`）。目标必须不存在，且和作者工程、原谱包分开。退出码 `0` 成功，`1` 构建失败（含 worker 超时），`2` 参数错误，`130` 用户取消。

## 作者接口

- 两种根作用域：`sb.media()` 用 `media_ms`／`ms_duration`，`sb.bars()` 用 `bar_time`／`bar_duration`。组继承父时钟；`clip`／`fragment` 的正文以局部零开始。可用精灵（含图集序列）、矩形／椭圆、组、裁切、路径、渐变、片段放置与重复，以及现有关键帧和缓动。属性、关键帧和自己编写的 C++ 函数均在生成期处理。
- 素材使用相对作者根的路径，注册时由 C# SDK 预检并暂存；只写出使用的 PNG、MP4。视频剪段按歌曲毫秒安排，HUD 用独立颜色和不透明度轨，语义与[手写 UVSB](<../../docs/storyboard-script-spec.md>)相同。
- `.track(props::position_x, …)` 可用 `.segment(from, until, start_value, end_value, easing, progress_from, progress_until)` 写相接的硬切或截取原缓动；同轨不能混用 `.key()`，也不能重叠。`.track(props::blend, …)` 用 `blend_mode::normal`／`blend_mode::add` 作离散切换；静态 `.blend()` 仍可用作基值。
- `sequence::loop({frame::of(a, sequence_ms{1000, 3}), frame::of(b, ms_duration{80})}, sequence_ms{25, 2})` 写精确分数帧长，并在开始时从 `25/2` 毫秒接着播。`sequence::once_hold` 用法相同；旧整数帧调用保持有效。
- 绑定后可读 `ctx.chart()` 的精确拍位、音符和 BPM，以及带显式取整方式的媒体位置换算；不绑定时返回空。`ctx.random().for_key(key).next_unit()` 直接使用同一个 C# 确定性随机序列。同样的值和操作得到相同的脚本；作者自己调用的数学库不承诺跨编译器逐位相同。
- 进程标准输入／输出专用于[作者协议 v3](<PROTOCOL.md>)，日志写 stderr；旧 worker 必须重新编译，UVSB 版本不变。失败不发布；UVSB 校验错误直接指向 C++ 写出的源码行列，当前不映射回任意 C++ 表达式。

**只运行你信任的代码。** 当前运行显式选择的原生可执行文件，继承当前用户权限；子进程和超时机制不是文件、网络或系统调用沙箱。不要运行下载谱包里的 EXE。宿主不自动编译、下载工具或运行谱包附件；SDK 不含独立编辑器、WASM 隔离、录制或通用 OSB 导入器。

## 锚点与图集

```cpp
const auto beats = chart->beat_grid(from, until);
sb.bars().place_anchors("pulse", flash, beats | std::views::transform(placement_anchor<bar_time>::beat));
auto indicator = sb.grid_sequence("indicator", atlas, {12, 8, 32, 32, 4, 2, 2, 2},
    {5, 0, 5}, sequence_ms{1000, 3}, sequence_playback::loop);
```

自定义 `placement_anchor<T>{key, time}` 或用 `placement_anchor<bar_time>::note(note)`；`anchored_placement<T>{anchor, fragment, order}` 可逐项选择片段及绘制顺序。每个 `prefix:key` 是独立放置，不会自动重复。图集格号从零起，按行由左到右编号；播放顺序可以任意排列或复用格号，不会跳过越界格。详见[稳定锚点](<../../docs/storyboard-sdk-v1.md#按稳定锚点放置片段>)和[规则图集](<../../docs/storyboard-sdk-v1.md#规则图集转序列>)。

## 已烘焙文字

`#include <storyboard/text.hpp>` 后，用 `text::load_plan("Verse")` 读取[文字烘焙工具](<../storyboard-text/README.md>)发布的交接目录，再用 `text::place_line` 放置。返回组和其下所有图层都在 `[from, until)` 生效，后来加到组内的元素也受组时间窗限制。资源 ID 为 `text-png:` 加项目相对 PNG 路径原始 UTF-8 的 SHA-256（小写十六进制）；同一项目可以同时用多个目录里的同像素 PNG。组名使用普通场景 ID 规则；派生图层名超过 128 个 UTF-16 单元时，两端都按其 UTF-8 字节取相同的稳定短名。

[可运行例子](<examples/text_worker.cpp>)读取 `generated/layers.tsv`。CMake 设置 `DU_STORYBOARD_CPP_BUILD_EXAMPLE=ON` 后可构建 `du_storyboard_text_example`。

## 双语言回归

```powershell
python -B tools/storyboard-sdk-cpp/examples/run_parity.py --cxx clang++ --work-dir .tmp/cpp-storyboard-parity
python -B tools/storyboard-sdk-cpp/tests/check_transport.py --compiler clang++
python -B tools/storyboard-sdk-cpp/tests/check_text_parity.py --compiler clang++
```

Windows CI 的文字专项使用同一套 Visual Studio 提供的 MSVC 和标准库。在 x64 Developer PowerShell 中运行 `python -B tools/storyboard-sdk-cpp/tests/check_text_parity.py --compiler cl` 可复验该步骤。使用面向 MSVC 的 Clang 时，版本须满足已安装标准库的要求。

[双语言样例](<examples/>)在原创严格 v2 谱包上用共享播放器采样比较两份独立写出的 UVSB，核对绘制、稳定锚点、分数帧、HUD、视频及纹理窗口；绑定索引、素材和谱面文件逐字节比较。两份 UVSB 不要求字节相同。协议回归另验证宿主按原字节发布合法的非规范排版。文字专项另用固定的两层 PNG/清单夹具（不需要 Python 字体依赖），经实际宿主发布，在另一个绝对工程位置复用两个烘焙目录，比较层序、逆缩放、长 Unicode ID、组的时间边界和导出的 PNG，并运行文字示例。以上检查均不需要 Godot 或 FFmpeg。

## 全曲本地样例

[Omega ProtocoL](<examples/omega-protocol/README.md>) 演示用 C++ SDK 转录一首完整赛事背景演出。本地素材从官方赛事包准备，不随仓库或 Public 发行。
