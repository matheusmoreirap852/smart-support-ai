using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using SmartSupport.Application.Abstractions;
using SmartSupport.Application.Jobs;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Infrastructure.Jobs;

public sealed class JobSearchOptions
{
    public const string Section = "JobSearch";

    /// <summary>Credenciais gratuitas em https://developer.adzuna.com/. Sem elas, a fonte Adzuna fica desligada.</summary>
    public string? AdzunaAppId { get; set; }
    public string? AdzunaAppKey { get; set; }

    /// <summary>País da busca na Adzuna (br, us, gb, pt...).</summary>
    public string AdzunaCountry { get; set; } = "br";

    public bool RemotiveEnabled { get; set; } = true;
    public bool ArbeitnowEnabled { get; set; } = true;
    public int ResultsPerSource { get; set; } = 20;

    /// <summary>Repositórios da comunidade com vagas como issues (sem chave). Vazio desliga a fonte.</summary>
    public string[] GitHubRepositories { get; set; } =
    [
        "backend-br/vagas", "frontendbr/vagas", "react-brasil/vagas", "soujava/vagas-java",
        "qa-brasil/vagas", "androiddevbr/vagas", "CocoaHeadsBrasil/vagas", "datascience-br/vagas"
    ];

    /// <summary>Opcional: token do GitHub (sem permissões) para subir o limite de 10 para 30 buscas por minuto.</summary>
    public string? GitHubToken { get; set; }

    /// <summary>Chave gratuita em https://br.jooble.org/api/about (a chave vale para o domínio em que foi criada).</summary>
    public string? JoobleApiKey { get; set; }
    public string JoobleHost { get; set; } = "br.jooble.org";
    public string JoobleDefaultLocation { get; set; } = "Brasil";

    /// <summary>Chave gratuita em https://www.careerjet.com.br/partners/api.</summary>
    public string? CareerjetApiKey { get; set; }
    public string CareerjetLocale { get; set; } = "pt_BR";

    /// <summary>Chave da RapidAPI com o plano gratuito do JSearch (agrega Google Jobs: LinkedIn, Gupy, Indeed...).</summary>
    public string? JSearchApiKey { get; set; }
    public string JSearchHost { get; set; } = "jsearch.p.rapidapi.com";
    public string JSearchCountry { get; set; } = "br";
}

internal static partial class JobText
{
    public const int MaxDescriptionLength = 8000;

