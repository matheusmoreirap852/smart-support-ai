# SmartSupport AI

Plataforma de **tickets de suporte com triagem por IA**, construída em **.NET 10** com
Clean Architecture, Arquitetura Hexagonal, DDD e Event-Driven Architecture.

Um cliente abre um ticket. A API responde na hora. Em segundo plano, um *worker* consome o evento
`ticket criado`, usa um **LLM** (via Semantic Kernel) para classificar categoria e prioridade e
gera uma resposta sugerida fundamentada na base de conhecimento (**RAG**). Tickets críticos ou com
baixa confiança são marcados para revisão humana. Há ainda um **assistente conversacional multi-turn**
e um **servidor MCP** que expõe os casos de uso como ferramentas para agentes de IA.

> Roda sem nenhuma dependência externa (`dotnet run`): sem connection strings, os adaptadores caem
> para implementações em memória e a IA usa um modo *offline* determinístico. Com `docker compose`,
> sobe tudo de verdade: PostgreSQL, Redis, MongoDB, Kafka, RabbitMQ e Jaeger/Datadog.

> **Guia interativo da arquitetura:** https://matheusmoreirap852.github.io/smart-support-ai/
> Front-end em Angular (pasta [`web/`](web/)) com o mapa dos componentes, o fluxo de um ticket passo a passo
> e a explicação de cada decisão.

---

## Arquitetura

```mermaid
flowchart LR
    C[Cliente / Front] -->|HTTPS + JWT| GW[API Gateway<br/>YARP + rate limit]
    AG[Agente de IA<br/>Claude / VS Code] -->|MCP stdio| MCP[SmartSupport.McpServer]
    GW --> API[SmartSupport.Api<br/>REST + GraphQL]

    subgraph Core [Núcleo - sem dependência de infraestrutura]
      APP[Application<br/>casos de uso + portas]
      DOM[Domain<br/>Ticket aggregate, VOs, eventos]
      APP --> DOM
    end

    API --> APP
    MCP --> APP
    W[SmartSupport.Worker] --> APP

    APP -.porta.-> PG[(PostgreSQL<br/>EF Core)]
    APP -.porta.-> RD[(Redis<br/>cache-aside)]
    APP -.porta.-> MG[(MongoDB<br/>conversas)]
    APP -.porta.-> BUS{{Kafka ou RabbitMQ}}
    APP -.porta.-> AI[SmartSupport.AI<br/>Semantic Kernel + RAG]
    AI --> LLM[OpenAI / Azure OpenAI]

    BUS -->|support.ticket.created.v1| W
    API & W -->|OTLP| OBS[Datadog APM / Jaeger]
```

### Fluxo assíncrono de triagem

```mermaid
sequenceDiagram
    participant C as Cliente
    participant A as API
    participant DB as PostgreSQL
    participant K as Kafka
    participant W as Worker
    participant L as LLM + RAG
    C->>A: POST /api/v1/tickets
    A->>DB: salva Ticket (Open)
    A->>K: TicketCreated
    A-->>C: 201 Created (sem esperar a IA)
    K->>W: consome (consumer group)
    W->>L: 1) classifica (JSON)  2) busca contexto + rascunho
    W->>DB: Ticket.Triage(...) (Triaged)
    W->>K: TicketTriaged (requiresHumanReview)
```

### Estrutura

```
src/
  SmartSupport.Domain          Agregado Ticket, Value Objects, eventos de domínio, Result pattern
  SmartSupport.Application     Casos de uso (portas de entrada) e interfaces (portas de saída)
  SmartSupport.Infrastructure  Adaptadores: EF Core/Postgres, Redis, Kafka, RabbitMQ, MongoDB
  SmartSupport.AI              Semantic Kernel, prompts, embeddings, vector store, triagem e assistente
  SmartSupport.Api             REST (Minimal APIs), GraphQL (Hot Chocolate), JWT, OpenTelemetry
  SmartSupport.Worker          Consumidor de eventos (triagem assíncrona)
  SmartSupport.Gateway         API Gateway com YARP
  SmartSupport.Payments        Microserviço independente de checkout e pagamentos
  SmartSupport.McpServer       Servidor Model Context Protocol (tools para agentes)
tests/SmartSupport.UnitTests   xUnit + NSubstitute + FluentAssertions
web/                           Guia interativo da arquitetura (Angular 20), publicado no GitHub Pages
deploy/k8s                     base (rolling), canary (Argo Rollouts), blue-green
deploy/ci                      Azure DevOps e Jenkins (GitHub Actions em .github/workflows)
docs/adr                       Decisões de arquitetura
```

