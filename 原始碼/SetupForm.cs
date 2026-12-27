namespace DeskNotes;

/// <summary>連結 Google 行事曆：Apps Script（預選）或 Google Cloud 憑證，二選一。</summary>
internal sealed class SetupForm : Form
{
    readonly HttpClient _http; readonly CancellationTokenSource _stop = new();
    readonly Segmented _way = new("Apps Script（建議）", "Google Cloud 憑證") { AccessibleName = "連結方式" };
    readonly Label _intro = Lbl("", 9.5f, Theme.Muted), _msg = Lbl("", 10, Theme.PinkDeep);
    readonly Panel _gasPage = new() { BackColor = Theme.Back }, _cloudPage = new() { BackColor = Theme.Back };
    // Apps Script
    readonly TextBox _url = new() { BorderStyle = BorderStyle.None, BackColor = Theme.Soft, ForeColor = Theme.Ink, PlaceholderText = "https://script.google.com/macros/s/…/exec", AccessibleName = "網頁應用程式網址" };
    readonly PillButton _go = new() { Text = "連線", FillColor = Theme.Pink };
    // Google Cloud
    readonly Label _file = Lbl("", 9.5f, Theme.Muted);
    readonly PillButton _login = new() { Text = "登入 Google", FillColor = Theme.Pink };
    ClientInfo? _client; CancellationTokenSource? _wait;

    /// <summary>連線成功時，兩者之一有值。</summary>
    public GasSession? Gas { get; private set; }
    public GoogleSession? Google { get; private set; }

    static Label Lbl(string t, float size, Color c, FontStyle st = FontStyle.Regular) => new() { Text = t, Font = new Font(Theme.Font, size, st), ForeColor = c, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    static void Put(Control p, Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); p.Controls.Add(c); }

