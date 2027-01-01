using Jiaowu.Api.Infrastructure.Localization;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using MySql.Data.MySqlClient;

namespace Jiaowu.Api.Infrastructure.Operations;

public sealed partial class DatabaseBackupService
{
    private async Task CreateMySqlBackupAsync(
        string backupPath,
        CancellationToken cancellationToken)
    {
        var connection = GetMySqlConnectionBuilder();
        var arguments = new List<string>
        {
            "--protocol=tcp",
            $"--host={connection.Server}",
            $"--port={connection.Port}",
            $"--user={connection.UserID}",
            "--single-transaction",
            "--quick",
            "--routines",
            "--triggers",
            "--events",
            "--hex-blob",
            "--default-character-set=utf8mb4"
        };
        arguments.AddRange(options.MySqlAdditionalArguments);
        arguments.Add(connection.Database);

        await using var output = new FileStream(
            backupPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            81920,
            FileOptions.Asynchronous);
        await RunToolAsync(
            options.MySqlDumpPath,
            arguments,
            connection.Password,
            standardInput: null,
            standardOutput: output,
            cancellationToken);
    }

    private async Task<int> DrillMySqlAsync(
        string backupPath,
        CancellationToken cancellationToken)
    {
        var connection = GetMySqlConnectionBuilder();
        var drillDatabase = $"jiaowu_restore_drill_{DateTime.UtcNow:yyyyMMddHHmmss}_" +
                            Guid.NewGuid().ToString("N")[..8];
        var adminBuilder = new MySqlConnectionStringBuilder(connection.ConnectionString)
        {
            Database = ""
        };

        await using var admin = new MySqlConnection(adminBuilder.ConnectionString);
        await admin.OpenAsync(cancellationToken);
        try
        {
            await using (var create = admin.CreateCommand())
            {
                create.CommandText =
                    $"CREATE DATABASE `{drillDatabase}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
                await create.ExecuteNonQueryAsync(cancellationToken);
            }

            var arguments = new List<string>
            {
                "--protocol=tcp",
                $"--host={connection.Server}",
                $"--port={connection.Port}",
                $"--user={connection.UserID}",
                "--default-character-set=utf8mb4"
            };
            arguments.AddRange(options.MySqlAdditionalArguments);
            arguments.Add($"--database={drillDatabase}");
            await using (var input = new FileStream(
                             backupPath,
                             FileMode.Open,
                             FileAccess.Read,
                             FileShare.Read,
                             81920,
                             FileOptions.Asynchronous))
            {
                await RunToolAsync(
                    options.MySqlClientPath,
                    arguments,
                    connection.Password,
                    input,
                    standardOutput: null,
                    cancellationToken);
            }

            await using var count = admin.CreateCommand();
            count.CommandText =
                "SELECT COUNT(*) FROM information_schema.tables " +
                "WHERE table_schema = @schema AND table_type = 'BASE TABLE';";
            count.Parameters.AddWithValue("@schema", drillDatabase);
            return Convert.ToInt32(await count.ExecuteScalarAsync(cancellationToken));
        }
        finally
        {
            try
            {
                await using var drop = admin.CreateCommand();
                drop.CommandText = $"DROP DATABASE IF EXISTS `{drillDatabase}`;";
                await drop.ExecuteNonQueryAsync(CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogCritical(
                    exception,
                    "Unable to remove isolated restore drill database {DatabaseName}.",
                    drillDatabase);
            }
        }
    }

    private async Task RunToolAsync(
        string executable,
        IReadOnlyCollection<string> arguments,
        string password,
        Stream? standardInput,
        Stream? standardOutput,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardInput = standardInput is not null,
            RedirectStandardOutput = standardOutput is not null,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        if (!string.IsNullOrEmpty(password))
            startInfo.Environment["MYSQL_PWD"] = password;

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"无法启动数据库工具 {executable}。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(options.ToolTimeoutMinutes));
        var errorTask = process.StandardError.ReadToEndAsync(timeout.Token);
        var inputTask = standardInput is null
            ? Task.CompletedTask
            : CopyInputAsync(standardInput, process.StandardInput.BaseStream, timeout.Token);
        var outputTask = standardOutput is null
            ? Task.CompletedTask
            : process.StandardOutput.BaseStream.CopyToAsync(
                standardOutput,
                timeout.Token);

        try
        {
            await Task.WhenAll(
                process.WaitForExitAsync(timeout.Token),
                inputTask,
                outputTask);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw;
        }

        var error = await errorTask;
        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"数据库工具执行失败（退出码 {process.ExitCode}）：{TrimToolError(error)}");
    }

    private static async Task CopyInputAsync(
        Stream input,
        Stream processInput,
        CancellationToken cancellationToken)
    {
        await input.CopyToAsync(processInput, cancellationToken);
        await processInput.FlushAsync(cancellationToken);
        processInput.Close();
    }

    private MySqlConnectionStringBuilder GetMySqlConnectionBuilder()
    {
        var value = configuration.GetConnectionString("OperationsMySql");
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(
                "MySQL 备份与恢复演练必须配置独立的 " +
                "ConnectionStrings:OperationsMySql 运维账号，不能复用日常业务账号。");
        }
        var builder = new MySqlConnectionStringBuilder(value);
        if (string.IsNullOrWhiteSpace(builder.Database))
            throw new InvalidOperationException(
                "OperationsMySql 连接字符串未指定业务数据库名称。");
        return builder;
    }
}
