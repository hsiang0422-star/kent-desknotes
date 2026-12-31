using System.Text.Json;

namespace DeskNotes;

// Only portable preferences. Accounts, tokens, calendar IDs, events and memos stay on the device.
internal sealed record PortableSettings
{
    public int Version { get; init; } = 1;
    public int Split { get; init; }
    public int Range { get; init; }
    public int DefaultZoom { get; init; } = 100;
    public bool DefaultPin { get; init; }
    public bool HideEmpty { get; init; } = true;
    public bool Bar { get; init; } = true;
    public bool CalendarExpanded { get; init; }
    public int? WeekWidth { get; init; }
    public int? WeekViewHeight { get; init; }

    public static PortableSettings From(Config c)
    {
        var week = c.NoteOf("week");
        return new() { Split = c.Split, Range = c.Range, DefaultZoom = c.DefaultZoom,
            DefaultPin = c.DefaultPin, HideEmpty = c.HideEmpty, Bar = c.Bar,
            CalendarExpanded = c.CalendarExpanded, WeekWidth = week.CustomWidth, WeekViewHeight = week.CustomViewHeight };
    }

    public void Apply(Config c)
    {
        if (Version != 1) throw new InvalidDataException("不支援的設定檔版本。");
        c.Split = Math.Clamp(Split, 0, 2); c.Range = Math.Clamp(Range, 0, 2);
        c.DefaultZoom = DefaultZoom is 50 or 100 or 150 ? DefaultZoom : 100;
        c.DefaultPin = DefaultPin; c.HideEmpty = HideEmpty; c.Bar = Bar; c.CalendarExpanded = CalendarExpanded;
        var week = c.NoteOf("week");
        week.CustomWidth = WeekWidth is int w ? Math.Clamp(w, 220, 2000) : null;
        week.CustomViewHeight = WeekViewHeight is int h ? Math.Clamp(h, 60, 2000) : null;
    }

    public static async Task<PortableSettings> ReadAsync(Stream stream)
    {
        using var limited = new MemoryStream();
        byte[] buffer = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(buffer)) > 0)
        {
            if (limited.Length + count > 65536) throw new InvalidDataException("設定檔過大。");
            limited.Write(buffer, 0, count);
        }
        limited.Position = 0;
        var settings = await JsonSerializer.DeserializeAsync<PortableSettings>(limited);
        return settings is { Version: 1 } ? settings : throw new InvalidDataException("設定檔格式或版本不正確。");
    }

    public static Task WriteAsync(Stream stream, Config c) =>
        JsonSerializer.SerializeAsync(stream, From(c), new JsonSerializerOptions { WriteIndented = true });
}
