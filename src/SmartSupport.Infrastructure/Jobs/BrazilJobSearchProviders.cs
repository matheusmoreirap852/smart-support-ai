using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using SmartSupport.Application.Abstractions;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Infrastructure.Jobs;

internal static class Money
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string? Range(decimal? min, decimal? max, string? currency = null, string? period = null)
    {
        string F(decimal v) => v.ToString("N0", PtBr);
        var text = (min, max) switch
        {
            ({ } a, { } b) when a != b => $"{F(a)} a {F(b)}",
            ({ } a, _) => F(a),
            (_, { } b) => F(b),
            _ => null
        };
        if (text is null) return null;
        var prefix = currency is null or "BRL" ? "R$ " : $"{currency} ";
        var unit = period?.ToUpperInvariant() switch
        {
            "Y" or "YEAR" => " / ano",
            "M" or "MONTH" => " / mês",
            "W" or "WEEK" => " / semana",
            "D" or "DAY" => " / dia",
            "H" or "HOUR" => " / hora",
            _ => string.Empty
        };
        return prefix + text + unit;
    }

    /// <summary>Converte para valor mensal aproximado, para comparar com o filtro de salário mínimo.</summary>
    public static decimal? Monthly(decimal? value, string? period) => value is null ? null : period?.ToUpperInvariant() switch
    {
        "Y" or "YEAR" => value / 12,
        "W" or "WEEK" => value * 4.33m,
        "D" or "DAY" => value * 22,
        "H" or "HOUR" => value * 176,
        _ => value
    };
}

/// <summary>
/// Vagas de tecnologia publicadas como issues nos repositórios da comunidade brasileira
/// (backend-br, frontendbr, react-brasil...). Usa a busca pública do GitHub, sem chave.
/// As etiquetas das issues (Remoto, CLT, PJ, Sênior...) alimentam os filtros.
/// </summary>
public sealed partial class GitHubJobSearchProvider(HttpClient http, ICacheStore cache, IOptions<JobSearchOptions> options) : IJobSearchProvider
{
    private readonly JobSearchOptions _options = options.Value;

    public JobSource Source => JobSource.GitHub;
    public bool IsConfigured => _options.GitHubRepositories.Length > 0;

