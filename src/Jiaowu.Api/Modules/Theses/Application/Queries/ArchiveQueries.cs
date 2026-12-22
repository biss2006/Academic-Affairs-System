using ClosedXML.Excel;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;
using static Jiaowu.Api.Modules.Theses.Domain.ThesisRules;

namespace Jiaowu.Api.Modules.Theses.Application.Queries;

internal sealed class ArchiveQueries(AppDbContext context, ICurrentUserDataScope current)
    : ThesisAccess(context, current)
{
    public async Task<ThesisResult> ArchiveDetails(Guid id, CancellationToken ct)
    {
        var project = await AccessibleProjects().AsNoTracking().Include(x => x.Student).Include(x => x.Batch).Include(x => x.Advisor)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        var eligible = await CanArchive(project, ct);
        var managed = ManagesTheses && await ManagedBatches().AnyAsync(x => x.Id == project.BatchId, ct);
        var versions = await db.ThesisFinalSubmissions.AsNoTracking().Where(x => x.ProjectId == id)
            .OrderByDescending(x => x.Version).ToListAsync(ct);
        var files = (await (
            from submission in db.ThesisFinalSubmissions.AsNoTracking()
            join attachment in db.ApprovalAttachments.AsNoTracking() on submission.Id equals attachment.ApprovalId
            where submission.ProjectId == id && attachment.ApprovalType == FinalAttachmentType
            select new { attachment.ApprovalId, attachment.Id, attachment.FileName, attachment.Length })
            .ToListAsync(ct)).ToLookup(x => x.ApprovalId);
        var latest = versions.FirstOrDefault();
        var checklist = await ArchiveChecklist(project, latest, ct);
        return new Data(new
        {
            Eligible = eligible,
            project.Revision,
            CanSubmit = eligible && UserScope.IsInRole(SystemRoles.Student) && project.Student!.UserId == UserScope.UserId &&
                !project.Student.IsArchived && project.Student.Status == StudentStatus.Active &&
                (latest is null || latest.Status == ThesisArchiveStatus.Returned),
            CanReview = managed && eligible && latest?.Status == ThesisArchiveStatus.Pending,
            CanAdvise = eligible && project.Batch!.QualityManagementEnabled && latest?.Status == ThesisArchiveStatus.AdvisorPending &&
                UserScope.IsInRole(SystemRoles.Teacher) && project.Advisor?.UserId == UserScope.UserId && project.Student!.UserId != UserScope.UserId &&
                !project.Advisor.IsArchived && project.Advisor.Status == TeacherStatus.Active,
            project.Batch!.QualityManagementEnabled, Checklist = checklist,
            Versions = versions.Select(x => new
            {
                x.Id, x.Version, x.Status, x.StudentNote, x.CreatedAt, x.ReviewedAt, x.ReviewNote,
                x.AdvisorApproved, x.AdvisorNote, x.AdvisorReviewedAt,
                Files = files[x.Id].Select(f => new { f.Id, f.FileName, f.Length })
            })
        });
    }

    public async Task<ThesisResult> ExportArchive(Guid id, CancellationToken ct)
    {
        var batch = await ManagedBatches().AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.Name, x.GraduationYear, College = x.College!.Name, Term = x.AcademicTerm!.Name })
            .SingleOrDefaultAsync(ct);
        if (batch is null) return new Missing();

        var projects = await db.GraduationThesisProjects.AsNoTracking().Where(x => x.BatchId == id)
            .OrderBy(x => x.Student!.StudentNumber).ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id, x.Student!.StudentNumber, x.Student.Name, x.Title, Advisor = x.Advisor != null ? x.Advisor.Name : null,
                x.ResultPublishedAt, Result = x.DefenseRounds.OrderByDescending(r => r.Round)
                    .Select(r => new { r.Score, r.Decision, r.AdvisorScore, r.ReviewerScore, r.DefenseScore, r.AdvisorWeight, r.ReviewerWeight, r.DefenseWeight }).FirstOrDefault()
            }).ToListAsync(ct);
        var finals = (await db.ThesisFinalSubmissions.AsNoTracking().Where(x => x.Project!.BatchId == id)
            .OrderByDescending(x => x.Version)
            .Select(x => new { x.ProjectId, x.Status, x.Version, x.ReviewedAt, x.AdvisorApproved }).ToListAsync(ct)).ToLookup(x => x.ProjectId);
        var proposals = await ArchiveMaterials(db.ThesisProposalSubmissions.Where(x => x.Project!.BatchId == id)
            .Select(x => new ArchiveMaterialSource { ProjectId = x.ProjectId, Id = x.Id, Version = x.Version }), AttachmentType, ct);
        var manuscripts = await ArchiveMaterials(db.ThesisManuscripts.Where(x => x.Project!.BatchId == id)
            .Select(x => new ArchiveMaterialSource { ProjectId = x.ProjectId, Id = x.Id, Version = x.Version }), ManuscriptAttachmentType, ct);
        var finalMaterials = await ArchiveMaterials(db.ThesisFinalSubmissions.Where(x => x.Project!.BatchId == id)
            .Select(x => new ArchiveMaterialSource { ProjectId = x.ProjectId, Id = x.Id, Version = x.Version }), FinalAttachmentType, ct);

        using var workbook = new XLWorkbook();
        var ledger = workbook.Worksheets.Add(SharedResourceText.Get("Exports.ThesisArchive.Ledger"));
        var materials = workbook.Worksheets.Add(SharedResourceText.Get("Exports.ThesisArchive.Materials"));
        ExportHeader(ledger, [SharedResourceText.Get("Exports.ThesisArchive.Batch"), SharedResourceText.Get("Exports.ThesisArchive.GraduationYear"), SharedResourceText.Get("Exports.Columns.College"), SharedResourceText.Get("Exports.Columns.Term"), SharedResourceText.Get("Exports.Columns.StudentNumber"), SharedResourceText.Get("Exports.Columns.Name"), SharedResourceText.Get("Exports.ThesisArchive.Title"), SharedResourceText.Get("Exports.ThesisArchive.Advisor"), SharedResourceText.Get("Exports.ThesisArchive.PublishedGrade"), SharedResourceText.Get("Exports.ThesisArchive.PublishedDecision"), SharedResourceText.Get("Exports.ThesisArchive.PublishedAt"), SharedResourceText.Get("Exports.ThesisArchive.ArchiveStatus"), SharedResourceText.Get("Exports.ThesisArchive.LatestFinalVersion"), SharedResourceText.Get("Exports.ThesisArchive.LockedAt"), SharedResourceText.Get("Exports.ThesisArchive.AdvisorScore"), SharedResourceText.Get("Exports.ThesisArchive.ReviewerScore"), SharedResourceText.Get("Exports.ThesisArchive.DefenseScore"), SharedResourceText.Get("Exports.ThesisArchive.AdvisorWeight"), SharedResourceText.Get("Exports.ThesisArchive.ReviewerWeight"), SharedResourceText.Get("Exports.ThesisArchive.DefenseWeight")],
            [26, 12, 24, 23, 18, 16, 42, 16, 14, 14, 23, 17, 15, 23, 14, 14, 14, 14, 14, 14]);
        ExportHeader(materials, [SharedResourceText.Get("Exports.ThesisArchive.Batch"), SharedResourceText.Get("Exports.Columns.StudentNumber"), SharedResourceText.Get("Exports.Columns.Name"), SharedResourceText.Get("Exports.ThesisArchive.MaterialType"), SharedResourceText.Get("Exports.ThesisArchive.Version"), SharedResourceText.Get("Exports.ThesisArchive.Filename"), SharedResourceText.Get("Exports.ThesisArchive.Bytes"), SharedResourceText.Get("Exports.ThesisArchive.UploadedAt"), SharedResourceText.Get("Exports.ThesisArchive.FinalStatus")],
            [26, 18, 16, 18, 10, 56, 15, 23, 16]);
        // Use the same final-version snapshot for the ledger and manifest, even if a submission is reviewed during export.
        var finalStatuses = finals.SelectMany(versions => versions).ToDictionary(x => (x.ProjectId, x.Version), x => x.Status);
        var matchingFinals = finalMaterials.Where(x => finalStatuses.ContainsKey((x.ProjectId, x.Version)));
        var byProject = proposals.Concat(manuscripts).Concat(matchingFinals).ToLookup(x => x.ProjectId);
        var materialRow = 2;
        for (var index = 0; index < projects.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var project = projects[index];
            var row = index + 2;
            var latest = finals[project.Id].FirstOrDefault();
            var isPublished = project.ResultPublishedAt.HasValue;
            var final = isPublished ? FinalDecision(project.Result?.Decision) : null;
            ledger.Cell(row, 1).Value = batch.Name;
            ledger.Cell(row, 2).Value = batch.GraduationYear;
            ledger.Cell(row, 3).Value = batch.College;
            ledger.Cell(row, 4).Value = batch.Term;
            ledger.Cell(row, 5).Value = project.StudentNumber;
            ledger.Cell(row, 6).Value = project.Name;
            ledger.Cell(row, 7).Value = project.Title ?? "";
            ledger.Cell(row, 8).Value = project.Advisor ?? "";
            if (isPublished && project.Result?.Score is { } score) ledger.Cell(row, 9).Value = score;
            ledger.Cell(row, 10).Value = final switch { ThesisDefenseDecision.Passed => SharedResourceText.Get("Exports.ThesisArchive.Passed"), ThesisDefenseDecision.Failed => SharedResourceText.Get("Exports.ThesisArchive.Failed"), _ => "" };
            ledger.Cell(row, 11).Value = ArchiveTime(project.ResultPublishedAt);
            ledger.Cell(row, 12).Value = latest is not null ? ArchiveStatusText(latest.Status) :
                final == ThesisDefenseDecision.Passed ? SharedResourceText.Get("Exports.ThesisArchive.FinalRequired") : isPublished ? SharedResourceText.Get("Exports.ThesisArchive.Ineligible") : SharedResourceText.Get("Exports.ThesisArchive.Unpublished");
            if (latest is not null) ledger.Cell(row, 13).Value = latest.Version;
            if (latest?.Status == ThesisArchiveStatus.Locked) ledger.Cell(row, 14).Value = ArchiveTime(latest.ReviewedAt);
            if (isPublished && project.Result?.AdvisorScore is { } advisorScore && project.Result.ReviewerScore is { } reviewerScore)
            {
                ledger.Cell(row, 15).Value = advisorScore;
                ledger.Cell(row, 16).Value = reviewerScore;
                if (project.Result.DefenseScore is { } defenseScore) ledger.Cell(row, 17).Value = defenseScore;
                ledger.Cell(row, 18).Value = project.Result.AdvisorWeight;
                ledger.Cell(row, 19).Value = project.Result.ReviewerWeight;
                ledger.Cell(row, 20).Value = project.Result.DefenseWeight;
            }
            foreach (var item in byProject[project.Id])
            {
                materials.Cell(materialRow, 1).Value = batch.Name;
                materials.Cell(materialRow, 2).Value = project.StudentNumber;
                materials.Cell(materialRow, 3).Value = project.Name;
                materials.Cell(materialRow, 4).Value = item.Kind;
                materials.Cell(materialRow, 5).Value = item.Version;
                materials.Cell(materialRow, 6).Value = item.FileName;
                materials.Cell(materialRow, 7).Value = item.Length;
                materials.Cell(materialRow, 8).Value = ArchiveTime(item.CreatedAt);
                if (item.IsFinal)
                    materials.Cell(materialRow, 9).Value = ArchiveStatusText(finalStatuses[(item.ProjectId, item.Version)]);
                materialRow++;
            }
        }
        if (projects.Count > 0) ledger.Range(1, 1, projects.Count + 1, 20).SetAutoFilter();
        if (materialRow > 2) materials.Range(1, 1, materialRow - 1, 9).SetAutoFilter();
        await ExportProcessRecords(workbook, id, ct);
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return new Workbook(output.ToArray(), SharedResourceText.Get("Exports.FileNames.ThesisArchive", batch.GraduationYear));
    }

    private Task<List<ArchiveMaterial>> ArchiveMaterials(IQueryable<ArchiveMaterialSource> submissions, string type, CancellationToken ct)
    {
        var kind = type == AttachmentType ? SharedResourceText.Get("Exports.ThesisArchive.Proposal") : type == ManuscriptAttachmentType ? SharedResourceText.Get("Exports.ThesisArchive.Manuscript") : SharedResourceText.Get("Exports.ThesisArchive.Final");
        return (from submission in submissions
                join file in db.ApprovalAttachments.AsNoTracking() on submission.Id equals file.ApprovalId
                where file.ApprovalType == type
                orderby submission.Version, file.FileName, file.Id
                select new ArchiveMaterial(submission.ProjectId, kind, submission.Version, file.FileName, file.Length,
                    file.CreatedAt, type == FinalAttachmentType)).ToListAsync(ct);
    }

    private static void ExportHeader(IXLWorksheet sheet, string[] columns, double[] widths)
    {
        for (var index = 0; index < columns.Length; index++)
        {
            sheet.Cell(1, index + 1).Value = columns[index];
            sheet.Column(index + 1).Width = widths[index];
        }
        var header = sheet.Range(1, 1, 1, columns.Length);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#25405A");
        sheet.SheetView.FreezeRows(1);
    }

    private static string ArchiveTime(DateTime? utc) => utc is { } value
        ? TimeZoneInfo.ConvertTimeFromUtc(value, SchoolTimeZone).ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) : "";

    private static string ArchiveStatusText(ThesisArchiveStatus status) => status switch
    {
        ThesisArchiveStatus.Pending => SharedResourceText.Get("Exports.ThesisArchive.Pending"),
        ThesisArchiveStatus.Returned => SharedResourceText.Get("Exports.ThesisArchive.Returned"),
        ThesisArchiveStatus.Locked => SharedResourceText.Get("Exports.ThesisArchive.Locked"),
        ThesisArchiveStatus.AdvisorPending => SharedResourceText.Get("Exports.ThesisArchive.AdvisorPending"),
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    private sealed class ArchiveMaterialSource
    {
        public Guid ProjectId { get; init; }
        public Guid Id { get; init; }
        public int Version { get; init; }
    }

    private sealed record ArchiveMaterial(Guid ProjectId, string Kind, int Version, string FileName, long Length,
        DateTime CreatedAt, bool IsFinal);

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
}
