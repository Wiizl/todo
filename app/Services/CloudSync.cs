using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;

namespace TodoLists.Services;

public enum SyncState { LoggedOut, Idle, Uploading, UpToDate, Offline, Conflict, Error }

/// <summary>Backs data.json and the category images up to the TodoLists API and restores them on a new phone.
/// The password is never stored on the phone: only the token the server hands out (in SecureStorage).</summary>
public static partial class CloudSync
{
    /// <summary>Address of the deployed API (Cloud Run service URL), without a trailing slash.
    /// Debug builds can use the API running on this PC instead, see CloudSync.Debug.cs.</summary>
    public const string ApiUrl = UseLocalApi ? LocalApiUrl : "https://todolists-api-197793461634.europe-west1.run.app";

    const string TokenKey = "sync_token", UserKey = "sync_user";
    const string VersionPref = "sync_version", LastBackupPref = "sync_last_backup", DirtyPref = "sync_dirty", TokenDatePref = "sync_token_date";

    static readonly HttpClient Http = new() { BaseAddress = new Uri(ApiUrl + "/"), Timeout = TimeSpan.FromSeconds(30) };
    static readonly SemaphoreSlim UploadLock = new(1, 1);
    static CancellationTokenSource? _debounce;
    static string? _token;

    public static string? Username { get; private set; }
    public static bool IsLoggedIn => _token != null;
    public static SyncState State { get; private set; } = SyncState.LoggedOut;
    public static string? LastError { get; private set; }
    public static event Action? StateChanged;

    public static DateTime? LastBackup
        => Preferences.Get(LastBackupPref, 0L) is var t and > 0 ? new DateTime(t, DateTimeKind.Utc).ToLocalTime() : null;

    static string? Version
    {
        get => Preferences.Get(VersionPref, (string?)null);
        set { if (value == null) Preferences.Remove(VersionPref); else Preferences.Set(VersionPref, value); }
    }

    static void SetState(SyncState s, string? error = null)
    {
        State = s;
        LastError = error;
        MainThread.BeginInvokeOnMainThread(() => StateChanged?.Invoke());
    }

    // ---------------- start-up ----------------

    /// <summary>Called once at start: reads the saved token, refreshes it when it is getting old and
    /// uploads changes that could not be sent last time.</summary>
    public static async Task InitAsync()
    {
        try
        {
            _token = await SecureStorage.Default.GetAsync(TokenKey);
            Username = await SecureStorage.Default.GetAsync(UserKey);
        }
        catch { _token = null; }   // keystore problems after a restore: just log in again

#if DEBUG
        if (UseLocalApi && DebugAutoLogin) await DebugLoginAsync();
#endif

        if (_token == null) { SetState(SyncState.LoggedOut); return; }
        SetState(SyncState.Idle);

        var issued = new DateTime(Preferences.Get(TokenDatePref, DateTime.UtcNow.Ticks), DateTimeKind.Utc);
        if (DateTime.UtcNow - issued > TimeSpan.FromDays(14))
        {
            try
            {
                using var res = await Send(HttpMethod.Post, "auth/refresh");
                if (res.IsSuccessStatusCode) await SaveTokenAsync((await res.Content.ReadFromJsonAsync<TokenResponse>())!);
                else if (res.StatusCode == HttpStatusCode.Unauthorized) { await ExpireAsync(); return; }
            }
            catch { /* offline, try next time */ }
        }

        if (Preferences.Get(DirtyPref, false)) _ = UploadAsync();
    }

    // ---------------- account ----------------

    record TokenResponse(string Username, string Token, DateTimeOffset ExpiresAt);
    record ProblemResponse(string? Detail);

    /// <summary>Returns null on success, otherwise a message to show.</summary>
    public static Task<string?> LoginAsync(string username, string password)
        => AuthAsync("auth/login", new { username, password });

    public static Task<string?> RegisterAsync(string username, string password, string inviteCode)
        => AuthAsync("auth/register", new { username, password, inviteCode });

