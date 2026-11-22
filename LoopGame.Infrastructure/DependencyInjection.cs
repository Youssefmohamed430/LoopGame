using LoopGame.Application.IServices.LearningAndContentServices;
using LoopGame.Infrastructure.ExternalClients.AiNarrative;
using Microsoft.Extensions.Options;

namespace LoopGame.Infrastructure;

/// <summary>
/// Infrastructure layer service registrations.
/// Called from Program.cs: builder.Services.AddInfrastructure(builder.Configuration)
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("DefaultConnection"),
                npgsqlOptions => npgsqlOptions.MigrationsAssembly(
                    typeof(AppDbContext).Assembly.FullName)));

        services.AddIdentity<ApplicationUser, IdentityRole<int>>(options =>
        {
            options.User.RequireUniqueEmail = true;
        }).AddEntityFrameworkStores<AppDbContext>()
          .AddDefaultTokenProviders();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IPlayerEconomyRepository, PlayerEconomyRepository>();

        // ?? AI Narrative Layer ???????????????????????????????????????????????
        services
        .AddHttpClient<IAiNarrativeClient, AiNarrativeClient>(
        (serviceProvider, client) =>
        {
            var options = serviceProvider
                .GetRequiredService<IOptions<AiNarrativeOptions>>()
                .Value;

            client.BaseAddress = new Uri(options.BaseUrl);

            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        services
        .AddOptions<AiNarrativeOptions>()
        .Bind(configuration.GetSection(
            AiNarrativeOptions.SectionName))
        .Validate(
            x => Uri.TryCreate(
                x.BaseUrl,
                UriKind.Absolute,
                out _),
            "Invalid AI Narrative BaseUrl")
        .ValidateOnStart();

        return services;
    }
}
