using System.Text.RegularExpressions;
using DocQa.Infrastructure.AI.Providers;

namespace DocQa.Infrastructure.AI;

/// <summary>
/// List prices in US dollars per million tokens, copied on 28 December 2026 from
/// https://developers.openai.com/api/docs/pricing and https://platform.claude.com/docs/en/about-claude/pricing.
/// They only fill in the form: an admin can change the price that is used.
/// </summary>
public static partial class ModelPrices
{
    private static readonly Dictionary<string, (decimal In, decimal Out)> Known = new()
    {
        ["gpt-6.3-astra"] = (8, 40), ["gpt-6.2-sol"] = (2, 10), ["gpt-6.1-terra"] = (1, 5), ["gpt-6-luna"] = (0.10m, 0.50m),
        ["gpt-5.6-sol"] = (5, 30), ["gpt-5.6-terra"] = (2, 12), ["gpt-5.6-luna"] = (0.20m, 1.20m),
        ["gpt-5.5"] = (5, 30), ["gpt-5.4"] = (2.50m, 15), ["gpt-5.4-mini"] = (0.75m, 4.50m), ["gpt-5.4-nano"] = (0.20m, 1.25m),
        ["gpt-4.1"] = (2, 8), ["gpt-4.1-mini"] = (0.40m, 1.60m), ["gpt-4o"] = (2.50m, 10), ["gpt-4o-mini"] = (0.15m, 0.60m),
        ["gpt-6-astra"] = (10, 50), ["gpt-6.2-astra"] = (8, 40), ["gpt-6-sol"] = (2, 10), ["gpt-6.1-sol"] = (2, 10),
        ["gpt-5.5-pro"] = (30, 180), ["gpt-5.4-pro"] = (30, 180), ["gpt-5.3-codex"] = (1.75m, 14), ["gpt-5.2-pro"] = (21, 168),
        ["gpt-5.2"] = (1.75m, 14), ["gpt-5.1"] = (1.25m, 10), ["gpt-5-search-api"] = (1.25m, 10), ["chat-latest"] = (5, 30),
        // OpenAI promises these healthcare prices only until 31 December 2026
        ["gpt-6-astra-healthcare"] = (10, 50), ["gpt-6.2-astra-healthcare"] = (8, 40), ["gpt-6.3-astra-healthcare"] = (8, 40),
        ["gpt-6.1-sol-healthcare"] = (2, 10), ["gpt-6.2-sol-healthcare"] = (2, 10), ["gpt-6.1-terra-healthcare"] = (1, 5),
        ["gpt-6-luna-healthcare"] = (0.10m, 0.50m),
        ["text-embedding-3-small"] = (0.02m, 0), ["text-embedding-3-large"] = (0.13m, 0), ["text-embedding-ada-002"] = (0.10m, 0),
        ["claude-fable-5-2"] = (8, 40), ["claude-opus-5-6"] = (4, 20), ["claude-opus-5-5"] = (4, 20),
        ["claude-sonnet-5-6"] = (2, 10), ["claude-sonnet-5-5"] = (2, 10), ["claude-sonnet-4-6"] = (3, 15),
        ["claude-haiku-5-5"] = (0.10m, 0.50m), ["claude-haiku-4-5"] = (1, 5)
    };

    public static (decimal In, decimal Out)? Find(string provider, string model) =>
        provider == LocalProvider.ProviderName ? (0, 0)
        : Known.TryGetValue(VersionDate().Replace(model, ""), out var price) ? price : null;

    /// <summary>The models on the price list, to show what a provider offers before its key is entered.</summary>
    public static IReadOnlyList<string> ModelsOf(string provider) => provider switch
    {
        AnthropicProvider.ProviderName => Known.Keys.Where(m => m.StartsWith("claude")).ToList(),
        OpenAiProvider.ProviderName => Known.Keys.Where(m => !m.StartsWith("claude")).ToList(),
        _ => []
    };

    // gpt-4o-mini-2024-07-18 costs the same as gpt-4o-mini
    [GeneratedRegex(@"-(\d{8}|\d{4}-\d{2}-\d{2})$")]
    private static partial Regex VersionDate();
}
