using Mercora.Domain.Common;
using Mercora.Domain.Enums;

namespace Mercora.Domain.Entities;

public sealed class AlertDelivery : Entity<Guid>
{
    private const int MaxErrorLength = 1000;

    private AlertDelivery()
    {
    }

    private AlertDelivery(
        Guid id,
        Guid alertRuleId,
        Guid organizationId,
        long listingPricePeriodId,
        Guid storeListingId,
        Guid? canonicalProductId,
        string payloadJson,
        DateTimeOffset now)
    {
        Id = id;
        AlertRuleId = alertRuleId;
        OrganizationId = organizationId;
        ListingPricePeriodId = listingPricePeriodId;
        StoreListingId = storeListingId;
        CanonicalProductId = canonicalProductId;
        Status = AlertDeliveryStatus.Pending;
        PayloadJson = payloadJson;
        AttemptCount = 0;
        NextAttemptAt = now;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid AlertRuleId { get; private set; }

    public Guid OrganizationId { get; private set; }

    public long ListingPricePeriodId { get; private set; }

    public Guid StoreListingId { get; private set; }

    public Guid? CanonicalProductId { get; private set; }

    public AlertDeliveryStatus Status { get; private set; } = AlertDeliveryStatus.Pending;

    public string PayloadJson { get; private set; } = "{}";

    public int AttemptCount { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public int? LastHttpStatusCode { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<AlertDelivery> Create(
        Guid alertRuleId,
        Guid organizationId,
        long listingPricePeriodId,
        Guid storeListingId,
        Guid? canonicalProductId,
        string? payloadJson,
        DateTimeOffset now)
    {
        if (alertRuleId == Guid.Empty)
        {
            return Result.Fail<AlertDelivery>(Error.Invalid("Alert rule ID is required."));
        }

        if (organizationId == Guid.Empty)
        {
            return Result.Fail<AlertDelivery>(Error.Invalid("Organization ID is required."));
        }

        if (listingPricePeriodId <= 0)
        {
            return Result.Fail<AlertDelivery>(Error.Invalid("Listing price period ID must be positive."));
        }

        if (storeListingId == Guid.Empty)
        {
            return Result.Fail<AlertDelivery>(Error.Invalid("Store listing ID is required."));
        }

        return Result.Ok(new AlertDelivery(
            Guid.NewGuid(),
            alertRuleId,
            organizationId,
            listingPricePeriodId,
            storeListingId,
            canonicalProductId == Guid.Empty ? null : canonicalProductId,
            string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson.Trim(),
            RequireUtc(now)));
    }

    public void MarkDelivered(int statusCode, DateTimeOffset now)
    {
        var utc = RequireUtc(now);
        AttemptCount++;
        Status = AlertDeliveryStatus.Delivered;
        LastHttpStatusCode = statusCode;
        LastError = null;
        DeliveredAt = utc;
        UpdatedAt = utc;
    }

    public void MarkFailed(int? statusCode, string? error, DateTimeOffset now, int maxAttempts = 5)
    {
        var utc = RequireUtc(now);
        AttemptCount++;
        LastHttpStatusCode = statusCode;
        LastError = string.IsNullOrWhiteSpace(error)
            ? null
            : (error.Trim().Length <= MaxErrorLength ? error.Trim() : error.Trim()[..MaxErrorLength]);
        UpdatedAt = utc;

        if (AttemptCount >= maxAttempts)
        {
            Status = AlertDeliveryStatus.DeadLettered;
            return;
        }

        Status = AlertDeliveryStatus.Failed;
        NextAttemptAt = utc + GetBackoffDelay(AttemptCount);
    }

    public Result RequeueForRetry(DateTimeOffset now)
    {
        if (Status is not (AlertDeliveryStatus.Failed or AlertDeliveryStatus.DeadLettered))
        {
            return Result.Fail(Error.Invalid("Only failed or dead-lettered deliveries can be retried."));
        }

        var utc = RequireUtc(now);
        Status = AlertDeliveryStatus.Pending;
        AttemptCount = 0;
        NextAttemptAt = utc;
        LastError = null;
        UpdatedAt = utc;

        return Result.Ok();
    }

    private static TimeSpan GetBackoffDelay(int attemptCount) => attemptCount switch
    {
        1 => TimeSpan.FromMinutes(1),
        2 => TimeSpan.FromMinutes(5),
        3 => TimeSpan.FromMinutes(15),
        4 => TimeSpan.FromMinutes(60),
        _ => TimeSpan.FromMinutes(360)
    };

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
