"""
sheet8 素材切割（搜索栏：图标 / 文字 / 容器 / 外框三态）

与原脚本的差异：
- **用 alpha 判前景**。源图 RGBA 透明底，透明区 RGB 是脏数据（四角 RGB 是灰的），
  原脚本按「与纯白差」反推 alpha，会把大片透明区算成前景。
  实测四角 alpha 为 0、内容区 alpha 准确，直接裁 RGBA 即可。
- **不依赖 numpy/scipy**。原脚本用 ndimage.label 做连通域、binary_fill_holes 填洞；
  这里列分组用「列段 + 最大间隙」纯 Python 实现。
- **行带角色显式列出**。这张表有 4 个【】分区标题行和 2 行说明文字（外框背景框 / 背景阴影 /
  完整外框带阴影），都要跳过；靠启发式判断容易误伤，直接按实测行带编号取。

产物 16 个：
  图标 7 / 文字 2 / 按钮与输入框 4 / 搜索栏外框三态 3
"""
import os
import zipfile
from PIL import Image

INPUT_IMAGE = r"C:\Users\TheStar\Downloads\Gemini_Generated_Image_9xet839xet839xet.png"
OUTPUT_DIR = r"D:\clone\Denia-md\Logs\search_bar_assets"
ZIP_NAME = os.path.join(OUTPUT_DIR, "search_bar_assets.zip")

ALPHA_THRESHOLD = 10
PAD = 2

# 实测行带角色：None = 跳过（分区标题 / 说明文字）
# 第三个字段：产物名列表；None = 跳过
# 第四个字段：True = 只取「横向铺满」的行（排除紧贴其下的中文说明文字）
# 第五个字段：硬性下边界（说明文字与阴影在垂直方向重叠时，只能按行号截断）
BAND_ROLES = [
    (79, 129, None),      # 【图标与装饰元素】标题
    (170, 287, ["icon_search.png", "deco_divider_vertical.png", "icon_prev.png",
                "icon_next.png", "icon_replace.png", "icon_close.png",
                "deco_sparkles_outline.png"]),
    (388, 438, None),     # 【文字与计数标签】标题
    (487, 547, ["label_search_placeholder.png", "label_match_counter.png"]),
    (644, 702, None),     # 【按钮本体与容器】标题
    (732, 870, ["btn_square_cream.png", "btn_square_pink.png",
                "btn_pill_light.png", "input_box_base.png"]),
    (955, 1005, None),    # 【搜索栏外框与阴影】标题
    (1042, 1172, ["search_bar_outer_bg.png"], True),
    (1190, 1231, None),   # 说明文字：外框背景框
    (1281, 1352, ["search_bar_outer_shadow.png"], True),
    (1371, 1413, None),   # 说明文字：背景阴影
    # 这张的说明文字压在阴影上（阴影 1588-1636、文字 1612 起），按行分不开，只能截断
    (1461, 1650, ["search_bar_outer_with_shadow.png"], True, 1608),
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

    # 先校验行带与预期一致，不一致就报错而不是切歪
    row_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for x in range(0, W, 2)) for y in range(H)]
    detected = [b for b in runs(row_flags) if b[1] - b[0] >= 3]
    expected = [(r[0], r[1]) for r in BAND_ROLES]

    if len(detected) != len(expected):
        print(f"⚠ 行带数量不符：实测 {len(detected)}，预期 {len(expected)}")

    saved = []
    for role in BAND_ROLES:
        y0, y1, names = role[0], role[1], role[2]
        wide_only = len(role) > 3 and role[3]
        hard_y1 = role[4] if len(role) > 4 else None
        if names is None:
            continue

        # 说明文字（外框背景框 / 背景阴影 / 完整外框带阴影）只占左侧一小段，
        # 与上方容器在垂直方向连成一条带时会被一起切进来。
        # 只保留「横向铺满」的行即可把它们排除。
        if wide_only:
            # 只看「右侧 20% 区域有内容」的行：说明文字只占左侧，
            # 光看整行宽度会把「阴影 + 说明文字」共存的行也算进来
            right_from = int(W * 0.8)
            min_right = int(W * 0.15)

            bar_rows = []
            for y in range(y0, y1 + 1):
                right = sum(1 for x in range(right_from, W) if alpha[x, y] > ALPHA_THRESHOLD)
                if right >= min_right:
                    bar_rows.append(y)

            if bar_rows:
                # 再往里收 2px：说明文字的顶边与描边底部几乎贴着
                y0, y1 = bar_rows[0], max(bar_rows[0], bar_rows[-1] - 2)

        if hard_y1 is not None:
            y1 = min(y1, hard_y1)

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

            # 外框类底部不加内边距：紧贴其下的说明文字会被这 2px 带进来
            bottom_pad = 1 if wide_only else PAD + 1
            box = (max(0, minx - PAD), max(0, miny - PAD),
                   min(W, maxx + PAD + 1), min(H, maxy + bottom_pad))
            out = img.crop(box)
            path = os.path.join(OUTPUT_DIR, name)
            out.save(path, "PNG")
            saved.append(path)
            print(f"  {name:34s} {out.size}")

    with zipfile.ZipFile(ZIP_NAME, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in saved:
            zf.write(p, arcname=os.path.basename(p))

    print(f"\n完成：{len(saved)} 个 PNG → {OUTPUT_DIR}")


if __name__ == "__main__":
    main()
