using System.Net;
using System.Text;
using Metrology.Arshin;
using Metrology.Arshin.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Metrology.Arshin.Tests;

public sealed class ArshinClientTests
{
    [Theory]
    [InlineData("{\"applicable\":null,\"inapplicable\":{}}", false)]
    [InlineData("{\"applicable\":{},\"inapplicable\":null}", true)]
    [InlineData("{\"applicable\":null,\"inapplicable\":null}", null)]
    [InlineData("{}", null)]
    public async Task GetVerificationAsync_NullResultObjectDoesNotImplyApplicability(string vriInfo, bool? expected)
    {
        var response = "{\"result\":{\"vriInfo\":" + vriInfo + "}}";
        var client = CreateClient(new StubHttpMessageHandler(_ => CreateJsonResponse(response)));
        var verification = await client.GetVerificationAsync("1-10001", CancellationToken.None);
        Assert.NotNull(verification);
        Assert.Equal(expected, verification.Applicability);
    }

    [Fact]
    public async Task SearchVerificationsAsync_UsesHistoryRangeAndOffset_AndReturnsAllItems()
    {
        const string json = """
            {"result":{"count":12,"items":[
                {"vri_id":"1-10001","mi_number":"SERIAL"},
                {"vri_id":"1-10002","mi_number":"SERIAL"}
            ]}}
            """;
        var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(json));
        var page = await CreateClient(handler).SearchVerificationsAsync(
            new ArshinVerificationSearchRequest(null, "SERIAL", null, "TYPE",
                VerificationDateFrom: new DateOnly(2000, 1, 1), VerificationDateTo: new DateOnly(2026, 9, 22)),
            10, false, CancellationToken.None);
        Assert.Equal(2, page.Items.Count);
        Assert.Null(page.NextStart);
        var query = Uri.UnescapeDataString(Assert.Single(handler.RequestUris).Query);
        Assert.Contains("start=10", query);
        Assert.Contains("verification_date_start=2000-01-01", query);
        Assert.Contains("verification_date_end=2026-09-22", query);
    }

    [Fact]
    public async Task SearchVerificationsAsync_LoadsDetails_WithoutLosingEquipmentIdentity()
    {
        var handler = new StubHttpMessageHandler(request => CreateJsonResponse(
            request.RequestUri!.AbsolutePath.EndsWith("/vri")
                ? """{"result":{"count":2,"items":[{"vri_id":"1-10001","mi_number":"SERIAL","mit_number":"TYPE","applicability":true}]}}"""
                : """{"result":{"vriInfo":{"applicable":{},"vrfDate":"2026-03-30"},"publication":{"status":"Аннулировано"}}}"""));
        var page = await CreateClient(handler).SearchVerificationsAsync(
            new ArshinVerificationSearchRequest(null, "SERIAL", null), 0, true, CancellationToken.None);
        var item = Assert.Single(page.Items);
        Assert.Equal(1, page.NextStart);
        Assert.Equal("SERIAL", item.SerialNumber);
        Assert.Equal("TYPE", item.MitNumber);
        Assert.True(item.Applicability);
        Assert.Equal("Аннулировано", item.PublicationStatus);
        Assert.Equal(2, handler.RequestUris.Count);
    }

    [Theory]
    [InlineData("{\"result\":{\"count\":1,\"items\":[]}}")]
    [InlineData("{\"error\":\"unavailable\"}")]
    public async Task SearchVerificationsAsync_DoesNotTreatMalformedPageAsNoResults(string json)
    {
        var client = CreateClient(new StubHttpMessageHandler(_ => CreateJsonResponse(json)));
        await Assert.ThrowsAsync<InvalidDataException>(() => client.SearchVerificationsAsync(
            new ArshinVerificationSearchRequest(null, "SERIAL", null), 0, false, CancellationToken.None));
    }

    [Fact]
    public async Task FindVerificationAsync_UsesDocumentedEapiVriQueryAndParsesListItem()
    {
        const string responseJson = """
            {
              "result": {
                "count": 1,
                "start": 0,
                "rows": 1,
                "items": [
                  {
                    "vri_id": "1-507445330",
                    "org_title": "ООО \"ЭКОНОМ-РЕСУРС\"",
                    "mit_number": "69675-17",
                    "mit_title": "Счетчики воды",
                    "mit_notation": "ЭКОМЕРА",
                    "mi_modification": "Экомера-15",
                    "mi_number": "598048919",
                    "verification_date": "19.02.2026",
                    "valid_date": "18.02.2032",
                    "result_docnum": "С-ДМР/19-02-2026/507445330",
                    "applicability": true
                  }
                ]
              }
            }
            """;
        var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(responseJson));
        var client = CreateClient(handler);
        using var cancellationTokenSource = new CancellationTokenSource();

        var result = await client.FindVerificationAsync(
            new ArshinVerificationSearchRequest(
                "С-ДМР/19-02-2026/507445330",
                "598048919",
                new DateTimeOffset(2026, 2, 19, 0, 0, 0, TimeSpan.Zero),
                "69675-17",
                "ЭКОМЕРА",
                "ООО \"ЭКОНОМ-РЕСУРС\""),
            cancellationTokenSource.Token);

        Assert.NotNull(result);
        Assert.Equal("1-507445330", result.ArshinId);
        Assert.Equal("598048919", result.SerialNumber);
        Assert.Equal("69675-17", result.MitNumber);
        Assert.Equal("С-ДМР/19-02-2026/507445330", result.CertificateNumber);
        Assert.Equal(new DateTimeOffset(2026, 2, 19, 0, 0, 0, TimeSpan.Zero), result.VerificationDate);
        Assert.Equal(new DateTimeOffset(2032, 2, 18, 0, 0, 0, TimeSpan.Zero), result.ValidUntil);
        Assert.True(result.Applicability);

        var requestUri = Assert.Single(handler.RequestUris);
        Assert.Equal("/fundmetrology/eapi/vri", requestUri.AbsolutePath);

        var query = Uri.UnescapeDataString(requestUri.Query);
        Assert.Contains("rows=10", query);
        Assert.Contains("start=0", query);
        Assert.Contains("mi_number=598048919", query);
        Assert.Contains("verification_date=2026-02-19", query);
        Assert.Contains("mit_number=69675-17", query);
        Assert.Contains("mit_notation=ЭКОМЕРА", query);
        Assert.Contains("org_title=ООО \"ЭКОНОМ-РЕСУРС\"", query);
        Assert.Contains("result_docnum=С-ДМР/19-02-2026/507445330", query);
        Assert.DoesNotContain("serialNumber", query);
        Assert.DoesNotContain("certificateNumber", query);
    }

    [Fact]
    public async Task GetVerificationAsync_ParsesDocumentedDetailsResponse()
    {
        const string responseJson = """
            {
              "result": {
                "vriInfo": {
                  "organization": "ООО \"ЭКОНОМ-РЕСУРС\"",
                  "vrfDate": "2026-02-19",
                  "validDate": "2032-02-18",
                  "applicable": {
                    "certNum": "С-ДМР/19-02-2026/507445330",
                    "stickerNum": "12345"
                  }
                },
                "publication": {
                  "status": "Опубликовано"
                }
              }
            }
            """;
        var handler = new StubHttpMessageHandler(_ => CreateJsonResponse(responseJson));
        var client = CreateClient(handler);
        using var cancellationTokenSource = new CancellationTokenSource();

        var result = await client.GetVerificationAsync(
            "1-507445330",
            cancellationTokenSource.Token);

        Assert.NotNull(result);
        Assert.Equal("1-507445330", result.ArshinId);
        Assert.Equal("ООО \"ЭКОНОМ-РЕСУРС\"", result.Organization);
        Assert.Equal("С-ДМР/19-02-2026/507445330", result.CertificateNumber);
        Assert.Equal("12345", result.StickerNumber);
        Assert.Equal("Опубликовано", result.PublicationStatus);
        Assert.Equal(new DateTimeOffset(2026, 2, 19, 0, 0, 0, TimeSpan.Zero), result.VerificationDate);
        Assert.Equal(new DateTimeOffset(2032, 2, 18, 0, 0, 0, TimeSpan.Zero), result.ValidUntil);
        Assert.True(result.Applicability);

        var requestUri = Assert.Single(handler.RequestUris);
        Assert.Equal("/fundmetrology/eapi/vri/1-507445330", requestUri.AbsolutePath);
    }

    private static ArshinClient CreateClient(
        HttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://fgis.gost.ru/fundmetrology/eapi/")
        };

        return new ArshinClient(
            httpClient,
            Options.Create(new ArshinOptions
            {
                BaseUrl = "https://fgis.gost.ru/fundmetrology/eapi/",
                RegistryPath = "vri",
                Rows = 10,
                MinRequestIntervalMilliseconds = 100
            }),
            new NoopArshinRequestThrottler(),
            NullLogger<ArshinClient>.Instance);
    }

    private static HttpResponseMessage CreateJsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class NoopArshinRequestThrottler : IArshinRequestThrottler
    {
        public Task WaitAsync(CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public StubHttpMessageHandler(
            Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        public List<Uri> RequestUris { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUris.Add(request.RequestUri!);

            return Task.FromResult(_handler(request));
        }
    }
}
