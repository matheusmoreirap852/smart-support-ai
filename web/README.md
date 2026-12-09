# Guia interativo da arquitetura

Front-end em Angular 20 que explica o SmartSupport AI parte por parte:

- **Mapa do sistema:** cada componente é clicável e mostra o que faz, com quem fala e onde está no código.
- **O caminho de um ticket:** o fluxo assíncrono de triagem, passo a passo.
- **Hexagonal, DDD e eventos:** cada ideia com o trecho do projeto em que aparece.
- **IA, mensageria e persistência:** LLM, RAG e MCP; Kafka e RabbitMQ; PostgreSQL, MongoDB e Redis.

O conteúdo fica em [`src/app/data.ts`](src/app/data.ts) e vem do README, dos ADRs e do código do repositório.
A página é estática: não depende da API para funcionar.

## Rodar localmente

```bash
cd web
npm ci
npm start
# http://localhost:4200
```

## Publicação

O workflow [`.github/workflows/pages.yml`](../.github/workflows/pages.yml) faz o build e publica no GitHub Pages
a cada push na `main` que altere a pasta `web/`.
