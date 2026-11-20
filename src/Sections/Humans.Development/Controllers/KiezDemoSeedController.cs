using Humans.Base.Authorization;
using Humans.Base.Controllers;
using Humans.Development.Services;
using Humans.Users.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Humans.Development.Controllers;

/// <summary>
/// Kiez Burn fork only. Unlike <see cref="DevSeedController"/> this works in Production, because the Kiez Burn
/// preview runs as Production: the gate is <c>DemoSeed:Enabled</c> plus the full Admin role.
/// </summary>
[Authorize(Policy = PolicyNames.AdminOnly)]
[Route("demo/seed")]
internal sealed class KiezDemoSeedController(
    IConfiguration configuration,
    IServiceScopeFactory scopeFactory,
    IHostApplicationLifetime lifetime,
    IUserService userService,
    ILogger<KiezDemoSeedController> logger) : HumansControllerBase(userService)
{
    [HttpGet("")]
    public IActionResult Index()
    {
        if (!IsEnabled())
            return NotFound();

        return View(KiezDemoSeedRun.Current);
    }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Seed(CancellationToken cancellationToken)
    {
        if (!IsEnabled())
            return NotFound();

        var (errorResult, user) = await RequireCurrentUserAsync(cancellationToken);
        if (errorResult is not null)
            return errorResult;

        if (!KiezDemoSeedRun.TryStart())
        {
            SetInfo("A demo seed is already running.");
            return RedirectToAction(nameof(Index));
        }

        // A few thousand service calls: too long for one request, so it runs in its own scope and the page polls.
        var actorUserId = user.Id;
        _ = Task.Run(() => RunAsync(actorUserId), CancellationToken.None);

        return RedirectToAction(nameof(Index));
    }

    /// <summary>Well inside what a browser and the proxy in front of the app will wait for one response.</summary>
    private static readonly TimeSpan UndoTimeBudget = TimeSpan.FromSeconds(25);

    [HttpPost("undo")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Undo(CancellationToken cancellationToken)
    {
        if (!IsEnabled())
            return NotFound();

        var (errorResult, user) = await RequireCurrentUserAsync(cancellationToken);
        if (errorResult is not null)
            return errorResult;

        if (!KiezDemoSeedRun.TryStart())
        {
            SetInfo("A demo seed is already running.");
            return RedirectToAction(nameof(Index));
        }

        // In the request, unlike the seed: the deletes check the signed-in user is an Admin. Not on the request's own
        // token: a browser that gives up waiting must not stop a human half-removed.
        try
        {
            var seeder = HttpContext.RequestServices.GetRequiredService<KiezDemoSeeder>();
            var result = await seeder.UnseedAsync(user.Id, UndoTimeBudget, lifetime.ApplicationStopping);
            KiezDemoSeedRun.Finish(result.Message, result.MoreToDo);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Kiez demo unseed failed");
            KiezDemoSeedRun.Finish($"Removing demo data failed part-way: {ex.Message} Run it again to finish.");
        }

        return RedirectToAction(nameof(Index));
    }

    private async Task RunAsync(Guid actorUserId)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var seeder = scope.ServiceProvider.GetRequiredService<KiezDemoSeeder>();
            var message = await seeder.SeedAsync(
                actorUserId, KiezDemoSeedRun.Report, lifetime.ApplicationStopping);
            KiezDemoSeedRun.Finish(message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Kiez demo seed failed");
            KiezDemoSeedRun.Finish($"Seeding failed: {ex.Message}");
        }
    }

    private bool IsEnabled() => configuration.GetValue("DemoSeed:Enabled", false);
}

/// <summary><paramref name="UndoMoreToDo"/>: the last undo pass ran out of time, and the page should ask again.</summary>
internal sealed record KiezDemoSeedState(bool Running, string? Message, bool UndoMoreToDo = false);

/// <summary>One run per process: this app is a single machine.</summary>
internal static class KiezDemoSeedRun
{
    private static readonly Lock Gate = new();
    private static KiezDemoSeedState _current = new(Running: false, Message: null);

    public static KiezDemoSeedState Current
    {
        get
        {
            lock (Gate)
                return _current;
        }
    }

    public static bool TryStart()
    {
        lock (Gate)
        {
            if (_current.Running)
                return false;

            _current = new KiezDemoSeedState(Running: true, "Starting…");
            return true;
        }
    }

    public static void Report(string message)
    {
        lock (Gate)
            _current = new KiezDemoSeedState(Running: true, message);
    }

    public static void Finish(string message, bool undoMoreToDo = false)
    {
        lock (Gate)
            _current = new KiezDemoSeedState(Running: false, message, undoMoreToDo);
    }
}
