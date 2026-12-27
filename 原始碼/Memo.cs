using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskNotes;

internal enum MemoKind { Todo, Text }

internal sealed class MemoItem
{
    static int _next;
    /// <summary>只在執行期間用來辨認是哪一項。</summary>
    [JsonIgnore] public int Uid { get; } = ++_next;
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

/// <summary>只存在這台電腦的便條，和 Google 行事曆無關。</summary>
internal sealed class Memo
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public MemoKind Kind { get; set; }
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";                 // 換行用 \n
    public List<MemoItem> Items { get; set; } = [];

    [JsonIgnore] public string Key => "m:" + Id;
    [JsonIgnore] public string Name => Title != "" ? Title : Kind == MemoKind.Todo ? "待辦事項" : "便條";
    [JsonIgnore] public bool IsEmpty => Title == "" && (Kind == MemoKind.Todo ? Items.Count == 0 : Text == "");

    /// <summary>待辦和文字互換，內容一行對一項。</summary>
    public void Convert()
    {
        if (Kind == MemoKind.Todo) { Text = string.Join("\n", Items.Select(i => (i.Done ? "✓ " : "") + i.Text)); Items = []; Kind = MemoKind.Text; }
        else
        {
            Items = [.. Text.Split('\n').Select(l => l.Trim()).Where(l => l != "").Select(l => l.StartsWith("✓ ") ? new MemoItem { Text = l[2..], Done = true } : new MemoItem { Text = l })];
            Text = ""; Kind = MemoKind.Todo;
        }
    }
}

/// <summary>便條的存檔。內容沒有其他副本，所以每次存檔都保留前一份，讀不到時也不會用空白內容蓋掉原檔。</summary>
internal static class MemoStore
{
    static string FilePath => Path.Combine(Config.Dir, "memos.json");
    static string BackupPath => FilePath + ".bak";
    static string _saved = "";

    public static List<Memo> Load()
    {
        if (Read(FilePath) is { } m) { _saved = JsonSerializer.Serialize(m); return m; }
        // 壞掉的檔案另外留著，再讀前一份
        try { if (File.Exists(FilePath)) File.Move(FilePath, Path.Combine(Config.Dir, $"memos-{DateTime.Now:yyyyMMdd-HHmmss}.damaged.json")); } catch { }
        return Read(BackupPath) ?? [];
    }

    static List<Memo>? Read(string path)
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<Memo>>(File.ReadAllText(path));
            if (list == null) return null;
            list.RemoveAll(m => m == null);
            foreach (var m in list) { m.Title ??= ""; m.Text ??= ""; m.Items ??= []; m.Items.RemoveAll(i => i == null); foreach (var i in m.Items) i.Text ??= ""; if (string.IsNullOrEmpty(m.Id)) m.Id = Guid.NewGuid().ToString("N"); }
            return [.. list.DistinctBy(m => m.Id)];
        }
        catch { return null; }
    }

    /// <summary>存檔失敗會丟出例外，由呼叫端告訴使用者。</summary>
    public static void Save(List<Memo> memos)
    {
        string json = JsonSerializer.Serialize(memos);
        if (json == _saved) return;
        Directory.CreateDirectory(Config.Dir);
        string tmp = FilePath + ".tmp";
        using (var f = File.Create(tmp)) { f.Write(Encoding.UTF8.GetBytes(json)); f.Flush(true); }
        if (File.Exists(FilePath)) File.Copy(FilePath, BackupPath, true);
        File.Move(tmp, FilePath, true);
        _saved = json;
    }
}
