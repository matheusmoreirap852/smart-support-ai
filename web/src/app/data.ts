export const REPO = 'https://github.com/matheusmoreirap852/smart-support-ai';

export type Camada = 'entrada' | 'borda' | 'nucleo' | 'adaptador' | 'externo';

export interface No {
  id: string;
  nome: string;
  rotulo: string;
  camada: Camada;
  resumo: string;
  detalhes: string[];
  tecnologias: string[];
  caminho?: string;
  falaCom: string[];
}

export const CAMADAS: { id: Camada; titulo: string; legenda: string }[] = [
  { id: 'entrada', titulo: 'Quem chama', legenda: 'Pessoas e agentes de IA' },
  { id: 'borda', titulo: 'Processos', legenda: 'Sobem e escalam separados' },
  { id: 'nucleo', titulo: 'Núcleo', legenda: 'Regras, sem infraestrutura' },
  { id: 'adaptador', titulo: 'Adaptadores', legenda: 'Implementam as portas' },
  { id: 'externo', titulo: 'Serviços externos', legenda: 'Fora do código' },
];

export const NOS: No[] = [
  {
    id: 'cliente',
    nome: 'Cliente / Front',
    rotulo: 'HTTPS + JWT',
    camada: 'entrada',
    resumo: 'Quem abre e consulta tickets pela API.',
    detalhes: [
      'Toda chamada passa pelo Gateway e leva um token JWT.',
      'A abertura de ticket responde 201 na hora; a triagem chega depois, então o front consulta o ticket de novo para ver o resultado.',
    ],
    tecnologias: ['REST', 'GraphQL', 'JWT'],
    falaCom: ['gateway'],
  },
  {
    id: 'agente',
    nome: 'Agente de IA',
    rotulo: 'MCP via stdio',
    camada: 'entrada',
    resumo: 'Claude Desktop, VS Code ou outro cliente MCP usando o sistema como ferramenta.',
    detalhes: [
      'O agente não chama a API REST. Ele conversa com o servidor MCP, que expõe os casos de uso como ferramentas.',
      'Assim um assistente consegue abrir, consultar e triar tickets durante uma conversa.',
    ],
    tecnologias: ['Model Context Protocol'],
    falaCom: ['mcp'],
  },
  {
    id: 'gateway',
    nome: 'Gateway',
    rotulo: 'YARP',
    camada: 'borda',
    resumo: 'Porta de entrada única na frente da API.',
    detalhes: [
      'Roteia as requisições para a API e aplica rate limiting por cliente.',
      'Acrescenta um correlation-id em cada chamada e verifica a saúde dos destinos.',
    ],
    tecnologias: ['YARP', 'Rate limiting', 'Health check ativo'],
    caminho: 'src/SmartSupport.Gateway',
    falaCom: ['api'],
  },
  {
    id: 'api',
    nome: 'API',
    rotulo: 'REST + GraphQL',
    camada: 'borda',
    resumo: 'Recebe as requisições e chama os casos de uso.',
    detalhes: [
      'Minimal APIs versionadas em /api/v1, com erros no formato ProblemDetails e documentação OpenAPI.',
      'GraphQL em /graphql com queries, mutations e autorização por policy.',
      'Funciona como resource server: valida o JWT e aplica policies por scope.',
    ],
    tecnologias: ['ASP.NET Core', 'Minimal APIs', 'Hot Chocolate', 'Scalar', 'OpenTelemetry'],
    caminho: 'src/SmartSupport.Api',
    falaCom: ['application', 'obs'],
  },
  {
    id: 'mcp',
    nome: 'Servidor MCP',
    rotulo: '4 ferramentas',
    camada: 'borda',
    resumo: 'Expõe os casos de uso como ferramentas para agentes de IA.',
    detalhes: [
      'Ferramentas: open_ticket, get_ticket, triage_ticket e search_knowledge_base.',
      'Reaproveita os mesmos casos de uso da API. Nenhuma regra é reescrita para o agente.',
    ],
    tecnologias: ['Model Context Protocol', '.NET'],
    caminho: 'src/SmartSupport.McpServer',
    falaCom: ['application'],
  },
  {
    id: 'worker',
    nome: 'Worker',
    rotulo: 'Consumidor de eventos',
    camada: 'borda',
    resumo: 'Consome o evento de ticket criado e executa a triagem por IA.',
    detalhes: [
      'Roda separado da API, porque a triagem é lenta e tem picos. No Kubernetes escala pelo lag do Kafka com KEDA.',
      'O handler é idempotente: se o ticket já foi triado, a mensagem repetida é ignorada.',
    ],
    tecnologias: ['Worker Service', 'Consumer group', 'KEDA'],
    caminho: 'src/SmartSupport.Worker',
    falaCom: ['application', 'broker', 'obs'],
  },
  {
    id: 'application',
    nome: 'Application',
    rotulo: 'Casos de uso + portas',
    camada: 'nucleo',
    resumo: 'Orquestra cada caso de uso e define os contratos que a infraestrutura precisa cumprir.',
    detalhes: [
      'Os casos de uso são as portas de entrada: abrir, consultar, triar e resolver ticket.',
      'As interfaces em Abstractions/Ports.cs são as portas de saída: repositório, barramento de eventos, cache, conversas, triagem e base de conhecimento.',
      'Não referencia EF Core, Kafka nem Redis. Só conhece as interfaces.',
    ],
    tecnologias: ['C#', 'Result pattern'],
    caminho: 'src/SmartSupport.Application',
    falaCom: ['domain', 'postgres', 'redis', 'mongo', 'broker', 'ai'],
  },
  {
    id: 'domain',
    nome: 'Domain',
    rotulo: 'Agregado Ticket',
    camada: 'nucleo',
    resumo: 'As regras de negócio, sem dependência de framework.',
    detalhes: [
      'Ticket é o Aggregate Root e protege as próprias invariantes: não dá para triar um ticket resolvido, e a confiança precisa ficar entre 0 e 1.',
      'CustomerEmail é um Value Object que valida o e-mail na criação.',
      'Cada mudança relevante levanta um evento de domínio, como TicketCreated e TicketTriaged.',
    ],
    tecnologias: ['C#', 'DDD'],
    caminho: 'src/SmartSupport.Domain',
    falaCom: [],
  },
  {
    id: 'postgres',
    nome: 'PostgreSQL',
    rotulo: 'EF Core',
    camada: 'adaptador',
    resumo: 'Guarda os tickets.',
    detalhes: [
      'Mapeamento com Fluent API, sem atributos no domínio, e value converters para os Value Objects.',
      'Concorrência otimista com um campo Version e índices para as consultas com filtro e paginação.',
    ],
    tecnologias: ['PostgreSQL 17', 'EF Core'],
    caminho: 'src/SmartSupport.Infrastructure/Persistence',
    falaCom: [],
  },
  {
    id: 'redis',
    nome: 'Redis',
    rotulo: 'Cache-aside',
    camada: 'adaptador',
    resumo: 'Acelera a leitura de tickets.',
    detalhes: [
      'Cache-aside com TTL de 5 minutos, invalidado em toda escrita.',
      'O cache nunca é fonte da verdade: se o Redis falhar, o sistema registra um aviso e lê do banco.',
    ],
    tecnologias: ['Redis 7'],
    caminho: 'src/SmartSupport.Infrastructure/Caching',
    falaCom: [],
  },
  {
    id: 'mongo',
    nome: 'MongoDB',
    rotulo: 'Conversas',
    camada: 'adaptador',
    resumo: 'Guarda o histórico de conversas do assistente.',
    detalhes: [
      'Um documento por conversa, com escrita por append e sem joins.',
      'O esquema flexível acomoda os metadados do LLM, que variam de um provedor para outro.',
    ],
    tecnologias: ['MongoDB 8'],
    caminho: 'src/SmartSupport.Infrastructure/Conversations',
    falaCom: [],
  },
  {
    id: 'broker',
    nome: 'Kafka ou RabbitMQ',
    rotulo: 'Porta IEventBus',
    camada: 'adaptador',
    resumo: 'Transporta os eventos entre a API e o Worker.',
    detalhes: [
      'Dois adaptadores para a mesma porta. A troca é feita por configuração: Messaging:Provider = Kafka ou RabbitMq.',
      'Kafka é o padrão, com tópicos versionados e a chave igual ao id do ticket para manter a ordem.',
      'No RabbitMQ, as mensagens que falham vão para uma DLQ nativa.',
    ],
    tecnologias: ['Apache Kafka 3.9', 'RabbitMQ 4'],
    caminho: 'src/SmartSupport.Infrastructure/Messaging',
    falaCom: ['worker'],
  },
  {
    id: 'ai',
    nome: 'SmartSupport.AI',
    rotulo: 'Semantic Kernel + RAG',
    camada: 'adaptador',
    resumo: 'Implementa a triagem, a base de conhecimento e o assistente.',
    detalhes: [
      'Classifica o ticket com um prompt de saída JSON estrita e depois rascunha a resposta com o contexto recuperado.',
      'RAG com embeddings, chunking com sobreposição e similaridade de cosseno.',
      'Sem chave de API, usa um modo offline determinístico, o que permite rodar e testar sem custo.',
    ],
    tecnologias: ['Semantic Kernel', 'Embeddings', 'Prompts versionados'],
    caminho: 'src/SmartSupport.AI',
    falaCom: ['llm'],
  },
  {
    id: 'llm',
    nome: 'LLM',
    rotulo: 'OpenAI / Azure OpenAI',
    camada: 'externo',
    resumo: 'O modelo de linguagem chamado pela camada de IA.',
    detalhes: [
      'O provedor é escolhido por configuração. O restante do sistema só conhece a porta ITicketTriageService.',
    ],
    tecnologias: ['OpenAI', 'Azure OpenAI'],
    falaCom: [],
  },
  {
    id: 'obs',
    nome: 'Jaeger / Datadog',
    rotulo: 'OTLP',
    camada: 'externo',
    resumo: 'Recebem traces e métricas da API e do Worker.',
    detalhes: [
      'OpenTelemetry gera traces, métricas de runtime e métricas de negócio.',
      'O traceparent viaja dentro das mensagens do Kafka, então o trace continua da API até o Worker.',
    ],
    tecnologias: ['OpenTelemetry', 'Jaeger', 'Datadog APM'],
    caminho: 'src/SmartSupport.Api/Observability',
    falaCom: [],
  },
];