    /// <summary>Converte a descrição em HTML das fontes para texto simples (exibição e análise).</summary>
    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        var text = BlockTags().Replace(html, "\n");
        text = Tags().Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text);
        text = Spaces().Replace(text, " ");
        text = BlankLines().Replace(text, "\n\n").Trim();
        return text.Length > MaxDescriptionLength ? text[..MaxDescriptionLength] + "…" : text;
    }

    public static bool Matches(string haystack, string keywords) =>
        keywords.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .All(k => haystack.Contains(k, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"<\s*(br|/p|/li|/h\d|/div)\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTags();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"[ \t\r\f\v]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\n\s*\n+")]
    private static partial Regex BlankLines();
}

/// <summary>Adzuna: agrega vagas de vários sites, inclusive do Brasil. Requer app_id/app_key gratuitos.</summary>
/// <remarks>Planos de teste da Adzuna têm poucas chamadas; cada busca fica 6 h em cache.</remarks>
public sealed class AdzunaJobSearchProvider(HttpClient http, ICacheStore cache, IOptions<JobSearchOptions> options) : IJobSearchProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly JobSearchOptions _options = options.Value;

    public JobSource Source => JobSource.Adzuna;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.AdzunaAppId) && !string.IsNullOrWhiteSpace(_options.AdzunaAppKey);

    public async Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct)
    {
        var keywords = query.RemoteOnly ? $"{query.Keywords} remoto" : query.Keywords;
        var path = $"{Uri.EscapeDataString(_options.AdzunaCountry)}/search/{Math.Max(1, query.Page)}";
        var filters = $"&results_per_page={_options.ResultsPerSource}&what={Uri.EscapeDataString(keywords)}&sort_by=date" +
                  (string.IsNullOrWhiteSpace(query.Location) ? string.Empty : $"&where={Uri.EscapeDataString(query.Location)}") +
                  (query.PostedWithinDays is { } days ? $"&max_days_old={days}" : string.Empty) +
                  (query.MinSalary is { } min ? $"&salary_min={(int)min}" : string.Empty) +
                  (query.Contract == ContractType.Clt ? "&permanent=1" : query.Contract is ContractType.Pj or ContractType.Temporary ? "&contract=1" : string.Empty);

        // A chave do cache não leva as credenciais.
        var cacheKey = $"jobs:adzuna:{path}?{filters}".ToLowerInvariant();
        var cached = await cache.GetAsync<List<JobSearchResult>>(cacheKey, ct);
        if (cached is not null) return cached;

        var url = $"https://api.adzuna.com/v1/api/jobs/{path}" +
                  $"?app_id={Uri.EscapeDataString(_options.AdzunaAppId!)}&app_key={Uri.EscapeDataString(_options.AdzunaAppKey!)}" + filters;
        // A Adzuna responde "charset=utf8" (sem hífen), que o ReadFromJsonAsync recusa: lê o corpo direto como UTF-8.
        using var httpResponse = await http.GetAsync(url, ct);
        httpResponse.EnsureSuccessStatusCode();
        await using var body = await httpResponse.Content.ReadAsStreamAsync(ct);
        var response = await JsonSerializer.DeserializeAsync<AdzunaResponse>(body, JsonOptions, ct);
        var results = (response?.Results ?? []).Select(r => new JobSearchResult(
            JobSource.Adzuna,
            r.Id,
            JobText.ToPlainText(r.Title),
            r.Company?.DisplayName ?? "Empresa não informada",
            r.Location?.DisplayName,
            (r.Title + " " + r.Description).Contains("remot", StringComparison.OrdinalIgnoreCase),
            Salary(r.SalaryMin, r.SalaryMax),
            r.RedirectUrl,
            JobText.ToPlainText(r.Description),
            r.Created,
            SalaryMin: r.SalaryMin)).ToList();
        await cache.SetAsync(cacheKey, results, TimeSpan.FromHours(6), ct);
        return results;
    }

    private static string? Salary(decimal? min, decimal? max)
    {
        static string F(decimal v) => v.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"));
        return (min, max) switch
        {
            ({ } a, { } b) when a != b => $"{F(a)} a {F(b)}",
            ({ } a, _) => F(a),
            (_, { } b) => F(b),
            _ => null
        };
    }

    private sealed record AdzunaResponse(List<AdzunaJob>? Results);

    private sealed record AdzunaJob(
        string Id, string Title, string Description, DateTimeOffset? Created,
        [property: JsonPropertyName("redirect_url")] string RedirectUrl,
        [property: JsonPropertyName("salary_min")] decimal? SalaryMin,
        [property: JsonPropertyName("salary_max")] decimal? SalaryMax,
        AdzunaName? Company, AdzunaName? Location);

    private sealed record AdzunaName([property: JsonPropertyName("display_name")] string? DisplayName);
}

/// <summary>
/// Remotive: vagas remotas, sem chave. Os termos pedem no máximo 2 chamadas por minuto e crédito à fonte,
/// por isso as respostas ficam 30 minutos em cache e a tela mostra "via Remotive" com o link original.
/// </summary>
public sealed class RemotiveJobSearchProvider(HttpClient http, ICacheStore cache, IOptions<JobSearchOptions> options) : IJobSearchProvider
{
    private readonly JobSearchOptions _options = options.Value;

    public JobSource Source => JobSource.Remotive;
    public bool IsConfigured => _options.RemotiveEnabled;

