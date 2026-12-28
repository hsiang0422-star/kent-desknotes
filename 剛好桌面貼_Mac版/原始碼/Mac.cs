using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace DeskNotes;

/// <summary>Mac 專屬功能：全域快速鍵、隱藏整個程式、滑鼠位置、鑰匙圈和登入時啟動。</summary>
internal static unsafe partial class Mac
{
    static readonly bool On = OperatingSystem.IsMacOS();

    // ── Objective-C ────────────────────────

    const string ObjC = "/usr/lib/libobjc.A.dylib", Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    [StructLayout(LayoutKind.Sequential)] struct CGPoint { public double X, Y; }
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint objc_getClass(string name);
    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)] private static partial nint sel_registerName(string name);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial nint Send(nint obj, nint sel);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial nint Send(nint obj, nint sel, nint arg);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial CGPoint SendPoint(nint obj, nint sel);
    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")] private static partial byte SendBool(nint obj, nint sel);
    static nint App => Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));

    /// <summary>滑鼠在整個桌面上的位置（左上角是原點）。拖曳時視窗一直在動，用視窗內的座標會抖動。</summary>
    public static Point? Mouse(int primaryHeight)
    {
        if (!On) return null;
        var p = SendPoint(objc_getClass("NSEvent"), sel_registerName("mouseLocation"));
        return new((int)Math.Round(p.X), (int)Math.Round(primaryHeight - p.Y));
    }

    public static bool Hidden => On && SendBool(App, sel_registerName("isHidden")) != 0;
    public static void Hide() { if (On) Send(App, sel_registerName("hide:"), 0); }
    /// <summary>恢復顯示，但不搶走目前視窗的焦點。</summary>
    public static void Unhide() { if (On) Send(App, sel_registerName("unhideWithoutActivation")); }
    public static void Activate() { if (On) Send(App, sel_registerName("activateIgnoringOtherApps:"), 1); }

    // ── 全域快速鍵（不需要「輔助使用」權限）──────────────

    [StructLayout(LayoutKind.Sequential)] struct EventType { public uint Class, Kind; }
    [StructLayout(LayoutKind.Sequential)] struct HotKeyId { public uint Signature, Id; }
    [LibraryImport(Carbon)] private static partial nint GetApplicationEventTarget();
    [LibraryImport(Carbon)] private static partial int InstallEventHandler(nint target, delegate* unmanaged<nint, nint, nint, int> handler, nuint count, EventType* types, nint data, nint* handlerRef);
    [LibraryImport(Carbon)] private static partial int RegisterEventHotKey(uint key, uint modifiers, HotKeyId id, nint target, uint options, nint* hotKey);
    static Action? _pressed;
    [UnmanagedCallersOnly] static int OnHotKey(nint next, nint e, nint data) { Avalonia.Threading.Dispatcher.UIThread.Post(() => _pressed?.Invoke()); return 0; }

    /// <summary>登記快速鍵，回傳實際可用的那一組；都被占用時回傳空字串。</summary>
    public static string HotKey(Action pressed)
    {
        _pressed = pressed;
        if (!On) return "Control + Option + H";
        var type = new EventType { Class = 0x6B657962, Kind = 5 };                        // 'keyb'、按下
        if (InstallEventHandler(GetApplicationEventTarget(), &OnHotKey, 1, &type, 0, null) != 0) return "";
        const uint control = 0x1000, option = 0x0800, command = 0x0100;
        foreach (var (key, mod, name) in new[] { (4u, control | option, "Control + Option + H"), (45u, control | option, "Control + Option + N"), (4u, control | option | command, "Control + Option + Command + H") })
        {
            nint r; if (RegisterEventHotKey(key, mod, new HotKeyId { Signature = 0x4B444E54, Id = 1 }, GetApplicationEventTarget(), 0, &r) == 0) return name;
        }
        return "";
    }

    // ── 加密 ───────────────────────────────

    const string Service = "tw.kentxchang.desknotes", Account = "DeskNotes";
    static byte[]? _key;

    static (int code, string text) Run(string file, string[] args, string? input = null)
    {
        var s = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = input != null, UseShellExecute = false };
        foreach (var a in args) s.ArgumentList.Add(a);
        using var p = Process.Start(s)!;
        _ = p.StandardError.ReadToEndAsync();
        if (input != null) { p.StandardInput.Write(input); p.StandardInput.Close(); }
        string t = p.StandardOutput.ReadToEnd(); p.WaitForExit();
        return (p.ExitCode, t.Trim());
    }

    /// <summary>加密用的金鑰存在 macOS 的鑰匙圈。只有確定沒有時才產生新的，讀取失敗不會蓋掉舊的。</summary>
    static byte[] Key(bool create)
    {
        if (_key != null) return _key;
        if (!On)        // 只有在其他系統上測試時才會用到
        {
            string path = Path.Combine(Config.Dir, "test.key");
            if (!File.Exists(path)) { Directory.CreateDirectory(Config.Dir); File.WriteAllBytes(path, RandomNumberGenerator.GetBytes(32)); }
            return _key = File.ReadAllBytes(path);
        }
        string[] find = ["find-generic-password", "-s", Service, "-a", Account, "-w"];
        var (code, text) = Run("/usr/bin/security", find);
        if (code == 0) return _key = Convert.FromHexString(text);
        if (code != 44 || !create) throw new CryptographicException("無法讀取鑰匙圈（" + code + "）。");
        // 從標準輸入傳入，金鑰不會出現在程式清單裡
        Run("/usr/bin/security", ["-i"], $"add-generic-password -s {Service} -a {Account} -w {Convert.ToHexString(RandomNumberGenerator.GetBytes(32))}\n");
        (code, text) = Run("/usr/bin/security", find);
        if (code != 0) throw new CryptographicException("無法寫入鑰匙圈（" + code + "）。");
        return _key = Convert.FromHexString(text);
    }

    public static byte[] Protect(byte[] data)
    {
        var all = new byte[28 + data.Length]; RandomNumberGenerator.Fill(all.AsSpan(0, 12));
        using var a = new AesGcm(Key(true), 16);
        a.Encrypt(all.AsSpan(0, 12), data, all.AsSpan(28), all.AsSpan(12, 16));
        return all;
    }
    public static byte[] Unprotect(byte[] all)
    {
        var data = new byte[all.Length - 28];
        using var a = new AesGcm(Key(false), 16);
        a.Decrypt(all.AsSpan(0, 12), all.AsSpan(28), all.AsSpan(12, 16), data);
        return data;
    }

    // ── 登入時啟動 ──────────────────────────

    /// <summary>.app 的路徑；不是從 .app 執行時為空。</summary>
    static string Bundle { get { string p = Environment.ProcessPath ?? ""; int i = p.IndexOf(".app/Contents/MacOS/", StringComparison.Ordinal); return i < 0 ? "" : p[..(i + 4)]; } }
    static string Agent => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/LaunchAgents", Service + ".plist");

    public static bool Startup => File.Exists(Agent);
    public static void SetStartup(bool on)
    {
        if (!on) { File.Delete(Agent); return; }
        string app = Bundle;
        // 從「下載」直接執行時，macOS 會把程式放在暫時的位置，重開機就失效
        if (app == "" || app.Contains("/AppTranslocation/") || app.StartsWith("/Volumes/")) throw new FriendlyException("請先結束程式，把「剛好桌面貼」移到「應用程式」資料夾再開啟，然後重新打開這個選項。");
        Directory.CreateDirectory(Path.GetDirectoryName(Agent)!);
        File.WriteAllText(Agent, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0"><dict>
              <key>Label</key><string>{Service}</string>
              <key>ProgramArguments</key><array><string>/usr/bin/open</string><string>-g</string><string>-a</string><string>{System.Security.SecurityElement.Escape(app)}</string><string>--args</string><string>--startup</string></array>
              <key>RunAtLoad</key><true/>
            </dict></plist>
            """, new UTF8Encoding(false));
    }
    /// <summary>程式換了位置之後，跟著更新路徑。</summary>
    public static void RefreshStartup() { try { if (Startup) SetStartup(true); } catch { } }
}
