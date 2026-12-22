using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Theses.Contracts;

public sealed record ThesisProcessCreate(Guid Revision, ThesisProcessKind Kind, [Required, MaxLength(4000)] string Content,
    [MaxLength(200)] string? ProposedTitle = null, Guid? ProposedAdvisorId = null, bool ExtendProposal = false, DateOnly? RequestedDeadline = null);
