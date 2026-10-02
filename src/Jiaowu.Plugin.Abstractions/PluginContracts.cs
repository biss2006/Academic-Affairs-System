using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Jiaowu.Plugin.Abstractions;

public static class PluginHostContract
{
    public const string ApiVersion = "1";
}

public interface IJiaowuPluginModule
{
    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}

public enum PluginDatabaseProvider
{
    Sqlite,
    MySql
}

public interface IPluginDatabaseMigration
{
    string PluginId { get; }
    string MigrationId { get; }
    IReadOnlyList<string> GetStatements(PluginDatabaseProvider provider);
}

public interface IPluginBackgroundTask
{
    string PluginId { get; }
    string Name { get; }
    TimeSpan Interval { get; }
    Task ExecuteAsync(IServiceProvider services, CancellationToken cancellationToken);
}

public interface IPluginEventHandler<in TEvent>
{
    Task HandleAsync(TEvent notification, CancellationToken cancellationToken);
}

public interface IPluginEventPublisher
{
    Task PublishAsync<TEvent>(TEvent notification, CancellationToken cancellationToken = default);
}

public sealed class PluginEventPublisher(IServiceProvider services) : IPluginEventPublisher
{
    public async Task PublishAsync<TEvent>(
        TEvent notification,
        CancellationToken cancellationToken = default)
    {
        foreach (var handler in services.GetServices<IPluginEventHandler<TEvent>>())
            await handler.HandleAsync(notification, cancellationToken);
    }
}

public static class PluginServiceCollectionExtensions
{
    public static IServiceCollection AddPluginEventHandler<TEvent, THandler>(
        this IServiceCollection services)
        where THandler : class, IPluginEventHandler<TEvent> =>
        services.AddScoped<IPluginEventHandler<TEvent>, THandler>();
}
