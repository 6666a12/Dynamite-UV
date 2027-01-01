# Storyboard Agent 需要从 Skill 学到什么

> 归档调研与审查。结论限于文中版本。现行功能见 [IDE 使用说明](<../../../storyboard-ide/README.md>)和[演出运行说明](<../../storyboard-runtime.md>)，后续取舍见[路线总览](<../../storyboard-ide-roadmap.md>)。

2026-12-14 设计调研。对应[系统提示词二稿](<../../storyboard-ide-prompt.md>)。以下为首轮试验建议，尚未做模型效果对照，也未移植上游实现。

**先假设模型会创作。** 让它拿到同一份工程、工具和参考资料，观察它还会在哪个决定上反复犯错。若只能说出“这个任务很专业”，还不足以支持内置一个 Skill。

## 系统提示词怎样写

- **DSH 把稳定指令和运行状态分开。** [组装入口](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/core/system-prompt/src/index.ts#L514-L538)分别注册身份和角色说明，[子系统说明](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/docs/subsystems/system-prompt.zh.md)描述不同作用域和压缩后重建。[持续目标收尾](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/goal/tool-goal/src/wrapup.ts#L17-L40)到完成或受阻时才分别给出报告要求。我们可以常驻“候选由作者采用”，仅在目标运行中提醒自主迭代。目标已经受阻，就换成恢复所需的信息，避免同时催促继续和停止。
- **Codex 给决策尺度。** [公开基础模板](https://github.com/openai/codex/blob/2cf1fa1e9ed5bbb516d47a21a4c22dd4b23111aa/codex-rs/models-manager/prompt.md#L149-L171)按改动范围选择验证深度，也区分新作和局部修改。对应到演出，新曲可自由设计整套视觉动机，作者圈了第二遍副歌就先查这次调用和共享定义。规则写清要保护什么，具体用何种特效留给模型。[模型模板选择](https://github.com/openai/codex/blob/2cf1fa1e9ed5bbb516d47a21a4c22dd4b23111aa/codex-rs/models-manager/src/model_info.rs#L47-L60)也说明这份模板不能代表所有线上模型的实际提示。
- **Gemini CLI 按当前可用能力组装。** [提示构造](https://github.com/google-gemini/gemini-cli/blob/1ae374fd57f77d95d0860c506b7e0c235cc0e085/packages/core/src/prompts/promptProvider.ts#L141-L176)检查交互、工具、记忆和 Skills，[发现段落](https://github.com/google-gemini/gemini-cli/blob/1ae374fd57f77d95d0860c506b7e0c235cc0e085/packages/core/src/prompts/snippets.ts#L314-L334)给名称、描述和位置。我们的首轮只提供少量内置摘要和个人库检索入口。当前请求不能接收音频且有分析工具，才补充检测路径。换模型或切工作区后重新判断。
- **DSH 和 Vercel 给了版本管理的例子。** [DSH 的文档 Skill](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/preset/agent-preset/skills/dsh-doc/SKILL.md)先确认实际版本，[加载入口](https://github.com/deepseek-ai/deepseek-harness/blob/bb6cdc38265d7e445b9ae6e18ff025cc918a9b87/packages/skill/tool-skill/src/index.ts#L122-L190)重新检查可用内容。[agent-browser 的入口](https://github.com/vercel-labs/agent-browser/blob/d0f06133e8e30f699c6ac7d435e4dd04c899beea/skills/agent-browser/SKILL.md#L13-L25)让已安装的 CLI 提供匹配版本的指南。我们可以由宿主返回目标播放器、SDK 和工具版本对应的示例。模型不必从记忆猜 API，Skill 也无需复制整套手册。

写完每条常驻指令，用两种相邻的用户意图检查它。例如“这儿为什么闪得厉害”与“帮我把这儿的闪烁压下去”都需要先确定消息引用。前者解释原因，后者才制作候选。把两个动作一律写成“发现问题就修复”会损害第一种交互。

## Skill 何时有价值

[Codex 的 Skill 编写指南](https://github.com/openai/codex/blob/2cf1fa1e9ed5bbb516d47a21a4c22dd4b23111aa/codex-rs/skills/src/assets/samples/skill-creator/SKILL.md#L12-L28)明确假定模型已有能力，只保留能改变判断的细节，脆弱的操作才写固定步骤。以下三个例子展示不同的增益。

1. **纠正通用经验在本产品中的错误。** [Remotion 的 3D 指南](https://github.com/remotion-dev/skills/blob/5aa7ec5dea3e3f8dcb97345393b05a4f43648e1a/skills/remotion-markup/3d.md#L8-L55)沿用 Three.js 常规知识，特别指出自由运行的动画在逐帧渲染时可能闪烁，要求绑定 `useCurrentFrame()`。对应到未来的 Shader 预览，可以测顺播、倒拖和直接跳转到同一时刻能否得到相同画面。粒子或反馈效果若依赖历史，要另行说明如何恢复状态。这个要求需等播放器能力确定后再写进制作指南。
2. **把可重复操作交给程序。** [Anthropic 的 webapp-testing](https://github.com/anthropics/skills/blob/c82f95bc9d46711013adb11f692bcd915f559ce0/skills/webapp-testing/SKILL.md)提供[服务管理脚本](https://github.com/anthropics/skills/blob/c82f95bc9d46711013adb11f692bcd915f559ce0/skills/webapp-testing/scripts/with_server.py)。同理，按差分和版本取对照帧、验证清单引用、检查写包冲突，适合由工具完成。Skill 只讲何时要换差分或把工程拿掉重试，以及怎样解释失败。
3. **模型会做，也可能值得有意改变偏好。** [Anthropic 的 frontend-design](https://github.com/anthropics/skills/blob/c82f95bc9d46711013adb11f692bcd915f559ce0/skills/frontend-design/SKILL.md)提供明确的视觉倾向。某位作者可能喜欢让熄灯早于重拍半拍，另一位恰好相反。这类经验适合工程创作说明或作者主动选用的风格 Skill。Agent 主动积累个人偏好或 Skill 前仍须 Ask。

## 十一类创作任务的取舍

| 方向 | 有工具和资料后，模型通常能承担什么 | 还缺什么，建议怎么给 |
| --- | --- | --- |
| 全曲构思与段落编排 | 设计动机、留白、重复和变化 | 工程文档保留作者取舍。风格包可选，先不内置统一导演教程 |
| UVSB 与生成器 | 写 C#／C++、读诊断、改调用 | **试验 `uvsb-authoring`**。补充跨 BPM 的时钟选择、共享片段与局部放置、生成结果溯源。按版本查 API |
| 音乐与谱面分析 | 在能听到或拿到数据时判断段落、重音和视觉呼应 | 给音频区间、拍位映射、频谱和起音检测工具。模型收不到声音时，多写乐理也补不上。若经常混淆检测时间与谱面偏移，再补针对性示例 |
| 素材制作与处理 | 编写处理脚本、拆层、调色、选择现成工具 | 宿主暴露本机工具和导入诊断。专有导入器有反复踩坑的约定时再随它提供指南 |
| 演出检查与局部修订 | 看对照、解释过亮原因、提出修正 | 先给取帧、合成预览与来源查询，将共享定义误改等例子放进 UVSB 的按需参考。若独立审片也频繁漏查，再拆分 |
| 效果制作与注册 | 提取参数、整理依赖、制作示例 | **试验 `effect-creation`**。重点是怎样剥离原曲假设、换拍点做独立预览。注册和校验由宿主执行。将来若工具完全覆盖，可撤掉 |
| 版本比较与组合 | 判断 B 的前奏如何接 C 的尾奏 | 工具给共同来源、区间差分、依赖与冲突。模型处理审美取舍，作者决定采用 |
| 写入与导出 | 解释目标差分、变更和冲突 | 宿主负责输入核对、事务写入与导出校验，未加载 Skill 时也要可靠 |
| Shader | 编写材质和数学表达式 | 先给[可运行示例](<../../storyboard-stage.md>)和 Godot 编译诊断，复测重复性错误后再考虑 Skill |
| 3D | 设计镜头、编排动画、使用已有工具链 | 先查现成工具的指南，补本产品坐标与导出限制。区分离线烘焙和实时能力 |
| 高级音乐与谱面驱动 | 将可用特征映射到视觉参数 | 后续提供分轨、频带、时间基准和查询接口。先让基础分析和驱动共用数据，避免重复写两套说明 |

**一个能区分“懂编程”和“懂这个播放器”的例子。** 一道匀速跟拍的扫光，前两拍 120 BPM，后两拍 60 BPM，共 3 秒。到变速点时应走完一半，按首尾毫秒做线性插值只走了三分之一。两个端点都能通过测试。同一处的状态灯若要求亮 480 毫秒，反而应该使用媒体时长。现有 [Switchyard 示例](<../../../tools/storyboard-sdk-demo/Switchyard.cs#L36-L55>)包含两种时钟的用法。若给模型这个示例和 [SDK 说明](<../../storyboard-sdk-v1.md#32-chartview>)就能稳定做对，这部分可以从 Skill 中删掉。

## 如何证明值得内置

[Anthropic 的评估办法](https://github.com/anthropics/skills/blob/c82f95bc9d46711013adb11f692bcd915f559ce0/skills/skill-creator/SKILL.md#L169-L187)有同题基线，并用[盲评和容易误触发的相邻请求](https://github.com/anthropics/skills/blob/c82f95bc9d46711013adb11f692bcd915f559ce0/skills/skill-creator/SKILL.md#L327-L357)检查效果。[SkillsBench v4 摘要](https://arxiv.org/abs/2602.12670v4)报告在 87 个任务、18 种模型与运行时组合上，精选 Skills 让平均通过率从 33.9% 提升到 50.5%，不同组合增益在 4.1 到 25.7 个百分点之间。这是外部任务结果，本产品仍要按实际模型和工具组合验证。

同模型、同工具、同工程起点、同一批可查资料，分三组独立重复。每轮重置候选和个人库，保留一批写指南时没见过的题。

| 组别 | 唯一变化 | 回答的问题 |
| --- | --- | --- |
| A | 只给工具与可查的文档、示例 | 模型本来能做到哪一步 |
| B | 另给 Skill 的简短描述，模型自行决定加载 | 实际使用能否受益，是否频繁误触发 |
| C | 在 B 的基础上直接提供正文 | 指南本身是否有效，能否把发现失败与内容无效分开 |

- **时序与范围**。测跨 BPM 中点、固定时长灯、只改第二遍而第一遍不变。负例用“只讨论这段适合什么风格”，不应加载生成教程或修改工程。
- **资源复用**。“把这段光带整理成可跨曲复用的资源”要在原工程不可用时换一组拍点播放。“只改本曲光带颜色”不应进入注册流程。“这个光带很好看”不构成收藏或采用授权。
- **成本与质量**。记录正确率、漏用和误用、工具重试、耗时与上下文开销。创作题打乱顺序盲看同一段可播放结果，比较音乐呼应、读谱和意图保持。模型能否听音频分别记录，避免把多拿到一份输入算成 Skill 的收益。

C 有收益而 B 没有，先查发现描述和加载路径。B 与 A 相当时，只有显著减少重试或制作成本等实际收益才支持保留。若三组都失败，检查输入、接口或诊断是否缺失。模型或宿主大版本变化后复测，允许撤掉已经多余的内容。当前只做了[请求开销探针](<2026-12-14-storyboard-probes.md#storyboard-prompt-budget>)。
