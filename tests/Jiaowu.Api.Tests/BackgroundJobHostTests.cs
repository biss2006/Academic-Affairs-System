using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Jiaowu.Api.Tests;

public sealed class BackgroundJobHostTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Split_roles_partition_the_default_services_without_duplicates(bool rabbitMq)
    {
        static Type[] Registered(JobHostRole role, bool rabbit)
        {
            var services = new ServiceCollection();
            services.AddJobHostedServices(role, rabbit);
            return services.Where(x => x.ServiceType == typeof(IHostedService))
                .Select(x => x.ImplementationType!).ToArray();
        }

        var combined = Registered(BackgroundJobHost.ParseRole(new()), rabbitMq);
        var api = Registered(BackgroundJobHost.ParseRole(new() { Role = "API" }), rabbitMq);
        var worker = Registered(BackgroundJobHost.ParseRole(new() { Role = "worker" }), rabbitMq);
        Assert.Equal(typeof(PluginActivationReconciler), Assert.Single(api));
        Assert.Equal(combined.Length, combined.Distinct().Count());
        Assert.Equal(combined.OrderBy(x => x.Name), api.Concat(worker).OrderBy(x => x.Name));
        Assert.Contains(typeof(BackgroundJobOutboxPublisher), worker);
        Assert.Contains(typeof(PluginBackgroundTaskWorker), worker);
        Assert.Contains(rabbitMq ? typeof(RabbitMqBackgroundJobWorker) : typeof(InMemoryBackgroundJobWorker), worker);
        Assert.DoesNotContain(rabbitMq ? typeof(InMemoryBackgroundJobWorker) : typeof(RabbitMqBackgroundJobWorker), worker);
    }

    [Theory]
    [InlineData("1", 0)]
    [InlineData("workers", 0)]
    [InlineData("Worker", 65536)]
    public void Rejects_invalid_role_or_port(string role, int port) =>
        Assert.Throws<InvalidOperationException>(() =>
            BackgroundJobHost.ParseRole(new() { Role = role, WorkerHealthPort = port }));
}
