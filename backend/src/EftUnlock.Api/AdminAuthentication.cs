using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.Tokens;

namespace EftUnlock.Api;

public sealed class AdminAuthOptions
{
    public bool Enabled { get; set; }
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string SessionSecret { get; set; } = "";
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromHours(8);
    public int LoginMaxFailedAttempts { get; set; } = 5;
    public TimeSpan LoginWindow { get; set; } = TimeSpan.FromMinutes(15);

    public bool IsValid() => !Enabled || IsConfigured();
    public bool IsConfigured() => Username.Length is >= 1 and <= 200 && HasPlausiblePasswordHash() &&
        Encoding.UTF8.GetByteCount(SessionSecret) >= 32 && SessionLifetime >= TimeSpan.FromMinutes(30) && SessionLifetime <= TimeSpan.FromHours(24) &&
        LoginMaxFailedAttempts is >= 1 and <= 20 && LoginWindow >= TimeSpan.FromMinutes(1) && LoginWindow <= TimeSpan.FromHours(24);

    private bool HasPlausiblePasswordHash()
    {
        try { return Convert.FromBase64String(PasswordHash).Length >= 32; }
        catch (FormatException) { return false; }
    }
}

public sealed record AdminOperator(string Username);
public sealed record AdminSession(string Token, DateTimeOffset ExpiresAt);

public static class AdminAuthentication
{
    public const string Scheme = "AdminSession";
    public const string Policy = "AdminOnly";
    public const string CookieName = "eft_admin_session";
    public const string CsrfCookieName = "eft_admin_csrf";
    public const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private const int CsrfTokenBytes = 32;

    public static void ApplyEnvironmentConfiguration(IConfiguration configuration)
    {
        Copy("ADMIN_USERNAME", "AdminAuth:Username");
        Copy("ADMIN_PASSWORD_HASH", "AdminAuth:PasswordHash");
        Copy("ADMIN_SESSION_SECRET", "AdminAuth:SessionSecret");
        return;

        void Copy(string environmentName, string configurationName)
        {
            var value = Environment.GetEnvironmentVariable(environmentName);
            if (value is not null) configuration[configurationName] = value;
        }
    }

    public static void AddAdminAuthentication(this WebApplicationBuilder builder)
    {
        builder.Services.AddOptions<AdminAuthOptions>().Bind(builder.Configuration.GetSection("AdminAuth"))
            .Validate(options => options.IsValid(), "Invalid AdminAuth configuration.").ValidateOnStart();

        builder.Services.AddAuthentication(Scheme).AddJwtBearer(Scheme, options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = "eft-unlock-path",
                ValidateAudience = true,
                ValidAudience = "eft-unlock-admin",
                ValidateIssuerSigningKey = true,
                IssuerSigningKeyResolver = (_, _, _, _) =>
                {
                    var secret = builder.Configuration["AdminAuth:SessionSecret"] ?? "";
                    return [new SymmetricSecurityKey(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))];
                },
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ClockSkew = TimeSpan.FromMinutes(1),
                NameClaimType = JwtRegisteredClaimNames.UniqueName,
                RoleClaimType = "role"
            };
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    if (context.Request.Path.StartsWithSegments("/api/admin") &&
                        context.Request.Cookies.TryGetValue(CookieName, out var token))
                        context.Token = token;
                    return Task.CompletedTask;
                },
                OnChallenge = async context =>
                {
                    context.HandleResponse();
                    if (!context.Response.HasStarted)
                        await ApiErrors.Problem(401, "admin_unauthorized", "Admin authorization failed").ExecuteAsync(context.HttpContext);
                },
                OnForbidden = async context =>
                {
                    if (!context.Response.HasStarted)
                        await ApiErrors.Problem(403, "admin_forbidden", "Admin authorization failed").ExecuteAsync(context.HttpContext);
                }
            };
        });
        builder.Services.AddAuthorization(options => options.AddPolicy(Policy, policy =>
            policy.AddAuthenticationSchemes(Scheme).RequireAuthenticatedUser().RequireClaim("role", "admin")));
        builder.Services.AddSingleton<PasswordHasher<AdminOperator>>();
        builder.Services.AddSingleton<AdminSessionTokenService>();
        builder.Services.AddSingleton<AdminLoginRateLimiter>();
    }

    public static CookieOptions SessionCookie(WebApplication app, DateTimeOffset? expires = null) => new()
    {
        HttpOnly = true,
        Secure = app.Environment.IsProduction(),
        SameSite = SameSiteMode.Strict,
        IsEssential = true,
        Path = "/",
        Expires = expires
    };

    public static string IssueCsrfToken(WebApplication app, HttpContext context, DateTimeOffset expires)
    {
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(CsrfTokenBytes));
        context.Response.Cookies.Append(CsrfCookieName, token, CsrfCookie(app, expires));
        return token;
    }

    public static IResult? ValidateAntiforgery(HttpContext context)
    {
        if (!context.Request.Cookies.TryGetValue(CsrfCookieName, out var cookieToken) ||
            !context.Request.Headers.TryGetValue(AntiforgeryHeader, out var headerValues) || headerValues.Count != 1)
            return ApiErrors.Problem(400, "invalid_csrf", "Request verification failed");

        try
        {
            var cookieBytes = WebEncoders.Base64UrlDecode(cookieToken);
            var headerBytes = WebEncoders.Base64UrlDecode(headerValues[0]!);
            return cookieBytes.Length == CsrfTokenBytes && headerBytes.Length == CsrfTokenBytes &&
                   CryptographicOperations.FixedTimeEquals(cookieBytes, headerBytes)
                ? null
                : ApiErrors.Problem(400, "invalid_csrf", "Request verification failed");
        }
        catch (FormatException)
        {
            return ApiErrors.Problem(400, "invalid_csrf", "Request verification failed");
        }
    }

    public static void DeleteCsrfCookie(WebApplication app, HttpContext context) =>
        context.Response.Cookies.Delete(CsrfCookieName, CsrfCookie(app));

    private static CookieOptions CsrfCookie(WebApplication app, DateTimeOffset? expires = null) => new()
    {
        HttpOnly = true,
        Secure = app.Environment.IsProduction(),
        SameSite = SameSiteMode.Strict,
        IsEssential = true,
        Path = "/",
        Expires = expires
    };
}

