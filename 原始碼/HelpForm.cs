namespace DeskNotes;

/// <summary>「使用說明」視窗。</summary>
internal sealed class HelpForm : Form
{
    static readonly (string title, string text)[] Topics =
    [
        ("開始使用",
            "1. 按「連結 Google」，照著畫面上的步驟完成連線，只需要做一次。\n" +
            "2. 連線後，最近一週的活動會變成便利貼，出現在桌面右邊。\n" +
            "3. 關閉主畫面後，便利貼會留在桌面。要再開啟主畫面，請按兩下工作列右下角的圖示。\n" +
            "還沒連線時，可以先按「試用範例」看看效果。"),
        ("兩種連結方式",
            "Apps Script（建議）：貼上程式碼、部署，再貼回網址。設定較簡單，每次儲存可能要等幾秒。\n" +
            "Google Cloud 憑證：步驟較多，但反應較快，也能修改整個重複系列的時間。\n" +
            "兩種都免費，都能新增、修改和刪除活動。想換另一種，按「重新連結」。"),
        ("便利貼上的按鈕",
            "圖釘：固定在最上層，不會被其他視窗蓋住。\n" +
            "箭頭：收合成一條標題，再按一次展開。\n" +
            "百分比：切換 50%、100%、150%。\n" +
            "加號：在那一天新增活動。\n" +
            "按住便利貼可以拖曳，用滾輪可以看更多活動，按右鍵可以換顏色。\n" +
            "叉號：不顯示這一張。\n" +
            "50% 或收合時沒有百分比和加號，請按右鍵。"),
        ("選擇要顯示的便利貼",
            "沒有活動的日子預設不顯示，新增活動後會自動出現。\n" +
            "按「選擇…」可以勾選每一張要不要顯示，也可以關閉「沒有活動的日子不顯示」。\n" +
            "不顯示是跟著日期的，隱藏明天那張，不會影響後天。"),
        ("本機便條",
            "按小工具的「便條」或主畫面的「＋ 便條」，可以新增待辦事項或一般文字。便條是米白色的方角紙張，只存在這台電腦，不會同步到 Google。\n" +
            "待辦事項：按方框勾選完成，點文字可以修改，輸入時按 Enter 可以連續新增。\n" +
            "一般文字：點一下紙張就能寫，會自動存檔。\n" +
            "點標題可以改名，按垃圾桶刪除，按右鍵可以調整順序或互換種類。\n" +
            "便條沒有加密，也沒有雲端備份。中斷 Google 連結不會刪除便條。"),
        ("浮動小工具",
            "開啟程式時，小工具會靠在螢幕左邊，不會跳出主畫面。\n" +
            "按住可以拖到任何位置，靠近螢幕邊緣放開會貼齊。貼在左右兩邊是直排，上下兩邊是橫排。\n" +
            "按「靠邊」會收成小標籤。按一下標籤就會展開，拖曳標籤可以換到其他邊。\n" +
            "按「主畫面」可以開啟或關閉主畫面。不需要小工具時，按主畫面上方的「關閉小工具」。"),
        ("新增、修改、刪除活動",
            "在便利貼或主畫面點一下活動，就能修改或刪除，結果會直接寫回 Google 行事曆，儲存可能需要幾秒。\n" +
            "重複活動可以選「只改這一次」或「整個系列」。刪除整個系列會包含過去的每一次。\n" +
            "使用 Apps Script 時，整個系列只能改標題、地點和說明，別人分享給你的行事曆只能查看。"),
        ("便利貼的分法",
            "一天一張：七天七張。\n一個活動一張：每個活動各自一張。\n整週一張：全部放在同一張。\n日期範圍可以選今天起 7 天、週一到週日，或週日到週六。"),
        ("一鍵隱藏",
            "上課投影前按 Ctrl + Alt + H，便利貼、主畫面和小工具會立刻隱藏，再按一次恢復。如果這組按鍵被其他軟體占用，實際的按鍵會顯示在主畫面右下方。"),
        ("開機自動啟動",
            "打開後，登入 Windows 就會出現便利貼，不會跳出主畫面。請先把程式放在電腦的硬碟，不要放在網路磁碟或隨身碟。"),
        ("同步",
            "每 5 分鐘自動更新一次，也可以按「立即同步」。沒有網路時會顯示上次的內容。"),
        ("帳號與隱私",
            "資料只在這台電腦和你自己的 Google 帳號之間傳送。連線資料和活動快取會加密，只有這台電腦上目前的 Windows 帳號能讀取。\n" +
            "Apps Script 的網址就像行事曆的鑰匙，拿到的人可以查看和修改你的行程，請不要給別人。\n" +
            "網址萬一外流，請到 Apps Script 的「部署」→「管理部署作業」把它封存，再新增一個部署作業。\n" +
            "使用 Google Cloud 憑證時，按「中斷連結」會撤銷授權。\n" +
            "公用電腦用完請按「中斷連結」。"),
        ("換電腦",
            "使用 Apps Script 時，在另一台電腦直接跳到第 3 步，貼上同一個網址，不用重新部署。\n" +
            "忘記網址時，到 Apps Script 的「部署」→「管理部署作業」可以再複製。"),
        ("遇到問題",
            "顯示 Google 沒有回傳行事曆資料：檢查「誰可以存取」是不是「所有人」，並確認已經完成授權。\n" +
            "顯示還沒有啟用 Calendar API：完成 Google Cloud 憑證的第 3 步，等幾分鐘再同步。\n" +
            "出現 client_user_mismatch：登入的帳號和建立憑證的帳號不同，請用同一個帳號。\n" +
            "學校帳號沒有「所有人」可以選，或無法建立憑證：這是學校管理員的限制，請改用個人帳號。\n" +
            "便利貼不見了：在主畫面按「顯示便利貼」，再按「排列整齊」。如果只少了某一天，按「選擇…」勾選那一天。"),
    ];

