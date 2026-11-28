# ADR-004: Persistência poliglota (PostgreSQL + MongoDB + Redis)

**Status:** aceito

| Dado | Armazenamento | Por quê |
|---|---|---|
| Tickets | **PostgreSQL** (EF Core) | Transações ACID, concorrência otimista, consultas com filtro, ordenação e paginação, integridade |
| Histórico de conversas do assistente | **MongoDB** | Documento por conversa, esquema flexível (metadados do LLM variam), escrita por append, sem joins |
| Leitura de tickets | **Redis** (cache-aside, TTL 5 min) | Reduz a carga no banco em leituras repetidas; invalidado em toda escrita |

## Consequências
- (+) Cada dado no modelo que melhor o representa.
- (−) Mais tecnologias para operar. Mitigado com serviços gerenciados e adaptadores em memória para desenvolvimento.
- Cache nunca é fonte da verdade: falhas no Redis só geram warning e a leitura cai no banco.
