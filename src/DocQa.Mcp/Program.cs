using System.ComponentModel;
using DocQa.Application.Agent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

var builder = Host.CreateApplicationBuilder(args);

// The stdio transport uses standard output for protocol messages, so all logging goes to standard error.
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();

// Read-only on purpose: any program that connects can call these, so they must not be able to write data.
[McpServerToolType]
public static class OrderTools
{
    [McpServerTool, Description("Gets the status of a customer order by its four-digit order number.")]
    public static string GetOrderStatus([Description("Order number, four digits, for example 1002")] string orderId)
        => OrderCatalog.GetStatus(orderId);
}