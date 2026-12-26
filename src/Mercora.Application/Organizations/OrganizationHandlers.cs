using Mercora.Application.Abstractions;
using Mercora.Domain.Common;
using Mercora.Domain.Entities;

namespace Mercora.Application.Organizations;

public sealed record OrganizationProfileDto(
    Guid Id,
    string Name,
    string BillingEmail,
    string SubscriptionTier,
    int CreditBalance,
    int ActiveApiKeyCount,
    string Role,
    DateTimeOffset CreatedAt);

public sealed record ApiKeySummaryDto(
    Guid Id,
    string Name,
    string KeyPrefix,
    bool IsActive,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt);

public sealed record CreatedApiKeyDto(
    Guid Id,
    string Name,
    string KeyPrefix,
    string PlaintextKey,
    DateTimeOffset CreatedAt);

public sealed record CreditLedgerEntryDto(
    Guid Id,
    int Amount,
    int BalanceAfter,
    string TransactionType,
    string? IdempotencyKey,
    string? MetadataJson,
    DateTimeOffset CreatedAt);

public sealed record OrganizationUsageDto(
    Guid OrganizationId,
    int CreditBalance,
    int Page,
    int PageSize,
    long TotalCount,
    IReadOnlyList<CreditLedgerEntryDto> Entries);

public sealed class OrganizationHandlers(
    IOrganizationRepository organizationRepository,
    TimeProvider timeProvider)
{
    public async Task<Result<OrganizationProfileDto>> GetMyOrganizationAsync(
        Guid organizationId,
        string userRole,
        CancellationToken cancellationToken)
    {
        var org = await organizationRepository.GetByIdAsync(organizationId, cancellationToken);
        if (org is null)
        {
            return Result.Fail<OrganizationProfileDto>(Error.NotFound("Organization not found."));
        }

        var keys = await organizationRepository.GetApiKeysByOrganizationAsync(organizationId, cancellationToken);
        var activeCount = keys.Count(k => k.IsActive);

        return Result.Ok(new OrganizationProfileDto(
            org.Id,
            org.Name,
            org.BillingEmail,
            org.Tier.ToString(),
            org.CreditBalance,
            activeCount,
            userRole,
            org.CreatedAt));
    }

    public async Task<IReadOnlyList<ApiKeySummaryDto>> ListApiKeysAsync(
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var keys = await organizationRepository.GetApiKeysByOrganizationAsync(organizationId, cancellationToken);
        return keys.Select(k => new ApiKeySummaryDto(
            k.Id,
            k.Name,
            k.KeyPrefix,
            k.IsActive,
            k.LastUsedAt,
            k.CreatedAt,
            k.ExpiresAt)).ToList();
    }

    public async Task<Result<CreatedApiKeyDto>> CreateApiKeyAsync(
        Guid organizationId,
        string? name,
        CancellationToken cancellationToken)
    {
        var org = await organizationRepository.GetByIdAsync(organizationId, cancellationToken);
        if (org is null)
        {
            return Result.Fail<CreatedApiKeyDto>(Error.NotFound("Organization not found."));
        }

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        var (prefix, plaintext, hash) = ApiKeySecretGenerator.Generate();
        var created = ApiKey.Create(organizationId, prefix, hash, name, expiresAt: null, now);
        if (created.IsFailure)
        {
            return Result.Fail<CreatedApiKeyDto>(created.Error);
        }

        var key = created.Value;
        await organizationRepository.AddApiKeyAsync(key, cancellationToken);
        await organizationRepository.SaveChangesAsync(cancellationToken);

        return Result.Ok(new CreatedApiKeyDto(
            key.Id,
            key.Name,
            key.KeyPrefix,
            plaintext,
            key.CreatedAt));
    }

    public async Task<Result> RevokeApiKeyAsync(
        Guid organizationId,
        Guid apiKeyId,
        CancellationToken cancellationToken)
    {
        var key = await organizationRepository.GetApiKeyByIdAsync(apiKeyId, cancellationToken);
        if (key is null || key.OrganizationId != organizationId)
        {
            return Result.Fail(Error.NotFound("API key not found."));
        }

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        key.Revoke(now);
        await organizationRepository.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }

    public async Task<Result<CreatedApiKeyDto>> RotateApiKeyAsync(
        Guid organizationId,
        Guid apiKeyId,
        CancellationToken cancellationToken)
    {
        var oldKey = await organizationRepository.GetApiKeyByIdAsync(apiKeyId, cancellationToken);
        if (oldKey is null || oldKey.OrganizationId != organizationId)
        {
            return Result.Fail<CreatedApiKeyDto>(Error.NotFound("API key not found."));
        }

        var now = timeProvider.GetUtcNow().ToUniversalTime();
        oldKey.Revoke(now);

        var (prefix, plaintext, hash) = ApiKeySecretGenerator.Generate();
        var newExpiresAt = oldKey.ExpiresAt.HasValue && oldKey.ExpiresAt.Value > now ? oldKey.ExpiresAt : null;
        var created = ApiKey.Create(organizationId, prefix, hash, oldKey.Name, newExpiresAt, now);
        if (created.IsFailure)
        {
            return Result.Fail<CreatedApiKeyDto>(created.Error);
        }

        var newKey = created.Value;
        await organizationRepository.AddApiKeyAsync(newKey, cancellationToken);
        await organizationRepository.SaveChangesAsync(cancellationToken);

        return Result.Ok(new CreatedApiKeyDto(
            newKey.Id,
            newKey.Name,
            newKey.KeyPrefix,
            plaintext,
            newKey.CreatedAt));
    }

    public async Task<Result<OrganizationUsageDto>> GetCreditUsageAsync(
        Guid organizationId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var org = await organizationRepository.GetByIdAsync(organizationId, cancellationToken);
        if (org is null)
        {
            return Result.Fail<OrganizationUsageDto>(Error.NotFound("Organization not found."));
        }

        var safePage = page < 1 ? 1 : page;
        var safeSize = pageSize is < 1 or > 100 ? 25 : pageSize;
        var (items, totalCount) = await organizationRepository.GetCreditLedgerAsync(organizationId, safePage, safeSize, cancellationToken);

        var dtos = items.Select(e => new CreditLedgerEntryDto(
            e.Id,
            e.Amount,
            e.BalanceAfter,
            e.TransactionType.ToString(),
            e.IdempotencyKey,
            e.MetadataJson,
            e.CreatedAt)).ToList();

        return Result.Ok(new OrganizationUsageDto(
            org.Id,
            org.CreditBalance,
            safePage,
            safeSize,
            totalCount,
            dtos));
    }
}
