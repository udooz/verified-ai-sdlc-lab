using System.Text.Json;
using System.Text.Json.Serialization;
using Checkout.Api;
using Checkout.Verified;
using Microsoft.AspNetCore.Http.HttpResults;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Store>();
builder.Services.AddProblemDetails();
builder.Services.AddValidation();   // .NET 10: DataAnnotations on minimal-API parameters → 400 ValidationProblem
builder.Services.AddOpenApi();      // .NET 10: OpenAPI 3.1 document at /openapi/v1.json
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    // .NET 10: reject {"pointsToRedeem":0, "pointsToRedeem":900}. Which duplicate wins is
    // exactly the kind of ambiguity a verified core must never be handed.
    o.SerializerOptions.AllowDuplicateProperties = false;
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// A precondition violated at the trusted boundary is the caller's bug → 400 ProblemDetails.
app.Use(async (ctx, next) =>
{
    try { await next(ctx); }
    catch (ArgumentException ex)
    {
        await TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest,
            title: "Precondition violated").ExecuteAsync(ctx);
    }
    catch (BadHttpRequestException ex) when (!ctx.Response.HasStarted)
    {
        // Unreadable body, e.g. a duplicated property refused by AllowDuplicateProperties = false.
        // (In Development minimal APIs throw this instead of answering 400 themselves.)
        await TypedResults.Problem(ex.InnerException?.Message ?? ex.Message, statusCode: ex.StatusCode,
            title: "Malformed request").ExecuteAsync(ctx);
    }
});

app.MapOpenApi();

var api = app.MapGroup("/api").WithTags("Checkout");

api.MapGet("/catalog", Ok<ProductView[]> (Store s) =>
{
    var stock = s.Stock;
    return TypedResults.Ok(Store.Catalog.Select(p => new ProductView(p.Sku, p.Code, p.Name, p.Category, p.Origin, p.PriceCents, stock[p.Sku])).ToArray());
}).WithSummary("Products with live stock");

api.MapGet("/coupons", () => TypedResults.Ok(Store.Coupons)).WithSummary("Coupon codes; one percentage and one flat coupon may stack");

api.MapGet("/rules", () => TypedResults.Ok(new
{
    PointValueCents = VerifiedCheckout.PointValue,
    VerifiedCheckout.MaxDiscountPct,
    VerifiedCheckout.GstBps,
})).WithSummary("Business constants from the verified core");

api.MapPost("/quote", Ok<QuoteResponse> (QuoteRequest req, Store s) =>
{
    var lines = Store.Price(req.Lines);
    var (percent, flat) = Discounts(req.PercentCode, req.FlatCode);
    var wallet = Math.Max(0, s.Wallet);
    var redeem = Math.Clamp(req.PointsToRedeem, 0, wallet);

    var subtotal = VerifiedCheckout.Subtotal(lines);
    var verified = VerifiedCheckout.Quote(subtotal, percent, flat, wallet, redeem);
    var naive = NaiveCheckout.Quote(subtotal, percent, flat, wallet, redeem);
    var stock = s.Stock;
    var ledgerCorrupt = s.LedgerCorrupt;
    var canReserve = !ledgerCorrupt && VerifiedCheckout.Reserve(stock, lines).Ok;
    var naiveCanReserve = NaiveCheckout.Reserve(stock, [.. lines.Select(l => (l.Sku, l.Qty))]).Ok;

    return TypedResults.Ok(new QuoteResponse(verified, naive, canReserve, naiveCanReserve, ledgerCorrupt, wallet));
}).WithSummary("Quote a cart with both engines");

api.MapPost("/orders", Results<Ok<Order>, Conflict<ApiError>> (OrderRequest req, Store s) =>
{
    var (percent, flat) = Discounts(req.PercentCode, req.FlatCode);
    var result = s.Place(req.Engine, Store.Price(req.Lines), percent, flat, req.PointsToRedeem);
    return result is { Ok: true, Order: { } order }
        ? TypedResults.Ok(order)
        : TypedResults.Conflict(new ApiError(result.Error!));
}).WithSummary("Reserve stock and place an order with the chosen engine");

api.MapGet("/orders", (Store s) => TypedResults.Ok(s.Orders)).WithSummary("Orders, newest first");

api.MapPost("/orders/{id:int}/lines/{line:int}/refund", Results<Ok<Order>, Conflict<ApiError>> (int id, int line, Store s) =>
{
    var result = s.RefundLine(id, line);
    return result is { Ok: true, Order: { } order }
        ? TypedResults.Ok(order)
        : TypedResults.Conflict(new ApiError(result.Error!));
}).WithSummary("Refund one order line");

// .NET 10: Server-Sent Events as a first-class result. Every open browser sees stock,
// wallet and the ledger-corrupt flag change the moment any order or refund lands.
api.MapGet("/events", (Store s, CancellationToken ct) =>
    TypedResults.ServerSentEvents(s.WatchAsync(ct), eventType: "store"))
    .WithSummary("Live store snapshots (text/event-stream)");

api.MapPost("/reset", (Store s) => { s.Reset(); return TypedResults.NoContent(); }).WithSummary("Restore demo state");

app.Run();

static (int Percent, long Flat) Discounts(string? percentCode, string? flatCode) =>
    (Store.FindCoupon(percentCode)?.Percent ?? 0, Store.FindCoupon(flatCode)?.FlatCents ?? 0);

public partial class Program;
