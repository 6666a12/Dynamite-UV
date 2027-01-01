# Dynamite Universe

面向横屏触屏的三轨社区音游，采用 clean-room 方式实现。离线游玩无需账号。另有独立的 Windows 制谱器 DynaMaker UV、Storyboard 创作工具和可自建的账号与曲库服务。

[项目主页](<https://6666a12.github.io/Dynamite-UV/>) · [游戏入门](<https://6666a12.github.io/Dynamite-UV/play.html>) · [制谱手册](<https://6666a12.github.io/Dynamite-UV/guide.html>) · [English](<https://6666a12.github.io/Dynamite-UV/en/>) · [本地预览](<docs/website.md>)

## 从哪里开始

| 目标 | 当前范围 | 入口 |
| --- | --- | --- |
| 运行游戏 | 四主题菜单、曲库搜索、等级和未游玩筛选、试听与 ZIP 导入。Standard 与 Hardcore 分别记录最佳成绩，Auto 不记成绩。 | [运行](<docs/verification.md#运行截图和录屏>) · [界面](<docs/game-ui.md>) · [玩法](<docs/gameplay-spec.md>) |
| 制作谱面 | Windows 工作台可编辑本地 v2 / v3 目录包、切换五种视图和校验可玩性。v3 目前限本地开发工作流。 | [构建与启动](<editor/README.md#构建与启动>) · [操作和文件规则](<docs/dyna-maker-uv.md>) |
| 制作演出 | 独立 Windows IDE 开发版支持 UVSB 草稿、C# 生成器与原生舞台预览。游戏演出限 Editor / Internal。 | [IDE](<storyboard-ide/README.md>) · [运行条件](<docs/storyboard-runtime.md>) |
| 自建服务 | 账号、谱包发布与首次安装、符合条件的本局成绩上传。生产部署仍需单独验证。 | [服务端](<server/README.md>) · [API](<server/API.md>) |

## 参与开发

先读[当前交接](<docs/handoff.md>)，再按任务查[文档索引](<docs/README.md>)、[模块地图](<docs/module-map.md>)和[工具索引](<tools/README.md>)。测试包、自动检查和用户验收的范围见[验证记录](<docs/verification.md>)。

游戏和原生舞台使用 Godot 4.7.1 Mono 与 .NET 9，Avalonia Shell 和 ASP.NET Core 服务使用 .NET 10。安装 Git、Python 3 和对应 SDK 后，在仓库根目录执行非图形验证。

```powershell
python -B tools/verify.py
```

依赖已还原时可加 `--no-restore`。[统一脚本](<tools/verify.py>)不打开游戏窗口、不连接真实 PostgreSQL、不出包。独立 IDE 有[单独的回归入口](<storyboard-ide/README.md#回归>)。

## 内容与分发

仓库没有项目级 LICENSE，原创代码和资产保留所有权利。第三方许可见[归属通知](<THIRD_PARTY_NOTICES.md>)。Public 不得含原版谱面、音乐或美术，`client/testdata/` 仅限受控开发和 Internal。公开分发前须按[发布流程](<docs/releasing.md>)从干净工作树导出并验包。网站部署仅发布 `site/`。
