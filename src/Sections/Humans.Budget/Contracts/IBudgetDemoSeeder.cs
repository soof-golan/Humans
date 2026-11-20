namespace Humans.Budget.Contracts;

/// <summary>
/// For Development's <c>/dev/seed/budget</c> only. One method on purpose: exposing the section's write methods to serve
/// a dev button is what the Contracts rule forbids.
/// </summary>
public interface IBudgetDemoSeeder
{
    /// <summary>Returns the operator-facing success message.</summary>
    Task<string> SeedAsync(Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Archives the demo budget years and permanently deletes the demo teams, which requires the current user to hold
    /// the full Admin role. Budget years are never hard-deleted, so a later <see cref="SeedAsync"/> finds the archived
    /// year and skips. Returns the operator-facing message.
    /// </summary>
    Task<string> UnseedAsync(Guid actorUserId, CancellationToken cancellationToken = default);
}
