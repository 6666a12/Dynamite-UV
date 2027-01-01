# 正式客户端菜单回归 · Windows

使用 Godot 4.7.1 Mono、.NET 9 SDK 和 Python 3。按[运行约定](<../../docs/verification.md#运行截图和录屏>)确认没有残留 Godot 进程，先在正式工程导入资源，再从仓库根目录运行。每次只运行一组。

```powershell
dotnet build client/DynamiteUniverse.csproj --configuration Debug
python -B tools/client-menu-qa/run.py --godot '<Godot Mono console 的绝对路径>' --suite all --fps 60
```

`--suite` 默认 `palette`。`all` 顺序执行下表前五项。后三项单独运行。`--prepare-only` 只检查、复制资源并生成夹具，仍需传 `--godot`，不会调用引擎或构建。`--fps` 默认 30，`--timeout` 默认每项 150 秒。

| 套件 | 通过正式页面检查的操作 |
| --- | --- |
| `home` | 取消触点、进入设置并返回、展开及收起模式、未开放项、普通选曲和商店的服务器引导。默认无窗口。 |
| `library` | 暂停与继续试听、触摸搜索、从抽屉进入设置后返回、恢复搜索词，再进入选中歌曲。 |
| `store` | 系统返回取消商店续转，手动登录留在账号页。退出后再次从商店登录，展开与收起同一行，筛选空列表、下载、安装、试听并进入游玩。 |
| `palette` | 从音符与特效进入配色，触摸 HEX 输入框，应用后读取临时 `settings.json` 比对颜色。 |
| `calibration` | 调整采样目标并验证保存，开始、采样、重开及返回，检查未确认的采样不会改写偏移。 |
| `settings-rail` | 从界面与动效进入主题选择，应用后比对 `menu.json`，返回首页。 |
| `song-layout` | 展开选曲抽屉时检查搜索栏位置，点击被遮挡的难度键，收回后检查试听及开局的实际曲目和难度。 |
| `song-load` | 按 `--song-load-motion reduced`（默认）和 `--song-load-motion full` 分别复跑。同路径同长度替换 WAV，切难度应重读，随后再替换，START 须使用刚试听的 PCM。仅无窗口，拒绝 `--record`。 |

准备器核对资源归属和哈希，复制调试程序集和所需的导入缓存。每次运行都用新的工程副本、AppData 和 `user://`，不读取 `client/testdata/`。`qa_driver.gd` 仅注入临时副本，向视口发送触摸和文本输入事件。商店用一次性测试身份和绑定到本机回环地址的服务。其它曲目由测试夹具生成。

图形模式使用屏外 1280×720 窗口。`--record` 开启固定帧率和 AVI 录制，也让 `home` 切换至图形模式。`.tmp/production-migration-qa/runs/` 下的每次运行目录含 `manifest.json`、日志、`result.json` 及图形模式的 `frames/` 截图。录制时检查 AVI 头和体积（大于 64 KiB），PATH 有 FFmpeg 时另转 MP4。不要分发临时用户目录或带凭据输入的录像。无窗口模式不检查 GPU 像素，Dummy 音频和合成触摸不验证听感、手指遮挡或手机输入延迟。

`python -O -B -m unittest discover -s tools/client-menu-qa -p test_run.py` 检查准备及失败判定，已纳入[统一验证](<../verify.py>)。上述 Godot 套件需另外执行。
