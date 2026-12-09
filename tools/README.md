# 素材切割

## 这是什么

把设计稿素材表（一张 2304×1728 的 RGBA 大图）切成独立 PNG，供 UI 直接使用。

## 怎么跑

```bash
python tools/slice_menu_assets.py
```

脚本里改 `INPUT_IMAGE` / `OUTPUT_DIR` 两个常量即可。

依赖：**只需要 Pillow**。原脚本用的 numpy + scipy 在当前环境装不上（PyPI 与国内镜像都不可达），
已用纯 Python 复刻了等价逻辑：连通域标记 → 连续段扫描，横向膨胀 → 每列前后扩展。

## 输入素材表的结构要求

严格是 **标题行 / 素材行 交替** 排列：

```
【按钮图标与装饰元素】        ← 标题行（跳过）
🖼 🖼 🖼 🖼 🖼 🖼 ▾ 🔴🟡🟢      ← 素材行 0
【文字与标识】                ← 标题行（跳过）
文件▾ 打开… 保存 …            ← 素材行 1
...
```

**为什么不用几何启发式判断标题行**：标题行和「文字与标识」素材行的高度（49~58px）、
左边距（90~91px）几乎完全一样，任何按高度/边距的规则都会误判。
交替规律是唯一可靠依据。脚本里对此有断言，行数不对会直接报错而不是静默切错。

## 关键参数

| 参数 | 值 | 依据 |
|---|---|---|
| `ALPHA_THRESHOLD` | 10 | 源图自带 alpha，用它判前景比按白色差推算更保真 |
| `MERGE_X` | 40 | 实测行内片段间隙 ≤23px（文件▾、省略号、三色圆点），行间间隙 ≥60px，40 落在中间 |

## 产物

`Assets/_Project/Resources/UI/menu/` —— 22 个原始切片（保留原始 alpha，不做去白底）

| 行 | 文件 |
|---|---|
| 图标 | icon_folder / icon_sparkles / icon_save / icon_save_as / icon_reload / icon_exit / icon_arrow_down / deco_window_dots |
| 文字 | label_file / label_open / label_save / label_save_as / label_reload / label_exit |
| 按下与悬停 | btn_file_pressed / btn_pressed_bg / item_open_hover / item_hover_bg |
| 分割线 | menu_separator |
| 菜单底盒 | menu_container_bg / menu_shadow / menu_container_with_shadow |

`Assets/_Project/Resources/menu-icons/` —— 供运行期 tint 的**白色字形**版本

UI 代码按 `Resources.Load<Texture2D>("menu-icons/" + key)` 取图并染色，所以这里把深色线稿
转成了白色剪影（保留 alpha 与抗锯齿），否则 tint 出来会发闷。

| key | 来源 | 用在哪 |
|---|---|---|
| open | icon_folder | 文件 › 打开… |
| save | icon_save | 文件 › 保存 |
| saveas | icon_save_as | 文件 › 另存为… |
| reload | icon_reload | 文件 › 重新载入 |
| exit | icon_exit | 文件 › 退出 |
| spark | icon_sparkles | 菜单项右侧装饰星 |

**尚未提供素材的 key**：`undo` `redo` `search` `pane` `pane2` `skin` `info`
（编辑/视图/帮助菜单在用）。这些项目前不显示图标，代码已改为「缺图不占位」。