    public static Task<string?> ChangePasswordAsync(string currentPassword, string newPassword)
        => AuthAsync("auth/change-password", new { currentPassword, newPassword });

    static async Task<string?> AuthAsync(string path, object body)
    {
        try
        {
            using var res = await Send(HttpMethod.Post, path, JsonContent.Create(body));
            if (!res.IsSuccessStatusCode) return await ErrorText(res);
            await SaveTokenAsync((await res.Content.ReadFromJsonAsync<TokenResponse>())!);
            SetState(SyncState.Idle);
            return null;
        }
        catch (Exception e) { return NetworkText(e); }
    }

    static async Task SaveTokenAsync(TokenResponse t)
    {
        _token = t.Token;
        Username = t.Username;
        await SecureStorage.Default.SetAsync(TokenKey, t.Token);
        await SecureStorage.Default.SetAsync(UserKey, t.Username);
        Preferences.Set(TokenDatePref, DateTime.UtcNow.Ticks);
    }

    /// <summary>Forgets the account on this phone. The lists stay on the phone.</summary>
    public static void Logout()
    {
        _token = null;
        Username = null;
        SecureStorage.Default.Remove(TokenKey);
        SecureStorage.Default.Remove(UserKey);
        foreach (var p in new[] { VersionPref, LastBackupPref, DirtyPref, TokenDatePref }) Preferences.Remove(p);
        SetState(SyncState.LoggedOut);
    }

    static async Task ExpireAsync()
    {
        Logout();
        SetState(SyncState.LoggedOut, "You were logged out (password changed on another phone?). Log in again.");
        await Task.CompletedTask;
    }

    // ---------------- backup ----------------

    /// <summary>Called after every local save: uploads a few seconds later, so quick edits go up together.</summary>
    public static void ScheduleUpload()
    {
        if (!IsLoggedIn) return;
        Preferences.Set(DirtyPref, true);
        _debounce?.Cancel();
        var cts = _debounce = new CancellationTokenSource();
        _ = Task.Delay(3000, cts.Token).ContinueWith(t => { if (!t.IsCanceled) _ = UploadAsync(); }, TaskScheduler.Default);
    }

    /// <summary>Uploads data.json and the category images.
    /// <paramref name="overwrite"/> = replace the backup even if another phone changed it.</summary>
    public static async Task UploadAsync(bool overwrite = false)
    {
        if (!IsLoggedIn) return;
        await UploadLock.WaitAsync();
        try
        {
            SetState(SyncState.Uploading);
            Preferences.Set(DirtyPref, false);   // edits made while uploading set it again
            var (json, images) = await MainThread.InvokeOnMainThreadAsync(() =>
                (Store.Serialize(), Store.Categories.Select(c => c.ImageFile).OfType<string>().ToHashSet()));

            using var req = new StringContent(json, Encoding.UTF8, "application/json");
            var headers = new Dictionary<string, string>();
            if (!overwrite) headers["If-Match"] = $"\"{Version ?? "0"}\"";

            using var res = await Send(HttpMethod.Put, "data", req, headers);
            if (res.StatusCode == HttpStatusCode.PreconditionFailed)
            {
                Preferences.Set(DirtyPref, true);
                SetState(SyncState.Conflict, "The backup was changed from another phone.");
                return;
            }
            if (res.StatusCode == HttpStatusCode.Unauthorized) { await ExpireAsync(); return; }
            if (!res.IsSuccessStatusCode) { Preferences.Set(DirtyPref, true); SetState(SyncState.Error, await ErrorText(res)); return; }
            Version = res.Headers.ETag?.Tag.Trim('"');

            await SyncImagesAsync(images);

            Preferences.Set(LastBackupPref, DateTime.UtcNow.Ticks);
            SetState(Preferences.Get(DirtyPref, false) ? SyncState.Idle : SyncState.UpToDate);
        }
        catch (Exception e)
        {
            Preferences.Set(DirtyPref, true);
            SetState(SyncState.Offline, NetworkText(e));
        }
        finally { UploadLock.Release(); }
    }

