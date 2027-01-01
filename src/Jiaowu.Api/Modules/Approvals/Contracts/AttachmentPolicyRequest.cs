using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Approvals.Contracts;

public sealed record ApprovalAttachmentPolicyRequest([Required] string AllowedExtensions, long MaxFileBytes, int MaxFileCount);