    readonly Panel _body = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Back };
    readonly List<(Card card, Label title, Label text)> _cards = [];

    public HelpForm()
    {
        SuspendLayout();
        AutoScaleDimensions = new(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        base.Text = "使用說明"; Font = new Font(Theme.Font, 10); BackColor = Theme.Back; ForeColor = Theme.Ink;
        ClientSize = new(600, 620); MinimumSize = new(420, 320); StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; KeyPreview = true;
        for (int i = 0; i < Topics.Length; i++)
        {
            var title = new Label { Text = Topics[i].title, Font = new Font(Theme.Font, 12, FontStyle.Bold), BackColor = Theme.Of(i + 1), Padding = new Padding(8, 2, 8, 2) };
            var text = new Label { Text = Topics[i].text, Font = new Font(Theme.Font, 10.5f), BackColor = Theme.Card, UseMnemonic = false };
            var card = new Card(); card.Controls.Add(title); card.Controls.Add(text);
            _cards.Add((card, title, text)); _body.Controls.Add(card);
        }
        Controls.Add(_body);
        ResumeLayout(false); PerformLayout();
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Load += (_, _) =>
        {
            Icon = Owner?.Icon;
            var o = Owner?.Bounds ?? Screen.PrimaryScreen!.Bounds; var wa = Screen.FromRectangle(o).WorkingArea;
            Height = Math.Min(Height, wa.Height);
            Location = new(Math.Clamp(o.X + (o.Width - Width) / 2, wa.X, Math.Max(wa.X, wa.Right - Width)), Math.Clamp(o.Y + (o.Height - Height) / 2, wa.Y, wa.Bottom - Height));
            Arrange();
        };
        _body.ClientSizeChanged += (_, _) => Arrange();
        DpiChanged += (_, _) => BeginInvoke(Arrange);
    }

    /// <summary>依視窗寬度換行，卡片高度跟著文字走。</summary>
    void Arrange()
    {
        if (!IsHandleCreated) return;
        int S(int v) => v * DeviceDpi / 96;
        int w = _body.ClientSize.Width - S(32), y = S(16) + _body.AutoScrollPosition.Y;
        _body.SuspendLayout();
        foreach (var (card, title, text) in _cards)
        {
            title.Location = new(S(18), S(14)); title.Size = title.GetPreferredSize(Size.Empty);
            int tw = w - S(36);
            text.Location = new(S(18), title.Bottom + S(8)); text.Size = new(tw, text.GetPreferredSize(new Size(tw, 0)).Height + S(4));
            card.SetBounds(S(16), y, w, text.Bottom + S(14));
            y = card.Bottom + S(12);
        }
        _body.AutoScrollMargin = new Size(0, S(16));
        _body.ResumeLayout();
    }
}
