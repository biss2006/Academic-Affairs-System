using Jiaowu.Api.Infrastructure.Localization;
using System.Text.Json;

namespace Jiaowu.Api.Infrastructure.AcademicCalendar;

public sealed class HolidayCnClient(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<HolidayCnYear> GetYearAsync(int year, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync($"{year}.json", cancellationToken);
        response.EnsureSuccessStatusCode();
        try
        {
            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("year", out var sourceYear) || sourceYear.ValueKind != JsonValueKind.Number || !sourceYear.TryGetInt32(out var parsedYear) || parsedYear != year
                || !root.TryGetProperty("days", out var days) || days.ValueKind != JsonValueKind.Array || days.GetArrayLength() == 0
                || !root.TryGetProperty("papers", out var papers) || papers.ValueKind != JsonValueKind.Array || papers.EnumerateArray().Any(p => p.ValueKind != JsonValueKind.String))
                throw new InvalidOperationException(SharedResourceText.Get("AcademicCalendar.Holiday.DataInvalid"));
            var seen = new HashSet<DateOnly>();
            foreach (var day in days.EnumerateArray())
            {
                if (day.ValueKind != JsonValueKind.Object || !day.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString())
                    || !day.TryGetProperty("date", out var date) || date.ValueKind != JsonValueKind.String || !DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", out var parsedDate)
                    || parsedDate.Year != year || !seen.Add(parsedDate)
                    || !day.TryGetProperty("isOffDay", out var isOffDay) || isOffDay.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw new InvalidOperationException(SharedResourceText.Get("AcademicCalendar.Holiday.DateInvalid"));
            }
            return root.Deserialize<HolidayCnYear>(JsonOptions) ?? throw new InvalidOperationException(SharedResourceText.Get("AcademicCalendar.Holiday.DataInvalid"));
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(SharedResourceText.Get("AcademicCalendar.Holiday.DataInvalid"), exception);
        }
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
