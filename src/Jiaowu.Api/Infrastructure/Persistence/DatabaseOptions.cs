namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";
    public string Provider { get; set; } = "MySql";
    public bool ApplyMigrationsOnStartup { get; set; }
    public int CommandTimeoutSeconds { get; set; } = 30;
}
