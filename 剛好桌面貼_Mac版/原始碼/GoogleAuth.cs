using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DeskNotes;

/// <summary>使用者自己的 Google OAuth 用戶端（電腦版應用程式）。</summary>
internal sealed record ClientInfo(string Id, string Secret, string Project)
{
    /// <summary>讀取 Google Cloud 下載的 JSON。</summary>
    public static ClientInfo Parse(string json)
    {
        try
        {
            using var d = JsonDocument.Parse(json);
            if (d.RootElement.TryGetProperty("installed", out var i))
            {
                string Get(string n) => i.TryGetProperty(n, out var v) ? v.GetString() ?? "" : "";
                if (Get("client_id") != "") return new(Get("client_id"), Get("client_secret"), Get("project_id"));
            }
            if (d.RootElement.TryGetProperty("web", out _)) throw new FriendlyException("這是「網頁應用程式」的憑證。請重新建立一個，應用程式類型選「電腦版應用程式」。");
        }
        catch (JsonException) { }
        catch (InvalidOperationException) { }
        throw new FriendlyException("這個檔案不是 Google 下載的用戶端 JSON，請重新選擇。");
    }
}

internal sealed record GoogleSession(ClientInfo Client, string RefreshToken);

/// <summary>Google 登入：系統瀏覽器 + 本機回傳 + PKCE。密碼不會經過本軟體。</summary>
internal sealed class GoogleAuth(HttpClient http, GoogleSession session, Action<GoogleSession>? changed = null, string tokenUrl = GoogleAuth.TokenUrl)
{
    public const string TokenUrl = "https://oauth2.googleapis.com/token";
    const string AuthUrl = "https://accounts.google.com/o/oauth2/v2/auth", RevokeUrl = "https://oauth2.googleapis.com/revoke";
    // 只要求活動的讀寫，以及行事曆清單的讀取
    static readonly string[] Scopes = ["https://www.googleapis.com/auth/calendar.events", "https://www.googleapis.com/auth/calendar.calendarlist.readonly"];

    GoogleSession _session = session;
    string _access = ""; DateTime _expires;
    readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<string> AccessTokenAsync(bool force = false, CancellationToken ct = default)
    {
        string old = _access;
        await _gate.WaitAsync(ct);
        try
        {
            if (_access != "" && DateTime.UtcNow < _expires && !(force && _access == old)) return _access;
            using var r = await PostAsync(http, tokenUrl, new()
            {
                ["client_id"] = _session.Client.Id, ["client_secret"] = _session.Client.Secret,
                ["refresh_token"] = _session.RefreshToken, ["grant_type"] = "refresh_token",
            }, ct);
            var t = r.RootElement;
            _access = t.GetProperty("access_token").GetString()!;
            _expires = DateTime.UtcNow.AddSeconds(t.GetProperty("expires_in").GetInt32() - 60);
            if (t.TryGetProperty("refresh_token", out var n) && n.GetString() is { Length: > 0 } s && s != _session.RefreshToken) { _session = _session with { RefreshToken = s }; changed?.Invoke(_session); }
            return _access;
        }
        finally { _gate.Release(); }
    }

    public async Task RevokeAsync()
    {
        try { using var c = new CancellationTokenSource(8000); using var _ = await http.PostAsync(RevokeUrl, new FormUrlEncodedContent([new("token", _session.RefreshToken)]), c.Token); } catch { }
    }

    static async Task<JsonDocument> PostAsync(HttpClient http, string url, Dictionary<string, string> form, CancellationToken ct)
    {
        using var res = await http.PostAsync(url, new FormUrlEncodedContent(form), ct);
        string body = await res.Content.ReadAsStringAsync(ct);
        if (res.IsSuccessStatusCode) return JsonDocument.Parse(body);
        string code = "";
        try { using var d = JsonDocument.Parse(body); code = d.RootElement.GetProperty("error").GetString() ?? ""; } catch { }
        throw code switch
        {
            "invalid_grant" => new FriendlyException("Google 登入已失效，請重新連結帳號。", FriendlyException.Kind.NeedLogin),
            "invalid_client" or "unauthorized_client" => new FriendlyException("Google 不接受這組憑證，請重新設定。", FriendlyException.Kind.NeedLogin),
            _ => new FriendlyException($"Google 登入伺服器沒有正常回應（{(int)res.StatusCode} {code}），請稍後再試。"),
        };
    }

