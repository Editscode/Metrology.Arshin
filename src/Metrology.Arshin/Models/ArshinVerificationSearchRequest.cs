namespace Metrology.Arshin.Models;

public sealed record ArshinVerificationSearchRequest(
    string? CertificateNumber,
    string? SerialNumber,
    DateTimeOffset? VerificationDate,
    string? MitNumber = null,
    string? MitNotation = null,
    string? OrganizationTitle = null,
    DateOnly? VerificationDateFrom = null,
    DateOnly? VerificationDateTo = null);
