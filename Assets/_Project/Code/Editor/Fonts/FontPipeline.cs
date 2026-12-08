using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DeniaMd.EditorTools
{
    /// <summary>
    /// T0-06：字体管线自检。
    /// Unity 会把 .ttf/.otf 自动导入为 <see cref="Font"/>（Dynamic），UI Toolkit 通过
    /// USS 的 <c>-unity-font</c> 使用它。这里负责验证「导入成功 + 中文不缺字」。
    /// <para>
    /// 注意：思源黑体 SubsetOTF 是「语言子集」，覆盖 GB18030 常用区，不是全 Unicode。
    /// 生僻字（如 𠮷）缺失属预期，M1 再评估是否需要全量字体。
    /// </para>
    /// </summary>
    public static class FontPipeline
    {
        private const string FontDir = "Assets/_Project/Art/Fonts";
        private const string RegularPath = FontDir + "/NotoSansSC-Regular.otf";
        private const string BoldPath = FontDir + "/NotoSansSC-Bold.otf";

        /// <summary>常用汉字抽样（覆盖高频字、标点、数字、拉丁字母）。</summary>
        private const string SampleCjk =
            "的一是了我不人在他有这个上们来到时大地为子中你说生国年着就那和要她出也得里后自以会家可下而过天去能对小多然于心学么之都好看起发当没成只如事把还用第样道想作种开美总从无情己面最女但现前些所同日手又行意动方期它头经长儿回位分爱老因很给名法间斯知世什两次使身者被高已亲其进此话常与活正感" +
            "中文测试引擎文档阅读器皮肤章节导航进度条高亮粗体斜体代码表格引用列表链接图片分割线" +
            "，。！？：；「」『』（）【】《》、—…·“”‘’";

        private const string SampleLatin = "ABCabc0123456789!@#$%^&*()_+-=[]{}|;:',.<>/?";

        [MenuItem("Denia-md/诊断/字体覆盖自检", false, 101)]
        public static void RunFromMenu() => Verify(false);

        /// <summary>batchmode 入口。</summary>
        public static void Verify()
        {
            var failed = Verify(true);
            EditorApplication.Exit(failed ? 1 : 0);
        }

        private static bool Verify(bool batch)
        {
            var failed = false;

            failed |= !CheckFont(RegularPath, "Regular");
            failed |= !CheckFont(BoldPath, "Bold");

            var license = Path.Combine(FontDir, "OFL.txt");
            if (!File.Exists(license))
            {
                Debug.LogWarning("[FontPipeline] 缺少 OFL.txt，字体许可必须随包分发");
                failed = true;
            }
            else
            {
                Debug.Log("[FontPipeline] 许可文件存在: OFL.txt");
            }

            Debug.Log($"[FontPipeline] 结果={(failed ? "存在问题" : "通过")}");
            return failed;
        }

        private static bool CheckFont(string path, string label)
        {
            if (!File.Exists(path))
            {
                Debug.LogError($"[FontPipeline] 字体文件不存在: {path}");
                return false;
            }

            var size = new FileInfo(path).Length / 1024 / 1024;
            var font = AssetDatabase.LoadAssetAtPath<Font>(path);
            if (font == null)
            {
                Debug.LogError($"[FontPipeline] 未能作为 Font 导入: {path}");
                return false;
            }

            var cjkTotal = SampleCjk.Length;
            var cjkMissing = new StringBuilder();
            var cjkMissingCount = 0;

            foreach (var c in SampleCjk.Where(c => !char.IsWhiteSpace(c)).Distinct())
            {
                if (font.HasCharacter(c)) continue;
                cjkMissingCount++;
                if (cjkMissing.Length < 40) cjkMissing.Append(c);
            }

            var latinMissing = SampleLatin.Count(c => !font.HasCharacter(c));

            var ok = cjkMissingCount == 0 && latinMissing == 0;

            Debug.Log($"[FontPipeline] {label}: {size}MB，字体名={font.name}，" +
                      $"中文抽样 {cjkTotal - cjkMissingCount}/{cjkTotal}，缺字={cjkMissingCount}" +
                      (cjkMissingCount > 0 ? $"（示例: {cjkMissing}）" : "") +
                      $"，拉丁缺字={latinMissing} → {(ok ? "OK" : "FAIL")}");

            return ok;
        }
    }
}
