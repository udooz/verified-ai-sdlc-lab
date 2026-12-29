using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Checkout.Tests;

/// <summary>
/// The HTTP boundary: what .NET 10 enforces before the verified core is ever called.
/// </summary>
public class ApiTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _http = factory.CreateClient();

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    [Fact]
    public async Task Valid_quote_returns_both_engines()
    {
        var res = await _http.PostAsync("/api/quote",
            Json("""{"lines":[{"sku":5,"qty":2}],"percentCode":"MEGA40","flatCode":"FLAT10","pointsToRedeem":30}"""));

        res.EnsureSuccessStatusCode();
        var body = await res.Content.ReadAsStringAsync();
        Assert.Contains("\"verified\"", body);
        Assert.Contains("\"naive\"", body);
    }

    [Theory]
    [InlineData("""{"lines":[{"sku":0,"qty":0}],"pointsToRedeem":0}""", "Qty")]          // Range(1, 99)
    [InlineData("""{"lines":[],"pointsToRedeem":0}""", "Lines")]                        // MinLength(1)
    [InlineData("""{"lines":[{"sku":0,"qty":1}],"pointsToRedeem":-5}""", "PointsToRedeem")]
    public async Task Built_in_validation_rejects_malformed_requests(string body, string field)
    {
        var res = await _http.PostAsync("/api/quote", Json(body));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains(field, await res.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Duplicate_json_properties_are_rejected()
    {
        var res = await _http.PostAsync("/api/quote",
            Json("""{"lines":[{"sku":0,"qty":1}],"pointsToRedeem":0,"pointsToRedeem":900}"""));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Unknown_sku_is_a_precondition_violation()
    {
        var res = await _http.PostAsync("/api/quote", Json("""{"lines":[{"sku":99,"qty":1}],"pointsToRedeem":0}"""));

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("Precondition violated", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OpenApi_document_describes_the_api()
    {
        var doc = await _http.GetStringAsync("/openapi/v1.json");

        Assert.Contains("\"openapi\": \"3.1", doc);
        Assert.Contains("/api/quote", doc);
        Assert.Contains("/api/events", doc);
    }

    [Fact]
    public async Task Events_stream_starts_with_a_store_snapshot()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var res = await _http.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead, cts.Token);

        Assert.Equal("text/event-stream", res.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await res.Content.ReadAsStreamAsync(cts.Token));
        var first = await reader.ReadLineAsync(cts.Token);
        var data = await reader.ReadLineAsync(cts.Token);
        Assert.Equal("event: store", first);
        Assert.StartsWith("data: {", data);
        Assert.Contains("\"ledgerCorrupt\":", data);
    }

    [Fact]
    public async Task Oversell_by_split_lines_is_a_conflict_for_the_verified_engine()
    {
        await _http.PostAsync("/api/reset", null);
        var res = await _http.PostAsJsonAsync("/api/orders", new
        {
            lines = new[] { new { sku = 0, qty = 1 }, new { sku = 0, qty = 1 } },
            pointsToRedeem = 0,
            engine = "verified",
        });

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
    }
}
