# 素材切割

## 这是什么

把设计稿素材表切成独立 PNG，供 UI 直接使用。目前有两张表、两个脚本：

| 脚本 | 素材表 | 产物 | 数量 |
|---|---|---|---|
| `slice_menu_assets.py` | 菜单 UI 第一批 | `Resources/UI/menu/` + `Resources/menu-icons/` | 22 |
| `slice_editor_assets.py` | 编辑器 UI | `Resources/UI/editor/` | 48 |
| `slice_menu_icons_assets.py` | 菜单图标与底盒 | `Resources/UI/menu/` + `Resources/menu-icons/` | 25 |
| `slice_my_panel_assets.py` | 「我的」面板 | `Resources/UI/my-panel/` | 15 |
| `slice_scrollbar_assets.py` | 垂直滚动条 | `Resources/UI/scrollbar/` | 4 |
| `slice_window_controls_assets.py` | 窗口控制按钮 | `Resources/UI/window/` | 6 |
| `slice_context_menu_assets.py` | 右键菜单 | `Resources/UI/menu/` | 18 |
| `slice_search_bar_assets.py` | 搜索栏 | `Resources/UI/search/` | 16 |
| `slice_dedup_assets.py` | 去重素材（图标/按钮/面板） | `Resources/UI/base/` | 44 |

## 怎么跑