    public async Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct)
    {
        var keywords = query.Keywords.Trim().ToLowerInvariant();
        var cacheKey = $"jobs:remotive:{keywords}";
        var cached = await cache.GetAsync<List<JobSearchResult>>(cacheKey, ct);
        if (cached is null)
        {
            var url = $"https://remotive.com/api/remote-jobs?search={Uri.EscapeDataString(keywords)}&limit=50";
            var response = await http.GetFromJsonAsync<RemotiveResponse>(url, ct);
            cached = (response?.Jobs ?? []).Select(j => new JobSearchResult(
                JobSource.Remotive,
                j.Id.ToString(CultureInfo.InvariantCulture),
                j.Title,
                j.CompanyName,
                string.IsNullOrWhiteSpace(j.CandidateRequiredLocation) ? "Remoto" : $"Remoto ({j.CandidateRequiredLocation})",
                true,
                string.IsNullOrWhiteSpace(j.Salary) ? null : j.Salary,
                j.Url,
                JobText.ToPlainText(j.Description),
                j.PublicationDate,
                Workplace.Remote)).ToList();
            await cache.SetAsync(cacheKey, cached, TimeSpan.FromMinutes(30), ct);
        }

        IEnumerable<JobSearchResult> results = cached;
        if (!string.IsNullOrWhiteSpace(query.Location))
            results = results.Where(r => r.Location is null
                                         || r.Location.Contains(query.Location, StringComparison.OrdinalIgnoreCase)
                                         || r.Location.Contains("worldwide", StringComparison.OrdinalIgnoreCase)
                                         || r.Location.Contains("anywhere", StringComparison.OrdinalIgnoreCase)
                                         || r.Location.Contains("latam", StringComparison.OrdinalIgnoreCase)
                                         || r.Location.Contains("americas", StringComparison.OrdinalIgnoreCase));
        return results.Take(_options.ResultsPerSource).ToList();
    }

    private sealed record RemotiveResponse(List<RemotiveJob>? Jobs);

    private sealed record RemotiveJob(
        long Id, string Url, string Title,
        [property: JsonPropertyName("company_name")] string CompanyName,
        [property: JsonPropertyName("publication_date")] DateTimeOffset? PublicationDate,
        [property: JsonPropertyName("candidate_required_location")] string? CandidateRequiredLocation,
        string? Salary, string? Description);
}

/// <summary>
/// Arbeitnow: vagas da Europa (muitas remotas), sem chave. A API não tem busca por termo,
/// então a primeira página fica em cache por 30 minutos e é filtrada aqui.
/// </summary>
public sealed class ArbeitnowJobSearchProvider(HttpClient http, ICacheStore cache, IOptions<JobSearchOptions> options) : IJobSearchProvider
{
    private const string CacheKey = "jobs:arbeitnow:page1";
    private readonly JobSearchOptions _options = options.Value;

    public JobSource Source => JobSource.Arbeitnow;
    public bool IsConfigured => _options.ArbeitnowEnabled;

    public async Task<IReadOnlyList<JobSearchResult>> SearchAsync(JobSearchQuery query, CancellationToken ct)
    {
        var all = await cache.GetAsync<List<JobSearchResult>>(CacheKey, ct);
        if (all is null)
        {
            var response = await http.GetFromJsonAsync<ArbeitnowResponse>("https://www.arbeitnow.com/api/job-board-api", ct);
            all = (response?.Data ?? []).Select(j => new JobSearchResult(
                JobSource.Arbeitnow,
                j.Slug,
                j.Title,
                j.CompanyName,
                j.Remote ? $"Remoto ({j.Location})" : j.Location,
                j.Remote,
                null,
                j.Url,
                JobText.ToPlainText(j.Description),
                j.CreatedAt is { } ts ? DateTimeOffset.FromUnixTimeSeconds(ts) : null,
                j.Remote ? Workplace.Remote : Workplace.Unknown,
                Tags: j.Tags)).ToList();
            await cache.SetAsync(CacheKey, all, TimeSpan.FromMinutes(30), ct);
        }

        return all
            .Where(j => JobText.Matches($"{j.Title} {j.Description}", query.Keywords))
            .Where(j => query.EffectiveWorkplace != Workplace.Remote || j.IsRemote)
            .Where(j => string.IsNullOrWhiteSpace(query.Location) || j.IsRemote
                        || (j.Location ?? string.Empty).Contains(query.Location, StringComparison.OrdinalIgnoreCase))
            .Take(_options.ResultsPerSource)
            .ToList();
    }

    private sealed record ArbeitnowResponse(List<ArbeitnowJob>? Data);

    private sealed record ArbeitnowJob(
        string Slug, string Title, string Description, bool Remote, string Url, string? Location, List<string>? Tags,
        [property: JsonPropertyName("company_name")] string CompanyName,
        [property: JsonPropertyName("created_at")] long? CreatedAt);
}
