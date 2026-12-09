using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using UnityEditor;


namespace DeniaMd.EditorTools
{
    /// <summary>
    /// 编辑期把菜单线性图标烘成白色字形 PNG（Resources/menu-icons），
    /// 运行期用 tint 上色：player 不依赖系统字体，也不会缺字形。
    /// 用法：Unity -batchmode -quit -executeMethod DeniaMd.EditorTools.IconBake.Bake
    /// </summary>
    public static class IconBake
    {
        public static void Bake()
        {
            var dir = "Assets/Resources/menu-icons";
            Directory.CreateDirectory(dir);

            var glyphs = new (string name, string code)[]
            {
                ("open", "\uED25"), ("save", "\uE74E"), ("saveas", "\uE792"),
                ("reload", "\uE72C"), ("exit", "\uF3B1"), ("undo", "\uE7A7"),
                ("redo", "\uE7A6"), ("search", "\uE721"), ("pane", "\uE8A0"),
                ("pane2", "\uE89F"), ("skin", "\uE790"), ("info", "\uE946"),
            };

            using (var font = new Font("Segoe MDL2 Assets", 44f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
            })
            using (var brush = new SolidBrush(Color.White))
            {
                foreach (var (name, code) in glyphs)
                {
                    using (var bmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        g.DrawString(code, font, brush, new RectangleF(0, 0, 64, 64), sf);
                        bmp.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
                    }
                    Tune(Path.Combine(dir, name + ".png"));
                }
            }

            // 四角星芒：悬停行装饰，MDL2 没有合适字形，直接画多边形
            using (var bmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var pts = new[]
                {
                    new PointF(32, 2), new PointF(38, 26), new PointF(62, 32), new PointF(38, 38),
                    new PointF(32, 62), new PointF(26, 38), new PointF(2, 32), new PointF(26, 26),
                };
                using (var brush = new SolidBrush(Color.White))
                    g.FillPolygon(brush, pts);
                bmp.Save(Path.Combine(dir, "spark.png"), ImageFormat.Png);
            }
            Tune(Path.Combine(dir, "spark.png"));

            AssetDatabase.Refresh();
            UnityEngine.Debug.Log("[IconBake] 菜单图标烘焙完成");
        }

        private static void Tune(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
            imp.wrapMode = UnityEngine.TextureWrapMode.Clamp;
            imp.filterMode = UnityEngine.FilterMode.Bilinear;
            imp.maxTextureSize = 64;
            imp.SaveAndReimport();
        }
    }
}