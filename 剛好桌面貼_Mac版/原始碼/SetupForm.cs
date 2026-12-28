using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace DeskNotes;

/// <summary>連結 Google 行事曆：Apps Script（預選）或 Google Cloud 憑證，二選一。</summary>
internal sealed class SetupForm : Window
{
    readonly HttpClient _http; readonly CancellationTokenSource _stop = new();
    readonly Segmented _way = new("連結方式", "Apps Script（建議）", "Google Cloud 憑證");
    readonly Label _intro = Make.Label("", 9.5, Look.Muted), _msg = Make.Label("", 10, Look.PinkDeep);
    readonly Canvas _gasPage = new(), _cloudPage = new();
    // Apps Script
    readonly TextBox _url = Make.Box("網頁應用程式網址");
    readonly PillButton _go = new() { Text = "連線", FillColor = Look.Pink };
    // Google Cloud
    readonly Label _file = Make.Label("", 9.5, Look.Muted);
    readonly PillButton _login = new() { Text = "登入 Google", FillColor = Look.Pink };
    ClientInfo? _client; CancellationTokenSource? _wait; bool _closed;

    /// <summary>連線成功時，兩者之一有值。</summary>
    public GasSession? Gas { get; private set; }
    public GoogleSession? Google { get; private set; }
    protected override Type StyleKeyOverride => typeof(Window);

