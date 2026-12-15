# Storyboard IDE · 会话、任务与作品历史

每个工程同时只有一个用户主会话，允许子代理。见[产品决策](<storyboard-ide-decisions.md>)。下文是实现建议。

## 任务怎样延续

同一工程开两个窗口也只启动一个主 Agent。需要独立推理时再派子代理。渲染、转码和分析由任务执行器负责。工具卡展示运行时间、动作、日志、转后台和取消。

| 顺序 | 宿主记录的事实 | 下一次模型能做什么 |
| --- | --- | --- |
| 1 | 主会话收到「换成橙色」，记录 MEGA、蓝色预览和所指时间 | 根据引用请求实际画面与来源 |
| 2 | Agent 启动灯光渲染 J1，正在前台等待 | 等结果。用户此时仍可操作 IDE |
| 3 | 用户点「转后台」，J1 保留原进程、日志和输入 | 收到“仍在运行”、任务 ID 与已有输出，继续排标题，也可以之后主动等待 J1 |
| 4 | 作者补充歌词要求，另在编辑器中改了标题 | 主 Agent 可以处理歌词，J1 保持原输入 |
| 5 | J1 完成，保存候选预览 P1 | 主 Agent 收到一次完成通知。它可以检查 P1，采纳前要考虑新的标题和歌词 |

- 转后台只结束等待，保留原任务、输入和日志。恰好完成时只交付一次。取消要等执行器确认。停止回答、取消单项和停止全部分开处理。
- 会话追加消息、工具请求、引用、审批和结果。压缩保留目标、保护项、未决请求、活动任务和版本。大文件按引用检索。旧帧丢失时按原版本重建，无法重建就标失效。
- 默认续聊。恢复历史工程时更新模型看到的版本与未保存状态，保留对话和当前舞台位置。重开时先核对未完成写入的实际结果，避免重复执行。

## 工程搬移

默认一个作者工程关联一份已保存的谱包，可对多个精确差分分别生成。目录名仅示意。

```text
Song/                          现有谱包
  meta.json、差分、录音、曲绘    IDE 作为输入读取
  storyboard/                  用户写入后的演出和绑定

Song.storyboard/               可移动、可交给合作者的作者工程
  project.json                 工程 ID、格式版本、谱包引用、差分入口、种子
  src/                         生成器、共享片段、差分专用代码
  assets/                      创作实际依赖的素材，包括已采用的 AI 生成图
  direction.md                 明确保存的创作约定，可选
  markers/                     作者保存的段落和标记，可选

本机应用数据/工程实例/
  sessions/                    对话事件、私有引用、压缩记录
  previews/                    预览与工程修订的关联记录，工程历史由 Git 保存
  builds/                      不同输入产生的演出预览、诊断和来源信息
  jobs/                        任务归属、进度、日志与结果位置
  cache/                       可重算的缩略图、音频分析等
```

迁移时带走源码、必要依赖、录音与谱包引用、已采用的生成素材和版本要求。单凭提示词和种子无法重建外部模型的图片。私聊、授权、凭据和缓存留在本机。移动工程可重新关联历史，复制的工程应区分本机实例。

<a id="candidate-history"></a>

## 候选、采用与 Git

1. 当前工程是 A。Agent 在独立草稿里制作 B，可反复改源码、生成和检查。内部试验只保留工作所需的文件，不为每次试验提交 Git。
2. Agent 把 B 交给用户时，聊天卡片固定到这一次的预览和作者文件。用户看完说「保留碎裂，重聚慢一点」，可直接基于 B 继续做 C。查看、对比或继续修改 B 都不改变 A。
3. 用户选择采用 C，宿主核对 A 之后有无手动改动。若合并改变了预览，先展示合并后的结果再让用户决定。采用时保留对应的生成器、依赖素材与创作说明，写入谱包仍是独立操作。

