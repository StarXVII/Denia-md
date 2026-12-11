"""
sheet7 素材切割（右键菜单：图标 / 文字 / 高亮条 / 虚线 / 容器三态）

与原脚本的差异：
- **用 alpha 判前景**。源图是 RGBA 透明底，透明区 RGB 是脏数据（实测四角 RGB 是灰的）。
  原脚本按「与纯白的色差」反推 alpha，在这张图上会把大片透明区算成前景；
  源图 alpha 已经准确，直接裁 RGBA 即可，`extract_cutout` 那套反解也不需要。
- **不依赖 numpy/scipy**。原脚本用 ndimage.label 做连通域、binary_fill_holes 填洞；
  这里列分组用「列段 + 最大间隙」纯 Python 实现，容器三态直接保留原始 alpha。
- **容器不做去底重建**。原脚本的 floodfill + 填洞是为「不透明白底」准备的；
  本图 alpha 本身就是正确的，重建反而会破坏抗锯齿边缘。
"""
import os
import zipfile
from PIL import Image

INPUT_IMAGE = r"C:\Users\TheStar\Downloads\Gemini_Generated_Image_kxv1azkxv1azkxv1.png"
OUTPUT_DIR = r"D:\clone\Denia-md\Logs\context_menu_assets"
ZIP_NAME = os.path.join(OUTPUT_DIR, "context_menu_assets.zip")

ALPHA_THRESHOLD = 10
PAD = 2

# 实测的 5 个素材行带
BANDS = [
    (192, 285),     # 图标：复制 / 粘贴 / 剪切 / 删除 / 插入 / 子菜单箭头 / 粉色星芒
    (463, 508),     # 文字：复制 / 粘贴 / 剪切 / 删除 / 插入
    (687, 795),     # 高亮条：带图标的 / 空的
    (960, 967),     # 虚线分割线（整行一条）
    (1131, 1584),   # 容器：描边 / 纯阴影 / 带阴影
]

NAMES = [
    ["icon_copy.png", "icon_paste.png", "icon_cut.png", "icon_delete.png",
     "icon_insert.png", "icon_submenu_arrow.png", "deco_sparkles_pink.png"],
    ["label_copy.png", "label_paste.png", "label_cut.png", "label_delete.png", "label_insert.png"],
    ["item_copy_active.png", "item_active_bg.png"],
    ["menu_separator.png"],
    ["context_menu_bg.png", "context_menu_shadow.png", "context_menu_with_shadow.png"],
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

        col_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for y in range(y0, y1 + 1)) for x in range(W)]
        segs = runs(col_flags)
        if not segs:
            print(f"行 {row_idx}: 空行，跳过")
            continue

        # 按最大的 N-1 个间隙切分（文字行每个汉字是一段，靠间隙合并成词）
        if len(names) == 1 or len(segs) == 1:
            groups = [(segs[0][0], segs[-1][1])]
        else:
            gaps = sorted(((segs[i + 1][0] - segs[i][1] - 1, i) for i in range(len(segs) - 1)),
                          key=lambda g: g[0], reverse=True)
            split_indices = sorted(g[1] for g in gaps[:len(names) - 1])

            groups, start_idx = [], 0
            for sp in split_indices:
                groups.append((segs[start_idx][0], segs[sp][1]))
                start_idx = sp + 1
            groups.append((segs[start_idx][0], segs[-1][1]))

        print(f"行 {row_idx} y={y0}-{y1}: 列段 {len(segs)} → {len(groups)} 组（预期 {len(names)}）")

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
            print(f"  {name:28s} {out.size}")

    with zipfile.ZipFile(ZIP_NAME, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in saved:
            zf.write(p, arcname=os.path.basename(p))

    print(f"\n完成：{len(saved)} 个 PNG → {OUTPUT_DIR}")


if __name__ == "__main__":
    main()
