namespace Metrology.Arshin;

public interface IArshinRequestThrottler
{
    Task WaitAsync(CancellationToken cancellationToken);
}
