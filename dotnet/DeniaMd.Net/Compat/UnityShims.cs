using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace UnityEngine
{
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color red => new Color(1, 0, 0, 1);
        public static Color green => new Color(0, 1, 0, 1);
        public static Color blue => new Color(0, 0, 1, 1);
        public static Color white => new Color(1, 1, 1, 1);
        public static Color black => new Color(0, 0, 0, 1);
        public static Color gray => new Color(0.5f, 0.5f, 0.5f, 1);
        public static Color clear => new Color(0, 0, 0, 0);
        public static Color magenta => new Color(1, 0, 1, 1);
        public static Color yellow => new Color(1, 0.92f, 0.016f, 1);
        public static Color cyan => new Color(0, 1, 1, 1);

        public static Color Lerp(Color a, Color b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        }

        public static void RGBToHSV(Color c, out float h, out float s, out float v)
        {
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            float min = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            float delta = max - min;
            v = max;
            s = max <= 0f ? 0f : delta / max;
            if (delta <= 0f) { h = 0f; return; }
            if (max == c.r) h = (c.g - c.b) / delta % 6f;
            else if (max == c.g) h = (c.b - c.r) / delta + 2f;
            else h = (c.r - c.g) / delta + 4f;
            h *= 60f;
            if (h < 0f) h += 360f;
        }

        public static Color HSVToRGB(float h, float s, float v)
        {
            h = ((h % 360f) + 360f) % 360f;
            float c = v * s;
            float x = c * (1f - Mathf.Abs(h / 60f % 2f - 1f));
            float m = v - c;
            float r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return new Color(r + m, g + m, b + m, 1f);
        }

        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color32(Color c) => new Color32(
            (byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
            (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f),
            (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f),
            (byte)Mathf.RoundToInt(Mathf.Clamp01(c.a) * 255f));
    }

    public static class ColorUtility
    {
        public static bool TryParseHtmlString(string text, out Color color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var s = text.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 3 || s.Length == 4)
            {
                var exp = "";
                foreach (var ch in s) exp += new string(ch, 2);
                s = exp;
            }
            if (s.Length != 6 && s.Length != 8) return false;
            try
            {
                byte r = Convert.ToByte(s.Substring(0, 2), 16);
                byte g = Convert.ToByte(s.Substring(2, 2), 16);
                byte b = Convert.ToByte(s.Substring(4, 2), 16);
                byte a = s.Length == 8 ? Convert.ToByte(s.Substring(6, 2), 16) : (byte)255;
                color = new Color32(r, g, b, a);
                return true;
            }
            catch { return false; }
        }
    }

    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public const float Rad2Deg = 180f / PI;
        public const float Deg2Rad = PI / 180f;
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
        public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
        public static int RoundToInt(float v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);
        public static int CeilToInt(float v) => (int)Math.Ceiling(v);
        public static int FloorToInt(float v) => (int)Math.Floor(v);
        public static float Max(float a, float b) => a > b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Pow(float a, float b) => (float)Math.Pow(a, b);
        public static float Abs(float v) => Math.Abs(v);
        public static float Sign(float v) => v >= 0f ? 1f : -1f;
        public static float Exp(float v) => (float)Math.Exp(v);
        public static float Sin(float v) => (float)Math.Sin(v);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Sqrt(float v) => (float)Math.Sqrt(v);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static bool Approximately(float a, float b) => Math.Abs(a - b) < 1e-5f;
    }

    public enum LogType { Error, Assert, Warning, Log, Exception }

    public class Logger
    {
        public void Log(LogType type, object message) => Console.Error.WriteLine($"[{type}] {message}");
    }

    public static class Debug
    {
        public static Logger unityLogger { get; } = new Logger();
        public static void Log(object msg) => unityLogger.Log(LogType.Log, msg);
        public static void LogWarning(object msg) => unityLogger.Log(LogType.Warning, msg);
        public static void LogError(object msg) => unityLogger.Log(LogType.Error, msg);
    }

    public enum RuntimePlatform
    {
        WindowsPlayer, WindowsEditor, OSXPlayer, OSXEditor, LinuxPlayer, LinuxEditor,
        Android, IPhonePlayer, WebGLPlayer,
    }

    public static class Application
    {
        public static bool isPlaying => true;
        public static bool isEditor => false;
        public static RuntimePlatform platform => RuntimePlatform.WindowsPlayer;
        public static string streamingAssetsPath => Path.Combine(AppContext.BaseDirectory, "StreamingAssets");
        public static string persistentDataPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Denia-md");
        public static void Quit() { }
    }

    public static class JsonUtility
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        private static readonly JsonSerializerOptions Compact = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = false,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        public static string ToJson(object obj, bool prettyPrint = false) =>
            JsonSerializer.Serialize(obj, obj?.GetType() ?? typeof(object), prettyPrint ? Options : Compact);

        public static T FromJson<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
        public static object FromJson(string json, Type type) => JsonSerializer.Deserialize(json, type, Options);
    }

    public enum TextureFormat { RGBA32 = 4, ARGB32 = 5 }
    public enum RenderTextureFormat { ARGB32 = 0 }

    public class Object
    {
        public static void Destroy(Object obj) { if (obj is Texture2D t) t.Release(); }
        public static void DestroyImmediate(Object obj) { if (obj is Texture2D t) t.Release(); }
        public static void DontDestroyOnLoad(Object obj) { }
        public static T FindFirstObjectByType<T>() where T : class => null;
    }

    public class Texture2D : Object
    {
        public int width { get; private set; }
        public int height { get; private set; }
        private byte[] _png;
        private BitmapSource _bitmap;
        private Color[] _pixels;

        public BitmapSource Bitmap => _bitmap;

        public Texture2D(int w, int h, TextureFormat fmt = TextureFormat.RGBA32, bool mipChain = false)
        {
            width = w;
            height = h;
            _pixels = new Color[Math.Max(1, w * h)];
        }

        public bool LoadImage(byte[] data)
        {
            try
            {
                using var ms = new MemoryStream(data);
                var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frame = decoder.Frames[0];
                var converted = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
                converted.Freeze();
                _bitmap = converted;
                _png = data;
                width = frame.PixelWidth;
                height = frame.PixelHeight;
                _pixels = null;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public byte[] EncodeToPNG()
        {
            if (_png != null) return _png;
            if (_bitmap == null) return Array.Empty<byte>();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(_bitmap));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            return ms.ToArray();
        }

        public void SetPixels(Color[] colors)
        {
            _pixels = colors;
            width = width;
            BuildBitmapFromPixels();
        }

        public void ReadPixels(Rect rect, int destX, int destY)
        {
            var src = RenderTexture.Active?.Source;
            if (src?.Bitmap == null) return;
            _bitmap = ResizeBitmap(src.Bitmap, width, height);
            _png = null;
        }

        public void Apply() { }

        internal void SetBitmap(BitmapSource bmp)
        {
            _bitmap = bmp;
            width = bmp.PixelWidth;
            height = bmp.PixelHeight;
            _png = null;
        }

        internal void Release() { _bitmap = null; _png = null; _pixels = null; }

        private void BuildBitmapFromPixels()
        {
            if (_pixels == null || _pixels.Length < width * height) return;
            var wb = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
            var bytes = new byte[width * height * 4];
            for (var i = 0; i < width * height; i++)
            {
                var c = _pixels[i];
                bytes[i * 4 + 0] = (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f);
                bytes[i * 4 + 1] = (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f);
                bytes[i * 4 + 2] = (byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f);
                bytes[i * 4 + 3] = (byte)Mathf.RoundToInt(Mathf.Clamp01(c.a) * 255f);
            }
            wb.WritePixels(new Int32Rect(0, 0, width, height), bytes, width * 4, 0);
            wb.Freeze();
            _bitmap = wb;
        }

        internal static BitmapSource ResizeBitmap(BitmapSource src, int w, int h)
        {
            w = Math.Max(1, w);
            h = Math.Max(1, h);
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
                dc.DrawImage(src, new System.Windows.Rect(0, 0, w, h));
            }
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
    }

    public class RenderTexture : Object
    {
        public int Width, Height;
        public Texture2D Source;
        public static RenderTexture Active; public static RenderTexture active { get => Active; set => Active = value; }
        public static RenderTexture GetTemporary(int w, int h, int depth, RenderTextureFormat fmt)
        {
            var rt = new RenderTexture { Width = w, Height = h };
            Active = rt;
            return rt;
        }
        public static void ReleaseTemporary(RenderTexture rt) { if (rt.Source != null && rt.Source.Bitmap != null) { } if (Active == rt) Active = null; }
    }

    public static class Graphics
    {
        public static void Blit(Texture2D source, RenderTexture dest)
        {
            dest.Source = source;
            // 目标尺寸在 Result 纹理的 ReadPixels 里按 result.width/height 缩放
        }
    }

    public class Font
    {
        public string Name;
        public string Path;
    }

    public static class Resources
    {
        private static readonly Dictionary<string, Texture2D> TextureCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>(StringComparer.OrdinalIgnoreCase);
        private static readonly string[] ImageExts = { ".png", ".jpg", ".jpeg", ".webp", ".bmp" };

        public static T Load<T>(string path) where T : class
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (typeof(T) == typeof(Texture2D)) return LoadTexture(path) as T;
            if (typeof(T) == typeof(Font)) return LoadFont(path) as T;
            return null;
        }

        public static Texture2D LoadTextureFile(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
            if (TextureCache.TryGetValue(fullPath, out var cached)) return cached;
            var tex = new Texture2D(2, 2);
            if (!tex.LoadImage(File.ReadAllBytes(fullPath))) return null;
            TextureCache[fullPath] = tex;
            return tex;
        }

        private static Texture2D LoadTexture(string path)
        {
            var root = System.IO.Path.Combine(AppContext.BaseDirectory, "Resources");
            var exact = System.IO.Path.Combine(root, path);
            if (File.Exists(exact)) return LoadTextureFile(exact);
            foreach (var ext in ImageExts)
            {
                var file = exact + ext;
                if (File.Exists(file)) return LoadTextureFile(file);
            }
            var renamed = System.IO.Path.Combine(root, path + ".jpg");
            if (File.Exists(renamed)) return LoadTextureFile(renamed);
            return null;
        }

        private static Font LoadFont(string path)
        {
            var name = path;
            if (name.StartsWith("Fonts/", StringComparison.OrdinalIgnoreCase)) name = name.Substring(6);
            if (FontCache.TryGetValue(name, out var cached)) return cached;
            var dir = System.IO.Path.Combine(AppContext.BaseDirectory, "Resources", "Fonts");
            var file = System.IO.Path.Combine(dir, name + ".otf");
            if (!File.Exists(file)) file = System.IO.Path.Combine(dir, name + ".ttf");
            if (!File.Exists(file)) return null;
            var font = new Font { Name = name, Path = file };
            FontCache[name] = font;
            return font;
        }
    }
}