export interface Passo {
  de: string;
  para: string;
  titulo: string;
  texto: string;
  estado: string;
}

export const PASSOS: Passo[] = [
  {
    de: 'Cliente',
    para: 'API',
    titulo: 'O cliente abre o ticket',
    texto: 'POST /api/v1/tickets com título "Sistema fora do ar" e a descrição "Erro 500 em produção, todos os usuários afetados".',
    estado: 'ainda não existe',
  },
  {
    de: 'API',
    para: 'PostgreSQL',
    titulo: 'A API salva o ticket',
    texto: 'Ticket.Open valida os dados, cria o agregado e levanta o evento de domínio TicketCreated.',
    estado: 'Open',
  },
  {
    de: 'API',
    para: 'Kafka',
    titulo: 'A API publica o evento',
    texto: 'O evento de domínio vira o evento de integração support.ticket.created.v1, com o id do ticket como chave.',
    estado: 'Open',
  },
  {
    de: 'API',
    para: 'Cliente',
    titulo: 'A API responde na hora',
    texto: '201 Created, sem esperar a IA. Uma falha ou lentidão do LLM não derruba a abertura de tickets.',
    estado: 'Open',
  },
  {
    de: 'Kafka',
    para: 'Worker',
    titulo: 'O Worker consome o evento',
    texto: 'Consumer group com commit manual do offset depois de processar. A entrega é at-least-once, por isso o handler é idempotente.',
    estado: 'Open',
  },
  {
    de: 'Worker',
    para: 'LLM + RAG',
    titulo: 'A IA classifica e rascunha',
    texto: 'Primeiro prompt: categoria, prioridade e confiança em JSON. Segundo prompt: resposta sugerida usando só os trechos da base de conhecimento.',
    estado: 'Open',
  },
  {
    de: 'Worker',
    para: 'PostgreSQL',
    titulo: 'O Worker aplica a triagem',
    texto: 'Ticket.Triage grava categoria, prioridade, confiança e a resposta sugerida, e levanta TicketTriaged.',
    estado: 'Triaged · Critical',
  },
  {
    de: 'Worker',
    para: 'Kafka',
    titulo: 'O resultado vira um novo evento',
    texto: 'TicketTriaged sai com requiresHumanReview = true, porque tickets críticos ou com confiança abaixo de 0,7 vão para revisão humana.',
    estado: 'Triaged · revisão humana',
  },
];

