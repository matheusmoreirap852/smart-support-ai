# ADR-003: Kafka como padrão, RabbitMQ como alternativa

**Status:** aceito

| Critério | Kafka | RabbitMQ |
|---|---|---|
| Modelo | Log distribuído, particionado e retido | Filas com roteamento (exchanges) |
| Consumo | Consumidor controla o offset; vários grupos leem o mesmo evento | Mensagem removida após o ack |
| Replay | Sim, dentro da retenção | Não (exige reenvio) |
| Ordenação | Por partição (chave = TicketId) | Por fila, perdida com consumidores concorrentes |
| Throughput | Muito alto | Alto |
| Roteamento | Simples (tópico) | Rico (topic, headers, fanout) |
| Erros | DLQ manual (tópico de retry) | DLQ nativa (dead-letter exchange) |
| Operação | Mais complexa (ou gerenciada: MSK, Confluent) | Mais simples |

## Decisão
**Kafka** como padrão: eventos de ticket interessam a vários consumidores (triagem, analytics,
notificações), o replay ajuda a reprocessar com um prompt novo e a ordenação por ticket importa.

**RabbitMQ** implementado na mesma porta `IEventBus` / `IEventConsumer`, com DLQ e prefetch,
para cenários de *work queue* (tarefas com ack individual e roteamento flexível).
Trocar de um para outro é só configuração: `Messaging:Provider = Kafka | RabbitMq`.
