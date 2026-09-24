using Metrology.Arshin.Models;

namespace Metrology.Arshin;

public interface IArshinClient
{
    Task<ArshinVerificationPage> SearchVerificationsAsync(
        ArshinVerificationSearchRequest request,
        int start,
        bool loadDetails,
        CancellationToken cancellationToken);

    Task<ArshinVerificationDto?> FindVerificationAsync(
        ArshinVerificationSearchRequest request,
        CancellationToken cancellationToken);

    Task<ArshinVerificationDto?> GetVerificationAsync(
        string arshinId,
        CancellationToken cancellationToken);
}
