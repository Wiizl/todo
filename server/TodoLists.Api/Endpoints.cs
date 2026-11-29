using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using TodoLists.Api.Services;

namespace TodoLists.Api;

public record RegisterRequest(string Username, string Password, string InviteCode);
public record LoginRequest(string Username, string Password);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public record TokenResponse(string Username, string Token, DateTimeOffset ExpiresAt);
public record VersionResponse(string Version);

public static partial class Endpoints
{
    const int MinPasswordLength = 8;
    const int MaxDataBytes = 5 * 1024 * 1024;
    const int MaxImageBytes = 2 * 1024 * 1024;

    [GeneratedRegex("^[a-z0-9._-]{3,32}$")] private static partial Regex UsernameRegex();
    [GeneratedRegex("^[A-Za-z0-9_-]{1,100}\\.jpg$")] private static partial Regex ImageNameRegex();

    // Every user's files sit under users/{username}/. A shared data set for everyone can later live under shared/.
    static string DataKey(string user) => $"users/{user}/data.json";
    static string ImagePrefix(string user) => $"users/{user}/images/";

    static string CurrentUser(ClaimsPrincipal p) => p.Identity!.Name!;
    static string ETag(string version) => $"\"{version}\"";
    static string? ParseIfMatch(HttpRequest req)
    {
        var v = req.Headers.IfMatch.FirstOrDefault();
        return string.IsNullOrWhiteSpace(v) || v == "*" ? null : v.Trim().Trim('"');
    }

    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/auth").WithTags("Account");

        group.MapPost("/register", async (RegisterRequest req, UserStore users, TokenService tokens, AuthOptions options) =>
        {
            if (string.IsNullOrEmpty(options.InviteCode) || req.InviteCode != options.InviteCode)
                return Results.Problem("Wrong invite code.", statusCode: StatusCodes.Status403Forbidden);
            var name = UserStore.Normalize(req.Username ?? "");
            if (!UsernameRegex().IsMatch(name))
                return Results.Problem("Username must be 3-32 characters: letters, digits, '.', '_' or '-'.", statusCode: 400);
            if ((req.Password ?? "").Length < MinPasswordLength)
                return Results.Problem($"Password must be at least {MinPasswordLength} characters.", statusCode: 400);

            var user = new UserRecord { Username = name, PasswordHash = PasswordHasher.Hash(req.Password!) };
            var added = await users.UpdateAsync(list =>
            {
                if (list.Any(u => u.Username == name)) return false;
                list.Add(user);
                return true;
            });
            if (!added) return Results.Problem("That username is taken.", statusCode: StatusCodes.Status409Conflict);

            var (token, expires) = tokens.Create(user);
            return Results.Ok(new TokenResponse(name, token, expires));
        })
        .RequireRateLimiting("auth")
        .WithSummary("Create an account (needs the invite code)")
        .Produces<TokenResponse>();

        group.MapPost("/login", async (LoginRequest req, UserStore users, TokenService tokens) =>
        {
            var user = await users.FindAsync(req.Username ?? "");
            if (user == null || !PasswordHasher.Verify(req.Password ?? "", user.PasswordHash))
                return Results.Problem("Wrong username or password.", statusCode: StatusCodes.Status401Unauthorized);
            var (token, expires) = tokens.Create(user);
            return Results.Ok(new TokenResponse(user.Username, token, expires));
        })
        .RequireRateLimiting("auth")
        .WithSummary("Log in and get a token")
        .Produces<TokenResponse>();

        group.MapPost("/change-password", async (ChangePasswordRequest req, ClaimsPrincipal principal, UserStore users, TokenService tokens) =>
        {
            if ((req.NewPassword ?? "").Length < MinPasswordLength)
                return Results.Problem($"Password must be at least {MinPasswordLength} characters.", statusCode: 400);
            var name = CurrentUser(principal);
            UserRecord? updated = null;
            var ok = await users.UpdateAsync(list =>
            {
                var u = list.FirstOrDefault(x => x.Username == name);
                if (u == null || !PasswordHasher.Verify(req.CurrentPassword ?? "", u.PasswordHash)) return false;
                u.PasswordHash = PasswordHasher.Hash(req.NewPassword!);
                u.SecurityStamp = Guid.NewGuid().ToString("N");   // logs out other phones
                updated = u;
                return true;
            });
            if (!ok) return Results.Problem("Current password is wrong.", statusCode: StatusCodes.Status401Unauthorized);
            var (token, expires) = tokens.Create(updated!);
            return Results.Ok(new TokenResponse(name, token, expires));
        })
        .RequireAuthorization()
        .RequireRateLimiting("auth")
        .WithSummary("Change password (other phones get logged out)")
        .Produces<TokenResponse>();

