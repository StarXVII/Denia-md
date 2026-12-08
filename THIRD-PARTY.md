# 第三方组件与许可

本项目以 [MIT](LICENSE) 开源，但依赖的第三方组件各自遵循其原始协议。此文件需在每次引入新依赖时更新。

## 运行时依赖

| 组件 | 版本 | 许可 | 用途 | 备注 |
|---|---|---|---|---|
| [Markdig](https://github.com/xoofx/markdig) | 待定 | BSD-2-Clause | Markdown 解析 | 以 DLL 形式置于 `Assets/_Project/Plugins/`，需随包附上其 LICENSE |
| [UnityStandaloneFileBrowser](https://github.com/gkngkc/UnityStandaloneFileBrowser) | 待定 | MIT | 跨平台文件对话框 | Unity 运行期无内置文件对话框，必须借助原生插件 |

## 引擎与运行环境

| 组件 | 许可 | 说明 |
|---|---|---|
| Unity Engine 6000.3.28f1 | Unity 专有许可 | **非开源**。本项目开源的是工程与代码，不是引擎 |

## 字体

字体文件需可商用、可再分发。当前计划：

| 字体 | 许可 | 用途 |
|---|---|---|
| 思源黑体 / Noto Sans SC | SIL OFL 1.1 | 正文 |
| 得意黑 Smiley Sans | SIL OFL 1.1 | 标题 |

> 引入字体时必须一并提交其 LICENSE 文件，并在此表登记。**不要引入授权不明的商业字体。**

## 美术资源

- 内置皮肤的 Q 版角色立绘、图标、空状态插画：需逐项登记作者与授权
- 社区提交的皮肤由提交者负责授权合规，见 `CONTRIBUTING.md`

---

_最后更新：2026-12-08（M0 阶段，尚未引入任何实际依赖，上表为规划）_
