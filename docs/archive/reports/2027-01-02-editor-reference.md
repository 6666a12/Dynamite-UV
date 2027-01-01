# DynaMaker UV · 旧候选运行时与交互参考

> 2027-01-02 从工作台说明摘录。以下“当前”均按原记录理解。本机目录可能已清理。现行操作见[工作台说明](<../../dyna-maker-uv.md>)，打包参数见[打包工具](<../../../tools/editor-release/README.md>)，固定基线及复验见[验证记录](<../../verification.md>)。

## DynaMaker Modified 参考源码

本机已有源码快照，位置是 **`third_party/dynamaker-modified-reference/`**（相对 community 根目录）。来源及版本记录在目录内的 `ORIGIN.md`：上游为 [dynamaker-tool/dynamaker-modified](https://github.com/dynamaker-tool/dynamaker-modified)，固定在[提交 `99a5a60`](https://github.com/dynamaker-tool/dynamaker-modified/tree/99a5a6049f5bc3ee69e5c8cd3a72f4d8c1e99a8d)。这是去除素材的源码快照，无独立 `.git`，不必再次克隆即可查实现；换机器后若没有此目录，可查看固定提交的在线源码。

**查舞台右键菜单：** 从快照下的 `app/src/Script/` 进入。[playView.js 的菜单行定义](https://github.com/dynamaker-tool/dynamaker-modified/blob/99a5a6049f5bc3ee69e5c8cd3a72f4d8c1e99a8d/app/src/Script/playView.js#L28-L48)列出每行位置和高度；[菜单绘制与鼠标热区](https://github.com/dynamaker-tool/dynamaker-modified/blob/99a5a6049f5bc3ee69e5c8cd3a72f4d8c1e99a8d/app/src/Script/playView.js#L1675-L1750)决定放置面和音量如何跟随鼠标；[mouse.js 的右键分支](https://github.com/dynamaker-tool/dynamaker-modified/blob/99a5a6049f5bc3ee69e5c8cd3a72f4d8c1e99a8d/app/src/Script/mouse.js#L469-L532)决定弹出位置、选区菜单和取消手势。这些细节对应 Modified 的固定版本，不笼统归为所有初版行为。

## 2026 年 11 月候选构成与启动检查

- 用户入口是包根目录的原生 `DynaMakerUV.exe`，不依赖任何 .NET 才能进入运行时探测。它检查 x64 .NET 10 兼容启动能力：系统安装可用时运行普通 `shell/`；当前测试基线不可用时启动 `shell-bundled/` 的裁剪自包含Shell。旧完整运行时方案的 `runtime/` 仅用于未启用精简profile的构建。
- 探测是一次独立的 `--runtime-check` 子进程，不把应用崩溃误判成运行时缺失；真正的 Shell 退出码不会自动在第二套运行时重试。`--bundled-runtime` 可用于诊断/复验，`--launcher-check` 只检查选择链路。
- 启动器设置 `DOTNET_MULTILEVEL_LOOKUP=0` 并固定到选中的运行时，避免系统其他架构或全局目录偷偷改变结果。运行来源写入 `%LOCALAPPDATA%/DynaMakerUV/logs/launcher.log`。
- Shell 发布目录包含 `shell/`，Godot 导出舞台包含 `stage/DynaMakerStage.exe`、`.pck` 及数据目录；包根还带 `distribution.json`、`files.sha256.json`、许可证/第三方通知和 `README.txt`。必须整体解压，不能只复制入口 EXE。
- 4.7.1 Godot Windows .NET 导出模板自身按自包含方式携带舞台运行时。隔离探针证明仅移除其运行时并设置 `DOTNET_ROOT` 无法启动；因此当前不宣称舞台也遵循系统优先，首候选包是“Shell 系统优先/包内兜底 + Godot 舞台自包含”。
- 构建脚本在独立空项目挂载最终舞台PCK，检查两种音符shader及共享字体能实际加载；这些由C#字符串动态引用的资源必须显式列入导出preset，源码中存在不等于已经打包。该检查不替代GPU画面验收。
- 候选包不含自动更新、不含签名，`distributionStatus` 明确为本地候选；NuGet 依赖中仍有若干包只有 SPDX/license 元数据而没有随包 notice 文件，完成依赖归属复核并补齐后才能公开分发。
- 2026-11-12 用户确认当前带卸载入口的包作为现有测试基线，暂时固定 `--profile windows-x64-test-v1`（[配置](<../../../tools/editor-release/test-profile.json>)、[构建说明](<../../../tools/editor-release/README.md>)）；包名/hash统一见[当前测试基线](<../../verification.md#当前-windows-编辑器测试包基线>)。参数漂移必须显式复核；不是免除许可证/干净机器等发布检查。便携包附Uninstall.cmd，确认后仅删除清单内hash未变的程序文件，保留谱包/额外文件/修改文件和用户偏好，不创建系统安装项，遵守PowerShell执行策略。
- 实验精简参数：`tools/editor-release/build.py --trimmed-fallback` 保留普通 `shell/` 供系统.NET使用，另发布 `shell-bundled/` 自包含裁剪应用作离线兜底；它不是可供任意应用使用的通用.NET安装。`--trimmed-stage` 保留GodotSharp/项目程序集和原生托管入口，仅裁剪可达运行时依赖。不指定 profile 时两项均需显式启用；固定测试配置 `windows-x64-test-v1` 已启用两项。裁剪警告和实际覆盖以 verification 为准；不得用一次启动成功替代保存、布局、音频和原生舞台验证。

### 差分与媒体的专项复验

11 月 27 日 Windows 已确认新增差分、换录音／复制对轨、保存重开的日常流程。已处理媒体引用隔离和未引用待导入清理、选区主对象与 TIMING Delete、CUSTOM 副本重名、TECH 标签、长歌时间轴与精确播放头。媒体改动已从谱面撤销历史拆出。游戏和发行严格写包仍拒绝空差分；当前制谱器的目录保存可以原样保留空谱，无须补占位 Note。此变更及恢复、冲突流程属于较新的源码，不应归入 11 月 27 日的 Windows 用户验收。

[11 月 19 日审查](<2026-11-19-editor-difficulty-review.md>)留有按当前版本复验的场景：PATH 的 Z 自由插点（不同于拖动）、一组选择的两份未提交表单、继承试听超过新录音、封面替换后的编码／后缀和本地／商店格式差异、仅改文件名大小写、逗号或分号署名、Unicode 码点计数、草稿音频扩展名与严格 writer 不一致、显式清除封面和包试听，以及包 `revision` 与 Ctrl+S 的文案差异。旧复现不等于当前缺陷；日常流程通过也不覆盖这些异常路径。
