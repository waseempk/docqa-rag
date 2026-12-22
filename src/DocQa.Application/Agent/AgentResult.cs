namespace DocQa.Application.Agent;

public record AgentResult(string Answer, IReadOnlyList<string> Trace,
    long TokensIn, long TokensOut, decimal CostUsd, long Milliseconds);