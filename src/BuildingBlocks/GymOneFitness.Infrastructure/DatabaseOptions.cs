using Npgsql;

namespace GymOneFitness.Infrastructure;

internal sealed class DatabaseOptions
{
    public string? ConnectionString { get; set; }

    public bool IsValid()
    {
        // A host without its store can still answer liveness probes during provisioning.
        if (ConnectionString is null)
        {
            return true;
        }

        try
        {
            var settings = new NpgsqlConnectionStringBuilder(ConnectionString);
            return !string.IsNullOrWhiteSpace(settings.Host) && !string.IsNullOrWhiteSpace(settings.Database);
        }
        catch (ArgumentException)
        {
            // The parser's exception may include configuration values.
            return false;
        }
    }
}
