using DocQa.Application.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace DocQa.Application.Rag;

public class RagService(
    IChatClient chat,
    Retriever retriever,
    RagOptions options,
    IAiModels models,
    ILogger<RagService> log)
{
    public async Task<AskResult> AskAsync(string question, CancellationToken ct)
    {
        var o = options;
        var sw = Stopwatch.StartNew();

        var hits = await retriever.SearchAsync(question, ct);
        var sources = hits.Select((h, i) => new SourceRef(i + 1, h.Chunk.Source, h.Chunk.Index, h.Score)).ToList();

        // Cheap exit: nothing close enough, so don't pay for a model call.
        var best = hits.Count > 0 ? hits[0].Score : 0f;
        if (best < o.MinScore)
        {
            log.LogInformation("ask skipped model bestScore={Best} minScore={Min} ms={Ms}",
                best, o.MinScore, sw.ElapsedMilliseconds);
            return new AskResult(GroundedPrompt.NoAnswer, sources, 0, 0, 0m, sw.ElapsedMilliseconds);
        }

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, GroundedPrompt.Instructions),
            new(ChatRole.User, GroundedPrompt.UserMessage(question, hits.Select(h => (h.Chunk.Source, h.Chunk.Text))))
        };

        var chatOptions = new ChatOptions { Temperature = 0f, MaxOutputTokens = o.MaxOutputTokens };

        // Retries and the per-attempt timeout are handled by the chat client itself (see Infrastructure).
        var response = await chat.GetResponseAsync(messages, chatOptions, ct);

        var answerText = GroundedPrompt.RemoveLinks(response.Text);

        long tokensIn = response.Usage?.InputTokenCount ?? 0;
        long tokensOut = response.Usage?.OutputTokenCount ?? 0;
        var cost = await models.ChatCostAsync(tokensIn, tokensOut, ct);

        log.LogInformation(
            "ask chunks={Chunks} bestScore={Best} tokensIn={In} tokensOut={Out} costUsd={Cost} ms={Ms}",
            hits.Count, best, tokensIn, tokensOut, cost, sw.ElapsedMilliseconds);

        return new AskResult(answerText, sources, tokensIn, tokensOut, cost, sw.ElapsedMilliseconds);
    }
}