public sealed class AdminSessionTokenService(IConfiguration configuration, TimeProvider timeProvider)
{
    private readonly AdminAuthOptions settings = configuration.GetSection("AdminAuth").Get<AdminAuthOptions>() ?? new();
    private readonly TimeProvider timeProvider = timeProvider;

    public AdminSession Create(string username)
    {
        var now = timeProvider.GetUtcNow();
        var expires = now.Add(settings.SessionLifetime);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, "single-admin"),
            new(JwtRegisteredClaimNames.UniqueName, username),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new("role", "admin")
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(SHA256.HashData(Encoding.UTF8.GetBytes(settings.SessionSecret))),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken("eft-unlock-path", "eft-unlock-admin", claims, now.UtcDateTime, expires.UtcDateTime, credentials);
        return new(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

public sealed class AdminLoginRateLimiter(IConfiguration configuration, TimeProvider timeProvider)
{
    private sealed class FailureState
    {
        public object Gate { get; } = new();
        public Queue<DateTimeOffset> Failures { get; } = new();
    }

    private readonly ConcurrentDictionary<string, FailureState> failures = new(StringComparer.Ordinal);
    private readonly AdminAuthOptions settings = configuration.GetSection("AdminAuth").Get<AdminAuthOptions>() ?? new();
    private readonly TrustedClientIdentity? trustedIdentity = CreateIdentity(configuration);
    private long operations;

    public bool IsBlocked(HttpContext context)
    {
        var key = ClientKey(context);
        if (!failures.TryGetValue(key, out var state)) return false;
        lock (state.Gate)
        {
            Prune(state);
            if (state.Failures.Count == 0) failures.TryRemove(new KeyValuePair<string, FailureState>(key, state));
            return state.Failures.Count >= settings.LoginMaxFailedAttempts;
        }
    }

    public void RecordFailure(HttpContext context)
    {
        var key = ClientKey(context);
        var state = failures.GetOrAdd(key, _ => new FailureState());
        lock (state.Gate)
        {
            Prune(state);
            state.Failures.Enqueue(timeProvider.GetUtcNow());
        }
        if (Interlocked.Increment(ref operations) % 100 == 0) Sweep();
    }

    public void Reset(HttpContext context) => failures.TryRemove(ClientKey(context), out _);

    private string ClientKey(HttpContext context) => trustedIdentity?.PartitionKey(context) ??
        "direct:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");

    private void Prune(FailureState state)
    {
        var cutoff = timeProvider.GetUtcNow() - settings.LoginWindow;
        while (state.Failures.TryPeek(out var attempt) && attempt <= cutoff) state.Failures.Dequeue();
    }

    private void Sweep()
    {
        foreach (var entry in failures)
            lock (entry.Value.Gate)
            {
                Prune(entry.Value);
                if (entry.Value.Failures.Count == 0) failures.TryRemove(entry);
            }
    }

    private static TrustedClientIdentity? CreateIdentity(IConfiguration configuration)
    {
        var options = configuration.GetSection("TrustedClientIdentity").Get<TrustedClientIdentityOptions>() ?? new();
        return options.IsValid() ? new TrustedClientIdentity(options) : null;
    }
}

public static class AdminPasswordHashCommand
{
    public static bool TryRun(string[] args)
    {
        if (!args.Contains("--generate-admin-password-hash", StringComparer.Ordinal)) return false;
        if (Console.IsInputRedirected)
            throw new InvalidOperationException("Password hash generation requires an interactive terminal.");
        var password = ReadSecret("Password: ");
        var confirmation = ReadSecret("Confirm password: ");
        if (password.Length < 12) throw new InvalidOperationException("Use a password with at least 12 characters.");
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(password), Encoding.UTF8.GetBytes(confirmation)))
            throw new InvalidOperationException("Passwords did not match.");
        var admin = new AdminOperator("configured-admin");
        Console.WriteLine(new PasswordHasher<AdminOperator>().HashPassword(admin, password));
        return true;
    }

    private static string ReadSecret(string prompt)
    {
        Console.Error.Write(prompt);
        var value = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Length > 0) value.Length--;
                continue;
            }
            if (!char.IsControl(key.KeyChar)) value.Append(key.KeyChar);
        }
        Console.Error.WriteLine();
        return value.ToString();
    }
}
