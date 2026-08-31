using Metrology.Arshin.Models;

namespace Metrology.Arshin;

public interface IArshinClient
{
    Task<ArshinVerificationDto?> FindVerificationAsync(
        ArshinVerificationSearchRequest request,
        CancellationToken cancellationToken);

    Task<ArshinVerificationDto?> GetVerificationAsync(
        string arshinId,
        CancellationToken cancellationToken);
}
