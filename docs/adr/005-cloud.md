# ADR-005: Mapeamento para nuvem (AWS e Azure)

**Status:** proposto

O código não depende de um provedor de nuvem: tudo passa por portas e configuração.

| Componente | AWS | Azure |
|---|---|---|
| Kubernetes | EKS | AKS |
| Registro de imagens | ECR | ACR |
| PostgreSQL | RDS for PostgreSQL | Azure Database for PostgreSQL |
| Redis | ElastiCache | Azure Cache for Redis |
| Kafka | MSK | Event Hubs (protocolo Kafka) |
| MongoDB | DocumentDB | Cosmos DB for MongoDB |
| LLM | Bedrock | Azure OpenAI |
| Segredos | Secrets Manager | Key Vault |
| Identidade (OAuth) | Cognito | Entra ID |

Para um MVP com custo baixo na AWS: EKS com nós spot (ou ECS Fargate), RDS t4g.micro e ElastiCache t4g.micro.
