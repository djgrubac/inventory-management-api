namespace Inventory_Management.Application.IntegrationTests.Testing;

// A clock that always says the same time, so tests can assert timestamps.
public class FixedTimeProvider : TimeProvider
{
    private readonly DateTimeOffset _now;

    public FixedTimeProvider(DateTimeOffset now) => _now = now;

    public override DateTimeOffset GetUtcNow() => _now;
}
