namespace Mercora.Application.Crawling;

public sealed class CrawlerSchedulerOptions
{
    public const string SectionName = "CrawlerScheduler";

    public bool Enabled { get; set; } = false;

    public int PollIntervalSeconds { get; set; } = 60;

    public int RefreshBatchSizePerStore { get; set; } = 500;

    public int MaxPendingRefreshQueueDepth { get; set; } = 5000;
}
