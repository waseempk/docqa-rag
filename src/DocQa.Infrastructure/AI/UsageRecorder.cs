using System.Runtime.CompilerServices;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace DocQa.Infrastructure.AI;

/// <summary>Where a model call comes from.</summary>
public record UsageSource(string Name, Guid? ChatId = null)
{
    public static readonly UsageSource Documents = new("documents");   // the worker, reading files
    public static readonly UsageSource Programs = new("programs");     // calls with an API key
    public static UsageSource Chat(Guid id) => new("chat", id);

    private static readonly AsyncLocal<UsageSource?> Ambient = new();

    /// <summary>For the rest of the current request. It isn't seen by other requests.</summary>
    public static UsageSource? Current { get => Ambient.Value; set => Ambient.Value = value; }
}

/// <summary>Saves the tokens and the cost of every model call.</summary>
public class UsageRecorder(IDbContextFactory<DocQaDbContext> factory, UsageSource fallback, ILogger<UsageRecorder> log)
{
    public async Task SaveAsync(AiModel model, long tokensIn, long tokensOut)
    {
        var source = UsageSource.Current ?? fallback;
        try
        {
            // Not cancelled with the request: the call has been made, so it has to be paid.
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var db = await factory.CreateDbContextAsync(limit.Token);
            db.AiUsage.Add(new AiUsageRow
            {
                At = DateTimeOffset.UtcNow, Source = source.Name, ChatId = source.ChatId,
                Provider = model.Provider, Model = model.Model,
                InputTokens = tokensIn, OutputTokens = tokensOut, CostUsd = model.CostUsd(tokensIn, tokensOut)
            });
            await db.SaveChangesAsync(limit.Token);
        }
        catch (Exception e)
        {
            log.LogError(e, "usage could not be saved: {In} tokens in, {Out} out", tokensIn, tokensOut);   // no reason to lose the answer
        }
    }

    /// <summary>For a server that doesn't report tokens, and for answers that were stopped halfway.</summary>
    public static long Estimate(long characters) => (characters + 3) / 4;
}

public sealed class RecordingChatClient(IChatClient inner, AiModel model, UsageRecorder recorder) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages as IReadOnlyCollection<ChatMessage> ?? messages.ToList();
        var response = await base.GetResponseAsync(list, options, cancellationToken);
        await recorder.SaveAsync(model,
            response.Usage?.InputTokenCount ?? Estimate(list),
            response.Usage?.OutputTokenCount ?? UsageRecorder.Estimate(response.Text.Length));
        return response;
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var list = messages as IReadOnlyCollection<ChatMessage> ?? messages.ToList();
        var usage = new UsageDetails();
        long characters = 0;
        var started = false;
        try
        {
            await foreach (var update in base.GetStreamingResponseAsync(list, options, cancellationToken))
            {
                started = true;
                characters += update.Text.Length;
                foreach (var content in update.Contents.OfType<UsageContent>())
                    usage.Add(content.Details);
                yield return update;
            }
        }
        finally   // also when the reader closes the page halfway
        {
            if (started)
                await recorder.SaveAsync(model,
                    usage.InputTokenCount ?? Estimate(list),
                    Math.Max(usage.OutputTokenCount ?? 0, UsageRecorder.Estimate(usage.OutputTokenCount is > 0 ? 0 : characters)));
        }
    }

    private static long Estimate(IEnumerable<ChatMessage> messages) => UsageRecorder.Estimate(messages.Sum(m => (long)m.Text.Length));
}

public sealed class RecordingEmbeddings(IEmbeddingGenerator<string, Embedding<float>> inner, AiModel model, UsageRecorder recorder)
    : DelegatingEmbeddingGenerator<string, Embedding<float>>(inner)
{
    public override async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = values as IReadOnlyCollection<string> ?? values.ToList();
        var result = await base.GenerateAsync(list, options, cancellationToken);
        await recorder.SaveAsync(model, result.Usage?.InputTokenCount ?? UsageRecorder.Estimate(list.Sum(v => (long)v.Length)), 0);
        return result;
    }
}
