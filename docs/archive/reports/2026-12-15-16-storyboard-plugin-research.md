# Storyboard IDE 专业区插件调研

> 归档调研与审查。结论限于文中版本。现行功能见 [IDE 使用说明](<../../../storyboard-ide/README.md>)和[演出运行说明](<../../storyboard-runtime.md>)，后续取舍见[路线总览](<../../storyboard-ide-roadmap.md>)。

2026-12-16 · Windows 开发版。先看本轮取舍，再查 12 月 15 日的调研和来源。借鉴的是编辑器交互，在 Electron 和 CodeMirror 中实现。没有安装或执行外部编辑器插件。

## 本轮交付和后续清单

| 状态 | 功能和边界 |
| --- | --- |
| 已接入 | [生成器创建行查实例](<../../../storyboard-ide/src/ui/ReviewPanel.tsx>)、[手写 UVSB 补全](<../../../storyboard-ide/src/ui/uvsbCompletion.ts>)、[六个选段模板](<../../../storyboard-ide/src/ui/EffectGallery.tsx>)、[按舞台版本查看行差异](<../../../storyboard-ide/src/ui/sourceReview.ts>)。没选段时示范 0 至 2000 毫秒。差异以同一份稿件为限。 |
| 提前接入 | 借鉴 org-media-note 的时间链接和区间循环。[创作笔记](<../../../storyboard-ide/README.md#署名笔记与工程交接>)记录原作者、最后编辑者和修改时间，随工程交接。同条笔记发生分歧时停止保存。 |
| 工程稳定后再评估 | 统一查找、颜色与素材悬停、行内诊断和问题预览、选区对比、源码和对象书签、前进后退、连续试听和参数微调、C# 模板、键盘拾取、Vim／Emacs 键位。 |
| 等对应数据和运行环境就绪 | 属性曲线与逐帧溯源、语义选取与批量改名、片段依赖、历史分支、段落回归、Shader 实验台、断点和局部执行。启动条件见下表。 |
| 稳定后评估可定制性 | 允许作者关闭不需要的内置功能，重新启用时保留工程数据。先评估用户自定义模板、命令与快捷键，再评估面板、补全来源和独立扩展接口。需明确扩展权限、版本兼容、故障隔离和禁用后的行为。 |

### 原生舞台后续

2026-12-16 接入 Shader、3D、视频与原生舞台工具后的复查。已通过演示并可用于 Agent 首轮开发。下列事项记录为以后补强的候选，当前不阻塞 Agent 工作。

| 优先级 | 后续事项 | 开始条件 |
| --- | --- | --- |
| 高 | 设置内明确选择 FFmpeg、验证版本与解码器、测试视频，并保留本机配置。现有实现从 `DUV_STORYBOARD_FFMPEG` 读取绝对路径。 | 视频工程常用验收或非开发机部署前 |
| 高 | 确认延迟解码期间的视频停留策略、长 GOP 跳转响应，并测量较长视频及并行工程的缓存空间。 | 增加更多视频格式样例前 |
| 中 | 为 GLB 模型部件提供可选的分部件拾取和精确来源；目前以 3D 舞台视口作为命中对象。 | Storyboard 语法、实例和模型来源有稳定公共对象身份后 |
| 中 | 补充滤镜组、裁切、蒙皮动画、多模型、复杂叠层的拾取和独显回归。 | 样例覆盖这些组合后 |
| 中 | 在目标平台与显卡上测量 Shader／GLB 首次加载、视频解码和图形内存；录屏与 Windows 工作机不能代表移动 GPU。 | Android／iOS 预览路线确定前 |
| 低 | 为舞台设置、缩放、辅助线和监听状态增加可选布局记忆；增加截图历史或批量对比。 | 用户在实际验收中需要跨会话复用时 |
| 低 | 按用户的真实谱包验证密集谱面性能与视频音画同步。当前演示使用原创、32 秒音轨和短 H.264 样例。 | 更大的外部样例可用于回归时 |

这些候选不修改原生游戏舞台布局、默认性能读数策略或当前缩放范围。进入条件以表中条件为准，按实际使用反馈安排。

## 原始调研

### 建议先做什么

拿内置 [Tidal Orbit 生成器](<../../../storyboard-ide/src/template.ts>) 举例。第 18 行在循环里创建矩形，运行一次有 64 条光带。现在能点舞台上的光带回到这一行，也能在方法下看到对象。作者接下来最想知道的往往是「这一行还创建了哪些光带？哪几条落在我循环听的两小节？我刚改的颜色和舞台上看到的是同一版吗？」

**第一轮建议交付三个能连着使用的操作。** 从创建行查看实例，从时间轴选段插入可编辑的效果，从当前草稿查看与上次成功预览的差异。三者分别覆盖阅读、创作和核对。默认只在光标行、悬停位置或主动打开的面板里提供信息，沿用冷灰、细线和少量冰蓝。

| 先后 | 用户操作 | 现有能力 | 最小可验收结果 |
| --- | --- | --- | --- |
| 1 | 在创建行点「64 个对象」，输入 `pulse-10` | [对象索引](<../../../storyboard-ide/bridge/SceneIndex.cs>)、[来源核对](<../../../storyboard-ide/src/ui/useInspection.ts>)、[代码树](<../../../storyboard-ide/src/ui/Inspection.tsx>) | 不离开代码即可浏览实例。明确选择后定位到对应对象或起点。切换 A/B 时只使用对应快照，源码改动后撤掉失效关联。 |
| 2 | 框选两小节，从图例插入一次淡入淡出 | [选段解析](<../../../storyboard-ide/src/ui/ranges.ts>)、[现有区间文本](<../../../storyboard-ide/src/ui/Timeline.tsx>)、[CodeMirror 编辑器](<../../../storyboard-ide/src/ui/Editor.tsx>) | 插入前看到时钟和起止值，Tab 依次改 ID、颜色、强度。一次撤销收回整个插入，F5 再更新舞台。 |
| 3 | 改色后检查「与舞台版本比较」 | [成功预览的源码快照](<../../../storyboard-ide/src/ui/useAuthor.ts>)、[A/B 状态](<../../../storyboard-ide/src/ui/app.tsx>) | 只改颜色的一行有标记。F5 失败时基准保持，成功后 B 的基准更新，固定的 A 保持原样。 |

### 最初的近期候选

优先复用已有数据。以下每一行都是一项交互提案，同行插件提供互补的做法。第一轮只取上表三项，余项可分批加。

| 功能 | 上游做法 | 适配 Storyboard IDE | 首版边界 |
| --- | --- | --- | --- |
| **创建行查实例** | VS Code [Import Cost](https://github.com/wix/import-cost) 在代码旁显示计算结果，[CodeLens](https://code.visualstudio.com/api/language-extensions/programmatic-language-features#codelens---show-actionable-context-information-within-source-code) 提供可点击的上下文信息。Neovim [Glance](https://github.com/DNLHC/glance.nvim) 就地预览多个来源位置。 | 创建行显示「64 个对象 · 查看」。展开列出 ID、起止和所在父组，可过滤选段、当前已绘制或全部对象。点一条临时描边，另设「跳到起点」。在 `Fade` 等没有单独来源的位置保持安静。 | 统计有映射的创建对象。重复片段按放置计，粒子按发射器计。选段按时间范围相交筛选，标明重复片段内可能有空档。只把本帧有绘制记录的对象标成已绘制。 |
| **UVSB 补全与参数说明** | Neovim [nvim-cmp](https://github.com/hrsh7th/nvim-cmp) 聚合多种补全来源，Emacs [Corfu](https://github.com/minad/corfu) 可在候选旁显示文档，VS Code [Path Intellisense](https://marketplace.visualstudio.com/items?itemName=christian-kohler.path-intellisense) 提供文件名补全。 | 当前 C# 已有 Roslyn，手写 UVSB 仍以着色和诊断为主。在 `track` 后列属性和单位，`asset=` 后列已声明的素材 ID，`file=` 后列可用路径。选中 `opacity` 可看到范围 0…1 和一行用法。与效果图例共用 Ctrl+Space。 | 先支持可确定的上下文，区分 ID、路径和颜色。区分素材声明和运行时加载状态，草稿未通过编译时也能补全基础关键字。完整语义分析单独安排。 |
| **看图插入效果** | VS Code [Manim Sideview](https://marketplace.visualstudio.com/items?itemName=Rickaym.manim-sideview) 的 Mobject Gallery 支持点图插入代码。Neovim [LuaSnip](https://github.com/L3MON4D3/LuaSnip) 支持选择和动态字段，Emacs [YASnippet](https://github.com/joaotavora/yasnippet) 用短词展开模板。 | 在补全和命令面板提供「光带脉冲、图片淡入、组裁切」三个附小图的 UVSB 模板，显示插入结果。复用已有选段，将吸附的原始拍位文本或自由选段的媒体毫秒写入显式时钟。素材从已加载清单选。 | 先做可编辑的 UVSB 顶层块。没有选段就保留待填字段，已有区间不带试听留拍。模板用项目自带的数据，不引入模板脚本执行。C# 后续只在明确的生成器上下文提供 SDK 写法。 |
| **草稿与预览差异** | Neovim [Gitsigns](https://github.com/lewis6991/gitsigns.nvim) 支持换基准和预览差异块。Emacs [diff-hl](https://github.com/dgutov/diff-hl) 在边栏标记变动。VS Code [Partial Diff](https://marketplace.visualstudio.com/items?itemName=ryu1kn.partial-diff) 可比较两段选区。 | 默认基准用当前舞台版本对应的源码，在行号旁标记变化，点开局部对照。另提供选区比较，便于对照两段副歌的参数。基准标题写明 A、B 或谱包及文件。 | 先做只读文本差异。仅自动比较同一份脚本或同一工程入口。跨文件须由作者指定。未生成的稿件显示「尚无预览基准」。源码相同也不能证明素材、种子或画面相同。 |
| **跨文件、对象、笔记的快速查找** | Neovim [Telescope](https://github.com/nvim-telescope/telescope.nvim) 把候选、排序、预览分开。Emacs [Consult](https://github.com/minad/consult) 支持分组、缩小范围和临时预览，[Embark](https://github.com/oantolin/embark) 按目标类型提供操作。 | 扩展现有 Ctrl+P，默认仍找文件，增加「对象、素材、笔记、全文」筛选。支持 `pulse 10`，搜索全部本机稿时显示文件、行和片段。对象可去起点、来源或独显，笔记可恢复选段。 | 移动候选先在侧边预览文字、缩略图或当前帧轮廓。Enter 执行，Esc 还原焦点。浏览候选不改播放头、不打开一排标签。全文搜索只查已打开项目的数据，明确排除哪些文件。 |
| **颜色和图片就地预览** | Vim [Colorizer](https://github.com/chrisbra/Colorizer) 和 VS Code [Color Highlight](https://marketplace.visualstudio.com/items?itemName=naumovs.color-highlight) 标示颜色。VS Code [Image Preview](https://github.com/kisstkondoros/gutter-preview) 在边栏和悬停处显示图片。 | UVSB 的 `#RRGGBB` 和示例中的 `new Rgb(110, 208, 255)` 旁边给一枚小色块。悬停素材引用显示透明底缩略图、尺寸、素材 ID 和声明位置。 | 先认字面量和能唯一解析的素材。表达式不求值，不根据相近文件名猜图。只使用当前预览已经解码且版本匹配的本机图片，避免从文本里的路径再读取文件或网址。 |
| **安静的行内诊断** | VS Code [Error Lens](https://github.com/usernamehw/vscode-error-lens) 可按严重性、光标行和延迟控制提示。Neovim [Trouble](https://github.com/folke/trouble.nvim) 与 [nvim-bqf](https://github.com/kevinhwang91/nvim-bqf) 支持过滤和预览问题位置。 | 保留现有波浪线与 F8，只在活动行停顿后显示最重要的一条短提示。问题列表按文件和阶段分组，方向键预览附近几行，回车定位。显示本次检查范围和上次成功预览。 | 复用当前 C# 入口、最近激活的 UVSB 和谱包诊断。过期的异步检查不回填，未检查的其他草稿不显示为通过。 |
| **可回访的创作位置** | Emacs [org-media-note](https://github.com/yuchen-lea/org-media-note) 把时间点和 A–B 循环做成链接。VS Code [Bookmarks](https://github.com/alefragnani/vscode-bookmarks) 支持命名书签，Neovim [Harpoon](https://github.com/ThePrimeagen/harpoon) 快速往返少量常用位置。 | 在已有区间笔记上加「关联当前源码／选中对象」。例如「第二遍副歌，右灯太亮」可以回到原区间并查看当时关联的对象。提供前进、后退，回到上一个编辑位置。 | 先做同一会话里的可靠跳转。持久笔记保留录音位置，过期源码和对象只显示原引用。播放区间的 A–B 与预览版本 A/B 在文案上分开。 |
| **连续试听和微调** | Emacs [Hydra](https://github.com/abo-abo/hydra) 把一组操作变成可重复按键，Neovim [which-key](https://github.com/folke/which-key.nvim) 显示可用按键，[dial.nvim](https://github.com/monaqa/dial.nvim) 为数字和枚举定义不同增减规则。 | 用户主动开启临时工具条，显示上一拍、下一拍、逐帧、循环、切 A/B。另提供对明确选中的数值做微调，例如不透明度按 0.05、旋转按 1°，插入前展示目标值。 | 先做播放操作。数字首版仅处理明确的单个值和单位，越界显示原因，禁止静默改值。Esc 退出，输入法和文本输入优先。修改源码仍按 F5 预览。 |

### 后续方向与启动条件

这些方向有价值。右栏列出重新评估的具体条件，便于后续按工程进展安排。

| 方向 | 值得借鉴的插件和交互 | 启动条件及容易误判的地方 |
| --- | --- | --- |
| **属性曲线与此帧溯源** | [Quokka Value Explorer](https://quokkajs.com/docs/features/value-explorer/) 展开运行值，[Time Machine](https://quokkajs.com/docs/features/time-machine/) 浏览执行步骤。可将同样的探查方式用在一条光带上，显示当前透明度、前后键、插值和父组裁切。 | [场景索引](<../../../storyboard-ide/bridge/SceneIndex.cs>) 目前给出轨道名和键数。先让采样服务按需返回键位、局部时钟、重复序号与来源区间。C# 生成顺序与音乐时间各有含义，界面须分开标示。**这是我最推荐的下一阶段功能。** |
| **按语法选取、改名与批量编辑** | Neovim [Tree-sitter Textobjects](https://github.com/nvim-treesitter/nvim-treesitter-textobjects) 按语法选取和移动。Emacs [iedit](https://github.com/victorhge/iedit) 与 Vim [visual-multi](https://github.com/mg979/vim-visual-multi) 同时改多处。可选一条轨、一组键，或只改某组内的引用。 | 等 UVSB 有容错语法树、源区间和引用解析。C# 改名交给 Roslyn 语义分析。普通多选可先做，跨对象改名必须先列出影响范围并能一次撤销。 |
| **片段和段落的依赖关系** | Emacs [Org-roam](https://github.com/org-roam/org-roam) 展示反向链接，Neovim [dropbar](https://github.com/Bekaboo/dropbar.nvim) 用可展开的面包屑切换层级。希望点「扫光」时能看到两段副歌各用了几次。 | 待片段定义、放置、重复和跨版本身份能分开查询。当前可显示本版父组路径，跨版本只凭对象名和行号无法保证关联。 |
| **作品历史与分支试验** | Vim [Undotree](https://github.com/mbbill/undotree) 让作者找回撤销后走过的分支。VS Code [Local History](https://github.com/zabel-xyz/local-history) 留存旧稿，Neovim [Diffview](https://github.com/sindrets/diffview.nvim) 按文件浏览差异和历史。 | 先定义可恢复快照、素材缺失提示、空间预算和并发写入策略。区分「可以回看」与「可以继续编辑」，详见[作品历史设计](<../../storyboard-ide-sessions.md>)。 |
| **段落回归与画面检查** | Neovim [neotest](https://github.com/nvim-neotest/neotest) 将测试、结果和输出关联。VS Code [CodeTour](https://github.com/microsoft/codetour) 用步骤带人走读代码。把「副歌第一拍」「收尾前一帧」做成可逐项检查的列表。 | 现在可用代码导览介绍内置样例。自动回归要先固定差分、录音、素材、随机种子、采样时刻和渲染条件。先查缺图、对象数量和预期可见性，合成画面稳定后再比图。 |
| **Shader 和素材实验台** | VS Code [Shader Toy](https://github.com/stevensona/shader-toy) 有动态与固定预览、时间和输入参数。[LottieFiles](https://marketplace.visualstudio.com/items?itemName=LottieFiles.vscode-lottie) 提供逐帧、片段播放和素材检查。 | 先接真实 Godot 材质校验和可靠的预览后端。可复用固定时间、切参数、并列对照的交互。WebGL GLSL 预览无法证明项目的 Godot Shader 能按目标平台运行。参考[Shader 约束](<../../storyboard-ide-shader.md>)。 |
| **生成器断点与局部实验** | [nvim-dap](https://github.com/mfussenegger/nvim-dap) 展示断点与步进。[TidalCycles for VS Code](https://github.com/tidalcycles/vscode-tidalcycles) 支持按行或按块运行，适合作为音乐创作的操作参考。 | 断点调试要能管理生成进程、调试适配器、取消与超时。局部试验要有明确输入输出的独立片段。当前可快捷循环选段，生成仍按项目现有规则确认后完整执行，避免编辑时静默运行 C#。 |

### 可选项与取舍

- **键盘拾取**可以小范围试验。Emacs [Avy](https://github.com/abo-abo/avy)、Vim [EasyMotion](https://github.com/easymotion/vim-easymotion) 和 Neovim [Flash](https://github.com/folke/flash.nvim) 给可跳转目标临时分配短标签。暂停后仅给少量可见候选标号，重叠对象用列表。等用户确实需要键盘选物再考虑，不给正常播放叠常驻标签。
- **Vim／Emacs 键位**有适用于 CodeMirror 6 的 [Vim](https://github.com/replit/codemirror-vim) 和 [Emacs](https://github.com/replit/codemirror-emacs) 候选包。若有需求可单独试装，默认键位保持。先测中文输入、Esc、Ctrl+W、Ctrl+P、Tab 与补全的优先级。键位兼容不等于能执行原编辑器的插件。
- **暂缓通用插件宿主。** 现有 [Electron 工程](<../../../storyboard-ide/package.json>) 用 React、CodeMirror 6 和独立 .NET 服务。[VS Code 扩展宿主](https://code.visualstudio.com/api/advanced-topics/extension-host) 另有 API 和生命周期。当前优先复用交互和编辑器组件，等第三方扩展确有需求再确定权限、接口和兼容策略。

### 调研时的接入方案

| 位置 | 可直接复用 | 还需补的内容 |
| --- | --- | --- |
| [对象索引与来源](<../../../storyboard-ide/src/ui/useInspection.ts>) | 成功预览保存源码、场景身份和可用的行映射，已有版本一致性检查。 | 按快照建「文件和来源行 → 原始节点下标列表」的反向查询，代码树和行内预览共享。搜索时保留原有排序、选中和播放位置。 |
| [编辑器](<../../../storyboard-ide/src/ui/Editor.tsx>) 与 [语言服务](<../../../storyboard-ide/src/ui/language.ts>) | CodeMirror 自带 [snippetCompletion](https://codemirror.net/docs/ref/#autocomplete.snippetCompletion)、[行内装饰](https://codemirror.net/examples/decoration/)、[边栏](https://codemirror.net/examples/gutter/) 和 [悬停提示](https://codemirror.net/examples/tooltip/)。 | 给 UVSB 接独立补全源，候选来自脚本规格和当前素材。模板字段和现有缩进键要能共用 Tab。高频刷新只更新可见部分。 |
| [命令面板](<../../../storyboard-ide/src/ui/Palette.tsx>) | 已有查询、键盘移动和执行。 | 目前按子串匹配。先增加候选类型、稳定标识、匹配排序、预览和可用动作。取消不提交，预览请求返回时核对当前候选和快照。 |
| [草稿与预览](<../../../storyboard-ide/src/ui/useAuthor.ts>) | 当前文件、成功预览和固定版本已有部分源码。 | 可评估新增 [@codemirror/merge](https://codemirror.net/docs/ref/#merge.unifiedMergeView) 做单栏差异。明确传入当前查看的 A 或 B，仅在有对应源文本时开放。优先验证长生成稿的速度。 |

### 核对过的实现细节

- [Consult 的跳转预览](https://github.com/minad/consult/blob/main/consult.el) 在切换候选时清理前一次预览。[Telescope 的 Picker](https://github.com/nvim-telescope/telescope.nvim/blob/master/lua/telescope/pickers.lua) 将选择与预览刷新分开。这两点对避免搜索时反复打断音频很有用。
- [Error Lens 配置](https://github.com/usernamehw/vscode-error-lens/blob/master/package.json) 有光标跟随、延迟与背景模式。[Image Preview 配置](https://github.com/kisstkondoros/gutter-preview/blob/master/package.json) 允许分别控制缩略图尺寸和边栏显示。适合沿用现有的低干扰视觉风格。
- [dial.nvim 自定义规则](https://github.com/monaqa/dial.nvim/blob/master/lua/dial/augend/user.lua) 将找到目标和计算新值分开。[Gitsigns 动作](https://github.com/lewis6991/gitsigns.nvim/blob/main/lua/gitsigns/actions.lua) 区分更换基准、预览和重置。两者都支持把「查看」和「写入」明确分开。
- [Manim Sideview 命令](https://github.com/Rickaym/Manim-Sideview/blob/master/package.json)、[org-media-note 操作](https://github.com/yuchen-lea/org-media-note/blob/master/org-media-note.el) 和 [Partial Diff 命令](https://github.com/ryu1kn/vscode-partial-diff/blob/master/package.json) 分别提供图例、时间链接与两步选区比较的入口。对应上文的演出交互是本项目建议，未验证上游代码在本工程的兼容性或性能。
