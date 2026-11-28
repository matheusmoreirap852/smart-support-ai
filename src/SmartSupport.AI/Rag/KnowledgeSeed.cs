using SmartSupport.Application.Abstractions;

namespace SmartSupport.AI.Rag;

/// <summary>Artigos de exemplo da base de conhecimento, indexados na inicialização.</summary>
public static class KnowledgeSeed
{
    public static readonly IReadOnlyList<KnowledgeDocument> Documents =
    [
        new("kb-refund", "Reembolso",
            "Cobranças duplicadas são estornadas automaticamente em até 5 dias úteis após a confirmação do financeiro. " +
            "O cliente deve informar o ID da fatura. Reembolsos de planos anuais são proporcionais aos meses não utilizados."),
        new("kb-password", "Redefinição de senha",
            "Para redefinir a senha, acesse Login > Esqueci minha senha. O link expira em 30 minutos. " +
            "Se o e-mail não chegar, verifique a caixa de spam. Contas com SSO corporativo devem redefinir a senha no provedor de identidade."),
        new("kb-api-limits", "Limites da API",
            "A API pública permite 100 requisições por minuto por token. Ao exceder, a resposta é HTTP 429 com o header Retry-After. " +
            "Clientes Enterprise podem solicitar aumento de limite. Erros 5xx devem ser tentados novamente com backoff exponencial."),
        new("kb-outage", "Incidentes e indisponibilidade",
            "Em caso de indisponibilidade, consulte a página de status. Incidentes críticos têm atualização a cada 30 minutos " +
            "e um post-mortem é publicado em até 5 dias úteis. Tickets sobre indisponibilidade são tratados com prioridade crítica."),
        new("kb-export", "Exportação de dados",
            "Relatórios podem ser exportados em CSV ou XLSX pelo menu Relatórios > Exportar. Exportações acima de 100 mil linhas " +
            "são processadas de forma assíncrona e o link é enviado por e-mail."),
        new("kb-plans", "Planos e upgrade",
            "O upgrade de plano é imediato e cobrado de forma proporcional. O downgrade passa a valer no próximo ciclo. " +
            "Sugestões de novas funcionalidades são registradas no portal de ideias e avaliadas a cada trimestre.")
    ];
}
