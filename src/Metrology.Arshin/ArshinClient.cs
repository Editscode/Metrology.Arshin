using System.Globalization;
using System.Net;
using System.Diagnostics.CodeAnalysis;
using Metrology.Arshin.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json.Linq;
using RestSharp;

namespace Metrology.Arshin;

public sealed class ArshinClient : IArshinClient
{
    private readonly RestClient _restClient;
    private readonly IOptions<ArshinOptions> _options;
    private readonly IArshinRequestThrottler _throttler;
    private readonly ILogger<ArshinClient> _logger;

    public ArshinClient(
        HttpClient httpClient,
        IOptions<ArshinOptions> options,
        IArshinRequestThrottler throttler,
        ILogger<ArshinClient> logger)
    {
        var restClientOptions = httpClient.BaseAddress is null
            ? new RestClientOptions()
            : new RestClientOptions
            {
                BaseUrl = httpClient.BaseAddress
            };

        _restClient = new RestClient(
            httpClient,
            restClientOptions,
            disposeHttpClient: false);
        _options = options;
        _throttler = throttler;
        _logger = logger;
    }

    public async Task<ArshinVerificationPage> SearchVerificationsAsync(
        ArshinVerificationSearchRequest request,
        int start,
        bool loadDetails,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        if (start > 99999)
        {
            throw new ArgumentOutOfRangeException(nameof(start), "Arshin supports offsets up to 99999. Narrow the date range.");
        }

        var response = await SendGetAsync(BuildSearchRequest(_options.Value, request, start), request, cancellationToken);
        var root = ReadJsonRoot(response);
        if (root is null
            || !TryGetProperty(root, "result", out var result)
            || !TryGetProperty(result, "items", out var items)
            || items is not JArray array
            || !TryGetProperty(result, "count", out var countToken)
            || countToken.Type != JTokenType.Integer)
        {
            throw new InvalidDataException("Arshin returned an invalid search page.");
        }

        var count = countToken.Value<int>();
        if (count < 0 || (array.Count == 0 && start < count))
        {
            throw new InvalidDataException("Arshin returned an incomplete search page.");
        }

        var verifications = new List<ArshinVerificationDto>();
        foreach (var item in array)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var verification = ReadListItem(item)
                ?? throw new InvalidDataException("Arshin returned an invalid verification.");
            if (loadDetails && !string.IsNullOrWhiteSpace(verification.ArshinId))
            {
                var details = await GetVerificationAsync(verification.ArshinId, cancellationToken)
                    ?? throw new InvalidDataException($"Arshin details are unavailable for {verification.ArshinId}.");
                verification = Merge(verification, details);
            }

            verifications.Add(verification);
        }

