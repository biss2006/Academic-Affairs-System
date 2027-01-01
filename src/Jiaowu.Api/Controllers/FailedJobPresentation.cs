using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Examinations.Application;
using Jiaowu.Api.Modules.Experiments.Application;
using Jiaowu.Api.Modules.Scheduling.Application;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Modules.Operations.Contracts;
using Jiaowu.Api.Modules.Operations.Application.Queries;

namespace Jiaowu.Api.Controllers;

internal static class FailedJobPresentation
{
    public static FailedBackgroundJobItem Present(FailedJobRow row, int attempts)
    {
        var (label, context) = row.Kind switch
        {
            BackgroundJobKind.AutomaticSchedule => ("Schedules.Job.AutomaticTitle", "Schedules.Job.Plan"),
            BackgroundJobKind.SchedulePublish => ("Schedules.Job.PublishTitle", "Schedules.Job.Plan"),
            BackgroundJobKind.MakeupExamAuto => ("Exams.Job.AutoLabel", "Operations.Publish.MakeupPlan"),
            BackgroundJobKind.ExamArrangement => (ExamArrangementKind)row.Variant == ExamArrangementKind.FormalExam
                ? ("Exams.Job.FormalLabel", "Operations.Publish.FormalPlan")
                : ("Exams.Job.MakeupLabel", "Operations.Publish.MakeupPlan"),
            BackgroundJobKind.ExamSignInExport => ("Exams.Job.SignInLabel", "Exams.Job.SignInFile"),
            BackgroundJobKind.ExamPublish => (ExamPublishJobKind)row.Variant switch
            {
                ExamPublishJobKind.ExperimentProjects => ("Operations.Publish.Lab", "ApprovalForms.Fields.LabProject"),
                ExamPublishJobKind.FormalExam => ("Operations.Publish.Formal", "Operations.Publish.FormalPlan"),
                _ => ("Operations.Publish.Makeup", "Operations.Publish.MakeupPlan")
            },
            BackgroundJobKind.CourseGradeStatisticsRefresh => ("Operations.Jobs.GradeRefresh", "Operations.Jobs.Grades"),
            BackgroundJobKind.GraduationAuditCalculation => ("GraduationAudits.Job.Title", "GraduationAudits.Job.Title"),
            BackgroundJobKind.DegreeAwardCalculation => ("DegreeAwards.Job.Title", "DegreeAwards.Job.Title"),
            BackgroundJobKind.DormitoryAutomaticAllocation => ("Operations.Jobs.Allocation", "Operations.Jobs.Allocation"),
            BackgroundJobKind.DormitoryHygieneCalculation => ("Operations.Jobs.Hygiene", "Operations.Jobs.HygieneContext"),
            BackgroundJobKind.ComprehensiveAssessmentCalculation => ("Operations.Jobs.Assessment", "Operations.Jobs.Assessment"),
            _ => throw new ArgumentOutOfRangeException(nameof(row))
        };
        var message = row.Kind switch
        {
            BackgroundJobKind.AutomaticSchedule or BackgroundJobKind.SchedulePublish =>
                row.Error is null ? null : ScheduleJobText.Read(row.Error),
            BackgroundJobKind.ExamPublish when (ExamPublishJobKind)row.Variant == ExamPublishJobKind.ExperimentProjects =>
                ExperimentPublication.ErrorMessage(row.Error),
            BackgroundJobKind.MakeupExamAuto or BackgroundJobKind.ExamArrangement or
                BackgroundJobKind.ExamSignInExport or BackgroundJobKind.ExamPublish => ExamJobText.Read(row.Error),
            BackgroundJobKind.GraduationAuditCalculation or BackgroundJobKind.DegreeAwardCalculation =>
                GraduationText.Error(row.Error),
            _ => row.Error
        };
        return new(row.Id, row.Kind.ToString(), SharedResourceText.Get(label),
            row.Context ?? SharedResourceText.Get(context), message ?? SharedResourceText.Get("Operations.Publish.NoDetails"),
            row.CreatedAt, row.StartedAt, row.CompletedAt, attempts);
    }
}
