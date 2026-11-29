using EnterpriseCore.Api.Auth;
using EnterpriseCore.Api.Contracts;
using EnterpriseCore.Api.Endpoints;
using EnterpriseCore.Application.Abstractions;
using EnterpriseCore.Application.Authorizations;
using EnterpriseCore.Application.Decisions;
using EnterpriseCore.Application.Entitlements;
using EnterpriseCore.Application.Tenants;
using EnterpriseCore.Infrastructure.Postgres;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var oidcOptions = builder.Configuration.GetSection(OidcOptions.SectionName).Get<OidcOptions>() ?? new OidcOptions();
oidcOptions.Validate();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = oidcOptions.Authority;
        options.Audience = string.IsNullOrWhiteSpace(oidcOptions.Audience) ? null : oidcOptions.Audience;
        options.RequireHttpsMetadata = oidcOptions.RequireHttpsMetadata;
        // Supabase Auth emite el sujeto en `sub`; sin mapeo de claims el Core no interpreta nombres heredados.
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = !string.IsNullOrWhiteSpace(oidcOptions.Audience),
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            NameClaimType = SubjectPrincipal.SubjectClaim,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });

builder.Services.AddAuthorization(options => options.AddPolicy(
    DecisionEndpoints.SubjectPolicy,
    policy => policy.RequireAuthenticatedUser().RequireClaim(SubjectPrincipal.SubjectClaim)));
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, FailClosedAuthorizationResultHandler>();

var connectionString = builder.Configuration.GetConnectionString("EnterpriseCore");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Configura ConnectionStrings:EnterpriseCore (o ConnectionStrings__EnterpriseCore) con la cadena de conexión del Core.");
}

var cachePolicy = DecisionCachePolicy.Create(
    builder.Configuration.GetValue<int?>("EnterpriseCore:DecisionCache:MaxTtlSeconds") ?? DecisionCachePolicy.DefaultMaxTtlSeconds,
    builder.Configuration.GetValue<int?>("EnterpriseCore:DecisionCache:ServerMaxAgeSeconds") ?? DecisionCachePolicy.DefaultServerMaxAgeSeconds);

// El esquema autorizado no marca el riesgo en la base (core.entitlement solo tiene feature_key),
// así que la marca de alto riesgo es configuración de despliegue.
var highRiskFeatures = new HighRiskFeatures(
    builder.Configuration.GetSection("EnterpriseCore:DecisionCache:HighRiskFeatures").Get<string[]>());

var coreStores = new PostgresCoreServices(connectionString);

builder.Services.AddSingleton(coreStores);
builder.Services.AddSingleton(coreStores.Subjects);
builder.Services.AddSingleton(coreStores.TenantDirectory);
builder.Services.AddSingleton(coreStores.Entitlements);
builder.Services.AddSingleton(coreStores.Memberships);
builder.Services.AddSingleton(coreStores.DecisionAudits);
builder.Services.AddSingleton(cachePolicy);
builder.Services.AddSingleton(highRiskFeatures);
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<MembershipResolver>();
builder.Services.AddSingleton<DecisionService>();
builder.Services.AddSingleton<ListVisibleTenantsHandler>();
builder.Services.AddSingleton<RevokeEntitlementHandler>();

// Orden deliberado: auditoría (todo queda registrado) -> fail-closed (fallo del almacén = denegación)
// -> caché acotada y validada por versión -> evaluación real.
builder.Services.AddSingleton<IDecisionService>(provider => new AuditedDecisionService(
    new FailClosedDecisionService(
        new CachingDecisionService(
            provider.GetRequiredService<DecisionService>(),
            provider.GetRequiredService<IEntitlementStore>(),
            cachePolicy,
            provider.GetRequiredService<IClock>())),
    provider.GetRequiredService<IDecisionAuditStore>(),
    provider.GetRequiredService<IClock>()));

var app = builder.Build();

var startupLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("EnterpriseCore.Startup");
if (cachePolicy.MaxTtlWasClamped)
{
    startupLogger.LogWarning(
        "El TTL máximo de caché de decisión configurado ({ConfiguredSeconds}s) supera el techo duro y se recorta a {EffectiveSeconds}s.",
        cachePolicy.ConfiguredMaxTtlSeconds,
        cachePolicy.MaxTtlSeconds);
}

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var errorFeature = context.Features.Get<IExceptionHandlerFeature>();
    var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("EnterpriseCore.Unhandled");
    logger.LogError(errorFeature?.Error, "Fallo no controlado al procesar {Method} {Path}.", context.Request.Method, context.Request.Path);

    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new ErrorResponse("internal_error"));
}));

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthEndpoints();
app.MapDecisionEndpoints();
app.MapTenantEndpoints();
app.MapEntitlementEndpoints();

app.Run();
