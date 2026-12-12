using System;
using System.IO;
using System.Text;

namespace DeniaMd.Document
{
    /// <summary>
    /// 文本文件读取与编码探测。
    /// <para>
    /// 顺序：BOM → 严格 UTF-8 校验 → GB18030 兜底。
    /// 中文用户的老文档大量是 GBK，直接按 UTF-8 读会满屏乱码；
    /// 而「严格校验」是关键——用宽松解码器任何字节都能"成功"，探测就失去意义。
    /// </para>
    /// </summary>
    public static class TextFileReader
    {
        private const int MaxBytes = 32 * 1024 * 1024;

        private static Encoding _gb18030;
        private static bool _gbProbed;

        /// <summary>GB18030 编码器；不可用时返回 null（见 docs/bcl-matrix.md）。</summary>
        public static Encoding Gb18030
        {
            get
            {
                if (_gbProbed) return _gb18030;
                _gbProbed = true;

                try
                {
                    // CodePagesEncodingProvider 在 .NET Standard 2.1 档位没有编译期引用，
                    // 只能反射取静态 Instance（该类型也没有公共无参构造）。见 docs/bcl-matrix.md。
                    var providerType = Type.GetType(
                        "System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages", false);

                    if (providerType != null)
                    {
                        var instanceProp = providerType.GetProperty(
                            "Instance",
                            System.Reflection.BindingFlags.Public |
                            System.Reflection.BindingFlags.Static |
                            System.Reflection.BindingFlags.FlattenHierarchy);

                        if (instanceProp?.GetValue(null) is EncodingProvider provider)
                            Encoding.RegisterProvider(provider);
                    }

                    _gb18030 = Encoding.GetEncoding("GB18030");
                }
                catch (Exception)
                {
                    _gb18030 = null;
                }

                return _gb18030;
            }
        }

        public static string ReadAllText(string path, out Encoding detected) =>
            ReadAllText(path, null, out detected);

        /// <summary>读取文本；<paramref name="forcedEncoding"/> 非空时跳过探测。</summary>
        public static string ReadAllText(string path, Encoding forcedEncoding, out Encoding detected)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("路径为空", nameof(path));

            using (var stream = File.OpenRead(path))
                return ReadAll(stream, forcedEncoding, out detected);
        }

        /// <summary>
        /// 从文档源读文本。T4-01 的硬性纪律：业务代码不许直接 <c>File.ReadAllText</c>，
        /// 统一经 <c>IDocumentSource.OpenRead()</c> 拿流再交给这里。
        /// </summary>
        public static string ReadAll(Stream stream, Encoding forcedEncoding, out Encoding detected)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));

            byte[] bytes;
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                bytes = buffer.ToArray();
            }

            if (bytes.Length > MaxBytes)
                throw new IOException($"文件超过 {MaxBytes / 1024 / 1024}MB，暂不支持");

            return Decode(bytes, forcedEncoding, out detected);
        }

        public static string Decode(byte[] bytes, Encoding forcedEncoding, out Encoding detected)
        {
            if (bytes == null) { detected = Encoding.UTF8; return string.Empty; }

            if (forcedEncoding != null)
            {
                detected = forcedEncoding;
                return forcedEncoding.GetString(StripBom(bytes, forcedEncoding));
            }

            // 1) BOM
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                detected = new UTF8Encoding(false);
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                detected = Encoding.Unicode;
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                detected = Encoding.BigEndianUnicode;
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }

            // 2) 严格 UTF-8
            if (IsValidUtf8(bytes))
            {
                detected = new UTF8Encoding(false);
                return detected.GetString(bytes);
            }

            // 3) GB18030
            var gb = Gb18030;
            if (gb != null)
            {
                detected = gb;
                return gb.GetString(bytes);
            }

            // 4) 实在没办法，按 UTF-8 宽松解码（至少不会抛异常）
            detected = new UTF8Encoding(false);
            return detected.GetString(bytes);
        }

        private static bool IsValidUtf8(byte[] bytes)
        {
            try
            {
                var strict = new UTF8Encoding(false, throwOnInvalidBytes: true);
                strict.GetString(bytes);
                return true;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }

        private static byte[] StripBom(byte[] bytes, Encoding encoding)
        {
            var preamble = encoding.GetPreamble();
            if (preamble.Length == 0 || bytes.Length < preamble.Length) return bytes;

            for (var i = 0; i < preamble.Length; i++)
                if (bytes[i] != preamble[i])
                    return bytes;

            var result = new byte[bytes.Length - preamble.Length];
            Array.Copy(bytes, preamble.Length, result, 0, result.Length);
            return result;
        }

        /// <summary>保存时统一写 UTF-8（无 BOM），除非用户显式指定了编码。</summary>
        public static void WriteAllText(string path, string text, Encoding encoding = null)
        {
            encoding ??= new UTF8Encoding(false);
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, text, encoding);
        }

        /// <summary>
        /// 写回文档源。与 <see cref="ReadAll"/> 对称：业务代码一律经
        /// <c>IDocumentSource.OpenWrite()</c>，不直接碰 File。
        /// </summary>
        public static void WriteAll(Stream stream, string text, Encoding encoding = null)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));

            encoding ??= new UTF8Encoding(false);
            var bytes = encoding.GetBytes(text ?? string.Empty);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }
    }
}
