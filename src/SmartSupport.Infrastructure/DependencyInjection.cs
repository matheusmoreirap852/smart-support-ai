using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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
        services.AddHttpClient<AdzunaJobSearchProvider>(ConfigureJobClient);
        services.AddHttpClient<RemotiveJobSearchProvider>(ConfigureJobClient);
        services.AddHttpClient<ArbeitnowJobSearchProvider>(ConfigureJobClient);
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<AdzunaJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<RemotiveJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<ArbeitnowJobSearchProvider>());
        services.AddHttpClient<GitHubJobSearchProvider>(ConfigureJobClient);
        services.AddHttpClient<JoobleJobSearchProvider>(ConfigureJobClient);
        services.AddHttpClient<CareerjetJobSearchProvider>(ConfigureJobClient);
        services.AddHttpClient<JSearchJobSearchProvider>(ConfigureJobClient);
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<GitHubJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<JoobleJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<CareerjetJobSearchProvider>());
        services.AddTransient<IJobSearchProvider>(sp => sp.GetRequiredService<JSearchJobSearchProvider>());

        // Cache: Redis
        var redis = config.GetConnectionString("Redis");
        if (string.IsNullOrWhiteSpace(redis))
            services.AddDistributedMemoryCache();
        else
            services.AddStackExchangeRedisCache(o =>
            {
                o.Configuration = redis;
                o.InstanceName = "smartsupport:";
            });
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
        client.Timeout = TimeSpan.FromSeconds(10);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SmartSupportJobTracker/1.0");
    }

    private static void UseInMemoryDatabaseFallback(this DbContextOptionsBuilder options) =>
        options.UseInMemoryDatabase("smartsupport");
}
