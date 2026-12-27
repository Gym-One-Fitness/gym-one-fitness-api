using GymOneFitness.Facilities.Contracts;
using GymOneFitness.Facilities.Domain;

namespace GymOneFitness.Facilities.Features.GetGymDate;

internal sealed class GetGymDateHandler(GymCalendar calendar, TimeProvider clock) : IGetGymDate
{
    public DateOnly Handle() => calendar.DateAt(clock.GetUtcNow());
}
