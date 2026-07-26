namespace Jiaowu.Api.Infrastructure.BackgroundJobs;

public sealed class BackgroundJobOptions
{
    public const string SectionName = "BackgroundJobs";

    public string Transport { get; set; } = "InMemory";
    public int PollIntervalMilliseconds { get; set; } = 500;
    public int LeaseSeconds { get; set; } = 120;
    public ushort PrefetchCount { get; set; } = 1;
    public string Exchange { get; set; } = "jiaowu.background-jobs";
    public string QueuePrefix { get; set; } = "jiaowu.background-jobs";
    public bool UseQuorumQueues { get; set; } = true;
    public int ProcessingAttemptLimit { get; set; } = 5;

    public bool UsesRabbitMq =>
        Transport.Equals("RabbitMq", StringComparison.OrdinalIgnoreCase);
}

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public string VirtualHost { get; set; } = "/";
    public bool UseTls { get; set; }
    public string? TlsServerName { get; set; }
}
