# 音符配色

从「设置 → 音符与特效 → 编辑配色」进入。按 1920×1080 设计坐标绘制，随菜单安全区缩放。

## 调色与观察

- 点样张或右侧类型键选择音符。六类样张并排比较原方案与草稿，Hold 展示头、条身和尾。拖动色相条与饱和度 / 明度区调色，或输入六位 HEX、0–255 的 RGB 分量。最近色保留本次运行的五项。
- 「测试命中」预览真实材质和效果。「爆发颜色」可选跟随音符或固定颜色。「恢复此颜色」使用出厂色。
- 按住「对比原方案」显示入页时同槽的快照。新槽没有原色时取入页活动槽。松开或失焦恢复草稿，应用后本次比较基准仍不变。
- 「可读性观察」在 `#05070F`、`#18212D`、`#35424F` 三种固定背景上比较同尺寸样张。可看最近类型或手选对照，返回保留草稿。对比度只计算基础色相对亮度，色差使用 CIE76。数值不计发光、条身透明度、全局亮度或动态背景，仅供参考。

## 草稿、预设与保存

进入时复制十槽配色库、当前槽和爆发跟随选项。所有操作先改草稿。

1. 点空槽新建，复制当前配色。名称为 1–12 位英文字母、数字、空格或连字符，去除首尾空格后转为大写，拒绝重名。槽 1 可调色和重命名，不能清空。
2. 清空当前槽和恢复六色都需确认。清空后回到槽 1。恢复六色保留槽名和爆发偏好。「配色码」支持[本机导入和导出](<game-ui.md#离线分享与本机数据>)，从调色页导入只更新草稿。
3. 最多保留 20 步撤销与重做。一次拖动合并为一步，取消恢复拖动前的颜色，净零变化不占历史。桌面也可用 Ctrl / Cmd 加 Z、Shift+Z 或 Y、S，分别撤销、重做、应用。
4. 切换到另一个已有槽或离开时，如有修改可选「全部应用」「放弃修改」或「取消」。选择范围是整个配色库。放弃后若目标槽消失，保留提示并停止切换。
5. 「应用配色」与其他设置一起写入 `user://settings.json`。先写同目录临时文件，再替换目标。失败时回滚内存设置并保留草稿。桌面回归不覆盖手机存储异常或断电恢复。

## 代码职责

- [NoteColorsScreen](<../client/scripts/ui/note_colors/NoteColorsScreen.cs>) 管理调色与观察两个页面状态、操作和返回流程。[TouchPage](<../client/scripts/ui/common/TouchPage.cs>) 管理触点捕获、拖动和取消。
- [PaletteState](<../client/scripts/ui/note_colors/PaletteState.cs>) 管理当前颜色、手势、最近色与原方案比较。[NotePaletteDraft](<../client/scripts/ui/note_colors/NotePaletteDraft.cs>) 管理快照、历史和应用基准，核心测试直接链接。
- [PaletteSheet](<../client/scripts/ui/note_colors/PaletteSheet.cs>) 负责预设、名称、HEX、RGB 与确认弹窗。[CodeSheet](<../client/scripts/ui/note_colors/CodeSheet.cs>) 和 [SharePayload](<../client/scripts/ui/note_colors/SharePayload.cs>) 负责分享码校验、预览与确认。调色页导入先进入草稿。
- [SpecimenBoard](<../client/scripts/ui/note_colors/SpecimenBoard.cs>) 组织 [NotePaletteSpecimen](<../client/scripts/ui/note_colors/NotePaletteSpecimen.cs>) 的真实音符、Hold 与命中效果。游玩全局配色在应用前保持不变。
- [SettingsFilePersistence](<../shared/IO/SettingsFilePersistence.cs>) 执行设置文件的分阶段写入。

共用视觉位于 [presentation](<../presentation/>)，两端分别携带材质与字体等资源。Public 验包需检查 `note_colors.tscn` 和 `note_material.gdshader`，见[发布流程](<releasing.md>)。

[旧版测试和验收范围](<archive/art/2026-10-11-result-and-palette.md#2026-10-20-音符配色验证>)保留了当时的警告和复核清单。2026-11-07 的用户确认针对旧版，迁入后的[执行记录](<verification.md#client-ui-integration>)与手机验收分开判断。
