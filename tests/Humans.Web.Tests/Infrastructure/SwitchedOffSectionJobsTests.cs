using AwesomeAssertions;
using Humans.Base.Attributes;
using Humans.Base.Interfaces;
using Humans.Web.Extensions;

namespace Humans.Web.Tests.Infrastructure;

public sealed class SwitchedOffSectionJobsTests
{
    // A type in this test assembly belongs to the section "Web.Tests".
    private static readonly string ThisSection = SectionSwitchboard.SectionNameOf(typeof(SectionJob));
    private static readonly string ThisPart = $"{ThisSection}/{PartJob.Part}";

    private static readonly RecurringJobExtensions.ScheduledJob[] Jobs =
    [
        RecurringJobExtensions.ToScheduledJob(new RecurringJobDescriptor("section-job", typeof(SectionJob), "0 5 * * *")),
        RecurringJobExtensions.ToScheduledJob(new RecurringJobDescriptor("part-job", typeof(PartJob), "0 5 * * *")),
        RecurringJobExtensions.ToScheduledJob(new RecurringJobDescriptor("retention-job", typeof(RetentionJob), "0 5 * * *")),
        RecurringJobExtensions.ToScheduledJob(new RecurringJobDescriptor("configured-off", typeof(SectionJob), "")),
    ];

    [HumansFact]
    public void Changed_TogglesJobsWithTheirSectionsSwitch()
    {
        var none = Set();
        var off = Set(ThisSection);

        Ids(SwitchedOffSectionJobs.Changed(Jobs, none, off)).Should().Equal(("section-job", true), ("part-job", true));
        Ids(SwitchedOffSectionJobs.Changed(Jobs, off, none)).Should().Equal(("section-job", false), ("part-job", false));
        SwitchedOffSectionJobs.Changed(Jobs, off, Set(ThisSection, "Surveys")).Should().BeEmpty();
    }

    [HumansFact]
    public void Changed_PartSwitch_PausesOnlyThatPartsJobs()
    {
        Ids(SwitchedOffSectionJobs.Changed(Jobs, Set(), Set(ThisPart))).Should().Equal(("part-job", true));
    }

    private static IEnumerable<(string, bool)> Ids(
        IEnumerable<(RecurringJobExtensions.ScheduledJob Job, bool SwitchedOff)> changed) =>
        changed.Select(c => (c.Job.Id, c.SwitchedOff));

    private static HashSet<string> Set(params string[] names) => names.ToHashSet(StringComparer.OrdinalIgnoreCase);

    public sealed class SectionJob
    {
        public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [SectionPart(Part)]
    public sealed class PartJob
    {
        public const string Part = "Reports";

        public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [StaysOnWhenSectionIsOff]
    public sealed class RetentionJob
    {
        public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
