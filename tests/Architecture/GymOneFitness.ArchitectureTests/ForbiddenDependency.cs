using Microsoft.AspNetCore.Http;

namespace GymOneFitness.ArchitectureTests.Fixture.Domain;

// Loaded only by the negative test. A domain must never require an HTTP request.
internal sealed class ForbiddenDependency(HttpContext context)
{
    public string RequestId => context.TraceIdentifier;
}
