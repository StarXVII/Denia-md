# 贡献指南

感谢愿意帮忙。这个项目还在 M0 阶段，很多东西没定型——**先开 issue 聊，比直接提 PR 更省时间**。

## 开发环境

- **Unity 6000.3.28f1**（版本必须完全一致）
- Unity Hub 安装时勾选对应平台 Build Support
- 代码编辑器：Rider 或 Visual Studio（`.slnx` 由 Unity 自动生成，**不要提交**）
- Git 2.40+

> **许可证提醒**：Unity 需要自备许可证。Unity Personal 有收入/融资门槛，商业使用请确认你的情况是否合规。这是 Unity 的限制，不是本项目的限制。

## 本地跑起来

```bash
git clone <repo>
# Unity Hub → Add project from disk → 选择目录 → 用 6000.3.28f1 打开
```

首次打开会重新导入资源，几分钟是正常的（`Library/` 已被 gitignore）。

## 提交规范

采用 [Conventional Commits](https://www.conventionalcommits.org/)：

```
feat(theme): 支持从 JSON 热重载皮肤令牌
fix(markdown): 修复嵌套列表缩进错乱
docs: 补充皮肤规范
refactor(platform): 抽出 IStoragePaths
```

作用域建议：`theme` `markdown` `document` `shell` `editor` `platform` `security` `ai` `build`。

## 分支

- `main` 保持可编译、可运行
- 功能分支 `feat/xxx`，修复分支 `fix/xxx`
- 一个 PR 只做一件事；重构和功能改动不要混在一起

---

## 硬性规则（PR 会被直接打回的那几条）

这些规则不是洁癖，是踩过坑之后写下来的。**每一条都对应一类会返工或泄密的问题。**

### 1. 禁止硬编码颜色

```csharp
// ❌ 禁止
element.style.backgroundColor = new Color(0.91f, 0.42f, 0.36f);
```

```css
/* ❌ 禁止 */
.my-button { background-color: #E86A5C; }
```

```css
/* ✅ 正确 */
.my-button { background-color: var(--mm-accent); }
```

所有颜色来自皮肤令牌。CI 会扫描 USS 与 C# 中的字面色值并阻断。

### 2. 禁止直接读写用户文档

```csharp
// ❌ 禁止
var text = File.ReadAllText(path);
```

```csharp
// ✅ 正确
using var stream = source.OpenRead();
```

必须走 `IDocumentSource`。原因：Android 的 SAF 给的是 `content://` URI，iOS 是沙盒书签，**都没有真实路径**。直接用 `File.*` 意味着移动端要重写。

### 3. 禁止硬编码路径分隔符与盘符

用 `Path.Combine`，不要 `"a/" + b`，不要假设大小写不敏感（Linux 大小写敏感）。

### 4. 禁止把任何密钥写进代码或资产

```csharp
// ❌ 禁止——会被序列化进 .asset/.prefab，然后被提交进公开仓库
[SerializeField] private string apiKey;
```

```csharp
// ❌ 禁止
PlayerPrefs.SetString("apiKey", key);
```

```csharp
// ✅ 正确
await credentialProvider.StoreAsync(providerId, key);   // 进系统保险库
```

本项目是 **BYOK**：仓库与发行版里**一个 Key 都不放**（包括"加密后"的）。Key 只能由用户填、存进本机系统保险库。CI 有 `gitleaks` 扫描。

### 5. 皮肤 JSON 缺字段必须回退，不能崩

新增令牌字段时，旧皮肤包不能因此报错——回退到默认值并打警告。

### 6. 换行与编码

`.gitattributes` 已统一为 LF。Windows 上请确认编辑器没有偷偷转 CRLF，否则会产生全文件 diff。

---

## 目录与命名

- 代码放 `Assets/_Project/Code/<模块>/`，模块见 `README`
- 命名空间 `DeniaMd.<模块>`
- UI 布局 `Assets/_Project/UI/UXML/`，样式 `Assets/_Project/UI/USS/`
- 可换肤控件挂语义 class：`mm-btn mm-btn--primary`、`mm-card`、`mm-pill`

## 测试

- 纯逻辑（解析、令牌、编码探测、路径处理）必须有单元测试，放 `Assets/_Project/Tests/`
- UI 交互以手工用例为主，回归清单在 `docs/qa-checklist.md`

## 美术与皮肤贡献

皮肤不需要改代码，做一个 `.moeskin` 包即可。格式规范见 `docs/skin-spec.md`（M1 阶段产出）。

提交皮肤请注明授权协议（`meta.license` 字段），**不要提交你没有权利使用的角色形象**。

## 提交 PR 前自查

- [ ] 能编译，没有新增 warning
- [ ] 没有硬编码颜色、路径、密钥
- [ ] 没有提交 `Library/`、`*.csproj`、`*.slnx`
- [ ] 涉及新令牌字段的，旧皮肤仍能加载
- [ ] 涉及平台的改动，说明在哪些系统上验证过
