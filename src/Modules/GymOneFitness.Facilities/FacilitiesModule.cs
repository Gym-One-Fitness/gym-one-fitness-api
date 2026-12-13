using GymOneFitness.Facilities.Contracts;
using GymOneFitness.Facilities.Domain;
using GymOneFitness.Facilities.Features.GetGymDate;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GymOneFitness.Facilities;

public static class FacilitiesModule
{
    public static IServiceCollection AddFacilities(this IServiceCollection services)
    {
        services.AddOptions<GymOptions>()
            .BindConfiguration("Gym")
            .Validate(gym => !string.IsNullOrWhiteSpace(gym.TimeZone)
                && TimeZoneInfo.TryFindSystemTimeZoneById(gym.TimeZone, out var zone)
                && zone.HasIanaId, "Gym:TimeZone must be a recognised IANA time zone.")
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(provider =>
        {
            var gym = provider.GetRequiredService<IOptions<GymOptions>>().Value;
            return new GymCalendar(TimeZoneInfo.FindSystemTimeZoneById(gym.TimeZone));
        });
        services.AddSingleton<IGetGymDate, GetGymDateHandler>();
        return services;
    }
}

internal sealed class GymOptions
{
    public string TimeZone { get; set; } = "";
}
