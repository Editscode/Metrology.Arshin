using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Metrology.Arshin;

public static class DependencyInjection
{
    public static IServiceCollection AddArshinClient(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<ArshinOptions>()
            .Bind(configuration.GetSection(ArshinOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out _),
                "Arshin BaseUrl must be an absolute URL.")
            .ValidateOnStart();

        services.AddSingleton<IArshinRequestThrottler, ArshinRequestThrottler>();

        services
            .AddHttpClient<IArshinClient, ArshinClient>((serviceProvider, httpClient) =>
            {
                var options = serviceProvider.GetRequiredService<IOptions<ArshinOptions>>().Value;

                httpClient.BaseAddress = new Uri(options.BaseUrl, UriKind.Absolute);
                httpClient.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            })
            .AddStandardResilienceHandler();

        return services;
    }
}
