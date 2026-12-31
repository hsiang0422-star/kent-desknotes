namespace DeskNotes;

internal sealed partial class MainForm
{
    Task<(GoogleSession? google, GasSession? gas)?> AccountSetup(ClientInfo? client, bool cloud)
    {
        using var f = new SetupForm(Http, null, client, cloud);
        return Task.FromResult<(GoogleSession?, GasSession?)?>(f.ShowDialog(this) == DialogResult.OK ? (f.Google, f.Gas) : null);
    }
    Task<bool> AccountConfirm(string text) => Task.FromResult(
        MessageBox.Show(this, text, "Google 帳號管理", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK);
    Task AccountMessage(string text)
    {
        MessageBox.Show(this, text, "Google 帳號管理", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return Task.CompletedTask;
    }
    void ManageAccounts()
    {
        var menu = new ContextMenuStrip();
        foreach (var account in _accounts.Items)
        {
            string key = account.Key;
            var item = new ToolStripMenuItem(GoogleAccounts.Display(account));
            var enabled = new ToolStripMenuItem("顯示並同步此帳號") { Checked = account.Enabled };
            enabled.Click += (_, _) => ToggleAccount(key);
            item.DropDownItems.Add(enabled);
            item.DropDownItems.Add("重新連結…", null, async (_, _) => await AccountFlow(key));
            item.DropDownItems.Add("移除帳號…", null, async (_, _) => await RemoveAccount(key));
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("新增 Google 帳號…", null, (_, _) => Connect());
        menu.Closed += (_, _) => menu.Dispose();
        menu.Show(_connect, new Point(0, _connect.Height));
    }
}
