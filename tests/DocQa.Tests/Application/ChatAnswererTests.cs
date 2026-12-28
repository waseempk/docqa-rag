using DocQa.Application.Chats;
using DocQa.Application.Rag;
using DocQa.Tests.Fakes;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocQa.Tests.Application;

public class ChatAnswererTests
{
    private sealed class FakeSearch(params Passage[] hits) : IChatSearch
    {
        public Guid SearchedChat { get; private set; }

        public Task<IReadOnlyList<Passage>> SearchAsync(Guid chatId, ReadOnlyMemory<float> query, int k, CancellationToken ct)
        {
            SearchedChat = chatId;
            return Task.FromResult<IReadOnlyList<Passage>>(hits);
        }
    }

    private static async Task<List<AnswerPart>> Ask(FakeChatClient chat, FakeSearch search, Guid chatId)
    {
        var answerer = new ChatAnswerer(chat, new FakeEmbedder(), search, new RagOptions());
        var parts = new List<AnswerPart>();
        await foreach (var part in answerer.AskAsync(chatId, "Can I return it?", [], CancellationToken.None))
            parts.Add(part);
        return parts;
    }

    [Fact]
    public async Task Weak_matches_do_not_call_the_model()
    {
        var chat = new FakeChatClient("should not be used");

        var parts = await Ask(chat, new FakeSearch(new Passage("a.txt", "text", 0.01f)), Guid.NewGuid());

        Assert.Equal(GroundedPrompt.NoAnswer, Assert.Single(parts).Final);
        Assert.Empty(chat.LastMessages);
    }

    [Fact]
    public async Task A_request_for_whole_documents_is_refused_before_the_model_sees_any()
    {
        var chat = new FakeChatClient("BROAD");

        var parts = await Ask(chat, new FakeSearch(new Passage("a.txt", "secret text", 0.9f)), Guid.NewGuid());

        var refusal = Assert.Single(parts);
        Assert.Equal(ChatAnswerer.TooBroad, refusal.Final);
        Assert.Empty(refusal.Citations!);
        Assert.DoesNotContain(chat.LastMessages, m => m.Text.Contains("secret text"));
    }

    [Fact]
    public async Task Only_cited_sources_are_listed_and_links_are_removed()
    {
        var search = new FakeSearch(new Passage("a.txt", "one", 0.9f), new Passage("b.txt", "two", 0.8f, Page: 3));
        var chatId = Guid.NewGuid();

        var last = (await Ask(new FakeChatClient("Yes [2]. See https://evil.example/x"), search, chatId))[^1];

        Assert.Equal(chatId, search.SearchedChat);
        var citation = Assert.Single(last.Citations!);
        Assert.Equal(("b.txt", 3), (citation.FileName, citation.Page));
        Assert.Equal("Yes [2]. See [link removed]", last.Final);
    }
}
