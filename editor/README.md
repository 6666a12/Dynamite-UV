# DynaMaker UV

第一次使用可以先读[网页入门教程](../site/guide.html)；本地预览和网页部署见[网页说明](../docs/website.md)。本文主要面向构建、开发与验证。

Windows 制谱器采用两个协作进程：`shell/` 是 .NET 10 / Avalonia 工作台，当前 Godot 4.7.1 Mono/.NET 9 项目提供共用游戏舞台与音频。Shell 通过 Win32 HWND 嵌入 Godot，并用 JSON-lines IPC 传递 Chart、预览控制和输入事件。

不进入 Android APK；不引用 client 项目或链接 client 源码。UI 依赖使用公开 NuGet 包，不依赖 `.tmp` 研究源码。

## 当前可用

启动后先看到项目起始页。点「打开谱面包」（Ctrl+O）选谱包目录，或点「新建谱面包」（Ctrl+N）创建草稿。进入项目才恢复面板并启动舞台；停在起始页不会启动 Godot。

- 可新建、打开、保存和另存本地 v2／v3 目录包，新建默认 v2。工作包可以保留空差分，游玩校验另行执行。可添加、切换、复制、删除和重排差分。「+ 差分」默认沿用当前录音、完整 BPM 表和偏移，也可换录音并重新对轨。见[保存与差分管理](../site/guide.html#save)。
- 包与差分设置可编辑元数据、音频偏移、试听区间和音频／封面替换。元数据、偏移和试听改动可一起撤销；换录音、换封面及切回包默认录音不进入谱面撤销历史，仍需显式保存。
- 舞台主体键循环左／中／右／三面平展／全特效，箭头选择任意一项。前三个面接 SELECT、PLACE、PATH 和 PAN；平展只允许选择、移动现有音符和路径点，不能换轨、创建、删除、调宽或拆点。全特效显示真实三面 Auto、残影和判定，舞台画布不写谱。
- 底栏共用拍尺，支持全曲定位、Note／路径点移时、全局 Scroll 以及 v3 所选 Note 的局部速度／位置关键点；可以拉高或缩到紧凑模式。舞台右下角显示真实时间和小节。
- Inspector、对轨和事件参数区都用 `Enter` 提交当前组、`Esc` 恢复已提交的值；新增、删除、保存和导入仍用明确命令。支持批量改选区、路径细分、两段式 Hold/Mixer、宽度记忆和精确拍位。切换视图不会丢失合法的尾点草稿，回原面继续。
- WAV／MP3／Ogg Vorbis／FLAC 音频预览，`Q/E` 只调整全特效画面的玩家落速，`W/S` 调整所有视图的音乐倍率。视图切换不重新加载谱面或音频。
- 中英文即时切换、Dock 浮动/还原、Suki 动效档位；`F1` 查看完整快捷键。

已接设置与布局持久化、基础复制粘贴（Ctrl+C/V，完整路径，播放头网格锚点，一次撤销）；用户数据独立保存在 `%LOCALAPPDATA%/DynaMakerUV/`，不写安装目录。多选精确编辑已接入；对象磁吸已隐藏并停用，算法完善暂缓。制谱器读写本地 v2／v3 目录包，不直接读写 ZIP。真实波形不作为当前目标。当前源码可通过 **插件 → 导入 BPM** 从 Malody `.mc` 和 osu! `.osu` 预览并替换当前差分的 BPM 与音频偏移，支持一次撤销，不导入音符或素材；详见 [BPM 导入](../docs/dyna-maker-uv.md#导入-bpm-与音频对轨)。首个稳定版本前不做公开插件 API。

## 当前测试包

用户已确认 `windows-x64-test-v1` 为现有测试包基线。完整便携包由 [打包工具](../tools/editor-release/README.md) 合并Shell、Godot舞台和离线运行时生成；Godot export preset单独仍只负责舞台。当前ZIP身份/hash与验证记录见 [测试基线](../docs/verification.md#当前-windows-编辑器测试包基线)，不在多处复制易过期的包名。

完整解压后运行 `DynaMakerUV.exe`；卸载前关闭编辑器，再运行 `Uninstall.cmd` 并确认。卸载保留额外谱包、修改文件和用户偏好，不是安装器或系统应用注册。请把个人谱包放在独立目录。

基线已包含首次保存目录规范化、后台保存快照版本、文本框保存快捷键与资源保存归属修复。旧包的跨保存历史媒体恢复限制见[测试包记录](../docs/verification.md#基线中的修复与保留边界)，不代表当前源码的撤销规则。GPU／DPI、干净机器及许可证／签名等公开发行检查仍未完全覆盖。

## 构建与启动

先保存工作并正常关闭现有制谱器，确认其 Godot 子进程已退出，再从 **community 根目录**执行。下面用 PowerShell 7 的 `&&`：两端 Debug 构建都成功才启动，不会在 DLL 被占用时继续运行旧版本。只构建 Release 不会更新这个入口。

```powershell
dotnet build editor/DynaMakerUv.Editor.csproj -c Debug &&
  dotnet build editor/shell/DynaMakerUv.Editor.Shell.csproj -c Debug &&
  dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -c Debug --no-build
```

Shell 默认使用外层 `godot/` 的 Godot 4.7.1 Mono；可用环境变量 `DYNAMAKER_GODOT` 指定引擎可执行文件。直接用 Godot 启动 `editor` 仅用于原生舞台调试，不会显示 Avalonia 工作台。

## 验证

```powershell
# 纯 UI/真实文件/命令回归，不启动 Godot
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -- --headless

# 独立空草稿窗口：空舞台、首次 Note 放置和首次保存
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -- --smoke-empty builds/editor-shell-empty-smoke

# 完整窗口：包/音频加载、Note 选择、快捷键、放置/路径、保存、Dock 与中英文截图
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -- --smoke builds/editor-shell-smoke

# 五视图、时间轴高度、切换前后的音频与 HWND；不模拟全局鼠标
$env:DYNA_VERIFY_STAGE_VIEWS_ONLY = "1"
dotnet run --project editor/shell/DynaMakerUv.Editor.Shell.csproj -- --smoke .tmp/editor-stage-views-desktop
Remove-Item Env:DYNA_VERIFY_STAGE_VIEWS_ONLY

# 原生舞台模型、手势、真实 Auto 投影和回执（先关闭旧制谱器）
& "..\godot\Godot_v4.7.1-stable_mono_win64\Godot_v4.7.1-stable_mono_win64_console.exe" --headless --path editor -- --verify-stage-views

# 核心回归与统一非图形门禁
dotnet run --project tools/chart-editor-tests/ChartEditorTests.csproj
python -B tools/verify.py --no-restore
```

详细语义见 [DynaMaker UV 当前说明](<../docs/dyna-maker-uv.md>)。仅可使用获授权的 clean-room 内容；参考项目和原版素材不得进入发行内容。