    public SetupForm(HttpClient http, GasSession? gas, ClientInfo? client, bool cloud)
    {
        _http = http; _url.Text = gas?.Url ?? ""; _url.Watermark = "https://script.google.com/macros/s/…/exec"; _client = client;
        Title = "連結 Google 行事曆"; Width = 660; Height = 652; CanResize = false;
        Background = Look.Brush(Look.Back); Foreground = Look.Brush(Look.Ink); FontFamily = Look.Family;
        var root = new Canvas(); Content = root;
        Make.Put(root, _way, 16, 12, 628, 40); Make.Put(root, _intro, 22, 56, 620, 28);
        Make.Put(root, _gasPage, 0, 88, 660, 484); Make.Put(root, _cloudPage, 0, 88, 660, 484);
        BuildGas(); BuildCloud();
        Make.Put(root, _msg, 22, 576, 620, 68);
        _way.Changed += () => { _wait?.Cancel(); Say("", true); ShowWay(); };
        _way.Index = cloud ? 1 : 0; ShowWay(); ShowClient();
        KeyDown += (_, e) => { if (e.Key == Key.Escape || (e.Key == Key.W && e.KeyModifiers == KeyModifiers.Meta)) Close(); };
        _url.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = ConnectAsync(); } };
        Closed += (_, _) => { _closed = true; _stop.Cancel(); _wait?.Cancel(); };
    }

    void ShowWay()
    {
        bool gas = _way.Index == 0;
        _gasPage.IsVisible = gas; _cloudPage.IsVisible = !gas;
        _intro.Text = gas ? "用你自己的 Google 帳號建立一個小程式，就能讀寫行事曆。只需要做一次，全部免費。" : "建立自己的 Google Cloud 憑證。步驟較多，但反應較快，也能修改整個重複系列的時間。";
    }

    /// <summary>一個步驟的卡片。</summary>
    static Canvas Step(Canvas page, ref int y, int n, string title, string text, int h, int textWidth = 408)
    {
        var c = Make.Put(page, new Card(), 16, y, 628, h).Body; c.Height = h;
        Make.Put(c, new Badge(n), 14, 14, 34, 34);
        Make.Put(c, Make.Label(title, 11.5, Look.Ink, true), 58, 10, 380, 28);
        var t = Make.Label(text, 9.5, Look.Muted); t.Top = true; Make.Put(c, t, 58, 42, textWidth, h - 46);
        y += h + 10;
        return c;
    }

    // ── Apps Script ──────────────────────────

    void BuildGas()
    {
        int y = 0;
        var s1 = Step(_gasPage, ref y, 1, "貼上程式碼", "1. 先按「複製程式碼」，再按「開啟 Apps Script」。\n2. 刪掉編輯區原本的內容，按 Command + V 貼上。\n3. 按 Command + S 儲存。", 118);
        var copy = Make.Put(s1, new PillButton { Text = "複製程式碼", FillColor = Look.Of(1) }, 474, 16, 140, 38);
        var open = Make.Put(s1, new PillButton { Text = "開啟 Apps Script", FillColor = Look.Of(3) }, 474, 62, 140, 38);
        copy.Click += async (_, _) =>
        {
            try { await Clipboard!.SetTextAsync(Script()); copy.Text = "已複製 ✓"; Say("程式碼已複製，請按「開啟 Apps Script」後貼上。", true); }
            catch (Exception e) { Say("沒有複製成功，請再按一次。" + e.Message); }
        };
        open.Click += (_, _) => App.OpenWeb("https://script.google.com/home/projects/create");
        Step(_gasPage, ref y, 2, "部署並授權",
            "1. 按右上角「部署」→「新增部署作業」。\n2. 按齒輪，選「網頁應用程式」。\n3. 「執行身分」選「我」，「誰可以存取」選「所有人」，按「部署」。\n" +
            "4. 按「授予存取權」並選擇帳號。看到「Google 尚未驗證這個應用程式」時，按「進階」→「前往…」→「允許」。這是你自己的程式，所以會出現這個提醒。", 176, 556);
        var s3 = Step(_gasPage, ref y, 3, "貼回網址", "複製「網頁應用程式」下方的網址（結尾是 /exec），貼在這裡：", 128);
        Make.Put(s3, _url, 58, 72, 404, 38); Make.Put(s3, _go, 474, 72, 140, 38);
        Make.Put(_gasPage, Make.Label("網址就像行事曆的鑰匙，拿到的人可以查看和修改你的行程，請不要給別人。", 9.5, Look.Ink), 22, y - 4, 620, 28);
        _go.Click += (_, _) => _ = ConnectAsync();
    }

    static string Script() { using var r = new StreamReader(App.Asset("Code.gs")); return r.ReadToEnd().ReplaceLineEndings("\n"); }

    async Task ConnectAsync()
    {
        if (!_go.IsEnabled) return;
        _go.IsEnabled = false; Say("連線中，第一次可能需要十幾秒…", true);
        try
        {
            string url = GasCalendar.CheckUrl(_url.Text ?? "");
            // 實際讀一次，確定部署和授權都正確
            await new GasCalendar(_http, url).SyncAsync(DateTime.Today, DateTime.Today.AddDays(1), [], _stop.Token);
            Gas = new GasSession(url);
        }
        catch (FriendlyException e) { Say(e.Message); }
        catch (OperationCanceledException) { Say("等候太久沒有回應，請再試一次。"); }
        catch (HttpRequestException) { Say("連不上 Google，請檢查網路後再試。"); }
        if (_closed) { Gas = null; return; }
        _go.IsEnabled = true;
        if (Gas != null) Close();
    }

    // ── Google Cloud 憑證 ─────────────────────────

    void BuildCloud()
    {
        int y = 0;
        void Button(Canvas c, PillButton b, Action click) { Make.Put(c, b, 474, (c.Height - 38) / 2, 140, 38); b.Click += (_, _) => click(); }
        Button(Step(_cloudPage, ref y, 1, "建立自己的憑證", "用要連結的 Google 帳號登入。應用程式類型選「電腦版應用程式」（Desktop app），同意條款後按「繼續」，再按「下載 JSON」。", 112),
            new PillButton { Text = "開啟 Google", FillColor = Look.Of(1) }, () => App.OpenWeb("https://console.cloud.google.com/auth/overview/personal"));
        var pick = Step(_cloudPage, ref y, 2, "選擇下載的 JSON 檔", "檔名通常是 client_secret 開頭，在「下載」檔案夾。讀取後會加密保存在這台電腦。", 112);
        Button(pick, new PillButton { Text = "選擇檔案", FillColor = Look.Of(2) }, () => _ = PickAsync()); Make.Put(pick, _file, 58, 82, 394, 24);
        Button(Step(_cloudPage, ref y, 3, "啟用 Calendar API", "在開啟的頁面確認專案和第 1 步相同，然後按「啟用」（Enable）。", 92),
            new PillButton { Text = "開啟 Google", FillColor = Look.Of(3) }, () => App.OpenWeb("https://console.cloud.google.com/flows/enableapi?apiid=calendar-json.googleapis.com" + (_client?.Project is { Length: > 0 } p ? "&project=" + Uri.EscapeDataString(p) : "")));
        Button(Step(_cloudPage, ref y, 4, "登入並允許", "瀏覽器會開啟 Google 登入畫面，請選同一個帳號，並勾選行事曆權限。", 92), _login, () => _ = LoginAsync());
    }

    void ShowClient() { _file.Text = _client == null ? "尚未選擇" : "✓ 已讀取憑證" + (_client.Project == "" ? "" : "：" + _client.Project); _file.Color = _client == null ? Look.Muted : Look.MintDeep; _login.IsEnabled = _client != null; }

    async Task PickAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "選擇 Google 下載的 JSON 檔", FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"], AppleUniformTypeIdentifiers = ["public.json"] }],
            SuggestedStartLocation = await StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads),
        });
        if (files.Count == 0) return;
        try
        {
            using var r = new StreamReader(await files[0].OpenReadAsync());
            _client = ClientInfo.Parse(await r.ReadToEndAsync()); Config.SaveSecret("client.dat", _client); Say("", true);
        }
        catch (Exception e) when (e is FriendlyException or IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException) { Say(e.Message); }
        ShowClient();
    }

    async Task LoginAsync()
    {
        if (_wait != null) { _wait.Cancel(); return; }
        using var wait = _wait = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        _login.Text = "取消等待"; Say("請在瀏覽器完成登入，完成後這個視窗會自動關閉。如果出現 client_user_mismatch，表示登入的帳號和第 1 步不同。", true);
        try { Google = await GoogleAuth.LoginAsync(_http, _client!, App.OpenWeb, wait.Token); }
        catch (FriendlyException e) { Say(e.Message); }
        catch (OperationCanceledException) { Say("已取消等待，可以再按一次「登入 Google」。", true); }
        catch (HttpRequestException) { Say("連不上 Google，請檢查網路後再試。"); }
        finally { _wait = null; }
        if (_closed) { Google = null; return; }
        _login.Text = "登入 Google";
        if (Google != null) { Mac.Activate(); Close(); }
    }

    void Say(string s, bool calm = false) { _msg.Color = calm ? Look.Muted : Look.PinkDeep; _msg.Text = s; }
}
