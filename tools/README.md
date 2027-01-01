# 仓库工具索引

从仓库根目录运行下面的命令。先选任务，不必按文件名猜用途。这里是可调用工具的入口；实现库、测试数据、引擎脚本和构建产物另有说明，不应作为独立命令运行。

| 要做什么 | 优先用哪个入口 | 边界 |
| --- | --- | --- |
| 验证本次代码改动 | `python -B tools/verify.py --no-restore` → [构建与回归](<docs/build-release-and-site.md#日常验证与结构门禁>) | 已恢复依赖时使用 `--no-restore`；不会打开 Godot 窗口或出包。 |
| 复验正式客户端菜单 | [菜单测试](<client-menu-qa/README.md>) | 用正式 Debug 程序集、临时玩家目录和回环服务，详见[验证记录](<../docs/verification.md#client-ui-integration>)。 |
| 查看还缺哪项验收、如何运行专项 | [验证状态与操作](<../docs/verification.md>) · [谱面、编辑器与测试档案](<docs/authoring-and-tests.md>) | 区分纯模型、隔离 Godot、真实窗口、设备和正式包。 |
| 验证 strict v2、比 Digest、迁移已有 legacy 包 | [ChartTool 命令](<docs/authoring-and-tests.md#谱包命令>) | 使用新输出目录，不改原始输入。新建谱包用 [DynaMaker UV](<../docs/dyna-maker-uv.md>)。 |
| 写、检查或演示 UVSB | [Storyboard CLI、SDK、示例与性能工具](<docs/authoring-and-tests.md#uvsb-工具与作者-sdk>) | 编译器/SDK 源码不是 CLI；样例或性能脚本不作为发行验证。 |
| 跑选曲、游戏、制谱器或商店回归 | [各测试入口](<docs/authoring-and-tests.md>) · [构建与回归](<docs/build-release-and-site.md>) | 普通改动不要直接开游戏；窗口实验仅在测试路径和环境明确时进行。 |
| 构建或检查 Windows 候选包、录制组件 | [Windows 编辑器与录制](<docs/build-release-and-site.md#windows-x64-制谱器候选包>) | 只创建或检查本地候选；安装、删除、出包、发布不是日常验证的一部分。 |
| 检查 Android 候选与公开资产来源 | [Android 与资产门禁](<docs/build-release-and-site.md#android-apk-门禁与发布回归>) · [发布流程](<../docs/releasing.md>) | 仅已有发布流程；需明确授权，不能把 Internal 数据交付到 Public。 |
| 检查网站、更新教程与项目页 | [站点工具](<docs/build-release-and-site.md#静态站点>) | 以本地预览和只读门禁为先；实际远端发布有独立流程。 |
| 原创音效、评级素材、私有旧谱统计 | [资产与统计工具](<docs/assets-and-diagnostics.md>) | 普通验证不会运行生成器；资产输入和写入范围见各档案。 |
| 从旧笔记找不到脚本或参数 | [退役记录与替代入口](<docs/retired-tools.md>) | 历史命令不保证适用于当前版本。 |

## 如何维护

- **入口或参数变更时一并更新档案。** 档案至少写用途、调用例、输入或必需依赖、输出位置与副作用；版本、格式或运行约束优先链接对应原文，不复制整份规格。
- **判断能否退役先查调用方。** 除了源码 import 和项目引用，还查 CI、测试、现行文档、发布来源清单。手动诊断、可复现资产和维护脚本不能只因没被 CI 调用而删。历史记录可以保留旧路径并加退役索引，不改写当时的验证结论。
- **把安全边界写在命令旁边。** 比如是否连网、开窗、覆盖、出包或碰受控资料，先说明再运行。忽略的本地环境、用户缓存和既有产物不属于源码清理范围。不要提交凭据、原版资料或详细私有报告。
