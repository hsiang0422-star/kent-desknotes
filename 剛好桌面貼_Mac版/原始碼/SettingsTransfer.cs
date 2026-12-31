using Avalonia.Platform.Storage;
using Avalonia.Controls;

namespace DeskNotes;

internal sealed partial class MainForm
{
    void SettingsMenu(Control anchor)
    {
        Popup(items =>
        {
            items.Add(Make.Item("匯出設定…", () => _ = TransferSettings(false)));
            items.Add(Make.Item("匯入設定…", () => _ = TransferSettings(true)));
        }, anchor, null, PlacementMode.BottomEdgeAlignedLeft);
    }

    async Task TransferSettings(bool import)
    {
        try
        {
            var json = new FilePickerFileType("桌面貼設定") { Patterns = ["*.json"] };
            if (import)
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
                    Title = "匯入桌面貼設定", AllowMultiple = false, FileTypeFilter = [json] });
                if (files.Count == 0) return;
                using var stream = await files[0].OpenReadAsync();
                var settings = await PortableSettings.ReadAsync(stream);
                if (!await Dialog.Ask(this, "匯入會覆寫本機的顯示偏好。要繼續嗎？", "匯入設定", "取消")) return;
                settings.Apply(_cfg); _cfg.Save();
                await Dialog.Ask(this, "設定已儲存。請結束並重新開啟程式以套用。", "知道了");
            }
            else
            {
                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
                    Title = "匯出桌面貼設定", SuggestedFileName = "DeskNotes-settings.json", DefaultExtension = "json", FileTypeChoices = [json] });
                if (file == null) return;
                using var stream = await file.OpenWriteAsync();
                stream.SetLength(0);
                await PortableSettings.WriteAsync(stream, _cfg);
            }
        }
        catch (Exception e) { await Dialog.Ask(this, "設定傳輸失敗。\n" + e.Message, "知道了"); }
    }
}
