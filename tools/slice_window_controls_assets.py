"""
sheet6 素材切割（窗口控制按钮：关闭 / 最小化 / 最大化的图案与圆形本体）

与原脚本的差异：
- **用 alpha 通道判前景**。源图是 RGBA 透明底，透明区 RGB 是脏数据，
  原脚本按「与纯白的色差」反推 alpha 会算出大片假前景。
  源图 alpha 已经准确，直接裁 RGBA 即可，`extract_crisp_transparent` 那套反解也不需要。
- **行带用实测索引**。原脚本的标题识别要求高度 ≤50，本图标题行实测 71px，两个都漏检。
  写死 2 个素材行带，并校验每行组数。
"""
import os
import zipfile
from PIL import Image

INPUT_IMAGE = r"C:\Users\TheStar\Downloads\Gemini_Generated_Image_c8diwmc8diwmc8di.png"
OUTPUT_DIR = r"D:\clone\Denia-md\Logs\window_controls_assets"
ZIP_NAME = os.path.join(OUTPUT_DIR, "window_controls_assets.zip")

ALPHA_THRESHOLD = 10
PAD = 2

# 实测的 2 个素材行带（已排除两行标题）
BANDS = [
    (446, 662),     # 按钮内部图案：× − +
    (1139, 1582),   # 按钮本体：红 / 黄 / 绿 圆形
]

NAMES = [
    ["glyph_close.png", "glyph_minimize.png", "glyph_maximize.png"],
    ["btn_close_base.png", "btn_minimize_base.png", "btn_maximize_base.png"],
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

        # 按最大的 N-1 个间隙切分
        gaps = sorted(((segs[i + 1][0] - segs[i][1] - 1, i) for i in range(len(segs) - 1)),
                      key=lambda g: g[0], reverse=True)
        split_indices = sorted(g[1] for g in gaps[:len(names) - 1])

        groups, start_idx = [], 0
        for sp in split_indices:
            groups.append((segs[start_idx][0], segs[sp][1]))
            start_idx = sp + 1
        groups.append((segs[start_idx][0], segs[-1][1]))

        print(f"行 {row_idx} y={y0}-{y1}: {len(groups)} 组（预期 {len(names)}）")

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
            print(f"  {name:24s} {out.size}")

    with zipfile.ZipFile(ZIP_NAME, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in saved:
            zf.write(p, arcname=os.path.basename(p))

    print(f"\n完成：{len(saved)} 个 PNG → {OUTPUT_DIR}")


if __name__ == "__main__":
    main()
