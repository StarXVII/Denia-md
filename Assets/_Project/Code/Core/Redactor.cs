using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DeniaMd.Core
{
    /// <summary>
    /// 日志脱敏。所有离开进程的文本（日志、崩溃包、反馈包）都必须先过这里。
    /// 规则对应 CONTRIBUTING.md 硬性规则 4：Key 不得以任何形式落盘。
    /// </summary>
    public static class Redactor
    {
        public const string Mask = "***REDACTED***";

        // 顺序重要：先擦已知的高危模式，再擦通用的键值对
        private static readonly Regex[] Patterns =
        {
            // OpenAI 风格：sk-xxxx / sk-proj-xxxx
            new Regex(@"\bsk-[A-Za-z0-9_\-]{8,}", RegexOptions.Compiled, TimeSpan.FromMilliseconds(200)),

            // Authorization: Bearer xxx
            new Regex(@"\bBearer\s+[A-Za-z0-9._\-+/=]{8,}", RegexOptions.Compiled | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200)),

            // api_key=xxx / "apiKey": "xxx" / token: xxx / password=xxx
            // 注意键名与分隔符之间可能有引号（JSON），必须允许
            new Regex(@"(?<key>api[_-]?key|apikey|access[_-]?token|auth[_-]?token|token|secret|password|passwd|pwd)""?\s*[:=]\s*""?[^\s""',;}\]]+",
                RegexOptions.Compiled | RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200)),

            // 长十六进制串（DPAPI blob、hash、机器指纹）
            new Regex(@"\b[0-9a-fA-F]{32,}\b", RegexOptions.Compiled, TimeSpan.FromMilliseconds(200)),

            // 常见云厂商前缀
            new Regex(@"\b(AKIA|ASIA)[0-9A-Z]{12,}", RegexOptions.Compiled, TimeSpan.FromMilliseconds(200)),
        };

        /// <summary>
        /// 脱敏。传入 <paramref name="knownSecrets"/> 时，额外做精确匹配擦除
        /// （用于运行期已知的 Key，避免它换个格式就漏网）。
        /// </summary>
        public static string Redact(string text, IReadOnlyList<string> knownSecrets = null)
        {
            if (string.IsNullOrEmpty(text)) return text;

            if (knownSecrets != null)
            {
                for (var i = 0; i < knownSecrets.Count; i++)
                {
                    var secret = knownSecrets[i];
                    if (string.IsNullOrEmpty(secret) || secret.Length < 6) continue;
                    text = text.Replace(secret, Mask, StringComparison.Ordinal);
                }
            }

            foreach (var pattern in Patterns)
            {
                try
                {
                    text = pattern.Replace(text, m =>
                    {
                        // 键值对保留键名，值替换掉，便于排查又不泄密
                        if (m.Groups["key"].Success)
                            return m.Groups["key"].Value + "=" + Mask;
                        return Mask;
                    });
                }
                catch (RegexMatchTimeoutException)
                {
                    // 宁可整体丢弃可疑文本，也不把原文写出去
                    return Mask + "(redact-timeout)";
                }
            }

            return text;
        }

        /// <summary>用于测试与自检：文本中是否还残留疑似密钥。</summary>
        public static bool ContainsSecretLike(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var pattern in Patterns)
            {
                try
                {
                    if (pattern.IsMatch(text)) return true;
                }
                catch (RegexMatchTimeoutException)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
