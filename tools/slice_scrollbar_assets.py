"""
sheet5 素材切割（垂直滚动条：滑块 / 轨道 / 分割线 / 组合参考）

与原脚本的差异：
- **用 alpha 通道判前景**。sheet5 是 RGBA 透明底，透明区 RGB 是脏数据，
  原脚本按「与纯白的色差」+ 漫水填充处理，既多余又会把浅灰轨道（RGB≈233）判成背景。
  源图 alpha 已经准确，直接裁 RGBA 即可。
- 行带沿用原脚本的「取最高的一行」启发式：本图最高行带就是组件行（1180px），
  其余三行是标题与中英文标注，实测成立。
"""
import os
import zipfile
from PIL import Image

INPUT_IMAGE = r"C:\Users\TheStar\Downloads\sheet5.png"
OUTPUT_DIR = r"D:\clone\Denia-md\Logs\scrollbar_assets"
ZIP_NAME = os.path.join(OUTPUT_DIR, "scrollbar_assets.zip")

ALPHA_THRESHOLD = 10
PAD = 2

ITEM_NAMES = [
    "scrollbar_thumb.png",
    "scrollbar_track.png",
    "scrollbar_divider.png",
    "scrollbar_assembled.png",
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

    # 行带：取最高的一行（组件行），跳过标题与标注行
    row_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for x in range(W)) for y in range(H)]
    bands = runs(row_flags)
    y0, y1 = max(bands, key=lambda b: b[1] - b[0])
    print(f"组件行带 y={y0}-{y1}（共 {len(bands)} 个行带）")

    # 按最大的 3 个间隙切成 4 组
    col_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for y in range(y0, y1 + 1)) for x in range(W)]
    segs = runs(col_flags)
    gaps = sorted(((segs[i + 1][0] - segs[i][1] - 1, i) for i in range(len(segs) - 1)),
                  key=lambda g: g[0], reverse=True)
    split_indices = sorted(g[1] for g in gaps[:len(ITEM_NAMES) - 1])

    groups, start_idx = [], 0
    for sp in split_indices:
        groups.append((segs[start_idx][0], segs[sp][1]))
        start_idx = sp + 1
    groups.append((segs[start_idx][0], segs[-1][1]))
    print(f"切出 {len(groups)} 组")

    saved = []
    for name, (gx0, gx1) in zip(ITEM_NAMES, groups):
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
        print(f"  {name:26s} {out.size}")

    with zipfile.ZipFile(ZIP_NAME, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in saved:
            zf.write(p, arcname=os.path.basename(p))

    print(f"\n完成：{len(saved)} 个 PNG → {OUTPUT_DIR}")


if __name__ == "__main__":
    main()
