using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SmartSupport.AI.Jobs;
using SmartSupport.Application.Abstractions;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;
using SmartSupport.Infrastructure.Jobs;

namespace SmartSupport.UnitTests.Jobs;

public class JobApplicationTests
{
    private static JobOpportunity Job() =>
        JobOpportunity.Create("u1", "Dev .NET", "ACME", null, true, null, "https://acme.com", "C# e Azure",
            JobSource.Manual, null, null).Value!;

    [Fact]
    public void Create_AsApplied_SetsAppliedAt_AndRecordsHistory()
    {
        var app = JobApplication.Create("u1", Job(), ApplicationStatus.Applied, null, null, null);

        app.AppliedAt.Should().NotBeNull();
        app.Events.Should().ContainSingle(e => e.Type == ApplicationEventType.Created && e.ToStatus == ApplicationStatus.Applied);
    }

    [Fact]
    public void ChangeStatus_ToClosed_ClearsNextStep_AndKeepsHistory()
    {
        var app = JobApplication.Create("u1", Job(), ApplicationStatus.Saved, null, null, null);
        app.AppliedAt.Should().BeNull();
        app.Update(null, null, "Entrevista", DateTimeOffset.UtcNow.AddDays(2), null);

        app.ChangeStatus(ApplicationStatus.Interview, "marcada");
        app.ChangeStatus(ApplicationStatus.Rejected, null);

        app.AppliedAt.Should().NotBeNull();
        app.NextStep.Should().BeNull();
        app.Events.Where(e => e.Type == ApplicationEventType.StatusChanged).Select(e => e.ToStatus)
            .Should().Equal(ApplicationStatus.Interview, ApplicationStatus.Rejected);
    }

    [Fact]
    public void ChangeStatus_SameStatusWithNote_AddsNoteOnly()
    {
        var app = JobApplication.Create("u1", Job(), ApplicationStatus.Applied, null, null, null);

        app.ChangeStatus(ApplicationStatus.Applied, "mandei mensagem ao recrutador");

        app.Events.Should().Contain(e => e.Type == ApplicationEventType.Note);
        app.Events.Should().NotContain(e => e.Type == ApplicationEventType.StatusChanged);
    }

    [Theory]
    [InlineData("", "ACME", "https://x.com")]
    [InlineData("Dev", "", "https://x.com")]
    [InlineData("Dev", "ACME", "javascript:alert(1)")]
    public void JobOpportunity_Create_Validates(string title, string company, string url) =>
        JobOpportunity.Create("u1", title, company, null, false, null, url, null, JobSource.Manual, null, null)
            .IsSuccess.Should().BeFalse();

    [Fact]
    public void Resume_Create_RequiresContent() =>
        Resume.Create("u1", "CV", " ", null).IsSuccess.Should().BeFalse();
}

public class JobTrackerServiceTests
{
    private readonly IJobTrackerRepository _repo = Substitute.For<IJobTrackerRepository>();
    private readonly IResumeAnalyzer _analyzer = Substitute.For<IResumeAnalyzer>();
    private readonly CancellationToken _ct = CancellationToken.None;

    private JobTrackerService Service(params IJobSearchProvider[] providers) =>
        new(_repo, providers, _analyzer, TimeProvider.System, NullLogger<JobTrackerService>.Instance);

    [Fact]
    public async Task CreateApplication_WithSameExternalJob_IsRejected()
    {
        var job = JobOpportunity.Create("u1", "Dev", "ACME", null, false, null, null, null, JobSource.Adzuna, "42", null).Value!;
        _repo.FindJobAsync("u1", JobSource.Adzuna, "42", _ct).Returns(job);
        _repo.FindApplicationByJobAsync("u1", job.Id, _ct).Returns(JobApplication.Create("u1", job, ApplicationStatus.Applied, null, null, null));

        var result = await Service().CreateApplicationAsync("u1",
            new CreateApplicationRequest(new JobInput("Dev", "ACME", null, false, null, null, null, JobSource.Adzuna, "42")), _ct);

        result.IsSuccess.Should().BeFalse();
        await _repo.DidNotReceive().AddApplicationAsync(Arg.Any<JobApplication>(), _ct);
    }

