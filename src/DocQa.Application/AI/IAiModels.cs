namespace DocQa.Application.AI;

/// <summary>What the rest of the app needs to know about the models an admin has chosen.</summary>
public interface IAiModels
{
    /// <summary>For example "OpenAI:text-embedding-3-small". Vectors of different models can't be compared.</summary>
    ValueTask<string> EmbeddingModelAsync(CancellationToken ct);

    /// <summary>The approximate price of a chat model call.</summary>
    ValueTask<decimal> ChatCostAsync(long tokensIn, long tokensOut, CancellationToken ct);
}