    public async Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct)
    {
        var q = new StringBuilder($"{query.Keywords.Trim()} is:issue is:open");
        foreach (var repo in _options.GitHubRepositories) q.Append(" repo:").Append(repo);
        if (query.PostedWithinDays is { } days)
            q.Append(" created:>=").Append(DateTime.UtcNow.AddDays(-days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var cacheKey = $"jobs:github:{q}";
        var cached = await cache.GetAsync<List<JobSearchResult>>(cacheKey, ct);
        if (cached is not null) return cached;

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.github.com/search/issues?q={Uri.EscapeDataString(q.ToString())}&sort=created&order=desc&per_page=50");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        if (!string.IsNullOrWhiteSpace(_options.GitHubToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.GitHubToken);

        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<SearchResponse>(ct);

        var results = (payload?.Items ?? []).Select(Map).ToList();
        await cache.SetAsync(cacheKey, results, TimeSpan.FromMinutes(10), ct);
        return results;
    }

    internal static JobSearchResult Map(Issue issue)
    {
        var labels = issue.Labels?.Select(l => l.Name).Where(n => !string.IsNullOrWhiteSpace(n)).ToList() ?? [];
        var (title, company, location) = ParseTitle(issue.Title, issue.RepositoryUrl);
        return new JobSearchResult(
            JobSource.GitHub,
            issue.Id.ToString(CultureInfo.InvariantCulture),
            title,
            company,
            location,
            false,
            null,
            issue.HtmlUrl,
            JobText.ToPlainText(Markdown().Replace(issue.Body ?? string.Empty, " ")),
            issue.CreatedAt,
            Tags: labels);
    }

    /// <summary>Títulos no formato "[São Paulo/SP] Desenvolvedor .NET Sênior na Empresa X".</summary>
    internal static (string Title, string Company, string? Location) ParseTitle(string raw, string? repositoryUrl)
    {
        var title = raw.Trim();
        string? location = null;
        var bracket = LeadingBracket().Match(title);
        if (bracket.Success)
        {
            location = bracket.Groups[1].Value.Trim();
            title = title[bracket.Length..].Trim();
        }

        var company = "Empresa não informada";
        var at = CompanySuffix().Match(title);
        if (at.Success)
        {
            company = at.Groups["company"].Value.Trim();
            title = title[..at.Index].Trim();
        }
        else if (repositoryUrl is not null)
        {
            company = $"via {repositoryUrl.Split('/')[^2]}";
        }

        return (title.Length == 0 ? raw.Trim() : title, company, location);
    }

    [GeneratedRegex(@"^\[([^\]]+)\]\s*")]
    private static partial Regex LeadingBracket();

    [GeneratedRegex(@"\s+(?:na|no|@|at|-|–|\|)\s+(?<company>[^\[\]]{2,60})$", RegexOptions.IgnoreCase)]
    private static partial Regex CompanySuffix();

    [GeneratedRegex(@"[#*_`>]+")]
    private static partial Regex Markdown();

    internal sealed record SearchResponse(List<Issue>? Items);

    internal sealed record Issue(
        long Id, string Title, string? Body,
        [property: JsonPropertyName("html_url")] string HtmlUrl,
        [property: JsonPropertyName("repository_url")] string? RepositoryUrl,
        [property: JsonPropertyName("created_at")] DateTimeOffset? CreatedAt,
        List<Label>? Labels);

    internal sealed record Label(string Name);
}

/// <summary>Jooble: agregador com boa cobertura no Brasil. Chave gratuita, ligada ao domínio (br.jooble.org).</summary>
/// <remarks>O plano gratuito permite 100 chamadas por dia; cada busca fica 2 h em cache.</remarks>
public sealed class JoobleJobSearchProvider(HttpClient http, ICacheStore cache, IOptions<JobSearchOptions> options) : IJobSearchProvider
{
    private readonly JobSearchOptions _options = options.Value;

    public JobSource Source => JobSource.Jooble;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.JoobleApiKey);

    public async Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct)
    {
        var keywords = query.EffectiveWorkplace == Workplace.Remote ? $"{query.Keywords} remoto" : query.Keywords;
        var body = new Dictionary<string, object?>
        {
            ["keywords"] = keywords,
            ["location"] = string.IsNullOrWhiteSpace(query.Location) ? _options.JoobleDefaultLocation : query.Location,
            ["page"] = Math.Max(1, query.Page).ToString(CultureInfo.InvariantCulture),
            ["ResultOnPage"] = _options.ResultsPerSource.ToString(CultureInfo.InvariantCulture)
        };
        if (query.MinSalary is { } min) body["salary"] = ((int)min).ToString(CultureInfo.InvariantCulture);

        var cacheKey = "jobs:jooble:" + string.Join('|', body.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")).ToLowerInvariant();
        var cached = await cache.GetAsync<List<JobSearchResult>>(cacheKey, ct);
        if (cached is not null) return cached;

        var url = $"https://{_options.JoobleHost}/api/{Uri.EscapeDataString(_options.JoobleApiKey!)}";
        using var response = await http.PostAsJsonAsync(url, body, ct);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<JoobleResponse>(ct);

        var results = (payload?.Jobs ?? []).Select(j => new JobSearchResult(
            JobSource.Jooble,
            j.Id.ToString(),
            JobText.ToPlainText(j.Title),
            string.IsNullOrWhiteSpace(j.Company) ? "Empresa não informada" : j.Company,
            j.Location,
            false,
            string.IsNullOrWhiteSpace(j.Salary) ? null : j.Salary,
            j.Link,
            JobText.ToPlainText(j.Snippet),
            j.Updated,
            Tags: string.IsNullOrWhiteSpace(j.Type) ? null : [j.Type])).ToList();
        await cache.SetAsync(cacheKey, results, TimeSpan.FromHours(2), ct);
        return results;
    }

    private sealed record JoobleResponse(List<JoobleJob>? Jobs);

    private sealed record JoobleJob(
        [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] long Id,
        string Title, string? Location, string? Snippet, string? Salary, string? Source, string? Type,
        string Link, string? Company, DateTimeOffset? Updated);
}

