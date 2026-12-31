namespace DeskNotes;

internal sealed partial class MainForm
{
    void SettingsMenu(Control anchor)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("匯出設定…", null, async (_, _) => await TransferSettings(false));
        menu.Items.Add("匯入設定…", null, async (_, _) => await TransferSettings(true));
        menu.Closed += (_, _) => menu.Dispose();
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    async Task TransferSettings(bool import)
    {
        try
        {
            if (import)
            {
                using var dialog = new OpenFileDialog { Filter = "桌面貼設定 (*.json)|*.json", Title = "匯入桌面貼設定" };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                using var stream = File.OpenRead(dialog.FileName);
                var settings = await PortableSettings.ReadAsync(stream);
                if (MessageBox.Show(this, "匯入會覆寫本機的顯示偏好。要繼續嗎？", Program.Name, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                settings.Apply(_cfg); _cfg.Save();
                MessageBox.Show(this, "設定已儲存。請結束並重新開啟程式以套用。", Program.Name);
            }
            else
            {
                using var dialog = new SaveFileDialog { Filter = "桌面貼設定 (*.json)|*.json", FileName = "DeskNotes-settings.json", Title = "匯出桌面貼設定" };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                using var stream = File.Create(dialog.FileName);
                await PortableSettings.WriteAsync(stream, _cfg);
            }
        }
        catch (Exception e) { MessageBox.Show(this, "設定傳輸失敗。\n" + e.Message, Program.Name); }
    }
}
