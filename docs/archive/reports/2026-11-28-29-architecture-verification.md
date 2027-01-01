# 架构反例、作者数据修复与长谱测量 · 2026-11-28 至 29

> 从验证页归档。执行结果、包身份和用户反馈只适用于文中标明的版本。路径按仓库根目录理解，本机产物不随克隆提供。现行状态与复验入口见[验证记录](<../../verification.md>)。

<a id="architecture-audit-20261128"></a>

## 2026-11-28 · 架构审计的执行证据

对象为 `main` 在 `7b5a046` 加当时未提交修改的 Windows 工作树，不是 11 月 12 日的桌面测试包。判断、源码链及验收建议见[历史架构审计](<2026-11-28-architecture-audit.md>)；后续修复见[作者数据、舞台归属与长谱预览](<#editor-authoring-repairs>)。

- `python -B tools/verify.py --configuration Release --no-restore` 通过：游戏、原生舞台、Shell、Storyboard CLI/SDK 示例构建 0 错误，Shell 有 10 条既有警告；核心、制谱、回环网络、商店、无窗口 Shell 与发布工具回归通过。另跑结构 `--report`（550 个 C# 源文件）、站点检查和 chart-tool `self-test`，均通过。
- 在[原创 golden pack](<../../../schemas/chart-format-v2/examples/golden-pack>)的独立临时副本上调用 `EditorDocumentSession`。四项观察：① 两个会话分别改曲名与曲师，后者保存成功却恢复了旧曲名；② 删除独占录音的差分并保存后，Undo 恢复路径但不恢复文件，再保存被 strict writer 拒绝；③ 把差分文件名改成包内已有的额外 JSON 后保存成功，额外文件原文被谱面替换；④ 带本地演出的差分改 ID 后，预检从 `Valid` 变为 `NotBound`，整体仍成功并报 `UVSB104`。这是四个**反例**，不是四个修复通过项。本地探针（`.tmp/architecture-review-20261128-probe/Program.cs`）与原始输出（`.tmp/architecture-review-20261128-probe/results-with-storyboard.txt`）仅供本机追溯，未纳入默认 CI；各操作条件已写入审计正文。
- 未启动 Godot、未做真实 HWND/听感/设备或性能验收、未连真实 PostgreSQL、未做进程断电或恢复演练、未导出或验收本轮安装包，亦未验证远端部署。没有修改产品代码。

<a id="editor-authoring-repairs"></a>

## 2026-11-29 · DynaMaker 作者数据、舞台归属与长谱预览

对象是 Windows 本地 `main`（`e8bfbde` 加本轮工作树），不是 11 月 12 日的测试包。下列专项使用原创临时谱包和录音。没有启动 Godot、打包、部署或进行用户实机验收。

最终整仓 `python -B tools/verify.py --configuration Release --no-restore` 退出 0，输出 `VERIFICATION PASS`。结构检查覆盖 590 个 C# 源文件；游戏、编辑器舞台、Shell、Storyboard CLI 和 SDK 示例均构建成功，Shell 有 10 条既有警告。核心、制谱、回环网络、商店、Avalonia 无窗口、发布工具三组 Python 回归（73＋4＋6）及 `git diff --check` 全部通过。

| 行为 | 验证与结果 |
| --- | --- |
| E1、E3、E5：多窗口和文件归属 | [保存冲突回归](<../../../tools/chart-editor-tests/Packages/EditorConflictTests.cs>)：两个独立会话分别改曲名、曲师及音符，三方合并保留双方改动；争同一字段则指出冲突。覆盖只认本次核对的磁盘代，保留外部新增差分及其录音。取消、选中已有文件的目录、写入失败均不使原草稿失去撤销历史；覆盖时发生的新编辑仍为 dirty。合法相对路径不能覆盖陌生手稿。写包专项还检查另存到源的后代在首次写入前拒绝。 |
| E2、E8：删除与绑定 | [作者意图](<../../../tools/chart-editor-tests/Documents/EditorAuthorIntentTests.cs>)和 [18 项实际 Avalonia 控件检查](<../../../editor/shell/Dialogs/ChartAuthorImpactVerification.cs>)：普通删差分 → 存 → 撤销 → 存 → 重开，录音 SHA-256 不变。勾选永久删除后，取消最终确认没有改变包内路径、哈希或时间戳；核对通过并提交，才限制旧 Undo/Redo。已绑定差分改 ID 后原脚本仍能预检；复制不继承、删除不动共享脚本。 |
| E4：提交中断与未保存工作 | [事务断点](<../../../tools/chart-editor-tests/Packages/WriterRecoveryTests.cs>)在比较代、准备、备份、安装、提交决议和清理等 **15 个位置真实强杀子进程**，随后重新打开；另验损坏备份、外部改写、伪造和重放的清单。与包分开的[自动恢复稿](<../../../tools/chart-editor-tests/Documents/EditorRecoveryTests.cs>)实测在原子发布前后两个点强杀，以及两窗口隔离、上次完整代回退、原始媒体丢失、永久删除后不复活、同名同长度同修改时间的录音被明确重选。[恢复宿主](<../../../editor/shell/Recovery/WorkbenchRecoveryVerification.cs>)无窗口执行恢复／保留／丢弃选择。结论限本机进程中止，不是断电或任意外部读者的多文件瞬时快照保证。 |
| E6：工作的保存与可玩性 | 空差分、音符超出录音、录音字节暂不可解码，都能作为真实目录工作包保存并重开。对同一份当前工作显式校验会失败且不写盘；严格解码和视频导出仍拒绝对应不可玩输入。 |
| E7、E9、编辑器侧 G3：舞台与录音 | [Shell 无窗口事件](<../../../editor/shell/StageBoundaryVerification.cs>)用相同音符／节点 ID 排队，覆盖 A→B→A、舞台重启、同代连续放置、固定边变化及撤销。[音频专项](<../../../tools/chart-editor-tests/Preview/EditorPreviewAudioTests.cs>) 27 项：无效 WAV 或摘要不符时清除旧声音，只在完整加载或换录音时重试；可辨识的合成 PCM 20 秒换 40 秒，等长度且等 mtime 换内容，跨差分不重复解码；进入负秒立即停旧流，过零仅启动一次，PAN、暂停及变速不绕过它。没有把事件或解码回调等同于实机听感。 |

### X2 · 长谱测量（静态模型）

[基准](<../../../tools/chart-editor-tests/Preview/EditorStaticStageBenchmark.cs>)使用相同的 1920×1080 视口、播放头 10 秒、倍率 1；修改一颗可见 Hold 的头部中心。先补完实际 V2 运行图，再测新快照建索引、查窗与整数显示槽；耗时为 Release 预热后 7 次中位数。节点需求按现有本体/子节点、连接体/外框的结构计数，不含常驻根、原生提交和 GPU。

| 源父音符 | 运行时点 | 旧模型每改一次创建／释放 | 新模型冷建 | 新模型同次创建／释放 | 新索引＋查询＋槽（ms） | 已建索引 seek 查询（ms） |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1,000 | 1,126 | 2,441／2,441 | 179 | 0／0 | 0.768 | 0.089 |
| 10,000 | 11,250 | 24,375／24,375 | 179 | 0／0 | 2.637 | 0.141 |
| 50,000 | 56,250 | 121,875／121,875 | 179 | 0／0 | 15.530 | 0.338 |

三组都是 82 个本体和 10 条路径段候选。[差分对照](<../../../tools/chart-editor-tests/Preview/EditorStaticStageTests.cs>)覆盖长 Hold/Mixer 只有中段入窗、变速、黑边、双轴 PAN、跨屏选区，以及 6,000 颗音符全部同屏不硬裁。新图仍要复制并适配全谱、重建 CPU 索引；这些数值不是按键到屏幕的延迟或帧率。[停滞写端测试](<../../../editor/shell/StageCommandOutboxVerification.cs>)验证队列只合并同一加载代未消费的相邻显示更新，不跨 seek、模态或切谱命令。

### X2 · Windows 匿名管道（无舞台进程）

[管道基准](<../../../editor/shell/StagePipeBenchmark.cs>)在同一进程的两个线程间使用真实匿名管道。两组走相同的文档命令、完整快照和实际舞台消息编码，逐字节核对收到的 JSON 及换行。一组在调用线程编码、写入、刷新；另一组走实际后台队列。各发一条消息，不借用合并收益。下表为 Windows x64／.NET 10 Release，读端在开始写入后故意等待 30 ms，三对交替采样的中位数；另有首读不延迟的对照。

| 源父音符 | 消息（字节） | 调用线程返回：同步 → 队列（ms） | 从开始编辑到读完换行：同步 → 队列（ms） |
| ---: | ---: | ---: | ---: |
| 1,000 | 416,022 | 47.4 → 2.0 | 47.4 → 46.3 |
| 10,000 | 4,151,281 | 111.3 → 7.2 | 111.3 → 123.5 |
| 50,000 | 20,795,685 | 389.4 → 50.5 | 389.4 → 416.2 |

50k 时，单次入队约 0.016 ms，但调用线程仍花时间制作全谱快照。后台写入到收到完整换行约 105 ms，含人为等待、调度和读取。**解除调用线程等待，不代表谱面更快显示。** 这个读端不解析谱面、不渲染、没有原生窗口。

复现：

```powershell
python -B tools/verify.py --configuration Release --no-restore
dotnet run --project tools/chart-editor-tests -c Release --no-build -- --stage-static-benchmark
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -c Release --no-build -- --stage-pipe-benchmark
```

定向制谱回归还可使用 `--editable-save`、`--writer-recovery`、`--author-recovery`、`--author-intent`、`--preview-audio`、`--stage-static-tests`。这些正确性用例进入默认回归；耗时测量没有作为机器间通用的合格线。