    [Fact]
    public async Task Analyze_WithoutResume_ReturnsValidationError()
    {
        var job = JobOpportunity.Create("u1", "Dev", "ACME", null, false, null, null, "C#", JobSource.Manual, null, null).Value!;
        var app = JobApplication.Create("u1", job, ApplicationStatus.Applied, null, null, null);
        _repo.GetApplicationAsync("u1", app.Id, _ct).Returns(app);

        var result = await Service().AnalyzeAsync("u1", app.Id, null, _ct);

        result.Error.Code.Should().Be("validation");
        await _analyzer.DidNotReceive().AnalyzeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), _ct);
    }

    [Fact]
    public async Task Search_WhenOneSourceFails_StillReturnsTheOthers()
    {
        var ok = Substitute.For<IJobSearchProvider>();
        ok.Source.Returns(JobSource.Remotive);
        ok.IsConfigured.Returns(true);
        ok.SearchAsync(Arg.Any<JobSearchQuery>(), _ct).Returns([
            new JobSearchResult(JobSource.Remotive, "1", "Dev", "ACME", "Remoto", true, null, "https://r.com/1", "C#", DateTimeOffset.UtcNow)
        ]);
        var broken = Substitute.For<IJobSearchProvider>();
        broken.Source.Returns(JobSource.Jooble);
        broken.IsConfigured.Returns(true);
        broken.SearchAsync(Arg.Any<JobSearchQuery>(), _ct).Returns<IReadOnlyList<JobSearchResult>>(_ => throw new HttpRequestException("down"));
        _repo.SavedExternalIdsAsync("u1", JobSource.Remotive, Arg.Any<IReadOnlyCollection<string>>(), _ct).Returns([]);

        var result = await Service(ok, broken).SearchAsync("u1", new JobSearchQuery("dev", null, false), _ct);

        result.Value!.Results.Should().ContainSingle();
        result.Value.Sources.Should().Contain(s => s.Source == JobSource.Jooble && s.Error != null);
    }

    [Fact]
    public void Tips_FlagLowResponseRate_AndStaleApplications()
    {
        var job = JobOpportunity.Create("u1", "Dev", "ACME", null, false, null, null, null, JobSource.Manual, null, null).Value!;
        var sent = Enumerable.Range(0, 10).Select(_ => JobApplication.Create("u1", job, ApplicationStatus.Applied, null, null, null)).ToList();

        var tips = JobTrackerService.BuildTips(sent, sent, resumeCount: 1, responseRate: 0.05, interviewed: 0,
            appliedLast7Days: 10, avgScore: null, staleCount: 3);

        tips.Should().Contain(t => t.Contains("taxa de resposta"));
        tips.Should().Contain(t => t.Contains("3 candidatura(s)"));
        tips.Should().Contain(t => t.Contains("qual currículo"));
    }
}

public class KeywordResumeAnalyzerTests
{
    [Fact]
    public async Task Analyze_FindsMissingSkills_WithoutDoubleCounting()
    {
        var analysis = await new KeywordResumeAnalyzer().AnalyzeAsync(
            "Desenvolvedor C# e .NET com SQL Server.",
            "Desenvolvedor .NET",
            "Requisitos: C#, .NET, PostgreSQL, Azure e Kubernetes. Inglês intermediário.",
            CancellationToken.None);

        analysis.Strengths.Should().Contain(["c#", ".net"]);
        analysis.MissingKeywords.Should().Contain(["postgresql", "azure", "kubernetes"]);
        analysis.MissingKeywords.Should().NotContain("postgres");
        analysis.MatchScore.Should().BeInRange(1, 60);
        analysis.Mode.Should().Be("keywords");
    }

    [Fact]
    public async Task Analyze_IgnoresAccents()
    {
        var analysis = await new KeywordResumeAnalyzer().AnalyzeAsync(
            "Inglês avançado, Azure e Docker", "Dev", "Precisa de ingles, azure e docker", CancellationToken.None);

        analysis.MissingKeywords.Should().BeEmpty();
        analysis.MatchScore.Should().Be(100);
    }
}