---

## Onde cada requisito aparece

| Requisito | Onde / como |
|---|---|
| **C# avançado** (async/await, delegates, LINQ) | `async` ponta a ponta com `CancellationToken`; delegates `Func<string, CancellationToken, Task>` no `IEventConsumer`; LINQ na triagem e no vector store; `record`, pattern matching, primary constructors, source-generated regex |
| **APIs REST** | `SmartSupport.Api/Endpoints`: Minimal APIs versionadas (`/api/v1`), ProblemDetails (RFC 9110), OpenAPI + Scalar |
| **Síncrono vs assíncrono** | `POST /tickets` responde 201 e a triagem roda via evento; `POST /tickets/{id}/triage` faz o mesmo de forma síncrona. Ver [ADR-002](docs/adr/002-sincrono-vs-assincrono.md) |
| **Microsserviço vs monolito** | Monolito modular no núcleo, com API, Worker, Gateway e MCP como processos independentes. Ver [ADR-001](docs/adr/001-monolito-modular-vs-microsservicos.md) |
| **Kafka vs RabbitMQ** | Dois adaptadores da mesma porta `IEventBus`, trocados por configuração (`Messaging:Provider`). Ver [ADR-003](docs/adr/003-kafka-vs-rabbitmq.md) |
| **DDD** | `Ticket` como Aggregate Root com invariantes, `CustomerEmail` como Value Object e eventos de domínio traduzidos em eventos de integração |
| **Clean Architecture / Hexagonal** | Domain e Application sem dependências de infraestrutura. Portas em `Application/Abstractions/Ports.cs`, adaptadores em Infrastructure e AI |
| **Observabilidade / APM / Datadog** | OpenTelemetry (traces, métricas e runtime), propagação `traceparent` nas mensagens Kafka, métricas de negócio, exportação OTLP para o Datadog Agent; health checks de liveness/readiness |
| **Testes unitários** | 81 testes: domínio, casos de uso, RAG, triagem, busca de vagas e pagamentos |
| **Cache com Redis** | Cache-aside em `GetTicketHandler`, invalidação na escrita e tolerância a falhas do cache |
| **Containers / Kubernetes** | Dockerfile multi-stage não-root; Deployments, HPA, PDB, probes, KEDA (escala pelo lag do Kafka), Ingress |
| **ORM** | EF Core com Fluent API (sem atributos no domínio), value converters, concorrência otimista (`Version`) e índices |
| **SQL vs NoSQL** | Tickets no PostgreSQL (transacional, relacional); histórico de conversas no MongoDB (documento, append). Ver [ADR-004](docs/adr/004-sql-vs-nosql.md) |
| **Event-Driven** | Tópicos versionados (`support.ticket.*.v1`), consumer idempotente, at-least-once, DLQ no RabbitMQ |
| **CI/CD** | GitHub Actions, Azure DevOps (`deploy/ci/azure-pipelines.yml`) e Jenkins (`deploy/ci/Jenkinsfile`) |
| **OAuth** | API como *resource server* JWT Bearer (OIDC: Entra ID / Keycloak), policies por *scope*; emissor de token só em Development |
| **AWS (básico)** | Postgres → RDS, Redis → ElastiCache, Kafka → MSK, Mongo → DocumentDB, imagens → ECR, cluster → EKS. Ver [ADR-005](docs/adr/005-cloud.md) |
| **LLMs** | OpenAI e Azure OpenAI via Semantic Kernel, com troca por configuração; porta `ITicketTriageService` desacoplada do provedor |
| **NLP aplicado** (embeddings, RAG) | Embeddings (`text-embedding-3-small` ou hashing local), chunking com sobreposição, similaridade de cosseno, *grounding* com citação de fontes |
| **Orquestração** (Semantic Kernel / MCP) | Kernel com chat completion e embedding generator; servidor MCP com tools `open_ticket`, `get_ticket`, `triage_ticket` e `search_knowledge_base` |
| **Prompt engineering** | `SmartSupport.AI/Prompts.cs`: papel, regras, few-shot, saída JSON estrita, cadeia de 2 passos (classificar → rascunhar) e conversa multi-turn com memória |
| **Estratégias de deploy** | Rolling (`deploy/k8s/base`), Canary com análise automática no Datadog (`deploy/k8s/canary`), Blue/Green com virada por selector (`deploy/k8s/blue-green`) |
| **GraphQL** | Hot Chocolate em `/graphql` com queries, mutations e autorização por policy |
| **API Gateway** | YARP com roteamento, rate limiting por cliente, correlation-id e health check ativo dos destinos |

