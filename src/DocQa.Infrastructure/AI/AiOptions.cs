namespace DocQa.Infrastructure.AI;

/// <summary>A key and, for a local server, its address.</summary>
public record AiConnection(string? ApiKey, string? Endpoint = null)
{
    public override string ToString() => $"AiConnection {{ Endpoint = {Endpoint} }}";   // never the key, in any log
}

/// <summary>A model and its price in US dollars per million tokens.</summary>
public record AiModel(string Provider, string Model, decimal PriceIn, decimal PriceOut)
{
    public string Id => $"{Provider}:{Model}";
    public decimal CostUsd(long tokensIn, long tokensOut) => Application.Rag.Cost.Usd(tokensIn, tokensOut, PriceIn, PriceOut);
}

/// <summary>The settings in use at one moment.</summary>
public record AiSettings(AiModel Chat, AiModel Embeddings, IReadOnlyDictionary<string, AiConnection> Connections)
{
    public AiConnection ConnectionOf(AiModel model) => Connections.GetValueOrDefault(model.Provider) ?? new(null);
}

/// <summary>The message is written for the person who reads it on the screen.</summary>
public class AiNotConfiguredException(string message) : Exception(message);

/// <summary>The model can't or won't look at a picture. Trying again doesn't help.</summary>
public class PictureRefusedException(Exception inner) : Exception("The model did not accept the picture.", inner);
