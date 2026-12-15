# UVSB 0 · Godot 材质与 3D 舞台

这套扩展用于 Editor/Internal 的可信本地目录谱包。现有 [Storyboard 运行条件](<storyboard-runtime.md>)继续生效。作者用 C#、C++ 或手写 UVSB，游戏与独立 Godot 预览消费同一份采样结果。脚本和素材可在 [Meridian 示例](<../tools/storyboard-sdk-demo/Meridian.cs>)中找到生成方法。

## 用轨道控制 GLB 动作

下面是从 Meridian 简化出来的场景。将它与该样例生成的 `assets/` 放在同一目录。透明视口在 1920×1080 演出画布中央，视口内是一个有骨骼动画的菱形。

```kdl
storyboard 0
shape "orrery" kind="rect" width=1280 height=720 clock="bar" {
    active from="0" until="7"
    base "position.x" 960
    base "position.y" 540
    scene3d {
        camera "lens" { base "z" 6 }
        model "diamond" file="assets/diamond.glb" animation="Lift" shader="assets/enamel.gdshader" {
            base "u.gold" 1
            track "progress" {
                key at="0" value=0
                key at="3" value=1
                key at="4" value=1
                key at="7" value=0
            }
        }
    }
}
```

`animation` 选择一个具名动作，`progress` 指定此时要显示的姿态。0 取动作开头，1 取结尾。第 0 到 3 小节正放，第 3 到 4 小节停在最后一帧，随后倒放。外层 `active` 的终点不显示。要看到倒放回到起点后的静止姿态，把 `until` 往后移。

- 未选择动作时显示导入姿态，不能写 `progress`。选了动作但没有进度轨时取基值，默认 0。可以写 `base "progress" 0.5` 定格在中点。
- 每个部件的 `base` 和 `track` 沿用外层时钟与[关键帧、区间和缓动规则](<storyboard-script-spec.md>)。进度端点只能写 0 到 1，缓动超调会限制到这个范围。相邻区间可以改变速度或方向。循环可用多个首尾相接的区间，也可重复整个 `clip`。
- `bar` 轨按小节位置插值，跨 BPM 仍跟拍。要让一段两秒的动作按原速播放，使用 `clock="media-ms"`，在相隔 2000 毫秒的两个键上写 0 和 1。
- 每次采样直接取 `progress × 动作时长`。不依赖上次更新的姿态、累计帧间隔或动作事件。不同放置各有自己的视口、材质和播放位置，同一放置的各轮重复共享实例。

### SDK 写法

```csharp
var a = BarTime.At(0);
var end = BarTime.At(7);
var world = scene.Bars.Rect("orrery", 1280, 720).Active(a, end).Position(960, 540).Scene3D();
world.Camera("lens").Position(0, 0, 6);
world.Model("diamond", "diamond.glb", "Lift", "enamel.gdshader")
    .Uniform("gold", 1)
    .Progress(t => t.Key(a, 0).Key(BarTime.At(3), 1).Key(BarTime.At(4), 1).Key(end, 0));
```

C++ 使用 `.scene3d()`、`.camera()`、`.model()` 和 `.progress()`。参见[双语言对照](<../tools/storyboard-sdk-cpp/examples/parity_worker.cpp>)。两端传相对作者工程的路径，首次登记时保存快照，导出路径自动加 `assets/`。手写源码的生成器也能通过 `RegisterStageFile` 或 `register_stage_file` 取得导出路径。

## 空间与部件

`scene3d` 仅放在矩形内，宽高为整数逻辑像素，分别在 1 到 4096 之间。以右手系、Y 向上、相机看向局部 −Z 建模，建议 1 单位表示 1 米。3D 内部独立做深度测试。输出作为一个普通矩形参与父组变换、排序、透明度、混合与裁切。

| 部件 | 可控属性 |
| --- | --- |
| 共有 | `x y z` 平移，`rx ry rz` 为 Godot YXZ 欧拉角，单位为度，均默认 0 |
| `camera` | 必须且只能有一个。默认透视，`fov` 默认 75°。用 `ortho` 指定正交尺寸。两个参数互斥 |
| `plane`、`box`、`mesh`、`model` | `sx sy sz` 默认 1。单位平面位于 XY，单位立方体居中。可选 `shader` 整体覆盖表面材质 |
| `sun`、`point`、`spot` | 平行光、点光、聚光灯。非负 `energy` 与 0 到 1 的 `red green blue` 默认 1。点光及聚光支持正的 `range`，聚光支持 `angle` |

