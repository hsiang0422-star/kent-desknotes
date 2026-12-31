using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskNotes;

/// <summary>每張便利貼自己的位置與外觀。</summary>
internal sealed class NoteState
{
    public int? CustomWidth { get; set; }
    public int? CustomViewHeight { get; set; }
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Placed { get; set; }          // 使用者自己拖曳過；沒有的話由程式排列
    public bool Pin { get; set; }
    public bool Folded { get; set; }
    public int Zoom { get; set; } = 100;
    public int Color { get; set; }            // 0 = 自動
}

internal enum Side { None, Left, Top, Right, Bottom }

/// <summary>小工具的位置。X、Y 是中心點，收合和展開時才不會越移越遠。</summary>
internal sealed class BarState
{
    public int? X { get; set; }
    public int? Y { get; set; }
    public Side Side { get; set; } = Side.Left;
    public bool Vertical { get; set; }                                 // 沒有貼邊時沿用上次的方向
    public bool Folded { get; set; }
}

internal sealed class Config
{
    public bool CalendarExpanded { get; set; } = false;
    public int Split { get; set; }                                     // 0 一天一張、1 一個活動一張、2 整週一張
    public int Range { get; set; }                                     // 0 今天起 7 天、1 週一到週日、2 週日到週六
    /// <summary>1.5 以前只有兩種範圍時的設定，讀進來就換成 Range。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Rolling { get; set; }
    public int DefaultZoom { get; set; } = 100;                        // 新出現的便利貼沿用「全部」的設定
    public bool DefaultPin { get; set; }
    public bool NotesVisible { get; set; } = true;
    public bool HideEmpty { get; set; } = true;                        // 沒有活動的日子預設不顯示
    /// <summary>個別指定要不要顯示。日期用 yyyy-MM-dd，所以隱藏某一天不會影響隔天的便利貼。</summary>
    public Dictionary<string, bool> Show { get; set; } = [];
    public bool Bar { get; set; } = true;                              // 顯示浮動小工具
    public BarState BarAt { get; set; } = new();
    public bool TrayHintShown { get; set; }
    public List<string> HiddenCalendars { get; set; } = [];
    public Dictionary<string, NoteState> Notes { get; set; } = [];

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskNotes");
    static string FilePath => Path.Combine(Dir, "config.json");

    public NoteState NoteOf(string key) { if (!Notes.TryGetValue(key, out var n)) Notes[key] = n = new NoteState { Zoom = DefaultZoom, Pin = DefaultPin }; return n; }

    /// <summary>這台電腦第一次開啟程式。</summary>
    public static bool FirstRun => !File.Exists(FilePath);

    public static Config Load()
    {
        try
        {
            var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath))!;
            if (c.DefaultZoom is not (50 or 100 or 150)) c.DefaultZoom = 100;
            c.Split = Math.Clamp(c.Split, 0, 2); if (c.Rolling == false) c.Range = 1; c.Rolling = null; c.Range = Math.Clamp(c.Range, 0, 2); c.HiddenCalendars ??= []; c.Notes ??= []; c.Show ??= []; c.BarAt ??= new();
            if (c.BarAt.X == null) c.BarAt.Side = Side.Left;      // 還沒移動過，一律用預設位置
            string old = DateTime.Today.AddDays(-7).ToString("yyyy-MM-dd");
            foreach (var k in c.Show.Keys.Where(k => k.Length == 10 && string.CompareOrdinal(k, old) < 0).ToArray()) c.Show.Remove(k);
            foreach (var k in c.Notes.Where(n => n.Value == null).Select(n => n.Key).ToArray()) c.Notes.Remove(k);
            foreach (var n in c.Notes.Values) if (n.Zoom is not (50 or 100 or 150)) n.Zoom = 100;
            return c;
        }
        catch { return new Config(); }
    }

    public void Save() { try { WriteFile(FilePath, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this))); } catch { } }

    static void WriteFile(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path + ".tmp", data);
        File.Move(path + ".tmp", path, true);
    }

    // 登入憑證與活動快取都用 Windows 的使用者金鑰加密，換一個 Windows 帳號或電腦就無法讀取
    public static void SaveSecret<T>(string name, T value) => WriteFile(Path.Combine(Dir, name), ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(value), null, DataProtectionScope.CurrentUser));
    public static T? LoadSecret<T>(string name) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(Dir, name)), null, DataProtectionScope.CurrentUser)); } catch { return null; }
    }
    public static void DeleteSecret(string name) { try { File.Delete(Path.Combine(Dir, name)); } catch { } }
}

internal sealed record Cache(DateTime Saved, List<CalendarInfo> Calendars, List<EventItem> Events);
