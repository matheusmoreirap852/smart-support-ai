using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using MongoDB.Driver;
using SmartSupport.Application.Abstractions;
using SmartSupport.Infrastructure.Caching;
using SmartSupport.Infrastructure.Conversations;
using SmartSupport.Infrastructure.Jobs;
using SmartSupport.Application.Jobs;
using SmartSupport.Infrastructure.Messaging;
using SmartSupport.Infrastructure.Persistence;

namespace SmartSupport.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Liga as portas aos adaptadores conforme a configuração. Sem connection strings,
    /// tudo cai para implementações em memória, e o projeto roda com um único `dotnet run`.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        // SQL: PostgreSQL (ou banco em memória do EF para demo)
        var postgres = config.GetConnectionString("Postgres");
        services.AddDbContext<SupportDbContext>(o =>
        {
            if (string.IsNullOrWhiteSpace(postgres))
                o.UseInMemoryDatabaseFallback();
            else
                o.UseNpgsql(postgres, npg => npg.EnableRetryOnFailure(3));
        });
        services.AddScoped<ITicketRepository, EfTicketRepository>();
        services.AddScoped<IJobTrackerRepository, EfJobTrackerRepository>();
        services.AddScoped<IJobAlertRepository, EfJobAlertRepository>();
        services.AddSingleton(config.GetSection(JobAlertOptions.Section).Get<JobAlertOptions>() ?? new JobAlertOptions());

        // Busca de vagas. Sem chave: Remotive, Arbeitnow e repositórios do GitHub. Com chave gratuita: Adzuna, Jooble, Careerjet e JSearch.
        services.Configure<JobSearchOptions>(config.GetSection(JobSearchOptions.Section));
        services.AddHttpClient<AdzunaJobSearchProvider>(ConfigureJobClient).AddJobSourceResilience();
        services.AddHttpClient<RemotiveJobSearchProvider>(ConfigureJobClient).AddJobSourceResilience();
        services.AddHttpClient<ArbeitnowJobSearchProvider>(ConfigureJobClient).AddJobSourceResilience();
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<AdzunaJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<RemotiveJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<ArbeitnowJobSearchProvider>());
        services.AddHttpClient<GitHubJobSearchProvider>(ConfigureJobClient).AddJobSourceResilience();
        services.AddHttpClient<JoobleJobSearchProvider>(ConfigureJobClient).AddJobSourceResilience();
        services.AddHttpClient<CareerjetJobSearchProvider>(ConfigureJobClient).AddJobSourceResilience();
        services.AddHttpClient<JSearchJobSearchProvider>(ConfigureJobClient).AddJobSourceResilience();
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<GitHubJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<JoobleJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<CareerjetJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<JSearchJobSearchProvider>());

        // Cache: Redis; sem Redis, uma tabela no Postgres (app.cache_entries); sem nenhum dos dois, memória.
        // A Container App escala para zero réplicas: cache só em memória some a cada vez que a API desliga,
        // e as buscas voltariam a gastar a cota diária das fontes (Jooble, Adzuna, JSearch).
        var redis = config.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redis))
            services.AddStackExchangeRedisCache(o =>
            {
                o.Configuration = redis;
                o.InstanceName = "smartsupport:";
            });
        else if (!string.IsNullOrWhiteSpace(postgres))
            services.AddDistributedPostgresCache(o =>
            {
                o.ConnectionString = postgres;
                o.SchemaName = SupportDbContext.Schema;
                o.TableName = "cache_entries";
                o.CreateIfNotExists = true;
                o.ExpiredItemsDeletionInterval = TimeSpan.FromMinutes(30);
            });
        else
            services.AddDistributedMemoryCache();
        services.AddSingleton<ICacheStore, DistributedCacheStore>();

        // NoSQL: MongoDB
        var mongo = config.GetConnectionString("Mongo");
        if (string.IsNullOrWhiteSpace(mongo))
            services.AddSingleton<IConversationStore, InMemoryConversationStore>();
        else
        {
            services.AddSingleton<IMongoClient>(_ => new MongoClient(mongo));
            services.AddSingleton(sp => sp.GetRequiredService<IMongoClient>().GetDatabase("smartsupport"));
            services.AddSingleton<IConversationStore, MongoConversationStore>();
        }

        // Mensageria: Kafka | RabbitMq | InMemory
        services.Configure<MessagingOptions>(config.GetSection(MessagingOptions.Section));
        var provider = config[$"{MessagingOptions.Section}:Provider"] ?? "InMemory";
        switch (provider.ToLowerInvariant())
        {
            case "kafka":
                services.AddSingleton<IEventBus, KafkaEventBus>();
                services.AddSingleton<IEventConsumer, KafkaEventConsumer>();
                break;
            case "rabbitmq":
                services.AddSingleton<IEventBus, RabbitMqEventBus>();
                services.AddSingleton<IEventConsumer, RabbitMqEventConsumer>();
                break;
            default:
                services.AddSingleton<InMemoryEventBus>();
                services.AddSingleton<IEventBus>(sp => sp.GetRequiredService<InMemoryEventBus>());
                services.AddSingleton<IEventConsumer>(sp => sp.GetRequiredService<InMemoryEventBus>());
                break;
        }

        return services;
    }

    private static void ConfigureJobClient(HttpClient client)
    {
        // Os tempos limite por tentativa e total ficam no pipeline de resiliência (AddJobSourceResilience).
        client.Timeout = Timeout.InfiniteTimeSpan;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SmartSupportJobTracker/1.0");
    }

    /// <summary>
    /// Novas tentativas nas fontes de vagas: até 2 a mais, com espera crescente, em falha de rede, timeout
    /// ou resposta 5xx/408. 429 (cota estourada) não é repetido, porque repetir só gastaria mais cota.
    /// Cada tentativa tem até 10 s e a busca inteira na fonte até 25 s.
    /// </summary>
    internal static IHttpClientBuilder AddJobSourceResilience(this IHttpClientBuilder builder)
    {
        builder.AddStandardResilienceHandler(o =>
        {
            o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(10);
            o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(25);
            o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
            o.Retry.MaxRetryAttempts = 2;
            o.Retry.Delay = TimeSpan.FromMilliseconds(500);
            o.Retry.ShouldHandle = args => ValueTask.FromResult(IsTransient(args.Outcome));
        });
        return builder;
    }

    internal static bool IsTransient(Polly.Outcome<HttpResponseMessage> outcome) => outcome switch
    {
        { Exception: HttpRequestException or Polly.Timeout.TimeoutRejectedException } => true,
        { Result: { } response } => (int)response.StatusCode >= 500 || response.StatusCode == System.Net.HttpStatusCode.RequestTimeout,
        _ => false
    };

    private static void UseInMemoryDatabaseFallback(this DbContextOptionsBuilder options) =>
        options.UseInMemoryDatabase("smartsupport");
}
