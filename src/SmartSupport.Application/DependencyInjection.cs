using Microsoft.Extensions.DependencyInjection;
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
        return services;
    }
}
