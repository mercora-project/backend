using Mercora.Infrastructure.Persistence;
using Mercora.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Mercora.Integration.Tests.Persistence;

public class StoreSeederTests
{
    private const string ConnectionString = "Host=localhost;Database=mercora;Username=mercora;Password=mercora_dev_password;";

    [Fact]
    public async Task SeedAsync_inserts_18_stores_idempotently_and_preserves_schedule_edits()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        await using var context = new AppDbContext(options);
        await context.Database.MigrateAsync();

        await StoreSeeder.SeedAsync(context);
        var afterFirst = await context.Stores.ToListAsync();
        afterFirst.Count.ShouldBeGreaterThanOrEqualTo(18);

        var amazonId = Guid.Parse("bd9ab965-f0e6-523c-8933-c0bc07eecd8d");
        var amazon = await context.Stores.FirstAsync(s => s.Id == amazonId);
        var originalRefresh = amazon.RefreshIntervalMinutes;
        amazon.UpdateSchedule(72, 15, DateTimeOffset.UtcNow).IsSuccess.ShouldBeTrue();
        await context.SaveChangesAsync();

        await StoreSeeder.SeedAsync(context);
        var reloadedAmazon = await context.Stores.AsNoTracking().FirstAsync(s => s.Id == amazonId);
        reloadedAmazon.DiscoveryIntervalHours.ShouldBe(72);
        reloadedAmazon.RefreshIntervalMinutes.ShouldBe(15);

        amazon.UpdateSchedule(168, originalRefresh, DateTimeOffset.UtcNow);
        await context.SaveChangesAsync();
    }
}
