using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using SmartSupport.Application.Jobs;

namespace SmartSupport.AI.Jobs;

public static class ResumePrompts
{
    public const string Version = "resume-match-v1";

    public const string System = """
        Você é um recrutador técnico experiente que ajuda candidatos brasileiros a melhorar o currículo.
        Compare o CURRÍCULO com a VAGA e responda SOMENTE com JSON válido, sem markdown, neste formato:
        {"matchScore":0-100,
         "summary":"2 frases sobre a aderência do candidato a esta vaga",
         "strengths":["pontos do currículo que atendem a vaga"],
         "missingKeywords":["requisitos ou palavras-chave da vaga que não aparecem no currículo"],
         "suggestions":["3 a 5 ajustes concretos no currículo para ESTA vaga"]}

        Regras:
        - Escreva em português do Brasil.
        - Baseie-se apenas no texto fornecido. Nunca sugira inventar experiência que o candidato não tem;
          quando faltar um requisito, sugira destacar algo relacionado que ele já tenha ou estudar o tema.
        - Sugestões devem ser acionáveis (ex.: "Inclua no resumo os 3 anos com Angular citados na experiência X").
        - matchScore: 80+ atende quase tudo; 50-79 atende o principal; abaixo de 50 faltam requisitos centrais.
        """;
}

/// <summary>Análise de aderência currículo x vaga com LLM. Em caso de falha, usa a análise por palavras-chave.</summary>
public sealed class LlmResumeAnalyzer(
    IChatCompletionService chat,
    KeywordResumeAnalyzer fallback,
    ILogger<LlmResumeAnalyzer> logger) : IResumeAnalyzer
{
    private const int MaxChars = 12000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ResumeAnalysis> AnalyzeAsync(string resume, string jobTitle, string jobDescription, CancellationToken ct)
    {
        try
        {
            var history = new ChatHistory(ResumePrompts.System);
            history.AddUserMessage($"""
                VAGA: {jobTitle}
                {Trim(jobDescription)}

                CURRÍCULO:
                {Trim(resume)}
                """);

            var reply = await chat.GetChatMessageContentAsync(history, new OpenAIPromptExecutionSettings
            {
                Temperature = 0.2,
                ResponseFormat = "json_object"
            }, cancellationToken: ct);

            var payload = JsonSerializer.Deserialize<Payload>(reply.Content ?? "{}", Json)
                          ?? throw new InvalidOperationException("Resposta vazia do LLM.");

            return new ResumeAnalysis(
                Math.Clamp(payload.MatchScore, 0, 100),
                payload.Summary ?? string.Empty,
                Clean(payload.Strengths),
                Clean(payload.MissingKeywords),
                Clean(payload.Suggestions),
                "ai");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Falha na análise de currículo por LLM ({PromptVersion}); usando palavras-chave.", ResumePrompts.Version);
            return await fallback.AnalyzeAsync(resume, jobTitle, jobDescription, ct);
        }
    }

    private static string Trim(string text) => text.Length > MaxChars ? text[..MaxChars] : text;

    private static IReadOnlyList<string> Clean(List<string>? items) =>
        (items ?? []).Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).Take(10).ToList();

    private sealed record Payload(int MatchScore, string? Summary, List<string>? Strengths, List<string>? MissingKeywords, List<string>? Suggestions);
}

