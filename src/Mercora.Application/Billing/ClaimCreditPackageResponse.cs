namespace Mercora.Application.Billing;

public sealed record ClaimCreditPackageResponse(
    Guid OrganizationId,
    string PackageId,
    string PackageName,
    int CreditsAdded,
    decimal PricePaidAed,
    int NewBalance);
