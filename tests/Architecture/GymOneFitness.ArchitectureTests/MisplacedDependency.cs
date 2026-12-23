using Microsoft.Extensions.Configuration;

namespace FacilitiesImplementation.Domain;

// Loaded only by the negative test. A module type outside its root namespace must not escape architecture rules.
internal sealed class MisplacedDependency(IConfiguration configuration)
{
    public string? Setting => configuration["Gym:TimeZone"];
}