    public SetupForm(HttpClient http, GasSession? gas, ClientInfo? client, bool cloud)
    {
        _http = http; _url.Text = gas?.Url ?? ""; _client = client;
        SuspendLayout();
        AutoScaleDimensions = new(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        Text = "連結 Google 行事曆"; Font = new Font(Theme.Font, 10); BackColor = Theme.Back; ForeColor = Theme.Ink;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent; ClientSize = new(660, 652);
        Put(this, _way, 16, 12, 628, 40); Put(this, _intro, 22, 56, 620, 28);
        Put(this, _gasPage, 0, 88, 660, 484); Put(this, _cloudPage, 0, 88, 660, 484);
        BuildGas(); BuildCloud();
        Put(this, _msg, 22, 576, 620, 68);
        ResumeLayout(false); PerformLayout();
        _way.Changed += (_, _) => { _wait?.Cancel(); Say("", true); ShowWay(); };
        _way.Index = cloud ? 1 : 0; ShowWay(); ShowClient();
        FormClosing += (_, _) => { _stop.Cancel(); _wait?.Cancel(); };
    }

    void ShowWay()
    {
        bool gas = _way.Index == 0;
        _gasPage.Visible = gas; _cloudPage.Visible = !gas; AcceptButton = gas ? _go : null;
        _intro.Text = gas ? "用你自己的 Google 帳號建立一個小程式，就能讀寫行事曆。只需要做一次，全部免費。" : "建立自己的 Google Cloud 憑證。步驟較多，但反應較快，也能修改整個重複系列的時間。";
    }

    /// <summary>一個步驟的卡片。</summary>
    static Card Step(Panel page, ref int y, int n, string title, string text, int h, int textWidth = 408)
    {
        var c = new Card(); Put(page, c, 16, y, 628, h);
        Put(c, new Badge { Text = n.ToString(), BackColor = Theme.Card, Tint = Theme.Of(n) }, 14, 14, 34, 34);
        Put(c, Lbl(title, 11.5f, Theme.Ink, FontStyle.Bold), 58, 10, 380, 28);
        var t = Lbl(text, 9.5f, Theme.Muted); t.TextAlign = ContentAlignment.TopLeft; Put(c, t, 58, 40, textWidth, h - 46);
        y += h + 10;
        return c;
    }

    // ── Apps Script ──────────────────────────

    void BuildGas()
    {
        int y = 0;
        var s1 = Step(_gasPage, ref y, 1, "貼上程式碼", "1. 先按「複製程式碼」，再按「開啟 Apps Script」。\n2. 刪掉編輯區原本的內容，按 Ctrl + V 貼上。\n3. 按 Ctrl + S 儲存。", 118);
        var copy = new PillButton { Text = "複製程式碼", FillColor = Theme.Of(1) }; Put(s1, copy, 474, 16, 140, 38);
        var open = new PillButton { Text = "開啟 Apps Script", FillColor = Theme.Of(3) }; Put(s1, open, 474, 62, 140, 38);
        copy.Click += (_, _) => Copy(copy);
        open.Click += (_, _) => MainForm.OpenWeb("https://script.google.com/home/projects/create");
        Step(_gasPage, ref y, 2, "部署並授權",
            "1. 按右上角「部署」→「新增部署作業」。\n2. 按齒輪，選「網頁應用程式」。\n3. 「執行身分」選「我」，「誰可以存取」選「所有人」，按「部署」。\n" +
            "4. 按「授予存取權」並選擇帳號。看到「Google 尚未驗證這個應用程式」時，按「進階」→「前往…」→「允許」。這是你自己的程式，所以會出現這個提醒。", 176, 556);
        var s3 = Step(_gasPage, ref y, 3, "貼回網址", "複製「網頁應用程式」下方的網址（結尾是 /exec），貼在這裡：", 128);
        var box = new TextFrame(_url); Put(s3, box, 58, 70, 404, 38); box.BringToFront(); Put(s3, _go, 474, 70, 140, 38);
        Put(_gasPage, Lbl("網址就像行事曆的鑰匙，拿到的人可以查看和修改你的行程，請不要給別人。", 9.5f, Theme.Ink), 22, y - 4, 620, 28);
        _go.Click += async (_, _) => await ConnectAsync();
    }

    static string Script() { using var r = new StreamReader(typeof(SetupForm).Assembly.GetManifestResourceStream("Code.gs")!); return r.ReadToEnd().ReplaceLineEndings("\r\n"); }

    void Copy(PillButton b)
    {
        try { Clipboard.SetText(Script()); b.Text = "已複製 ✓"; b.Invalidate(); Say("程式碼已複製，請按「開啟 Apps Script」後貼上。", true); }
        catch (System.Runtime.InteropServices.ExternalException) { Say("剪貼簿正被其他軟體使用，請再按一次。"); }
    }

    async Task ConnectAsync()
    {
        if (!_go.Enabled) return;
        _go.Enabled = false; Say("連線中，第一次可能需要十幾秒…", true);
        try
        {
            string url = GasCalendar.CheckUrl(_url.Text);
            // 實際讀一次，確定部署和授權都正確
            await new GasCalendar(_http, url).SyncAsync(DateTime.Today, DateTime.Today.AddDays(1), [], _stop.Token);
            Gas = new GasSession(url);
        }
        catch (FriendlyException e) { Say(e.Message); }
        catch (OperationCanceledException) { Say("等候太久沒有回應，請再試一次。"); }
        catch (HttpRequestException) { Say("連不上 Google，請檢查網路後再試。"); }
        if (IsDisposed || _stop.IsCancellationRequested) { Gas = null; return; }
        _go.Enabled = true;
        if (Gas != null) { DialogResult = DialogResult.OK; Close(); }
    }

    // ── Google Cloud 憑證 ─────────────────────────

    void BuildCloud()
    {
        int y = 0;
        void Button(Card c, PillButton b, Action click) { Put(c, b, 474, (c.Height - 38) / 2, 140, 38); b.Click += (_, _) => click(); }
        Button(Step(_cloudPage, ref y, 1, "建立自己的憑證", "用要連結的 Google 帳號登入。應用程式類型選「電腦版應用程式」（Desktop app），同意條款後按「繼續」，再按「下載 JSON」。", 112),
            new PillButton { Text = "開啟 Google", FillColor = Theme.Of(1) }, () => MainForm.OpenWeb("https://console.cloud.google.com/auth/overview/personal"));
        var pick = Step(_cloudPage, ref y, 2, "選擇下載的 JSON 檔", "檔名通常是 client_secret 開頭，在「下載」資料夾。讀取後會加密保存在這台電腦。", 112);
        Button(pick, new PillButton { Text = "選擇檔案", FillColor = Theme.Of(2) }, Pick); Put(pick, _file, 58, 80, 394, 24); _file.BringToFront();
        Button(Step(_cloudPage, ref y, 3, "啟用 Calendar API", "在開啟的頁面確認專案和第 1 步相同，然後按「啟用」（Enable）。", 92),
            new PillButton { Text = "開啟 Google", FillColor = Theme.Of(3) }, () => MainForm.OpenWeb("https://console.cloud.google.com/flows/enableapi?apiid=calendar-json.googleapis.com" + (_client?.Project is { Length: > 0 } p ? "&project=" + Uri.EscapeDataString(p) : "")));
        Button(Step(_cloudPage, ref y, 4, "登入並允許", "瀏覽器會開啟 Google 登入畫面，請選同一個帳號，並勾選行事曆權限。", 92), _login, () => _ = LoginAsync());
    }

    void ShowClient() { _file.Text = _client == null ? "尚未選擇" : "✓ 已讀取憑證" + (_client.Project == "" ? "" : "：" + _client.Project); _file.ForeColor = _client == null ? Theme.Muted : Theme.MintDeep; _login.Enabled = _client != null; }

    void Pick()
    {
        using var d = new OpenFileDialog { Title = "選擇 Google 下載的 JSON 檔", Filter = "JSON 檔 (*.json)|*.json" };
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(downloads)) d.InitialDirectory = downloads;
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try { _client = ClientInfo.Parse(File.ReadAllText(d.FileName)); Config.SaveSecret("client.dat", _client); Say("", true); }
        catch (Exception e) when (e is FriendlyException or IOException or UnauthorizedAccessException) { Say(e.Message); }
        ShowClient();
    }

    async Task LoginAsync()
    {
        if (_wait != null) { _wait.Cancel(); return; }
        using var wait = _wait = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        _login.Text = "取消等待"; Say("請在瀏覽器完成登入，完成後這個視窗會自動關閉。如果出現 client_user_mismatch，表示登入的帳號和第 1 步不同。", true);
        try { Google = await GoogleAuth.LoginAsync(_http, _client!, MainForm.OpenWeb, wait.Token); }
        catch (FriendlyException e) { Say(e.Message); }
        catch (OperationCanceledException) { Say("已取消等待，可以再按一次「登入 Google」。", true); }
        catch (HttpRequestException) { Say("連不上 Google，請檢查網路後再試。"); }
        finally { _wait = null; }
        if (IsDisposed) return;
        _login.Text = "登入 Google";
        if (Google != null) { DialogResult = DialogResult.OK; Close(); }
    }

    void Say(string s, bool calm = false) { if (IsDisposed) return; _msg.ForeColor = calm ? Theme.Muted : Theme.PinkDeep; _msg.Text = s; }
}