        group.MapGet("/me", (ClaimsPrincipal p) => Results.Ok(new { username = CurrentUser(p) }))
            .RequireAuthorization()
            .WithSummary("Who am I");
    }

    public static void MapDataEndpoints(this WebApplication app)
    {
        var data = app.MapGroup("/data").WithTags("Data").RequireAuthorization();

        data.MapGet("/", async (ClaimsPrincipal p, HttpResponse res, IBlobStore blobs) =>
        {
            var blob = await blobs.GetAsync(DataKey(CurrentUser(p)));
            if (blob == null) return Results.NotFound();
            res.Headers.ETag = ETag(blob.Version);
            return Results.Bytes(blob.Content, "application/json");
        })
        .WithSummary("Download my data.json")
        .WithDescription("The ETag header holds the version; send it back as If-Match when uploading.")
        .Produces<JsonElement>(contentType: "application/json")
        .Produces(StatusCodes.Status404NotFound);

        data.MapPut("/", async (JsonElement body, ClaimsPrincipal p, HttpRequest req, HttpResponse res, IBlobStore blobs) =>
        {
            if (body.ValueKind != JsonValueKind.Object)
                return Results.Problem("Body must be a JSON object.", statusCode: 400);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(body);
            if (bytes.Length > MaxDataBytes)
                return Results.Problem("Data is too large.", statusCode: StatusCodes.Status413PayloadTooLarge);

            var version = await blobs.PutAsync(DataKey(CurrentUser(p)), bytes, "application/json", ParseIfMatch(req));
            if (version == null)
                return Results.Problem("The data on the server changed since you downloaded it.", statusCode: StatusCodes.Status412PreconditionFailed);
            res.Headers.ETag = ETag(version);
            return Results.Ok(new VersionResponse(version));
        })
        .WithSummary("Upload my data.json")
        .WithDescription("Optional If-Match header: the version you last downloaded or uploaded (\"0\" = only if nothing is stored yet). " +
                         "Returns 412 when the server has a different version. Leave it out to overwrite.")
        .Produces<VersionResponse>()
        .Produces(StatusCodes.Status412PreconditionFailed);

        var images = app.MapGroup("/images").WithTags("Images").RequireAuthorization();

        images.MapGet("/", async (ClaimsPrincipal p, IBlobStore blobs) =>
        {
            var prefix = ImagePrefix(CurrentUser(p));
            var keys = await blobs.ListAsync(prefix);
            return Results.Ok(keys.Select(k => k[prefix.Length..]).ToList());
        })
        .WithSummary("List my category image names")
        .Produces<List<string>>();

        images.MapGet("/{name}", async (string name, ClaimsPrincipal p, IBlobStore blobs) =>
        {
            if (!ImageNameRegex().IsMatch(name)) return Results.BadRequest();
            var blob = await blobs.GetAsync(ImagePrefix(CurrentUser(p)) + name);
            return blob == null ? Results.NotFound() : Results.Bytes(blob.Content, "image/jpeg");
        })
        .WithSummary("Download one image")
        .Produces(StatusCodes.Status200OK, contentType: "image/jpeg");

        images.MapPut("/{name}", async (string name, ClaimsPrincipal p, HttpRequest req, IBlobStore blobs) =>
        {
            if (!ImageNameRegex().IsMatch(name))
                return Results.Problem("Name must look like cat_xxx.jpg.", statusCode: 400);
            using var ms = new MemoryStream();
            await req.Body.CopyToAsync(ms);
            if (ms.Length > MaxImageBytes)
                return Results.Problem("Image is too large.", statusCode: StatusCodes.Status413PayloadTooLarge);
            var bytes = ms.ToArray();
            if (bytes.Length < 3 || bytes[0] != 0xFF || bytes[1] != 0xD8)
                return Results.Problem("Only JPEG images are accepted.", statusCode: StatusCodes.Status415UnsupportedMediaType);
            await blobs.PutAsync(ImagePrefix(CurrentUser(p)) + name, bytes, "image/jpeg");
            return Results.NoContent();
        })
        .Accepts<byte[]>("image/jpeg")
        .WithSummary("Upload one image (raw JPEG body)");

        images.MapDelete("/{name}", async (string name, ClaimsPrincipal p, IBlobStore blobs) =>
        {
            if (!ImageNameRegex().IsMatch(name)) return Results.BadRequest();
            await blobs.DeleteAsync(ImagePrefix(CurrentUser(p)) + name);
            return Results.NoContent();
        })
        .WithSummary("Delete one image");
    }
}
