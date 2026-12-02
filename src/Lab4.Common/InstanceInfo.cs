namespace Lab4.Common;

/// <summary>
/// Identifies the running instance (container). The load balancer spreads requests
/// round-robin across instances; every response carries this id in the
/// X-Instance-Id header, so the rotation is visible from the client.
/// </summary>
public static class InstanceInfo
{
    public static string Id { get; } =
        Environment.GetEnvironmentVariable("INSTANCE_ID")
        ?? $"{Environment.MachineName}-{Guid.NewGuid().ToString("N")[..6]}";

    public static DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
}
