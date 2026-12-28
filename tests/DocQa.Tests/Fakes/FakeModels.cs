using DocQa.Application.AI;

namespace DocQa.Tests.Fakes;

public sealed class FakeModels : IAiModels
{
    public ValueTask<string> EmbeddingModelAsync(CancellationToken ct) => new("Fake:model");
    public ValueTask<decimal> ChatCostAsync(long tokensIn, long tokensOut, CancellationToken ct) => new(0m);
}
