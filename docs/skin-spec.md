# 皮肤规范（Skin Spec）

> 面向皮肤作者。读完这篇你能做出一个可加载、可分享的 `.moeskin` 皮肤，**不需要改一行代码**。

## 1. 皮肤是什么

一份 JSON + 可选贴图。程序启动时读取 JSON，把里面的「令牌」注入到界面每一个元素上。
**没有任何颜色写死在代码里**——这是能换肤的前提，也是本项目最容易在长期维护中被破坏的约定。

## 2. 放在哪里

| 位置 | 用途 | 是否可改 |
|---|---|---|
| `StreamingAssets/skins/*.json` | 内置皮肤，随安装包分发 | 只读（升级会覆盖） |
| `%APPDATA%\Denia-md\skins\*.json`（Win）<br>`~/Library/Application Support/Denia-md/skins/`（mac）<br>`~/.config/Denia-md/skins/`（Linux） | 用户皮肤 | 可自由编辑，**同名覆盖内置** |

改完保存，程序会在 1 秒内自动热重载（不用重启）。

## 3. 文件结构

```jsonc
{
  "schemaVersion": 1,
  "meta": {
    "id": "my-skin",          // 唯一标识，文件名建议一致
    "name": "我的皮肤",        // 显示名
    "author": "你的名字",
    "license": "CC-BY-4.0",   // 皮肤本身的授权，务必填
    "version": "1.0.0",
    "preview": "preview.png"  // 可选，预留
  },
  "palette": { ... },
  "typography": { ... },
  "metrics": { ... },
  "sprites": { ... },
  "audio": { ... }
}
```

**缺字段不会报错**：未提供的字段回退到默认值。所以最小可用皮肤只需要写 `meta.id` 和你想改的几个颜色。

## 4. palette —— 6 个核心色 + 2 个功能色

严格按 UI 规范第二章「动态角色调色盘」：**从角色身上取 4–6 个高识别色，不许彩虹堆色**。

| 字段 | 语义 | 用在哪 |
|---|---|---|
| `bgMain` | 角色主色（发色/主服装） | 主画布、顶栏、侧栏、状态栏底色 |
| `bgCover` | 第二主色 | 引用块底、表格斑马纹、次级按钮 hover |
| `accent` | 强调色（瞳色/标志物） | 主按钮、选中态、进度条、链接、高亮覆盖 |
| `surfaceLight` | 角色浅色 | 输入框、卡片、代码块底 |
| `inkDark` | 最深色 | **所有轮廓线、边框、正文文字** |
| `envTint` | 环境点缀（≤3% 占比） | 代码字符串色、图片占位提示 |
| `error` | 功能色 | 错误态边框 |
| `scrim` | 遮罩 | 弹窗背景 |

### 关于 `inkDark` 在深色皮肤里的用法

字段名沿用规范，语义是「对比度最高、用于文字与轮廓的那个色」。
**做深色皮肤时，把它设成浅色**（见内置 `ink-night.json`：`inkDark = #F0E6DA`）。
程序不关心它叫"深"还是"浅"，只关心它跟 `bgMain` 的对比度。

### 颜色写法

支持 `#RGB`、`#RRGGBB`、`#RRGGBBAA`、`rgba(r,g,b,a)`、`rgb(r,g,b)`、以及 Unity 颜色名。
解析失败不会崩，只会回退到默认色并打一条警告。

## 5. 硬性约束（校验器会拦）

| 约束 | 阈值 | 为什么 |
|---|---|---|
| `inkDark` 对 `bgMain` 对比度 | ≥ 4.5:1 | 正文看不清等于不能用 |
| `inkDark` 对 `surfaceLight` 对比度 | ≥ 4.5:1 | 输入框、卡片里的文字 |
| `surfaceLight` 对 `accent` 对比度 | ≥ 3:1 | 主按钮文字 |
| `body` 字号 | ≥ 12 | 中文密排下限 |
| `lineHeight` | ≥ 1.2 | 同上 |

AI 生成的皮肤最容易在这里翻车：配色好看但读不了。校验器就是拦这个的。

## 6. typography

```jsonc
"typography": {
  "displayFont": "NotoSansSC-Bold",     // 标题字体，取 Resources/Fonts/ 下的名字
  "bodyFont": "NotoSansSC-Regular",     // 正文字体
  "h1": 30, "h2": 24, "h3": 20, "h4": 17,
  "body": 15, "caption": 12, "code": 13,
  "lineHeight": 1.75
}
```

