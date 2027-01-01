using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.AcademicCalendar;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.AcademicCalendar.Contracts;

namespace Jiaowu.Api.Modules.AcademicCalendar.Application.Commands;

internal abstract record CalendarResult
{
    internal sealed record Created(AcademicCalendarEvent Item) : CalendarResult;
    internal sealed record Updated(AcademicCalendarEvent Item) : CalendarResult;
    internal sealed record Missing : CalendarResult;
    internal sealed record Deleted : CalendarResult;
    internal sealed record Invalid(string Detail) : CalendarResult;
    internal sealed record Unavailable : CalendarResult;
    internal sealed record Synced(int Year, int SyncedCount, int SourceDayCount, int ReplacedCount,
        IReadOnlyList<string> Papers) : CalendarResult;
}

internal sealed class CalendarCommands(AppDbContext db, HolidayCnClient holidayCnClient)
{
    public async Task<CalendarResult> CreateAsync(AcademicCalendarEventRequest request, CancellationToken cancellationToken)
    {
        var validation = await ValidateAsync(request, cancellationToken);
        if (validation is not null) return validation;
        var item = new AcademicCalendarEvent { Title = request.Title.Trim() };
        Apply(item, request);
        db.AcademicCalendarEvents.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        await db.Entry(item).Reference(x => x.AcademicTerm).LoadAsync(cancellationToken);
        return new CalendarResult.Created(item);
    }

    public async Task<CalendarResult> UpdateAsync(Guid id, AcademicCalendarEventRequest request, CancellationToken cancellationToken)
    {
        var validation = await ValidateAsync(request, cancellationToken);
        if (validation is not null) return validation;
        var item = await db.AcademicCalendarEvents.Include(x => x.AcademicTerm).FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (item is null) return new CalendarResult.Missing();
        item.Title = request.Title.Trim();
        Apply(item, request);
        await db.SaveChangesAsync(cancellationToken);
        item.AcademicTerm = await db.AcademicTerms.AsNoTracking()
            .FirstAsync(x => x.Id == item.AcademicTermId, cancellationToken);
        return new CalendarResult.Updated(item);
    }

    public async Task<CalendarResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var item = await db.AcademicCalendarEvents.FindAsync([id], cancellationToken);
        if (item is null) return new CalendarResult.Missing();
        db.AcademicCalendarEvents.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
        return new CalendarResult.Deleted();
    }

    public async Task<CalendarResult> SyncHolidaysAsync(HolidaySyncRequest request, CancellationToken cancellationToken)
    {
        if (request.Year is < 2000 or > 2100) return new CalendarResult.Invalid(SharedResourceText.Get("AcademicCalendar.Year.Range"));
        if (!await db.AcademicTerms.AnyAsync(item => item.Id == request.AcademicTermId && item.IsEnabled, cancellationToken)) return new CalendarResult.Invalid(SharedResourceText.Get("AcademicCalendar.Term.Unavailable"));
        HolidayCnYear source;
        try { source = await holidayCnClient.GetYearAsync(request.Year, cancellationToken); }
        catch (HttpRequestException) { return new CalendarResult.Unavailable(); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return new CalendarResult.Unavailable(); }
        catch (InvalidOperationException exception) { return new CalendarResult.Invalid(exception.Message); }

        var existing = await db.AcademicCalendarEvents.Where(item => item.AcademicTermId == request.AcademicTermId && item.Source == AcademicCalendarEventSource.HolidayCn && item.SourceYear == request.Year).ToListAsync(cancellationToken);
        var ranges = HolidayCnRanges.Group(source.Days);
        db.AcademicCalendarEvents.RemoveRange(existing);
        db.AcademicCalendarEvents.AddRange(ranges.Select(range => new AcademicCalendarEvent
        {
            AcademicTermId = request.AcademicTermId,
            Title = range.Name,
            Kind = AcademicCalendarEventKind.PublicHoliday,
            StartsOn = range.StartsOn,
            EndsOn = range.StartsOn == range.EndsOn ? null : range.EndsOn,
            ReminderDays = range.IsOffDay ? 3 : 0,
            Description = SharedResourceText.GetDefault(range.IsOffDay
                ? "AcademicCalendar.Holiday.RestDay" : "AcademicCalendar.Holiday.WorkDay"),
            Source = AcademicCalendarEventSource.HolidayCn,
            SourceYear = request.Year,
            IsOffDay = range.IsOffDay
        }));
        await db.SaveChangesAsync(cancellationToken);
        return new CalendarResult.Synced(request.Year, ranges.Count, source.Days.Count, existing.Count, source.Papers);
    }

    private static void Apply(AcademicCalendarEvent item, AcademicCalendarEventRequest request)
    {
        item.AcademicTermId = request.AcademicTermId;
        item.Kind = request.Kind;
        item.StartsOn = request.StartsOn;
        item.EndsOn = request.EndsOn;
        item.ReminderDays = request.ReminderDays;
        item.AudienceRoles = SerializeRoles(request.AudienceRoles);
        item.Description = request.Description?.Trim();
        item.IsEnabled = request.IsEnabled;
    }

    private async Task<CalendarResult.Invalid?> ValidateAsync(AcademicCalendarEventRequest request, CancellationToken cancellationToken)
    {
        if (request.EndsOn.HasValue && request.EndsOn < request.StartsOn) return new CalendarResult.Invalid(SharedResourceText.Get("AcademicCalendar.Event.EndBeforeStart"));
        if (!await db.AcademicTerms.AnyAsync(x => x.Id == request.AcademicTermId && x.IsEnabled, cancellationToken)) return new CalendarResult.Invalid(SharedResourceText.Get("AcademicCalendar.Term.Unavailable"));
        if (request.AudienceRoles.Any(role => !KnownRoles.Contains(role))) return new CalendarResult.Invalid(SharedResourceText.Get("AcademicCalendar.AudienceRole.Invalid"));
        return null;
    }

    private static readonly HashSet<string> KnownRoles = [SystemRoles.SuperAdmin, SystemRoles.AcademicAdmin, SystemRoles.CollegeAdmin, SystemRoles.Leader, SystemRoles.Counselor, SystemRoles.Teacher, SystemRoles.Student, SystemRoles.MaintenanceAdmin, SystemRoles.MaintenanceStaff, SystemRoles.PhysicalEducationAdmin, SystemRoles.DormitoryAdmin, SystemRoles.StudentAffairsAdmin];
    private static string? SerializeRoles(IReadOnlyCollection<string> roles) => roles.Count == 0 ? null : string.Join(',', roles.Distinct().Order());
}
