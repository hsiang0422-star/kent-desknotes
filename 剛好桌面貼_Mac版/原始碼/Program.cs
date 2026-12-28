using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;

namespace DeskNotes;

internal static class Program
{
    public const string Name = "剛好桌面貼";
    static FileStream? _lock;

    [STAThread]
    static void Main(string[] args)
    {
        // 介面固定用繁體中文，月曆的月份和星期才會是中文
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = new CultureInfo("zh-TW");
        // 同時只能執行一份，避免互相蓋掉便條
        try { Directory.CreateDirectory(Config.Dir); _lock = new FileStream(Path.Combine(Config.Dir, "running.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { }
        AppBuilder.Configure<App>().UsePlatformDetect()
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
            .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        GC.KeepAlive(_lock);
    }
}

internal sealed partial class App : Application
{
    MainForm? _main;
    public static Stream Asset(string name) => typeof(App).Assembly.GetManifestResourceStream(name)!;
    public override void Initialize() { AvaloniaXamlLoader.Load(this); AppMenu(); }

    /// <summary>螢幕上方的程式選單。要在介面啟動前設定，否則會變成 Avalonia 的預設選單。</summary>
    void AppMenu()
    {
        NativeMenuItem Item(string t, Action a, KeyGesture? k = null) { var i = new NativeMenuItem(t) { Gesture = k }; i.Click += (_, _) => a(); return i; }
        NativeMenu.SetMenu(this, new NativeMenu
        {
            Item("主畫面", () => _main?.ShowMain()), Item("使用說明", () => _main?.ShowHelp()), new NativeMenuItemSeparator(),
            Item("隱藏" + Program.Name, Mac.Hide, new KeyGesture(Key.H, KeyModifiers.Meta)), new NativeMenuItemSeparator(),
            Item("結束" + Program.Name, Quit, new KeyGesture(Key.Q, KeyModifiers.Meta)),
        });
    }

    void Quit() { _main?.SaveAll(); (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown(); }

    public static void OpenWeb(string url)
    {
        if (!url.StartsWith("https://")) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch { _ = Dialog.Ask(null, "無法開啟瀏覽器，請自行輸入網址：\n" + url); }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? [];
            _main = new MainForm(args.Contains("--demo"), args.Contains("--startup"));
            desktop.ShutdownRequested += (_, _) => _main.SaveAll();
            Dispatcher.UIThread.UnhandledException += (_, e) => { e.Handled = true; _ = Dialog.Ask(null, "發生錯誤：" + e.Exception.Message); };
            // 按 Dock 圖示或再次開啟程式
            if (this.TryGetFeature<IActivatableLifetime>() is { } life) life.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) _main.ShowMain(); };

            _main.Begin(this, Quit);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
