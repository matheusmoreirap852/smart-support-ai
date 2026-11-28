# ADR-002: Triagem assíncrona por eventos

**Status:** aceito

## Contexto
Chamar um LLM leva de 1 a 10 segundos, pode falhar (rate limit, timeout) e custa por token.
Fazer isso dentro do `POST /tickets` aumentaria a latência e acoplaria a disponibilidade da API à do provedor de IA.

## Decisão
- `POST /tickets` persiste o ticket e publica `support.ticket.created.v1`, respondendo **201** imediatamente.
- O **Worker** consome o evento e executa a triagem. O handler é **idempotente** (ignora ticket já triado),
  pois a entrega é *at-least-once* (commit manual do offset após processar).
- Um endpoint síncrono `POST /tickets/{id}/triage` existe para reprocessamento manual e para o MCP.

## Quando usar síncrono
Quando o chamador precisa do resultado para continuar (consulta, validação, resposta imediata ao usuário)
e a operação é rápida e confiável.

## Consequências
- (+) Latência baixa e previsível na API; falhas do LLM não derrubam a abertura de ticket.
- (+) Reprocessamento natural (replay do tópico).
- (−) Consistência eventual: logo após a criação, o ticket aparece como `Open`. O front deve tratar isso (polling, SSE ou WebSocket).
- (−) Publicar após o commit pode perder o evento se o processo cair entre os dois passos. A evolução é um Transactional Outbox.
