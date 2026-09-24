namespace Metrology.Arshin.Models;

public sealed record ArshinVerificationPage(
    IReadOnlyList<ArshinVerificationDto> Items,
    int? NextStart);
