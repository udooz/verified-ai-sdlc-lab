using System.ComponentModel.DataAnnotations;
using Checkout.Verified;

namespace Checkout.Api;

// Request shapes. The DataAnnotations here are checked by .NET 10's built-in minimal-API
// validation (builder.Services.AddValidation()) before a handler runs, and a failure is a
// 400 ValidationProblem. They describe the SHAPE of a request (ranges, lengths): the
// preconditions of the API. Business rules stay in spec/Checkout.dfy.

/// <summary>One cart line: a catalog SKU and a quantity.</summary>
public record LineRequest(
    [property: Range(0, 10_000)] int Sku,
    [property: Range(1, 99)] int Qty);

/// <summary>A cart with optional stacked coupons and a loyalty-point redemption.</summary>
public record QuoteRequest(
    [property: Required, MinLength(1), MaxLength(50)] List<LineRequest> Lines,
    [property: StringLength(32)] string? PercentCode,
    [property: StringLength(32)] string? FlatCode,
    [property: Range(0, 1_000_000)] long PointsToRedeem);

/// <summary>A cart to place, and which engine places it.</summary>
public record OrderRequest(
    [property: Required, MinLength(1), MaxLength(50)] List<LineRequest> Lines,
    [property: StringLength(32)] string? PercentCode,
    [property: StringLength(32)] string? FlatCode,
    [property: Range(0, 1_000_000)] long PointsToRedeem,
    Engine Engine);

/// <summary>A catalog product with its live stock.</summary>
public record ProductView(int Sku, string Code, string Name, string Category, string Origin, long PriceCents, long Stock);

/// <summary>Both engines' answers for the same cart, so the UI can compare them.</summary>
public record QuoteResponse(
    QuoteResult Verified, NaiveQuote Naive, bool CanReserve, bool NaiveCanReserve,
    bool LedgerCorrupt, long WalletPoints);

/// <summary>Why a request was refused: a business-level conflict, not a malformed request.</summary>
public record ApiError(string Error);
