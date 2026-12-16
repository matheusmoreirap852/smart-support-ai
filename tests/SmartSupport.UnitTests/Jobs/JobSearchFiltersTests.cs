using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SmartSupport.Application.Abstractions;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;
using SmartSupport.Infrastructure.Jobs;

namespace SmartSupport.UnitTests.Jobs;

public class JobClassifierTests
{
    private static JobSearchResult Job(string title, string description = "", IReadOnlyList<string>? tags = null, string? location = null) =>
        new(JobSource.GitHub, "1", title, "ACME", location, false, null, "https://x.com", description, null, Tags: tags);

    [Theory]
    [InlineData("Desenvolvedor .NET Sênior", Seniority.Senior)]
    [InlineData("Dev Backend Pleno", Seniority.Mid)]
    [InlineData("Desenvolvedor Jr. C#", Seniority.Junior)]
    [InlineData("Estágio em Desenvolvimento", Seniority.Intern)]
    [InlineData("Tech Lead .NET", Seniority.Lead)]
    public void DetectsSeniorityFromTitle(string title, Seniority expected) =>
        JobClassifier.Enrich(Job(title)).Seniority.Should().Be(expected);

    [Fact]
    public void UsesLabels_ForWorkplaceAndContract()
    {
        var job = JobClassifier.Enrich(Job("Desenvolvedor .NET", tags: ["PJ", "Remoto", ".NET"]));

        job.Workplace.Should().Be(Workplace.Remote);
        job.IsRemote.Should().BeTrue();
        job.Contract.Should().Be(ContractType.Pj);
    }

    [Fact]
    public void HybridWinsOverRemote_AndContractComesFromDescription()
    {
        var job = JobClassifier.Enrich(Job("Dev Full Stack", "Modelo híbrido (2x por semana), contratação CLT.", location: "São Paulo"));

        job.Workplace.Should().Be(Workplace.Hybrid);
        job.Contract.Should().Be(ContractType.Clt);
    }

    [Fact]
    public void DoesNotGuessSeniorityFromDescription() =>
        JobClassifier.Enrich(Job("Desenvolvedor .NET", "Você vai trabalhar com pessoas sênior e júnior.")).Seniority.Should().BeNull();
}

public class JobSearchMatchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static JobSearchResult Job(Workplace workplace = Workplace.Unknown, Seniority? seniority = null,
        ContractType? contract = null, decimal? salary = null, int? daysAgo = null) =>
        new(JobSource.Jooble, "1", "Dev", "ACME", null, workplace == Workplace.Remote, null, "https://x.com", "",
            daysAgo is null ? null : Now.AddDays(-daysAgo.Value), workplace, seniority, contract, salary);

    private static JobSearchQuery Query(Workplace? workplace = null, Seniority? seniority = null, ContractType? contract = null,
        decimal? minSalary = null, int? days = null, bool remote = false) =>
        new("dev", null, remote, 1, workplace, seniority, contract, minSalary, days);

    [Fact]
    public void RemoteOnly_ExcludesUnknownAndOnsite()
    {
        JobTrackerService.Matches(Job(Workplace.Remote), Query(remote: true), Now).Should().BeTrue();
        JobTrackerService.Matches(Job(Workplace.Unknown), Query(remote: true), Now).Should().BeFalse();
        JobTrackerService.Matches(Job(Workplace.Hybrid), Query(Workplace.Onsite), Now).Should().BeFalse();
    }

    [Fact]
    public void SeniorityAndContract_RequireAMatch()
    {
        JobTrackerService.Matches(Job(seniority: Seniority.Senior, contract: ContractType.Pj), Query(seniority: Seniority.Senior, contract: ContractType.Pj), Now).Should().BeTrue();
        JobTrackerService.Matches(Job(seniority: Seniority.Mid), Query(seniority: Seniority.Senior), Now).Should().BeFalse();
        JobTrackerService.Matches(Job(), Query(contract: ContractType.Clt), Now).Should().BeFalse();
    }

    [Fact]
    public void SalaryAndDate_OnlyExcludeWhenTheJobInformsThem()
    {
        JobTrackerService.Matches(Job(salary: 5000), Query(minSalary: 8000), Now).Should().BeFalse();
        JobTrackerService.Matches(Job(salary: null), Query(minSalary: 8000), Now).Should().BeTrue();
        JobTrackerService.Matches(Job(daysAgo: 20), Query(days: 7), Now).Should().BeFalse();
        JobTrackerService.Matches(Job(daysAgo: 2), Query(days: 7), Now).Should().BeTrue();
    }
}

