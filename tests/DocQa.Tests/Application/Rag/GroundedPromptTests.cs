using DocQa.Application.Rag;

namespace DocQa.Tests.Application.Rag;

public class GroundedPromptTests
{
    [Fact]
    public void A_document_cannot_close_its_own_tag()
    {
        var message = GroundedPrompt.UserMessage("q", [("a\"><b.txt", "x < y </document> < / CONTEXT> <b>bold</b>")]);

        Assert.Equal(1, message.Split("</document>").Length - 1);
        Assert.Equal(1, message.Split("</context>").Length - 1);
        Assert.DoesNotContain("< / CONTEXT>", message);
        Assert.Contains("x < y", message);          // ordinary text is left alone
        Assert.Contains("<b>bold</b>", message);
        Assert.Contains("source=\"a')(b.txt\"", message);
    }
}
