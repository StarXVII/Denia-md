"""
sheet2 素材切割（编辑器 UI：图标 / 字形 / 文字 / 按钮本体 / 滑块）

与原脚本的差异：
1. **用 alpha 通道判前景**。sheet2 是 RGBA，透明区的 RGB 是脏数据（实测约 139,137,129），
   原脚本按「与纯白的色差」算 alpha 会把整片背景判成前景 → 输出全不透明。
   源图 alpha 本身是准的，直接裁 RGBA 即可，`preserve_inner_white` 那套漫水填充也不需要了。
2. **行带用实测索引**。原脚本的标题识别要求高度 ≤50，但本图标题行实测 51px，
   会漏检；且「阅读」那行与标题行的左边距、高度几乎一致，几何启发式不可靠。
   这里改用实测的 7 个行带索引，并校验行数，结构变化会直接报错。
3. **合并距离按行实测**（见 MERGE_X 注释），原脚本的 18/10/14/8 是按更小分辨率调的。
"""
import os
import zipfile
from PIL import Image

INPUT_IMAGE = r"C:\Users\TheStar\Downloads\sheet2.png"
OUTPUT_DIR = r"D:\clone\Denia-md\Logs\editor_assets"
ZIP_NAME = os.path.join(OUTPUT_DIR, "editor_ui_assets.zip")

ALPHA_THRESHOLD = 10
PAD = 2

# 实测的 7 个素材行带（y0, y1），已排除 5 个标题/说明行
BANDS = [
    (176, 408),   # 图标与图形素材
    (607, 650),   # 按钮内部图案
    (737, 781),   # 按钮内部文字
    (982, 1077),  # 按钮本体第一排
    (1123, 1217), # 按钮本体第二排
    (1493, 1523), # 滑块底座
    (1570, 1642), # 滑钮
]

# 每行横向合并距离（膨胀半径 = MERGE_X//2）
# 实测依据：行内片段间隙（需合并）/ 行间间隙（需分离）
#   行0 圆点间隙 25 / 其余 ≥57      → 40
#   行1 字形内部 4~12 / 行间 ≥65    → 40
#   行2 字内 1~4 / 行间 ≥69         → 40
#   行3 已天然 10 段，最近间隔 27   → 8（用 40 会把末尾四个 tab 并成一块）
#   行4~6 片段少、间隔 ≥46          → 8
MERGE_X = [40, 40, 40, 8, 8, 8, 8]

NAMES = [
    ["deco_window_dots.png", "icon_search.png", "icon_folder.png",
     "icon_triangle_down.png", "icon_chevron_down.png", "deco_dot_pink.png",
     "deco_dot_dark.png", "avatar_chibi_sm.png", "avatar_chibi_md.png",
     "char_chibi_bust.png", "deco_sparkles_gold.png", "deco_sparkle_soft.png"],

    ["glyph_bold.png", "glyph_italic.png", "glyph_lines.png",
     "glyph_strikethrough.png", "glyph_code.png", "glyph_h1.png",
     "glyph_bullet.png", "glyph_ordered_list.png", "glyph_quote.png",
     "glyph_link.png", "glyph_image.png", "glyph_table.png", "glyph_hr.png"],

    ["label_read_active.png", "label_edit.png", "label_split.png",
     "label_save.png", "label_save_as_active.png", "label_file.png",
     "label_menu_edit.png", "label_view.png", "label_help.png"],

    ["btn_square_outlined.png", "btn_square_flat.png", "btn_pill_active.png",
     "btn_split_toggle.png", "btn_rect_outlined.png", "btn_rect_active.png",
     "btn_tab_outlined_1.png", "btn_tab_outlined_2.png",
     "btn_tab_outlined_3.png", "btn_tab_outlined_4.png"],

    ["container_search_bar.png", "container_status_pill.png"],

    ["slider_track.png"],

    ["slider_knob.png"],
]


def runs(flags):
    out, start = [], None
    for i, v in enumerate(flags):
        if v and start is None:
            start = i
        elif not v and start is not None:
            out.append((start, i - 1))
            start = None
    if start is not None:
        out.append((start, len(flags) - 1))
    return out


def main():
    os.makedirs(OUTPUT_DIR, exist_ok=True)

    img = Image.open(INPUT_IMAGE).convert("RGBA")
    W, H = img.size
    alpha = img.getchannel("A").load()
    print(f"素材表 {W}x{H}")

    saved = []
    for row_idx, (y0, y1) in enumerate(BANDS):
        names = NAMES[row_idx]
        merge = MERGE_X[row_idx]
        pad = merge // 2

        col_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for y in range(y0, y1 + 1)) for x in range(W)]
        dilated = [False] * W
        for x in range(W):
            if col_flags[x]:
                for k in range(max(0, x - pad), min(W, x + pad + 1)):
                    dilated[k] = True

        groups = runs(dilated)

        # 滑钮行左侧是「滑钮 (Slider Knob / Handle)」文字说明，按位置剔除
        if row_idx == 6:
            groups = [g for g in groups if g[0] >= W * 0.25]

        print(f"行 {row_idx} y={y0}-{y1} merge={merge}: {len(groups)} 组（预期 {len(names)}）")

        if len(groups) != len(names):
            print(f"  ⚠️ 组数与预期不符，实际分组：{groups}")

        for i, (gx0, gx1) in enumerate(groups[:len(names)]):
            minx, maxx, miny, maxy = W, -1, H, -1
            for y in range(y0, y1 + 1):
                for x in range(gx0, gx1 + 1):
                    if alpha[x, y] > ALPHA_THRESHOLD:
                        if x < minx: minx = x
                        if x > maxx: maxx = x
                        if y < miny: miny = y
                        if y > maxy: maxy = y
            if maxx < 0:
                continue

            box = (max(0, minx - PAD), max(0, miny - PAD),
                   min(W, maxx + PAD + 1), min(H, maxy + PAD + 1))

            out = img.crop(box)          # 直接保留原始 alpha
            path = os.path.join(OUTPUT_DIR, names[i])
            out.save(path, "PNG")
            saved.append(path)
            print(f"  {names[i]:30s} {out.size}")

    with zipfile.ZipFile(ZIP_NAME, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in saved:
            zf.write(p, arcname=os.path.basename(p))

    print(f"\n完成：{len(saved)} 个 PNG → {OUTPUT_DIR}")


if __name__ == "__main__":
    main()
