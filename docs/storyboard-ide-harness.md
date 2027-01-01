# Storyboard IDE · Agent 运行时组合建议

2026-12-14 讨论稿。沿用[已经确认的产品方向](<storyboard-ide-decisions.md>)。下文是技术选择建议，尚未引入正式依赖。实验条件、结果和限制见[验证记录](<archive/reports/2026-12-14-storyboard-probes.md#harness-probe>)。

## 建议先组合哪些部分

建议在桌面宿主里让 Pi 的小型运行库负责一次对话中连续的模型请求和工具调用。宿主管工程、会话历史、授权、任务与舞台。DeepSeek Harness 有几处能独立复用的实现，其他部分适合沿用设计。前端只负责显示和交互。未来放在静态网站上的制谱器可单独使用 Web 舞台，无需带上这些桌面依赖。

| 来源与版本 | 值得采用的能力 | 接入时要处理的差异 |
| --- | --- | --- |
| Pi 1.10.0 的 [agent-core](https://github.com/earendil-works/pi/blob/967fcb228511832e677b4fb98b092e517ac2b67a/packages/agent/src/agent-loop.ts#L186-L249) 和 [pi-ai](https://github.com/earendil-works/pi/tree/967fcb228511832e677b4fb98b092e517ac2b67a/packages/ai/src/api) | 直接用包。接模型、处理流式消息、排队接收用户补充、执行工具。可按请求换模型或调整输入。 | 主会话归宿主管理。模型当前所见的消息可以裁剪，不能作为工程的唯一历史。 |
| Pi 的[通用工具工厂](https://github.com/earendil-works/pi/blob/967fcb228511832e677b4fb98b092e517ac2b67a/packages/coding-agent/src/core/tools/index.ts#L107-L116) | 文件读取、编辑、写入、搜索和 PowerShell。可注入宿主操作。 | 选择合适的工具加载。把文件、命令和外部应用交给同一套宿主授权与任务管理。完整工具包的初始化放在后台。 |
| DeepSeek Harness 的[日志缓冲](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/jobs/jobs-local/src/ring.ts)与[中断恢复](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/core/session/src/repair.ts#L112-L199) | 日志缓冲可单独取用。恢复函数区分未开始、结果未知和已有结果，可参考其规则和测试。 | 恢复函数读 DSH 事件。除非沿用同一事件格式，否则只移植恢复规则。整套[本地任务注册表](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/jobs/jobs-local/src/index.ts#L139-L168)依赖 Cordis、Agent 归属和进程内状态，另有任务数上限。 |
| OpenCode 的[提问表单](https://github.com/anomalyco/opencode/blob/b32ca1ef159d1ffa13402537c92ce4760b60a8c2/packages/core/src/tool/plugin/question.ts#L49-L86)与[授权处理](https://github.com/anomalyco/opencode/blob/b32ca1ef159d1ffa13402537c92ce4760b60a8c2/packages/core/src/permission.ts#L391-L444) | 参考问题与工具调用的关联、按项目和对象记住授权、决定后重新检查等待项。 | 它拒绝某项时还会拒绝同会话、同消息下的其他待批项。这里应让用户清楚选择单项或整批的范围。 |
| Codex 的[请求类型](https://github.com/openai/codex/blob/2cf1fa1e9ed5bbb516d47a21a4c22dd4b23111aa/codex-rs/app-server-protocol/src/protocol/common.rs#L2016-L2045)与[请求结束通知](https://github.com/openai/codex/blob/2cf1fa1e9ed5bbb516d47a21a4c22dd4b23111aa/codex-rs/app-server-protocol/src/protocol/common.rs#L2229) | 参考 Ask 与 Approval 分离、按请求 ID 更新所有窗口。 | 预览版本、选中区域和可播放候选由 Storyboard 宿主补充。 |

另一个可行方向是用 [DSH SDK 子进程](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/sdk/protocol/src/types.ts#L198-L249)承担整个循环。它已有会话恢复、子代理通知和宿主问答。该版本公开协议中的授权答复只允许本次、拒绝或取消，未列出任意宿主工具注册和手动转后台的专用方法。走这条路线需要另接插件或其他扩展点。若后续希望更多沿用 DSH 的会话与子代理体系，值得单独对照。两种方案都只让一个运行时消费主对话。

## 调度与恢复

[会话与任务](<storyboard-ide-sessions.md>)定义前后台行为。宿主持有任务、授权与写入结果，只有一个调度者消费模型请求。同批独立读取可以并行，修改同一草稿需先核对版本。转后台沿用原进程和任务 ID。恢复中断时先核对实际产物。

### Pi 工具调度顺序

Pi 的 [并行工具执行](https://github.com/earendil-works/pi/blob/967fcb228511832e677b4fb98b092e517ac2b67a/packages/agent/src/agent-loop.ts#L592-L656)会逐个准备调用，然后才一起执行，等整批结束才进入下一次模型请求。只要一项声明顺序执行，就会改变[整批的调度方式](https://github.com/earendil-works/pi/blob/967fcb228511832e677b4fb98b092e517ac2b67a/packages/agent/src/agent-loop.ts#L525-L532)。

- 在 `beforeToolCall` 做快速校验和明确拒绝。对可独立执行的工具，把需要等人的授权放到宿主执行入口，确保在任何写入、建目录或启动进程之前决定。拒绝、取消和版本过期都不能落地。相互依赖的操作仍需分步。
- Pi 的 `tool_execution_start` 早于参数校验与授权。工具卡一开始可显示“正在准备”，需要人时显示“等待批准”。宿主真正准备执行时再登记开始。不能把该事件直接翻译成 DSH 的 `tool/call`，否则恢复时会把尚未授权的请求标成结果未知。
- Pi 会[逐个等待事件订阅者](https://github.com/earendil-works/pi/blob/967fcb228511832e677b4fb98b092e517ac2b67a/packages/agent/src/agent.ts#L569-L621)。保留关键操作记录的写入顺序，文本增量和 UI 刷新由前端合并处理。不要让每个字都等待 React 重绘或截图。

## 持续目标如何结束

参考 DeepSeek Harness 的[目标状态](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/goal/goal/README.zh.md)和[续行调度](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/goal/goal-round-driver/README.zh.md)。上游分开管理目标和自动发起下一轮的权限。这里仅参考文档，未试运行这两个模块。

建议把「做好一版完整演出」的终点定在交付可播放的候选。Agent 可自行拟定检查项，说明已检查的范围和仍需人判断的部分。交付后停止自动续行，等待作者评价。只有后台渲染尚未结束时可等任务通知，缺少必要素材或授权时说明阻塞原因。暂停后保留目标，重开工程是否自动继续调用模型另议。

## 上下文按需提供

| 需要什么 | 建议给模型什么 |
| --- | --- |
| 首轮了解工程 | 当前差分与预览引用、用户主动引用、精简约定、常用工具和检索入口。个人收藏数量不改变固定输入。 |
| 找效果或 Skill | 宿主搜索注册表，按需返回少量候选、作者、版本和 ID。模型能翻页、读取完整说明和示例。效果不必各自生成一个工具。 |
| 找低频工具 | 参考 Pi 的 [tool_search](https://github.com/earendil-works/pi/blob/967fcb228511832e677b4fb98b092e517ac2b67a/packages/coding-agent/src/extensions/tool-search/tool.ts#L53-L87)。命中后会激活工具，后续仍要处理工具越积越多的问题。 |
| 观察构图和细节 | 先提供适当尺寸的预览。需要检查边缘、文字、裁切时允许原图或指定区域。保留引用以便再次取图。模型不支持图像时，仍可获得版本和时间等文字信息。 |
| 压缩长对话 | 保留当前目标、已选版本、未完成任务、待答问题和证据引用。授权与个人积累的同意由宿主查原记录，摘要不能授予权限。 |

<a id="optional-tools"></a>

## 可选工具怎样接入 · 音乐分析示例

可选组件由应用内部管理，暂不预留第三方插件接口。具体给模型的入口与参数见[宿主工具提案](<storyboard-ide-tools.md>)。

设计提案，尚未选定分轨实现。参考 DSH 的 [Agent 预设](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/preset/agent-preset/README.zh.md)、[工具定义](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/tools.zh.md)和[工具编写指南](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/preset/agent-preset/skills/dsh-doc/references/tool-design.md)。上游通过预设组合插件，工具分别定义可验证的结果、给模型的内容和 UI 展示。它的预设修改只影响新建 Agent。这里希望作者装好组件后能在当前对话接着做，需要宿主在下一次请求前刷新可用能力。

### 按作者的需求提供能力

| 作者的请求 | 建议提供什么 | 哪些情况下需要额外组件 |
| --- | --- | --- |
| 「副歌第一拍把灯打开」 | 读取作者标记、精确拍位与媒体时间映射 | 已知段落时无需分析录音 |
| 「跟着这段低频起伏」 | 尽量复用音频解码，按区间取混音频带能量、波形或音频片段 | 先评估轻量实现。混音低频可能同时含贝斯和鼓，不能当作独立鼓轨 |
| 「只跟鼓走，贝斯别触发」 | 优先用作者提供的鼓轨或已有分析结果，否则查询可用的分轨工具 | 没有合适来源时再提供本地分轨选项。分离结果是估计值，需回听或检查误触发 |

组件按用途发现。未安装、缺权重、损坏或已停用时说明原因和恢复入口，避免宣称可直接调用。优先复用本机环境，告知下载量、磁盘开销和替代效果。安装取舍走 Ask，执行授权走 Approval。作者拒绝时继续其他工作。专业工作区可展开版本、设备、权重和日志。

## 分析结果复用

以录音内容、区间、分析器、权重版本和参数为缓存依据。界面显示曲线，模型获得峰值和引用，生成器读取完整数据。换差分可重新映射拍位，换录音需核对来源。已采用的曲线或音轨纳入作者工程，重新分析不能覆盖手改。导出遵循 [SDK 离线分析约定](<storyboard-sdk-v1.md>)，玩家无需安装分析器。

首轮验证覆盖空安装、已有鼓轨、仅缺权重、拒绝安装、同一会话安装后继续、卸载后重建。比较一次完整创作的调用次数、重复计算、总 token 和等待时间，另测可选组件对安装体积和首次使用的影响。
