using Mercora.Domain.Common;

namespace Mercora.Domain.Entities;

public sealed class WorkerCheckpoint
{
    private WorkerCheckpoint()
    {
    }

    private WorkerCheckpoint(string key, long lastProcessedId, DateTimeOffset updatedAt)
    {
        Key = key;
        LastProcessedId = lastProcessedId;
        UpdatedAt = updatedAt;
    }

    public string Key { get; private set; } = null!;

    public long LastProcessedId { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static WorkerCheckpoint Create(string key, long lastProcessedId, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Checkpoint key is required.", nameof(key));
        }

        if (lastProcessedId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lastProcessedId), "Checkpoint ID cannot be negative.");
        }

        return new WorkerCheckpoint(key.Trim(), lastProcessedId, RequireUtc(now));
    }

    public void AdvanceTo(long newId, DateTimeOffset now)
    {
        var utc = RequireUtc(now);
        if (newId < LastProcessedId)
        {
            return;
        }

        LastProcessedId = newId;
        UpdatedAt = utc;
    }

    private static DateTimeOffset RequireUtc(DateTimeOffset now) => now.Offset == TimeSpan.Zero
        ? now
        : throw new ArgumentException("Timestamp must be UTC.", nameof(now));
}