export const ATORES = ['Cliente', 'API', 'PostgreSQL', 'Kafka', 'Worker', 'LLM + RAG'];

export interface Ideia {
  id: string;
  titulo: string;
  frase: string;
  pontos: string[];
  arquivo: string;
  codigo: string;
}

export const IDEIAS: Ideia[] = [
  {
    id: 'hexagonal',
    titulo: 'Hexagonal',
    frase: 'O núcleo define os contratos. A infraestrutura se adapta a eles.',
    pontos: [
      'Domain e Application não referenciam banco, cache nem mensageria.',
      'Cada dependência externa entra por uma porta (interface) e é implementada por um adaptador.',
      'Por isso o projeto roda só com dotnet run: sem connection strings, os adaptadores caem para versões em memória.',
      'Trocar Kafka por RabbitMQ é uma linha de configuração, sem tocar nos casos de uso.',
    ],
    arquivo: 'src/SmartSupport.Application/Abstractions/Ports.cs',
    codigo: `/// Barramento de eventos. Adaptadores: Kafka (padrão) ou RabbitMQ.
public interface IEventBus
{
    Task PublishAsync<T>(string topic, string key, T message,
        CancellationToken ct) where T : class;
}

/// Triagem por LLM: classifica categoria, prioridade e sugere uma resposta.
public interface ITicketTriageService
{
    Task<TriageResult> TriageAsync(string title, string description,
        CancellationToken ct);
}`,
  },
  {
    id: 'ddd',
    titulo: 'DDD',
    frase: 'As regras de negócio moram no agregado, não nos controllers.',
    pontos: [
      'Ticket é o Aggregate Root: só ele altera o próprio estado, por métodos como Open, Triage, Resolve e Close.',
      'As invariantes ficam dentro do agregado. Um ticket resolvido ou fechado não pode ser triado.',
      'CustomerEmail é um Value Object: nasce válido ou não nasce.',
      'A regra de revisão humana também é do domínio: prioridade crítica ou confiança abaixo de 0,7.',
    ],
    arquivo: 'src/SmartSupport.Domain/Tickets/Ticket.cs',
    codigo: `public void Triage(TicketCategory category, TicketPriority priority,
    double confidence, string? suggestedResponse = null)
{
    if (Status is TicketStatus.Resolved or TicketStatus.Closed)
        throw new DomainException(
            "Não é possível triar um ticket resolvido ou fechado.");
    if (confidence is < 0 or > 1)
        throw new DomainException("Confiança deve estar entre 0 e 1.");

    Category = category;
    Priority = priority;
    TriageConfidence = confidence;
    SuggestedResponse = suggestedResponse;
    Status = TicketStatus.Triaged;
    Touch();

    Raise(new TicketTriaged(Id, category, priority, confidence));
}`,
  },
  {
    id: 'eventos',
    titulo: 'Eventos',
    frase: 'O que é lento ou pode falhar sai do caminho da requisição.',
    pontos: [
      'O agregado levanta eventos de domínio, que a Application traduz em eventos de integração.',
      'Os tópicos são versionados (support.ticket.created.v1), o que permite evoluir o contrato sem quebrar consumidores.',
      'A entrega é at-least-once, então o consumidor é idempotente.',
      'No RabbitMQ, a mensagem que falha vai para uma fila de mensagens mortas (DLQ).',
      'Próximo passo anotado no projeto: Transactional Outbox, para publicar o evento junto com o commit.',
    ],
    arquivo: 'src/SmartSupport.Domain/Tickets/Ticket.cs',
    codigo: `// Dentro de Ticket.Open(...)
var ticket = new Ticket
{
    Title = title.Trim(),
    Description = description.Trim(),
    CustomerEmail = CustomerEmail.Create(customerEmail),
    Status = TicketStatus.Open,
    Priority = TicketPriority.Medium,
    Category = TicketCategory.Uncategorized,
};

ticket.Raise(new TicketCreated(ticket.Id, ticket.Title,
    ticket.Description, ticket.CustomerEmail.Value));
return ticket;`,
  },
];

