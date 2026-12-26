using Mercora.Application.Abstractions;

namespace Mercora.Api.Endpoints;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/health")
            .WithTags("Health")
            .AllowAnonymous();

        group.MapGet("/live", (TimeProvider timeProvider) =>
            TypedResults.Ok(new
            {
                status = "Healthy",
                timestampUtc = timeProvider.GetUtcNow().ToUniversalTime()
            }));

        group.MapGet("/ready", async Task<IResult> (
            ISystemHealthChecker checker,
            CancellationToken ct) =>
        {
            var result = await checker.CheckReadinessAsync(ct);
            var payload = new
            {
                status = result.IsHealthy ? "Healthy" : "Unhealthy",
                timestampUtc = result.TimestampUtc,
                checks = new
                {
                    postgres = result.Postgres ? "Healthy" : "Unhealthy",
                    redis = result.Redis ? "Healthy" : "Unhealthy",
                    elasticsearch = result.Elasticsearch ? "Healthy" : "Unhealthy"
                }
            };

            return result.IsHealthy
                ? TypedResults.Ok(payload)
                : TypedResults.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
        });

        return app;
    }
}
