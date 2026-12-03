using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace Caja;

public static class IdentityModule
{
    public static void AddIdentityServices(this WebApplicationBuilder builder)
    {
        var privacy = new Privacy(builder.Configuration);
        builder.Services.AddSingleton(privacy);
        builder.Services.AddSingleton<IAccountSecurity>(privacy);
        builder.Services.AddScoped<UserRepository>();
        builder.Services.AddScoped<IUserDirectoryStore>(services => services.GetRequiredService<UserRepository>());
        builder.Services.AddScoped<AccountStore>();
        builder.Services.AddScoped<IAccountStore>(services => services.GetRequiredService<AccountStore>());
        builder.Services.AddScoped<RoleMenuRepository>();
        builder.Services.AddScoped<IRoleMenuStore>(services => services.GetRequiredService<RoleMenuRepository>());
        builder.Services.AddScoped<IRecoveryMail, SmtpRecoveryMail>();
        builder.Services.AddScoped<UserDirectory>();
        builder.Services.AddScoped<AccountAccess>();
        builder.Services.AddScoped<CustomerIdentity>();
        builder.Services.AddScoped<RoleMenu>();
        builder.Services.AddScoped<IAuthorizationHandler, MenuAuthorizationHandler>();
        builder.Services.AddAuthorization(options =>
            options.AddPolicy(MenuAuthorization.Policy, policy => policy.RequireAuthenticatedUser().AddRequirements(new MenuAuthorization())));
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
                    if (principal is null || !Guid.TryParse(principal.FindFirstValue("sid"), out var sid)
                        || !int.TryParse(principal.FindFirstValue("sub"), out int actor))
                    {
                        ctx.Fail("Sesión inválida.");
                        return;
                    }
                    var sessions = ctx.HttpContext.RequestServices.GetRequiredService<AccountStore>();
                    if (!await sessions.IsValidSessionAsync(sid, actor, principal.FindFirstValue("role"), ctx.HttpContext.RequestAborted))
                        ctx.Fail("La sesión ha caducado.");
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
        users.MapGet("", (ClaimsPrincipal user, UserDirectory directory) => directory.ListAsync(user.ActorId(), user.IsInRole("ADMIN")))
            .RequireMenu(context => context.User.IsInRole("GESTOR") ? ["/users", "/assignments"] : ["/users"]);
        users.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, UserDirectory directory) =>
            (await directory.ListAsync(user.ActorId(), user.IsInRole("ADMIN"), id)).SingleOrDefault()
                ?? throw new ApplicationError(ApplicationErrorKind.NotFound, "Usuario no encontrado."))
            .RequireMenu("/users");
        users.MapPost("", async (CreateUserInput input, ClaimsPrincipal user, UserDirectory directory) =>
        {
            var created = (await directory.CreateStaffAsync([input], user.ActorId(), user.IsInRole("ADMIN")))[0];
            return Results.Created($"/api/users/{created.Id}", created);
        }).RequireMenu("/users");
        users.MapPost("/import", async (CreateUserInput[] inputs, ClaimsPrincipal user, UserDirectory directory) =>
        {
            var rows = await directory.CreateStaffAsync(inputs, user.ActorId(), true);
            return Results.Ok(new { count = rows.Count });
        }).RequireAuthorization(policy => policy.RequireRole("ADMIN")).RequireMenu("/users");
        users.MapPut("/{id:int}", (int id, EditUserInput input, UserDirectory directory) => directory.UpdateStaffAsync(id, input))
            .RequireAuthorization(policy => policy.RequireRole("ADMIN")).RequireMenu("/users");
        users.MapPost("/{id:int}/approve", (int id, ClaimsPrincipal user, UserDirectory directory) =>
            directory.ChangeStatusAsync(id, "ACTIVE", true, user.ActorId()))
            .RequireAuthorization(policy => policy.RequireRole("ADMIN")).RequireMenu("/users");
        users.MapPatch("/{id:int}/status", (int id, StatusInput input, ClaimsPrincipal user, UserDirectory directory) =>
        {
            if (input.Status is not ("ACTIVE" or "INACTIVE" or "BLOCKED"))
                throw new ApplicationError(ApplicationErrorKind.Invalid, "Estado inválido.");
            return directory.ChangeStatusAsync(id, input.Status, false, user.ActorId());
        }).RequireAuthorization(policy => policy.RequireRole("ADMIN")).RequireMenu("/users");
        users.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, UserDirectory directory) =>
        {
            await directory.ChangeStatusAsync(id, "DELETED", false, user.ActorId());
            return Results.NoContent();
        }).RequireAuthorization(policy => policy.RequireRole("ADMIN")).RequireMenu("/users");

        var menu = app.MapGroup("/api/admin/menu").WithTags("Menú por rol")
            .RequireAuthorization(policy => policy.RequireRole("ADMIN"));
        menu.MapGet("", (RoleMenu service) => service.ListAsync());
        menu.MapPut("/{role}", (string role, UpdateMenuInput input, RoleMenu service) => service.UpdateAsync(role, input));
    }

    public static async Task SeedIdentityAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<UserRepository>().SeedAdminAsync(app.Configuration);
    }
}
