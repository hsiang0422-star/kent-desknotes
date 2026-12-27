namespace DeskNotes;

/// <summary>範例資料：還沒連結 Google 時可以先試用，內容只存在記憶體。</summary>
internal sealed class DemoCalendar : ICalendarService
{
    readonly List<EventItem> _all = [];
    int _next;

    public DemoCalendar(DateTime today)
    {
        void Add(int day, string from, string to, string title, string place = "", string cal = "work", string series = "")
        {
            var d = today.Date.AddDays(day);
            bool all = from == "";
            _all.Add(new EventItem { Id = "d" + _next++, CalendarId = cal, Title = title, Location = place, AllDay = all, Start = all ? d : d + TimeSpan.Parse(from), End = all ? d.AddDays(1) : d + TimeSpan.Parse(to), SeriesId = series });
        }
        Add(0, "08:00", "08:40", "導師時間", "七年三班教室", series: "s1"); Add(0, "10:10", "10:55", "資訊課：簡報製作", "電腦教室"); Add(0, "13:20", "15:00", "教學研究會", "二樓會議室");
        Add(1, "", "", "繳交段考試題"); Add(1, "08:00", "08:40", "導師時間", "七年三班教室", series: "s1"); Add(1, "18:30", "20:00", "家庭聚餐", "", "home");
        Add(2, "09:00", "12:00", "行政會報", "校長室"); Add(2, "14:10", "14:55", "資訊課：影片剪輯", "電腦教室");
        Add(3, "", "", "校外教學", "科學博物館"); Add(4, "12:30", "13:10", "社團幹部訓練", "活動中心"); Add(4, "16:00", "17:00", "親師座談準備");
        Add(6, "09:30", "11:00", "帶孩子上游泳課", "", "home");
    }

    public string SeriesMoveError => "";
    public bool SilentGuests => true;
    public Task<SyncResult> SyncAsync(DateTime from, DateTime to, IReadOnlyCollection<string> hidden, CancellationToken ct = default) => Task.FromResult(new SyncResult(
        [new("work", "學校（範例）", "#7bbde8", true, true), new("home", "家庭（範例）", "#f29cb4", true, false)],
        [.. _all.Where(e => !hidden.Contains(e.CalendarId) && e.Start < to && e.End > from)], []));
    public Task AddAsync(EventItem e) { _all.Add(e with { Id = "d" + _next++ }); return Task.CompletedTask; }
    public Task UpdateAsync(EventItem a, EventItem b, bool series)
    {
        for (int i = 0; i < _all.Count; i++)
        {
            var e = _all[i];
            if (e.Id == a.Id) _all[i] = b;
            else if (series && a.IsSeries && e.SeriesId == a.SeriesId) _all[i] = e with { Title = b.Title, Location = b.Location, Notes = b.Notes, Start = e.Start + (b.Start - a.Start), End = e.End + (b.End - a.End) };
        }
        return Task.CompletedTask;
    }
    public Task DeleteAsync(EventItem e, bool series) { _all.RemoveAll(x => x.Id == e.Id || (series && e.IsSeries && x.SeriesId == e.SeriesId)); return Task.CompletedTask; }
}
