using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Dormitories.Contracts;
using static Jiaowu.Api.Modules.Dormitories.Application.DormitoryResult;

namespace Jiaowu.Api.Modules.Dormitories.Application.Queries;

internal sealed class ApplicationQueries(AppDbContext db, ICurrentUserDataScope scope)
{
    private readonly DormitoryAccess access = new(db, scope);

    public async Task<DormitoryResult> GetApplications(DormitoryApplicationStatus? status = null,
        DormitoryApplicationType? type = null, int? page = null, int? pageSize = null,
        CancellationToken ct = default, Guid? id = null)
    {
        var source = access.ApplyApplicationScope(db.DormitoryApplications.AsNoTracking());
        if (id.HasValue) source = source.Where(x => x.Id == id.Value);
        if (status.HasValue) source = source.Where(x => x.Status == status.Value);
        if (type.HasValue) source = source.Where(x => x.Type == type.Value);
        var ordered = source.OrderByDescending(x => x.SubmittedAt).ThenByDescending(x => x.Id);
        var projection = ordered.Select(x => new
        {
            x.Id,
            x.Type,
            x.Status,
            x.Reason,
            x.SubmittedAt,
            x.StudentId,
            x.Student!.StudentNumber,
            StudentName = x.Student.Name,
            CollegeName = x.Student.AdministrativeClass!.Major!.College!.Name,
            ClassName = x.Student.AdministrativeClass.Name,
            Current = db.DormitoryBeds.Where(b => b.Id == x.CurrentBedId).Select(b => b.DormitoryRoom!.DormitoryBuilding!.Name + " " + b.DormitoryRoom.RoomNumber + "-" + b.BedNumber).FirstOrDefault(),
            PreferredBuildingName = x.PreferredBuilding != null ? x.PreferredBuilding.Name : null,
            PreferredRoomNumber = x.PreferredRoom != null ? x.PreferredRoom.RoomNumber : null,
            x.CounselorComment,
            x.CounselorReviewedAt,
            x.FinalComment,
            x.FinalReviewedAt,
            x.TargetBedId
        });
        if (!page.HasValue && !pageSize.HasValue) return new Data(await projection.ToListAsync(ct));
        var normalizedPage = Math.Max(1, page ?? 1);
        var normalizedPageSize = Math.Clamp(pageSize ?? 20, 1, 100);
        var total = await source.CountAsync(ct);
        var items = await projection.Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize).ToListAsync(ct);
        return new Data(new PagedResult<object>(items.Cast<object>().ToList(), total,
            normalizedPage, normalizedPageSize));
    }

    public async Task<DormitoryResult> GetMyApplications(CancellationToken ct)
    {
        var studentId = await access.CurrentStudentId(ct);
        if (studentId is null) return new Blocked(SharedResourceText.Get("DormitoryServices.StudentProfile.NotLinked"));
        var items = await db.DormitoryApplications.AsNoTracking().Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.SubmittedAt).Select(x => new
            {
                x.Id,
                x.Type,
                x.Status,
                x.Reason,
                x.SubmittedAt,
                PreferredBuildingName = x.PreferredBuilding != null ? x.PreferredBuilding.Name : null,
                PreferredRoomNumber = x.PreferredRoom != null ? x.PreferredRoom.RoomNumber : null,
                x.CounselorComment,
                x.FinalComment,
                x.FinalReviewedAt
            }).ToListAsync(ct);
        return new Data(items);
    }
}
