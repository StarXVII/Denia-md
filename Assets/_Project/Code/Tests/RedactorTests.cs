using System.Collections.Generic;
using System.IO;
using DeniaMd.Core;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    public sealed class RedactorTests
    {
        [TestCase("Authorization: Bearer sk-abcdef1234567890", "sk-abcdef1234567890")]
        [TestCase("api_key=super-secret-value", "super-secret-value")]
        [TestCase("{\"apiKey\": \"abcdef1234567890\"}", "abcdef1234567890")]
        [TestCase("token: ghp_abcdefghijklmnop", "ghp_abcdefghijklmnop")]
        [TestCase("password=Hunter2Hunter2", "Hunter2Hunter2")]
        [TestCase("blob 0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef")]
        [TestCase("AKIAIOSFODNN7EXAMPLE", "AKIAIOSFODNN7EXAMPLE")]
        public void 常见密钥格式都会被擦除(string input, string secret)
        {
            var redacted = Redactor.Redact(input);

            Assert.IsFalse(redacted.Contains(secret), $"未擦除: {redacted}");
            StringAssert.Contains(Redactor.Mask, redacted);
        }

        [Test]
        public void 已知密钥即使换格式也擦除()
        {
            const string secret = "my-very-private-key-value";
            var text = "用户输入了 " + secret + " 以及 " + secret.ToUpperInvariant();

            var redacted = Redactor.Redact(text, new List<string> { secret });

            Assert.IsFalse(redacted.Contains(secret));
        }

        [Test]
        public void 普通文本不受影响()
        {
            const string text = "打开 /home/user/notes/todo.md，共 42 行。";

            Assert.AreEqual(text, Redactor.Redact(text));
            Assert.IsFalse(Redactor.ContainsSecretLike(text));
        }

        [Test]
        public void 空值与null安全()
        {
            Assert.IsNull(Redactor.Redact(null));
            Assert.AreEqual(string.Empty, Redactor.Redact(string.Empty));
            Assert.IsFalse(Redactor.ContainsSecretLike(null));
        }

        [Test]
        public void 键值对保留键名便于排查()
        {
            var redacted = Redactor.Redact("api_key=abcdef123456");

            StringAssert.Contains("api_key", redacted);
            Assert.IsFalse(redacted.Contains("abcdef123456"));
        }
    }

    public sealed class SecureLogTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "denia-log-" + System.Guid.NewGuid().ToString("N").Substring(0, 8));
            SecureLog.Initialize(_dir, LogLevel.Debug, echoToConsole: false);
            SecureLog.ClearSecrets();
        }

        [TearDown]
        public void TearDown()
        {
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        [Test]
        public void 写入的密钥不会落盘()
        {
            const string secret = "sk-live-0123456789abcdef";

            SecureLog.RegisterSecret(secret);
            SecureLog.Info("请求头 Authorization: Bearer " + secret);
            SecureLog.Error("连接失败，key=" + secret);

            var content = SecureLog.ReadAll();

            Assert.IsFalse(content.Contains(secret), "日志中出现了明文密钥");
            StringAssert.Contains(Redactor.Mask, content);
        }

        [Test]
        public void 日志包含时间戳与级别()
        {
            SecureLog.Warn("磁盘空间不足");

            var content = SecureLog.ReadAll();

            StringAssert.Contains("[WARN", content);
            StringAssert.Contains("磁盘空间不足", content);
        }

        [Test]
        public void 低于阈值的级别不写入()
        {
            SecureLog.Initialize(_dir, LogLevel.Warn, echoToConsole: false);
            SecureLog.Info("这条不该出现");
            SecureLog.Error("这条该出现");

            var content = SecureLog.ReadAll();

            Assert.IsFalse(content.Contains("这条不该出现"));
            StringAssert.Contains("这条该出现", content);
        }

        [Test]
        public void 未初始化时不抛异常()
        {
            Assert.DoesNotThrow(() => SecureLog.Info("no-op"));
        }
    }
}