    static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>開啟瀏覽器登入，成功後回傳可以長期使用的連線。</summary>
    public static async Task<GoogleSession> LoginAsync(HttpClient http, ClientInfo client, Action<string> openBrowser, CancellationToken ct, string tokenUrl = TokenUrl)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            string redirect = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
            string verifier = B64(RandomNumberGenerator.GetBytes(48)), state = B64(RandomNumberGenerator.GetBytes(24));
            var q = new Dictionary<string, string>
            {
                ["client_id"] = client.Id, ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = string.Join(' ', Scopes),
                ["code_challenge"] = B64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), ["code_challenge_method"] = "S256",
                ["state"] = state, ["access_type"] = "offline", ["prompt"] = "select_account consent",
            };
            openBrowser(AuthUrl + "?" + string.Join('&', q.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}")));
            while (true)
            {
                using var c = await listener.AcceptTcpClientAsync(ct);
                var a = await AnswerAsync(c, state, ct);
                if (a == null) continue;            // favicon、預先連線或不相符的要求
                if (a.Value.error == "access_denied") throw new FriendlyException("沒有取得授權。請再連結一次，並在 Google 畫面按「允許」。");
                if (a.Value.error != "") throw new FriendlyException($"Google 沒有完成授權（{a.Value.error}）。");
                using var r = await PostAsync(http, tokenUrl, new()
                {
                    ["client_id"] = client.Id, ["client_secret"] = client.Secret, ["code"] = a.Value.code, ["code_verifier"] = verifier,
                    ["redirect_uri"] = redirect, ["grant_type"] = "authorization_code",
                }, ct);
                var granted = (r.RootElement.TryGetProperty("scope", out var s) ? s.GetString() ?? "" : "").Split(' ');
                if (Scopes.Except(granted).Any()) throw new FriendlyException("授權不完整。請再連結一次，並在 Google 畫面勾選所有行事曆權限。");
                if (!r.RootElement.TryGetProperty("refresh_token", out var t) || t.GetString() is not { Length: > 0 } token) throw new FriendlyException("Google 沒有提供長期授權，請再連結一次。");
                return new GoogleSession(client, token);
            }
        }
        finally { listener.Stop(); }
    }

    static async Task<(string code, string error)?> AnswerAsync(TcpClient c, string state, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(4000);
        try
        {
            var s = c.GetStream();
            var buf = new byte[8192]; int n = 0;
            while (n < buf.Length && !Encoding.ASCII.GetString(buf, 0, n).Contains("\r\n\r\n"))
            {
                int k = await s.ReadAsync(buf.AsMemory(n), limit.Token);
                if (k == 0) break;
                n += k;
            }
            var line = Encoding.ASCII.GetString(buf, 0, n).Split("\r\n")[0].Split(' ');
            var args = new Dictionary<string, string>();
            if (line.Length >= 2 && line[0] == "GET" && line[1].StartsWith("/?"))
                foreach (var p in line[1][2..].Split('&')) { var kv = p.Split('=', 2); if (kv.Length == 2) args[kv[0]] = Uri.UnescapeDataString(kv[1].Replace('+', ' ')); }
            bool ok = args.GetValueOrDefault("state") == state && (args.ContainsKey("code") || args.ContainsKey("error"));
            string msg = !ok ? "" : args.ContainsKey("code") ? "已取得授權，請回到「剛好桌面貼」。這個分頁可以關閉了。" : "沒有取得授權，請回到「剛好桌面貼」再試一次。";
            var body = Encoding.UTF8.GetBytes($"<!DOCTYPE html><html lang=\"zh-Hant\"><meta charset=\"utf-8\"><title>剛好桌面貼</title><body style=\"margin:0;min-height:100vh;display:grid;place-items:center;background:#ddeffa;color:#35506b;font:20px -apple-system,'PingFang TC',sans-serif\"><p style=\"background:#fff;padding:36px 44px;border-radius:24px\">{msg}</p></body></html>");
            var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {(ok ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
            await s.WriteAsync(head, limit.Token); await s.WriteAsync(body, limit.Token);
            return ok ? (args.GetValueOrDefault("code", ""), args.GetValueOrDefault("error", "")) : null;
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is IOException or OperationCanceledException or SocketException or UriFormatException) { return null; }
    }
}
