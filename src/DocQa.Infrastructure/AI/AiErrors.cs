using System.ClientModel;
using Anthropic.Exceptions;
using Polly.Timeout;

namespace DocQa.Infrastructure.AI;

/// <summary>Turns a failed call into something a person can act on. Never repeats what the service sent back.</summary>
public static class AiErrors
{
    public static int? StatusOf(Exception e) => e switch
    {
        ClientResultException { Status: > 0 } c => c.Status,
        AnthropicApiException a => (int)a.StatusCode,
        _ => null
    };

    /// <summary>Null when the failure has nothing to do with the AI service.</summary>
    public static string? Explain(Exception e) => e is AiNotConfiguredException ? e.Message : StatusOf(e) switch
    {
        401 or 403 => "The AI service refused the key.",
        402 => "The AI account has no credit left.",
        404 => "The AI service doesn't know this model or address.",
        429 => "The AI service is busy, or the account is out of credit.",
        >= 500 => "The AI service has a problem of its own. Try again in a moment.",
        { } status => $"The AI service refused the request (error {status}). The model may not fit this use.",
        null => e is ClientResultException or HttpRequestException or AnthropicIOException or TimeoutRejectedException
            or AggregateException { InnerException: HttpRequestException or ClientResultException }
            ? "The AI service can't be reached."
            : null
    };
}