    /// <summary>Image files never change (a new picture gets a new name), so matching names is enough.</summary>
    static async Task SyncImagesAsync(HashSet<string> wanted)
    {
        using var list = await Send(HttpMethod.Get, "images");
        list.EnsureSuccessStatusCode();
        var onServer = (await list.Content.ReadFromJsonAsync<List<string>>())!.ToHashSet();

        foreach (var name in wanted.Except(onServer))
        {
            var path = ImageService.FullPath(name);
            if (!File.Exists(path)) continue;
            using var body = new ByteArrayContent(await File.ReadAllBytesAsync(path));
            body.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            using var put = await Send(HttpMethod.Put, $"images/{Uri.EscapeDataString(name)}", body);
            put.EnsureSuccessStatusCode();
        }
        foreach (var name in onServer.Except(wanted))
            using (await Send(HttpMethod.Delete, $"images/{Uri.EscapeDataString(name)}")) { }
    }

    // ---------------- restore ----------------

    /// <summary>True/false = the server has / has no backup, null = could not reach it.</summary>
    public static async Task<bool?> HasBackupAsync()
    {
        try
        {
            using var res = await Send(HttpMethod.Get, "data");
            if (res.StatusCode == HttpStatusCode.NotFound) return false;
            res.EnsureSuccessStatusCode();
            return true;
        }
        catch { return null; }
    }

    /// <summary>Replaces this phone's data with the backup. Returns null on success, otherwise a message.</summary>
    public static async Task<string?> RestoreAsync()
    {
        await UploadLock.WaitAsync();
        try
        {
            _debounce?.Cancel();
            using var res = await Send(HttpMethod.Get, "data");
            if (res.StatusCode == HttpStatusCode.NotFound) return "There is no backup on the server yet.";
            if (!res.IsSuccessStatusCode) return await ErrorText(res);
            var json = await res.Content.ReadAsStringAsync();
            var version = res.Headers.ETag?.Tag.Trim('"');

            // images first, so the lists never point at pictures that are not there yet
            using (var list = await Send(HttpMethod.Get, "images"))
            {
                list.EnsureSuccessStatusCode();
                foreach (var name in (await list.Content.ReadFromJsonAsync<List<string>>())!)
                {
                    var path = ImageService.FullPath(name);
                    if (File.Exists(path)) continue;
                    using var img = await Send(HttpMethod.Get, $"images/{Uri.EscapeDataString(name)}");
                    if (img.IsSuccessStatusCode) await File.WriteAllBytesAsync(path, await img.Content.ReadAsByteArrayAsync());
                }
            }

            await MainThread.InvokeOnMainThreadAsync(() => Store.ReplaceWith(json));
            Version = version;
            Preferences.Set(DirtyPref, false);
            Preferences.Set(LastBackupPref, DateTime.UtcNow.Ticks);
            SetState(SyncState.UpToDate);
            return null;
        }
        catch (Exception e) { return NetworkText(e); }
        finally { UploadLock.Release(); }
    }

    // ---------------- helpers ----------------

    static async Task<HttpResponseMessage> Send(HttpMethod method, string path, HttpContent? content = null,
                                                Dictionary<string, string>? headers = null)
    {
        var req = new HttpRequestMessage(method, path) { Content = content };
        if (_token != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (headers != null)
            foreach (var h in headers) req.Headers.TryAddWithoutValidation(h.Key, h.Value);
        return await Http.SendAsync(req);
    }

    static async Task<string> ErrorText(HttpResponseMessage res)
    {
        if (res.StatusCode == HttpStatusCode.TooManyRequests) return "Too many attempts. Wait a minute and try again.";
        try
        {
            var p = await res.Content.ReadFromJsonAsync<ProblemResponse>();
            if (!string.IsNullOrWhiteSpace(p?.Detail)) return p.Detail;
        }
        catch { }
        return $"Server error ({(int)res.StatusCode}).";
    }

    static string NetworkText(Exception e)
        => e is HttpRequestException or TaskCanceledException ? $"Can't reach the server {ApiUrl}. Check your internet connection." : e.Message;
}
