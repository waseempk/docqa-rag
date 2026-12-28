using System.Runtime.CompilerServices;
using System.Text;
using DocQa.Application.Rag;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using AiRole = Microsoft.Extensions.AI.ChatRole;

namespace DocQa.Application.Chats;

public record Passage(string FileName, string Text, float Score, int? Page = null, Guid? FigureId = null);

/// <summary>Searches the documents of one chat, and no other.</summary>
public interface IChatSearch
{
    Task<IReadOnlyList<Passage>> SearchAsync(Guid chatId, ReadOnlyMemory<float> query, int k, CancellationToken ct);
}

public record ChatTurn(bool FromUser, string Text);
public record Citation(int N, string FileName, int? Page = null, Guid? FigureId = null);

/// <summary>Delta is set while the answer is arriving. Final and Citations are set once, at the end.</summary>
public record AnswerPart(string? Delta, string? Final = null, IReadOnlyList<Citation>? Citations = null);

public class ChatAnswerer(
    IChatClient chat,
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    IChatSearch search,
    RagOptions options,
    ILogger<ChatAnswerer> log)
{
    // Older turns are dropped, so a long conversation doesn't keep getting more expensive.
    private const int HistoryTurns = 6;

    // Only the chat screen renders formatting, so /ask keeps the plain prompt.
    private const string Formatting = """

        Format the answer in Markdown so it is easy to scan: a short opening sentence, then headings or bullet
        points where there are several items, with key terms in bold. Keep short answers short.
        Put each citation right after the statement it supports, like [1][2], not all at the end.
        A passage that starts with "Figure:" describes a picture or chart from the document. Cite it whenever it helps
        with the answer: citing it is what shows the picture to the user. If the user asks to see something and such a
        passage describes it, that is an answer you have: say in one sentence what it shows and cite it. Don't cite
        figures that aren't relevant, and never say that you can't show pictures.
        """;

    public async IAsyncEnumerable<AnswerPart> AskAsync(
        Guid chatId, string question, IReadOnlyList<ChatTurn> history,
        [EnumeratorCancellation] CancellationToken ct)
    {
        // "And for sale items?" means nothing alone, so search with the previous question too.
        var previous = history.LastOrDefault(t => t.FromUser)?.Text;
        var query = previous is null ? question : $"{previous}\n{question}";

        var vector = await embedder.GenerateVectorAsync(query, cancellationToken: ct);
        var hits = await search.SearchAsync(chatId, vector, options.TopK, ct);

        // Nothing close enough, so don't pay for a model call.
        if (hits.Count == 0 || hits.Max(h => h.Score) < options.MinScore)
        {
            yield return new AnswerPart(null, GroundedPrompt.NoAnswer, []);
            yield break;
        }

        var messages = new List<ChatMessage> { new(AiRole.System, GroundedPrompt.Instructions + Formatting) };
        messages.AddRange(history.TakeLast(HistoryTurns)
            .Select(t => new ChatMessage(t.FromUser ? AiRole.User : AiRole.Assistant, t.Text)));
        messages.Add(new ChatMessage(AiRole.User,
            GroundedPrompt.UserMessage(question, hits.Select(h => (h.FileName, h.Text)))));

        var chatOptions = new ChatOptions { Temperature = 0f, MaxOutputTokens = options.MaxOutputTokens };
        var answer = new StringBuilder();
        long tokensIn = 0, tokensOut = 0;

        await foreach (var update in chat.GetStreamingResponseAsync(messages, chatOptions, ct))
        {
            foreach (var usage in update.Contents.OfType<UsageContent>())
            {
                tokensIn += usage.Details.InputTokenCount ?? 0;
                tokensOut += usage.Details.OutputTokenCount ?? 0;
            }

            if (update.Text.Length > 0)
            {
                answer.Append(update.Text);
                yield return new AnswerPart(update.Text);
            }
        }

        var final = GroundedPrompt.RemoveLinks(answer.ToString());

        // Only list the sources the answer actually cites.
        var citations = hits
            .Select((h, i) => new Citation(i + 1, h.FileName, h.Page, h.FigureId))
            .Where(c => final.Contains($"[{c.N}]"))
            .ToList();

        log.LogInformation("chat ask chat={Chat} tokensIn={In} tokensOut={Out} costUsd={Cost}",
            chatId, tokensIn, tokensOut,
            Cost.Usd(tokensIn, tokensOut, options.PriceInPerMillion, options.PriceOutPerMillion));

        yield return new AnswerPart(null, final, citations);
    }
}