```bash
python tools/slice_menu_assets.py
python tools/slice_editor_assets.py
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

---

## 第二张表：编辑器 UI（`slice_editor_assets.py`）

产物在 `Assets/_Project/Resources/UI/editor/`，48 个，按 7 行分组：

| 行 | 内容 | 文件 |
|---|---|---|
| 0 | 图标与图形 | deco_window_dots / icon_search / icon_folder / icon_triangle_down / icon_chevron_down / deco_dot_pink / deco_dot_dark / avatar_chibi_sm / avatar_chibi_md / char_chibi_bust / deco_sparkles_gold / deco_sparkle_soft |
| 1 | 按钮内部图案 | glyph_bold / italic / lines / strikethrough / code / h1 / bullet / ordered_list / quote / link / image / table / hr |
| 2 | 按钮内部文字 | label_read_active / edit / split / save / save_as_active / file / menu_edit / view / help |
| 3 | 按钮本体一 | btn_square_outlined / square_flat / pill_active / split_toggle / rect_outlined / rect_active / tab_outlined_1~4 |
| 4 | 按钮本体二 | container_search_bar / container_status_pill |
| 5 | 滑块底座 | slider_track |
| 6 | 滑钮 | slider_knob |

### 与第一张表的差异

- **这张表也是 RGBA 透明底**，所以同样用 alpha 判前景。原脚本按白色差算 alpha 会把背景整片判成前景
  （透明区 RGB 实测约 `139,137,129`，`255-130=125` → alpha 直接拉满）。
- **行带用实测索引**。原脚本的标题识别要求 `18 ≤ 高度 ≤ 50`，但本图标题行实测 51px 会漏检；
  且「阅读/编辑…」那行的左边距（106）与标题行（106）完全一致，几何启发式不可靠。
  脚本里写死 7 个行带区间，并校验每行组数，结构变化会打印告警而不是静默切错。
- **合并距离按行实测**：行 0/1/2 用 40（行内间隙 ≤25，行间 ≥57），行 3 用 8
  （10 个按钮已天然分离，最近间隔仅 27，用 40 会把末尾四个 tab 并成一块）。

### 注意

- 这批素材是**带颜色的成品图**（字形是深藏青、按钮是粉/灰实色、文字是彩色），
  直接当图片用，不要像 `menu-icons/` 那样再 tint。
- `deco_window_dots.png` 与第一张表里的同名文件内容一致，两个目录各留一份。

---

## 第三张表：菜单图标与底盒（`slice_menu_icons_assets.py`）

产物并入 `Resources/UI/menu/`（与第一批同目录，无命名冲突），共 25 个：

| 行 | 内容 | 文件 |
|---|---|---|
| 0 | 菜单图标 8 | icon_undo / redo / search / sidebar_left / sidebar_right / palette / info / deco_sparkles_pink |
| 1 | 菜单文字 6 | label_undo / redo / find / toggle_left / toggle_right / switch_theme |
| 2 | 菜单文字 1 | label_about_denia_md |
| 3 | 高亮菜单项 4 | item_undo_active / toggle_left_active / about_active / active_bg |
| 4 | 菜单底盒 6 | menu_box_3item_{bg,shadow,with_shadow} / menu_box_1item_{bg,shadow,with_shadow} |

同时补齐了 `menu-icons/` 里原先缺的 7 个 key：

| key | 来源 | 用在哪 |
|---|---|---|
| undo | icon_undo | 编辑 › 撤销 |
| redo | icon_redo | 编辑 › 重做 |
| search | icon_search | 编辑 › 查找 |
| pane | icon_sidebar_left | 视图 › 切换左栏 |
| pane2 | icon_sidebar_right | 视图 › 切换右栏 |
| skin | icon_palette | 视图 › 切换皮肤 |
| info | icon_info | 帮助 › 关于 |

**至此菜单 13 个 key 全部有图标了。**

### 本表的切分方式

这张表用的是「按最大的 N-1 个间隙切分」而不是固定膨胀距离，更稳：
文字里的空格（`切换皮肤（下一套）` 中间的空格）、括号、1px 阴影碎片都不会被误拆。
实测四行都能正确分组（8 / 6 / 1 / 4 / 6），`item_*_active` 行里那个 1px 的阴影碎片
会被并进相邻组，不会单独成块。


---

## 第四张表：「我的」面板（`slice_my_panel_assets.py`）

产物在 `Assets/_Project/Resources/UI/my-panel/`，15 个：

| 组 | 文件 |
|---|---|
| 图形与图标 3 | avatar_my_circle（圆形头像）/ icon_settings（齿轮）/ icon_collapse（收起箭头） |
| 文字 5 | label_my / label_username / label_settings / label_collapse_window / label_version |
| 按钮 4 | btn_settings_bg / btn_collapse_bg（空底）/ btn_settings_full / btn_collapse_full（含图标文字） |
| 面板 3 | panel_my_empty / panel_my_with_shadow / panel_my_reference（完整参考） |

### 这张表的坑：版本号和标签纵向重叠

原脚本假设「主文字行」和「版本号行」是两个独立行带，但实测：

```
我的     y=698-737
设置     y=699-737
收起窗口  y=698-737
Denia   y=681-714  +  y=730-756（Denia-md v4.0）
```

版本号（730-756）和标签（698-737）**纵向重叠**，按行切会互相污染；而整行投影里
681-756 之间没有一行是全空的，所以连行带都分不开。

改成：**先按列分组，再在每列里取「最高的文字块」当标签，剩下的块当版本号**。
Denia 那一列最高块是 681-714（标签），剩余 730-756（版本号），自动分开，不写死行号。

### 面板阴影

`panel_my_with_shadow` 比 `panel_my_empty` 多出约 2.6 万个半透明像素（柔和外投影），
在缩略图上几乎看不出来，但合成时是有效的。别把它当空图删掉。


---

## 第五张表：垂直滚动条（`slice_scrollbar_assets.py`）

产物在 `Assets/_Project/Resources/UI/scrollbar/`，4 个：

| 文件 | 尺寸 | 说明 |
|---|---|---|
| scrollbar_thumb | 69×970 | 深灰滑块（#9599A1），两端圆角 |
| scrollbar_track | 79×1184 | 浅灰轨道（#E4E5EA），比滑块略宽 |
| scrollbar_divider | 14×1182 | 1px 分割线（#454E55），含抗锯齿余量 |
| scrollbar_assembled | 88×1183 | 完整组合参考图，不用作素材 |

**为什么这张表特别重要**：之前一直挂着的「深色皮肤下滚动条轨道露出浅色竖条」问题，
根因是 Unity 内置主题用九宫格贴图画轨道，`backgroundColor` / `backgroundImage = None`
都清不掉。有了这套自绘素材才能真正解决。

切分方式沿用原脚本的「取最高行带」——本图最高行带 1180px 就是组件行，
其余三行是标题与中英文标注，实测成立。


---

## 第六张表：窗口控制按钮（`slice_window_controls_assets.py`）

产物在 `Assets/_Project/Resources/UI/window/`，6 个：

| 组 | 文件 | 说明 |
|---|---|---|
| 图案 3 | glyph_close / glyph_minimize / glyph_maximize | × − ＋，深红 / 橄榄 / 墨绿 |
| 本体 3 | btn_close_base / btn_minimize_base / btn_maximize_base | 红 / 黄 / 绿 实心圆，446px |

**组合方式**：本体当底图，图案叠在上面居中 —— 和工具栏按钮同一套 `Ui.ImagePlate`。

### 本表的差异

- **用 alpha 判前景**。源图是 RGBA 透明底，原脚本的 `extract_crisp_transparent`
  按「与纯白差」反解 alpha 与色值，对透明底的图会算出大片假前景。
  源图 alpha 已经准确，直接裁 RGBA 即可。
- **行带用实测索引**。原脚本标题识别要求高度 ≤50，本图标题行实测 71px，两个都漏检。

### 尺寸提示

素材是 2304 宽的表，圆形本体 446px。实际用在 42px 标题栏里应该缩到 **13~15px**，
此时图案只有 5~7px，`glyph_*` 缩到那个尺寸基本看不清——如果需要清晰图案，
要么把标题栏的窗口按钮做大，要么单独出一份小尺寸图案。


---

## 第七张表：右键菜单（`slice_context_menu_assets.py`）

产物在 `Assets/_Project/Resources/UI/menu/`，18 个：

| 组 | 文件 | 说明 |
|---|---|---|
| 图标 7 | icon_copy / paste / cut / delete / insert / submenu_arrow / deco_sparkles_pink | 74~95px |
| 文字 5 | label_copy / paste / cut / delete / insert | 93×50 |
| 高亮 2 | item_copy_active（带图标）/ item_active_bg（空底） | 590×113 |
| 分割 1 | menu_separator | 1274×12 虚线 |
| 容器 3 | context_menu_bg（描边）/ context_menu_shadow（纯阴影）/ context_menu_with_shadow（带阴影） | 297~328px |

**组合方式**：容器当底，`item_*` 铺在行上，`icon_*` + `label_*` 叠在行内。

### 本表的差异

- **用 alpha 判前景**：源图 RGBA 透明底，四角 RGB 是脏数据（实测偏灰）。
  原脚本按「与纯白差」反推 alpha，在这张图上会把大片透明区算成前景。
  实测字间隙 alpha 为纯 0，说明源 alpha 准确，直接裁即可。
- **不依赖 numpy/scipy**：原脚本用 `ndimage.label` 做连通域、`binary_fill_holes` 填洞。
  这里列分组用「列段 + 最大间隙」纯 Python 实现。
- **容器不做去底重建**：原脚本的 floodfill + 填洞是给「不透明白底」准备的，
  本图 alpha 本身正确，重建会破坏抗锯齿边缘。

### 一个易错点

文字行的**每个汉字都是一段连通域**（「复制」= 2 段），
所以列分组必须按「最大间隙」合并，不能按段数直接对应文件数：
本图文字行有 12 段，要合并成 5 个词。


---

## 第八张表：搜索栏（`slice_search_bar_assets.py`）

产物在 `Assets/_Project/Resources/UI/search/`，16 个：

| 组 | 文件 | 尺寸 |
|---|---|---|
| 图标 7 | icon_search / deco_divider_vertical / icon_prev / icon_next / icon_replace / icon_close / deco_sparkles_outline | 46~142px |
| 文字 2 | label_search_placeholder（想要娅娅帮忙找什么?）/ label_match_counter（0/0） | 580×65 / 88×52 |
| 按钮与输入框 4 | btn_square_cream / btn_square_pink / btn_pill_light / input_box_base | 143² / 142² / 188×116 / 1579×143 |
| 外框三态 3 | search_bar_outer_bg / search_bar_outer_shadow / search_bar_outer_with_shadow | 2166×135 / 2166×72 / 2189×150 |

### 本表的差异

- 同样**用 alpha 判前景**（RGBA 透明底，四角 RGB 是脏数据），不依赖 numpy/scipy
- **行带角色显式列出**：这张表有 4 个【】分区标题行 + 3 行中文说明文字，都要跳过。
  靠启发式容易误伤，直接按实测行带编号取

### 这张表独有的坑

**说明文字压在阴影上，按行切不开。**

「完整外框带阴影」那张：外框底边在 y=1588，投影一直淡出到 y=1636，
而说明文字「完整外框带阴影」从 y=1612 就开始——两者在垂直方向重叠。

试过两种过滤都失败：
1. 「只取横向铺满的行」——说明文字那几行同时含阴影，宽度照样够
2. 「右侧有描边才算」——能定位到 1614，但投影尾巴仍带着文字的顶边

最终按行号硬截到 1608（`hard_y1`），代价是丢掉了最后 28px 的极淡投影尾巴。
需要完整投影时叠 `search_bar_outer_shadow` 即可。


---

## 第九张表：去重素材（`slice_dedup_assets.py`）

产物在 `Assets/_Project/Resources/UI/base/`，44 个，是**全应用的基础素材集**：

| 组 | 数量 | 文件 |
|---|---|---|
| 图标 A | 14 | icon_settings / close / user / palette / edit / folder / info / swap / camera / tag / pen_nib / pencil，deco_sparkles_dark / pink |
| 图标 B | 15 | icon_image / typography_aa / minus / plus / lightning / sort_list / timer / book / indent / file / rocket / history / code_file / certificate / plugin |
| 角色 | 2 | avatar_chibi_circle（150²）/ char_chibi_bust（180×144） |
| 按钮本体 | 7 | btn_pink_sparkles / btn_pill_pink_xs·sm·md / btn_pill_gray_flat / btn_pill_magenta_active / btn_pill_cream_outlined |
| 分隔与容器 | 3 | panel_separator_dashed（1589×9）/ container_bar_slim（1590×142）/ container_bar_tall（1592×217） |
| 面板三联 | 3 | panel_header_bg / _shadow / _with_shadow（约 500×410） |

### 本表的差异

- 同样**用 alpha 判前景**（RGBA 透明底，四角 RGB 是脏数据），不依赖 numpy/scipy
- 图标 B 行有 18 个列段但要切成 15 个 —— 排序/计时/证书几个图标是多部件，
  段内间隙只有 2~5px，靠「最大间隙切分」自动合并

### 这张表的坑

**三联面板底部的三行说明文字与面板阴影连成一条带。**

「面板背景框 / 背景阴影 / 完整面板底盒带阴影」这三行文字就贴在面板下方，
行带检测把它们和面板合并成了一整条（y=1692–2152）。

之前的「只看整行跨度」在这里失效——三行文字横跨整个画面，跨度照样够。
改用**整行点亮像素比例**：面板行占 54%~86%，文字行只有 19%~36%，
按 45% 阈值切，面板止于 y=2106，文字全部排除。