- 以一个工作目录和多个输出目录支持并列预览。并行改同一份源码时再考虑临时副本或 worktree。工程约定写入 `direction.md`，候选实验随草稿保存。
- 预览身份包含实际文件、未落盘编辑、精确差分、录音、种子和依赖。Git 提交号无法描述全部输入。区分只能回看的产物与可恢复编辑的版本。缓存和构建输出不进历史，未纳入的必要素材要明示。
- 采用或明确留档时才考虑提交。遇到已有仓库，先确认仓库边界、作者暂存区与无关改动。大文件存储和自动提交规则待定。恢复检查点时保护当前草稿，写入谱包另走[附件事务](<storyboard-ide-implementation.md#附件提交验收>)。
- 假如作者在 J1 运行时手改了标题，旧结果仍可回看。采用或撤回灯光时比较起始输入、J1 改动和当前版本，保留标题。重叠改动交给作者选择。宿主只能保证受控操作的版本检查，完整桌面权限下的外部工具可能直接改文件。

<a id="personal-library"></a>

## 哪些信息跨工程保留

| 用户说的话 | 建议如何处理 |
| --- | --- |
| 「这次把标题往上移」 | 只改当前作品，避免推断长期偏好 |
| 「这首歌后半段都不要歌词」 | 留在本工程，跨差分范围有歧义时再问 |
| 「以后我做标题都喜欢字间距大一点」 | Agent 先问是否保存为个人偏好，用户同意后再写入 |
| 「把这段标题收起来，下次还能用」 | 保存可复用的实现、必要素材、示例和出处 |
| 「记住这种先看高潮再决定全曲的工作方法」 | 先存简短偏好，只有需要多步工具配合时才考虑整理成 Skill |

当前明确要求优先于常用偏好。Agent 主动保存个人记忆、效果或 Skill 前先 Ask。明确收藏指令是否二次确认、如何批量选择及只存参考片段仍待定。提取、预览与复用见[个人库](<storyboard-ide-library.md>)。

## DeepSeek Harness 源码依据

下面均指 [deepseek-ai/deepseek-harness 固定提交](https://github.com/deepseek-ai/deepseek-harness/tree/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87)。本表依据上游源码、测试和文档。另在[临时探针](<verification.md#harness-probe>)单独运行日志缓冲和中断恢复函数，未启动完整 DSH 运行时。

| 主题 | 本次核实的行为 | 对我们的意义 |
| --- | --- | --- |
| 前台转后台 | [本地 Bash 实现](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/shell/tool-bash/src/index.ts#L405-L475)及[测试](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/shell/tool-bash/tests/background.spec.ts#L210-L270)在启用相应支持时先登记任务。前台等待超时且进程已启动，返回原任务 ID 和此前输出，后续可从相同位置继续读取。准备阶段超时另行处理。 | 手动「转后台」可复用同样的等待机制。此处核实的是超时转后台，手动按钮属于我们的提案。 |
| 后台并发 | [本地注册表](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/jobs/jobs-local/src/index.ts#L220-L240)按所有者限制活跃数，[默认值为 10](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/jobs/jobs-local/src/index.ts#L35)。 | 本项目不采用这个上限。工具自身占用设备或外部服务排队，应如实报告。 |
| 结果交付 | [任务生命周期与输出](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/jobs.zh.md)将登记与完成事件归给原会话，任务可以晚于该轮结束。用户查看日志与模型读取增量输出互不干扰。 | 切换聊天后仍能追溯结果，不会因用户展开日志导致模型漏读。 |
| 长会话 | [会话](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/session.zh.md)保存按顺序追加的事件，按需生成模型消息。[压缩](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/compaction.zh.md)和[崩溃恢复](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/persistence.zh.md)有明确的开始、结束与中断记录。 | 压缩后的模型输入和用户可回看的历史可以不同。重开后能区分“上次中断”和“已完成”。 |
| 工作区、跨会话引用 | [工作区](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/workspace.zh.md)将稳定 ID 与目录路径分开并记录会话归属。[会话引用](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/session-reference.zh.md)提供结构化跨会话引用。 | 项目可以有多个会话。把另一段对话的结论带过来，应能追溯来源。 |
