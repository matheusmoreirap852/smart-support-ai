using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;
using SmartSupport.Infrastructure.Jobs;
using SmartSupport.Infrastructure.Persistence;

namespace SmartSupport.UnitTests.Jobs;

public class JobAlertTests
{
    private const string Owner = "user-1";

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeProvider : IJobSearchProvider
    {
        public List<JobSearchResult> Results { get; } = [];
        public List<JobSearchQuery> Queries { get; } = [];
        public JobSource Source => JobSource.GitHub;
        public bool IsConfigured => true;

        public Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct)
        {
            Queries.Add(query);
            return Task.FromResult<IReadOnlyList<JobSearchResult>>(Results.ToList());
        }
    }

    private static JobSearchResult Result(string id, string title, string company, DateTimeOffset published) =>
        new(JobSource.GitHub, id, title, company, "Remoto", true, null, $"https://github.com/backend-br/vagas/issues/{id}",
            "Vaga remota para C# e .NET", published);

    private static (JobAlertService Alerts, JobTrackerService Tracker, FakeProvider Provider, FixedClock Clock, SupportDbContext Db) Build(
        DateTimeOffset? now = null, JobAlertOptions? options = null)
    {
        var db = new SupportDbContext(new DbContextOptionsBuilder<SupportDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var clock = new FixedClock(now ?? new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero));
        var provider = new FakeProvider();
        var tracker = new JobTrackerService(new EfJobTrackerRepository(db), [provider], Substitute.For<IResumeAnalyzer>(),
            clock, NullLogger<JobTrackerService>.Instance);
        var alerts = new JobAlertService(new EfJobAlertRepository(db), tracker, options ?? new JobAlertOptions(), clock,
            NullLogger<JobAlertService>.Instance);
        return (alerts, tracker, provider, clock, db);
    }

    [Fact]
    public async Task Run_saves_only_jobs_that_did_not_appear_before()
    {
        var (alerts, _, provider, clock, _) = Build();
        var now = clock.Now;
        provider.Results.Add(Result("1", "Desenvolvedor .NET Pleno", "Acme", now.AddDays(-1)));
        provider.Results.Add(Result("2", "Dev Angular", "Beta", now.AddDays(-2)));
        var alert = (await alerts.CreateAsync(Owner, new JobAlertRequest(null, ".NET", null, null, null, null, null, null), default)).Value!;

        var first = await alerts.RunNowAsync(Owner, alert.Id, default);
        first.Value!.NewMatches.Should().Be(2);
        provider.Queries[0].PostedWithinDays.Should().Be(JobAlertService.FirstRunDays);

        // mesma vaga em outra fonte/id (mesmo título e empresa) não volta como nova
        provider.Results.Add(Result("99", "Desenvolvedor .NET Pleno", "ACME", now));
        provider.Results.Add(Result("3", "Desenvolvedor C# Sênior", "Gama", now));
        var second = await alerts.RunNowAsync(Owner, alert.Id, default);
        second.Value!.NewMatches.Should().Be(1);
        provider.Queries[1].PostedWithinDays.Should().Be(JobAlertService.NextRunsDays);

        var matches = await alerts.ListMatchesAsync(Owner, AlertMatchStatus.New, null, default);
        matches.Select(m => m.ExternalId).Should().BeEquivalentTo(["1", "2", "3"]);
        (await alerts.ListAsync(Owner, default)).Single().NewCount.Should().Be(3);
    }

    [Fact]
    public async Task Jobs_already_saved_in_applications_are_not_new()
    {
        var (alerts, tracker, provider, clock, _) = Build();
        var job = Result("1", "Desenvolvedor .NET", "Acme", clock.Now);
        provider.Results.Add(job);
        await tracker.CreateApplicationAsync(Owner, new CreateApplicationRequest(
            new JobInput(job.Title, job.Company, job.Location, true, null, job.Url, job.Description, job.Source, job.ExternalId, job.PublishedAt),
            ApplicationStatus.Applied, null, null, null), default);
        var alert = (await alerts.CreateAsync(Owner, new JobAlertRequest("x", ".NET", null, null, null, null, null, null), default)).Value!;

        (await alerts.RunNowAsync(Owner, alert.Id, default)).Value!.NewMatches.Should().Be(0);
    }

    [Fact]
    public async Task Dismissed_and_seen_matches_leave_the_new_list()
    {
        var (alerts, _, provider, clock, _) = Build();
        provider.Results.Add(Result("1", "Dev .NET", "Acme", clock.Now));
        provider.Results.Add(Result("2", "Dev Angular", "Beta", clock.Now));
        var alert = (await alerts.CreateAsync(Owner, new JobAlertRequest("x", "dev", null, null, null, null, null, null), default)).Value!;
        await alerts.RunNowAsync(Owner, alert.Id, default);
        var all = await alerts.ListMatchesAsync(Owner, null, null, default);

        await alerts.SetMatchStatusAsync(Owner, all[0].Id, AlertMatchStatus.Dismissed, default);
        (await alerts.ListMatchesAsync(Owner, null, null, default)).Should().HaveCount(1);
        (await alerts.MarkAllSeenAsync(Owner, default)).Should().Be(1);
        (await alerts.ListMatchesAsync(Owner, AlertMatchStatus.New, null, default)).Should().BeEmpty();

        // outro usuário não enxerga nem altera
        (await alerts.SetMatchStatusAsync("other", all[1].Id, AlertMatchStatus.Saved, default)).IsSuccess.Should().BeFalse();
    }

    [Fact]
    public async Task Presets_create_dotnet_and_angular_once()
    {
        var (alerts, _, _, _, _) = Build();
        (await alerts.CreatePresetsAsync(Owner, default)).Select(a => a.Keywords).Should().BeEquivalentTo([".NET", "Angular"]);
        (await alerts.CreatePresetsAsync(Owner, default)).Should().BeEmpty();
        (await alerts.ListAsync(Owner, default)).Should().HaveCount(2);
    }

    [Theory]
    [InlineData(10, "2026-12-15T11:00:00+00:00")] // 07h em Brasília: ainda vale o agendamento de ontem
    [InlineData(12, "2026-12-16T11:00:00+00:00")] // 09h em Brasília: já passou das 8h de hoje
    public void Last_scheduled_uses_8am_in_Sao_Paulo(int utcHour, string expected)
    {
        var (alerts, _, _, _, _) = Build();
        var scheduled = alerts.LastScheduled(new DateTimeOffset(2026, 12, 16, utcHour, 0, 0, TimeSpan.Zero));
        scheduled.Should().Be(DateTimeOffset.Parse(expected));
        scheduled.Offset.Should().Be(TimeSpan.Zero); // o Npgsql recusa offset diferente de zero
        alerts.NextRun(scheduled).Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public async Task Run_due_runs_enabled_alerts_once_per_day()
    {
        var (alerts, _, provider, clock, _) = Build();
        provider.Results.Add(Result("1", "Dev .NET", "Acme", clock.Now));
        await alerts.CreateAsync(Owner, new JobAlertRequest("on", ".NET", null, null, null, null, null, null), default);
        await alerts.CreateAsync(Owner, new JobAlertRequest("off", "Angular", null, null, null, null, null, null, Enabled: false), default);

        (await alerts.RunDueAsync(default)).Should().Be(1);
        (await alerts.RunDueAsync(default)).Should().Be(0);

        clock.Now = clock.Now.AddDays(1);
        (await alerts.RunDueAsync(default)).Should().Be(1);
    }

    [Fact]
    public void Alert_requires_keywords_and_ignores_manual_source()
    {
        var now = DateTimeOffset.UtcNow;
        JobAlert.Create(Owner, "x", " ", null, null, null, null, null, null, true, now).IsSuccess.Should().BeFalse();
        var alert = JobAlert.Create(Owner, "", "Angular", null, Workplace.Unknown, null, null, null,
            [JobSource.Manual, JobSource.GitHub, JobSource.GitHub], true, now).Value!;
        alert.Name.Should().Be("Angular");
        alert.Workplace.Should().BeNull();
        alert.SourceList.Should().Equal(JobSource.GitHub);
    }
}

