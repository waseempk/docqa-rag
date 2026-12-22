using System.Text.RegularExpressions;

namespace DocQa.Application.Agent;

/// <summary>Read-only order lookup, shared by the agent tools and the MCP server.</summary>
public static class OrderCatalog
{
    private static readonly Dictionary<string, string> Orders = new()
    {
        ["1001"] = "Shipped on 2026-12-10",
        ["1002"] = "Processing, expected to ship in 2 days",
        ["1003"] = "Delivered on 2026-12-05"
    };

    // [0-9] rather than \d, which also matches digits from other scripts. \z rather than $, which allows a trailing newline.
    private static readonly Regex FourDigits = new(@"^[0-9]{4}\z", RegexOptions.Compiled);

    public static string GetStatus(string? orderId)
    {
        if (orderId is null || !FourDigits.IsMatch(orderId))
            return "Invalid order number. It must be exactly four digits.";

        return Orders.TryGetValue(orderId, out var status) ? status : "Order not found.";
    }
}