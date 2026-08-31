using Microsoft.Extensions.Options;

namespace Metrology.Arshin;

public sealed class ArshinRequestThrottler : IArshinRequestThrottler
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private readonly IOptions<ArshinOptions> _options;
    private DateTimeOffset _nextAllowedAtUtc = DateTimeOffset.MinValue;

    public ArshinRequestThrottler(IOptions<ArshinOptions> options)
    {
        _options = options;
    }

    public async Task WaitAsync(CancellationToken cancellationToken)
    {
        await _semaphore.WaitAsync(cancellationToken);

        try
        {
            var now = DateTimeOffset.UtcNow;
            var delay = _nextAllowedAtUtc - now;

            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken);
            }

            _nextAllowedAtUtc = DateTimeOffset.UtcNow.AddMilliseconds(
                _options.Value.MinRequestIntervalMilliseconds);
        }
        finally
        {
            _semaphore.Release();
        }
    }
}
