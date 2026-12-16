using Microsoft.Extensions.Logging;
using SmartSupport.Domain.Common;
using SmartSupport.Domain.Jobs;

namespace SmartSupport.Application.Jobs;

/// <summary>
/// Rotinas de busca: cada rotina é uma busca salva que roda todo dia no horário configurado e guarda como
/// "nova" só a vaga que ainda não tinha aparecido para o usuário (mesmo título e empresa contam como a mesma vaga).
/// </summary>
public sealed class JobAlertService(
    IJobAlertRepository alerts,
    JobTrackerService tracker,
    JobAlertOptions options,
    TimeProvider clock,
    ILogger<JobAlertService> logger)
{
    /// <summary>Janela de busca da primeira execução e das seguintes.</summary>
    public const int FirstRunDays = 30;
    public const int NextRunsDays = 7;

    public static readonly IReadOnlyList<JobAlertRequest> Presets =
    [
        new("Vagas .NET (Brasil e remoto)", ".NET", null, null, null, null, null, null),
        new("Vagas Angular (Brasil e remoto)", "Angular", null, null, null, null, null, null)
    ];

    // ----------------------------------------------------------------- rotinas

    public async Task<IReadOnlyList<JobAlertDto>> ListAsync(string ownerId, CancellationToken ct)
    {
        var list = await alerts.ListAlertsAsync(ownerId, ct);
        var counts = await alerts.CountNewByAlertAsync(ownerId, ct);
        var next = NextRun(clock.GetUtcNow());
        return list.Select(a => JobAlertDto.From(a, counts.GetValueOrDefault(a.Id), a.Enabled && options.Enabled ? next : null)).ToList();
    }

    public async Task<Result<JobAlertDto>> CreateAsync(string ownerId, JobAlertRequest request, CancellationToken ct)
    {
        var created = JobAlert.Create(ownerId, request.Name ?? string.Empty, request.Keywords, request.Location,
            request.Workplace, request.Seniority, request.Contract, request.MinSalary, request.Sources, request.Enabled,
            clock.GetUtcNow());
        if (!created.IsSuccess) return created.Error;

        await alerts.AddAlertAsync(created.Value!, ct);
        await alerts.SaveChangesAsync(ct);
        return ToDto(created.Value!, 0);
    }

    /// <summary>Cria as rotinas sugeridas (.NET e Angular) que o usuário ainda não tem.</summary>
    public async Task<IReadOnlyList<JobAlertDto>> CreatePresetsAsync(string ownerId, CancellationToken ct)
    {
        var existing = await alerts.ListAlertsAsync(ownerId, ct);
        var created = new List<JobAlertDto>();
        foreach (var preset in Presets)
        {
            if (existing.Any(a => string.Equals(a.Keywords, preset.Keywords, StringComparison.OrdinalIgnoreCase))) continue;
            var result = await CreateAsync(ownerId, preset, ct);
            if (result.IsSuccess) created.Add(result.Value!);
        }
        return created;
    }

    public async Task<Result<JobAlertDto>> UpdateAsync(string ownerId, Guid id, JobAlertRequest request, CancellationToken ct)
    {
        var alert = await alerts.GetAlertAsync(ownerId, id, ct);
        if (alert is null) return Error.NotFound("Rotina");

        var updated = alert.Update(request.Name ?? string.Empty, request.Keywords, request.Location, request.Workplace,
            request.Seniority, request.Contract, request.MinSalary, request.Sources, request.Enabled);
        if (!updated.IsSuccess) return updated.Error;

        await alerts.SaveChangesAsync(ct);
        var counts = await alerts.CountNewByAlertAsync(ownerId, ct);
        return ToDto(alert, counts.GetValueOrDefault(alert.Id));
    }

    public async Task<Result<bool>> DeleteAsync(string ownerId, Guid id, CancellationToken ct)
    {
        var alert = await alerts.GetAlertAsync(ownerId, id, ct);
        if (alert is null) return Error.NotFound("Rotina");

        await alerts.RemoveAlertAsync(alert, ct);
        await alerts.SaveChangesAsync(ct);
        return true;
    }

    // ----------------------------------------------------------------- execução

    public async Task<Result<JobAlertRunDto>> RunNowAsync(string ownerId, Guid id, CancellationToken ct)
    {
        var alert = await alerts.GetAlertAsync(ownerId, id, ct);
        if (alert is null) return Error.NotFound("Rotina");
        return await RunAsync(alert, ct);
    }

    /// <summary>Roda as rotinas ligadas que ainda não rodaram desde o último horário agendado.</summary>
    public async Task<int> RunDueAsync(CancellationToken ct)
    {
        if (!options.Enabled) return 0;

        var due = await alerts.ListDueAlertsAsync(LastScheduled(clock.GetUtcNow()), ct);
        var ran = 0;
        foreach (var alert in due)
        {
            ct.ThrowIfCancellationRequested();
            await RunAsync(alert, ct);
            ran++;
        }
        if (ran > 0) logger.LogInformation("Rotinas de vagas executadas: {Count}.", ran);
        return ran;
    }

    private async Task<JobAlertRunDto> RunAsync(JobAlert alert, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var query = new JobSearchQuery(alert.Keywords, alert.Location, false, 1, alert.Workplace, alert.Seniority,
            alert.Contract, alert.MinSalary, alert.LastRunAt is null ? FirstRunDays : NextRunsDays, alert.SourceList);

        var search = await tracker.SearchAsync(alert.OwnerId, query, ct);
        if (!search.IsSuccess)
        {
            alert.MarkRun(now, 0, search.Error.Message);
            await alerts.SaveChangesAsync(ct);
            return new JobAlertRunDto(alert.Id, 0, 0, search.Error.Message);
        }

        // Vaga já salva nas candidaturas não volta como novidade.
        var candidates = search.Value!.Results
            .Where(r => r.SavedJobId is null && !string.IsNullOrWhiteSpace(r.Job.Url))
            .Select(r => (Job: r.Job, Key: JobTrackerService.DedupeKey(r.Job)))
            .Where(c => c.Key.Length > 1)
            .DistinctBy(c => c.Key)
            .ToList();
        var known = await alerts.ExistingKeysAsync(alert.OwnerId, candidates.Select(c => c.Key).ToList(), ct);

        var fresh = candidates
            .Where(c => !known.Contains(c.Key))
            .Take(Math.Max(1, options.MaxNewPerRun))
            .Select(c => JobAlertMatch.Create(alert.OwnerId, alert.Id, c.Job.Source, c.Job.ExternalId, c.Key,
                c.Job.Title, c.Job.Company, c.Job.Location, c.Job.IsRemote, c.Job.Workplace, c.Job.Seniority,
                c.Job.Contract, c.Job.Salary, c.Job.Url, c.Job.Description, c.Job.PublishedAt, now))
            .ToList();

        var failed = search.Value.Sources.Where(s => s.Error is not null).Select(s => s.Source.ToString()).ToList();
        var error = failed.Count > 0 ? $"Sem resposta de: {string.Join(", ", failed)}." : null;

        await alerts.AddMatchesAsync(fresh, ct);
        alert.MarkRun(now, fresh.Count, error);
        await alerts.SaveChangesAsync(ct);
        return new JobAlertRunDto(alert.Id, fresh.Count, candidates.Count, error);
    }

    // ----------------------------------------------------------------- vagas encontradas

    public async Task<IReadOnlyList<JobAlertMatchDto>> ListMatchesAsync(string ownerId, AlertMatchStatus? status, Guid? alertId,
        CancellationToken ct) =>
        (await alerts.ListMatchesAsync(ownerId, status, alertId, 300, ct)).Select(JobAlertMatchDto.From).ToList();

    public async Task<Result<JobAlertMatchDto>> SetMatchStatusAsync(string ownerId, Guid id, AlertMatchStatus status, CancellationToken ct)
    {
        var match = await alerts.GetMatchAsync(ownerId, id, ct);
        if (match is null) return Error.NotFound("Vaga");

        match.SetStatus(status);
        await alerts.SaveChangesAsync(ct);
        return JobAlertMatchDto.From(match);
    }

    public Task<int> MarkAllSeenAsync(string ownerId, CancellationToken ct) => alerts.MarkAllSeenAsync(ownerId, ct);

    // ----------------------------------------------------------------- agenda

    /// <summary>Último horário agendado (hoje às <c>Hour</c> no fuso configurado, ou ontem se ainda não chegou).</summary>
    public DateTimeOffset LastScheduled(DateTimeOffset now)
    {
        var zone = Zone();
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var today = new DateTime(local.Year, local.Month, local.Day, Math.Clamp(options.Hour, 0, 23), 0, 0, DateTimeKind.Unspecified);
        var scheduled = new DateTimeOffset(today, zone.GetUtcOffset(today));
        // Sempre em UTC: o Npgsql só grava DateTimeOffset com offset 0 em 'timestamp with time zone'.
        return (scheduled <= now ? scheduled : scheduled.AddDays(-1)).ToUniversalTime();
    }

    public DateTimeOffset NextRun(DateTimeOffset now) => LastScheduled(now).AddDays(1);

    private TimeZoneInfo Zone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(options.TimeZone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT");
        }
    }

    private JobAlertDto ToDto(JobAlert alert, int newCount) =>
        JobAlertDto.From(alert, newCount, alert.Enabled && options.Enabled ? NextRun(clock.GetUtcNow()) : null);
}