public class JobSearchProviderTests
{
    private static HttpClient Client(string json) => new(new StubHandler(json));
    private static IOptions<JobSearchOptions> Options(Action<JobSearchOptions>? configure = null)
    {
        var o = new JobSearchOptions { AdzunaAppId = "id", AdzunaAppKey = "key" };
        configure?.Invoke(o);
        return Microsoft.Extensions.Options.Options.Create(o);
    }

    private static ICacheStore EmptyCache()
    {
        var cache = Substitute.For<ICacheStore>();
        cache.GetAsync<List<JobSearchResult>>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((List<JobSearchResult>?)null);
        return cache;
    }

    [Fact]
    public async Task Adzuna_MapsResults_AndBuildsBrazilianUrl()
    {
        var handler = new StubHandler("""
            {"results":[{"id":"9","title":"Dev <strong>.NET</strong>","description":"Vaga remota C#","created":"2026-12-15T10:00:00Z",
              "redirect_url":"https://adzuna.com.br/9","salary_min":8000,"salary_max":12000,
              "company":{"display_name":"ACME"},"location":{"display_name":"São Paulo"}}]}
            """, "application/json; charset=utf8"); // a Adzuna manda "utf8" sem hífen
        var provider = new AdzunaJobSearchProvider(new HttpClient(handler), EmptyCache(), Options());

        var results = await provider.SearchAsync(new JobSearchQuery("dev .net", "São Paulo", false), CancellationToken.None);

        handler.LastUri!.AbsolutePath.Should().Be("/v1/api/jobs/br/search/1");
        handler.LastUri.Query.Should().Contain("what=dev%20.net").And.Contain("where=S%C3%A3o%20Paulo");
        var job = results.Should().ContainSingle().Subject;
        job.Title.Should().Be("Dev .NET");
        job.Company.Should().Be("ACME");
        job.IsRemote.Should().BeTrue();
        job.Salary.Should().Be("8.000 a 12.000");
    }

    [Fact]
    public void Adzuna_WithoutKeys_IsNotConfigured() =>
        new AdzunaJobSearchProvider(new HttpClient(), EmptyCache(), Options(o => o.AdzunaAppKey = null)).IsConfigured.Should().BeFalse();

    [Fact]
    public async Task Remotive_MapsResults_AsRemote()
    {
        var provider = new RemotiveJobSearchProvider(Client("""
            {"job-count":1,"jobs":[{"id":77,"url":"https://remotive.com/77","title":"Backend Engineer","company_name":"Globex",
              "publication_date":"2026-12-14T08:00:00","candidate_required_location":"Worldwide","salary":"$60k","description":"<p>C# &amp; Azure</p>"}]}
            """), EmptyCache(), Options());

        var results = await provider.SearchAsync(new JobSearchQuery("backend", null, true), CancellationToken.None);

        var job = results.Should().ContainSingle().Subject;
        job.ExternalId.Should().Be("77");
        job.IsRemote.Should().BeTrue();
        job.Description.Should().Be("C# & Azure");
    }

    [Fact]
    public async Task Arbeitnow_FiltersByKeywordsLocally()
    {
        var provider = new ArbeitnowJobSearchProvider(Client("""
            {"data":[
              {"slug":"a","company_name":"X","title":"Senior .NET Developer","description":"C#","remote":true,"url":"https://arbeitnow.com/a","location":"Berlin","created_at":1765800000},
              {"slug":"b","company_name":"Y","title":"Marketing Manager","description":"SEO","remote":false,"url":"https://arbeitnow.com/b","location":"Munich","created_at":1765800000}
            ]}
            """), EmptyCache(), Options());

        var results = await provider.SearchAsync(new JobSearchQuery(".net developer", null, false), CancellationToken.None);

        results.Should().ContainSingle(r => r.ExternalId == "a");
    }

    private sealed class StubHandler(string json, string? contentType = null) : HttpMessageHandler
    {
        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = Content()
            });
        }

        private HttpContent Content()
        {
            var content = new StringContent(json, Encoding.UTF8, "application/json");
            if (contentType is not null)
            {
                content.Headers.Remove("Content-Type");
                content.Headers.TryAddWithoutValidation("Content-Type", contentType);
            }
            return content;
        }
    }
}
