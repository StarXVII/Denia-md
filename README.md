# Denia-md

> 二次元风格的 Markdown 阅读 / 编辑桌面软件 —— 基于 Unity（UI Toolkit）构建，皮肤完全由设计令牌驱动，界面里的角色是有状态的。

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Unity](https://img.shields.io/badge/Unity-6000.3.28f1-black.svg)](https://unity.com/)
[![Version](https://img.shields.io/badge/version-1.0.0-pink.svg)](#)

![默认皮肤：桃紫星河 · 阅读模式](docs/screenshot-light.png)

<sub>阅读模式：左栏最近打开 / 当前目录，中间正文与主视觉封套，右栏章节导航与角色贴纸，底部状态栏显示字数、编码与阅读进度。</sub>

![设置 · 外观](docs/screenshot-settings.png)

<sub>设置 → 外观：皮肤切换、背景图、正文区装饰图、封面图、正文字号、减少动效。</sub>

---

## 功能

### 阅读
- 完整 Markdown 渲染：标题、段落、列表 / 任务列表、引用、表格、代码块（语法高亮 + 一键复制）、本地 / 远程图片、分割线、`==高亮==`、`~~删除线~~` 等
- 文档首个 H1 + 紧随的引用块自动成为顶部主视觉封套，可在「外观 → 封面图」替换底图
- 阅读进度：底部百分比、滚动条、25% / 50% / 75% 里程碑角色贴图（按进度百分比分档，滑到顶栏下沿自动裁掉）
- 读到文末出现「阅读完成」贴图，整张贴图完全显示后滚动才到底
- 正文区装饰立绘随阅读进度上下平移，可在「外观 → 正文区装饰图」替换
- 文本选中 + 右键复制；点击链接用系统默认浏览器打开
- 缩放唱片：打开后唱片自动缓慢顺时针转动（纯视觉特效）；拖动唱片顺时针 / 逆时针可缩放字号 50%–300%
- 鼠标中键按住上下拖动快速滚动（离按下点越远越快，有速度上限）
- 中间按钮长按 / 滚轮 / 自定义滚动条拖动，滚动条不显示时也能滚

### 编辑与文件
- 阅读 / 编辑 / 分栏三态一键切换；分栏实时预览
- 格式工具栏：粗体、斜体、删除线、行内代码、标题、列表、引用、链接、图片、表格、分割线
- 编辑撤销 / 重做、查找与替换、Tab 按设置宽度插入空格
- 最近打开、当前目录扫描、侧栏搜索过滤、多标签页
- 外部修改自动重载；自动保存草稿（间隔可设）；会话恢复；启动行为（上次文档 / 空白 / 指定文件）
- 编码探测（BOM / UTF-8 / GB18030），可强制 UTF-8 / UTF-16；最近打开条数可调
- 支持打开 `.md / .markdown / .mdown / .mkd / .mdx / .txt / .epub`
- 拖入 `.md` 文件或目录即可打开；单实例运行，文件关联可一键设为默认

### 皮肤与外观
- 输入法无关的令牌驱动换肤：内置「桃紫星河」「奶油纸张」「夜墨」三套，皮肤规范见 [docs/skin-spec.md](docs/skin-spec.md)
- **皮肤压缩包**：把 `skin.json` + 图片（`hero` / `window` / `pane_deco` / `avatar` / `sticker` 等，不带扩展名引用）按同一方式打成 `.zip` 拖入窗口，即可安装并切换为新皮肤（同 id 覆盖旧皮肤）
- 示例包：[Art/skins/denia-pink.zip](Art/skins/denia-pink.zip)；也支持用户目录 `skins/<id>/skin.json` 文件夹形式
- 外观页可更换背景图、正文区装饰图、封面图，自定义后提供「恢复默认」
- 正文字号 80%–150%；减少动效开关（关闭切换 / 滚动过渡动画）
- 个人资料：头像（自动复制到配置目录）、用户名、签名

### 窗口与细节
- 无边框窗口：自绘交通灯（最小化 / 最大化 / 关闭）带悬停与按压动效，最大化 / 最小化 / 关闭有过渡动画
- 全局按钮「咔哒」点击音效（运行时合成，占位音效）
- 状态栏底色与文字居中；窗口支持拖动、双击最大化、边缘缩放

## 技术栈

| 层 | 选型 | 说明 |
|---|---|---|
| 引擎 | **Unity 6000.3.28f1** | 仅使用运行时 UI Toolkit，不依赖场景 / 物理 / 渲染管线资产 |
| UI | **UI Toolkit** | 视觉全部由 C# 代码构建，颜色 / 字体 / 圆角通过皮肤令牌内联注入 |
| Markdown | **Markdig** + 自研渲染器 | 解析 AST 直接生成 VisualElement，不嵌入 WebView |
| 皮肤 | JSON 清单 + 令牌 + 压缩包 | `StreamingAssets/skins/*.json`、用户目录 `skins/`、`.zip` 拖入导入 |
| 平台 | Windows / macOS / Linux | 存储路径三端适配，`feat/android` 分支含 Android 适配起步 |

### .NET / WPF 重构分支

`feat/dotnet` 分支包含一个剥离 Unity 引擎的纯 .NET 10 + WPF 版本（位于 `dotnet/`），复用同一套美术素材、皮肤与大部分非 UI 源码，详见 [dotnet/README.md](dotnet/README.md)。

## 环境要求

- **Unity 6000.3.28f1**（建议与工程版本完全一致）
- 通过 Unity Hub 安装，并按需勾选对应平台的 Build Support

## 构建

```powershell
# Windows 播放器构建
"C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe" -batchmode -quit `
  -projectPath "<本仓库路径>" `
  -logFile "<本仓库路径>/Logs/build-windows.log" `
  -executeMethod DeniaMd.EditorTools.BuildScript.BuildWindows
```

构建产物位于 `Build/Windows/Denia-md.exe`；日志中 `[Build] StandaloneWindows64 结果=Succeeded` 表示成功。

```powershell
# EditMode 测试（注意不要加 -quit）
"C:/Program Files/Unity/Hub/Editor/6000.3.28f1/Editor/Unity.exe" -batchmode `
  -projectPath "<本仓库路径>" `
  -logFile "<本仓库路径>/Logs/tests.log" `
  -runTests -testPlatform EditMode -testResults "<本仓库路径>/Logs/test-results.xml"
```

调试参数（播放器命令行）：`-denia-mode read|edit|split`、`-denia-settings[=0..4]`、`-denia-zoom[=倍率]`、`-denia-shot <abs.png>`、`-denia-skin <id>`、`-denia-scroll-to <0..1>` 等。

## 数据存放位置

| 平台 | 配置目录 |
|---|---|
| Windows | `%APPDATA%\Denia-md\` |
| macOS | `~/Library/Application Support/Denia-md/` |
| Linux | `$XDG_CONFIG_HOME/Denia-md/`（缺省 `~/.config/Denia-md/`） |

目录内容：

- `settings.json` —— 个人资料、编辑器偏好、文件偏好、外观设置（皮肤 id、自定义图片、字号、减少动效）
- `session.json` / `recent.json` —— 会话与最近打开
- `skins/` —— 用户皮肤（单文件 JSON 或压缩包解压出的 `<id>/` 目录）
- `assets/` —— 头像 / 封面图 / 背景图 / 装饰图等入库图片
- `logs/` —— 脱敏运行日志

## 隐私与联网

- 无遥测、无账号体系、不含任何 API Key；所有文档都在本地处理
- 仅在点击外部链接时调用系统默认浏览器，或文档内包含远程图片时由系统加载图片

## 路线图

| 里程碑 | 内容 | 状态 |
|---|---|---|
| M0 地基 | 工程结构、跨平台抽象、构建脚本 | ✅ 完成 |
| M1 能看 | 皮肤系统、外壳布局、Markdown 渲染 | ✅ 完成 |
| M2 能改 | 文件管理、编辑态、格式工具栏 | ✅ 完成 |
| M3 好玩 | 阅读完成贴图、里程碑进度、缩放唱片、角色装饰、设置页 | ✅ 完成 |
| M4 能发 | 外观全部功能、皮肤压缩包、窗口动效与音效、测试 160 项 | ✅ 完成 |
| M5 去引擎 | `.NET 10 + WPF` 重构版（`feat/dotnet` 分支） | 🚧 进行中 |

<details>
<summary>深色皮肤（夜墨）</summary>

![夜墨](docs/screenshot-dark.png)

</details>

## 文档

- [皮肤规范](docs/skin-spec.md) —— 不改代码做一套皮肤
- [BCL 可用性矩阵](docs/bcl-matrix.md) —— 编码 / 加密 / 文件监听在各平台的实测结论
- [.NET / WPF 重构说明](dotnet/README.md)
- [参与贡献](CONTRIBUTING.md)、[第三方组件许可](THIRD-PARTY.md)

## 许可

- **代码**以 [MIT](LICENSE) 协议开源；第三方组件许可见 [THIRD-PARTY.md](THIRD-PARTY.md)
- Unity 引擎本身不是开源软件，本项目开源的是基于 Unity 构建的工程代码
- 界面中的角色形象与美术素材为 AI 生成的同人素材，仅用于非商业展示；相关角色形象权利归原游戏《鸣潮》及其权利方所有，本项目与官方无关
