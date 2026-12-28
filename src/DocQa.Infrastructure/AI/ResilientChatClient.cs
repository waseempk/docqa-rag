using System.ClientModel;
using Anthropic.Exceptions;
using Microsoft.Extensions.AI;
using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace DocQa.Infrastructure.AI;

/// <summary>
/// Wraps any IChatClient with retries and a per-attempt timeout.
/// Streaming calls are passed through unchanged, because a stream that has started can't be retried.
/// </summary>
public class ResilientChatClient(IChatClient inner, TimeSpan timeout, bool isHosted) : DelegatingChatClient(inner)
{
    // Retry only faults that can pass: rate limits, server errors, network errors, timeouts.
    // A bad key (401) or a wrong model name (404) will fail every time, so they are not retried.
    private readonly ResiliencePipeline _pipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromSeconds(1),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            ShouldHandle = new PredicateBuilder()
                .Handle<ClientResultException>(CanPass)
                .Handle<AnthropicApiException>(CanPass)
                .Handle<AnthropicIOException>()
                .Handle<HttpRequestException>()
                .Handle<TimeoutRejectedException>()
        })
        .AddTimeout(timeout)   // applies to each attempt, because it sits inside the retry
        .Build();

    private static bool CanPass(Exception e) => AiErrors.StatusOf(e) is 429 or >= 500;

    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var list = messages as IList<ChatMessage> ?? messages.ToList();
        try
        {
            return await _pipeline.ExecuteAsync(
                async token => await InnerClient.GetResponseAsync(list, options, token), cancellationToken);
        }
        // Many local models can't see. Some servers call that a bad request, others an internal error.
        catch (Exception e) when (list.Any(m => m.Contents.OfType<DataContent>().Any())
            && AiErrors.StatusOf(e) is { } status && (status is 400 or 422 || (!isHosted && status >= 500)))
        {
            throw new PictureRefusedException(e);
        }
    }
}
