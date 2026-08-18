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