---

## Como rodar

### 1. Só o .NET (tudo em memória)

```bash
dotnet run --project src/SmartSupport.Api
# http://localhost:5080/scalar  (documentação interativa)
```

### 2. Ambiente completo com Docker

```bash
docker compose up -d --build
# Gateway      http://localhost:5000
# Jaeger       http://localhost:16686
# Kafka UI     http://localhost:8085
# RabbitMQ UI  http://localhost:15672
```

Trocar o broker para RabbitMQ: `MESSAGING_PROVIDER=RabbitMq docker compose up -d`.

### 3. Com um LLM real

```bash
export AI_PROVIDER=OpenAI          # ou AzureOpenAI (+ AI_ENDPOINT)
export AI_API_KEY=sk-...
docker compose up -d --build
```

### API hospedada para demonstração

Uma implantação pública temporária pode usar o modo offline e armazenamento em memória. Configure
`ASPNETCORE_ENVIRONMENT=Production`, `Auth__DemoMode=true` e um segredo aleatório com pelo menos
32 bytes em `Auth__DemoTokenKey`, usando o armazenamento de segredos do provedor de nuvem (nunca
adicione esse valor ao repositório). Sem `Auth__Authority` ou o segredo válido, a API não inicia em
produção; o endpoint de emissão de token não funciona sem a chave.

Para obter um JWT, envie a chave somente no cabeçalho `X-Demo-Token-Key` para `POST /auth/dev-token`
com corpo `{}` e use o `access_token` retornado como `Authorization: Bearer <token>`. Os dados ficam
somente em memória e são perdidos quando o container reinicia ou escala para zero; não use esse modo
para dados reais. Para produção, configure um provedor OIDC em `Auth__Authority`.

### Microserviço de pagamentos

`SmartSupport.Payments` é um processo independente: tem API, banco PostgreSQL e migrations próprios e não lê nem grava
nas tabelas da API principal. O primeiro fluxo usa Checkout Pro na conta Mercado Pago do proprietário:

1. Configure serviços e preços fixos em `Payments:Catalog` no servidor. O front-end envia somente `offerId` e e-mail;
   o valor é sempre calculado no servidor.
2. `POST /api/v1/checkouts` recebe um UUID em `Idempotency-Key`, cria o pedido pendente e retorna o link hospedado do checkout.
3. No painel do Mercado Pago, em **Configuração de webhooks**, cadastre `https://<host>/webhooks/mercadopago` com o evento
   **Order (Mercado Pago)** e guarde a assinatura secreta em `MercadoPago:WebhookSecret`. O serviço valida a assinatura e
   consulta a order na API do Mercado Pago (`GET /v1/orders/{id}`); só atualiza o pedido quando pedido, valor, moeda e
   conta recebedora conferem. Notificações repetidas atualizam a mesma transação.
4. `GET /api/v1/admin/orders` e `PUT /api/v1/admin/orders/{id}/fulfillment` exigem `X-Payments-Admin-Key`.
   O serviço só permite iniciar/concluir o atendimento após status aprovado; o atendimento continua manual.
5. O site público mostra as ofertas da API quando `paymentsApiBaseUrl` está preenchido em `web/public/config.json`.
   O valor vazio mantém o checkout desabilitado. Em desenvolvimento local, use `http://localhost:5090`;
   não publique esse endereço local no site hospedado.

