# 退役的仓库工具

这些入口已从当前工作树移除；历史报告中的命令仍描述当时的版本。需要追溯时，可在 Git 中查看 `e7ea31c` 或相应报告的原始版本。不要把旧脚本搬回活跃目录，也不要用旧验证结果替代当前验收。此整理不改忽略的本地工作区、不删除历史 Git 版本。

| 旧入口（历史名字） | 为什么移除 | 现在用什么 |
| --- | --- | --- |
| `pack_chart.py` | 只写 legacy，逐文件覆盖已有目录；当前编辑器和发布不走它。 | 新建/编辑走 [DynaMaker UV](<../../docs/dyna-maker-uv.md>)；将已有 legacy 目录包一次性转换到新目录走 [ChartTool](<authoring-and-tests.md#谱包命令>)。后者不是给散落媒体直接覆盖组旧包的命令。 |
| `pardl.py` | 通用并发下载实验，与产品、资源构建、发布和部署均无调用关系；不维护第二套下载器。 | 一般文件用系统下载工具和发布方校验值；商店安装仍由游戏自己的安装流程负责。 |
| `comfy_gen.py`、`asset_jobs/smoke_test.json`、`analyze_asset_style.py` | 独立图像生成/旧风格分析实验，依赖外部工作流、机器路径和历史素材，没有现行资产流水线调用。 | 从独立美术工具制作并人工确认授权；客户端资产及其可复现生成入口见[资产工具档案](<assets-and-diagnostics.md>)。 |
| `fit_opening_x.py`、`fit_side_y.py`、`track_green.py`、`track_notes.py` | 一次性视频测量，依赖固定录屏、裁剪和历史数据，不能用于新的测量输入。 | 保留[标定规格](<../../docs/pixel-calibration.md>)与[视频测量证据](<../../docs/video-geometry-analysis.md>)；后续用新夹具重测，不改旧结论来源。 |
| `tools/frida/` 下 6 个历史动态研究脚本与 `memscan/memscan.c` | 不属于当前 clean-room 产品、测试或发布入口；退役，不运行也不接入验收。 | 保留[现行玩法合同](<../../docs/gameplay-spec.md>)和[已整理的证据与未知项](<../../docs/original-judgement-analysis.md>)。 |
| `grade-assets/prepare_preview.py`、`grade-assets/render_light_studies.py` | v4 专用预览、未采用的 v6 灯光试验；没有现行导入或生成来源引用。 | [现行 Blender 管线](<../../docs/blender-pipeline.md>)仍保留其可复现基底、评级/结果字标工具及共享模块。 |
| `verify_chart_equivalence.py` | 旧 Windows 图像 A/B 封装，使用桌面捕获和旧帧对齐路径。没有现行调用，不能可靠地当测试门禁。 | 开发默认用 [CoreTests](<authoring-and-tests.md#默认非图形回归与可选专项>) 做确定性判定/转换等价检查；它并不提供像素等价。需要画面证据另按[原生和窗口验证](<../../docs/verification.md#运行截图和录屏>)。 |
| `gameplay-capture/` 的 `record.py`、`verify_audio.py`、`test_record.py`、`capture_driver.gd`、`recording_fixture.py`、`video_encoding.py` | 仅供早期合成短片录 AVI 再编码；正式视频组件已经替代。仅移除这个原型及其专属用例。 | [现行原生录制](<../gameplay-capture/native/README.md>)、[制谱器入口](<../../docs/dyna-maker-uv.md#导出谱面视频windows-内测候选>)；选曲 QA 与 Storyboard 样片有自己的引擎验证，不随之移除。 |
| `profile_windows.py --case atlas` | 运行时已无旧 eager-atlas 遥测，只对[旧基准报告](<../../docs/archive/reports/2026-11-storyboard-high-refresh.md#复跑要点>)当时的代码有意义。 | 当前性能工具的其余配置保留；演出纹理看[流式驻留](<../../docs/storyboard-runtime.md#流式驻留>)及[现行基准工具](<authoring-and-tests.md>)。 |

两个已失去用途的辅助回归随对应脚本移除（legacy 打包、通用分段下载）；现行写包、安装、安全、编码和架构回归保留。以上路径只用于查历史，不是运行指令。