export const IA = [
  {
    sigla: 'LLM',
    titulo: 'Triagem em dois prompts',
    texto:
      'O primeiro prompt define o papel, as regras de prioridade e um exemplo, e exige JSON estrito com categoria, prioridade e confiança. O segundo escreve a primeira resposta ao cliente em até 5 frases.',
    itens: ['Semantic Kernel', 'OpenAI ou Azure OpenAI por configuração', 'Prompts versionados (triage-v2)'],
  },
  {
    sigla: 'RAG',
    titulo: 'Respostas presas à base de conhecimento',
    texto:
      'Os documentos são quebrados em trechos com sobreposição e viram embeddings. A busca usa similaridade de cosseno, e o prompt manda usar apenas o contexto recuperado e citar a fonte.',
    itens: ['text-embedding-3-small ou hashing local', 'Chunking com sobreposição', 'Citação de fontes'],
  },
  {
    sigla: 'MCP',
    titulo: 'O sistema como ferramenta de agentes',
    texto:
      'Um servidor Model Context Protocol expõe os casos de uso. Um agente como o Claude Desktop consegue abrir, consultar e triar tickets, ou buscar na base de conhecimento.',
    itens: ['open_ticket', 'get_ticket', 'triage_ticket', 'search_knowledge_base'],
  },
];

