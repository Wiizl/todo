using System.Net;
using System.Net.Http.Json;

namespace TodoLists.Services;

/// <summary>
/// Debug-only test setup: the emulator app talks to the API running on this PC and logs itself in,
/// so IsLoggedIn is true and the token, username and data version are filled in from the start.
///
/// How to use:
///   1. Start the API (from the repo root):   dotnet run --project server/TodoLists.Api --launch-profile http
///      (listens on http://localhost:5141, Swagger at http://localhost:5141/swagger)
///   2. Run the app on the Android emulator in Debug. 10.0.2.2 is the emulator's name for this PC.
///   3. On start the app logs in as the debug account below (and creates it the first time, using the
///      invite code from server/TodoLists.Api/appsettings.Development.json). Every save is then uploaded
///      a few seconds later; watch it in Swagger with GET /data after logging in there with the same account.
///
/// Release builds never contain any of this: UseLocalApi and DebugAutoLogin are always false there.
/// To debug on a real phone against Cloud Run, set UseLocalApi to false.
/// </summary>
public static partial class CloudSync
{
#if DEBUG
    const bool UseLocalApi = true;
    const bool DebugAutoLogin = true;
#else
    const bool UseLocalApi = false;
    const bool DebugAutoLogin = false;
#endif

    const string LocalApiUrl = "http://10.0.2.2:5141";

    // test account that only exists on the local development API
    const string DebugUser = "debug";
    const string DebugPassword = "debug-password";
    const string DebugInviteCode = "dev-invite";

    /// <summary>Logs in as the debug account (registering it if the local API does not know it yet)
    /// and lines the stored data version up with the server, so the next upload is accepted.</summary>
    static async Task DebugLoginAsync()
    {
        try
        {
            var error = await LoginAsync(DebugUser, DebugPassword);
            if (error != null)
                error = await RegisterAsync(DebugUser, DebugPassword, DebugInviteCode);
            if (error != null)
            {
                System.Diagnostics.Debug.WriteLine($"[CloudSync] debug login failed: {error}");
                return;
            }

            // the local API's App_Data may have been wiped or edited in Swagger: take its current version
            using var res = await Send(HttpMethod.Get, "data");
            Version = res.StatusCode == HttpStatusCode.NotFound ? "0" : res.Headers.ETag?.Tag.Trim('"');
            System.Diagnostics.Debug.WriteLine($"[CloudSync] debug login as '{Username}' OK, server version {Version}");
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"[CloudSync] local API not reachable at {LocalApiUrl}: {e.Message}");
        }
    }
}