字体必须是项目内置的（`Resources/Fonts/`），因为运行期不能加载任意路径的字体。
要加新字体需要改工程，不接受在皮肤里指向外部文件——这是安全边界。

## 7. metrics

```jsonc
"metrics": {
  "radius": { "xs": 6, "input": 12, "card": 16, "button": 18, "modal": 24, "pill": 999, "segment": 14 },
  "stroke": { "hair": 1, "icon": 1.5, "accent": 1.5 },
  "offset": { "x": 2, "y": 2 },
  "spacing": { "xs": 4, "s": 8, "m": 12, "l": 16, "xl": 24 }
}
```

圆角体系来自规范第三章：微型控件 6 / 输入 12 / 卡片 16 / 按钮 18 / 弹窗 24 / 胶囊 999 / 分段控件 14。

`segment` 单独给一个值是有原因的：分段控件是**圆角矩形**，如果取 `pill`（999）会变成两端半圆的椭圆，
和设计稿差得很明显。
`stroke.hair = 1`、`stroke.icon = 1.5` 是「手绘轮廓线」的核心参数，改大就变粗犷，改小会失去手绘感。

## 8. backgrounds —— 侧栏底图

```jsonc
"backgrounds": {
  "sidebarLeft": "sidebar",      // 图片名，对应 Resources/Skins/sidebar.png
  "sidebarRight": "sidebar",
  "window": "",
  "overlay": "rgba(253,242,250,0.74)"   // 盖在底图上的蒙版
}
```

- 图片放在 **`Assets/_Project/Resources/Skins/`** 下，JSON 里只写文件名（不含扩展名）
- 底图按 `cover` 铺满，所以图片比例不必和侧栏一致
- `overlay` 决定画面压多淡：数值越大越淡、文字越好读。**没有底图时蒙版会自动变透明**，
  所以纯色皮肤不用管这个字段
- 建议底图先做一次高斯模糊再放进来——文字直接压在清晰插画上会很难读

## 9. hero —— 主视觉封套

文档第一个 `# 一级标题` 会变成封套标题，紧随其后的 `> 引用块` 变成副标题，
正文里不再重复渲染这个 H1。

```jsonc
"hero": {
  "image": "hero",
  "height": 200,
  "scrim": "rgba(30,18,42,0.22)",        // 压暗底图，保证白字可读
  "titleColor": "#FFFFFF",
  "subtitleBg": "rgba(255,255,255,0.24)",
  "subtitleColor": "#FFFFFF"
}
```

**取图建议**：把角色放在左侧、右侧留出相对干净的背景放文字。否则标题会压在脸上。

## 10. decor —— 装饰位

```jsonc
"decor": {
  "avatar": "avatar",     // 左栏底部头像，会被裁成圆形
  "sticker": "sticker",   // 右栏底部贴纸
  "appName": "Denia-md",
  "version": "V4.0"
}
```

头像建议直接给正方形图，程序用 `border-radius: 999` 裁圆。

## 11. 目前尚未生效的字段

诚实说明：以下字段已在 schema 里，但当前版本尚未消费，写了不起作用（不会报错）。

- `sprites.*` —— 伙伴角色、空状态插画（M3 用）
- `audio.*` —— 点击/翻页/完成音效（M3 用）
- `offset` —— 纸片硬边偏移 `2px 2px 0`（UI Toolkit 无 box-shadow，M3 用伪元素模拟）

## 9. 分享

把 JSON 放进 zip 改名 `.moeskin` 即可分发（M1 暂未实现导入 UI，手动放进 skins 目录同样生效）。
提交到社区时**必须填 `meta.license`**，并且不要使用你没有权利使用的角色形象。

## 10. 调试技巧

- 改完保存 → 1 秒内自动生效，看状态栏是否有警告
- 想快速对比：`视图 → 切换皮肤（下一套）`
- 校验报告：设置页（M3）或命令行 `Unity.exe -executeMethod DeniaMd.EditorTools.ColorLint.Run` 检查硬编码色值

---

_最后更新：2026-12-08 · 对应 `SkinManifest.schemaVersion = 1` · 已支持底图/封套/装饰位_