O token de acesso, segredo do webhook, chave administrativa e string de conexão são configurações somente do servidor
(em produção, Azure Container App Secrets). Nunca os exponha no Angular ou no repositório. O token define o ambiente:
o de teste do Checkout Pro também começa com `APP_USR-`, igual ao de produção. Confira no painel de qual aba (Teste ou
Produção) ele veio antes de publicar.
O banco de pagamentos deve ser provisionado separadamente; não aponte `ConnectionStrings__Payments` para o banco
principal. Em produção, configure URLs públicas HTTPS, `MercadoPago__CollectorId` e uma chave administrativa forte.

Para desenvolvimento local, adicione ao `Payments:Catalog` em `src/SmartSupport.Payments/appsettings.json` uma oferta
com `Id`, `Name`, `Description` e `UnitAmount`. Em Azure, esses itens podem ser variáveis de configuração como
`Payments__Catalog__0__Id`, `Payments__Catalog__0__Name`, `Payments__Catalog__0__Description` e
`Payments__Catalog__0__UnitAmount`. Configure credenciais e URLs de teste fora do repositório, e rode:

```bash
docker compose up -d payments-postgres
ConnectionStrings__Payments='Host=localhost;Database=smartpayments;Username=smartpayments;Password=smartpayments' \
ASPNETCORE_URLS=http://localhost:5090 dotnet run --project src/SmartSupport.Payments
# http://localhost:5090/swagger
# ou, com docker compose, http://localhost:5090/swagger
```

