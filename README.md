# Denia-md

> 二次元风格的 Markdown 阅读器 —— 用 Unity 做的桌面软件，不只是「能用」，还要「好玩」。

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Unity](https://img.shields.io/badge/Unity-6000.3.28f1-black.svg)](https://unity.com/)
[![Status](https://img.shields.io/badge/status-pre--alpha-orange.svg)](#roadmap)

**当前状态：M1 已完成 —— 能打开并阅读 Markdown 文档，皮肤可一键切换。**

![默认皮肤：桃紫星河](docs/screenshot-light.png)

<sub>左：文档树与最近打开 ｜ 中：正文 ｜ 右：章节导航 ｜ 底部：字数/行数/编码 + 阅读进度</sub>

---

## 这是什么

一个 Markdown 阅读器，界面走「极简平涂 + 手绘轮廓 + 角色主题」的路线：几何结构保持现代软件的理性，Q 版角色只出现在主视觉封套、头像、空状态和微型徽记这几个限定区域——**不做满屏卡通的玩具**，做的是耐看的工具。

因为底层是游戏引擎，所以能做普通文档软件做不了的事：角色会呼吸、会跟着你滚动探头、读到文末会给你比个心、阅读进度条的手柄是角色的小道具。这些都不是贴纸，是有状态的。

## 目标特性

- **阅读**：完整 Markdown 渲染（表格、任务列表、脚注、代码高亮、`==高亮==`、`~~删除线~~`）、章节大纲、锚点跳转、大文档虚拟化
- **编辑**：阅读 / 编辑 / 分栏三态，格式工具栏（加粗、高亮、列表、引用、链接、表格…）、命令级撤销
- **文件**：最近打开、当前目录文档树、外部修改感知、自动保存与崩溃恢复、编码自动识别（UTF-8 / GBK）
- **皮肤**：所有视觉元素由「设计令牌」驱动，一个 JSON 换整套外观——含侧栏底图、主视觉封套、头像与贴纸（见 [皮肤规范](docs/skin-spec.md)）；内置「桃紫星河」「奶油纸张」「夜墨」三套
- **AI 皮肤**：从一张角色图自动提取调色盘并生成整套皮肤（本地取色，不需要联网）
- **趣味**：伙伴角色、阅读进度徽记、完成庆祝、命令面板、专注模式

## 技术栈

| 层 | 选型 | 为什么 |
|---|---|---|
| UI | **UI Toolkit**（运行时） | 皮肤 = USS 变量热替换，天然适合令牌驱动 |
| 渲染 | Built-in RP（**不使用 URP**） | 纯 UI 应用，不需要相机与渲染管线，省包体与编译时间 |
| Markdown | **Markdig** + 自研 VisualElement 渲染器 | 解析 AST 直接建控件树，不嵌 WebView |
| 平台 | Windows / macOS / Linux | 架构为 Android / iOS 预留 |

## 环境要求

- **Unity 6000.3.28f1**（必须完全一致，Unity 升级会改资源格式）
- 通过 Unity Hub 安装，模块勾选对应平台的 Build Support

## 构建

```bash
# 开发期：直接用 Unity Hub 打开本目录
# 命令行构建（开发版，Mono）
"<Unity安装路径>/Editor/Unity.exe" -batchmode -quit \
  -projectPath "<本仓库路径>" \
  -executeMethod DeniaMd.Build.BuildScript.BuildWindows
```

> 构建脚本随 M0 阶段落地，当前尚不存在。

## 数据存放位置

| 平台 | 路径 |
|---|---|
| Windows | `%APPDATA%\Denia-md\` |
| macOS | `~/Library/Application Support/Denia-md/` |
| Linux | `$XDG_CONFIG_HOME/Denia-md/`（缺省 `~/.config/Denia-md/`） |

里面是 `settings.json`、`session.json`、`skins/`、`logs/`。

## 隐私与密钥（重要）

本项目**不包含任何 API Key，也不含加密后的 Key**。

- 需要 AI 功能时，**用户填自己的 Key**（BYOK），只存在本机系统保险库（Windows DPAPI / macOS Keychain / Linux Secret Service）
- **默认无遥测、无联网上报**。只有你主动触发 AI 功能时，才会把请求发到**你自己填的那个服务商地址**
- 日志默认脱敏，不会记录 Key、请求头、文件路径
- 导出皮肤包、导出设置、生成反馈包时，一律剔除凭证信息

如果你在代码或提交历史里发现任何 Key，请立刻开 issue（不要公开贴出 Key 本身）。

## 路线图

| 里程碑 | 内容 | 状态 |
|---|---|---|
| **M0 地基** | 仓库、工程瘦身、跨平台抽象、CI | ✅ 完成 |
| **M1 能看** | 皮肤系统、外壳布局、Markdown 渲染 | ✅ 完成 |
| **M2 能改** | 文件管理、编辑态、格式工具栏 | ⬜ 未开始 |
| **M3 好玩** | 伙伴角色、动效、设置页、皮肤管理 | ⬜ 未开始 |
| **M4 能接** | BYOK 配置、AI 皮肤生成 | ⬜ 未开始 |
| **M5 能发** | 三端安装包、回归测试 | ⬜ 未开始 |
| **M6 上移动** | Android / iOS | ⬜ 未开始 |

<details>
<summary>深色皮肤（夜墨）</summary>

![夜墨](docs/screenshot-dark.png)

</details>

## 文档

- [皮肤规范](docs/skin-spec.md) —— 不改代码做一套皮肤
- [BCL 可用性矩阵](docs/bcl-matrix.md) —— 编码/加密/文件监听在各平台的实测结论（自动生成）

## 参与贡献

见 [CONTRIBUTING.md](CONTRIBUTING.md)。注意：**贡献者需要自备 Unity 许可证**，Unity Personal 有收入/融资门槛，这一点请先确认。

## 许可

代码以 [MIT](LICENSE) 协议开源。第三方组件许可见 [THIRD-PARTY.md](THIRD-PARTY.md)。

Unity 引擎本身不是开源软件，本项目开源的是基于 Unity 构建的工程与代码。
