namespace Mercora.Application.Billing;

public sealed record ClaimCreditPackageCommand(
    Guid OrganizationId,
    string PackageId,
    string? IdempotencyKey = null);
