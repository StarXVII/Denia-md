using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace DeniaMd.EditorTools
{
    /// <summary>
    /// M0 阶段的一次性工程引导：移除 URP 后重建场景与 UI Toolkit 基础设施。
    /// 通过 batchmode 调用：
    ///   Unity.exe -batchmode -quit -projectPath &lt;path&gt;
    ///     -executeMethod DeniaMd.EditorTools.ProjectBootstrap.Run
    /// 幂等：重复执行不会产生重复资产。
    /// </summary>
    public static class ProjectBootstrap
    {
        private const string MainScenePath = "Assets/Scenes/Main.unity";
        private const string UiDir = "Assets/_Project/UI";
        private const string ThemePath = UiDir + "/DeniaTheme.tss";
        private const string PanelSettingsPath = UiDir + "/PanelSettings.asset";

        // 规范 --color-bg-main 的初始值（奶油纸张皮肤），仅作为 M0 的占位底色，
        // M1 皮肤系统上线后由 SkinManifest 接管，此处不是硬编码设计色。
        // color-lint:ignore 场景清屏色，与皮肤令牌无关
        private static readonly Color32 PlaceholderBg = new Color32(0xF3, 0xE9, 0xDC, 0xFF);

        public static void Run()
        {
            try
            {
                Log("=== Denia-md ProjectBootstrap 开始 ===");

                EnsureDirectories();
                var panelSettings = CreateThemeAndPanelSettings();
                CreateMainScene(panelSettings);
                ConfigureBuildSettings();
                Verify();

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Log("=== ProjectBootstrap 成功 ===");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[Bootstrap] 失败: " + e);
                EditorApplication.Exit(1);
            }
        }

        private static void Log(string msg) => Debug.Log("[Bootstrap] " + msg);

        private static void EnsureDirectories()
        {
            foreach (var dir in new[] { "Assets/Scenes", UiDir, UiDir + "/USS", UiDir + "/UXML" })
            {
                if (AssetDatabase.IsValidFolder(dir)) continue;
                var parent = Path.GetDirectoryName(dir)?.Replace('\\', '/');
                var leaf = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf))
                    throw new InvalidOperationException("非法目录路径: " + dir);
                if (!AssetDatabase.IsValidFolder(parent)) EnsureDirectoriesRecursive(parent);
                AssetDatabase.CreateFolder(parent, leaf);
                Log("创建目录 " + dir);
            }
        }

        private static void EnsureDirectoriesRecursive(string dir)
        {
            if (AssetDatabase.IsValidFolder(dir)) return;
            var parent = Path.GetDirectoryName(dir)?.Replace('\\', '/');
            var leaf = Path.GetFileName(dir);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf))
                throw new InvalidOperationException("非法目录路径: " + dir);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureDirectoriesRecursive(parent);
            AssetDatabase.CreateFolder(parent, leaf);
            Log("创建目录 " + dir);
        }

        /// <summary>早期版本误把 TSS 写成了 YAML，需要识别并修复。</summary>
        private static bool IsCorruptThemeFile(string path)
        {
            if (!File.Exists(path)) return true;
            var head = File.ReadAllText(path).TrimStart();
            return head.StartsWith("%YAML", StringComparison.Ordinal) || head.Length == 0;
        }

        private static void WriteThemeFile()
        {
            // 第一行 @import 不能省：它提供 Button / TextField / ScrollView / Foldout
            // 等内置控件的默认样式，缺了整个界面会失去布局基础。
            const string content =
                "@import url(\"unity-theme://default\");\n\n" +
                "/* Denia-md 运行时主题样式表\n" +
                " *\n" +
                " * 这里只放全局默认规则，具体视觉由皮肤令牌系统（SkinManifest）在运行时注入。\n" +
                " * 禁止在本文件写死颜色，见 CONTRIBUTING.md 硬性规则 1。\n" +
                " */\n";
            File.WriteAllText(ThemePath, content);
        }

        private static PanelSettings CreateThemeAndPanelSettings()        {
            // 1) 主题样式表：.tss 由 ScriptedImporter 按 USS 文本导入，
            //    不能用 AssetDatabase.CreateAsset（会写成 YAML 而导入失败）。
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            if (theme == null || IsCorruptThemeFile(ThemePath))
            {
                WriteThemeFile();
                AssetDatabase.ImportAsset(ThemePath, ImportAssetOptions.ForceUpdate);
                theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
                if (theme == null)
                    throw new InvalidOperationException("ThemeStyleSheet 导入失败: " + ThemePath);
                Log("写入并导入 ThemeStyleSheet: " + ThemePath);
            }

            // 2) PanelSettings：Scale With Screen Size，参考 1440x900，Match 0.5
            var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(ps, PanelSettingsPath);
                Log("创建 PanelSettings: " + PanelSettingsPath);
            }

            ps.themeStyleSheet = theme;
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1440, 900);
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            ps.sortingOrder = 0;
            EditorUtility.SetDirty(ps);

            return ps;
        }

        private static void CreateMainScene(PanelSettings panelSettings)
        {
            if (File.Exists(MainScenePath))
            {
                Log("场景已存在，跳过创建: " + MainScenePath);
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 相机：Built-in 管线下的纯色清屏，保证空场景也能出画面
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = PlaceholderBg;
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 100f;
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            // UI Toolkit 根节点
            var uiGo = new GameObject("UI Root");
            var doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;

            var saved = EditorSceneManager.SaveScene(scene, MainScenePath);
            if (!saved)
                throw new InvalidOperationException("场景保存失败: " + MainScenePath);

            Log("创建场景 " + MainScenePath);
        }

        private static void ConfigureBuildSettings()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainScenePath, true)
            };
            Log("Build Settings 场景列表已设为: " + MainScenePath);
        }

        private static void Verify()
        {
            Log("--- 校验 ---");

            var gfxRp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            Log("GraphicsSettings.currentRenderPipeline = " + (gfxRp == null ? "null（Built-in ✅）" : gfxRp.name + " ⚠️"));

            var qRp = QualitySettings.renderPipeline;
            Log("QualitySettings.renderPipeline = " + (qRp == null ? "null（Built-in ✅）" : qRp.name + " ⚠️"));

            Log("当前质量档 = " + QualitySettings.names[QualitySettings.GetQualityLevel()]);

            var scenes = EditorBuildSettings.scenes.Select(s => s.path).ToArray();
            Log("Build 场景 = " + string.Join(", ", scenes));

            foreach (var f in new[] { MainScenePath, ThemePath, PanelSettingsPath })
                Log("存在检查 " + f + " = " + (File.Exists(f) ? "是 ✅" : "否 ❌"));

            Log("Assets/_Project/Input/InputSystem_Actions.inputactions = " +
                (File.Exists("Assets/_Project/Input/InputSystem_Actions.inputactions") ? "在 ✅" : "丢失 ❌"));
        }
    }
}
