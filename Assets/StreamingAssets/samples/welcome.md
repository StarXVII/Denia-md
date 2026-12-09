# 欢迎使用 Denia-md

> 一个用游戏引擎做的 Markdown 阅读器。左边是文件，右边是章节，中间是正文。

> 这是内置的示例文档，用来验证渲染管线是否正常。如果你能看到这句话，说明 Markdown 解析、皮肤令牌、界面外壳三件事都跑通了。

## 支持哪些语法 `markdownnn`

- **粗体**、*斜体*、~~删除线~~、==高亮==、`行内代码`
- 有序列表与无序列表
  - 引用块
- 代码块（带语法高亮）
- 表格
- 分割线
- [链接](https://example.com)

### 无序列表

- 第一项
- 第二项，带 `行内代码`
  - 嵌套项
  - 另一个嵌套项
- 第三项

### 有序列表

1. 打开左侧「当前目录」
2. 点一个 `.md` 文件
3. 右侧章节导航会自动生成

## 代码块

```csharp
public sealed class DocumentSession
{
    public string Path { get; private set; }
    public bool IsDirty { get; private set; }

    public async Task<bool> SaveAsync()
    {
        // 保存逻辑由 IDocumentSource 承担，这里不直接碰 File API
        await using var stream = _source.OpenWrite();
        return true;
    }
}
```

```python
def extract_palette(image, k=6):
    """从一张角色图里提取有限调色盘"""
    pixels = list(image.getdata())
    return kmeans(pixels, k)
```

```json
{
  "schemaVersion": 1,
  "meta": { "id": "denia-cream", "name": "奶油纸张" },
  "palette": { "accent": "#E86A5C" }
}
```

## 表格

| 令牌 | 来源 | 用途 |
|---|---|---|
| `bgMain` | 角色主色 | 大面积画布 |
| `accent` | 强调色 | 交互高亮、进度条 |
| `inkDark` | 最深色 | 轮廓线与正文 |
| `surfaceLight` | 浅色 | 文本框、卡片 |

## 引用与分割线

> 规范里说：基础控件不卡通化，Q 版角色只出现在四个限定区域。
> 这条约束让界面既有个性，又不至于变成玩具。

---

## 下一阶段

M2 会加入：编辑态、格式工具栏真正可用、保存与自动保存、撤销重做。

M3 会加入：伙伴角色、动效、音效、设置页、皮肤管理器。

如果你看到这里，说明长文档滚动也没问题。
