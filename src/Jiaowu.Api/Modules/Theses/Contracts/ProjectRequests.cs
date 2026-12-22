using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Theses.Contracts;

public sealed record ThesisBatchCreate([Required, MaxLength(120)] string Name, [Range(2000, 2200)] int GraduationYear,
    Guid CollegeId, Guid AcademicTermId, DateOnly ProposalDeadline, DateOnly? ManuscriptDeadline = null,
    bool SelectionEnabled = false, DateOnly? SelectionDeadline = null, bool ProcessManagementEnabled = false,
    bool QualityManagementEnabled = false, int AdvisorWeight = 0, int ReviewerWeight = 0, int DefenseWeight = 0);
public sealed record ThesisBatchUpdate([Required, MaxLength(120)] string Name, DateOnly ProposalDeadline, Guid Revision,
    DateOnly? ManuscriptDeadline = null, bool ClearManuscriptDeadline = false, DateOnly? SelectionDeadline = null);
public sealed record ThesisRevision(Guid Revision);
public sealed record ThesisStudentImport([Required, MinLength(1), MaxLength(300)] string[] StudentNumbers);
public sealed record ThesisImportRow(string StudentNumber, string Status);
public sealed record ThesisAssignment([Required, MaxLength(200)] string Title, Guid AdvisorId, Guid Revision,
    [MaxLength(500)] string? ChangeReason);
public sealed record ThesisProposalReview(bool? Approved, [MaxLength(1000)] string? Note, Guid Revision, [Range(0, 100)] decimal? Score = null);

public sealed class ThesisProposalCreate
{
    public Guid Revision { get; init; }
    [MaxLength(1000)] public string? Note { get; init; }
    public List<IFormFile> Files { get; init; } = [];
}
