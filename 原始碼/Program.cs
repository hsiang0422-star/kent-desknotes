namespace DeskNotes;

internal static class Program
{
    public const string Name = "剛好桌面貼";

    [STAThread]
    static void Main(string[] args)
    {
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "DeskNotes.Show", out bool first);
        if (!first) { show.Set(); return; }        // 已經在執行，請原本的視窗出現
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => MessageBox.Show(e.Exception.Message, Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
        var main = new MainForm(args.Contains("--demo"), args.Contains("--startup"));
        var wait = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => { try { main.BeginInvoke(main.ShowMain); } catch (InvalidOperationException) { } }, null, -1, false);
        Application.Run(main);
        wait.Unregister(null);
    }
}
