"""
sheet3 素材切割（菜单图标 / 菜单文字 / 高亮菜单项 / 菜单底盒）

与原脚本的差异：
1. **用 alpha 通道判前景**。sheet3 是 RGBA 透明底，透明区的 RGB 是脏数据，
   原脚本按「与纯白的色差」算 alpha 会把整片背景判成前景。
   源图 alpha 本身准确，直接裁 RGBA 即可，`preserve_inner` 那套漫水填充也不需要。
2. **行带用实测索引**。原脚本标题识别要求高度 ≤50，本图四个标题行实测 51~58px，会全部漏检。
   这里写死 5 个素材行带区间。
3. 保留原脚本的 `split_by_largest_gaps` 思路（按最大的 N-1 个间隙切分），
   它比「固定膨胀距离」更稳：文字里的空格、括号、1px 阴影碎片都不会被误拆。
"""
import os
import zipfile
from PIL import Image

INPUT_IMAGE = r"C:\Users\TheStar\Downloads\sheet3.png"
OUTPUT_DIR = r"D:\clone\Denia-md\Logs\menu3_assets"
ZIP_NAME = os.path.join(OUTPUT_DIR, "menu3_assets.zip")

ALPHA_THRESHOLD = 10
PAD = 2

# 实测的 5 个素材行带（已排除 4 个标题行与 1 行分组副标题）
BANDS = [
    (178, 254),    # 菜单图标与装饰元素
    (444, 489),    # 菜单文字第一行
    (549, 591),    # 菜单文字第二行（关于 Denia-md）
    (768, 876),    # 高亮菜单项样式
    (1139, 1556),  # 菜单背景框与阴影（3 项 + 单项，共 6 个）
]

NAMES = [
    ["icon_undo.png", "icon_redo.png", "icon_search.png",
     "icon_sidebar_left.png", "icon_sidebar_right.png",
     "icon_palette.png", "icon_info.png", "deco_sparkles_pink.png"],

    ["label_undo.png", "label_redo.png", "label_find.png",
     "label_toggle_left.png", "label_toggle_right.png",
     "label_switch_theme.png"],

    ["label_about_denia_md.png"],

    ["item_undo_active.png", "item_toggle_left_active.png",
     "item_about_active.png", "item_active_bg.png"],

    ["menu_box_3item_bg.png", "menu_box_3item_shadow.png", "menu_box_3item_with_shadow.png",
     "menu_box_1item_bg.png", "menu_box_1item_shadow.png", "menu_box_1item_with_shadow.png"],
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


def split_by_largest_gaps(alpha, y0, y1, width, expected):
    """按最大的 (expected-1) 个水平间隙切分，避免文字里的空格/括号被拆散"""
    col_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for y in range(y0, y1 + 1)) for x in range(width)]
    segs = runs(col_flags)
    if not segs:
        return []

    if expected <= 1 or len(segs) <= 1:
        groups = [(segs[0][0], segs[-1][1])]
    else:
        gaps = sorted(((segs[i + 1][0] - segs[i][1] - 1, i) for i in range(len(segs) - 1)),
                      key=lambda g: g[0], reverse=True)
        split_indices = sorted(g[1] for g in gaps[:expected - 1])

        groups, start_idx = [], 0
        for sp in split_indices:
            groups.append((segs[start_idx][0], segs[sp][1]))
            start_idx = sp + 1
        groups.append((segs[start_idx][0], segs[-1][1]))

    boxes = []
    for gx0, gx1 in groups:
        minx, maxx, miny, maxy = width, -1, y1, -1
        for y in range(y0, y1 + 1):
            for x in range(gx0, gx1 + 1):
                if alpha[x, y] > ALPHA_THRESHOLD:
                    if x < minx: minx = x
                    if x > maxx: maxx = x
                    if y < miny: miny = y
                    if y > maxy: maxy = y
        if maxx < 0:
            continue
        boxes.append((max(0, minx - PAD), max(0, miny - PAD), maxx + PAD + 1, maxy + PAD + 1))
    return boxes


def main():
    os.makedirs(OUTPUT_DIR, exist_ok=True)

    img = Image.open(INPUT_IMAGE).convert("RGBA")
    W, H = img.size
    alpha = img.getchannel("A").load()
    print(f"素材表 {W}x{H}")

    saved = []
    for row_idx, (y0, y1) in enumerate(BANDS):
        names = NAMES[row_idx]
        boxes = split_by_largest_gaps(alpha, y0, y1, W, len(names))
        print(f"行 {row_idx} y={y0}-{y1}: {len(boxes)} 组（预期 {len(names)}）")

        if len(boxes) != len(names):
            print(f"  ⚠️ 组数与预期不符")

        for name, box in zip(names, boxes):
            out = img.crop((box[0], box[1], min(W, box[2]), min(H, box[3])))
            path = os.path.join(OUTPUT_DIR, name)
            out.save(path, "PNG")
            saved.append(path)
            print(f"  {name:32s} {out.size}")

    with zipfile.ZipFile(ZIP_NAME, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in saved:
            zf.write(p, arcname=os.path.basename(p))

    print(f"\n完成：{len(saved)} 个 PNG → {OUTPUT_DIR}")


if __name__ == "__main__":
    main()
