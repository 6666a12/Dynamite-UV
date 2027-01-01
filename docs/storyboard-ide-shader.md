# Storyboard Shader · 为什么在设备端编译

可信本地谱包携带自包含的 Godot `.gdshader`。矩形、精灵、3D 表面和整组滤镜的写法见[舞台说明](<storyboard-stage.md>)。本页保留平台依据和未验证项。

一次创作可以给多个平台提供相同的 [Godot Shader 源码](https://github.com/godotengine/godot-docs/blob/4.7/classes/class_shader.rst#L17-L26)。着色器的中间格式、结合材质与绘制状态创建的图形管线、可跨启动复用的本机缓存，各有不同的兼容范围。

| 核对项 | 对分发的影响 |
| --- | --- |
| [项目选择 Mobile](<../client/project.godot>)。[Godot 4.7 默认驱动](https://github.com/godotengine/godot-docs/blob/4.7/classes/class_projectsettings.rst#L13205-L13231)为 Android 原生 Vulkan、iOS 原生 Metal，iOS 还可选 MoltenVK | 记录运行时实际渲染器和驱动。即使两个设备都用 Vulkan，最终管线缓存也不能假定通用 |
| [Shader Baker](https://github.com/godotengine/godot-docs/blob/4.7/tutorials/performance/pipeline_compilations.rst#L229-L274)在导出游戏时把中间产物放进 PCK。Windows 编辑器支持烘焙 Vulkan 和 D3D12。Metal 需要 macOS 编辑器。最终管线仍依赖设备 | 这对跟游戏一起发的固定材质有用。玩家安装游戏后导入的谱包不在当次导出输入里。避免要求 Windows 制谱作者准备一套 Apple 构建环境 |
| [ShaderRD](https://github.com/godotengine/godot/blob/4.7.1-stable/servers/rendering/renderer_rd/shader_rd.cpp#L603-L654)会按变体、代码标识和图形 API 查找已编译着色器。[Vulkan 管线缓存](https://github.com/godotengine/godot/blob/4.7.1-stable/drivers/vulkan/rendering_device_driver_vulkan.cpp#L5269-L5306)检查厂商、设备、驱动版本、UUID 与 ABI | 让 Godot 和驱动管理本地编译缓存。谱包无需携带玩家设备的缓存。缓存失效或缺失时可重新准备 |
| Godot 4.7.1 的 [Metal 驱动](https://github.com/godotengine/godot/blob/4.7.1-stable/drivers/metal/rendering_device_driver_metal.cpp#L1558-L1582)中 `pipeline_cache_create` 直接返回 `false` | 该版本不能指望这一路引擎管线缓存跨启动复用。着色器缓存与系统内部缓存另计。iOS 每次启动仍要处理冷路径 |

## 制作与运行

1. 制作时先用 `check-pack` 检查声明和资源，再用 [`validate-render`](<../tools/storyboard-tool/README.md#render-validation>) 实际导入、编译、反射并试绘。预览只证明当前引擎、渲染器和所测输入。
2. 游戏在进歌时准备实际使用的材质、网格和蒙皮，隐藏绘制初始姿态，预热不推进歌曲。Godot 的 [2D 与 3D 管线编译时机](https://github.com/godotengine/godot-docs/blob/4.7/tutorials/performance/pipeline_compilations.rst#L113-L155)不同，仍需检查首次正式绘制和驱动变体。
3. 可预先烘焙静态噪声、遮罩、距离场或查色表。保留随歌曲变化的参数轨。烘焙整段会固定视角和部分参数，增加存储及解码成本。制作端需展示实际交付效果，作者确认后采用。
4. [Web 路线](<storyboard-ide-library.md#web-preview>)尚未证明自定义 Godot 材质兼容。作者无需同时维护 GLSL。

[平台调研](<archive/reports/2026-11-27-12-15-storyboard-verification.md#storyboard-shader-platforms>)未包含真机测试。移动端性能后续结合密集谱面、音频、冷启动和缓存重用，分别测 CPU、GPU、驱动与加载开销。
