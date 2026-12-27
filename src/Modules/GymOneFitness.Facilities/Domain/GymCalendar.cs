namespace GymOneFitness.Facilities.Domain;

internal sealed class GymCalendar(TimeZoneInfo timeZone)
{
    public DateOnly DateAt(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, timeZone).DateTime);
}
