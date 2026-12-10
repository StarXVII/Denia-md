"""
sheet4 素材切割（「我的」面板：头像 / 设置与收起图标 / 文字 / 按钮 / 面板容器）

与原脚本的差异：
1. **用 alpha 通道判前景**。sheet4 是 RGBA 透明底，透明区 RGB 是脏数据，
   原脚本按「与纯白的色差」算 alpha 会把背景判成前景。
2. **行带用实测索引**。原脚本假设「主文字行」与「版本号行」是两个独立行带，
   但实测它们粘在一起（681-756），且版本号与其它标签纵向重叠（标签 698-737、
   版本 730-756）——按行切不开。改为：按列分组后，**每列取最高的文字块当标签，
   剩下的块当版本号**，不写死行号。
3. 保留原脚本的 `split_by_largest_gaps`（按最大 N-1 个间隙切分）。
"""
import os
import zipfile
from PIL import Image

INPUT_IMAGE = r"C:\Users\TheStar\Downloads\sheet4.png"
OUTPUT_DIR = r"D:\clone\Denia-md\Logs\my_panel_assets"
ZIP_NAME = os.path.join(OUTPUT_DIR, "my_panel_assets.zip")

ALPHA_THRESHOLD = 10
# 不加内边距：面板行下方紧贴说明文字，补 2px 会把标注顶端裁进来
PAD = 0

NAMES_ICONS = ["avatar_my_circle.png", "icon_settings.png", "icon_collapse.png"]
NAMES_LABELS = ["label_my.png", "label_username.png", "label_settings.png", "label_collapse_window.png"]
NAMES_BUTTONS = ["btn_settings_bg.png", "btn_collapse_bg.png", "btn_settings_full.png", "btn_collapse_full.png"]
NAMES_PANELS = ["panel_my_empty.png", "panel_my_with_shadow.png", "panel_my_reference.png"]

# 实测行带
BAND_ICONS = (272, 480)
BAND_TEXT = (681, 756)     # 文字 + 版本号混在一起
BAND_BUTTONS = (900, 977)
# 下边界收在 1608：原图 1610 之后是「面板底盒带阴影」那行说明文字，
# 收到 1641 会把标注一起裁进素材
BAND_PANELS = (1172, 1600)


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


def column_groups(alpha, y0, y1, width, expected):
    """按最大的 (expected-1) 个水平间隙切分列"""
    col_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for y in range(y0, y1 + 1)) for x in range(width)]
    segs = runs(col_flags)
    if not segs:
        return []
    if expected <= 1 or len(segs) <= 1:
        return [(segs[0][0], segs[-1][1])]

    gaps = sorted(((segs[i + 1][0] - segs[i][1] - 1, i) for i in range(len(segs) - 1)),
                  key=lambda g: g[0], reverse=True)
    split_indices = sorted(g[1] for g in gaps[:expected - 1])

    groups, start_idx = [], 0
    for sp in split_indices:
        groups.append((segs[start_idx][0], segs[sp][1]))
        start_idx = sp + 1
    groups.append((segs[start_idx][0], segs[-1][1]))
    return groups


def bbox(alpha, x0, x1, y0, y1, width, height):
    minx, maxx, miny, maxy = width, -1, height, -1
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            if alpha[x, y] > ALPHA_THRESHOLD:
                if x < minx: minx = x
                if x > maxx: maxx = x
                if y < miny: miny = y
                if y > maxy: maxy = y
    if maxx < 0:
        return None
    return (max(0, minx - PAD), max(0, miny - PAD),
            min(width, maxx + PAD + 1), min(height, maxy + PAD + 1))


def main():
    os.makedirs(OUTPUT_DIR, exist_ok=True)

    img = Image.open(INPUT_IMAGE).convert("RGBA")
    W, H = img.size
    alpha = img.getchannel("A").load()
    print(f"素材表 {W}x{H}")

    saved = []

    def save(name, box):
        if box is None:
            print(f"  ⚠️ {name} 无内容，跳过")
            return
        out = img.crop(box)
        path = os.path.join(OUTPUT_DIR, name)
        out.save(path, "PNG")
        saved.append(path)
        print(f"  {name:30s} {out.size}")

    # ---- 行 0：头像 / 设置 / 收起 ----
    print("图标行")
    for name, (gx0, gx1) in zip(NAMES_ICONS,
                                column_groups(alpha, *BAND_ICONS, W, len(NAMES_ICONS))):
        save(name, bbox(alpha, gx0, gx1, BAND_ICONS[0], BAND_ICONS[1], W, H))

    # ---- 行 1/2：文字与版本号 ----
    # 每列取「最高的文字块」当标签，其余块合并成版本号
    print("文字行 / 版本行")
    text_y0, text_y1 = BAND_TEXT
    label_boxes, extra_blocks = [], []
    for gx0, gx1 in column_groups(alpha, text_y0, text_y1, W, len(NAMES_LABELS)):
        rows = [any(alpha[x, y] > ALPHA_THRESHOLD for x in range(gx0, gx1 + 1))
                for y in range(text_y0, text_y1 + 1)]
        blocks = [(text_y0 + b0, text_y0 + b1) for b0, b1 in runs(rows)]
        if not blocks:
            label_boxes.append(None)
            continue

        tallest = max(blocks, key=lambda b: b[1] - b[0])
        label_boxes.append(bbox(alpha, gx0, gx1, tallest[0], tallest[1], W, H))

        for b in blocks:
            if b != tallest:
                extra_blocks.append((gx0, gx1, b[0], b[1]))

    for name, box in zip(NAMES_LABELS, label_boxes):
        save(name, box)

    if extra_blocks:
        vx0 = min(b[0] for b in extra_blocks)
        vx1 = max(b[1] for b in extra_blocks)
        vy0 = min(b[2] for b in extra_blocks)
        vy1 = max(b[3] for b in extra_blocks)
        save("label_version.png", bbox(alpha, vx0, vx1, vy0, vy1, W, H))
    else:
        print("  ⚠️ 没找到版本号块")

    # ---- 行 3：按钮 ----
    print("按钮行")
    for name, (gx0, gx1) in zip(NAMES_BUTTONS,
                                column_groups(alpha, *BAND_BUTTONS, W, len(NAMES_BUTTONS))):
        save(name, bbox(alpha, gx0, gx1, BAND_BUTTONS[0], BAND_BUTTONS[1], W, H))

    # ---- 行 4：面板容器 ----
    print("面板行")
    for name, (gx0, gx1) in zip(NAMES_PANELS,
                                column_groups(alpha, *BAND_PANELS, W, len(NAMES_PANELS))):
        save(name, bbox(alpha, gx0, gx1, BAND_PANELS[0], BAND_PANELS[1], W, H))

    with zipfile.ZipFile(ZIP_NAME, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in saved:
            zf.write(p, arcname=os.path.basename(p))

    print(f"\n完成：{len(saved)} 个 PNG → {OUTPUT_DIR}")


if __name__ == "__main__":
    main()