        var next = checked(start + array.Count);
        return new ArshinVerificationPage(verifications, next < count ? next : null);
    }

    public async Task<ArshinVerificationDto?> FindVerificationAsync(
        ArshinVerificationSearchRequest request,
        CancellationToken cancellationToken)
    {
        var restRequest = BuildSearchRequest(
            _options.Value,
            request);

        var response = await SendGetAsync(
            restRequest,
            request,
            cancellationToken);

        var root = ReadJsonRoot(response);

        if (root is null)
        {
            return null;
        }

        var verification = ReadFirstListItem(root);

        if (verification is null)
        {
            return null;
        }

        if (!_options.Value.LoadDetails || string.IsNullOrWhiteSpace(verification.ArshinId))
        {
            return verification;
        }

        var details = await GetVerificationAsync(
            verification.ArshinId,
            cancellationToken);

        return details is null
            ? verification
            : Merge(verification, details);
    }

    public async Task<ArshinVerificationDto?> GetVerificationAsync(
        string arshinId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(arshinId))
        {
            throw new ArgumentException(
                "Arshin verification id is required.",
                nameof(arshinId));
        }

        var request = new RestRequest(
            string.Concat(
                TrimSlashes(_options.Value.RegistryPath),
                "/",
                Uri.EscapeDataString(arshinId)),
            Method.Get);

        var response = await SendGetAsync(
            request,
            searchRequest: null,
            cancellationToken);

        var root = ReadJsonRoot(response);

        return root is null
            ? null
            : ReadDetails(root, arshinId);
    }

    private async Task<RestResponse> SendGetAsync(
        RestRequest request,
        ArshinVerificationSearchRequest? searchRequest,
        CancellationToken cancellationToken)
    {
        await _throttler.WaitAsync(cancellationToken);

        var response = await _restClient.ExecuteGetAsync(
            request,
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return response;
        }

        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableContent)
        {
            _logger.LogWarning(
                "Arshin rejected verification request. StatusCode: {StatusCode}, RequestUri: {RequestUri}, CertificateNumber: {CertificateNumber}, SerialNumber: {SerialNumber}, MitNumber: {MitNumber}",
                response.StatusCode,
                request.Resource,
                searchRequest?.CertificateNumber,
                searchRequest?.SerialNumber,
                searchRequest?.MitNumber);

            throw new HttpRequestException(
                "Arshin rejected verification request.",
                inner: null,
                statusCode: response.StatusCode);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                response.ErrorMessage ?? "Arshin request failed.",
                response.ErrorException,
                GetStatusCodeOrNull(response.StatusCode));
        }

        return response;
    }

    private static JToken? ReadJsonRoot(RestResponse response)
    {
        if (response.StatusCode == HttpStatusCode.NotFound
            || response.ContentLength == 0)
        {
            return null;
        }

        var content = response.Content;

        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        return JToken.Parse(content);
    }

    private static RestRequest BuildSearchRequest(
        ArshinOptions options,
        ArshinVerificationSearchRequest searchRequest,
        int start = 0)
    {
        if (string.IsNullOrWhiteSpace(searchRequest.SerialNumber)
            && string.IsNullOrWhiteSpace(searchRequest.CertificateNumber))
        {
            throw new ArgumentException(
                "Arshin verification search requires SerialNumber or CertificateNumber.",
                nameof(searchRequest));
        }

        var request = new RestRequest(
            TrimSlashes(options.RegistryPath),
            Method.Get);

        request.AddQueryParameter(
            "rows",
            options.Rows.ToString(CultureInfo.InvariantCulture));
        request.AddQueryParameter("start", start.ToString(CultureInfo.InvariantCulture));

        if (searchRequest.VerificationDateFrom is { } from)
        {
            request.AddQueryParameter("verification_date_start", from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        if (searchRequest.VerificationDateTo is { } to)
        {
            request.AddQueryParameter("verification_date_end", to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        AddIfNotBlank(request, "mi_number", searchRequest.SerialNumber);
        AddIfNotBlank(request, "result_docnum", searchRequest.CertificateNumber);
        AddIfNotBlank(request, "mit_number", searchRequest.MitNumber);
        AddIfNotBlank(request, "mit_notation", searchRequest.MitNotation);
        AddIfNotBlank(request, "org_title", searchRequest.OrganizationTitle);

        if (searchRequest.VerificationDate is not null)
        {
            request.AddQueryParameter(
                "verification_date",
                searchRequest.VerificationDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        return request;
    }

    private static ArshinVerificationDto? ReadFirstListItem(JToken root)
    {
        if (!TryGetProperty(root, "result", out var result)
            || !TryGetProperty(result, "items", out var items)
            || items is not JArray itemArray)
        {
            return null;
        }

        foreach (var item in itemArray)
        {
            return ReadListItem(item);
        }

        return null;
    }

    private static ArshinVerificationDto? ReadListItem(JToken item)
    {
        if (item is not JObject)
        {
            return null;
        }

        var arshinId = GetString(item, "vri_id");
        var certificateNumber = GetString(item, "result_docnum");
        var serialNumber = GetString(item, "mi_number");
        var verificationDate = GetDate(item, "verification_date");
        var validUntil = GetDate(item, "valid_date");
        var applicability = GetBool(item, "applicability");

        if (string.IsNullOrWhiteSpace(arshinId)
            && string.IsNullOrWhiteSpace(certificateNumber)
            && string.IsNullOrWhiteSpace(serialNumber))
        {
            return null;
        }

        return new ArshinVerificationDto
        {
            ArshinId = arshinId,
            CertificateNumber = certificateNumber,
            SerialNumber = serialNumber,
            MitNumber = GetString(item, "mit_number"),
            MitTitle = GetString(item, "mit_title"),
            MitNotation = GetString(item, "mit_notation"),
            MiModification = GetString(item, "mi_modification"),
            VerificationDate = verificationDate,
            ValidUntil = validUntil,
            Applicability = applicability,
            Result = applicability switch
            {
                true => "Applicable",
                false => "Inapplicable",
                null => null
            },
            Organization = GetString(item, "org_title"),
            StickerNumber = GetString(item, "sticker_num")
        };
    }

    private static ArshinVerificationDto? ReadDetails(
        JToken root,
        string arshinId)
    {
        if (!TryGetProperty(root, "result", out var result)
            || !TryGetProperty(result, "vriInfo", out var vriInfo))
        {
            return null;
        }

        string? certificateNumber = null;
        string? stickerNumber = null;

        var isApplicable = TryGetProperty(vriInfo, "applicable", out var applicable)
            && applicable is JObject;
        if (isApplicable)
        {
            certificateNumber = GetString(applicable!, "certNum");
            stickerNumber = GetString(applicable!, "stickerNum");
        }

        var isInapplicable = TryGetProperty(vriInfo, "inapplicable", out var inapplicable)
            && inapplicable is JObject;
        var noticeNumber = isInapplicable
            ? GetString(inapplicable!, "noticeNum")
            : null;

        var publicationStatus = TryGetProperty(result, "publication", out var publication)
            ? GetString(publication, "status")
            : null;

        return new ArshinVerificationDto
        {
            ArshinId = arshinId,
            CertificateNumber = certificateNumber ?? noticeNumber,
            VerificationDate = GetDate(vriInfo, "vrfDate"),
            ValidUntil = GetDate(vriInfo, "validDate"),
            Applicability = isApplicable ? true : isInapplicable ? false : null,
            Result = isApplicable ? "Applicable" : isInapplicable ? "Inapplicable" : null,
            Organization = GetString(vriInfo, "organization"),
            StickerNumber = stickerNumber,
            PublicationStatus = publicationStatus
        };
    }

    private static ArshinVerificationDto Merge(
        ArshinVerificationDto listItem,
        ArshinVerificationDto details) =>
        details with
        {
            SerialNumber = details.SerialNumber ?? listItem.SerialNumber,
            MitNumber = details.MitNumber ?? listItem.MitNumber,
            MitTitle = details.MitTitle ?? listItem.MitTitle,
            MitNotation = details.MitNotation ?? listItem.MitNotation,
            MiModification = details.MiModification ?? listItem.MiModification,
            CertificateNumber = details.CertificateNumber ?? listItem.CertificateNumber,
            VerificationDate = details.VerificationDate ?? listItem.VerificationDate,
            ValidUntil = details.ValidUntil ?? listItem.ValidUntil,
            Applicability = details.Applicability ?? listItem.Applicability,
            Result = details.Result ?? listItem.Result,
            Organization = details.Organization ?? listItem.Organization,
            StickerNumber = details.StickerNumber ?? listItem.StickerNumber
        };

    private static void AddIfNotBlank(
        RestRequest request,
        string name,
        string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            request.AddQueryParameter(name, value);
        }
    }

    private static HttpStatusCode? GetStatusCodeOrNull(HttpStatusCode statusCode) =>
        statusCode == 0 ? null : statusCode;

    private static string? GetString(
        JToken element,
        string propertyName)
    {
        if (!TryGetProperty(element, propertyName, out var property))
        {
            return null;
        }

        return property.Type switch
        {
            JTokenType.String => property.Value<string>(),
            JTokenType.Integer or JTokenType.Float => GetInvariantString(property),
            JTokenType.Boolean => property.Value<bool>() ? "true" : "false",
            _ => null
        };
    }

    private static bool? GetBool(
        JToken element,
        string propertyName)
    {
        if (!TryGetProperty(element, propertyName, out var property))
        {
            return null;
        }

        return property.Type switch
        {
            JTokenType.Boolean => property.Value<bool>(),
            JTokenType.Integer => property.Value<int?>() is { } value ? value != 0 : null,
            JTokenType.String => bool.TryParse(property.Value<string>(), out var value) ? value : null,
            _ => null
        };
    }

    private static DateTimeOffset? GetDate(
        JToken element,
        string propertyName)
    {
        var value = GetString(element, propertyName);

        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParseExact(
                value,
                "dd.MM.yyyy",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            return new DateTimeOffset(
                date.ToDateTime(TimeOnly.MinValue),
                TimeSpan.Zero);
        }

        if (DateOnly.TryParseExact(
                value,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date))
        {
            return new DateTimeOffset(
                date.ToDateTime(TimeOnly.MinValue),
                TimeSpan.Zero);
        }

        if (DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var dateTimeOffset))
        {
            return dateTimeOffset;
        }

        return null;
    }

    private static bool TryGetProperty(
        JToken element,
        string propertyName,
        [NotNullWhen(true)] out JToken? property)
    {
        if (element is JObject jsonObject)
        {
            foreach (var candidate in jsonObject.Properties())
            {
                if (string.Equals(
                        candidate.Name,
                        propertyName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    property = candidate.Value;
                    return true;
                }
            }
        }

        property = null;
        return false;
    }

    private static string GetInvariantString(JToken token)
    {
        if (token is JValue { Value: IFormattable value })
        {
            return value.ToString(
                format: null,
                CultureInfo.InvariantCulture);
        }

        return token.ToString();
    }

    private static string TrimSlashes(string value) =>
        value.Trim('/');
}
