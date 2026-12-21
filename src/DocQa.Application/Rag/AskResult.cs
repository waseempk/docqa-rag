namespace DocQa.Application.Rag;

public record SourceRef(int N, string Source, int Index, float Score);

public record AskResult(string Answer, IReadOnlyList<SourceRef> Sources,
    long TokensIn, long TokensOut, decimal CostUsd, long Milliseconds);
