namespace DeskNotes;

/// <summary>一個行事曆。</summary>
internal sealed record CalendarInfo(string Id, string Name, string Color, bool CanWrite, bool Primary);

/// <summary>一筆活動。全天活動的 End 是最後一天的隔天零時（和 Google 相同）。</summary>
internal sealed record EventItem
{
    public string Id { get; init; } = "";
    public string CalendarId { get; init; } = "";
    public string Title { get; init; } = "";
    public string Location { get; init; } = "";
    public string Notes { get; init; } = "";
    public bool AllDay { get; init; }
    public DateTime Start { get; init; }
    public DateTime End { get; init; }
    public string SeriesId { get; init; } = "";        // 重複活動所屬系列
    public string ETag { get; init; } = "";
    public string Link { get; init; } = "";
    public bool HasGuests { get; init; }
    public bool Locked { get; init; }                  // 生日等無法修改的活動
    public bool IsSeries => SeriesId != "";

    public bool OnDay(DateTime day) => Start < day.AddDays(1) && (End > day || (Start == End && Start >= day));

    /// <summary>在某一天要顯示的時間文字，跨日活動會標示接續。</summary>
    public string TimeText(DateTime day)
    {
        if (AllDay) return "全天";
        bool before = Start < day, after = End > day.AddDays(1);
        if (before && after) return "整天";
        if (before) return $"到 {End:HH:mm}";
        if (after) return $"{Start:HH:mm} 起";
        return Start == End ? $"{Start:HH:mm}" : $"{Start:HH:mm}–{End:HH:mm}";
    }
}

/// <summary>Failed 是這次讀不到活動的行事曆 ID。</summary>
internal sealed record SyncResult(List<CalendarInfo> Calendars, List<EventItem> Events, List<string> Failed, List<string>? Errors = null);

internal interface ICalendarService
{
    /// <summary>讀取行事曆清單和期間內的活動，hidden 是不用讀取活動的行事曆。</summary>
    Task<SyncResult> SyncAsync(DateTime from, DateTime to, IReadOnlyCollection<string> hidden, CancellationToken ct = default);
    Task AddAsync(EventItem e);
    /// <summary>只送出有改變的欄位。series 為 true 時套用到整個重複系列。</summary>
    Task UpdateAsync(EventItem before, EventItem after, bool series);
    Task DeleteAsync(EventItem e, bool series);
    /// <summary>不為空時，表示不能一次修改整個系列的時間。</summary>
    string SeriesMoveError { get; }
    /// <summary>修改或刪除時，確定不會寄通知給受邀者。</summary>
    bool SilentGuests { get; }
}

/// <summary>可以直接顯示給使用者看的錯誤。</summary>
internal sealed class FriendlyException(string message, FriendlyException.Kind kind = FriendlyException.Kind.Other) : Exception(message)
{
    public enum Kind { Other, NeedLogin, ApiDisabled, Changed }
    public Kind Reason { get; } = kind;
}

internal static class Week
{
    /// <summary>這一段日期的第一天。range：0 今天起 7 天、1 週一到週日、2 週日到週六。</summary>
    public static DateTime First(DateTime today, int range) => today.Date.AddDays(range switch { 1 => -(((int)today.DayOfWeek + 6) % 7), 2 => -(int)today.DayOfWeek, _ => 0 });
    public static string Name(DateTime d) => "日一二三四五六"[(int)d.DayOfWeek].ToString();
    public static string Relative(DateTime d, DateTime today) => (d.Date - today.Date).Days switch { 0 => "今天", 1 => "明天", 2 => "後天", _ => "週" + Name(d) };
}
