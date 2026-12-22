using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SmartSupport.Payments.Configuration;
using SmartSupport.Payments.Endpoints;
using SmartSupport.Payments.Persistence;
using SmartSupport.Payments.Services;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Payments");
if (string.IsNullOrWhiteSpace(connectionString) && !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("ConnectionStrings:Payments precisa apontar para o banco próprio do serviço de pagamentos.");

if (!builder.Environment.IsDevelopment())
{
    var payments = builder.Configuration.GetSection(PaymentOptions.SectionName).Get<PaymentOptions>() ?? new();
    var mercadoPago = builder.Configuration.GetSection(MercadoPagoOptions.SectionName).Get<MercadoPagoOptions>() ?? new();
    var admin = builder.Configuration.GetSection(PaymentsAdminOptions.SectionName).Get<PaymentsAdminOptions>() ?? new();
    if (string.IsNullOrWhiteSpace(mercadoPago.AccessToken))
        throw new InvalidOperationException("Configure o token de acesso do Mercado Pago.");
    if (string.IsNullOrWhiteSpace(mercadoPago.WebhookSecret) || Encoding.UTF8.GetByteCount(mercadoPago.WebhookSecret) < 32)
        throw new InvalidOperationException("Configure o segredo de assinatura do webhook do Mercado Pago.");
    if (string.IsNullOrWhiteSpace(admin.ApiKey) || Encoding.UTF8.GetByteCount(admin.ApiKey) < 32)
        throw new InvalidOperationException("Configure uma chave administrativa forte para o serviço de pagamentos.");
    if (string.IsNullOrWhiteSpace(mercadoPago.CollectorId))
        throw new InvalidOperationException("Configure o CollectorId da conta Mercado Pago recebedora.");
    if (payments.Catalog.Count == 0)
        throw new InvalidOperationException("Configure ao menos um serviço com preço fixo no catálogo.");
    var publicUrls = new[]
    {
        mercadoPago.SuccessUrl,
        mercadoPago.PendingUrl,
        mercadoPago.FailureUrl
    };
    if (publicUrls.Any(url => !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps))
        throw new InvalidOperationException("Configure URLs públicas HTTPS de retorno do checkout.");
}

builder.Services.Configure<PaymentOptions>(builder.Configuration.GetSection(PaymentOptions.SectionName));
builder.Services.Configure<MercadoPagoOptions>(builder.Configuration.GetSection(MercadoPagoOptions.SectionName));
builder.Services.Configure<PaymentsAdminOptions>(builder.Configuration.GetSection(PaymentsAdminOptions.SectionName));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddDbContext<PaymentsDbContext>(options =>
{
    if (!string.IsNullOrWhiteSpace(connectionString))
        options.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable("__EFMigrationsHistory", PaymentsDbContext.Schema));
    else
        options.UseInMemoryDatabase("payments-development-only");
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ServiceCatalog>();
builder.Services.AddScoped<CheckoutService>();
builder.Services.AddScoped<PaymentWebhookService>();
builder.Services.AddHttpClient<MercadoPagoClient>(client =>
{
    client.BaseAddress = new Uri("https://api.mercadopago.com/");
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddProblemDetails();
// O checkout é público: limita as criações por IP para evitar pedidos em massa.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(PaymentEndpoints.CheckoutRateLimit, http =>
        RateLimitPartition.GetFixedWindowLimiter(PaymentEndpoints.ClientIp(http), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1)
        }));
});
builder.Services.AddOpenApi();
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
{
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
}));

var app = builder.Build();
_ = app.Services.GetRequiredService<ServiceCatalog>();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
    if (db.Database.IsRelational())
        await db.Database.MigrateAsync();
    else
        await db.Database.EnsureCreatedAsync();
}

app.UseExceptionHandler();
app.UseCors("Frontend");
app.UseRateLimiter();
app.MapOpenApi();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "SmartSupport Payments API v1");
    options.RoutePrefix = "swagger";
});
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapGet("/health/live", () => Results.Ok("Healthy")).ExcludeFromDescription();
app.MapGet("/health/ready", async (PaymentsDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok("Healthy") : Results.StatusCode(StatusCodes.Status503ServiceUnavailable))
    .ExcludeFromDescription();
app.MapPaymentEndpoints();

app.Run();

public partial class Program;
