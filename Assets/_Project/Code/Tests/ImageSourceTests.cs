using System.IO;
using DeniaMd.Markdown;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    /// <summary>图片地址解析：相对/绝对/网络/不支持协议。</summary>
    public sealed class ImageSourceTests
    {
        private const string Base = @"C:\docs\notes";

        [Test]
        public void 网络图片识别为远程()
        {
            var r = ImageSource.Resolve("https://example.com/a.png", Base);
            Assert.IsNotNull(r);
            Assert.IsTrue(r.IsRemote);
            Assert.AreEqual("https://example.com/a.png", r.Url);
        }

        [Test]
        public void http也识别为远程()
        {
            var r = ImageSource.Resolve("http://example.com/a.png", null);
            Assert.IsNotNull(r);
            Assert.IsTrue(r.IsRemote);
        }

        [Test]
        public void 相对路径基于文档目录解析()
        {
            var r = ImageSource.Resolve("img/a.png", Base);
            Assert.IsNotNull(r);
            Assert.IsFalse(r.IsRemote);
            Assert.AreEqual(Path.GetFullPath(Path.Combine(Base, "img/a.png")), r.DisplayPath);
        }

        [Test]
        public void 上一级相对路径()
        {
            var r = ImageSource.Resolve("../pic.png", Base);
            Assert.AreEqual(Path.GetFullPath(Path.Combine(Base, "../pic.png")), r.DisplayPath);
        }

        [Test]
        public void 绝对路径原样使用()
        {
            var abs = Path.GetFullPath(Path.Combine(Base, "a.png"));
            var r = ImageSource.Resolve(abs, Base);
            Assert.AreEqual(abs, r.DisplayPath);
        }

        [Test]
        public void file协议转本地路径()
        {
            var r = ImageSource.Resolve("file:///C:/docs/a.png", null);
            Assert.IsNotNull(r);
            Assert.IsFalse(r.IsRemote);
            Assert.AreEqual(Path.GetFullPath(@"C:\docs\a.png"), Path.GetFullPath(r.DisplayPath));
        }

        [Test]
        public void 不支持的协议返回空()
        {
            Assert.IsNull(ImageSource.Resolve("data:image/png;base64,AAAA", Base));
            Assert.IsNull(ImageSource.Resolve("ftp://x/a.png", Base));
        }

        [Test]
        public void 空地址返回空()
        {
            Assert.IsNull(ImageSource.Resolve("", Base));
            Assert.IsNull(ImageSource.Resolve("   ", Base));
            Assert.IsNull(ImageSource.Resolve(null, Base));
        }

        [Test]
        public void 没有文档目录时相对路径解析不了()
        {
            Assert.IsNull(ImageSource.Resolve("a.png", null));
            Assert.IsNull(ImageSource.Resolve("a.png", ""));
        }

        [Test]
        public void 去掉包裹的引号()
        {
            var r = ImageSource.Resolve("\"https://e.com/a.png\"", Base);
            Assert.AreEqual("https://e.com/a.png", r.Url);
        }

        [Test]
        public void 本地路径会转成fileURI()
        {
            var r = ImageSource.Resolve("a.png", Base);
            StringAssert.StartsWith("file://", r.Url);
        }
    }
}
