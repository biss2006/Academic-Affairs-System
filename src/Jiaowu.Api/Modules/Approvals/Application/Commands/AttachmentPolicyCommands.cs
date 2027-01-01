using Jiaowu.Api.Infrastructure.Localization;
using System.Text.RegularExpressions;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Approvals.Contracts;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed class AttachmentPolicyCommands(AppDbContext db)
{
    public static readonly string[] Types =
    [
        "CourseExemption", "DeferredExam", "StudentLeave", "AssessmentDeclaration"
    ];

    public async Task<string?> SaveAsync(string type, ApprovalAttachmentPolicyRequest request, CancellationToken ct)
    {
        var extensions = (request.AllowedExtensions ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToArray();
        if (extensions.Length == 0 || extensions.Any(x => !Regex.IsMatch(x, @"^\.[a-z0-9]{1,10}$")) ||
            string.Join(',', extensions).Length > 500 || request.MaxFileBytes is < 1 or > 104_857_600 || request.MaxFileCount is < 1 or > 20)
            return SharedResourceText.Get("ApprovalAttachmentPolicies.Messages.InvalidAttachmentLimits");
        var policy = await db.ApprovalAttachmentPolicies.SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
        if (policy is null) { policy = ApprovalAttachmentPolicy.Default(type); db.ApprovalAttachmentPolicies.Add(policy); }
        policy.AllowedExtensions = string.Join(',', extensions);
        policy.MaxFileBytes = request.MaxFileBytes;
        policy.MaxFileCount = request.MaxFileCount;
        await db.SaveChangesAsync(ct);
        return null;
    }
}
