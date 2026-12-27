using Microsoft.Win32;

namespace DeskNotes;

/// <summary>開機自動啟動：只寫入目前使用者的設定，不需要系統管理員權限。</summary>
internal static class Startup
{
    const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run", Value = "DeskNotes";
    static string Command => $"\"{Environment.ProcessPath}\" --startup";

    public static bool Enabled { get { try { using var k = Registry.CurrentUser.OpenSubKey(KeyPath); return k?.GetValue(Value) is string; } catch { return false; } } }
    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(KeyPath);
        if (on) k.SetValue(Value, Command); else k.DeleteValue(Value, false);
    }
    /// <summary>exe 換了位置之後，跟著更新路徑。</summary>
    public static void Refresh() { try { if (Enabled) Set(true); } catch { } }
}
