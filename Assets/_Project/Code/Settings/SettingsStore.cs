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

    /// <summary>设置根对象。带 version 方便以后迁移。</summary>
    [Serializable]
    public sealed class AppSettings
    {
        public int version = 1;
        public UserProfile profile = new UserProfile();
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
            UnityEngine.Object.Destroy(source);

            return result;
        }
    }
}
