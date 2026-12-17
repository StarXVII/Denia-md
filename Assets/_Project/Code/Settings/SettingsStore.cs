using System;
using System.IO;
using System.Text;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Settings
{
    /// <summary>个人资料：头像、显示名、签名。跟皮肤无关，换皮肤不会变。</summary>
    [Serializable]
    public sealed class UserProfile
    {
        /// <summary>显示名。空字符串回退到皮肤里的 AppName。</summary>
        public string displayName = "";

        /// <summary>一句话签名，可留空。</summary>
        public string signature = "";

        /// <summary>头像文件，相对配置目录的路径（如 <c>assets/avatar.png</c>）。空表示用皮肤自带的。</summary>
        public string avatarFile = "";
    }

    /// <summary>编辑器偏好：行高、自动保存间隔、默认打开模式、Tab 宽度。</summary>
    [Serializable]
    public sealed class EditorSettings
    {
        /// <summary>正文行距倍率（段落垂直留白按 1.75 基线缩放）。</summary>
        public float lineSpacing = 1.7f;

        /// <summary>编辑停顿多少秒后写草稿；0 表示关闭自动保存。</summary>
        public int autoSaveSeconds = 30;

        /// <summary>打开文档时进入的模式：read / edit / split。</summary>
        public string defaultMode = "read";

        /// <summary>Tab 键插入的空格数。</summary>
        public int tabWidth = 4;

        /// <summary>阅读区滚轮行为：scroll（自由滚动）/ page（整页翻页）。</summary>
        public string pageMode = "scroll";
    }

    /// <summary>文件页偏好：启动行为、最近条数、默认编码。</summary>
    [Serializable]
    public sealed class FileSettings
    {
        /// <summary>启动行为：last（上次文档）/ blank（空白）/ file（指定文件）。</summary>
        public string startup = "last";

        /// <summary>startup = file 时打开的文档（绝对路径；失效时回落到默认流程）。</summary>
        public string startupFile = "";

        /// <summary>侧栏「最近打开」最多显示几条。</summary>
        public int recentLimit = 8;

        /// <summary>打开与保存使用的编码：auto（探测）/ utf-8 / gb18030 / utf-16。</summary>
        public string defaultEncoding = "auto";
    }

    /// <summary>外观偏好：皮肤、自定义底图、字号、动效。</summary>
    [Serializable]
    public sealed class AppearanceSettings
    {
        /// <summary>当前皮肤 id；空表示默认皮肤。</summary>
        public string skinId = "";

        /// <summary>主视觉封套底图，相对配置目录的路径（如 <c>assets/hero.png</c>）。空表示跟随皮肤。</summary>
        public string heroFile = "";

        /// <summary>窗格底图，相对配置目录的路径。空表示跟随皮肤。</summary>
        public string windowBgFile = "";

        /// <summary>正文区装饰图，相对配置目录的路径。空表示跟随皮肤。</summary>
        public string paneDecoFile = "";

        /// <summary>正文字号百分比（80–150）。</summary>
        public int fontSize = 100;

        /// <summary>减少动效：关掉过渡动画。</summary>
        public bool reduceMotion = false;
    }

    /// <summary>设置根对象。带 version 方便以后迁移。</summary>
    [Serializable]
    public sealed class AppSettings
    {
        public int version = 1;
        public UserProfile profile = new UserProfile();
        public EditorSettings editor = new EditorSettings();
        public FileSettings file = new FileSettings();
        public AppearanceSettings appearance = new AppearanceSettings();
    }

    /// <summary>
    /// 设置的读写与落盘。
    /// <para>
    /// 所有路径都存**相对配置目录**的形式，不存绝对路径 ——
    /// 否则换机器、换用户名、搬目录就全部失效。
    /// </para>
    /// </summary>
    public sealed class SettingsStore
    {
        private const string FileName = "settings.json";
        private const string AssetFolder = "assets";
        private const string TempSuffix = ".tmp";

        /// <summary>头像入库后的最大边长。再大就是白吃显存。</summary>
        private const int MaxAvatarSize = 512;

        /// <summary>封面图入库后的最大边长（封套宽 820 UI，高分屏下留足余量）。</summary>
        private const int MaxHeroSize = 1600;

        private readonly string _configDir;
        private readonly string _path;

        public SettingsStore(string configDir)
        {
            _configDir = configDir ?? throw new ArgumentNullException(nameof(configDir));
            _path = Path.Combine(_configDir, FileName);
        }

        public AppSettings Current { get; private set; } = new AppSettings();

        public string ConfigDir => _configDir;

        /// <summary>读设置。文件不存在、损坏都返回默认值，不抛异常。</summary>
        public bool Load()
        {
            try
            {
                if (!File.Exists(_path))
                {
                    Current = new AppSettings();
                    return false;
                }

                var json = File.ReadAllText(_path, new UTF8Encoding(false));
                if (string.IsNullOrWhiteSpace(json))
                {
                    Current = new AppSettings();
                    return false;
                }

                var loaded = JsonUtility.FromJson<AppSettings>(json);
                Current = loaded ?? new AppSettings();
                Current.profile ??= new UserProfile();
                Current.editor ??= new EditorSettings();
                Current.file ??= new FileSettings();
                Current.appearance ??= new AppearanceSettings();
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Settings] 读取失败，用默认值: " + e.Message);
                Current = new AppSettings();
                return false;
            }
        }

        /// <summary>写盘。先写临时文件再替换，避免写一半被杀留下半截 JSON。</summary>
        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(_configDir);

                var json = JsonUtility.ToJson(Current, true);
                var temp = _path + TempSuffix;

                File.WriteAllText(temp, json, new UTF8Encoding(false));

                if (File.Exists(_path)) File.Replace(temp, _path, null);
                else File.Move(temp, _path);

                return true;
            }
            catch (Exception e)
            {
                SecureLog.Error("[Settings] 保存失败", e);
                return false;
            }
        }

        /// <summary>
        /// 把用户选的图片复制进配置目录，返回相对路径。
        /// <para>
        /// **必须复制**：直接引用原路径的话，用户一移动或删除源文件，头像就裂了。
        /// 同时统一转成 PNG 并限制边长，避免 8K 图直接吃显存。
        /// </para>
        /// </summary>
        public string ImportAvatar(string sourcePath)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return null;

            try
            {
                var bytes = File.ReadAllBytes(sourcePath);
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(bytes))
                {
                    UnityEngine.Object.Destroy(texture);
                    SecureLog.Warn("[Settings] 头像不是可识别的图片: " + sourcePath);
                    return null;
                }

                // 超出上限就等比缩到上限
                if (texture.width > MaxAvatarSize || texture.height > MaxAvatarSize)
                {
                    var scale = MaxAvatarSize / (float)Mathf.Max(texture.width, texture.height);
                    var w = Mathf.Max(1, Mathf.RoundToInt(texture.width * scale));
                    var h = Mathf.Max(1, Mathf.RoundToInt(texture.height * scale));
                    texture = Resize(texture, w, h);
                }

                var dir = Path.Combine(_configDir, AssetFolder);
                Directory.CreateDirectory(dir);

                var relative = Path.Combine(AssetFolder, "avatar.png").Replace('\\', '/');
                var target = Path.Combine(_configDir, relative);

                File.WriteAllBytes(target, texture.EncodeToPNG());
                UnityEngine.Object.Destroy(texture);

                SecureLog.Info($"[Settings] 头像已入库 {texture.width}x{texture.height} → {relative}");
                return relative;
            }
            catch (Exception e)
            {
                SecureLog.Error("[Settings] 导入头像失败", e);
                return null;
            }
        }

        /// <summary>读头像贴图；没有自定义头像返回 null（调用方回退到皮肤自带的）。</summary>
        public Texture2D LoadAvatarTexture()
        {
            var relative = Current?.profile?.avatarFile;
            if (string.IsNullOrEmpty(relative)) return null;

            try
            {
                var full = Path.Combine(_configDir, relative);
                if (!File.Exists(full)) return null;

                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (texture.LoadImage(File.ReadAllBytes(full))) return texture;

                UnityEngine.Object.Destroy(texture);
                return null;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Settings] 读头像失败: " + e.Message);
                return null;
            }
        }

        /// <summary>封面图入库：复制到配置目录并统一成 PNG，超出上限等比缩小，返回相对路径。</summary>
        public string ImportHeroImage(string sourcePath) => ImportImage(sourcePath, "hero.png", "封面图");

        /// <summary>窗格底图入库。</summary>
        public string ImportWindowBgImage(string sourcePath) => ImportImage(sourcePath, "window_bg.png", "背景图");

        /// <summary>正文区装饰图入库。</summary>
        public string ImportPaneDecoImage(string sourcePath) => ImportImage(sourcePath, "pane_deco.png", "装饰图");

        private string ImportImage(string sourcePath, string fileName, string label)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return null;

            try
            {
                var bytes = File.ReadAllBytes(sourcePath);
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(bytes))
                {
                    Release(texture);
                    SecureLog.Warn($"[Settings] {label}不是可识别的图片: " + sourcePath);
                    return null;
                }

                if (texture.width > MaxHeroSize || texture.height > MaxHeroSize)
                {
                    var scale = MaxHeroSize / (float)Mathf.Max(texture.width, texture.height);
                    var w = Mathf.Max(1, Mathf.RoundToInt(texture.width * scale));
                    var h = Mathf.Max(1, Mathf.RoundToInt(texture.height * scale));
                    texture = Resize(texture, w, h);
                }

                var width = texture.width;
                var height = texture.height;
                var dir = Path.Combine(_configDir, AssetFolder);
                Directory.CreateDirectory(dir);

                var relative = Path.Combine(AssetFolder, fileName).Replace('\\', '/');
                var target = Path.Combine(_configDir, relative);

                File.WriteAllBytes(target, texture.EncodeToPNG());
                Release(texture);

                SecureLog.Info($"[Settings] {label}已入库 {width}x{height} → {relative}");
                return relative;
            }
            catch (Exception e)
            {
                SecureLog.Error($"[Settings] 导入{label}失败", e);
                return null;
            }
        }

        /// <summary>读自定义封面图；没有或文件缺失返回 null（调用方回退到皮肤自带的）。</summary>
        public Texture2D LoadHeroTexture() => LoadStoredTexture(Current?.appearance?.heroFile, "封面图");

        /// <summary>读自定义窗格底图。</summary>
        public Texture2D LoadWindowBgTexture() => LoadStoredTexture(Current?.appearance?.windowBgFile, "背景图");

        /// <summary>读自定义正文区装饰图。</summary>
        public Texture2D LoadPaneDecoTexture() => LoadStoredTexture(Current?.appearance?.paneDecoFile, "装饰图");

        private Texture2D LoadStoredTexture(string relative, string label)
        {
            if (string.IsNullOrEmpty(relative)) return null;

            try
            {
                var full = Path.Combine(_configDir, relative);
                if (!File.Exists(full)) return null;

                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (texture.LoadImage(File.ReadAllBytes(full))) return texture;

                Release(texture);
                return null;
            }
            catch (Exception e)
            {
                SecureLog.Warn($"[Settings] 读{label}失败: " + e.Message);
                return null;
            }
        }

        /// <summary>运行期用 Destroy，编辑模式（EditMode 测试）必须用 DestroyImmediate。</summary>
        private static void Release(Texture2D texture)
        {
            if (texture == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
        }

        private static Texture2D Resize(Texture2D source, int width, int height)
        {
            var rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            RenderTexture.active = rt;

            Graphics.Blit(source, rt);

            var result = new Texture2D(width, height, TextureFormat.RGBA32, false);
            result.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            result.Apply();

            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            Release(source);

            return result;
        }
    }
}
