# Storyboard IDE · 个人库与工作区

[产品决策](<storyboard-ide-decisions.md>)要求宿主离线登记效果与素材。下列清单、预算分配和预览技术供原型验证。

## 收藏与复用

作者同意收藏后，由制作效果的 Skill 提取实现、必要素材、来源及最小示例，解除原曲歌词、曲绘和 Note ID 的硬依赖。宿主校验后登记。换歌时按描述搜索，选定版本复制进新工程，再按新曲的时钟和谱面调整。库升级不改旧作，Agent 主动回存修改仍须 Ask。

## 本地注册清单

建议每个效果用一份机器可读清单作为记录，宿主扫描后生成可丢弃、可重建的索引。注册是校验并纳入目录的动作。只要实际文件还在，重装 IDE 后重新扫描就可以找回。先尝试本地文件与文本搜索，测到问题再决定要不要专门数据库或向量检索。

```text
RelayLight/
  effect.json          宿主读取的清单
  README.md            供作者和模型了解用途、限制与调用方法
  src/Relay.cs         实现
  assets/arc.png       依赖素材
  examples/Demo.cs     最小调用示例
  demo/                可直接预览的演出数据、播放资源及所需时序
  preview.webp         可选封面，也可由宿主生成并缓存
```

| 清单信息 | 用途 |
| --- | --- |
| 清单格式版本、稳定 ID、效果版本、名称、作者 | 重命名文件夹后仍能识别，允许同名不同作品 |
| 类型、描述、标签、预览位置 | 离线浏览、搜索和区分可复用效果与参考片段 |
| 入口、示例、适用 SDK 版本、依赖文件及用途 | 让宿主知道效果内包含什么、缺什么、怎样交给作者 |
| 各项来源、使用许可和可否随包分享 | 导出前核对，未知时标出，清单声明本身不证明拥有授权 |

同一张纹理可以先作为效果内的依赖，仍能在宿主中查看、反查被哪些效果使用。值得单独复用时再登记成独立素材。首版建议导出的效果携带必要依赖，避免接收者手工寻找其他库。只含渲染结果的条目标为参考片段，不宣称可以重新生成。

- 同 ID 同版本同内容再次导入提示已存在。内容不同则提示冲突，不按显示名覆盖。删除索引、移动目录、手改清单后都可重新扫描。缺文件时显示缺失原因。
- 枚举、导入和查看元数据都不运行第三方代码、安装依赖或自动启用随包 Skill。清单引用限定在包内，导入时检查实际路径和文件清单。运行示例和工具时沿用宿主权限。
- 效果包、用户工程和游戏演出附件各有不同用途。效果包可以带可编辑源码，写入游玩谱包时只交付符合现有合同的 UVSB 和播放资源。

## 初始上下文

目标约 5–7k token。常驻检索入口，按需返回少量命中和下一页。试算如下。

| 自动提供内容 | 试算 token |
| --- | ---: |
| 框架基础指令、权限与行为约定 | 1,800 |
| 常用工具定义、检索和按需发现入口 | 1,700 |
| Storyboard 约定、工程与舞台状态 | 800 |
| 与本次有关的已确认个人偏好及项目约定 | 500 |
| 必要的续聊摘要和未完成事项 | 1,200 |
| 合计 | 6,000 |

