using System.Text.Json;

namespace Jiaowu.Api.Infrastructure.AcademicCalendar;

public sealed class HolidayCnClient(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<HolidayCnYear> GetYearAsync(int year, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync($"{year}.json", cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<HolidayCnYear>(JsonOptions, cancellationToken);
        if (payload is null || payload.Year != year || payload.Days.Count == 0)
            throw new InvalidOperationException("节假日数据格式无效或该年份暂无数据。");
        if (payload.Days.Any(day => string.IsNullOrWhiteSpace(day.Name) || day.Date.Year != year))
            throw new InvalidOperationException("节假日数据包含无效日期。");
        return payload;
    }
}

public sealed record HolidayCnYear(int Year, IReadOnlyList<string> Papers, IReadOnlyList<HolidayCnDay> Days);
public sealed record HolidayCnDay(string Name, DateOnly Date, bool IsOffDay);

/// <summary>
/// 将数据源中按日列出的同一连续节假日归并为一个校历日程。
/// 调休上班日与休息日即使同名也必须分别保留，避免错误地把工作日包含在假期范围内。
/// </summary>
public static class HolidayCnRanges
{
    public static IReadOnlyList<HolidayCnRange> Group(IEnumerable<HolidayCnDay> days) => days
        .OrderBy(day => day.Date)
        .GroupBy(day => new { day.Name, day.IsOffDay })
        .SelectMany(group => GroupConsecutive(group.Key.Name, group.Key.IsOffDay, group))
        .OrderBy(range => range.StartsOn)
        .ToList();

    private static IEnumerable<HolidayCnRange> GroupConsecutive(
        string name,
        bool isOffDay,
        IEnumerable<HolidayCnDay> days)
    {
        HolidayCnDay? first = null;
        HolidayCnDay? previous = null;
        foreach (var day in days.OrderBy(item => item.Date))
        {
            if (first is not null && previous is not null && day.Date > previous.Date.AddDays(1))
            {
                yield return new HolidayCnRange(name, first.Date, previous.Date, isOffDay);
                first = null;
            }

            first ??= day;
            previous = day;
        }

        if (first is not null && previous is not null)
            yield return new HolidayCnRange(name, first.Date, previous.Date, isOffDay);
    }
}

public sealed record HolidayCnRange(string Name, DateOnly StartsOn, DateOnly EndsOn, bool IsOffDay);