O callback precisa ser acessível pela internet para o Mercado Pago; em desenvolvimento, use uma URL HTTPS de túnel e
cadastre-a no painel de Webhooks da aplicação. Confirme pagamentos pelo webhook assinado, nunca pelo redirecionamento
do navegador. Veja também a documentação oficial da [API de Orders](https://www.mercadopago.com.br/developers/pt/docs/checkout-pro-orders/overview)
e das [notificações](https://www.mercadopago.com.br/developers/pt/docs/checkout-pro-orders/notifications).

Para testar o fluxo no site local, inicie também o front-end com `npm --prefix web start`.
`paymentsApiBaseUrl` fica automaticamente em `http://localhost:5090` quando o site roda em localhost e o campo
está vazio. O catálogo de demonstração local pode ser mantido no User Secrets do .NET, fora do repositório:

```bash
dotnet user-secrets init --project src/SmartSupport.Payments
dotnet user-secrets set "Payments:Catalog:0:Id" "teste-checkout" --project src/SmartSupport.Payments
dotnet user-secrets set "Payments:Catalog:0:Name" "Teste de pagamento" --project src/SmartSupport.Payments
dotnet user-secrets set "Payments:Catalog:0:Description" "Validação do Checkout Pro em ambiente de teste" --project src/SmartSupport.Payments
dotnet user-secrets set "Payments:Catalog:0:UnitAmount" "1.00" --project src/SmartSupport.Payments
```

Configure `MercadoPago:AccessToken` com o Access Token de teste e `MercadoPago:WebhookSecret` com o segredo do webhook
usando User Secrets ou variáveis de ambiente; não os salve no repositório nem no front-end. A criação do checkout
também exige `SuccessUrl`, `PendingUrl` e `FailureUrl` HTTPS. Para receber o webhook localmente,
use um túnel HTTPS para a porta `5090`, registre `https://<túnel>/webhooks/mercadopago` no painel e configure esse
segredo no serviço. A API permite a origem local `http://localhost:4200`.

### Front-end: autenticação e uso da API

O front-end usa MSAL Browser com Authorization Code + PKCE, armazena o estado da sessão em
`sessionStorage` e nunca recebe a chave de demo. Para habilitar o login:

1. No Microsoft Entra, registre um aplicativo para a API. Em **Expose an API**, defina o URI
   `api://<API_CLIENT_ID>` e crie os escopos delegados `tickets.access` e `jobs.access`.
2. Registre um segundo aplicativo como SPA. Adicione a URI de redirecionamento do site
   (em produção: `https://matheusmoreirap852.github.io/smart-support-ai/`) e conceda as permissões
   delegadas `api://<API_CLIENT_ID>/tickets.access` e `api://<API_CLIENT_ID>/jobs.access`.
3. Configure `web/public/config.json` com o `tenantId`, o `clientId` do aplicativo SPA e os escopos
   completos da API (`apiScope` e `jobsApiScope`). Esses identificadores são públicos; não coloque
   segredos de cliente nesse arquivo.
4. Configure a API com `Auth__Authority=https://login.microsoftonline.com/<TENANT_ID>/v2.0`,
   `Auth__Audience=<API_CLIENT_ID>` (o audience do token v2 é o client ID da API) e
   `Cors__AllowedOrigins__0=https://matheusmoreirap852.github.io`.
   Para desenvolvimento local, permita também `http://localhost:4200`.
5. Publique a API e o front-end. A seção **Tickets** permite entrar, criar tickets e consultar os
   50 mais recentes. A área **Minhas vagas** (`#/vagas`) é descrita
   em [Acompanhamento de vagas](#acompanhamento-de-vagas-minhas-vagas). `tickets.access` autoriza leitura e escrita de tickets;
   `jobs.access` autoriza leitura e escrita de vagas. A API aceita o claim `scp` do Entra e preserva
   os escopos `tickets:read`/`tickets:write` do modo de desenvolvimento.

O armazenamento em memória é apenas para desenvolvimento e perde as vagas quando o processo reinicia.
Antes de habilitar o módulo em uma implantação persistente, configure um banco de dados isolado para
teste e aplique as migrations; não reutilize uma base de produção sem planejamento.

O endpoint público de listagem mostra tickets para qualquer usuário que tenha o escopo de leitura.
Use somente dados de demonstração até implementar autorização por proprietário/fila e persistência
apropriada para o seu modelo de suporte.

### Swagger, Scalar e Postman

| Ferramenta | Endereço | Autenticação |
|---|---|---|
| **Swagger UI** | http://localhost:5000/swagger | `POST /auth/dev-token` → botão **Authorize** → cole o `access_token` |
| **Scalar** | http://localhost:5000/scalar | Campo **Bearer Token** no *Test Request* |
| **Postman** | Importe `postman/SmartSupport.postman_collection.json` e `postman/SmartSupport-Local.postman_environment.json` | Automática: o script da coleção gera e renova o token |

A coleção do Postman encadeia as chamadas: **Abrir ticket** salva o `ticketId` usado em
*Consultar*, *Triar* e *Resolver*, e **Perguntar** salva o `conversationId` usado em *Continuar conversa*.
Também dá para importar direto pela URL do OpenAPI: `http://localhost:5000/openapi/v1.json`.

### Exemplo de uso

```bash
TOKEN=$(curl -s -X POST localhost:5080/auth/dev-token -H "Content-Type: application/json" -d "{}" | jq -r .access_token)

curl -X POST localhost:5080/api/v1/tickets -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"title":"Sistema fora do ar","description":"Erro 500 em produção, todos os usuários afetados","customerEmail":"ops@empresa.com"}'

# Alguns instantes depois: status=Triaged, priority=Critical, requiresHumanReview=true
curl localhost:5080/api/v1/tickets/{id} -H "Authorization: Bearer $TOKEN"

# Assistente com RAG (reutilize o conversationId para continuar a conversa)
curl -X POST localhost:5080/api/v1/assistant/ask -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"conversationId":"c1","question":"Qual o limite de requisições da API?"}'
```

GraphQL:

```graphql
query { tickets(page: 1, pageSize: 10) { title status priority category requiresHumanReview } }
mutation { askAssistant(question: "Como peço reembolso?") { answer sources conversationId } }
```

### Servidor MCP (Claude Desktop, VS Code etc.)

```json
{
  "mcpServers": {
    "smartsupport": {
      "command": "dotnet",
      "args": ["run", "--project", "src/SmartSupport.McpServer"]
    }
  }
}
```

### Testes

```bash
dotnet test
```

---

## Acompanhamento de vagas (Minhas vagas)

Área pessoal em `#/vagas` no front-end e em `/api/v1/jobs` na API para organizar a busca de emprego.
Os dados são separados por usuário (claim `oid`/`sub` do token do Entra ID) e exigem o escopo
`jobs.access` (`tickets.access` também é aceito para tokens emitidos antes desse escopo).

| Tela | O que faz |
|------|-----------|
| Painel | Totais por status, taxa de resposta, próximos passos, candidaturas paradas há mais de 10 dias e dicas do que melhorar |
| Buscar vagas | Busca em várias fontes com filtros de modalidade (remoto/híbrido/presencial), senioridade, contrato (CLT/PJ/estágio), salário mínimo, data e ordenação; "Salvar" ou "Me candidatei" registra a vaga. Vagas de LinkedIn, Gupy etc. entram por "Adicionar vaga por link" |
| Candidaturas | Quadro por status (Salva, Candidatado, Em processo, Entrevista, Aguardando retorno, Oferta, Não aprovado, Desisti) |
| Detalhe | Currículo enviado, data, próximo passo, anotações, histórico e o botão **Analisar currículo** |
| Currículos | Versões do currículo (texto para a análise e link opcional para o PDF) |

**Análise do currículo:** com `AI__Provider=AzureOpenAI` o LLM compara currículo e vaga e devolve aderência,
pontos fortes, palavras-chave que faltam e sugestões. Sem IA configurada (ou se ela falhar) a API usa uma análise
por palavras-chave.

**Fontes de vagas:** `GET /api/v1/jobs/sources` mostra quais estão ativas. As fontes com chave ficam
desligadas até a chave ser configurada (no Container App, como secret referenciado pela variável indicada).

| Fonte | Vagas | Chave | Variável |
|-------|-------|-------|----------|
| Vagas da comunidade no GitHub | Brasil (backend-br, frontendbr, soujava, react-brasil...) | não (opcional `JobSearch__GitHubToken` para mais limite) | `JobSearch__GitHubRepositories__N` |
| Remotive | remotas internacionais | não | |
| Arbeitnow | Europa / remotas | não | |
| Adzuna | Brasil | grátis em https://developer.adzuna.com/ | `JobSearch__AdzunaAppId`, `JobSearch__AdzunaAppKey` |
| Jooble | Brasil (agrega vários sites) | grátis em https://br.jooble.org/api/about | `JobSearch__JoobleApiKey` |
| Careerjet | Brasil (agrega vários sites) | grátis em https://www.careerjet.com.br/partners/api | `JobSearch__CareerjetApiKey` |
| JSearch (RapidAPI) | Google for Jobs: LinkedIn, Indeed, Glassdoor... | plano grátis em https://rapidapi.com/letscrawl/api/jsearch | `JobSearch__JSearchApiKey` |

O LinkedIn não tem API pública de vagas; as vagas dele chegam pelo JSearch. Remotive e Arbeitnow ficam 30 min em
cache, GitHub 10 min e JSearch 1 h.

**Rotinas (Novas vagas):** buscas salvas que rodam sozinhas todo dia às 8h de Brasília (`JobAlerts__Hour`,
`JobAlerts__TimeZone`). Cada execução guarda só as vagas que ainda não tinham aparecido (mesmo título e empresa contam
como a mesma vaga, e o que já está nas candidaturas fica de fora). Na aba **Novas vagas** dá para criar as rotinas
sugeridas de .NET e Angular, rodar na hora, salvar, marcar candidatura ou descartar. A API confere as rotinas
pendentes ao subir e a cada 30 min; como a Container App pode ficar com zero réplicas, o workflow `job-alerts`
acorda a API às 8h (URL na variável de repositório `API_BASE_URL`, opcional).

**Banco:** as tabelas ficam no schema `app` (`resumes`, `job_opportunities`, `job_applications`,
`job_application_events`, `job_alerts`, `job_alert_matches`). No Supabase, o schema `public` é exposto pela Data API; por isso a migration
`JobTracker` também move `tickets` de `public` para `app` e substitui a tabela `public.job_opportunities` da
migration `AddJobOpportunities`: as vagas que existirem nela são copiadas para o novo modelo (etapa vira status,
versão do currículo vai para as anotações) antes de a tabela antiga ser removida. A API aplica as migrations ao
subir (`MigrateAsync`).

## Próximos passos

- Transactional Outbox para garantir a publicação do evento junto com o commit.
- Vector store persistente (pgvector ou Azure AI Search) no lugar do índice em memória.
- Testes de integração com Testcontainers (Postgres, Kafka, Redis).
- Avaliação contínua dos prompts (conjunto de tickets rotulados e métricas de acurácia por versão de prompt).

---

Autor: **Matheus Moreira Pessoa** · [LinkedIn](https://www.linkedin.com/in/matheus-pessoa-80b42a1b6)
