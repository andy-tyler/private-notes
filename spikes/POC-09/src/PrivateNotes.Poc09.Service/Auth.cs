using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using NSec.Cryptography;

namespace PrivateNotes.Poc09.Service;

/// <summary>Authenticated device context set by <see cref="DeviceAuthMiddleware"/>.</summary>
public sealed record DeviceAuth(string VaultId, string DeviceId, byte[] SignPublic);

/// <summary>Request authentication per docs/design/sync-protocol.md:
/// headers X-PN-Vault/Device/Time/Nonce/Signature; Ed25519 over
/// "pn/v1/req\n" + METHOD + "\n" + path-and-query + "\n" + vault + "\n" +
/// device + "\n" + time + "\n" + nonce + "\n" + hex(SHA-256(body)).
/// Rejects skew &gt; 5 min, replayed nonces and revoked devices.</summary>
public sealed partial class DeviceAuthMiddleware
{
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);
    public const int NonceBytes = 16;

    private readonly RequestDelegate _next;
    private readonly Store _store;
    private readonly RateLimiter _rateLimiter;
    private readonly TimeProvider _timeProvider;

    private static readonly Regex VaultPath = VaultPathRegex();
    private static readonly Regex OpenJoinPath = OpenJoinPathRegex();

    public DeviceAuthMiddleware(
        RequestDelegate next, Store store, RateLimiter rateLimiter, TimeProvider timeProvider)
    {
        _next = next;
        _store = store;
        _rateLimiter = rateLimiter;
        _timeProvider = timeProvider;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "";
        if (!path.StartsWith("/v1/", StringComparison.Ordinal) || IsOpenEndpoint(context, path))
        {
            await _next(context);
            return;
        }

        // Buffer the body: the signature covers hex(SHA-256(body)) and
        // endpoints still need to read it afterwards.
        byte[] body;
        using (var ms = new MemoryStream())
        {
            await context.Request.Body.CopyToAsync(ms, context.RequestAborted);
            body = ms.ToArray();
        }
        context.Request.Body = new MemoryStream(body);
        context.Request.ContentLength = body.Length;

        string? Header(string name) => context.Request.Headers[name].FirstOrDefault();
        var vault = Header("X-PN-Vault");
        var device = Header("X-PN-Device");
        var time = Header("X-PN-Time");
        var nonce = Header("X-PN-Nonce");
        var signature = Header("X-PN-Signature");
        if (vault is null || device is null || time is null || nonce is null || signature is null)
        {
            await Reject(context, 401, "unauthorized", "missing credentials");
            return;
        }

        var routeVault = VaultPath.Match(path) is { Success: true } m ? m.Groups[1].Value : null;
        if (routeVault is not null && routeVault != vault)
        {
            await Reject(context, 401, "unauthorized", "vault mismatch");
            return;
        }

        var now = _timeProvider.GetUtcNow();
        if (!DateTimeOffset.TryParse(time, out var requestTime)
            || (now - requestTime.ToUniversalTime()).Duration() > MaxClockSkew)
        {
            await Reject(context, 401, "unauthorized", "clock skew");
            return;
        }

        var nonceBytes = DecodeBase64(nonce);
        if (nonceBytes is null || nonceBytes.Length != NonceBytes)
        {
            await Reject(context, 401, "unauthorized", "bad nonce");
            return;
        }

        var deviceRow = await _store.GetDeviceAsync(vault, device, context.RequestAborted);
        if (deviceRow is null)
        {
            await Reject(context, 401, "unauthorized", "unknown device");
            return;
        }
        if (deviceRow.Revoked)
        {
            await Reject(context, 403, "revoked", "device revoked");
            return;
        }

        var bodyHash = SHA256.HashData(body);
        var message = Store.BuildRequestSignatureMessage(
            context.Request.Method,
            context.Request.Path.Value + context.Request.QueryString.Value,
            vault, device, time, nonce, bodyHash);
        if (!VerifyEd25519(deviceRow.SignPublic, message, signature))
        {
            await Reject(context, 401, "unauthorized", "bad signature");
            return;
        }

        if (!await _store.TryRecordNonceAsync(device, nonce, now, context.RequestAborted))
        {
            await Reject(context, 401, "replay", "nonce already used");
            return;
        }

        if (!_rateLimiter.TryAcquire($"{vault}:{device}"))
        {
            await Reject(context, 429, "rate_limited", "too many requests");
            return;
        }

        context.Items["pn:auth"] = new DeviceAuth(vault, device, deviceRow.SignPublic);
        await _next(context);
    }

    private static bool IsOpenEndpoint(HttpContext context, string path)
    {
        if (context.Request.Method == "POST" && path == "/v1/vaults")
            return true;
        // POST /v1/invitations/{invitationId}/join
        return context.Request.Method == "POST" && OpenJoinPath.IsMatch(path);
    }

    internal static bool VerifyEd25519(byte[] publicKeyBytes, string message, string signatureBase64)
    {
        var signature = DecodeBase64(signatureBase64);
        if (signature is null) return false;
        try
        {
            var publicKey = PublicKey.Import(
                SignatureAlgorithm.Ed25519, publicKeyBytes, KeyBlobFormat.RawPublicKey);
            return SignatureAlgorithm.Ed25519.Verify(
                publicKey, Encoding.UTF8.GetBytes(message), signature);
        }
        catch (Exception)
        {
            // Malformed keys or signatures must fail closed, never throw.
            return false;
        }
    }

    /// <summary>Accepts base64url (unpadded or padded) and standard base64.</summary>
    internal static byte[]? DecodeBase64(string value)
    {
        var normalized = value.Replace('-', '+').Replace('_', '/');
        normalized = normalized.PadRight(normalized.Length + (4 - normalized.Length % 4) % 4, '=');
        try
        {
            return Convert.FromBase64String(normalized);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    internal static string EncodeBase64Url(byte[] data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task Reject(HttpContext context, int status, string code, string message)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new ErrorBody(code, message));
    }

    [GeneratedRegex(@"^/v1/vaults/([^/]+)")]
    private static partial Regex VaultPathRegex();

    [GeneratedRegex(@"^/v1/invitations/[^/]+/join$")]
    private static partial Regex OpenJoinPathRegex();
}