/// <summary>Careerjet: buscador de vagas com edição brasileira. Chave gratuita; exige IP e navegador do usuário final.</summary>
public sealed class CareerjetJobSearchProvider(HttpClient http, IOptions<JobSearchOptions> options) : IJobSearchProvider
{
    private readonly JobSearchOptions _options = options.Value;

    public JobSource Source => JobSource.Careerjet;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.CareerjetApiKey);

    public async Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct)
    {
        var keywords = query.EffectiveWorkplace == Workplace.Remote ? $"{query.Keywords} remoto" : query.Keywords;
        var contract = query.Contract switch
        {
            ContractType.Clt => "p",
            ContractType.Pj => "c",
            ContractType.Temporary => "t",
            ContractType.Internship => "i",
            _ => null
        };
        var url = "https://search.api.careerjet.net/v4/query" +
                  $"?locale_code={Uri.EscapeDataString(_options.CareerjetLocale)}" +
                  $"&keywords={Uri.EscapeDataString(keywords)}" +
                  (string.IsNullOrWhiteSpace(query.Location) ? string.Empty : $"&location={Uri.EscapeDataString(query.Location)}") +
                  (contract is null ? string.Empty : $"&contract_type={contract}") +
                  $"&sort=date&page={Math.Clamp(query.Page, 1, 10)}&page_size={_options.ResultsPerSource}" +
                  $"&user_ip={Uri.EscapeDataString(query.ClientIp ?? "127.0.0.1")}" +
                  $"&user_agent={Uri.EscapeDataString(query.UserAgent ?? "Mozilla/5.0")}";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_options.CareerjetApiKey}:")));
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<CareerjetResponse>(ct);

        return (payload?.Jobs ?? []).Select(j => new JobSearchResult(
            JobSource.Careerjet,
            j.Url,
            JobText.ToPlainText(j.Title),
            string.IsNullOrWhiteSpace(j.Company) ? "Empresa não informada" : j.Company,
            j.Locations,
            false,
            !string.IsNullOrWhiteSpace(j.Salary) ? j.Salary : Money.Range(j.SalaryMin, j.SalaryMax, j.SalaryCurrencyCode, j.SalaryType),
            j.Url,
            JobText.ToPlainText(j.Description),
            DateTimeOffset.TryParse(j.Date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null,
            Contract: query.Contract is not null && contract is not null ? query.Contract : null,
            SalaryMin: Money.Monthly(j.SalaryMin, j.SalaryType))).ToList();
    }

    private sealed record CareerjetResponse(List<CareerjetJob>? Jobs);

    private sealed record CareerjetJob(
        string Title, string? Company, string? Date, string? Description, string? Locations, string? Salary,
        [property: JsonPropertyName("salary_currency_code")] string? SalaryCurrencyCode,
        [property: JsonPropertyName("salary_min")] decimal? SalaryMin,
        [property: JsonPropertyName("salary_max")] decimal? SalaryMax,
        [property: JsonPropertyName("salary_type")] string? SalaryType,
        string Url);
}

/// <summary>
/// JSearch (RapidAPI): agrega o Google Jobs, que inclui anúncios do LinkedIn, Gupy, Indeed, Glassdoor
/// e sites de empresas. O plano gratuito tem poucas chamadas por mês, por isso as respostas ficam 1 hora em cache.
/// </summary>
public sealed class JSearchJobSearchProvider(HttpClient http, ICacheStore cache, IOptions<JobSearchOptions> options) : IJobSearchProvider
{
    private readonly JobSearchOptions _options = options.Value;

