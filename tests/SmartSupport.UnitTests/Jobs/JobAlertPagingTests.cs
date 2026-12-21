using System.Net;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Polly;
using Polly.Timeout;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;
using SmartSupport.Infrastructure;
using SmartSupport.Infrastructure.Jobs;
using SmartSupport.Infrastructure.Persistence;

namespace SmartSupport.UnitTests.Jobs;

/// <summary>Rotinas sugeridas, páginas extras nas rotinas e novas tentativas nas fontes.</summary>
public class JobAlertPagingTests
{
    private const string Owner = "user-1";
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Fonte falsa que devolve vagas diferentes em cada página.</summary>
    private sealed class PagedProvider(JobSource source) : IJobSearchProvider
    {
        public List<int> Pages { get; } = [];
        public JobSource Source => source;
        public bool IsConfigured => true;

        public Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct)
        {
            Pages.Add(query.Page);
            IReadOnlyList<JobSearchResult> items =
            [
                new(source, $"{source}-{query.Page}", $"Desenvolvedor .NET {source} p{query.Page}", $"Empresa {source} {query.Page}",
                    "Goiânia, GO", false, null, $"https://example.com/{source}/{query.Page}", "Vaga .NET", Now.AddDays(-1))
            ];
            return Task.FromResult(items);
        }
    }

    private static (JobAlertService Alerts, PagedProvider GitHub, PagedProvider Jooble) Build(JobAlertOptions options)
    {
        var db = new SupportDbContext(new DbContextOptionsBuilder<SupportDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var github = new PagedProvider(JobSource.GitHub);
        var jooble = new PagedProvider(JobSource.Jooble);
        var clock = new FixedClock();
        var tracker = new JobTrackerService(new EfJobTrackerRepository(db), [github, jooble], Substitute.For<IResumeAnalyzer>(),
            clock, NullLogger<JobTrackerService>.Instance);
        var alerts = new JobAlertService(new EfJobAlertRepository(db), tracker, options, clock, NullLogger<JobAlertService>.Instance);
        return (alerts, github, jooble);
    }

    [Fact]
    public async Task Run_reads_extra_pages_only_in_the_configured_sources()
    {
        var (alerts, github, jooble) = Build(new JobAlertOptions { ExtraPages = 2 });
        var alert = (await alerts.CreateAsync(Owner, new JobAlertRequest(null, ".NET", null, null, null, null, null, null), default)).Value!;

        var run = await alerts.RunNowAsync(Owner, alert.Id, default);

        jooble.Pages.Should().Equal(1, 2, 3);
        github.Pages.Should().Equal(1);
        run.Value!.NewMatches.Should().Be(4);
    }

    [Fact]
    public async Task Extra_pages_respect_the_sources_chosen_in_the_alert()
    {
        var (alerts, github, jooble) = Build(new JobAlertOptions());
        var alert = (await alerts.CreateAsync(Owner,
            new JobAlertRequest(null, ".NET", null, null, null, null, null, [JobSource.GitHub]), default)).Value!;

        await alerts.RunNowAsync(Owner, alert.Id, default);

        github.Pages.Should().Equal(1);
        jooble.Pages.Should().BeEmpty();
    }

    [Fact]
    public async Task Presets_include_the_new_suggestions_and_skip_existing_ones()
    {
        var (alerts, _, _) = Build(new JobAlertOptions());
        await alerts.CreateAsync(Owner, new JobAlertRequest(null, ".NET", null, null, null, null, null, null), default);

        var created = await alerts.CreatePresetsAsync(Owner, default);

        created.Select(a => a.Keywords).Should().BeEquivalentTo(["Angular", "Forward Deployed Engineer", "OutSystems", "Python", "Engenheiro de IA"]);
        (await alerts.CreatePresetsAsync(Owner, default)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.BadGateway, true)]
    [InlineData(HttpStatusCode.RequestTimeout, true)]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    [InlineData(HttpStatusCode.Unauthorized, false)]
    [InlineData(HttpStatusCode.OK, false)]
    public void Retries_server_errors_but_not_quota_or_auth(HttpStatusCode status, bool retry)
    {
        using var response = new HttpResponseMessage(status);
        DependencyInjection.IsTransient(Outcome.FromResult(response)).Should().Be(retry);
    }

    [Fact]
    public void Retries_network_failures_and_timeouts()
    {
        DependencyInjection.IsTransient(Outcome.FromException<HttpResponseMessage>(new HttpRequestException("reset"))).Should().BeTrue();
        DependencyInjection.IsTransient(Outcome.FromException<HttpResponseMessage>(new TimeoutRejectedException())).Should().BeTrue();
    }
}