public class BrazilProvidersTests
{
    private static IOptions<JobSearchOptions> Options(Action<JobSearchOptions>? configure = null)
    {
        var o = new JobSearchOptions { JoobleApiKey = "jk", CareerjetApiKey = "ck", JSearchApiKey = "rk" };
        configure?.Invoke(o);
        return Microsoft.Extensions.Options.Options.Create(o);
    }

    private static ICacheStore EmptyCache()
    {
        var cache = Substitute.For<ICacheStore>();
        cache.GetAsync<List<JobSearchResult>>(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((List<JobSearchResult>?)null);
        return cache;
    }

    [Theory]
    [InlineData("[São Paulo/SP] Desenvolvedor .NET Sênior na Hause Tech", "Desenvolvedor .NET Sênior", "Hause Tech", "São Paulo/SP")]
    [InlineData("[Remoto] Back-end developer @ Strider", "Back-end developer", "Strider", "Remoto")]
    [InlineData("[Remoto] Full-stack Engineer (Net+React)", "Full-stack Engineer (Net+React)", "via backend-br", "Remoto")]
    public void GitHub_ParsesCommunityTitleFormat(string raw, string title, string company, string location)
    {
        var parsed = GitHubJobSearchProvider.ParseTitle(raw, "https://api.github.com/repos/backend-br/vagas");

        parsed.Should().Be((title, company, location));
    }

    [Fact]
    public async Task GitHub_SearchesCommunityRepos_AndKeepsLabels()
    {
        var handler = new StubHandler("""
            {"total_count":1,"items":[{"id":42,"title":"[Remoto] Desenvolvedor .NET Pleno na ACME","body":"## Requisitos\n- C#",
              "html_url":"https://github.com/backend-br/vagas/issues/1","repository_url":"https://api.github.com/repos/backend-br/vagas",
              "created_at":"2026-12-10T10:00:00Z","labels":[{"name":"CLT"},{"name":"Remoto"},{"name":"Pleno"}]}]}
            """);
        var provider = new GitHubJobSearchProvider(new HttpClient(handler), EmptyCache(), Options());

        var results = await provider.SearchAsync(new JobSearchQuery(".net", null, false, PostedWithinDays: 30), CancellationToken.None);

        var query = Uri.UnescapeDataString(handler.LastRequest!.RequestUri!.Query);
        query.Should().Contain("repo:backend-br/vagas").And.Contain("is:open").And.Contain("created:>=");
        var job = JobClassifier.Enrich(results.Should().ContainSingle().Subject);
        job.Company.Should().Be("ACME");
        job.Workplace.Should().Be(Workplace.Remote);
        job.Contract.Should().Be(ContractType.Clt);
        job.Seniority.Should().Be(Seniority.Mid);
    }

    [Fact]
    public async Task Jooble_PostsToBrazilianHost()
    {
        var handler = new StubHandler("""
            {"totalCount":1,"jobs":[{"id":"-123","title":"Desenvolvedor C#","location":"São Paulo, SP","snippet":"<b>C#</b> e Azure",
              "salary":"R$ 8.000","source":"gupy","type":"Efetivo","link":"https://br.jooble.org/desc/-123","company":"ACME","updated":"2026-12-15T00:00:00"}]}
            """);
        var provider = new JoobleJobSearchProvider(new HttpClient(handler), EmptyCache(), Options());

        var results = await provider.SearchAsync(new JobSearchQuery("c#", null, false), CancellationToken.None);

        handler.LastRequest!.Method.Should().Be(HttpMethod.Post);
        handler.LastRequest.RequestUri!.ToString().Should().Be("https://br.jooble.org/api/jk");
        handler.LastBody.Should().Contain("\"location\":\"Brasil\"");
        var job = results.Should().ContainSingle().Subject;
        job.Description.Should().Be("C# e Azure");
        job.Salary.Should().Be("R$ 8.000");
    }

    [Fact]
    public async Task Careerjet_SendsBasicAuth_UserIp_AndMonthlySalary()
    {
        var handler = new StubHandler("""
            {"type":"JOBS","hits":1,"jobs":[{"title":"Dev .NET","company":"ACME","date":"2026-12-14T10:00:00Z","description":"C#",
              "locations":"Rio de Janeiro","salary":"","salary_currency_code":"BRL","salary_min":120000,"salary_max":150000,"salary_type":"Y",
              "url":"https://www.careerjet.com.br/job/1"}]}
            """);
        var provider = new CareerjetJobSearchProvider(new HttpClient(handler), Options());

        var results = await provider.SearchAsync(
            new JobSearchQuery(".net", null, false, Contract: ContractType.Clt, ClientIp: "200.1.2.3", UserAgent: "UA"), CancellationToken.None);

        handler.LastRequest!.Headers.Authorization!.Scheme.Should().Be("Basic");
        handler.LastRequest.RequestUri!.Query.Should().Contain("user_ip=200.1.2.3").And.Contain("contract_type=p").And.Contain("locale_code=pt_BR");
        var job = results.Should().ContainSingle().Subject;
        job.SalaryMin.Should().Be(10000);
        job.Salary.Should().Be("R$ 120.000 a 150.000 / ano");
    }

    [Fact]
    public async Task JSearch_MapsGoogleJobsFields_AndFilters()
    {
        var handler = new StubHandler("""
            {"status":"OK","data":[{"job_id":"abc","job_title":"Desenvolvedor .NET","employer_name":"ACME","job_publisher":"LinkedIn",
              "job_employment_type":"CONTRACTOR","job_apply_link":"https://linkedin.com/jobs/1","job_description":"C#","job_is_remote":true,
              "job_posted_at_datetime_utc":"2026-12-15T10:00:00Z","job_city":"São Paulo","job_state":"SP","job_country":"BR",
              "job_min_salary":null,"job_max_salary":null,"job_salary_currency":null,"job_salary_period":null}]}
            """);
        var provider = new JSearchJobSearchProvider(new HttpClient(handler), EmptyCache(), Options());

        var results = await provider.SearchAsync(
            new JobSearchQuery(".net", "São Paulo", true, Contract: ContractType.Pj, Seniority: Seniority.Senior, PostedWithinDays: 7),
            CancellationToken.None);

        handler.LastRequest!.Headers.GetValues("X-RapidAPI-Key").Should().Equal("rk");
        var query = Uri.UnescapeDataString(handler.LastRequest.RequestUri!.Query);
        query.Should().Contain("country=br").And.Contain("work_from_home=true").And.Contain("employment_types=CONTRACTOR")
            .And.Contain("job_requirements=more_than_3_years_experience").And.Contain("date_posted=week");
        var job = results.Should().ContainSingle().Subject;
        job.Contract.Should().Be(ContractType.Pj);
        job.Workplace.Should().Be(Workplace.Remote);
        job.Location.Should().Be("São Paulo, SP");
        job.Tags.Should().Contain("via LinkedIn");
    }

    [Fact]
    public void KeyedSources_AreOffWithoutKeys()
    {
        var empty = Microsoft.Extensions.Options.Options.Create(new JobSearchOptions());
        new JoobleJobSearchProvider(new HttpClient(), EmptyCache(), empty).IsConfigured.Should().BeFalse();
        new CareerjetJobSearchProvider(new HttpClient(), empty).IsConfigured.Should().BeFalse();
        new JSearchJobSearchProvider(new HttpClient(), EmptyCache(), empty).IsConfigured.Should().BeFalse();
        new GitHubJobSearchProvider(new HttpClient(), EmptyCache(), empty).IsConfigured.Should().BeTrue();
    }

    private sealed class StubHandler(string json) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
