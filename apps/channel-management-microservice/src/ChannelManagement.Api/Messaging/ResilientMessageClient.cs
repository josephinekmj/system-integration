using System.Diagnostics.Metrics;
using EasyNetQ;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

namespace ChannelManagement.Api.Messaging;

public sealed class ResilientMessageClient : IMessageClient
{
    public const string MeterName = "ChannelManagement.Messaging";
    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> PublishFailed =
        Meter.CreateCounter<long>("events_publish_failed");

    private readonly IMessageClient _inner;
    private readonly ILogger<ResilientMessageClient> _logger;
    private readonly ResiliencePipeline _pipeline;


    public ResilientMessageClient(IMessageClient inner, ILogger<ResilientMessageClient> logger)
    {
        _inner = inner;
        _logger = logger;

        // Which failures count as "the broker is in trouble"?
        // - BrokenCircuitException: circuit already open -> retrying it is pointless
        // - EasyNetQResponderException: the broker worked fine, the *responder* answered with
        //   an error. Retrying won't fix that, and it says nothing about the broker's health.
        var brokerFailure = new PredicateBuilder()
            .Handle<Exception>(ex => ex is not BrokenCircuitException
                                        and not EasyNetQResponderException);

        // Order matters: first added = outermost.
        // Retry -> wraps -> Circuit breaker -> wraps -> Timeout (per attempt)
        _pipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = brokerFailure,
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromMilliseconds(200),
                BackoffType = DelayBackoffType.Exponential, // ~200ms, 400ms, 800ms
                UseJitter = true,                           // avoid synchronized retry storms
                OnRetry = args =>
                {
                    _logger.LogWarning(args.Outcome.Exception,
                        "Broker call attempt {Attempt} failed, retrying in {Delay}",
                        args.AttemptNumber + 1, args.RetryDelay);
                    return default;
                }
            })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                ShouldHandle = brokerFailure,
                FailureRatio = 0.5,                          // open when 50% of calls fail...
                MinimumThroughput = 3,                       // ...given at least 5 calls...
                SamplingDuration = TimeSpan.FromSeconds(60), // ...within 30 seconds
                BreakDuration = TimeSpan.FromSeconds(15),    // stay open 15s, then let one trial call through
                OnOpened = args =>
                {
                    _logger.LogError("Broker circuit OPENED for {Duration}", args.BreakDuration);
                    return default;
                },
                OnClosed = _ =>
                {
                    _logger.LogInformation("Broker circuit closed - RabbitMQ reachable again");
                    return default;
                }
            })
            // Per attempt. Must stay below EasyNetQ's own RPC timeout (10s by default),
            // otherwise EasyNetQ times out first and this policy never kicks in.
            .AddTimeout(TimeSpan.FromSeconds(5))
            .Build();
    }

    /// <summary>
    /// Publish = "tell others something happened". If it still fails after retries we
    /// FALL BACK to logging + a metric instead of throwing: the DB change has already been
    /// saved, so turning the request into a 500 would report a failure for something that
    /// actually happened. The event is lost - proper fix is a transactional outbox.
    /// </summary>
    public async Task PublishAsync<TMessage>(TMessage message, CancellationToken cancellationToken = default)
        where TMessage : class
    {
        try
        {
            await _pipeline.ExecuteAsync(
                async token => await _inner.PublishAsync(message, token),
                cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            PublishFailed.Add(1, new KeyValuePair<string, object?>("event", typeof(TMessage).Name));
            _logger.LogError(ex, "Could not publish {EventType} after retries; event dropped",
                typeof(TMessage).Name);
        }
    }

    /// <summary>
    /// Request = "I need an answer". No fallback here: the caller must know it got no answer,
    /// so after retries the exception is rethrown. Queries are read-only, so retrying is safe.
    /// </summary>
    public async Task<TResponse> RequestAsync<TRequest, TResponse>(TRequest request, CancellationToken ct = default)
        where TRequest : class where TResponse : class
        => await _pipeline.ExecuteAsync(
            async token => await _inner.RequestAsync<TRequest, TResponse>(request, token),
            ct);

    // Subscribe/Respond are one-off registrations at startup, not per-request calls.
    // Their failure handling lives in the code that registers them (see ChannelQueryResponder).
    public Task SubscribeAsync<T>(string subscriptionId, Func<T, Task> handler, CancellationToken ct = default)
        where T : class
        => _inner.SubscribeAsync(subscriptionId, handler, ct);

    public Task RespondAsync<TRequest, TResponse>(Func<TRequest, Task<TResponse>> handler, CancellationToken ct = default)
        where TRequest : class where TResponse : class
        => _inner.RespondAsync(handler, ct);
}
