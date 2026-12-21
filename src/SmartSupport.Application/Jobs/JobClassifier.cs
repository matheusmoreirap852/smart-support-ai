using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Application.Jobs;

/// <summary>
/// Infere modalidade, senioridade e tipo de contrato a partir do título, das etiquetas e da descrição,
/// para que os filtros funcionem mesmo em fontes que não informam esses campos.
/// O título e as etiquetas pesam mais que a descrição (que costuma citar várias senioridades).
/// </summary>
public static partial class JobClassifier
{
    public static JobSearchResult Enrich(JobSearchResult job)
    {
        var tags = job.Tags ?? [];
        var head = Normalize($"{job.Title} {string.Join(' ', tags)} {job.Location}");
        var body = Normalize(job.Description);

        var workplace = job.Workplace != Workplace.Unknown ? job.Workplace : DetectWorkplace(head) ?? DetectWorkplace(body) ?? (job.IsRemote ? Workplace.Remote : Workplace.Unknown);
        var seniority = job.Seniority ?? DetectSeniority(head);
        var contract = job.Contract ?? DetectContract(head) ?? DetectContract(body);

        return job with
        {
            Workplace = workplace,
            IsRemote = job.IsRemote || workplace == Workplace.Remote,
            Seniority = seniority,
            Contract = contract
        };
    }

    public static Workplace? DetectWorkplace(string normalized)
    {
        if (Hybrid().IsMatch(normalized)) return Workplace.Hybrid;
        if (Remote().IsMatch(normalized)) return Workplace.Remote;
        if (Onsite().IsMatch(normalized)) return Workplace.Onsite;
        return null;
    }

    public static Seniority? DetectSeniority(string normalized)
    {
        if (Intern().IsMatch(normalized)) return Seniority.Intern;
        if (Lead().IsMatch(normalized)) return Seniority.Lead;
        if (Senior().IsMatch(normalized)) return Seniority.Senior;
        if (Mid().IsMatch(normalized)) return Seniority.Mid;
        if (Junior().IsMatch(normalized)) return Seniority.Junior;
        return null;
    }

    public static ContractType? DetectContract(string normalized)
    {
        if (Intern().IsMatch(normalized)) return ContractType.Internship;
        if (Clt().IsMatch(normalized)) return ContractType.Clt;
        if (Pj().IsMatch(normalized)) return ContractType.Pj;
        if (Temporary().IsMatch(normalized)) return ContractType.Temporary;
        return null;
    }

    /// <summary>Fontes que buscam vagas fora do Brasil (Remotive: remotas do mundo; Arbeitnow: Europa).</summary>
    public static readonly IReadOnlySet<JobSource> InternationalSources = new HashSet<JobSource> { JobSource.Remotive, JobSource.Arbeitnow };

    /// <summary>
    /// A vaga serve para quem mora no Brasil? Fontes brasileiras sempre servem. Das internacionais, só as que
    /// aceitam o Brasil (Brazil, LATAM, Américas, mundo todo) ou não restringem o país.
    /// </summary>
    public static bool AcceptsBrazil(JobSearchResult job)
    {
        if (!InternationalSources.Contains(job.Source)) return true;
        var location = Normalize(job.Location);
        if (BrazilFriendly().IsMatch(location)) return true;
        // Remotive sem país exigido aparece só como "Remoto".
        return job.Source == JobSource.Remotive && location.Trim() is "" or "remoto";
    }

    /// <summary>Minúsculas e sem acentos ("Sênior" → "senior").</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var lower = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(lower.Length);
        foreach (var c in lower)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString();
    }

    [GeneratedRegex(@"\b(brasil|brazil|latam|latin america|america latina|south america|americas|worldwide|anywhere|global|mundo)\b")]
    private static partial Regex BrazilFriendly();

    [GeneratedRegex(@"\b(hibrid[oa]|hybrid)\b")]
    private static partial Regex Hybrid();

    [GeneratedRegex(@"\b(remot[oa]|remote|home ?office|anywhere|teletrabalho|100% remot)")]
    private static partial Regex Remote();

    [GeneratedRegex(@"\b(presencial|on-?site|in-?office)\b")]
    private static partial Regex Onsite();

    [GeneratedRegex(@"\b(estagio|estagiari[oa]|intern|internship|trainee)\b")]
    private static partial Regex Intern();

    [GeneratedRegex(@"\b(tech ?lead|lider tecnic[oa]|lead|staff|principal|especialista|head of|coordenador[a]?)\b")]
    private static partial Regex Lead();

    [GeneratedRegex(@"\b(senior|sr\.?)\b")]
    private static partial Regex Senior();

    [GeneratedRegex(@"\b(pleno|mid-?level|mid|pl)\b")]
    private static partial Regex Mid();

    [GeneratedRegex(@"\b(junior|jr\.?|entry[- ]level)\b")]
    private static partial Regex Junior();

    [GeneratedRegex(@"\bclt\b")]
    private static partial Regex Clt();

    [GeneratedRegex(@"\b(pj|pessoa juridica|contractor|freelancer? pj)\b")]
    private static partial Regex Pj();

    [GeneratedRegex(@"\b(temporari[oa]|freela|freelance|freelancer|contrato temporario)\b")]
    private static partial Regex Temporary();
}
