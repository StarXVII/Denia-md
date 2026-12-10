"""
菜单素材切割（适配用户提供的 RGBA 素材表）

与原脚本的差异（都是有依据的改进）：
1. **不再做「去白底」**：源图是带正确 alpha 的 RGBA（3.05M 透明像素），
   直接用 alpha 通道做前景判定，比按白色差推算 alpha 更保真
   （粉色渐变、柔和阴影都不会被吃掉）。
2. **行带识别改用「标题/素材交替」规则**：实测 10 个行带严格是
   标题,素材,标题,素材… 交替；标题行与「文字与标识」行的高度/左边距几乎一样，
   任何几何启发式都会误判，交替规律才是唯一可靠依据。
3. **合并距离统一 40**：实测行内片段间隙 ≤23px（文件▾、省略号、三色圆点），
   行间间隙 ≥60px，40 正好落在两者中间，无需按行调参。
"""
import os
import zipfile
from PIL import Image

INPUT_IMAGE = r"C:\Users\TheStar\Downloads\Gemini_Generated_Image_1zo9id1zo9id1zo9.png"
OUTPUT_DIR = r"D:\clone\Denia-md\Logs\menu_assets"
ZIP_NAME = os.path.join(OUTPUT_DIR, "menu_ui_assets.zip")

ALPHA_THRESHOLD = 10
MERGE_X = 40          # 横向合并距离：行内 ≤23 合并，行间 ≥60 分离
PAD = 2

ROW_NAMES = [
    ["icon_folder.png", "icon_sparkles.png", "icon_save.png",
     "icon_save_as.png", "icon_reload.png", "icon_exit.png",
     "icon_arrow_down.png", "deco_window_dots.png"],
    ["label_file.png", "label_open.png", "label_save.png",
     "label_save_as.png", "label_reload.png", "label_exit.png"],
    ["btn_file_pressed.png", "btn_pressed_bg.png",
     "item_open_hover.png", "item_hover_bg.png"],
    ["menu_separator.png"],
    ["menu_container_bg.png", "menu_shadow.png", "menu_container_with_shadow.png"],
]

# 容器行（ROW_NAMES 第 5 行）的素材正下方紧贴素材表的说明文字（「菜单背景框」等），
# 中间没有透明间隙：阴影的柔和下沿一直淡到文字笔画里，纯靠 alpha 分不开。
# 实测文字从 y=1613 开始；裁切框还会再往下带 PAD+1 行，所以上限取 1610。
ROW_Y1_CAP = {4: 1610}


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

    # ---- 行带：alpha 有内容的连续行 ----
    row_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for x in range(W)) for y in range(H)]
    bands = runs(row_flags)
    print(f"检出 {len(bands)} 个行带")

    # 标题/素材交替 → 取奇数位
    asset_bands = bands[1::2]
    if len(asset_bands) != 5:
        raise SystemExit(f"行带数量异常：素材行 {len(asset_bands)} 个（预期 5）。请检查素材表结构。")

    asset_bands = [
        (y0, min(y1, ROW_Y1_CAP[idx])) if idx in ROW_Y1_CAP else (y0, y1)
        for idx, (y0, y1) in enumerate(asset_bands)
    ]

    saved = []
    for row_idx, (y0, y1) in enumerate(asset_bands):
        names = ROW_NAMES[row_idx]

        # ---- 列片段：先按 alpha 标记列，再横向膨胀 MERGE_X//2 ----
        col_flags = [any(alpha[x, y] > ALPHA_THRESHOLD for y in range(y0, y1 + 1)) for x in range(W)]
        pad = MERGE_X // 2
        dilated = [False] * W
        for x in range(W):
            if col_flags[x]:
                for k in range(max(0, x - pad), min(W, x + pad + 1)):
                    dilated[k] = True

        groups = runs(dilated)
        print(f"行 {row_idx} y={y0}-{y1}: {len(groups)} 组（预期 {len(names)}）")

        for i, (gx0, gx1) in enumerate(groups[:len(names)]):
            # 组内取精确 alpha 包围盒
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

            # 直接裁 RGBA，保留原始 alpha
            out = img.crop(box)
            path = os.path.join(OUTPUT_DIR, names[i])
            out.save(path, "PNG")
            saved.append(path)
            print(f"  {names[i]:30s} {out.size}")

    with zipfile.ZipFile(ZIP_NAME, "w", zipfile.ZIP_DEFLATED) as zf:
        for p in saved:
            zf.write(p, arcname=os.path.basename(p))

    print(f"\n完成：{len(saved)} 个 PNG → {OUTPUT_DIR}")
    print(f"打包：{ZIP_NAME}")


if __name__ == "__main__":
    main()
