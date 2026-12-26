using Mercora.Domain.Entities;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Domain.Tests.Entities;

public class AlertDeliveryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void MarkFailed_applies_exponential_backoff_and_dead_letters_on_attempt_5()
    {
        var delivery = AlertDelivery.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            100,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "{\"event\":\"test\"}",
            Now).Value;

        delivery.MarkFailed(500, "Server error", Now);
        delivery.AttemptCount.ShouldBe(1);
        delivery.Status.ShouldBe(AlertDeliveryStatus.Failed);
        delivery.NextAttemptAt.ShouldBe(Now.AddMinutes(1));

        delivery.MarkFailed(502, "Bad gateway", Now);
        delivery.AttemptCount.ShouldBe(2);
        delivery.Status.ShouldBe(AlertDeliveryStatus.Failed);
        delivery.NextAttemptAt.ShouldBe(Now.AddMinutes(5));

        delivery.MarkFailed(503, "Unavailable", Now);
        delivery.AttemptCount.ShouldBe(3);
        delivery.Status.ShouldBe(AlertDeliveryStatus.Failed);
        delivery.NextAttemptAt.ShouldBe(Now.AddMinutes(15));

        delivery.MarkFailed(504, "Timeout", Now);
        delivery.AttemptCount.ShouldBe(4);
        delivery.Status.ShouldBe(AlertDeliveryStatus.Failed);
        delivery.NextAttemptAt.ShouldBe(Now.AddMinutes(60));

        delivery.MarkFailed(500, "Still failing", Now);
        delivery.AttemptCount.ShouldBe(5);
        delivery.Status.ShouldBe(AlertDeliveryStatus.DeadLettered);
        delivery.LastHttpStatusCode.ShouldBe(500);
        delivery.LastError.ShouldBe("Still failing");
    }

    [Fact]
    public void MarkDelivered_sets_delivered_status_and_clears_error()
    {
        var delivery = AlertDelivery.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            101,
            Guid.NewGuid(),
            null,
            "{}",
            Now).Value;

        delivery.MarkFailed(500, "Temp error", Now);
        delivery.MarkDelivered(200, Now.AddMinutes(2));

        delivery.Status.ShouldBe(AlertDeliveryStatus.Delivered);
        delivery.AttemptCount.ShouldBe(2);
        delivery.LastHttpStatusCode.ShouldBe(200);
        delivery.LastError.ShouldBeNull();
        delivery.DeliveredAt.ShouldBe(Now.AddMinutes(2));
    }

    [Fact]
    public void RequeueForRetry_resets_failed_and_dead_lettered_and_rejects_delivered()
    {
        var delivery = AlertDelivery.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            102,
            Guid.NewGuid(),
            null,
            "{}",
            Now).Value;

        delivery.MarkFailed(500, "Err1", Now);
        var retryFailed = delivery.RequeueForRetry(Now.AddMinutes(5));
        retryFailed.IsSuccess.ShouldBeTrue();
        delivery.Status.ShouldBe(AlertDeliveryStatus.Pending);
        delivery.AttemptCount.ShouldBe(0);
        delivery.LastError.ShouldBeNull();
        delivery.NextAttemptAt.ShouldBe(Now.AddMinutes(5));

        for (var i = 0; i < 5; i++)
        {
            delivery.MarkFailed(500, "Err", Now.AddMinutes(10));
        }

        delivery.Status.ShouldBe(AlertDeliveryStatus.DeadLettered);
        var retryDead = delivery.RequeueForRetry(Now.AddMinutes(20));
        retryDead.IsSuccess.ShouldBeTrue();
        delivery.Status.ShouldBe(AlertDeliveryStatus.Pending);
        delivery.AttemptCount.ShouldBe(0);

        delivery.MarkDelivered(200, Now.AddMinutes(21));
        delivery.RequeueForRetry(Now.AddMinutes(22)).IsFailure.ShouldBeTrue();
    }
}
