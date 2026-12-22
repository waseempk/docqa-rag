using System.ComponentModel;
using DocQa.Application.Rag;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace DocQa.Application.Agent;

/// <summary>The functions the model may ask us to run. The descriptions are the model's only documentation.</summary>
public class AgentTools(
    IVectorStore store,
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    ITicketStore tickets,
    ILogger<AgentTools> log)
{
    private static readonly HashSet<string> Priorities =
        new(StringComparer.OrdinalIgnoreCase) { "low", "medium", "high" };

    [Description("Searches the store policy documents (returns, shipping, warranty) and returns the most relevant passages with their source file.")]
    public async Task<string> SearchDocuments(
        [Description("What to look for, in plain words")] string query)
    {
        log.LogInformation("tool SearchDocuments query={Query}", query);
        var vector = await embedder.GenerateVectorAsync(query);
        var hits = store.Search(vector, 4);
        return string.Join("\n\n", hits.Select(h => $"(source: {h.Chunk.Source}) {h.Chunk.Text}"));
    }

    [Description("Gets the status of a customer order by its four-digit order number.")]
    public string GetOrderStatus(
        [Description("Order number, four digits, for example 1002")] string orderId)
    {
        log.LogInformation("tool GetOrderStatus orderId={OrderId}", orderId);
        return OrderCatalog.GetStatus(orderId);
    }

    [Description("Prepares a support ticket draft for a person to approve. Call this only when the user explicitly asks for a ticket.")]
    public string CreateTicket(
        [Description("Short summary of the issue, 5 to 200 characters")] string summary,
        [Description("Priority: low, medium or high")] string priority)
    {
        // The model's arguments are untrusted input. Return a clear message so it can correct itself.
        if (!Priorities.Contains(priority))
            return "Invalid priority. Use low, medium or high.";

        if (string.IsNullOrWhiteSpace(summary) || summary.Trim().Length is < 5 or > 200)
            return "Invalid summary. It must be 5 to 200 characters.";

        var id = tickets.CreateDraft(summary.Trim(), priority.ToLowerInvariant());
        log.LogWarning("tool CreateTicket draft={Id} priority={Priority} summary={Summary}", id, priority, summary);

        return $"Draft {id} prepared. It is waiting for a person to approve it. The ticket does not exist yet.";
    }
}