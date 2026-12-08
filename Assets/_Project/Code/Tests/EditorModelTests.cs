using System.Text;
using DeniaMd.Document;
using NUnit.Framework;

namespace DeniaMd.Tests
{
    public sealed class EditorModelTests
    {
        private static EditorModel NewModel(string text = "")
        {
            var model = new EditorModel();
            model.Load("/tmp/test.md", text, new UTF8Encoding(false));
            return model;
        }

        [Test]
        public void 载入后不脏()
        {
            var model = NewModel("hello");

            Assert.AreEqual("hello", model.Text);
            Assert.IsFalse(model.IsDirty);
            Assert.IsFalse(model.CanUndo);
        }

        [Test]
        public void 修改后变脏_保存后变干净()
        {
            var model = NewModel("hello");

            model.SetText("hello world");
            Assert.IsTrue(model.IsDirty);

            model.MarkSaved();
            Assert.IsFalse(model.IsDirty);
        }

        [Test]
        public void 改回原样也算不脏()
        {
            var model = NewModel("hello");

            model.SetText("hello!");
            model.SetText("hello");

            Assert.IsFalse(model.IsDirty, "内容与保存版本一致就不该算脏");
        }

        [Test]
        public void 撤销与重做往返()
        {
            var model = NewModel("a");

            model.BreakCoalescing();
            model.SetText("ab", coalesce: false);
            model.BreakCoalescing();
            model.SetText("abc", coalesce: false);

            Assert.IsTrue(model.Undo());
            Assert.AreEqual("ab", model.Text);

            Assert.IsTrue(model.Undo());
            Assert.AreEqual("a", model.Text);

            Assert.IsTrue(model.Redo());
            Assert.AreEqual("ab", model.Text);

            Assert.IsTrue(model.Redo());
            Assert.AreEqual("abc", model.Text);

            Assert.IsFalse(model.Redo(), "到底后不该还能重做");
        }

        [Test]
        public void 撤销后再编辑会清空重做栈()
        {
            var model = NewModel("a");

            model.BreakCoalescing();
            model.SetText("ab", coalesce: false);
            model.Undo();
            Assert.IsTrue(model.CanRedo);

            model.BreakCoalescing();
            model.SetText("ax", coalesce: false);

            Assert.IsFalse(model.CanRedo, "产生新分支后旧的重做记录应失效");
        }

        [Test]
        public void 连续输入合并为一步撤销()
        {
            var model = NewModel("");

            // coalesce=true 且间隔极短 → 只应产生一步撤销
            model.SetText("a");
            model.SetText("ab");
            model.SetText("abc");

            model.Undo();
            Assert.AreEqual("", model.Text, "连续输入应一次撤销回起点");
        }

        [Test]
        public void 内容未变时不产生撤销步()
        {
            var model = NewModel("same");

            model.SetText("same");

            Assert.IsFalse(model.CanUndo);
        }

        [Test]
        public void 撤销栈深度受限不会无限增长()
        {
            var model = NewModel("");

            for (var i = 0; i < 500; i++)
            {
                model.BreakCoalescing();
                model.SetText(new string('x', i + 1), coalesce: false);
            }

            var steps = 0;
            while (model.Undo()) steps++;

            Assert.LessOrEqual(steps, 200, "撤销栈应被裁剪到 200 步以内");
            Assert.Greater(steps, 100);
        }

        [Test]
        public void Changed事件在每次变更时触发()
        {
            var model = NewModel("a");
            var count = 0;
            model.Changed += () => count++;

            model.SetText("ab");
            model.Undo();
            model.MarkSaved();

            Assert.GreaterOrEqual(count, 3);
        }
    }
}