public class BrazilFilterTests
{
    private static JobSearchResult Job(JobSource source, string? location) =>
        new(source, "1", "Dev .NET", "Acme", location, true, null, "https://x.com/1", "C#", DateTimeOffset.UtcNow);

    [Theory]
    [InlineData(JobSource.Jooble, "Berlin", true)]            // fonte brasileira sempre serve
    [InlineData(JobSource.GitHub, null, true)]
    [InlineData(JobSource.Remotive, "Remoto (Worldwide)", true)]
    [InlineData(JobSource.Remotive, "Remoto (LATAM)", true)]
    [InlineData(JobSource.Remotive, "Remoto (Brazil)", true)]
    [InlineData(JobSource.Remotive, "Remoto", true)]           // sem país exigido
    [InlineData(JobSource.Remotive, "Remoto (USA Only)", false)]
    [InlineData(JobSource.Remotive, "Remoto (Europe, UK)", false)]
    [InlineData(JobSource.Arbeitnow, "Berlin", false)]
    [InlineData(JobSource.Arbeitnow, "Remote (Germany)", false)]
    public void Accepts_only_jobs_open_to_Brazil(JobSource source, string? location, bool expected) =>
        JobClassifier.AcceptsBrazil(Job(source, location)).Should().Be(expected);

    [Fact]
    public void Matches_drops_foreign_jobs_unless_international_is_asked()
    {
        var usOnly = Job(JobSource.Remotive, "Remoto (USA Only)");
        JobTrackerService.Matches(usOnly, new JobSearchQuery(".NET", null, false), DateTimeOffset.UtcNow).Should().BeFalse();
        JobTrackerService.Matches(usOnly, new JobSearchQuery(".NET", null, false, IncludeInternational: true), DateTimeOffset.UtcNow)
            .Should().BeTrue();
    }
}