`mesh` 内逐个写 `vertex x y z u v nx ny nz` 和 `triangle a b c`。索引从 0 起算，法线不得为零。使用 Godot 的顺时针正面约定。GLB 保留模型网格、蒙皮和导入材质，附带的相机和灯光不参与舞台。首版每个模型选一个动作，暂未提供多动作混合、骨骼编辑、IK 和实时物理。约束和模拟可先[烘焙成轨道](<storyboard-ide-3d.md#bake>)。

## 父子变换、实例与材质

下例写在 `scene3d` 内，沿用上面的 `bar` 时钟。两个模型共用一份 GLB，在同一个旋转支架下各自播放。左侧覆盖第一个材质槽，右侧保留导入材质。

```kdl
camera "lens" { base "z" 6 }
node "rig" { track "rz" { key at="0" value=0; key at="7" value=180 } }
surface "gold" shader="assets/enamel.gdshader" { base "u.gold" 1 }
model-def "gem" file="assets/diamond.glb"
instance "left" use="gem" animation="Lift" {
    parent "rig"
    base "x" -0.7
    slot 0 "gold"
    track "progress" { key at="0" value=0; key at="7" value=1 }
}
instance "right" use="gem" animation="Lift" {
    parent "rig"
    base "x" 0.7
    track "progress" { key at="0" value=1; key at="7" value=0 }
}
plane "badge" {
    albedo "assets/art/signals.png" width=0.52
    billboard
}
```

- 每个场景内 ID 唯一。先声明再引用。只有 `node` 能作为父级，最多嵌套 16 层。子节点按本地平移、旋转和缩放求值，继承父级变换。相机和灯光也能跟随节点。解析时按各轴绝对值、缓动超调和父级最大缩放估算世界变换。累计平移长度与缩放上界之和超过 `10¹²` 时，`UVSB054` 指向首个越界部件。
- `mesh-def` 接收与 `mesh` 相同的顶点、三角形。`model-def` 指向 GLB。两者只定义资源，`instance` 才绘制。同一场景复用网格或导入原型，每个实例单独采样姿态和动作。`Instances` 在生成时展开成多个有 ID 的实例。
- `surface` 定义标准材质或带 `shader` 的自定义材质。几何体用 `paint "id"` 继承参数、纹理和轨道。实例可覆盖同名值，单独指定基值会替换该参数的继承轨道。实例直接写 `shader` 与 `paint` 互斥。
- GLB 的 `slot` 从 0 开始，按导入场景树深度优先顺序遍历 MeshInstance3D，再按各自的 surface 顺序连续编号。未指定的槽保留原材质。各槽直接引用具名材质，绑定同一个名字就共用参数轨。需要不同参数就绑定不同名字。槽覆盖和整模型覆盖互斥。
- 标准材质支持 `red green blue metallic roughness` 基值与轨道，范围 0 到 1。默认白色、非金属、粗糙度 1。`albedo` 使用带透明度的 PNG。图片平面可指定世界单位宽度，按 PNG 宽高比求高度。未设置金属度或粗糙度的图片平面自发显示颜色，无需打光。标准平面可加 `billboard` 面向相机。

| 用途 | C# | C++ |
| --- | --- | --- |
| 变换层级 | `Node`、`Parent` | `node`、`parent` |
| 几何体复用 | `DefineMesh`、`DefineModel`、`Instance`、`Instances` | `define_mesh`、`define_model`、`instance`、`instances` |
| 材质 | `Surface`、`Paint`、`Slot`、`Pbr`、`Albedo` | `surface`、`paint`、`slot`、`pbr`、`albedo` |
| 贴图平面 | `ImagePlane`、`Billboard` | `image_plane`、`billboard` |

<a id="render-quality"></a>

## 逻辑尺寸与采样质量

UVSB 的宽高决定构图。比如把 1280×720 的矩形在两个方向放大 1.5 倍，它会覆盖整张 1920×1080 画布。设置中的**演出 3D 画质**决定这个矩形的实际渲染尺寸。原脚本、相机轨道和 `uv_size` 不随档位改变。

| 档位 | 整屏基准 | 3D 抗锯齿 |
| --- | --- | --- |
| 节能 | 1280×720 | 2× MSAA |
| 标准（默认） | 1920×1080 | 4× MSAA |
| 高 | 进歌时窗口内可容纳的最大 16∶9 区域，扣除黑边 | 4× MSAA |
| 离线录制 | 输出宽高各乘 2，再线性缩小到输出尺寸 | 4× MSAA |

编译器用对象和各级父组的缩放上界估计所需尺寸，按较大轴等比取样。每次挂载固定分配，播放、暂停、回跳和本局窗口变化都不重新分配。高档的实际像素数量取决于窗口，在小窗口可能低于标准档。单边最多 4096 像素，所有视口合计最多 8,294,400 像素，超出时等比例缩减采样尺寸。该上限在 MSAA 之前计算，不能直接推算显存占用。

透明 3D 视口按预乘 Alpha 合成。边缘覆盖度已包含在颜色中，外层对象的透明度与游戏进场淡入各作用一次。加色会保留背景贡献。普通 2D 对象沿用原有混合路径。

## Godot 材质

矩形或精灵可在对象块内声明一个 `material`，使用 `shader_type canvas_item`。同一表面只能选择材质、渐变、3D 舞台中的一种。3D 几何体通过 `shader` 引用 `shader_type spatial`。两者都可声明参数轨和辅助图。

```kdl
material "surface" shader="assets/orbit.gdshader" {
    texture "marks" file="assets/art/signals.png"
    base "u.tint.x" 0.1
    base "u.tint.y" 0.8
    base "u.tint.z" 0.88
    track "u.phase" { key at="0" value=0; key at="7" value=2.5 }
}
```

- `u.name` 绑定 `float`。向量按 `.x .y .z .w` 各写一条基值或轨道，写齐实际维度。Godot 反射成 Color 时四个分量对应 RGBA。未绑定的参数使用材质默认值。辅助图绑定 `sampler2D`，精灵原图仍用 `TEXTURE`。
- 着色器按需声明 `uniform float uv_song_time`、`uniform float uv_local_time` 和 `uniform vec2 uv_size`。依次是录音秒、对象本轮从 active 起点经过的秒、缩放前的表面尺寸。需要暂停和跳转一致的效果请用这些时间或显式轨道，Godot 自带的 `TIME` 会自行前进。
- Canvas 材质自行决定最终颜色和混合。保留传入的 `COLOR` 调制可沿用外层染色与透明度。加色请在着色器内指定 `render_mode blend_add`。此时 UVSB 不接受额外的加色基值或混合轨。
- 每次挂载时同路径共享着色器与辅助纹理，参数按实例独立。进歌准备时对 3D 初始姿态和每个 Canvas 着色器做一次离屏绘制。Godot 和驱动管理设备缓存，未保证所有管线变体已编译或每次启动都命中缓存。

## 整组滤镜

在有 `active` 的 `group` 上按顺序调用 C# 的 `Filter` 或 C++ 的 `filter`。以下片段使用 [Ensemble](<../tools/storyboard-sdk-demo/Ensemble.cs>) 的两份着色器。

```kdl
group "glass" clock="media-ms" {
    active from=0 until=1000
    filter "first" shader="assets/split.gdshader" { base "u.gain" 0.5 }
    filter "second" shader="assets/grade.gdshader"
    shape "beam" kind="rect" width=1200 height=8 {
        active from=0 until=1000
        base "position.x" 960
        base "position.y" 540
    }
}
```

1. 子树按原顺序和世界坐标绘制到透明的 1920×1080 画布，包含普通 2D、嵌套滤镜和 3D 层。变换只应用一次。组及祖先的矩形裁切同时约束输入和最终输出。
2. 每个 `canvas_item` pass 的 `TEXTURE` 为上一遍的结果。`UV` 覆盖整张画布，`uv_size` 为 1920×1080。各遍可单独绑定参数轨和辅助纹理。只有组内的绘制内容进入输入，组外图层、游戏音符和 HUD 不参与。输入透明时滤镜仍可生成画面，直到组的有效区间结束。
3. 输入和输出都用**预乘 Alpha**。建议用 `render_mode unshaded, blend_disabled;` 直接写处理后的纹理值。整体淡出时将 RGBA 四个通道一起乘以透明度。多遍之间没有上一帧反馈。最后在原组的排序位置合成一次。

全谱按放置累计最多 8 遍。每组占用一张输入画布，每遍再占一张输出画布。3D 画质设置只影响输入的 3D 层。

## 交付和预检边界

资源路径相对脚本所在目录。扩展名匹配忽略大小写，导出保留原始路径拼写。源码为自包含 UTF-8 `.gdshader`，不引用 include，保留 `uvsb_compile_marker` 给编译检查。模型为带单个内嵌缓冲区、JSON 和 BIN 块的 GLB 2.0，无外链或 URI。动作按名称精确匹配，请使用 Godot 导入后保持不变的唯一名称。

[绑定谱包预检](<../tools/storyboard-tool/README.md>)检查声明、文件、GLB 结构、动作名称、PNG 头和时间线。制作时可运行 `dotnet run --project tools/storyboard-tool -- validate-render <谱包目录> --chart <差分ID> --json`。该命令通过独立 Godot 工程调用同一个演出画布，检查模型导入、材质槽、图片解码、着色器编译及参数类型，并试绘代表帧。准备失败沿用演出回退逻辑。只在可信本地谱包中试用自定义着色器，尚未开放到商店和 Public。

游玩挂载时创建全部放置，画布构造完即放开原始文件字节。独立预览快照仍可复用。为防止误生成大量实例，开发版对不同资源文件合计设 64 MiB 上限，单着色器 256 KiB，辅助 PNG 合计 16,777,216 像素。编译后最多 32 个 3D 视口、声明矩形合计 8,294,400 逻辑像素，4096 个部件，128 个模型实例。手写网格顶点和索引合计 1,000,000，同一场景内复用的网格数据只计一次。绑定预检按实例累计 GLB 输入最多 128 MiB。现有 CLI 的纹理工作集估算没有计入这些额外开销。实际解码内存、显存和移动端帧时间仍需实测。
