# Denia-md .NET / WPF 版

这是从 Unity + UI Toolkit 工程迁移出来的纯 .NET 桌面版（分支 `feat/dotnet`）。
美术素材、皮肤包、配置目录与 Unity 版完全共用，可直接读取已有的
`%APPDATA%\Denia-md\settings.json / skins / assets`。

## 运行与构建

需要 .NET 10 SDK（Windows）。

```powershell
cd dotnet/DeniaMd.Net
dotnet run -c Release
# 或直接运行构建产物
dotnet build -c Release
./bin/Release/net10.0-windows/DeniaMd.exe
```

命令行调试参数沿用 Unity 版：

- `DeniaMd.exe <doc.md>` 启动打开文档
- `-denia-mode read|edit|split`
- `-denia-settings[=0..4]` 启动打开设置页
- `-denia-zoom[=倍率]` 启动展开缩放唱片
- `-denia-shot <abs.png>` 渲染一次界面截图后退出（用于回归）

## 目录结构

- `DeniaMd.Net/DeniaMd.Net.csproj` — WPF 工程（`net10.0-windows`）
- `DeniaMd.Net/Compat/UnityShims.cs` — 极薄的 UnityEngine 兼容层（Color/Mathf/Texture2D/JsonUtility/Resources 等），
  让原工程非 UI 代码可以**原文件直接编译**进来
- `DeniaMd.Net/Compat/WpfWindowControls.cs` — 复用的 `WindowControls` 接口的 .NET/WPF 实现
- `DeniaMd.Net/WpfKit.cs` — 素材加载（Resources 目录）、九宫格、字体（Noto Sans SC）、点击音合成
- `DeniaMd.Net/Markdown/WpfMarkdownRenderer.cs` — Markdig AST → WPF FlowDocument 渲染器
- `DeniaMd.Net/MainWindow.xaml(.cs)` — 外壳：标题栏/菜单/工具栏/三栏/阅读/编辑器/大纲/状态栏/缩放唱片/中键滚动
- `DeniaMd.Net/MainWindow.Settings.cs` — 设置弹层（5 个页签全部功能）
- 输出目录会原样带入 `Assets/_Project/Resources/**` 与 `Assets/StreamingAssets/**`（排除 `.meta`）

## 直接复用的源码（csproj 里 `Compile Include` 链接原文件）

- Core：AppInfo、IStoragePaths、PerfProbe、Redactor、SecureLog、Services
- Platform：IPlatformInfo、RuntimePlatformInfo、StoragePaths、FileAssociation、IDocumentSource、
  FileDocumentSource、IFilePicker、WindowsFilePicker、SingleInstance、FileDrop
- Document：DocumentTab、EditorModel、DocumentFormats、EpubReader、PlainTextConverter、
  TextFileReader、MarkdownFileScanner、RecentStore、SessionStore、DraftStore
- Settings：SettingsStore（头像/封面图/背景图/装饰图导入、皮肤 id、字号、减少动效）
- Theme：ColorUtil、SkinManifest、SkinLoader、SkinTokens、SkinPackage、ThemeService、SkinValidator
  （含皮肤 zip 包安装、目录皮肤与 `SkinTextureResolver`）
- Markdown：MarkdownService、MarkdownOutlineNode、CodeHighlighter
- EditorUI：FindMatcher

## 依赖

- 界面：WPF（.NET 10 内置，不依赖第三方 UI 库）
- Markdown 解析：`Assets/_Project/Plugins/Markdig.dll`（原工程自带）
- 字体：`Resources/Fonts/NotoSansSC-*.otf`（随输出复制）
- 全部 UI 美术与皮肤素材：`Resources/UI/**`、`Resources/Skins/**`、`Resources/menu-icons/**`
