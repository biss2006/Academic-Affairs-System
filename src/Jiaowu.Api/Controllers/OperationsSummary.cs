using Jiaowu.Api.Infrastructure.Operations;
using Jiaowu.Api.Modules.Operations.Contracts;

namespace Jiaowu.Api.Controllers;

public sealed record OperationsSummary(
    DateTime GeneratedAt,
    OperationalHealthSnapshot Health,
    OperationsCounters Counters,
    IReadOnlyCollection<OperationalAlert> Alerts,
    BackupArtifact? LatestBackup);
