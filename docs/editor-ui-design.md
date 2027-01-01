# Penpot 页面与施工约定

本页用于定位和安全修改设计稿。当前游戏按[本体界面](<game-ui.md>)、[动效](<ui-motion.md>)和[触屏约束](<../AGENTS.md#game-touch-contract>)实施。制谱器按 [DynaMaker UV](<dyna-maker-uv.md>) 和[编辑器交互准则](<../AGENTS.md#editor-interaction-contract>)实施。旧 [Editor 画板](<archive/art/2026-10-editor-ui-design.md>)仅供追溯。

## 连接与操作前检查

1. 在浏览器打开 **Dynamaker UV UI design**，文件 ID 为 `24d9d841-759d-81bc-8008-b55a77e8150d`。启动 Penpot MCP Plugin 并保持标签页前台。先只读检查文件、活动页和对象，确认能访问画布。
2. Penpot MCP 使用 streamable HTTP。带 `userToken` 的完整 URL 只存本机私有配置，禁止打印或提交。自写客户端要带 `User-Agent`。本机工具和连接可能已变化，不依赖 `.tmp/` 脚本。
3. 每次调用先核对文件 ID、活动页 ID 及名称。`penpot.openPage(page)` 异步切页，下一次调用再确认。创建页面不会自动切页。用户切页或标签重载后重新读取对象，不跨页复用引用。
4. 修改前核对目标板 ID、名称、父级、边界和本次允许改动的范围。批量迁移先保存版本，按重建、读回、验证、核对授权的顺序处理源对象。历史删除许可不沿用。
5. 超时或 `tab suspended` 后恢复前台并重新读取。写入可能已经成功，确认实际结果再重试。导出成功、属性相符和人工视觉验收分别记录。

<a id="11-当前页面与功能拆分"></a>

## 页面索引

下表依据 2026-11-12 的六页迁移记录，页面名前缀为 `Game UI — `。列出当次整理的 34 板，后续新增画板见下方链接。原 `Game UI` 与 `Editor UI` 页已删除。历史 ID 映射保存在文件插件数据 `gameUiMigration20261112`，不能凭旧坐标定位。

| 页面 | 页面 ID | 迁移时画板顺序 |
| --- | --- | --- |
| Settings | `30863453-d807-80da-8008-ef13478ac249` | Settings Gameplay、Audio、Display、Calibration Live、Result、Settings Effects、Note Colors v2 Draft、Readability |
| Home | `30863453-d807-80da-8008-ef15552ae400` | Home、Home Power-On 01、02、03、Home v2 Compact |
| Song Select | `30863453-d807-80da-8008-ef15552f0307` | Song Select、Song Select v2、v2 Expanded |
| Gameplay | `30863453-d807-80da-8008-ef1555336825` | Signal Lock、Track Handoff、Handoff Lock、Handoff Discharge、Gameplay、Pause |
| Results | `30863453-d807-80da-8008-ef155537079a` | Result、Result v2 01–06 |
| Grade Studies | `30863453-d807-80da-8008-ef15553a9dad` | Grade Directions v4、Lighting v4、Lighting v5、Surface Current v5、Set v5 Current |

完整板位、旧稿接线和迁移恢复点见[画板记录](<archive/art/2026-11-game-penpot-boards.md>)，含[选曲 v3](<archive/art/2026-11-game-penpot-boards.md#13-选曲页v3低边框探索仅penpot>)和[设置、调色、校准 v3](<archive/art/2026-11-game-penpot-boards.md#15-设置--调色--校准-v3仅penpot>)。这些记录没有重新在线核对。

<a id="12-在线功能首版设计稿"></a>

### 在线功能

`Game UI — Online` 页 ID 为 `3765ced0-d076-80df-8008-ef32ce17ee18`。登录跳转、账号浮层与公告是[原型示意](<archive/art/2026-11-game-penpot-boards.md#12-在线功能首版设计稿>)。账号、登录与商店流程按[网络现状](<network-services-phase1.md>)核对。

| 画板 | ID |
| --- | --- |
| Login | `3765ced0-d076-80df-8008-ef32fb966012` |
| Chart Store | `3765ced0-d076-80df-8008-ef32fbce12f0` |
| Account dropdown | `b05bcbc7-af24-804f-8008-ef468b909f32` |
| Account menu expanded | `00bc4a80-87db-80e4-8008-ef4a758dd3e4` |

<a id="17-结算上传功能补充2026-11-14"></a>

[旧结算上传说明](<archive/art/2026-11-game-penpot-boards.md#17-结算上传功能补充2026-11-14>)记录了当时加控件的位置。Results 的旧画板不含完整重登和上传流程，操作区按[正式结算页](<result-v2-design.md>)核对。

## MCP 写入与复核

### 对象、页面与布局

- 按 `shape.id` 比较代理对象。按页初始化 `storage.B = {}`，检查定义表中的 key 与目标板一致，再创建子图形。标签重载后从画布恢复引用。
- 读取 `page.root.children` 的实际包围盒，按整组宽高检查重叠。检查同名叠板、画布原点的默认矩形和其他非板对象。只清理本次产生且能确认归属的临时对象。
- `width`、`height` 只读，用 `resize()` 改尺寸。纯填充 Path 显式设置 `strokes=[]`，虚线创建后重设 `strokeStyle: 'dashed'`。网格分阶段创建容器、轨道和单元格，等排版生效再放下一批。
- 重新读取目标板和关联对象，检查文字溢出、交互目的地、浮层位置、关闭行为、Flow 起点与网格。导出 PNG 和画布不一致时先查叠板、父级和孤立形状。

### 文字与锚点

`createText('')` 返回空对象，空串跳过。新建文本同步尺寸可能仅 1×1，先放置并登记锚点，下一次 `execute_code` 读回真实宽高再对齐。检查 CJK 回退、长文本和模板变量实际内容。

| 绘制方式 | 定位 |
| --- | --- |
| 顶部对齐的 Label | 按水平对齐选左上、顶边中点或右上 |
| 垂直居中的 Label | 以文本框的垂直中心对齐 |
| [Ink.Type](<../client/scripts/ui/common/Ink.cs>) | 以 y 为垂直中心，按 align 确定水平锚点，基线取字体升部和降部之差的一半 |
| 其他自绘文字 | 先核对源码的字体、基线、可用宽度、缩放和裁切，再映射到设计稿 |

Godot 的 `FontVariation.SpacingGlyph` 只接受整数像素，原稿字距 1.5 按约定取 2。版本串查 [export_presets.cfg](<../client/export_presets.cfg>)，舞台坐标查[像素标定](<pixel-calibration.md#三轨判定几何>)和 [HUD](<gameplay-hud-v8.md>)。

### 媒体、SVG 与导出

- 大图可能触发 HTTP 413。可按 24,000 字符分块传递 base64，组装为 `Uint8Array` 后用 `penpot.uploadMediaData` 上传，确认媒体齐全再改板。每次调用都核对文件和页面，不记录媒体正文或密钥。
- 渐变可由 `createShapeFromSvg` 内嵌线性或径向渐变。保持非负局部坐标，核对 viewBox。`generateMarkup` 曾重复输出子元素并保留绝对坐标，导入前先检查根组、平移、裁切与尺寸。
- `export_shape` 指定板 ID 和 PNG。临时隐藏图层时把原透明度记为 `typeof s.opacity === 'number' ? s.opacity : 1`，在 `finally` 恢复并读回。失败后检查是否残留隐藏对象。
- 设计用手势、编辑器状态与草稿不写入正式谱面或 Gameplay Digest。导出验证见[格式规格](<chart-format-v2.md>)。

### 选曲滚动合同

[正式选曲](<../client/scripts/ui/song_select/SongSelect.cs>)使用 [Rail](<../client/scripts/ui/common/Slide.cs>)。曲库纵向滚动，难度横向滑动并按格吸附。新拖动中断定位，取消停止惯性，浏览与轻点选择互斥。旧展开卡的滚动公式仅见[历史设计](<archive/art/2026-11-game-penpot-boards.md#选曲滚动合同>)。
