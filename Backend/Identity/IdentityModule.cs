using System.Security.Claims;
using System.Threading.RateLimiting;
using Dapper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace Caja;

public static class IdentityModule
{
    public static void AddIdentityServices(this WebApplicationBuilder builder)
    {
        var privacy = new Privacy(builder.Configuration);
        builder.Services.AddSingleton(privacy);
        builder.Services.AddScoped<UserDirectory>();
        builder.Services.AddScoped<AccountAccess>();
        builder.Services.AddScoped<CustomerIdentity>();
        builder.Services.AddAuthorization();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = Privacy.Issuer,
                ValidateAudience = true, ValidAudience = Privacy.Audience,
                ValidateIssuerSigningKey = true, IssuerSigningKey = privacy.SigningKey,
                TokenDecryptionKey = privacy.WrappingKey,
                RequireSignedTokens = true, ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256, SecurityAlgorithms.Aes256CbcHmacSha512, SecurityAlgorithms.Aes256KW],
                NameClaimType = "sub", RoleClaimType = "role"
            };
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = ctx =>
                {
                    var header = ctx.Request.Headers.Authorization.ToString();
                    if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && header.Count(c => c == '.') != 4)
                        ctx.Fail("Se requiere un token JWE.");
                    return Task.CompletedTask;
                },
                OnTokenValidated = async ctx =>
                {
                    var principal = ctx.Principal;
                    if (!Guid.TryParse(principal?.FindFirstValue("sid"), out var sid)
                        || !int.TryParse(principal.FindFirstValue("sub"), out int actor))
                    {
                        ctx.Fail("Sesión inválida.");
                        return;
                    }
                    var source = ctx.HttpContext.RequestServices.GetRequiredService<NpgsqlDataSource>();
                    await using var db = await source.OpenConnectionAsync(ctx.HttpContext.RequestAborted);
                    var valid = await db.ExecuteScalarAsync<bool>("""
                        SELECT EXISTS(SELECT 1 FROM auth_sessions s JOIN app_users u ON u.id=s.user_id
                          WHERE s.id=@sid AND u.id=@actor AND u.role=@role AND u.status='ACTIVE'
                            AND s.revoked_at IS NULL AND s.expires_at>now())
                        """, new { sid, actor, role = principal.FindFirstValue("role") });
                    if (!valid) ctx.Fail("La sesión ha caducado.");
                }
            };
        });
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("account-access", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
                { PermitLimit = 40, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
    }

    public static void MapIdentity(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Autenticación");
        auth.MapPost("/login", (LoginInput input, AccountAccess access) => access.LoginAsync(input)).RequireRateLimiting("account-access");
        auth.MapPost("/forgot-password", async (ForgotInput input, AccountAccess access) =>
        {
            await access.ForgotAsync(input);
            return Results.Ok(new { message = "Si la cuenta está activa, recibirás un correo con los pasos de acceso." });
        }).RequireRateLimiting("account-access");
        auth.MapPost("/reset-password", async (ResetInput input, AccountAccess access) =>
        {
            await access.ResetAsync(input);
            return Results.NoContent();
        }).RequireRateLimiting("account-access");
        auth.MapGet("/me", (ClaimsPrincipal user, AccountAccess access) => access.MeAsync(user.ActorId())).RequireAuthorization();
        auth.MapPost("/logout", async (ClaimsPrincipal user, AccountAccess access) =>
        {
            await access.LogoutAsync(Guid.Parse(user.FindFirstValue("sid")!), user.ActorId());
            return Results.NoContent();
        }).RequireAuthorization();

        var users = app.MapGroup("/api/users").WithTags("Usuarios")
            .RequireAuthorization(policy => policy.RequireRole("ADMIN", "GESTOR"));
        users.MapGet("", (ClaimsPrincipal user, UserDirectory directory) => directory.ListAsync(user.ActorId(), user.IsInRole("ADMIN")));
        users.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, UserDirectory directory) =>
            (await directory.ListAsync(user.ActorId(), user.IsInRole("ADMIN"), id)).SingleOrDefault()
                ?? throw new ApiError(404, "Usuario no encontrado."));
        users.MapPost("", async (CreateUserInput input, ClaimsPrincipal user, UserDirectory directory) =>
        {
            var created = (await directory.CreateStaffAsync([input], user.ActorId(), user.IsInRole("ADMIN")))[0];
            return Results.Created($"/api/users/{created.Id}", created);
        });
        users.MapPost("/import", async (CreateUserInput[] inputs, ClaimsPrincipal user, UserDirectory directory) =>
        {
            var rows = await directory.CreateStaffAsync(inputs, user.ActorId(), true);
            return Results.Ok(new { count = rows.Count });
        }).RequireAuthorization(policy => policy.RequireRole("ADMIN"));
        users.MapPut("/{id:int}", (int id, EditUserInput input, UserDirectory directory) => directory.UpdateStaffAsync(id, input))
            .RequireAuthorization(policy => policy.RequireRole("ADMIN"));
        users.MapPost("/{id:int}/approve", (int id, ClaimsPrincipal user, UserDirectory directory) =>
            directory.ChangeStatusAsync(id, "ACTIVE", true, user.ActorId())).RequireAuthorization(policy => policy.RequireRole("ADMIN"));
        users.MapPatch("/{id:int}/status", (int id, StatusInput input, ClaimsPrincipal user, UserDirectory directory) =>
        {
            if (input.Status is not ("ACTIVE" or "INACTIVE" or "BLOCKED")) throw new ApiError(400, "Estado inválido.");
            return directory.ChangeStatusAsync(id, input.Status, false, user.ActorId());
        }).RequireAuthorization(policy => policy.RequireRole("ADMIN"));
        users.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, UserDirectory directory) =>
        {
            await directory.ChangeStatusAsync(id, "DELETED", false, user.ActorId());
            return Results.NoContent();
        }).RequireAuthorization(policy => policy.RequireRole("ADMIN"));
    }

    public static async Task SeedIdentityAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var source = scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>();
        var users = scope.ServiceProvider.GetRequiredService<UserDirectory>();
        await using var db = await source.OpenConnectionAsync();
        await using var tx = await db.BeginTransactionAsync();
        await db.ExecuteAsync("SELECT pg_advisory_xact_lock(731920641)", transaction: tx);
        if (!await db.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM app_users WHERE role='ADMIN')", transaction: tx))
        {
            string Read(string key) => app.Configuration["Bootstrap:" + key]
                ?? throw new InvalidOperationException($"Falta Bootstrap__{key} para la creación inicial.");
            var fields = IdentityRules.Validate(new(Read("Username"), "ADMIN", Read("Identification"), Read("Email")), staffOnly: false);
            var password = Read("Password");
            IdentityRules.Password(password);
            await users.InsertAsync(db, tx, fields, password, "ACTIVE", null);
        }
        await tx.CommitAsync();
    }
}
