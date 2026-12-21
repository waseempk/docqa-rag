using System.ClientModel;
using Microsoft.Extensions.AI;
using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace DocQa.Infrastructure.AI;

/// <summary>
/// Wraps any IChatClient with retries and a per-attempt timeout.
/// Streaming calls are passed through unchanged, because a stream that has started can't be retried.
/// </summary>
public class ResilientChatClient(IChatClient inner) : DelegatingChatClient(inner)
{
    // Retry only faults that can pass: rate limits, server errors, network errors, timeouts.
    // A bad key (401) or a wrong model name (404) will fail every time, so they are not retried.
    private static readonly ResiliencePipeline Pipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromSeconds(1),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            ShouldHandle = new PredicateBuilder()
                .Handle<ClientResultException>(e => e.Status == 429 || e.Status >= 500)
                .Handle<HttpRequestException>()
                .Handle<TimeoutRejectedException>()
        })
        .AddTimeout(TimeSpan.FromSeconds(30))   // applies to each attempt, because it sits inside the retry
        .Build();

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var list = messages as IList<ChatMessage> ?? messages.ToList();
        return await Pipeline.ExecuteAsync(
            async token => await InnerClient.GetResponseAsync(list, options, token), cancellationToken);
    }
}
