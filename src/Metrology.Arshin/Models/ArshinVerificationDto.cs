namespace Metrology.Arshin.Models;

public sealed record ArshinVerificationDto
{
    public string? ArshinId { get; init; }

    public string? CertificateNumber { get; init; }

    public string? SerialNumber { get; init; }

    public string? MitNumber { get; init; }

    public string? MitTitle { get; init; }

    public string? MitNotation { get; init; }

    public string? MiModification { get; init; }

    public DateTimeOffset? VerificationDate { get; init; }

    public DateTimeOffset? ValidUntil { get; init; }

    public bool? Applicability { get; init; }

    public string? Result { get; init; }

    public string? Organization { get; init; }

    public string? StickerNumber { get; init; }

    public string? PublicationStatus { get; init; }
}
