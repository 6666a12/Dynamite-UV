# Storyboard IDE 专业工作区与后续作者工具

[产品决策](<storyboard-ide-decisions.md>)确定普通与专业两种创作方式。[工程与交付](<storyboard-ide-implementation.md>)定义首版打开、生成、写入和导出。这里保留专业工作区参考与后续可视化设想。

## 专业工作区参考

[独立 IDE 开发版](<../storyboard-ide/README.md#检查对象>)已接场景与代码结构、Ctrl+Shift+C 舞台拾取、属性读数、临时隐藏与独显。对象来源沿 SDK 的生成行映射回 C#，关联只在相应版本匹配时可用。可视化改写、Agent 差异审阅仍属后续方向。

[HTML 原型](<ui-mock/storyboard-ide.html>)只模拟代码编辑、会话、差异审阅和预览切换，不读写真实工程。可从左下角加载错误样例。布局参考 [VS Code](https://code.visualstudio.com/docs/editing/getting-started/userinterface) 和 [Codex 扩展](https://marketplace.visualstudio.com/items?itemName=openai.chatgpt)。逐文件审阅供需要检查实现的作者使用。

- 文件树、代码标签、问题和输出面板构成专业主界面。演出预览可单独打开或分栏，注明包内绑定或生成版本。对话可引用源码、选区、差分和诊断。
- C# 和 C++ 都在制作阶段生成 UVSB。游戏只消费演出数据和允许的资源。可信本地演出可以附带 [Godot Shader 与 GLB](<storyboard-stage.md>)。

安全能力得单测：微软说明 [`AssemblyLoadContext`](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.loader.assemblyloadcontext) 只隔离程序集加载，不限制权限；[Windows Job Object](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects) 管进程树和资源，不替代文件/网络权限。若要接受外部 C# 工程执行，须先验证最小权限的 [AppContainer](https://learn.microsoft.com/en-us/windows/win32/secauthz/appcontainer-isolation) 或等效方案。C++ 的 [Wasmtime 隔离说明](https://docs.wasmtime.dev/security.html)说明了 WASM 的隔离模型，宿主导入、时间限制、最大内存和输出校验仍由编辑器落实；未验证前不要宣传“安全运行第三方代码”。

## 后续可视化与混编

时间轴和画布编辑仍是设想。以[一段副歌](<storyboard-ide-creative-review.md>)讨论循环、检查此帧和版本对照。可视化阶段再增加图层树、关键帧、锁定、独显和检查器，支持从手摆标题到批量生成灯带。

| 浏览场景时看到的对象 | 真正写入哪里 | 再生成会怎样 |
| --- | --- | --- |
| 普通对象：标题、图片、手工组 | 工程场景和对象关键帧。 | 不受脚本重生成影响。 |
| 生成器公开参数（后续混编） | 工作台保存实例参数，用检查器或绑定手柄调整，再传给生成器；参数公开方式待设计。首版只在源码里改普通函数参数，不引入 `ctx.Params`。 | 以保存的参数值重生成，不从输出猜参数，也不反写源码。可分享的参数预设另议。 |
| 生成对象：某次亮灯、某个粒子 | 默认只读，能找到生成器来源；有稳定输出 ID 时，可对允许属性写显式覆写，例如叠加位置偏移或替换透明度。 | 同 ID 重新应用覆写；如果 ID 消失或类型变化，显示孤立覆写，不能自动套到排序最近的对象。 |
| 分离后的对象 | 成为普通对象；原生成器对该输出 ID 有排除项。 | 无重复显示；撤销分离时同时恢复原输出。没有稳定 ID 的输出只允许显式制作快照，不能假装会跟后续生成同步。 |

拖动前指出实际修改目标。覆写绑定稳定输出 ID，生成器不再输出该 ID 时提示孤立覆写。分离需同时保存静态副本和排除记录。改动、预览与最终提交遵守[交互准则](<../AGENTS.md#editor-interaction-contract>)。

## 时间与舞台

- 按拍片段保留精确 `BarTime`，歌词等固定录音位置可按毫秒。以目标差分的 BPM 和音频偏移换算，区间左闭右开。更改时钟显示不改作者数据。预览和录制按当前媒体时间求值，保留静音尾奏。
- 游戏内容区为 1920×1080，左上为原点，等比黑边。演出位于游戏背景与音符判定层之间。HUD、判定线和音符不进入组滤镜。详见[运行时](<storyboard-runtime.md>)。
- 可读性检查建议比较高密度、Mixer 转向、Mirror 和不同落速，标注亮度、频闪和遮挡的时间范围。优先提供定位与对照，由作者决定如何修改。

### 后续功能先解决哪些问题

| 想加的能力 | 先做什么 | 什么情况才开下一步 |
| --- | --- | --- |
| 频谱／节奏跟随 | 桌面分析实际录音，把低频、中频或指定频带强度保存为可编辑曲线。波形负责找位置，频谱负责驱动画面；作者可试听、重建、调灵敏度。 | 如果作者连用几个真实项目仍需要录音之外的实时输入，再另谈实时分析。首轮无需引入。 |
| 前景演出 | 先只在安全区之外试一种受控叠层，提供固定裁切、低亮度、无输入和 Reduced 替代。 | 有样片证明放在判定线后确实达不到需求，且高密谱、Mirror、Mixer 和 Android 都能读清。 |
| 按实战事件变化 | 先用静态计划锚点完成按拍灯带。若要“实际命中才加一点光”，给编辑器准备可注入的假事件、限定时间窗、冷却、同刻顺序和重触发方式。播放器只消费归档后的事件；没有录过的事件不从 seek 位置猜。 | 先定重播、失败、Auto 和录制如何处理事件历史，再开放给创作。分支既不能影响玩法，也不能成为读谱必须信息。 |
| 片头、间奏与片尾 | 可先做同一歌曲时间内的段落模板和音量不变的视觉转场。 | 现有静音尾奏不跨结算；若要增加独立跳过、跨结算画面或片头，需另定交互。 |

<a id="5-开发顺序与验收门槛"></a>

## 验收建议

现有能力和 P1 暂缓项以[决策摘要](<storyboard-ide-decisions.md>)为准。IDE 先验证精确差分打开、生成与失败恢复、候选采用、重开、[附件提交](<storyboard-ide-implementation.md#附件提交验收>)和独立导出。录制、可视化和移动端发行各自验收。

| 验收项 | 例子与判定方法 |
| --- | --- |
| 场景与代码协作 | 手摆标题，再在内置代码页做 16 次灯带。分别测试修改代码实参、第四次覆写、重生成保留覆写、删除 ID 后给出孤立提示、分离／还原、保存重开。测试有语法错、计算超时、旧任务迟到，不吞掉上一份有效结果。 |
| 双语言 | C# 与 C++ 的对照夹具使用同一谱面输入、素材 ID 和规范化单位，输出同一组对象和轨，验证同一媒体时刻的状态一致。作品导出内不含作者工具链、生成器源码、DLL 或 WASM。 |
| 音画时间 | 同一关键帧分别用正常播放、正向跳转、倒跳、暂停恢复与固定 60fps 离线帧定位；比较确定性状态。跨速度切点分别测两类片段；改变玩家校准不移动演出，改变谱面偏移只按合同影响拍片段。 |
| 包和数据完整性 | 构造 `A`/`a` 差分、路径占用、缺素材、坏版本、超大图、过深循环；报错能定位且不读出包。正常谱包另存、复制或删差分、重新出片，检查可达媒体。模拟两进程先后保存，不能静默丢文件。只改演出前后比较 Gameplay Digest 及 BEST 归属。 |
| 游戏与录制 | 合成预览、Windows 客户端与视频采样同一批媒体点；比较位置、透明度、排序、帧号和降级行为。允许由 GPU/色彩管线造成的受控像素差异，不以跨 GPU 位级相同为标准；确认既有暂停、结算和 BLEED 时序不变。 |
| 读谱和设备 | 用高密谱、Mixer 转向、Mirror 和不同落速实打，确认画面不会遮挡必要信息；覆盖典型 Android 设备与不同 Windows DPI。性能和视觉验收分开记，在设备不足时不写通过。 |

工作台内置 C++ 编译、DynaMaker 启动入口及其他格式兼容均待定。

## 跨领域参考

以下官方文档用于说明交互与数据边界，不是技术依赖，也不增加首版功能门槛。

| 官方参考 | Storyboard 借鉴 |
| --- | --- |
| Ableton Live 12：[Arrangement View](https://www.ableton.com/en/live-manual/12/arrangement-view/#layout) | 同一播放位置同时有小节／拍与分／秒／毫秒读数；以片段和定位点组织段落，局部循环便于反复检查。Storyboard 同样区分拍位与媒体时间，也把预览循环与作品自身的重复分开。 |
| Blender：[Dope Sheet](https://docs.blender.org/manual/en/latest/editors/dope_sheet/introduction.html)、[Graph Editor](https://docs.blender.org/manual/en/latest/editors/graph_editor/introduction.html) | 把「事件／关键点何时发生」与「两点间属性如何插值」分开：后续时间轴承担时点和跨度，曲线视图再处理属性值与缓动。 |
| SideFX Houdini：[Handles and HUD sliders](https://www.sidefx.com/docs/houdini/assets/asset_ui.html#handles-and-hud-sliders) | 先公开参数，再绑定视口手柄。后续混编的手柄改的是生成器已公开的输入，不能拖任意只读输出来猜参数或改源码。 |
| Remotion：[Studio interactivity best practices](https://www.remotion.dev/docs/studio/interactivity-best-practices) | 区分明确可写的字段与只能查看的复杂生成结果，不承诺任意代码都能由画布反写。Storyboard 的单项例外走稳定 ID 覆写。 |
| Qt Widgets Designer：[Compile Time Form Processing](https://doc.qt.io/qt-6/designer-using-a-ui-file.html#compile-time-form-processing) | 参考结构化表单文档、生成产物和手写逻辑分离的做法：保留可编辑场景与手写生成器各自的来源，编译／生成的只读 UVSB 不作为编辑权威。 |

## 作者短方法评估

[作者 SDK](<storyboard-sdk-v1.md>) 提供类型化的素材、场景、片段和轨道构建器。下表区分已实现的短方法和待评估项；重点是减少容易写错的重复操作。游戏继续消费同一 UVSB。

### 样片中重复的工作

[Switchyard 的作者代码](<../tools/storyboard-sdk-demo/Switchyard.cs>) 用 `GridSequence` 从一张 PNG 声明两格序列；跨 BPM 的灯带用 `PlaceAnchors` 根据精确拍格选择片段，且保留每个拍点的独立放置。两个工具减少的是坐标计算、身份拼接与单位边界，不要求播放端识别新的指令。

| 优先级 | 候选 | 代替的机械操作 | 语义边界与验收 |
| --- | --- | --- | --- |
| 1 | [**按锚点批量放置片段**](<storyboard-sdk-v1.md#按稳定锚点放置片段>) · C#／C++ 已实现 | 读取拍格或计划 Note，过滤、提供稳定键、按数据选片段、逐项调用 `Place`。一个窗口里的可重复效果往往手写几十条放置。 | 输入为已筛选的锚点，不默认把 Mine 或 BarLine 当作要打光的 Note。普通拍格取精确拍位键，Note 取原 ID，同刻不同 Note 保留；选择片段可用普通函数。每个放置仍是独立对象，有确定 ID 和顺序；不默认合并为 `Repeat`、不裁动画、不混用时钟。对照样片逐项放置后的采样、身份和超额诊断。 |
| 2 | [**规则图集转序列**](<storyboard-sdk-v1.md#规则图集转序列>) · C#／C++ 已实现 | 对有网格、间距、外边距的整张 PNG，计算第 N 格坐标、创建裁口、拼帧列表并计算总长。手写 N 格需 N 个 `region` 和 N 个 `frame`。 | 起始像素、格尺寸、每行列数、间距、帧索引次序、单帧毫秒和播放模式都明确。使用现有 `Region` 和 `Frame`；不得自动缩放、从文件名猜帧、读到相邻像素或跳过越界格。用带空槽、间距、非顺序索引和越界格的 PNG 测试。 |
| 3 | **序列错峰／脉冲包络** | 给同一组目标计算 `起点 + i × 间隔`，或为每个目标手写亮起、保持、淡出三段和共享端点。 | 错峰必须是同一时钟的精确时长，身份取稳定键而非下标（下标只用于时序）；不替作者延长寿命。包络显式提供各段边界与值，保留一次升、一次保持、一次降，不默认插入 Base 或覆写已有轨。与手写阶跃／末键及已有冲突规则对照。 |

前两项已用[双语言回归](<../tools/storyboard-sdk-cpp/README.md#双语言回归>)对照；它们只生成现有 UVSB 指令。[错峰与脉冲](<../tools/storyboard-sdk-demo/README.md#试用错峰和脉冲>)已用普通函数和现成透明度轨演示，暂不增加公共 SDK 接口；物体网格／圆环排布也仍留在作者代码。另有[文字样片](<../tools/storyboard-demo/README.md#type-study-title-typewriter-word-highlight-and-karaoke>)验证整行离线排版、打字机、逐词高亮及连续填色；正式的可编辑文字对象和独立工作台并未接入。后续外观、入退场、歌词效果和可选作者工具的职责，见[文字效果与 SDK 组织](<storyboard-typography-plan.md>)。

### 离线数据转轨道

等有真实频谱或程序动画样片，再评估采样生成键的助手：明确采样时钟、范围、步长、采样数上限和各属性的误差单位。可选简化只比较同一时刻的属性值，保住阶跃、事件、寿命和片段边界，不声称未采样处也通过误差证明。分析和可视映射分开，用户既能把同一频带接高度，也能接颜色；播放端不执行分析代码。

所有候选以实测的 **作者调用减少量、输出预算、跳转采样一致性、错误能否定位** 为验收指标。不得把“代码短”换成隐式图层、隐式时钟、任意运行时回调或不可解释的自动简化。没有设计清楚的公开签名暂不承诺。