    public JobSource Source => JobSource.JSearch;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.JSearchApiKey);

    public async Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct)
    {
        var text = string.IsNullOrWhiteSpace(query.Location) ? query.Keywords : $"{query.Keywords} em {query.Location}";
        var datePosted = query.PostedWithinDays switch
        {
            null => "all",
            <= 1 => "today",
            <= 3 => "3days",
            <= 7 => "week",
            _ => "month"
        };
        var employment = query.Contract switch
        {
            ContractType.Clt => "FULLTIME",
            ContractType.Pj => "CONTRACTOR",
            ContractType.Internship => "INTERN",
            ContractType.Temporary => "PARTTIME,CONTRACTOR",
            _ => null
        };
        var requirements = query.Seniority switch
        {
            Seniority.Intern => "no_experience",
            Seniority.Junior => "under_3_years_experience",
            Seniority.Senior or Seniority.Lead => "more_than_3_years_experience",
            _ => null
        };
        var url = $"https://{_options.JSearchHost}/search?query={Uri.EscapeDataString(text)}" +
                  $"&page={Math.Max(1, query.Page)}&num_pages=1&country={Uri.EscapeDataString(_options.JSearchCountry)}" +
                  $"&date_posted={datePosted}" +
                  (query.EffectiveWorkplace == Workplace.Remote ? "&work_from_home=true" : string.Empty) +
                  (employment is null ? string.Empty : $"&employment_types={employment}") +
                  (requirements is null ? string.Empty : $"&job_requirements={requirements}");

        var cached = await cache.GetAsync<List<JobSearchResult>>($"jobs:jsearch:{url}", ct);
        if (cached is not null) return cached;

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-RapidAPI-Key", _options.JSearchApiKey);
        request.Headers.Add("X-RapidAPI-Host", _options.JSearchHost);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<JSearchResponse>(ct);

        var results = (payload?.Data ?? []).Select(j => new JobSearchResult(
            JobSource.JSearch,
            j.JobId,
            j.JobTitle,
            j.EmployerName ?? "Empresa não informada",
            string.Join(", ", new[] { j.JobCity, j.JobState }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } loc ? loc : j.JobCountry,
            j.JobIsRemote == true,
            Money.Range(j.JobMinSalary, j.JobMaxSalary, j.JobSalaryCurrency, j.JobSalaryPeriod),
            j.JobApplyLink,
            JobText.ToPlainText(j.JobDescription),
            j.JobPostedAtDatetimeUtc,
            j.JobIsRemote == true ? Workplace.Remote : Workplace.Unknown,
            Contract: j.JobEmploymentType?.ToUpperInvariant() switch
            {
                "INTERN" => ContractType.Internship,
                "CONTRACTOR" => ContractType.Pj,
                _ => null
            },
            SalaryMin: Money.Monthly(j.JobMinSalary, j.JobSalaryPeriod),
            Tags: j.JobPublisher is null ? null : [$"via {j.JobPublisher}"])).ToList();

        await cache.SetAsync($"jobs:jsearch:{url}", results, TimeSpan.FromHours(1), ct);
        return results;
    }

    private sealed record JSearchResponse(List<JSearchJob>? Data);

    private sealed record JSearchJob(
        [property: JsonPropertyName("job_id")] string JobId,
        [property: JsonPropertyName("job_title")] string JobTitle,
        [property: JsonPropertyName("employer_name")] string? EmployerName,
        [property: JsonPropertyName("job_publisher")] string? JobPublisher,
        [property: JsonPropertyName("job_employment_type")] string? JobEmploymentType,
        [property: JsonPropertyName("job_apply_link")] string JobApplyLink,
        [property: JsonPropertyName("job_description")] string? JobDescription,
        [property: JsonPropertyName("job_is_remote")] bool? JobIsRemote,
        [property: JsonPropertyName("job_posted_at_datetime_utc")] DateTimeOffset? JobPostedAtDatetimeUtc,
        [property: JsonPropertyName("job_city")] string? JobCity,
        [property: JsonPropertyName("job_state")] string? JobState,
        [property: JsonPropertyName("job_country")] string? JobCountry,
        [property: JsonPropertyName("job_min_salary")] decimal? JobMinSalary,
        [property: JsonPropertyName("job_max_salary")] decimal? JobMaxSalary,
        [property: JsonPropertyName("job_salary_currency")] string? JobSalaryCurrency,
        [property: JsonPropertyName("job_salary_period")] string? JobSalaryPeriod);
}
