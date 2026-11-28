// Load environment variables from root .env file into System.Environment
using Hangfire;
using Hangfire.PostgreSql;
using LoopGame.Application.BackgroundJobs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;


Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);

// Add Infrastructure services (registers AppDbContext with PostgreSQL using connection string from .env)
builder.Services.AddInfrastructure(builder.Configuration);

// في Program.cs بعد builder.Services.AddApplication(...)
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    var jwt = builder.Configuration
        .GetSection("JwtSettings")
        .Get<JwtSettings>()!;

    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Audience,
        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(jwt.Secret)),
        ClockSkew = TimeSpan.Zero
    };
});

// ── CORS ─────────────────────────────────────────────────────────────────
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowConfiguredOrigins", policy =>
    {
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials(); // لو بتستخدم cookies أو Authorization header
    });
});


// Add Application services
builder.Services.AddApplication(builder.Configuration);

// ── Hangfire ─────────────────────────────────────────────────────────────
// Uses the same PostgreSQL connection string as EF Core.
var hangfireConnStr = builder.Configuration.GetConnectionString("DefaultConnection")!;
builder.Services.AddHangfire(cfg => cfg
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(hangfireConnStr)));

builder.Services.AddHangfireServer();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Serialize enums as names ("VideoCall", "Ideal") instead of numeric values.
        options.JsonSerializerOptions.Converters.Add(
            new System.Text.Json.Serialization.JsonStringEnumConverter());
    });

// Model validation + domain Result failures share ApiErrorResponse shape.
builder.Services.AddUnifiedApiErrors();

builder.Services.AddOpenApi();

var app = builder.Build();

RecurringJob.AddOrUpdate<AssessmentOutboxDispatcher>(
    "assessment-outbox-dispatch",
    dispatcher => dispatcher.DispatchAsync(CancellationToken.None),
    Cron.Minutely);
RecurringJob.AddOrUpdate<NarrativeOutboxDispatcher>(
    "narrative-outbox-dispatch",
    dispatcher => dispatcher.DispatchAsync(CancellationToken.None),
    Cron.Minutely);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    // Expose the Hangfire dashboard in development only
    app.MapHangfireDashboard("/hangfire");
}
app.UseHangfireDashboard("/hangfire");
app.UseHttpsRedirection();
app.UseCors("AllowConfiguredOrigins");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
