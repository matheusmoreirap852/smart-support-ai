using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartSupport.Application.Jobs;
using SmartSupport.Application.Tickets;

namespace SmartSupport.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IDomainEventPublisher, DomainEventPublisher>();
        services.AddScoped<CreateTicketHandler>();
        services.AddScoped<GetTicketHandler>();
        services.AddScoped<ListTicketsHandler>();
        services.AddScoped<TriageTicketHandler>();
        services.AddScoped<ResolveTicketHandler>();
        services.AddScoped<AskAssistantHandler>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<JobTrackerService>();
        services.AddScoped<JobAlertService>();
        return services;
    }
}
