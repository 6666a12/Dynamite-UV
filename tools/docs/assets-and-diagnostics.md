# 资产生成与离线统计工具

命令从仓库根目录运行。资产工具需要明确的原创/已授权输入；许多设计源只保存在忽略的本地 `design/`，干净克隆不能单独复现。普通验证用现有素材，不主动运行生成器。默认先在 `.tmp/` 试跑；确需写客户端资源、导出白名单或来源清单时，先核对工作树和写入范围。不要把运行成功当作美术确认或公开分发批准。

## 谱面统计

[`chart_stats.py`](<../chart_stats.py>) 是 **legacy 结构研究工具**，不是 strict v2 验证器或发布门禁。Python 3.10+ 标准库；明确传入含 `*.asset.json` 的本地目录和一个**不存在**的输出文件。输出父目录须已建立，文件只能在仓库外或 Git 忽略的 `.tmp/chart-stats/` 之下。它打印本次样本的音符、速度、时间线、旧格式引用等统计，**详细报告含逐条数据，不得提交或分发**。原有[脱敏摘要](<../chart_stats_report.md>)不是脚本的默认产物，不会被覆盖。只校验或比对 v2 时，切换到[谱包命令](<authoring-and-tests.md#谱包命令>)。

```powershell
# 先准备 .tmp/chart-stats/ 和自造或明确授权的 legacy 样本目录
python -B tools/chart_stats.py --charts <输入目录> --out .tmp/chart-stats/local-report.md
python -B -m unittest discover -s tools/chart-stats-tests -p test_chart_stats.py
```

第二条是合成回归，不读取实际语料。

## 原创打击音效

[`synth_hitsounds.py`](<../synth_hitsounds.py>) 依赖 Python 与 NumPy，生成 7 个 44.1 kHz、16 位单声道 WAV，不采样任何已有录音。**总是传显式 `--out`** 做对照：省略时会写入客户端已有 hitsound 目录，同名 WAV 会覆盖。普通整理不改生成脚本指纹，也不重新生成 [已登记的公开音效](<../../release/asset-provenance.json#L148-L202>)。

```powershell
python -B tools/synth_hitsounds.py --out .tmp/hitsound-preview
```

## 评级与结果字标

正式重建步骤、输入来源和验收以 [Blender 管线](<../../docs/blender-pipeline.md#3-重建当前交付>)、[结果页资产说明](<../../docs/result-v2-design.md>)和[来源清单](<../../release/asset-provenance.json>)为准。渲染器在 Blender 5.2 后台通过 `--background --python <script> -- <args>` 运行；普通合成用 Python，需 Pillow/NumPy，某些预览还要 Windows 字体与 FFmpeg。不要在工作文件上无备份地重跑。

| 入口 | 输入与输出 |
| --- | --- |
| [render_surface_current.py](<../grade-assets/render_surface_current.py>) | Blender，读取已获选的 v5 S 场景/相机和关键帧，写 `design/grades/v5_current/motion_S` 的遮罩、源工程和元数据；无输出目录开关，不重新生成 v5 的原主体。 |
| [compose_surface_current.py](<../grade-assets/compose_surface_current.py>) | 固定本地 v5 基底与 `motion_S` 输入，普通 Python 合成 S 电流、入场/待机序列与预览；没有 `--source`/`--output`。 |
| [render_grade_set.py](<../grade-assets/render_grade_set.py>) | Blender；`--grade all` 只覆盖原五档，`missing` 为 X/Y，`D` 单独跑，也接受各级别键。`--frames all` 或逗号分隔的 1–30；可 `--output <set-dir>`。只渲染片段时不能拿它当完整交付。 |
| [package_grade_set.py](<../grade-assets/package_grade_set.py>) | 普通 Python；同样选择 `--grade`，可 `--source` 指向含 `set/` 的工作目录、`--output` 指向交付目录，`--assemble-only` 跳过逐档合成，复用已有静图/序列；整组仍生成预览与 ZIP。会写交付静图、序列和清单；为不同分档使用独立输出，避免夹带旧帧。 |
| [review_missing_grades.py](<../grade-assets/review_missing_grades.py>) | 在缺档交付完成后 `--grade missing` 或 `--grade D`；在对应设计工作区生成预览和核对报告。依赖已批准交付、本机字体和 FFmpeg，不是自动验收。 |
| [build_runtime_results.py](<../grade-assets/build_runtime_results.py>) | 使用本地三个现行交付和结算 Penpot vectors，写客户端静图、RGBA 图集与清单，也更新 Public 资源白名单和来源记录；不登记 `outcomes/`。 |
| [build_runtime_outcomes.py](<../grade-assets/build_runtime_outcomes.py>) | 使用 `design/result-outcomes/surge/` 的原创字标，写 `client/assets/results/outcomes/`、Godot 导入声明、Public 白名单与对应来源记录；不重生成评级。 |

下列文件虽带独立入口，**保留的主要原因是现行流程仍导入它们**。不要按“文件名看着旧”删除；重做基底是另一个美术任务。直接运行会写历史设计目录，不是日常命令：

| 源码 | 活跃依赖 / 历史入口 |
| --- | --- |
| [render_concepts.py](<../grade-assets/render_concepts.py>) | 当下渲染器复用的几何、光照和材质基类。独立执行是 v4 Blender 方向稿，支持 `--only`、`--samples`、`--output`。 |
| [render_blade_motion.py](<../grade-assets/render_blade_motion.py>) | 现行渲染器导入插值；单独运行渲染旧刀刃基底，`--bright` 选择获选 v5 S 主体/遮罩。 |
| [compose_blade_fx.py](<../grade-assets/compose_blade_fx.py>) 与 [compose_blade_fx_bright.py](<../grade-assets/compose_blade_fx_bright.py>) | 现行评级/电流合成复用蒙版、叠层和光效；单独运行分别写 v4、v5 的固定刀刃序列目录。 |

## 外部工具与历史材料

[Apktool 目录说明](<../apktool/README.md>)只约定历史研究依赖及许可证；仓库不自带 JAR，本项目的构建、测试、最终 APK 校验无需它，也没有从此目录运行的脚本。已移除的私有资料处理、历史采集和旧原型见[退役记录](<retired-tools.md>)。
