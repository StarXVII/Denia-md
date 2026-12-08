using System;
using System.Collections.Generic;
using System.Text;

namespace DeniaMd.Document
{
    /// <summary>
    /// 编辑模型：文本 + 脏标记 + 撤销/重做。
    /// 刻意不依赖 UI Toolkit——撤销栈和脏判断是最容易出错的部分，必须能单测。
    /// </summary>
    public sealed class EditorModel
    {
        private sealed class Snapshot
        {
            public string Text;
            public int Cursor;
        }

        private const int MaxUndoDepth = 200;

        /// <summary>连续输入在这么久之内合并成一步撤销，否则每敲一个字都要按一次 Ctrl+Z。</summary>
        private const double CoalesceSeconds = 0.6;

        private readonly List<Snapshot> _undo = new List<Snapshot>();
        private readonly List<Snapshot> _redo = new List<Snapshot>();

        private string _text = string.Empty;
        private string _savedText = string.Empty;
        private DateTime _lastEditUtc = DateTime.MinValue;
        private int _cursor;

        public string FilePath { get; private set; }
        public Encoding Encoding { get; private set; } = new UTF8Encoding(false);

        public string Text => _text;
        public int Cursor => _cursor;

        /// <summary>与上次保存的内容不一致即为脏。</summary>
        public bool IsDirty => !string.Equals(_text, _savedText, StringComparison.Ordinal);

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        /// <summary>文本变化（含撤销/重做）。</summary>
        public event Action Changed;

        public void Load(string path, string text, Encoding encoding)
        {
            FilePath = path;
            Encoding = encoding ?? new UTF8Encoding(false);
            _text = text ?? string.Empty;
            _savedText = _text;
            _cursor = 0;
            _undo.Clear();
            _redo.Clear();
            _lastEditUtc = DateTime.MinValue;
            Changed?.Invoke();
        }

        /// <summary>
        /// 编辑文本。<paramref name="coalesce"/> 为 true 时，短时间内连续的修改会合并为一步撤销。
        /// </summary>
        public void SetText(string text, int cursor = -1, bool coalesce = true)
        {
            text ??= string.Empty;
            if (string.Equals(text, _text, StringComparison.Ordinal))
            {
                if (cursor >= 0) _cursor = cursor;
                return;
            }

            var now = DateTime.UtcNow;
            var shouldPush = !coalesce ||
                             _undo.Count == 0 ||
                             (now - _lastEditUtc).TotalSeconds > CoalesceSeconds;

            if (shouldPush) PushUndo();

            _text = text;
            if (cursor >= 0) _cursor = cursor;
            _lastEditUtc = now;

            _redo.Clear();
            Changed?.Invoke();
        }

        /// <summary>强制断点：下一次修改一定会单独成为一步撤销（如点击工具栏、切换行）。</summary>
        public void BreakCoalescing()
        {
            _lastEditUtc = DateTime.MinValue;
        }

        public bool Undo()
        {
            if (_undo.Count == 0) return false;

            var current = new Snapshot { Text = _text, Cursor = _cursor };
            var previous = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);

            _redo.Add(current);
            _text = previous.Text;
            _cursor = previous.Cursor;
            _lastEditUtc = DateTime.MinValue;

            Changed?.Invoke();
            return true;
        }

        public bool Redo()
        {
            if (_redo.Count == 0) return false;

            var current = new Snapshot { Text = _text, Cursor = _cursor };
            var next = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);

            _undo.Add(current);
            _text = next.Text;
            _cursor = next.Cursor;
            _lastEditUtc = DateTime.MinValue;

            Changed?.Invoke();
            return true;
        }

        /// <summary>保存成功后调用，清除脏标记。</summary>
        public void MarkSaved()
        {
            _savedText = _text;
            Changed?.Invoke();
        }

        /// <summary>另存为后更新路径。</summary>
        public void Rebind(string path)
        {
            FilePath = path;
            MarkSaved();
        }

        private void PushUndo()
        {
            _undo.Add(new Snapshot { Text = _text, Cursor = _cursor });
            if (_undo.Count > MaxUndoDepth) _undo.RemoveAt(0);
        }
    }
}
