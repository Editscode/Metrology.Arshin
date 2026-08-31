using System.ComponentModel.DataAnnotations;

namespace Metrology.Arshin;

public sealed class ArshinOptions
{
    public const string SectionName = "Arshin";

    [Required]
    [Url]
    public required string BaseUrl { get; init; }

    [Required]
    public string RegistryPath { get; init; } = "vri";

    [Range(1, 100)]
    public int Rows { get; init; } = 10;

    public bool LoadDetails { get; init; }

    [Range(100, 60000)]
    public int MinRequestIntervalMilliseconds { get; init; } = 600;

    [Range(1, 300)]
    public int TimeoutSeconds { get; init; } = 30;
}
