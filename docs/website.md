# 项目网站、游戏入门与制谱手册

## 职责与目录

- `site/` 是 GitHub Pages 的完整公开载荷，包含双语首页、游戏入门、DynaMaker UV 制谱手册、样式、渐进增强脚本、图片、字体和字体许可。
- `tools/site/` 维护载荷白名单、资产来源/hash、离线检查与字体子集生成器；不进入网页发布。
- `.github/workflows/pages.yml` 只上传 `site/`，绝不上传整个仓库或 `docs/`。网页与游戏、制谱器、服务器无运行时依赖，不调用网络后端、不保存账号或统计访问。
- 中文页在 `site/`，英文对应页在 `site/en/`。同一页面的两种语言共享章节 ID。游戏入门按 [玩法规格](gameplay-spec.md) 核对，制谱操作按 [工作台说明](dyna-maker-uv.md) 和实际界面核对。制谱内容集中在一份手册中，章节可独立查阅，不指定练习曲目。

## 本地预览

从仓库根目录运行：

```powershell
python -m http.server 8765 --bind 127.0.0.1 --directory site
```

访问 `http://127.0.0.1:8765/`，点击页首的 **English** 切到英文，再点 **简体中文** 切回。首页、游戏入门、制谱手册分别使用 `index.html`、`play.html`、`guide.html`，英文路由加 `/en/` 前缀。语言由网址决定：收藏或分享英文链接，打开的就是英文；站内跳转保持当前语言，不需要 Cookie。用目录跳到一节后再切换语言，会保留网址中的章节锚点。

两版都是静态 HTML，不需要 npm、构建工具或远程 CDN。禁用 JavaScript 后仍能切换到对应页面、阅读正文和使用章节链接；脚本只增强目录搜索、章节提示和切换语言时的锚点。目录搜索不隐藏正文。支持窄屏与打印样式，点击截图可看原尺寸。

## GitHub Pages 上线

仓库为 `6666a12/Dynamite-UV`，默认项目网页地址将是：

`https://6666a12.github.io/Dynamite-UV/`

