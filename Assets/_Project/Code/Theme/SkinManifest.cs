using System;
using UnityEngine;

namespace DeniaMd.Theme
{
    /// <summary>
    /// 皮肤清单（令牌层）。对应规范第二章「动态角色调色盘」与第三章「全局视觉度量」。
    /// <para>
    /// 用 <see cref="JsonUtility"/> 解析：字段缺失时保留默认值，
    /// 因此旧皮肤包遇到新字段不会崩（CONTRIBUTING 硬性规则 5）。
    /// 所有颜色是字符串，解析失败回退到默认色（见 <see cref="ColorUtil"/>）。
    /// </para>
    /// </summary>
    [Serializable]
    public sealed class SkinManifest
    {
        public int schemaVersion = 1;
        public SkinMeta meta = new SkinMeta();
        public SkinPalette palette = new SkinPalette();
        public SkinTypography typography = new SkinTypography();
        public SkinMetrics metrics = new SkinMetrics();
        public SkinSprites sprites = new SkinSprites();
        public SkinAudio audio = new SkinAudio();
        public SkinBackgrounds backgrounds = new SkinBackgrounds();
        public SkinHero hero = new SkinHero();
        public SkinDecor decor = new SkinDecor();

        public string ToJson(bool pretty = true) => JsonUtility.ToJson(this, pretty);

        public static SkinManifest FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return CreateDefault();

            try
            {
                var manifest = JsonUtility.FromJson<SkinManifest>(json);
                if (manifest == null) return CreateDefault();

                // JsonUtility 对缺失的嵌套对象会保留字段初始化值，这里再兜一层
                manifest.meta ??= new SkinMeta();
                manifest.palette ??= new SkinPalette();
                manifest.typography ??= new SkinTypography();
                manifest.metrics ??= new SkinMetrics();
                manifest.sprites ??= new SkinSprites();
                manifest.audio ??= new SkinAudio();
                manifest.backgrounds ??= new SkinBackgrounds();
                manifest.hero ??= new SkinHero();
                manifest.decor ??= new SkinDecor();

                return manifest;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SkinManifest] JSON 解析失败，回退默认皮肤: " + e.Message);
                return CreateDefault();
            }
        }

        /// <summary>
        /// 内置默认皮肤「奶油纸张」。数值取自 UI 规范 v4.0 的示例令牌。
        /// 与 <c>StreamingAssets/skins/denia-cream.json</c> 保持一致；文件缺失时用它兜底。
        /// </summary>
        public static SkinManifest CreateDefault() => new SkinManifest();
    }

    [Serializable]
    public sealed class SkinMeta
    {
        public string id = "denia-cream";
        public string name = "奶油纸张";
        public string author = "DeniaMd";
        public string license = "MIT";
        public string preview = "";
        public string version = "1.0.0";
    }

    /// <summary>规范第二章的 6 个主令牌 + 2 个功能色。</summary>
    [Serializable]
    public sealed class SkinPalette
    {
        public string bgMain = "#F3E9DC";        // 角色主色：大面积画布
        public string bgCover = "#D9C3B0";       // 角色第二主色：封套/次强调
        public string accent = "#E86A5C";        // 角色强调色：交互高亮
        public string surfaceLight = "#FFFBF5";  // 角色浅色：文本框/卡片
        public string inkDark = "#2B2622";       // 角色最深色：轮廓线与正文
        public string envTint = "#8FB8A8";       // 环境点缀色
        public string error = "#C84B31";
        public string scrim = "rgba(25,25,24,0.35)";
    }

    [Serializable]
    public sealed class SkinTypography
    {
        public string displayFont = "NotoSansSC-Bold";
        public string bodyFont = "NotoSansSC-Regular";
        public int h1 = 30;
        public int h2 = 24;
        public int h3 = 20;
        public int h4 = 17;
        public int body = 15;
        public int caption = 12;
        public int code = 13;
        public float lineHeight = 1.75f;
    }

    [Serializable]
    public sealed class SkinMetrics
    {
        public SkinRadius radius = new SkinRadius();
        public SkinStroke stroke = new SkinStroke();
        public SkinOffset offset = new SkinOffset();
        public SkinSpacing spacing = new SkinSpacing();
    }

    /// <summary>规范第三章圆角体系。</summary>
    [Serializable]
    public sealed class SkinRadius
    {
        public int xs = 6;      // 复选框/标签
        public int input = 12;  // 输入框
        public int card = 16;   // 卡片
        public int button = 10; // 按钮：圆角矩形 + 外围描边
        public int action = 13; // 顶栏保存/另存为：更圆润的圆角矩形
        public int modal = 24;  // 弹窗/封套
        public int pill = 999;  // 胶囊
        public int segment = 15; // 分段控件：胶囊，取半高（999 会被引擎按轴钳制成镜片形）
    }

    /// <summary>规范第三章手绘轮廓线：1px 结构线 / 1.5px 图标与强调线。</summary>
    [Serializable]
    public sealed class SkinStroke
    {
        public float hair = 1f;
        public float icon = 1.5f;
        public float accent = 1.5f;
    }

    /// <summary>纸片硬边偏移 <c>2px 2px 0</c>。UI Toolkit 无 box-shadow，用伪元素模拟。</summary>
    [Serializable]
    public sealed class SkinOffset
    {
        public int x = 2;
        public int y = 2;
    }

    [Serializable]
    public sealed class SkinSpacing
    {
        public int xs = 4;
        public int s = 8;
        public int m = 12;
        public int l = 16;
        public int xl = 24;
    }

    /// <summary>装饰资源路径（相对 StreamingAssets/skins）。缺省时程序化绘制纯色块。</summary>
    [Serializable]
    public sealed class SkinSprites
    {
        public string coverFrame = "";
        public string companion = "";
        public string emptyState = "";
        public string appIcon = "";
    }

    [Serializable]
    public sealed class SkinAudio
    {
        public string click = "";
        public string page = "";
        public string finish = "";
    }

    /// <summary>
    /// 底图。图片放在 <c>Resources/Skins/</c> 下，这里只写文件名（不含扩展名）。
    /// 空字符串表示不用底图，回退到纯色。
    /// </summary>
    [Serializable]
    public sealed class SkinBackgrounds
    {
        public string sidebarLeft = "";
        public string sidebarRight = "";
        public string window = "";

        /// <summary>正文区装饰立绘贴图名（压缩包里的文件名，不含扩展名）。</summary>
        public string paneDeco = "";

        /// <summary>叠在底图上的蒙版色，用来压住画面保证文字可读。</summary>
        public string overlay = "rgba(251,240,247,0.72)";
    }

    /// <summary>
    /// 主视觉封套（规范第四章「圆角方形主视觉封套」）。
    /// 文档首个 H1 会变成封套标题，紧随其后的引用块成为副标题。
    /// </summary>
    [Serializable]
    public sealed class SkinHero
    {
        public string image = "";
        public int height = 200;
        public string scrim = "rgba(28,18,40,0.28)";
        public string titleColor = "#FFFFFF";
        public string subtitleBg = "rgba(255,255,255,0.20)";
        public string subtitleColor = "#FFFFFF";
    }

    /// <summary>装饰位：头像、贴纸、版本号。</summary>
    [Serializable]
    public sealed class SkinDecor
    {
        public string avatar = "";
        public string sticker = "";
        public string appName = "Denia-md";
        public string version = "V4.0";

    }
}
