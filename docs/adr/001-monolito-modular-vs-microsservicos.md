# ADR-001: Monolito modular no núcleo, processos separados nas bordas

**Status:** aceito

## Contexto
O domínio de suporte é pequeno e coeso (um agregado principal). Microsserviços trazem custo
operacional: rede, consistência eventual entre serviços, observabilidade distribuída e deploys
coordenados. Mas algumas cargas têm perfis muito diferentes: a API é sensível à latência, e a
triagem por IA é lenta, cara e com picos.

## Decisão
- Um **núcleo único** (Domain + Application) compartilhado como biblioteca.
- **Processos separados** onde o perfil de escala ou de deploy é diferente:
  `Api` (latência), `Worker` (throughput, escala pelo lag do Kafka), `Gateway` (borda) e `McpServer` (integração com agentes).
- Fronteiras definidas por portas (hexagonal), o que permite extrair um microsserviço depois sem reescrever regras.

## Consequências
- (+) Deploy e debug simples, com transações locais no banco.
- (+) O Worker escala de forma independente da API.
- (−) API e Worker compartilham o mesmo banco. Se o domínio crescer (ex.: Billing), o próximo passo é dar a cada contexto seu próprio banco e se comunicar só por eventos.