这是**预期地址，不代表已经上线**。[Pages 验证归档](<archive/reports/2026-11-09-25-verification.md#pages-2026-11-15>)区分了本地站点检查、远端 Pages 构建失败，以及换行修复后的本地复验；没有修复后部署成功的记录。需要上线时，由维护者：

1. 确认 `main` 包含要发布的网页内容和通过本地检查的资产清单。
2. 在 GitHub 仓库 **Settings → Pages → Build and deployment → Source** 选择 **GitHub Actions**。
3. 在 **Actions → Project website → Run workflow** 手动运行；以后 `main` 上网页相关改动会触发部署。
4. 首次部署若受环境审批保护，按仓库要求批准 `github-pages` 环境。完成后检查首页、游戏入门、制谱手册、图片和字体。

网页部署不创建游戏或制谱器 Release。发行按钮只指向 Releases 列表；是否有可下载版本以实际页面为准。不要为了补一个下载按钮公开尚未获准发行的本地测试 ZIP。

所有资源链接使用相对路径，可在项目子路径部署；不依赖自定义域名。不加入含 token 的 URL、开发机绝对路径、客户端测试数据或内部设计源。

## 资产来源

- 色彩沿用 `client/scripts/ui/home/HomePalette.cs` 的深色底、青色、粉色与字色；布局为网页重新排版。
- 西文和数字优先使用 Space Grotesk Regular/Bold（仓库既有字体的原样副本），许可见 [Space Grotesk OFL](<../site/assets/licenses/SpaceGrotesk-OFL.txt>)。汉字与中文标点使用本地 [Dyna UV CJK](<../site/assets/fonts/DynaUVCJK.woff2>)；CSS 的 `unicode-range` 不包含西文和数字，子集外的字继续使用系统字体。网页不访问第三方字体服务。
- Dyna UV CJK 是 Adobe [思源黑体 2.005R 中国区域版可变字体](https://github.com/adobe-fonts/source-han-sans/blob/2.005R/Variable/WOFF2/TTF/Subset/SourceHanSansCN-VF.ttf.woff2)的网页子集。保留原有字重轴、版权和许可记录；Adobe OFL 保留字体名称 `Source`，因此替换了子集的字体家族和 PostScript 等名称。网页随字体提供原版 [SIL OFL 1.1](<../site/assets/licenses/SourceHanSans-OFL.txt>)。
- `assets/mark.svg` 为本轮网页绘制的简单几何字标，不是音乐封面。
- 三张 WebP 使用 2026-12-13 英文工作台的合成测试谱截图，来自本机 `.tmp/uv-local-desktop-aligned-1213/` 下的 `05-authoring.png`、`05-placement-ghost.png`、`05-hold-before-path.png`，对应工作台、放置预览、Hold 路径编辑前的状态。原图不随站点发布。
- 公开载荷资产 hash 与来源记录在 `tools/site/assets.json`。许可证 `.txt` 在计算哈希和比对源文件时仅将 CRLF 统一为 LF，避免 Windows/Git/Linux 检出换行差异；字体和图片仍严格逐字节校验。图片替换后必须重新核对其公开适用性并更新 hash；白名单不意味着未来任意截图均适合发布。

仓库没有项目级 LICENSE；网页没有替原创代码、图片、音频扩大许可。第三方字体按其自身许可提供。

### 重建中文网页字体

[生成脚本](<../tools/site/generate_cjk.py>)收集站点 HTML、CSS 和 JavaScript 中的汉字与中文标点（包括 HTML 字符实体），并保留 GB2312 一级的 3,755 个常用汉字和常用中文标点，供目录搜索等场景回退。原始字体只在重建时读取，不进入公开网页载荷。默认输入为 [仓库内的 Adobe 原版 WOFF2](<../client/assets/fonts/SourceHanSansCN-VF.woff2>)；也可用 `--source` 指定从上述 Adobe 标签下载的同一字节版本，脚本会核对 SHA-256。

在仓库根目录执行（Python 3.14 已验证；依赖只用于重建和字体内部检查）：

```powershell
python -m pip install --target .tmp/font-match-deps -r tools/site/requirements-fonts.txt
$env:PYTHONPATH = '.tmp/font-match-deps'
python -B tools/site/generate_cjk.py
python -B tools/site/generate_cjk.py --check
```

重建后将脚本输出的 SHA-256 和 `extraCharacters` 更新到 [网站资产清单](<../tools/site/assets.json>) 的字体条目。字体体积上限仍为单文件 2 MB；普通站点检查与 Pages 部署不安装字体工具，只检查已入库的字体、许可证及站点文本是否需要补字。`--check` 可在离线时核对已入库字体的实际 cmap、字重轴与名称，不需要原始字体。

## 验证

```powershell
python -B tools/site/check.py
python -B -m unittest discover -s tools/release/tests -p test_website.py
node --check site/assets/site.js
```

站点检查包含公开载荷白名单、文件大小、symlink 拒绝、二进制 hash、字体来源及中文覆盖声明、站内资源/锚点、项目路径兼容、基础元信息。六页均检查 `lang`、`hreflang` 和切换目标。同一语言的三个页面须互链，语言切换前后须保留相同章节锚点。网页回归也接入现有 `tools/verify.py` 的 unittest discovery。它们不等于浏览器视觉验收或真实 GitHub Pages 部署验证。

浏览器手测建议：桌面与 360px 窄屏、目录跳转、关键词/无结果/清空搜索、FAQ 展开、截图放大、关闭 JavaScript、键盘 Tab、打印与减少动态效果设置。主文本/次级文本/青色按钮前景背景的静态对比度均高于4.5:1；这不等于完整无障碍认证。执行结果统一见 [verification.md](verification.md)。
