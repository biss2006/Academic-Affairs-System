using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

public sealed partial class GraduationThesesController
{
    private static bool ValidWeights(int advisor, int reviewer, int defense) =>
        advisor is >= 0 and <= 100 && reviewer is >= 0 and <= 100 && defense is >= 0 and <= 100 && advisor + reviewer + defense == 100;

    private static bool ValidThesisScore(decimal? score) => score is >= 0 and <= 100 && decimal.Round(score.Value, 2) == score;

    [HttpPost("projects/{id:guid}/defense-eligibility")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> ReviewDefenseEligibility(Guid id, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Batch).Include(x => x.Student).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Revision != request.Revision || project.Progress != ThesisProgress.ReadyForDefense) return Stale();
        if (!project.Batch!.QualityManagementEnabled || request.Approved is null || string.IsNullOrWhiteSpace(request.Note))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.EligibilityOpinionRequired"));
        var manuscript = await LatestManuscript(id, ct);
        if (manuscript?.AdvisorApproved != true || manuscript.AdmittedToDefense != true ||
            !await ProcessGate(id, ThesisProcessKind.Midterm, ct) || project.Student!.IsArchived || project.Student.Status != StudentStatus.Active)
            return Error(SharedResourceText.Get("GraduationTheses.Quality.EligibilityNotReady"));
        project.EligibleManuscriptId = request.Approved.Value ? manuscript.Id : null;
        project.EligibilityNote = request.Note.Trim();
        project.EligibilityReviewedAt = DateTime.UtcNow; project.EligibilityReviewedByUserId = UserScope.UserId;
        project.Revision = Guid.NewGuid();
        if (project.Student.UserId is { } recipient)
            Notify(recipient, NotificationText.Resource("Notifications.Templates.GraduationTheses.EligibilityUpdated"), project.Title!, id, "student");
        return await Save(ct);
    }

    [HttpPost("projects/{id:guid}/final-submissions/{submissionId:guid}/advisor-review")]
    [Authorize(Roles = Domain.Identity.SystemRoles.Teacher)]
    public async Task<IActionResult> AdviseFinal(Guid id, Guid submissionId, ThesisProposalReview request, CancellationToken ct)
    {
        var project = await AdvisorProjects().Include(x => x.Advisor).Include(x => x.Student).Include(x => x.Batch)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return NotFound();
        if (project.Advisor!.IsArchived || project.Advisor.Status != TeacherStatus.Active || project.Student!.UserId == UserScope.UserId) return Forbid();
        if (!project.Batch!.QualityManagementEnabled || project.Revision != request.Revision) return Stale();
        var submission = await LatestFinal(id, ct);
        if (submission?.Id != submissionId || submission.Status != ThesisArchiveStatus.AdvisorPending) return Stale();
        if (request.Approved is null || request.Approved == false && string.IsNullOrWhiteSpace(request.Note))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ArchiveDecisionRequired"));
        if (!await CanArchive(project, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ArchiveIneligible"));
        submission.AdvisorApproved = request.Approved; submission.AdvisorNote = request.Note?.Trim();
        submission.AdvisorReviewedAt = DateTime.UtcNow; submission.AdvisorReviewedByUserId = UserScope.UserId;
        submission.Status = request.Approved.Value ? ThesisArchiveStatus.Pending : ThesisArchiveStatus.Returned;
        project.Revision = Guid.NewGuid();
        if (project.Student.UserId is { } recipient)
            Notify(recipient, NotificationText.Resource("Notifications.Templates.GraduationTheses.FinalAdvisorUpdated"), project.Title!, id, "student");
        return await Save(ct);
    }

    private sealed record ArchiveCheck(string Key, bool Complete, bool Required);

    private async Task ExportProcessRecords(XLWorkbook workbook, Guid batchId, CancellationToken ct)
    {
        var records = await db.ThesisProcessRecords.AsNoTracking().Where(x => x.Project!.BatchId == batchId)
            .OrderBy(x => x.Project!.Student!.StudentNumber).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .Select(x => new { x.Project!.Student!.StudentNumber, x.Project.Student.Name, x.Kind, x.Status, x.Content, x.CreatedAt,
                x.AssignmentTitle, x.IsSuperseded, x.AdvisorNote, x.CollegeNote, x.RequestedDeadline, x.ProposedTitle }).ToListAsync(ct);
        var sheet = workbook.Worksheets.Add(SharedResourceText.Get("Exports.ThesisArchive.ProcessRecords"));
        ExportHeader(sheet, [SharedResourceText.Get("Exports.Columns.StudentNumber"), SharedResourceText.Get("Exports.Columns.Name"),
            SharedResourceText.Get("Exports.ThesisArchive.RecordKind"), SharedResourceText.Get("Exports.ThesisArchive.RecordStatus"),
            SharedResourceText.Get("Exports.ThesisArchive.RecordContent"), SharedResourceText.Get("Exports.ThesisArchive.UploadedAt"),
            SharedResourceText.Get("Exports.ThesisArchive.Title"), SharedResourceText.Get("Exports.ThesisArchive.RecordScope"),
            SharedResourceText.Get("Exports.ThesisArchive.AdvisorNote"), SharedResourceText.Get("Exports.ThesisArchive.CollegeNote"),
            SharedResourceText.Get("Exports.ThesisArchive.RequestedDeadline"), SharedResourceText.Get("Exports.ThesisArchive.ProposedTitle")],
            [18, 16, 22, 22, 60, 23, 42, 18, 40, 40, 18, 42]);
        for (var i = 0; i < records.Count; i++)
        {
            var item = records[i]; var row = i + 2;
            sheet.Cell(row, 1).Value = item.StudentNumber; sheet.Cell(row, 2).Value = item.Name;
            sheet.Cell(row, 3).Value = SharedResourceText.Get($"Exports.ThesisArchive.{item.Kind}");
            sheet.Cell(row, 4).Value = SharedResourceText.Get($"Exports.ThesisArchive.Process{item.Status}");
            sheet.Cell(row, 5).Value = item.Content; sheet.Cell(row, 6).Value = ArchiveTime(item.CreatedAt);
            sheet.Cell(row, 7).Value = item.AssignmentTitle;
            sheet.Cell(row, 8).Value = SharedResourceText.Get(item.IsSuperseded ? "Exports.ThesisArchive.Historical" : "Exports.ThesisArchive.Current");
            sheet.Cell(row, 9).Value = item.AdvisorNote ?? ""; sheet.Cell(row, 10).Value = item.CollegeNote ?? "";
            sheet.Cell(row, 11).Value = item.RequestedDeadline?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "";
            sheet.Cell(row, 12).Value = item.ProposedTitle ?? "";
        }
        if (records.Count > 0) sheet.Range(1, 1, records.Count + 1, 12).SetAutoFilter();
    }

    private async Task<List<ArchiveCheck>> ArchiveChecklist(GraduationThesisProject project, ThesisFinalSubmission? final, CancellationToken ct)
    {
        var proposal = await db.ThesisProposalSubmissions.Where(x => x.ProjectId == project.Id && x.Status == ThesisProposalStatus.Approved)
            .OrderByDescending(x => x.Version).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        var round = await db.ThesisDefenseRounds.AsNoTracking().Where(x => x.ProjectId == project.Id).OrderByDescending(x => x.Round).FirstOrDefaultAsync(ct);
        var manuscript = round is null ? null : await db.ThesisManuscripts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == round.ManuscriptId, ct);
        var process = project.Batch!.ProcessManagementEnabled;
        return [
            new("TaskBook", await HasApprovedProcessRecord(project.Id, ThesisProcessKind.TaskBook, ct), process),
            new("Proposal", proposal.HasValue && await db.ApprovalAttachments.AnyAsync(x => x.ApprovalType == AttachmentType && x.ApprovalId == proposal, ct), true),
            new("Guidance", await db.ThesisProcessRecords.AnyAsync(x => x.ProjectId == project.Id && x.Kind == ThesisProcessKind.Guidance && !x.IsSuperseded, ct), false),
            new("Midterm", await HasApprovedProcessRecord(project.Id, ThesisProcessKind.Midterm, ct), process),
            new("Manuscript", manuscript?.AdvisorApproved == true && manuscript.AdmittedToDefense == true && await db.ApprovalAttachments.AnyAsync(x => x.ApprovalType == ManuscriptAttachmentType && x.ApprovalId == manuscript.Id, ct), true),
            new("Defense", project.ResultPublishedAt.HasValue && round?.Score.HasValue == true && FinalDecision(round.Decision) == ThesisDefenseDecision.Passed, true),
            new("Final", final is not null && await db.ApprovalAttachments.AnyAsync(x => x.ApprovalType == FinalAttachmentType && x.ApprovalId == final.Id, ct), true),
            new("AdvisorConfirmation", final?.AdvisorApproved == true, project.Batch.QualityManagementEnabled)
        ];
    }
}
