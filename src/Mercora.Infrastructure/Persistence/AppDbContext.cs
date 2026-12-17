using Mercora.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Mercora.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<Store> Stores => Set<Store>();

    public DbSet<CanonicalProduct> CanonicalProducts => Set<CanonicalProduct>();

    public DbSet<StoreListing> StoreListings => Set<StoreListing>();

    public DbSet<ListingPricePeriod> ListingPricePeriods => Set<ListingPricePeriod>();

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    public DbSet<CreditLedgerEntry> CreditLedger => Set<CreditLedgerEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
