using Caja;
using Dapper;
using Microsoft.OpenApi;
using Npgsql;
using Serilog;
using Serilog.Formatting.Json;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((_, log) => log
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(new JsonFormatter(renderMessage: true)));

var connectionString = builder.Configuration.GetConnectionString("Caja")
    ?? throw new InvalidOperationException("Configura ConnectionStrings__Caja.");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
DefaultTypeMap.MatchNamesWithUnderscores = true;
builder.AddIdentityServices();
builder.Services.AddOperations();
builder.Services.AddBusiness();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Caja de servicios de internet", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme {
        Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWE",
        Description = "Pega el token devuelto por POST /api/auth/login."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();
await DbSchema.ApplyAsync(app.Services.GetRequiredService<NpgsqlDataSource>());
await app.SeedIdentityAsync();
app.UseSwagger();
app.UseSwaggerUI();
app.UseRouting();
app.UseMiddleware<ApiAudit>();
app.UseMiddleware<ApiErrors>();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapGet("/api/health", async (NpgsqlDataSource data) => {
    await using var db = await data.OpenConnectionAsync();
    await db.ExecuteScalarAsync<int>("SELECT 1");
    return Results.Ok(new { status = "ok" });
}).AllowAnonymous().WithTags("Sistema");
app.MapIdentity();
app.MapOperations();
app.MapBusiness();
app.Run();