export const BROKERS: [string, string, string][] = [
  ['Modelo', 'Log distribuído, particionado e retido', 'Filas com roteamento (exchanges)'],
  ['Consumo', 'O consumidor controla o offset; vários grupos leem o mesmo evento', 'A mensagem é removida após o ack'],
  ['Replay', 'Sim, dentro da retenção', 'Não (exige reenvio)'],
  ['Ordenação', 'Por partição (chave = id do ticket)', 'Por fila, perdida com consumidores concorrentes'],
  ['Roteamento', 'Simples (tópico)', 'Rico (topic, headers, fanout)'],
  ['Erros', 'DLQ manual (tópico de retry)', 'DLQ nativa (dead-letter exchange)'],
  ['Operação', 'Mais complexa, ou gerenciada (MSK, Confluent)', 'Mais simples'],
];

export const DADOS: [string, string, string][] = [
  ['Tickets', 'PostgreSQL', 'Transações ACID, concorrência otimista, filtro, ordenação e paginação'],
  ['Conversas do assistente', 'MongoDB', 'Um documento por conversa, esquema flexível e escrita por append'],
  ['Leitura de tickets', 'Redis', 'Cache-aside com TTL de 5 minutos, invalidado em toda escrita'],
];

export const RODAR = [
  {
    titulo: 'Só o .NET, tudo em memória',
    comando: 'dotnet run --project src/SmartSupport.Api',
    nota: 'Documentação interativa em http://localhost:5080/scalar',
  },
  {
    titulo: 'Ambiente completo com Docker',
    comando: 'docker compose up -d --build',
    nota: 'Sobe PostgreSQL, Redis, MongoDB, Kafka, RabbitMQ, Jaeger e o agente do Datadog',
  },
  {
    titulo: 'Trocar o broker para RabbitMQ',
    comando: 'MESSAGING_PROVIDER=RabbitMq docker compose up -d',
    nota: 'O mesmo código, com outro adaptador',
  },
  {
    titulo: 'Testes',
    comando: 'dotnet test',
    nota: '88 testes unitários: domínio, casos de uso, RAG, triagem, vagas e pagamentos',
  },
];

export const PAINEIS: [string, string][] = [
  ['Gateway', 'localhost:5000'],
  ['Jaeger', 'localhost:16686'],
  ['Kafka UI', 'localhost:8085'],
  ['RabbitMQ', 'localhost:15672'],
];

export const ADRS: [string, string, string][] = [
  ['ADR-001', 'Monolito modular no núcleo, processos separados nas bordas', '001-monolito-modular-vs-microsservicos.md'],
  ['ADR-002', 'Triagem assíncrona por eventos', '002-sincrono-vs-assincrono.md'],
  ['ADR-003', 'Kafka como padrão, RabbitMQ como alternativa', '003-kafka-vs-rabbitmq.md'],
  ['ADR-004', 'Persistência poliglota', '004-sql-vs-nosql.md'],
  ['ADR-005', 'Mapeamento para nuvem (AWS e Azure)', '005-cloud.md'],
];
