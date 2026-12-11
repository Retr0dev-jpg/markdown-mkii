using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class MarkdownFenceTests
{
    [Fact]
    public void A_Fence_In_A_List_Item_Closes_Relative_To_The_Item()
    {
        const string text = "1. x\n   ```\n   code\n    ```\n- [ ] card";
        Assert.Equal([new FenceRange(1, 3)], FenceFold.Ranges(text));
        Assert.Contains(MarkdownKanban.Extract(text).SelectMany(column => column.Cards), card => card.Title == "card");
    }

    [Fact]
    public void A_Fence_Indented_Inside_A_Nested_Item_Is_Code()
    {
        const string text = "- step\n    ```bash\n    - [ ] not a card\n    ```\n- [ ] real";
        Assert.Equal([new FenceRange(1, 3)], FenceFold.Ranges(text));
        Assert.Equal(["real"], MarkdownKanban.Extract(text).SelectMany(column => column.Cards).Select(card => card.Title));
        Assert.Equal([new FenceRange(0, 2)], FenceFold.Ranges("- ```js\n  code\n  ```\nafter"));
    }

    [Fact]
    public void A_Fence_In_A_Block_Quote_Is_Code()
    {
        Assert.Equal([new FenceRange(0, 2)], FenceFold.Ranges("> ```\n> - [ ] quoted\n> ```\ntext"));
        Assert.Equal([new FenceRange(1, 3)], FenceFold.Ranges("> [!note]\n>```js\n> code\n>```"));
    }

    [Fact]
    public void A_Quoted_Fence_Ends_With_Its_Quote()
    {
        const string text = "> ```\n> pasted snippet\n\n## Todo\n- [ ] write tests\n";
        Assert.Equal(["write tests"], MarkdownKanban.Extract(text).SelectMany(column => column.Cards).Select(card => card.Title));
        var caret = text.IndexOf("tests", StringComparison.Ordinal) + "tests".Length;
        Assert.Equal(text.Insert(caret, "\n- [ ] "), MarkdownEditing.ContinueBlockOnEnter(text, caret)?.Text);
        Assert.Empty(FenceFold.Ranges(text));
        Assert.Empty(FenceFold.Ranges("> ```\n> a\n\n> b\n> ```\n"));
        Assert.Empty(FenceFold.Ranges("> ```\n> a\nlazy\n```"));
        Assert.Equal([new FenceRange(2, 4)], FenceFold.Ranges("> ```\n> x\n```\ny\n```\n"));
        Assert.Equal([new FenceRange(3, 4)], FenceFold.Ranges(">> ```\n>> x\n> y\n> ```\n> ```"));
    }

    [Fact]
    public void Indented_Code_And_Quote_Lines_Inside_Code_Stay_What_They_Are()
    {
        Assert.Empty(FenceFold.Ranges("    ```\ntext\n    ```"));
        Assert.Empty(FenceFold.Ranges("- item\n\nParagraph\n\n    ```\n    x\n    ```"));
        Assert.Equal([new FenceRange(0, 3)], FenceFold.Ranges("```\n> ```\ncode\n```"));
        Assert.Equal([new FenceRange(0, 2)], FenceFold.Ranges("```\n    ```\n```"));
    }
}
