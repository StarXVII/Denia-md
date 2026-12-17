using System;
using System.Collections.Generic;
using System.IO;
using DeniaMd.Core;
using UnityEngine;

namespace DeniaMd.Theme
{
    /// <summary>一个可用皮肤的描述。</summary>
    public sealed class SkinSource
    {
        public string Id;
        public string Name;
        public string FilePath;
        public bool Builtin;

        /// <summary>皮肤贴图所在目录（压缩包皮肤解出的目录）；为 null 时走内置 Resources/Skins。</summary>
        public string AssetDir;

        public override string ToString() => $"{Name} ({Id}){(Builtin ? " [内置]" : "")}";
    }

    /// <summary>
    /// 皮肤文件加载。两个来源：
    /// <list type="bullet">
    /// <item>内置：<c>StreamingAssets/skins/*.json</c>（随包分发，只读）</item>
    /// <item>用户：<c>&lt;ConfigDir&gt;/skins/*.json</c>（可编辑，热重载监听这里）</item>
    /// </list>
    /// 同名时用户皮肤优先，这样用户可以覆盖内置皮肤做微调。
    /// </summary>
    public static class SkinLoader
    {
        public const string DefaultSkinId = "denia-pink";
        public const string Extension = ".json";

        public static string BuiltinDir => Path.Combine(Application.streamingAssetsPath, "skins");

        public static string UserDir
        {
            get
            {
                try { return Services.HasStorage ? Services.Storage.SkinsDir : null; }
                catch { return null; }
            }
        }

        /// <summary>列出所有可用皮肤，用户皮肤覆盖同名内置皮肤。</summary>
        public static List<SkinSource> List()
        {
            var map = new Dictionary<string, SkinSource>(StringComparer.OrdinalIgnoreCase);

            foreach (var file in Enumerate(BuiltinDir))
            {
                var src = Describe(file, true);
                if (src != null) map[src.Id] = src;
            }

            foreach (var file in Enumerate(UserDir))
            {
                var src = Describe(file, false);
                if (src != null) map[src.Id] = src;   // 用户覆盖内置
            }

            // 压缩包皮肤：<UserDir>/<id>/skin.json + 图片，同样用户覆盖内置
            foreach (var dir in EnumerateSkinDirs(UserDir))
            {
                var src = DescribeDir(dir);
                if (src != null) map[src.Id] = src;
            }

            var list = new List<SkinSource>(map.Values);
            list.Sort((a, b) =>
            {
                if (a.Id == DefaultSkinId) return -1;
                if (b.Id == DefaultSkinId) return 1;
                return string.Compare(a.Name, b.Name, StringComparison.Ordinal);
            });
            return list;
        }

        public static SkinSource Find(string id)
        {
            if (string.IsNullOrEmpty(id)) id = DefaultSkinId;
            foreach (var s in List())
                if (string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))
                    return s;
            return null;
        }

        /// <summary>读取皮肤；找不到文件时返回内置默认清单（不抛异常）。</summary>
        public static SkinManifest Load(string id)
        {
            var source = Find(id);
            if (source == null)
            {
                SecureLog.Warn($"[Theme] 找不到皮肤 \"{id}\"，使用内置默认皮肤");
                return SkinManifest.CreateDefault();
            }

            try
            {
                var json = File.ReadAllText(source.FilePath);
                var manifest = SkinManifest.FromJson(json);
                manifest.meta.id = string.IsNullOrEmpty(manifest.meta.id) ? source.Id : manifest.meta.id;
                return manifest;
            }
            catch (Exception e)
            {
                SecureLog.Error($"[Theme] 读取皮肤失败 {source.FilePath}", e);
                return SkinManifest.CreateDefault();
            }
        }

        /// <summary>把内置默认皮肤写入用户目录，方便用户直接改。</summary>
        public static bool EnsureUserCopyOfDefault()
        {
            var userDir = UserDir;
            if (string.IsNullOrEmpty(userDir)) return false;

            try
            {
                Directory.CreateDirectory(userDir);
                var target = Path.Combine(userDir, DefaultSkinId + Extension);
                if (File.Exists(target)) return false;

                var builtin = Path.Combine(BuiltinDir, DefaultSkinId + Extension);
                if (File.Exists(builtin))
                {
                    File.Copy(builtin, target);
                    return true;
                }

                File.WriteAllText(target, SkinManifest.CreateDefault().ToJson());
                return true;
            }
            catch (Exception e)
            {
                SecureLog.Warn("[Theme] 无法写入用户皮肤目录: " + e.Message);
                return false;
            }
        }

        private static IEnumerable<string> Enumerate(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) yield break;

            string[] files;
            try { files = Directory.GetFiles(dir, "*" + Extension, SearchOption.TopDirectoryOnly); }
            catch { yield break; }

            foreach (var f in files) yield return f;
        }

        private static IEnumerable<string> EnumerateSkinDirs(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) yield break;

            string[] dirs;
            try { dirs = Directory.GetDirectories(dir); }
            catch { yield break; }

            foreach (var d in dirs)
            {
                var name = Path.GetFileName(d);
                if (string.IsNullOrEmpty(name) || name.StartsWith(".", StringComparison.Ordinal)) continue;
                yield return d;
            }
        }

        private static SkinSource DescribeDir(string dir)
        {
            try
            {
                var manifestPath = Path.Combine(dir, "skin.json");
                if (!File.Exists(manifestPath))
                {
                    manifestPath = null;
                    foreach (var file in Enumerate(dir))
                    {
                        if (!LooksLikeManifest(File.ReadAllText(file))) continue;
                        manifestPath = file;
                        break;
                    }
                    if (manifestPath == null) return null;
                }

                var manifest = SkinManifest.FromJson(File.ReadAllText(manifestPath));
                var id = string.IsNullOrEmpty(manifest.meta.id)
                    ? Path.GetFileName(dir)
                    : manifest.meta.id;

                return new SkinSource
                {
                    Id = id,
                    Name = string.IsNullOrEmpty(manifest.meta.name) ? id : manifest.meta.name,
                    FilePath = manifestPath,
                    AssetDir = dir,
                    Builtin = false,
                };
            }
            catch
            {
                return null;
            }
        }

        internal static bool LooksLikeManifest(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            return json.IndexOf("\"meta\"", StringComparison.Ordinal) >= 0 &&
                   json.IndexOf("\"palette\"", StringComparison.Ordinal) >= 0;
        }

        private static SkinSource Describe(string file, bool builtin)
        {
            try
            {
                var manifest = SkinManifest.FromJson(File.ReadAllText(file));
                var id = string.IsNullOrEmpty(manifest.meta.id)
                    ? Path.GetFileNameWithoutExtension(file)
                    : manifest.meta.id;

                return new SkinSource
                {
                    Id = id,
                    Name = string.IsNullOrEmpty(manifest.meta.name) ? id : manifest.meta.name,
                    FilePath = file,
                    Builtin = builtin,
                };
            }
            catch
            {
                return null;
            }
        }
    }
}