用 0、100 和 10,000 条资源复测新会话和长对话压缩后的第一轮。统计实际发送的指令、工具、状态、记忆和历史，单列用户输入及主动附件。缓存命中仍占上下文。参考[提示词试算](<verification.md#storyboard-prompt-budget>)和[工具定义实测](<verification.md#storyboard-tools-budget>)。

<a id="web-preview"></a>

## 资源库预览与舞台选择

Windows IDE 已选择 [Electron 内嵌 Godot](<../storyboard-ide/README.md#预览范围>)，独立舞台与内嵌流程均有[自动化回归](<verification.md#storyboard-ide-desktop>)。原生舞台使用当前差分，资源库演示谱和网页方案仍属提案。

收藏时用合成谱面生成独立可播放数据。浏览时直接播放，标示预览对应的版本。未提供演示的资源先展示说明和封面。

| 场景 | 建议行为 |
| --- | --- |
| 资源库网格 | 先显示封面。鼠标停留或键盘聚焦后按需播放，离开后释放临时资源。无需给每张卡常驻一套引擎。 |
| 详情页 | 独立舞台可暂停、倒拖、循环、切换纯效果与演示谱面合成。首次打开不依赖模型、原工程或作者编译环境。 |
| 在当前歌曲中试用 | 用户选定差分与范围后，使用该曲输入重新生成候选版。给出真实谱面合成预览，不自动写包。 |
| 导入第三方效果 | 先校验预览数据和素材。浏览时不运行随包脚本。没有可播放示例时照常列出，说明缺失项。 |

- [共享采样器](<../shared/Storyboard/StoryboardSampler.cs>)接收未校准媒体秒，输出绘制项、裁切数据和 HUD 样式。[共享工程](<../shared/DynamiteUniverse.Shared.csproj>)是普通 .NET 9 库。浏览器候选从不依赖文件系统的解析、编译、采样路径开始，不能据此假定整库已经适配浏览器。
- [现有绘制](<../presentation/game/storyboard/StoryboardCanvas.cs>)及[裁切几何](<../presentation/game/storyboard/StoryboardGeometry.cs>)依赖 Godot。浏览器端另写绘制时需验证变换次序、加色、渐变、嵌套裁切和粒子辉光。游戏合成还涉及 Note、视频和原生 HUD，单独画出背景只验证了一部分。
- [Godot 4.7 官方 Web 导出说明](https://github.com/godotengine/godot-docs/blob/4.7/tutorials/export/exporting_for_web.rst)说明 C# 项目不能直接导出 Web，Web 目标使用 WebGL 2.0 和 Compatibility 渲染器。[当前游戏资源管理](<../client/scripts/game/gameplay/StoryboardResidencyLedger.cs>)在非 headless 环境要求 RenderingDevice。即使另写 Godot Web 展示层，也需要重新处理这条加载路径。

| 路线 | 收益 | 需要承担的工作 |
| --- | --- | --- |
| 桌面 React 外壳 + 原生 Godot 舞台 | 沿用游戏 C# 绘制和采样，适合真实合成与 Agent 取帧 | 已测内嵌分栏缩放、弹窗遮挡和工作区切换，跨屏 DPI 与可见窗口焦点仍待验证。浏览器无法直接启动此舞台。 |
| React + TypeScript 完整实现 | 浏览器直接运行，部署简单 | 维护第二套 UVSB 解析、拍时钟、粒子和绘制逻辑，持续做一致性测试。 |
| React + .NET WebAssembly 采样 + TypeScript/WebGL 2 绘制 | 保留现有 C# 动画求值，舞台能放入网页画布 | 参考 [.NET 的浏览器互操作](https://learn.microsoft.com/aspnet/core/client-side/dotnet-interop/wasm-browser-app)。需实测下载及启动成本、兼容性、每帧数据传输和视觉一致性。优先试批量数值缓冲，避免逐对象交互和每帧 JSON。 |

[临时探针](<verification.md#web-stage-probe>)验证了四组样片的 .NET WASM 采样和 WebGL 2 绘制。尚需对照真实谱面、HUD、视频、Godot Shader 与 3D。React 负责界面和操作意图，舞台自行推进播放。浏览器制谱器另议。

建议原型用一个共享舞台，滚动时先显示封面，停留再加载。核对异步完成时资源身份，并测连续浏览大图、切走返回、换版与释放内存。

## 两种工作区的切换

建议把同一段音乐作为切换时的视觉参照。普通工作区以大舞台、安静的背景、对话和作品预览为主。专业工作区优先代码、精确时间定位、对象来源和诊断。各自保留窗口比例与面板状态。切换时共享同一工程、差分、对话、预览版本、播放头、循环与任务。保留未发送的文字、未保存的源码、待答 Ask 与待审批请求。切换本身不运行代码、不变更权限、不打断播放。

验收例子：副歌循环中，作者从普通工作区切入专业工作区定位光带的生成函数，改了两行尚未生成，切回仍看原预览。画面明确提示“源码已修改，正在看上次生成”。再次切回能回到那两行，Agent 也能区分眼前的画面和未生成的改动。

<a id="harness"></a>

## Agent 框架许可初筛

框架分工和技术依据见[运行时组合](<storyboard-ide-harness.md>)。复用时记录版本、许可、依赖与本地改动。

[DeepSeek Harness](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/LICENSE)、[Pi](https://github.com/earendil-works/pi/blob/967fcb228511832e677b4fb98b092e517ac2b67a/LICENSE)、[OpenCode](https://github.com/anomalyco/opencode/blob/b32ca1ef159d1ffa13402537c92ce4760b60a8c2/LICENSE) 仓库根许可为 MIT，[Codex](https://github.com/openai/codex/blob/2cf1fa1e9ed5bbb516d47a21a4c22dd4b23111aa/LICENSE) 为 Apache-2.0。限制商业用途的源码许可也可单独评估，需逐项核实修改、嵌入、再分发和依赖条件。项目零收入本身不足以判定符合所有许可。

[DeepSeek Harness 技能注册](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/skills.md)区分提供者注册和资源发现。[Pi 的默认做法](https://github.com/earendil-works/pi/blob/main/packages/coding-agent/docs/skills.md)把技能名称、描述和路径放进系统提示，按需读正文。[Pi SDK](https://github.com/earendil-works/pi/blob/main/packages/coding-agent/docs/sdk.md)允许宿主自定义资源加载。这些机制给出原型入口，具体能否控制首轮请求、保留 Ask 与 Approval、支持前台转后台和模型切换，仍需用同一任务对照。
