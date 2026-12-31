using Avalonia.Controls;

namespace DeskNotes;

internal sealed partial class MainForm
{
    async Task<(GoogleSession? google, GasSession? gas)?> AccountSetup(ClientInfo? client, bool cloud)
    {
        var f = new SetupForm(Http, null, client, cloud);
        await Dialog.Run(f, this);
        return f.Google == null && f.Gas == null ? null : (f.Google, f.Gas);
    }
    Task<bool> AccountConfirm(string text) => Dialog.Ask(this, text, "移除帳號", "取消");
    async Task AccountMessage(string text) => await Dialog.Ask(this, text, "知道了");
    void ManageAccounts()
    {
        Popup(items =>
        {
            foreach (var account in _accounts.Items)
            {
                string key = account.Key;
                var item = new MenuItem { Header = GoogleAccounts.Display(account) };
                item.Items.Add(Make.Item("顯示並同步此帳號", () => ToggleAccount(key), account.Enabled));
                item.Items.Add(Make.Item("重新連結…", () => _ = AccountFlow(key)));
                item.Items.Add(Make.Item("移除帳號…", () => _ = RemoveAccount(key)));
                items.Add(item);
            }
            items.Add(new Separator());
            items.Add(Make.Item("新增 Google 帳號…", Connect));
        }, _connect, null, PlacementMode.BottomEdgeAlignedLeft);
    }
}
