# 第三方组件与许可

本项目以 [MIT](LICENSE) 开源，但依赖的第三方组件各自遵循其原始协议。此文件需在每次引入新依赖时更新。

## 运行时依赖

| 组件 | 版本 | 许可 | 用途 | 备注 |
|---|---|---|---|---|
| [Markdig](https://github.com/xoofx/markdig) | **1.6.0**（netstandard2.1 构建） | BSD-2-Clause | Markdown 解析 | 位于 `Assets/_Project/Plugins/Markdig.dll`，许可原文见同目录 `Markdig-LICENSE.txt`。**必须用 netstandard2.1 构建**：netstandard2.0 构建依赖 `System.Memory`，Unity 的 Mono 里 `System.Runtime.CompilerServices.Unsafe` 版本不匹配会抛 `FileNotFoundException` |
| [UnityStandaloneFileBrowser](https://github.com/gkngkc/UnityStandaloneFileBrowser) | 待接入 | MIT | 跨平台文件对话框 | Unity 运行期无内置文件对话框，必须借助原生插件；当前为 `NullFilePicker` 占位 |

## 引擎与运行环境

| 组件 | 许可 | 说明 |
|---|---|---|
| Unity Engine 6000.3.28f1 | Unity 专有许可 | **非开源**。本项目开源的是工程与代码，不是引擎 |

## 字体

| 字体 | 版本/来源 | 许可 | 用途 |
|---|---|---|---|
| 思源黑体 Noto Sans SC（SubsetOTF/SC） | Regular + Bold，来自 `googlefonts/noto-cjk` | SIL OFL 1.1（见 `Assets/_Project/Art/Fonts/OFL.txt`） | 正文与标题 |

> 字体许可文件必须随发行版分发。**不要引入授权不明的商业字体。**
> 当前使用「语言子集」版本（每字重约 8MB）；生僻字缺失属预期，移动端会进一步做字符子集化（见任务 T11-05）。

## 美术资源

- 内置皮肤的 Q 版角色立绘、图标、空状态插画：需逐项登记作者与授权（M1 阶段补充）
- 社区提交的皮肤由提交者负责授权合规，见 `CONTRIBUTING.md`

---

_最后更新：2026-12-08（M0 阶段：已引入 Markdig 1.6.0 与思源黑体）_