/// <summary>
/// Análise sem IA (modo offline e fallback): procura na vaga termos técnicos conhecidos e palavras
/// repetidas, e verifica quais aparecem no currículo.
/// </summary>
public sealed partial class KeywordResumeAnalyzer : IResumeAnalyzer
{
    private static readonly string[] KnownSkills =
    [
        "c#", ".net", "asp.net", "entity framework", "linq", "java", "spring", "kotlin", "python", "django", "flask",
        "fastapi", "javascript", "typescript", "node", "node.js", "react", "angular", "vue", "next.js", "html", "css",
        "sass", "sql", "sql server", "postgresql", "postgres", "mysql", "oracle", "mongodb", "redis", "elasticsearch",
        "kafka", "rabbitmq", "azure", "aws", "gcp", "docker", "kubernetes", "terraform", "ci/cd", "github actions",
        "azure devops", "jenkins", "git", "linux", "microservices", "microsserviços", "rest", "graphql", "grpc",
        "clean architecture", "ddd", "tdd", "solid", "design patterns", "xunit", "nunit", "jest", "cypress", "selenium",
        "scrum", "kanban", "agile", "ágil", "power bi", "excel", "go", "golang", "rust", "php", "laravel", "ruby",
        "rails", "swift", "flutter", "react native", "machine learning", "llm", "openai", "semantic kernel",
        "observability", "opentelemetry", "inglês", "english", "espanhol"
    ];

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "para", "com", "uma", "que", "dos", "das", "nos", "nas", "por", "mais", "como", "sobre", "você", "voce", "será",
        "sera", "seu", "sua", "seus", "suas", "ter", "experiência", "experiencia", "conhecimento", "conhecimentos",
        "trabalho", "empresa", "time", "equipe", "vaga", "vagas", "área", "area", "atividades", "requisitos",
        "desejável", "desejavel", "diferencial", "diferenciais", "benefícios", "beneficios", "the", "and", "with",
        "you", "our", "for", "are", "will", "your", "have", "this", "that", "from", "team", "work", "experience",
        "about", "what", "they", "their", "also", "years", "anos", "both", "must", "should", "into", "its", "all",
        "mais", "entre", "isso", "este", "esta", "pelo", "pela", "quando", "onde", "ser", "estar", "não", "nao"
    };

    public Task<ResumeAnalysis> AnalyzeAsync(string resume, string jobTitle, string jobDescription, CancellationToken ct)
    {
        var job = Normalize($"{jobTitle} {jobDescription}");
        var cv = Normalize(resume);

        var matched = KnownSkills.Where(s => ContainsTerm(job, s)).Distinct().ToList();
        // evita contar duas vezes o mesmo requisito ("postgres" dentro de "postgresql", "node" dentro de "node.js")
        var skills = matched.Where(s => !matched.Any(o => o != s && o.Contains(s, StringComparison.Ordinal))).ToList();
        var frequent = Words().Matches(job)
            .Select(m => m.Value)
            .Where(w => w.Length >= 4 && !StopWords.Contains(w) && !w.All(char.IsDigit))
            .GroupBy(w => w)
            .Where(g => g.Count() >= 3)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .Where(w => !skills.Any(s => s.Contains(w)))
            .Take(8);
        var terms = skills.Concat(frequent).ToList();

        if (terms.Count == 0)
        {
            return Task.FromResult(new ResumeAnalysis(50,
                "Não encontrei requisitos técnicos claros na descrição da vaga. Cole a descrição completa para uma análise melhor.",
                [], [], ["Confira se a descrição da vaga foi copiada inteira, com requisitos e responsabilidades."], "keywords"));
        }

        var found = terms.Where(t => ContainsTerm(cv, t)).ToList();
        var missing = terms.Except(found).ToList();
        // termos técnicos conhecidos pesam o dobro das palavras repetidas
        double Weight(string t) => skills.Contains(t) ? 2 : 1;
        var score = (int)Math.Round(100 * found.Sum(Weight) / terms.Sum(Weight));

        var suggestions = new List<string>();
        var missingSkills = missing.Where(skills.Contains).Take(5).ToList();
        if (missingSkills.Count > 0)
            suggestions.Add($"A vaga pede {string.Join(", ", missingSkills)}, que não aparecem no currículo. Se você tem contato com algum deles, cite em um projeto ou experiência.");
        if (found.Count > 0)
            suggestions.Add($"Leve para o resumo do topo os termos que já batem com a vaga: {string.Join(", ", found.Take(5))}.");
        if (!Numbers().IsMatch(resume))
            suggestions.Add("Inclua resultados com números nas experiências (ex.: \"reduzi o tempo de resposta da API em 40%\").");
        if (resume.Length < 1200)
            suggestions.Add("O currículo está curto. Detalhe responsabilidades e tecnologias de cada experiência.");
        if (!ContainsTerm(cv, Normalize(jobTitle).Split(' ').FirstOrDefault(w => w.Length > 3) ?? jobTitle))
            suggestions.Add($"Use no título ou resumo um cargo parecido com o da vaga (\"{jobTitle}\"), pois recrutadores e filtros procuram por ele.");

        var summary = score >= 70
            ? $"O currículo cobre {found.Count} de {terms.Count} termos importantes da vaga. Boa aderência."
            : $"O currículo cobre {found.Count} de {terms.Count} termos importantes da vaga. Vale adaptar antes de enviar.";

        return Task.FromResult(new ResumeAnalysis(score, summary, found, missing, suggestions, "keywords"));
    }

    private static bool ContainsTerm(string text, string term)
    {
        var t = Normalize(term);
        if (t.Length <= 3 || !t.All(char.IsLetterOrDigit))
            return Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(t)}(?![\p{{L}}\p{{N}}])");
        return text.Contains(t, StringComparison.Ordinal);
    }

    private static string Normalize(string text)
    {
        var lower = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(lower.Length);
        foreach (var c in lower)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex(@"[\p{L}][\p{L}\p{N}+#.]*")]
    private static partial Regex Words();

    [GeneratedRegex(@"\d+\s*%|\d{2,}")]
    private static partial Regex Numbers();
}
