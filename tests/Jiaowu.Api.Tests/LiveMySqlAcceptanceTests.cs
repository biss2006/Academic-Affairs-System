using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

namespace Jiaowu.Api.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LiveMySqlAcceptanceCollection
{
    public const string Name = "Live MySQL acceptance";
}

[Collection(LiveMySqlAcceptanceCollection.Name)]
public sealed class LiveMySqlAcceptanceTests
{
    private const string ConnectionVariable = "JIAOWU_TEST_MYSQL";
    private const string RequiredVariable = "JIAOWU_REQUIRE_MYSQL_TESTS";

    [Fact]
    [Trait("Category", "LiveMySql")]
    public async Task Latest_migrations_apply_and_core_queries_run_on_disposable_database()
    {
        var sourceConnection = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(sourceConnection))
        {
            Assert.False(
                string.Equals(
                    Environment.GetEnvironmentVariable(RequiredVariable),
                    "1",
                    StringComparison.Ordinal),
                $"{ConnectionVariable} must be set when {RequiredVariable}=1.");
            return;
        }

        var databaseName = $"jiaowu_acceptance_{Guid.NewGuid():N}";
        Assert.Matches("^jiaowu_acceptance_[a-f0-9]{32}$", databaseName);

        var adminBuilder = new MySqlConnectionStringBuilder(sourceConnection)
        {
            Database = string.Empty,
            AllowUserVariables = true
        };
        var databaseBuilder = new MySqlConnectionStringBuilder(sourceConnection)
        {
            Database = databaseName,
            AllowUserVariables = true
        };

        await using var adminConnection = new MySqlConnection(adminBuilder.ConnectionString);
        await adminConnection.OpenAsync();
        await ExecuteAsync(
            adminConnection,
            $"CREATE DATABASE `{databaseName}` CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;");

        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseMySQL(databaseBuilder.ConnectionString)
                .Options;

            await using (var db = new AppDbContext(options))
            {
                await db.Database.MigrateAsync();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());

                db.Colleges.Add(new College
                {
                    Code = "RC-ACCEPTANCE",
                    Name = "RC 验收学院"
                });
                await db.SaveChangesAsync();

                Assert.Equal(
                    "RC 验收学院",
                    await db.Colleges
                        .Where(x => x.Code == "RC-ACCEPTANCE")
                        .Select(x => x.Name)
                        .SingleAsync());
            }

            await using (var db = new AppDbContext(options))
            {
                await db.Database.MigrateAsync();
                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.Equal(0, await db.GradeAppeals.CountAsync());
                Assert.Equal(0, await db.NotificationDeliveries.CountAsync());
            }
        }
        finally
        {
            MySqlConnection.ClearAllPools();
            await ExecuteAsync(adminConnection, $"DROP DATABASE IF EXISTS `{databaseName}`;");
        }
    }

    private static async Task ExecuteAsync(MySqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
