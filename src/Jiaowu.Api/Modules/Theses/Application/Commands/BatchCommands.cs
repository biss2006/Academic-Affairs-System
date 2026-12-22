using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;
using static Jiaowu.Api.Modules.Theses.Domain.ThesisRules;

namespace Jiaowu.Api.Modules.Theses.Application.Commands;

internal sealed class BatchCommands(AppDbContext context, ICurrentUserDataScope current)
    : ThesisCommand(context, current)
{
    public async Task<ThesisResult> CreateBatch(ThesisBatchCreate request, CancellationToken ct)
    {
        if (!UserScope.CanAccessCollege(request.CollegeId)) return new Denied();
        if (request.QualityManagementEnabled && !ValidWeights(request.AdvisorWeight, request.ReviewerWeight, request.DefenseWeight))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.InvalidWeights"));
        if (!await db.Colleges.AnyAsync(x => x.Id == request.CollegeId && x.IsEnabled, ct) ||
            !await db.AcademicTerms.AnyAsync(x => x.Id == request.AcademicTermId && x.IsEnabled && !x.IsArchived, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.CollegeTermRequired"));
        if (request.ProposalDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalDeadlineBeforeToday"));
        if (request.SelectionEnabled && (request.SelectionDeadline is null || request.SelectionDeadline < SchoolToday || request.SelectionDeadline > request.ProposalDeadline))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionDeadlineRange"));
        if (request.ManuscriptDeadline < request.ProposalDeadline) return Error(SharedResourceText.Get("GraduationTheses.Messages.ManuscriptBeforeProposal"));
        if (await db.GraduationThesisBatches.AnyAsync(x => x.CollegeId == request.CollegeId &&
            x.GraduationYear == request.GraduationYear && x.AcademicTermId == request.AcademicTermId, ct))
            return new Changed(SharedResourceText.Get("GraduationTheses.Messages.CollegeBatchExists"));

        var batch = new GraduationThesisBatch
        {
            Name = request.Name.Trim(), GraduationYear = request.GraduationYear,
            AcademicTermId = request.AcademicTermId, CollegeId = request.CollegeId,
            ProposalDeadline = request.ProposalDeadline, ManuscriptDeadline = request.ManuscriptDeadline,
            SelectionEnabled = request.SelectionEnabled, SelectionDeadline = request.SelectionDeadline, ProcessManagementEnabled = request.ProcessManagementEnabled,
            QualityManagementEnabled = request.QualityManagementEnabled, AdvisorWeight = request.AdvisorWeight,
            ReviewerWeight = request.ReviewerWeight, DefenseWeight = request.DefenseWeight
        };
        db.GraduationThesisBatches.Add(batch);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex))
        {
            return new Changed(SharedResourceText.Get("GraduationTheses.Messages.CollegeBatchExists"));
        }
        return new Data(new { batch.Id });
    }

    public async Task<ThesisResult> UpdateBatch(Guid id, ThesisBatchUpdate request, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        if (batch.Revision != request.Revision) return Stale();
        if (request.ProposalDeadline != batch.ProposalDeadline && request.ProposalDeadline < SchoolToday)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalDeadlineBeforeToday"));
        var manuscriptDeadline = request.ClearManuscriptDeadline ? null : request.ManuscriptDeadline ?? batch.ManuscriptDeadline;
        if (batch.SelectionEnabled && (request.SelectionDeadline is null || request.SelectionDeadline > request.ProposalDeadline))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SelectionBeforeProposal"));
        if (batch.SelectionEnabled) batch.SelectionDeadline = request.SelectionDeadline;
        if (manuscriptDeadline < request.ProposalDeadline)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ManuscriptBeforeProposal"));
        batch.Name = request.Name.Trim();
        batch.ProposalDeadline = request.ProposalDeadline;
        batch.ManuscriptDeadline = manuscriptDeadline;
        batch.Revision = Guid.NewGuid();
        return await Save(ct);
    }

    public async Task<ThesisResult> OpenBatch(Guid id, ThesisRevision request, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        if (batch.IsOpen) return new Saved();
        if (batch.Revision != request.Revision) return Stale();
        if (batch.ProposalDeadline < SchoolToday) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalDeadlineUpdateRequired"));
        if (!await db.GraduationThesisProjects.AnyAsync(x => x.BatchId == id && x.AdvisorId != null, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.StudentsAndAssignmentsRequired"));
        batch.IsOpen = true;
        batch.Revision = Guid.NewGuid();
        return await Save(ct);
    }

    public async Task<ThesisResult> DeleteBatch(Guid id, Guid revision, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        if (batch.Revision != revision) return Stale();
        if (batch.IsOpen || await db.GraduationThesisProjects.AnyAsync(x => x.BatchId == id, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.BatchDeleteNotEmpty"));
        if (await db.ThesisTopics.AnyAsync(x => x.BatchId == id, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.BatchHasTopics"));

        db.GraduationThesisBatches.Remove(batch);
        return await Save(ct);
    }

    public async Task<ThesisResult> ImportStudents(Guid id, ThesisStudentImport request, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();

        var numbers = request.StudentNumbers.Select(x => x?.Trim() ?? "").ToArray();
        var lookupNumbers = numbers.Where(x => x.Length is > 0 and <= 64)
            .Select(x => x.ToUpperInvariant()).Distinct().ToArray();
        var students = await db.Students.AsNoTracking()
            .Where(x => x.AdministrativeClass!.Major!.CollegeId == batch.CollegeId &&
                lookupNumbers.Contains(x.StudentNumber.ToUpper()))
            .Select(x => new { x.Id, x.StudentNumber, x.Status, x.IsArchived, x.EnrollmentYear })
            .ToListAsync(ct);
        var roster = students.ToLookup(x => x.StudentNumber, StringComparer.OrdinalIgnoreCase);
        var ids = students.Select(x => x.Id).ToArray();
        var existing = await db.GraduationThesisProjects.AsNoTracking()
            .Where(x => x.GraduationYear == batch.GraduationYear && ids.Contains(x.StudentId))
            .ToDictionaryAsync(x => x.StudentId, x => x.BatchId, ct);

        var rows = new List<ThesisImportRow>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var number in numbers)
        {
            var matches = roster[number];
            var student = matches.FirstOrDefault();
            string status;
            if (number.Length is 0 or > 64) status = "InvalidNumber";
            else if (!seen.Add(number)) status = "DuplicateInput";
            else if (student is null) status = "NotFound";
            else if (matches.Skip(1).Any()) status = "Ambiguous";
            else if (student.IsArchived || student.Status != StudentStatus.Active || student.EnrollmentYear > batch.GraduationYear)
                status = "Ineligible";
            else if (existing.TryGetValue(student.Id, out var existingBatch))
                status = existingBatch == id ? "AlreadyImported" : "OtherBatch";
            else
            {
                db.GraduationThesisProjects.Add(new GraduationThesisProject
                {
                    BatchId = id, GraduationYear = batch.GraduationYear, StudentId = student.Id
                });
                status = "Imported";
            }
            rows.Add(new ThesisImportRow(number, status));
        }

        if (rows.Any(x => x.Status == "Imported"))
        {
            // The batch revision also guards imports against a simultaneous deletion.
            batch.Revision = Guid.NewGuid();
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Stale();
            }
            catch (DbUpdateException ex) when (IsDuplicateKey(ex) || IsForeignKeyViolation(ex))
            {
                return Stale();
            }
        }
        return new Data(rows);
    }

    public async Task<ThesisResult> Assign(Guid id, ThesisAssignment request, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Batch).Include(x => x.Student)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != request.Revision) return Stale();
        if (project.ProposalStatus is ThesisProposalStatus.Pending or ThesisProposalStatus.Approved)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProposalPreventsAssignmentEdit"));
        if (!await EligibleAdvisors(project.Batch!.CollegeId).AnyAsync(x => x.Id == request.AdvisorId, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ActiveAdvisorRequired"));

        var title = request.Title.Trim();
        var reason = request.ChangeReason?.Trim();
        if (project.Title == title && project.AdvisorId == request.AdvisorId) return new Saved();
        if (project.Title is not null && string.IsNullOrWhiteSpace(reason))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.AssignmentChangeReasonRequired"));
        if (project.Student!.UserId is { } studentUserId &&
            await db.Teachers.AnyAsync(x => x.Id == request.AdvisorId && x.UserId == studentUserId, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.SelfAdvisingNotAllowed"));

        db.ThesisAssignmentChanges.Add(new ThesisAssignmentChange
        {
            ProjectId = id, PreviousTitle = project.Title, PreviousAdvisorId = project.AdvisorId,
            Title = title, AdvisorId = request.AdvisorId, ChangedByUserId = UserScope.UserId, Reason = reason
        });
        project.Title = title;
        project.AdvisorId = request.AdvisorId;
        await SupersedeProcessRecords(id, ct);
        var selections = await db.ThesisSelectionApplications.Include(x => x.Topic).Where(x => x.ProjectId == id &&
            (x.Status == ThesisSelectionStatus.Pending || x.Status == ThesisSelectionStatus.Accepted || x.Status == ThesisSelectionStatus.Confirmed)).ToListAsync(ct);
        foreach (var selection in selections)
        {
            selection.Status = ThesisSelectionStatus.Withdrawn;
            selection.CollegeNote = reason ?? SharedResourceText.GetDefault("GraduationTheses.Messages.CollegeAssignment");
            selection.Revision = Guid.NewGuid();
            if (selection.Topic is not null) selection.Topic.Revision = Guid.NewGuid();
        }
        project.Revision = Guid.NewGuid();
        if (!project.Batch.IsOpen)
            project.Batch.Revision = Guid.NewGuid();
        return await Save(ct);
    }

    public async Task<ThesisResult> RemoveStudent(Guid id, Guid revision, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Batch).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != revision) return Stale();
        if (project.ProposalStatus != ThesisProposalStatus.NotSubmitted)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.ProjectHasProposal"));
        if (await db.ThesisSelectionApplications.AnyAsync(x => x.ProjectId == id, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProjectHasSelection"));
        if (await db.ThesisProcessRecords.AnyAsync(x => x.ProjectId == id, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.ProjectHasProcess"));

        project.Batch!.Revision = Guid.NewGuid();
        db.GraduationThesisProjects.Remove(project);
        return await Save(ct);
    }
}
