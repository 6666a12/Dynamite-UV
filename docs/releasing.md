# Android 构建与发布

[导出预设](<../client/export_presets.cfg>)决定打包范围，[APK 策略](<../release/apk-policy.json>)和[检查器](<../tools/release/check_apk.py>)核对最终产物。Windows 制谱器另见[便携包流程](<../tools/editor-release/README.md>)。

Android 按应用 ID 隔离数据。当前应用不会自动读取旧 `org.duxcommunity.game` 沙箱中的设置、谱面或成绩。开发期不提供额外的旧档迁移。

| 模式 | Godot preset | application id | 输出 | 测试数据 |
| --- | --- | --- | --- | --- |
| Public | `Android Public Release (NO TESTDATA)` | `com.dynamiteuniverse.game` | `builds/public/dynamite-universe-public.apk` | 禁止 |
| Internal | `Android Internal Testdata (DO NOT DISTRIBUTE)` | `com.dynamiteuniverse.game.internaltest` | `builds/internal/dynamite-universe-internal-testdata.apk` | 允许且必须存在 |

表中输出相对 `client/`。Public 候选须通过下述检查并取得发布授权。**Internal 仅供开发设备和受控测试，禁止上传到公开 Release、应用商店、网盘或公开聊天群。**

## 内容与凭据

- Public 从干净 worktree 导出，禁止包含 `client/testdata/`、其导入缓存、原版素材或谱面、C# 源码、PDB、研究工具和签名材料。社区曲绘由谱师提供，公开客户端不内置 AI 生成曲绘。
- Public 与 UV Video Capture 使用指定资源列表。Internal 与 iOS 使用全资源导出，显式排除旧 Mk2、Mk6 模型及 `home_diffuse.gdshader` 等。只有 Internal 预设保留内部测试数据。四个预设都显式包含 `assets/ui/core/` 的四套网格、`themes.json` 和 `optics.glslinc`，供 Godot VFS 读取。规则见[导出契约测试](<../tools/release/tests/test_release_contract.py>)。
- 两种 APK 都不包含独立制谱器。游戏需携带共用的 `DynamiteUniverse.Presentation.dll`。核对[资产来源](<../release/asset-provenance.json>)与[第三方通知](<../THIRD_PARTY_NOTICES.md>)。仓库没有项目级许可，原创代码与资产保留所有权利。
- 工具使用 Godot 4.7.1 Mono、对应 Android 导出模板和 Android SDK。检查器需要 `apkanalyzer`，Public 还需 `apksigner`。路径设置见[工具说明](<../tools/docs/build-release-and-site.md#android-apk-门禁与发布回归>)。
- 签名凭据由本机或 CI 私下配置。Godot 使用被忽略的 `client/.godot/export_credentials.cfg`，也可使用支持的环境变量。密钥、密码与证书私钥文件不得入库。历史泄露的 `tools/apktool/dynamix_debug.keystore` 永不用于产品签名。

## 构建与测试

以下示例使用 PowerShell，从 `community/` 根目录开始。每步确认成功再继续。运行 Godot 前按[进程约定](<verification.md#运行截图和录屏>)处理残留进程，保留用户正在工作的窗口。将 `$godot` 改成本机控制台程序路径。

```powershell
$godot = (Resolve-Path '..\godot\Godot_v4.7.1-stable_mono_win64\Godot_v4.7.1-stable_mono_win64_console.exe').Path
dotnet build client/DynamiteUniverse.csproj --configuration Release
dotnet run --project tools/core-tests/CoreTests.csproj --configuration Release
python -B -m unittest discover -s tools/release/tests -p "test_*.py"
```

默认测试使用合成夹具。内部开发可给核心测试追加 `-- --dev-testdata client/testdata/packs`，不作为 Public 构建依赖。

## Public

### 准备干净的工作树

`.gitignore` 无法限制 Godot 导出。选定发布提交后创建独立工作树，下面以当前 `HEAD` 为例。工作区未提交的修改不会进入候选。后续导出、构建和验包均使用选定提交。

```powershell
$publicTree = Join-Path (Split-Path -Parent $PWD.Path) 'community-public-export'
git worktree add --detach $publicTree HEAD
if ($LASTEXITCODE -ne 0) { throw '创建工作树失败' }
Push-Location -LiteralPath $publicTree
git status --short --branch
git rev-parse HEAD
git ls-files -- client/testdata
```

确认无本地修改，最后一条命令无输出，且 `client/testdata/` 下没有本机测试数据。在此工作树内完成上面的 Release 构建、默认测试和本机签名配置。

### 导出并检查最终 APK

先从受控签名流程取得预期产品证书的 SHA-256，不从待验包反推预期值。当前 PowerShell 进程中设置 64 位十六进制指纹。输出使用绝对路径。

```powershell
$env:DYNAMITE_UNIVERSE_PUBLIC_SIGNER_SHA256 = Read-Host '产品签名证书 SHA-256'
$publicApk = Join-Path $PWD.Path 'client\builds\public\dynamite-universe-public.apk'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $publicApk) | Out-Null
& $godot --headless --path client --export-release 'Android Public Release (NO TESTDATA)' $publicApk
if ($LASTEXITCODE -ne 0) { throw 'Public 导出失败' }
python -B tools/release/check_apk.py --mode public --apk $publicApk
if ($LASTEXITCODE -ne 0) { throw 'Public 验包失败' }
```

检查器核对 ZIP、文件名、应用 ID 与名称、版本、`debuggable=false`、构建特征、arm64、场景、程序集和禁用内容。Public 同时检查 v2/v3 签名与产品证书，核对测试数据来源、必需的导入资源集合、运行时哈希、字体和许可证。关键检查无法执行时停止发布。

只保留通过检查的同一份 APK。记录提交、文件名、包体 SHA-256、证书指纹和检查结果。确认附件中无 Internal 包、原版谱面或音频、研究输出和签名材料。在移除临时工作树前，先将产物和证据保留到工作树外，并检查是否有要保留的本地文件。

```powershell
Pop-Location
git worktree remove $publicTree
```

## Internal

从含内部测试数据的开发工作树导出。输出与 Public 分开存放，保留内部文件名和警示标记。

```powershell
$internalApk = Join-Path $PWD.Path 'client\builds\internal\dynamite-universe-internal-testdata.apk'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $internalApk) | Out-Null
& $godot --headless --path client --export-debug 'Android Internal Testdata (DO NOT DISTRIBUTE)' $internalApk
if ($LASTEXITCODE -ne 0) { throw 'Internal 导出失败' }
python -B tools/release/check_apk.py --mode internal --apk $internalApk
if ($LASTEXITCODE -ne 0) { throw 'Internal 验包失败' }
```

检查内部应用身份、名称、版本、文件名、`debuggable=true` 和测试数据。检查通过仍会显示 `DO NOT DISTRIBUTE`。Manifest 的 debuggable 标志不能说明 C# JIT 配置。签名报空间不足时同时检查输出盘和 Java 临时盘，必要时只为导出进程调整 `java.io.tmpdir`。

[既有测试包](<verification.md#最近有记录的-internal-测试包>)只代表其记录版本。新包单独记录导出、验包、设备验证及用户确认。
