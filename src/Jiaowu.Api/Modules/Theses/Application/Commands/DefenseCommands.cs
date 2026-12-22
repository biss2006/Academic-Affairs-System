using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Theses.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Theses.Application.ThesisResult;
using static Jiaowu.Api.Modules.Theses.Domain.ThesisRules;

namespace Jiaowu.Api.Modules.Theses.Application.Commands;

internal sealed class DefenseCommands(AppDbContext context, ICurrentUserDataScope current)
    : ThesisCommand(context, current)
{
    public async Task<ThesisResult> CreateDefensePanel(Guid id, ThesisDefensePanelRequest request, CancellationToken ct)
    {
        var batch = await ManagedBatches().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (batch is null) return new Missing();
        if (!batch.IsOpen) return Error(SharedResourceText.Get("GraduationTheses.Messages.OpenBatchRequired"));
        if (!await ValidPanelMembers(batch.CollegeId, request, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.DefensePanelMembersRequired"));
        var panel = new ThesisDefensePanel
        {
            BatchId = id, Name = request.Name.Trim(), StartsAt = request.StartsAt.UtcDateTime,
            Location = request.Location.Trim(), ChairId = request.ChairId,
            Members = request.MemberIds.Distinct().Select(x => new ThesisDefensePanelMember { TeacherId = x }).ToList()
        };
        db.ThesisDefensePanels.Add(panel);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex))
        {
            return new Changed(SharedResourceText.Get("GraduationTheses.Workflow.Messages.DefenseGroupExists"));
        }
        return new Data(new { panel.Id });
    }

    public async Task<ThesisResult> EditDefensePanel(Guid id, Guid panelId, ThesisDefensePanelRequest request, CancellationToken ct)
    {
        var college = await ManagedBatches().Where(x => x.Id == id).Select(x => (Guid?)x.CollegeId).SingleOrDefaultAsync(ct);
        if (college is null) return new Missing();
        var panel = await db.ThesisDefensePanels.Include(x => x.Members).SingleOrDefaultAsync(x => x.Id == panelId && x.BatchId == id, ct);
        if (panel is null) return new Missing();
        if (panel.Revision != request.Revision) return Stale();
        if (await db.ThesisDefenseRounds.AnyAsync(x => x.PanelId == panel.Id && x.Decision != null, ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.DefensePanelResultsPreventEdit"));
        if (!await ValidPanelMembers(college.Value, request, ct)) return Error(SharedResourceText.Get("GraduationTheses.Messages.DefensePanelMembersRequired"));
        var memberIds = request.MemberIds.Distinct().ToHashSet();
        var panelTeachers = memberIds.Append(request.ChairId).Distinct().ToArray();
        var studentUsers = db.ThesisDefenseRounds.Where(x => x.PanelId == panel.Id).Select(x => x.Project!.Student!.UserId);
        if (await db.Teachers.AnyAsync(x => panelTeachers.Contains(x.Id) && x.UserId != null && studentUsers.Contains(x.UserId), ct))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.StudentCannotJoinOwnPanel"));
        var existing = panel.Members.Select(x => x.TeacherId).ToHashSet();
        foreach (var member in panel.Members.Where(x => !memberIds.Contains(x.TeacherId)).ToArray())
            panel.Members.Remove(member);
        foreach (var member in memberIds.Except(existing))
            panel.Members.Add(new ThesisDefensePanelMember { TeacherId = member });
        panel.Name = request.Name.Trim();
        panel.StartsAt = request.StartsAt.UtcDateTime;
        panel.Location = request.Location.Trim();
        panel.ChairId = request.ChairId;
        panel.Revision = Guid.NewGuid();
        var affected = await db.ThesisDefenseRounds.Where(x => x.PanelId == panel.Id)
            .Select(x => new { x.ProjectId, x.Project!.Title, x.Project.Student!.UserId }).ToListAsync(ct);
        var chairUser = await db.Teachers.Where(x => x.Id == panel.ChairId).Select(x => x.UserId).SingleAsync(ct);
        foreach (var item in affected)
        {
            if (item.UserId is { } studentUser)
                Notify(studentUser, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseRescheduled"), item.Title!, item.ProjectId, "student");
            if (chairUser.HasValue)
                Notify(chairUser.Value, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseRescheduled"), item.Title!, item.ProjectId, "defense");
        }
        try
        {
            return await Save(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex))
        {
            return new Changed(SharedResourceText.Get("GraduationTheses.Workflow.Messages.DefenseGroupExists"));
        }
    }

    public async Task<ThesisResult> ScheduleDefense(Guid id, ThesisDefenseSchedule request, CancellationToken ct)
    {
        var project = await ManagedProjects().Include(x => x.Student).Include(x => x.Batch).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (project is null) return new Missing();
        if (project.Revision != request.Revision || project.Progress is not (ThesisProgress.ReadyForDefense or ThesisProgress.RedefenseRequired or ThesisProgress.DefenseScheduled))
            return Stale();
        var currentManuscript = await LatestManuscript(id, ct);
        if (project.Batch!.QualityManagementEnabled && (currentManuscript is null || project.EligibleManuscriptId != currentManuscript.Id ||
            !ValidThesisScore(currentManuscript.AdvisorScore) || !ValidThesisScore(currentManuscript.ReviewerScore)))
            return Error(SharedResourceText.Get("GraduationTheses.Quality.EligibilityRequired"));
        var panel = await db.ThesisDefensePanels.Include(x => x.Chair).SingleOrDefaultAsync(x => x.Id == request.PanelId && x.BatchId == project.BatchId, ct);
        if (panel is null) return Error(SharedResourceText.Get("GraduationTheses.Messages.DefensePanelRequired"));
        if (panel.Chair!.IsArchived || panel.Chair.Status != TeacherStatus.Active || panel.Chair.UserId is null)
            return Error(SharedResourceText.Get("GraduationTheses.Messages.DefenseChairUnavailable"));
        if (project.Student!.UserId is { } studentAccount &&
            (panel.Chair.UserId == studentAccount || await db.Set<ThesisDefensePanelMember>()
                .AnyAsync(x => x.PanelId == panel.Id && x.Teacher!.UserId == studentAccount, ct)))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.StudentCannotJoinOwnPanel"));

        var last = await db.ThesisDefenseRounds.Where(x => x.ProjectId == id).OrderByDescending(x => x.Round).FirstOrDefaultAsync(ct);
        if (project.Progress == ThesisProgress.DefenseScheduled)
        {
            if (last is null || last.Decision.HasValue) return Stale();
            if (last.PanelId == panel.Id) return new Saved();
            last.PanelId = panel.Id;
        }
        else
        {
            var manuscript = await LatestManuscript(id, ct);
            if (manuscript?.AdmittedToDefense != true) return Error(SharedResourceText.Get("GraduationTheses.Messages.ReviewedManuscriptRequired"));
            db.ThesisDefenseRounds.Add(new ThesisDefenseRound
            {
                ProjectId = id, PanelId = panel.Id, ManuscriptId = manuscript.Id, Round = (last?.Round ?? 0) + 1,
                AdvisorScore = project.Batch.QualityManagementEnabled ? manuscript.AdvisorScore : null,
                ReviewerScore = project.Batch.QualityManagementEnabled ? manuscript.ReviewerScore : null,
                AdvisorWeight = project.Batch.QualityManagementEnabled ? project.Batch.AdvisorWeight : 0,
                ReviewerWeight = project.Batch.QualityManagementEnabled ? project.Batch.ReviewerWeight : 0,
                DefenseWeight = project.Batch.QualityManagementEnabled ? project.Batch.DefenseWeight : 0
            });
        }
        panel.Revision = Guid.NewGuid();
        Transition(project, ThesisProgress.DefenseScheduled);
        if (project.Student.UserId is { } studentUser)
            Notify(studentUser, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseScheduled", panel.Name), project.Title!, id, "student");
        if (panel.Chair.UserId is { } chairUser)
            Notify(chairUser, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefensePending"), project.Title!, id, "defense");
        try
        {
            return await Save(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex))
        {
            return Stale();
        }
    }

    public async Task<ThesisResult> RecordDefense(Guid id, Guid roundId, ThesisDefenseResult request, CancellationToken ct)
    {
        var round = await db.ThesisDefenseRounds.Include(x => x.Panel).ThenInclude(x => x!.Chair)
            .Include(x => x.Project).ThenInclude(x => x!.Student).SingleOrDefaultAsync(x =>
                x.Id == roundId && x.ProjectId == id && x.Panel!.Chair!.UserId == UserScope.UserId &&
                x.Panel.Chair.Status == TeacherStatus.Active && !x.Panel.Chair.IsArchived, ct);
        if (round is null) return new Missing();
        var project = round.Project!;
        if (project.Student!.UserId == UserScope.UserId) return new Denied();
        if (project.Revision != request.Revision || project.Progress != ThesisProgress.DefenseScheduled || round.Decision.HasValue)
            return Stale();
        if (!Enum.IsDefined(request.Decision) || request.Score is not { } defenseScore || !ValidThesisScore(defenseScore) ||
            (request.Decision != ThesisDefenseDecision.Passed && string.IsNullOrWhiteSpace(request.Note)))
            return Error(SharedResourceText.Get("GraduationTheses.Messages.DefenseResultInvalid"));

        var score = defenseScore;
        if (round.AdvisorScore is { } advisor && round.ReviewerScore is { } reviewer)
        {
            if (!ValidWeights(round.AdvisorWeight, round.ReviewerWeight, round.DefenseWeight))
                return Error(SharedResourceText.Get("GraduationTheses.Quality.InvalidWeights"));
            score = DefenseScore(advisor, reviewer, score, round.AdvisorWeight, round.ReviewerWeight, round.DefenseWeight);
        }
        round.Decision = request.Decision;
        round.DefenseScore = request.Score;
        round.Score = score;
        round.Note = request.Note?.Trim();
        round.DecidedAt = DateTime.UtcNow;
        round.DecidedByUserId = UserScope.UserId;
        round.Panel!.Revision = Guid.NewGuid();
        var next = request.Decision switch
        {
            ThesisDefenseDecision.Revise => ThesisProgress.RevisionRequired,
            ThesisDefenseDecision.Redefend => ThesisProgress.RedefenseRequired,
            _ => ThesisProgress.ReadyToPublish
        };
        Transition(project, next);
        if (project.Student.UserId is { } studentUser && next != ThesisProgress.ReadyToPublish)
            Notify(studentUser, next == ThesisProgress.RevisionRequired ? NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseRevisionRequired") : NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseRepeatRequired"),
                project.Title!, id, "student");
        return await Save(ct);
    }

    public async Task<ThesisResult> PublishResults(Guid id, ThesisPublishRequest request, CancellationToken ct)
    {
        if (!await ManagedBatches().AnyAsync(x => x.Id == id, ct)) return new Missing();
        var ids = request.Results.Select(x => x.Id).Distinct().ToArray();
        if (ids.Length != request.Results.Length) return Error(SharedResourceText.Get("GraduationTheses.Messages.DuplicatePublicationStudents"));
        var results = await db.GraduationThesisProjects.Include(x => x.Student)
            .Where(x => x.BatchId == id && ids.Contains(x.Id)).ToListAsync(ct);
        var revisions = request.Results.ToDictionary(x => x.Id, x => x.Revision);
        if (results.Count != ids.Length || results.Any(x => x.Progress != ThesisProgress.ReadyToPublish || x.Revision != revisions[x.Id]))
            return Stale();

        var now = DateTime.UtcNow;
        foreach (var result in results)
        {
            Transition(result, ThesisProgress.Published);
            result.ResultPublishedAt = now;
            result.ResultPublishedByUserId = UserScope.UserId;
            if (result.Student!.UserId is { } student)
                Notify(student, NotificationText.Resource("Notifications.Templates.GraduationTheses.DefenseResultsPublished"), result.Title!, result.Id, "student");
        }
        return await Save(ct);
    }

    private async Task<bool> ValidPanelMembers(Guid collegeId, ThesisDefensePanelRequest request, CancellationToken ct)
    {
        var ids = request.MemberIds.Append(request.ChairId).Distinct().ToArray();
        return request.StartsAt != default && ids.Length >= 2 &&
            await EligibleAdvisors(collegeId).CountAsync(x => ids.Contains(x.Id), ct) == ids.Length;
    }
}
