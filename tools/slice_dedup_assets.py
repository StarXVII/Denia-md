"""
sheet9 素材切割（去重后的图标 / 按钮本体 / 面板容器）

与原脚本的差异：
- **用 alpha 判前景**。源图 RGBA 透明底，透明区 RGB 是脏数据（四角是灰的），
  原脚本按「与纯白差」反推 alpha，会把大片透明区算成前景。
- **不依赖 numpy/scipy**。列分组用「列段 + 最大间隙」纯 Python 实现。
- **行带角色显式列出**。这张表有 3 个【】分区标题行和 3 行中文说明文字，都要跳过。

产物 44 个：
  图标 14 + 15，角色 2，按钮 7，虚线 1，容器 2，面板 3
"""
import os
import zipfile
from PIL import Image

INPUT_IMAGE = r"C:\Users\TheStar\Downloads\Gemini_Generated_Image_12objq12objq12ob.png"
OUTPUT_DIR = r"D:\clone\Denia-md\Logs\dedup_assets"
ZIP_NAME = os.path.join(OUTPUT_DIR, "dedup_assets.zip")

ALPHA_THRESHOLD = 10
PAD = 2

ICONS_A = [
    "icon_settings.png", "icon_close.png", "icon_user.png",
    "icon_palette.png", "icon_edit.png", "icon_folder.png",
    "icon_info.png", "icon_swap.png", "icon_camera.png",
    "icon_tag.png", "icon_pen_nib.png", "icon_pencil.png",
    "deco_sparkles_dark.png", "deco_sparkles_pink.png",
]

ICONS_B = [
    "icon_image.png", "icon_typography_aa.png", "icon_minus.png",
    "icon_plus.png", "icon_lightning.png", "icon_sort_list.png",
    "icon_timer.png", "icon_book.png", "icon_indent.png",
    "icon_file.png", "icon_rocket.png", "icon_history.png",
    "icon_code_file.png", "icon_certificate.png", "icon_plugin.png",
]

CHARS = ["avatar_chibi_circle.png", "char_chibi_bust.png"]

BUTTONS = [
    "btn_pink_sparkles.png", "btn_pill_pink_xs.png",
    "btn_pill_pink_sm.png", "btn_pill_pink_md.png",
    "btn_pill_gray_flat.png", "btn_pill_magenta_active.png",
    "btn_pill_cream_outlined.png",
]

PANELS = [
    "panel_header_bg.png",
    "panel_header_shadow.png",
    "panel_header_with_shadow.png",
]

# (y0, y1, 产物名列表, 只取「整行大部分有内容」的行)
BAND_ROLES = [
    (156, 205, None, False),                       # 【去重图标与装饰素材】
    (270, 334, ICONS_A, False),
    (394, 460, ICONS_B, False),
    (510, 655, CHARS, False),
    (777, 827, None, False),                       # 【去重按钮本体】
    (876, 984, BUTTONS, False),
    (1097, 1147, None, False),                     # 【去重面板与卡片容器】
    (1197, 1201, ["panel_separator_dashed.png"], False),
    (1257, 1394, ["container_bar_slim.png"], False),
    (1424, 1636, ["container_bar_tall.png"], False),
    # 三联面板：底部三行说明文字（面板背景框 / 背景阴影 / 完整面板底盒带阴影）
    # 与面板阴影连成一条带，只能按「整行点亮比例」把它们切掉
    (1692, 2152, PANELS, True),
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


def group_columns(segs, expected):
    """按最大间隙把列段合并成 expected 组。"""
    if expected <= 1 or len(segs) <= 1:
        return [(segs[0][0], segs[-1][1])]

    gaps = sorted(((segs[i + 1][0] - segs[i][1] - 1, i) for i in range(len(segs) - 1)),
                  key=lambda g: g[0], reverse=True)
    splits = sorted(g[1] for g in gaps[:expected - 1])

    groups, start_idx = [], 0
    for sp in splits:
        groups.append((segs[start_idx][0], segs[sp][1]))
        start_idx = sp + 1
    groups.append((segs[start_idx][0], segs[-1][1]))
    return groups


def main():
    os.makedirs(OUTPUT_DIR, exist_ok=True)

    img = Image.open(INPUT_IMAGE).convert("RGBA")
    W, H = img.size
    alpha = img.getchannel("A").load()
    print(f"素材表 {W}x{H}")

    row_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for x in range(0, W, 2)) for y in range(H)]
    detected = [b for b in runs(row_flags) if b[1] - b[0] >= 2]
    expected = [(r[0], r[1]) for r in BAND_ROLES]
    if len(detected) != len(expected):
        print(f"⚠ 行带数量不符：实测 {len(detected)}，预期 {len(expected)}")

    saved = []
    for role in BAND_ROLES:
        y0, y1, names, dense_only = role
        if names is None:
            continue

        if dense_only:
            # 说明文字只占几小段，整行点亮像素数远低于面板本身
            keep = []
            for y in range(y0, y1 + 1):
                lit = sum(1 for x in range(0, W, 2) if alpha[x, y] > ALPHA_THRESHOLD)
                if lit >= (W // 2) * 0.45:
                    keep.append(y)
            if keep:
                y0, y1 = keep[0], keep[-1]

        col_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for y in range(y0, y1 + 1)) for x in range(W)]
        segs = runs(col_flags)
        if not segs:
            print(f"y={y0}: 空行，跳过")
            continue

        groups = group_columns(segs, len(names))
        print(f"y={y0}-{y1}: 列段 {len(segs)} → {len(groups)} 组（预期 {len(names)}）")

        for name, (gx0, gx1) in zip(names, groups):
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
            out = img.crop(box)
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
