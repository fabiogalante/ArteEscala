# 🚀 ArteEscala — APIs de Alta Performance em .NET

**Projeto prático do eBook "A Arte da Escala: Construindo APIs de Alta Performance em .NET"**

> Sistema de processamento de confirmações de pagamento em larga escala, utilizando arquitetura desacoplada, mensageria com AWS SQS e boas práticas de alta performance.

**Autor:** Fabio Galante Mans — [www.aprendadotnet.com.br](https://www.aprendadotnet.com.br)

---

## 📐 Arquitetura

```
┌─────────────┐     ┌──────────────┐     ┌─────────────────┐     ┌──────────┐
│   Cliente    │────▶│  API (.NET)  │────▶│  Fila (SQS /    │────▶│  Worker  │
│  (HTTP POST) │     │  HTTP 202    │     │  In-Memory)     │     │  (.NET)  │
└─────────────┘     └──────────────┘     └─────────────────┘     └────┬─────┘
                           │                      │                     │
                           │                      │                     ▼
                           │                      │              ┌──────────┐
                           │                      │              │  SQLite / │
                           │                      │              │  PostgreSQL│
                           │                      ▼              └──────────┘
                           │               ┌──────────┐
                           │               │   DLQ    │
                           │               │ (falhas)  │
                           │               └──────────┘
                           ▼
                    ┌──────────────┐
                    │  Swagger UI  │
                    │  /swagger    │
                    └──────────────┘
```

O projeto segue **Clean Architecture** com separação clara de responsabilidades:

| Camada | Projeto | Responsabilidade |
|--------|---------|------------------|
| **Domain** | `ArteEscala.Domain` | Entidades, enums, interfaces (sem dependências externas) |
| **Application** | `ArteEscala.Application` | Regras de negócio, handlers, DTOs, validações |
| **Infrastructure** | `ArteEscala.Infrastructure` | AWS SQS, EF Core, Polly, Serilog, OpenTelemetry |
| **API** | `ArteEscala.API` | Controllers, middlewares, configuração do host |
| **Worker** | `ArteEscala.Worker` | Consumidor SQS, processador DLQ |

---

## 🛠️ Tecnologias

| Tecnologia | Versão | Propósito |
|------------|--------|-----------|
| .NET | 8.0 | Runtime e SDK |
| ASP.NET Core | 8.0 | Web API |
| AWS SQS SDK | 3.7.x | Mensageria |
| Polly | 8.x | Resiliência (retry, circuit breaker) |
| Serilog | 4.x | Logs estruturados (JSON) |
| Entity Framework Core | 8.0 | ORM / Persistência |
| SQLite | — | Banco local (substituível por PostgreSQL) |
| OpenTelemetry | 1.9 | Tracing distribuído |
| FluentValidation | 11.x | Validação de entrada |
| xUnit + Moq + FluentAssertions | — | Testes |
| Docker | — | Containerização |

---

## ⚡ Funcionalidades Implementadas

### ✅ API de Entrada
- `POST /api/confirmacao` — Recebe confirmação individual (retorna 202 Accepted)
- `POST /api/confirmacao/lote` — Recebe lote de até 100 confirmações (batching)
- `GET /api/confirmacao/{mensagemId}` — Consulta status de processamento
- `GET /api/ping` — Health check simples
- `GET /health` — Health check com verificação do banco

### ✅ Produtor (Publisher)
- Envio individual e em lote para SQS
- Propagação de TraceId para tracing distribuído
- Logging estruturado em cada envio

### ✅ Consumidor (Worker)
- `BackgroundService` com loop contínuo
- Long polling (20s) para eficiência
- Controle de concorrência com `SemaphoreSlim` (configurável)
- Encerramento gracioso (aguarda mensagens em processamento)

### ✅ Idempotência
- Verificação por `IdMensagem` antes do processamento
- Índice UNIQUE no banco como segunda camada de proteção
- Mensagens duplicadas são logadas e ignoradas

### ✅ Resiliência (Polly v8)
- Retry com exponential backoff + jitter
- Circuit Breaker (abre após 50% de falhas em 30s)
- Pipeline combinado: retry → circuit breaker → timeout

### ✅ Dead Letter Queue
- Processador dedicado (`DlqProcessorService`)
- Análise e reprocessamento automático de mensagens recuperáveis
- Logging de auditoria para mensagens descartadas

### ✅ Observabilidade
- Serilog com formato JSON compacto (Console + Arquivo rotativo)
- `CorrelationId` em cada request (propagado via header `X-Correlation-Id`)
- OpenTelemetry com tracing distribuído (produtor → fila → consumidor)
- Métricas customizadas: throughput, latência, falhas, duplicatas

---

## 🚀 Como Executar

### Pré-requisitos
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- (Opcional) [Docker](https://www.docker.com/) para execução containerizada
- (Opcional) Conta AWS com SQS configurado

### 1. Clonar e restaurar

```bash
git clone https://github.com/seu-usuario/arte-escala.git
cd arte-escala

dotnet restore
```

### 2. Executar localmente (fila in-memory)

O projeto já vem configurado com `SQS:UseLocalQueue = true`, que utiliza uma fila in-memory baseada em `System.Threading.Channels`. Não é necessário ter conta AWS para testar.

**Terminal 1 — API:**
```bash
cd src/ConfirmacaoAPI
dotnet run
```
A API estará disponível em `http://localhost:5000`. Acesse `http://localhost:5000/swagger` para a documentação interativa.

**Terminal 2 — Worker:**
```bash
cd src/Worker
dotnet run
```

### 3. Testar endpoints

**Enviar uma confirmação:**
```bash
curl -X POST http://localhost:5000/api/confirmacao \
  -H "Content-Type: application/json" \
  -d '{
    "pagamentoId": "550e8400-e29b-41d4-a716-446655440000",
    "valor": 250.00,
    "moeda": "BRL",
    "origemPagamento": "PIX"
  }'
```

**Resposta esperada (HTTP 202):**
```json
{
  "mensagemId": "a1b2c3d4-...",
  "status": "EmProcessamento",
  "recebidoEm": "2026-03-22T10:30:00Z"
}
```

**Enviar lote:**
```bash
curl -X POST http://localhost:5000/api/confirmacao/lote \
  -H "Content-Type: application/json" \
  -d '{
    "confirmacoes": [
      { "pagamentoId": "11111111-1111-1111-1111-111111111111", "valor": 100, "moeda": "BRL", "origemPagamento": "PIX" },
      { "pagamentoId": "22222222-2222-2222-2222-222222222222", "valor": 200, "moeda": "USD", "origemPagamento": "CartaoCredito" },
      { "pagamentoId": "33333333-3333-3333-3333-333333333333", "valor": 300, "moeda": "EUR", "origemPagamento": "TED" }
    ]
  }'
```

**Consultar status:**
```bash
curl http://localhost:5000/api/confirmacao/{mensagemId}
```

### 4. Simular carga

```bash
cd scripts/LoadTest
dotnet run
```

O script envia 1.000 requisições com 50 de concorrência e exibe métricas detalhadas de throughput e latência (p50, p95, p99).

---

## ☁️ Configuração com AWS SQS

### 1. Criar as filas no AWS Console

**Fila principal (Standard):**
- Nome: `confirmacoes-pagamento`
- Tipo: Standard
- Visibility Timeout: 60 segundos
- Message Retention: 4 dias

**Dead Letter Queue:**
- Nome: `confirmacoes-pagamento-dlq`
- Tipo: Standard
- Message Retention: 14 dias

**Configurar Redrive Policy na fila principal:**
- Dead Letter Queue: `confirmacoes-pagamento-dlq`
- Maximum Receives: 5

### 2. Configurar credenciais AWS

**Opção A — Variáveis de ambiente (recomendado para containers):**
```bash
export AWS_ACCESS_KEY_ID=your-access-key
export AWS_SECRET_ACCESS_KEY=your-secret-key
export AWS_DEFAULT_REGION=us-east-1
```

**Opção B — Arquivo de credenciais (desenvolvimento local):**
```ini
# ~/.aws/credentials
[default]
aws_access_key_id = your-access-key
aws_secret_access_key = your-secret-key
```

### 3. Atualizar appsettings.json

```json
{
  "SQS": {
    "UseLocalQueue": false,
    "QueueUrl": "https://sqs.us-east-1.amazonaws.com/123456789012/confirmacoes-pagamento",
    "DlqUrl": "https://sqs.us-east-1.amazonaws.com/123456789012/confirmacoes-pagamento-dlq"
  },
  "AWS": {
    "Region": "us-east-1"
  }
}
```

Ou via variáveis de ambiente:
```bash
export SQS__UseLocalQueue=false
export SQS__QueueUrl=https://sqs.us-east-1.amazonaws.com/123456789012/confirmacoes-pagamento
export AWS__Region=us-east-1
```

---

## 🐳 Docker

### Build e execução individual

```bash
# API
docker build -t arteescala-api -f Dockerfile.api .
docker run -p 5000:8080 -e SQS__UseLocalQueue=true arteescala-api

# Worker
docker build -t arteescala-worker -f Dockerfile.worker .
docker run -e SQS__UseLocalQueue=true arteescala-worker
```

### Docker Compose (API + Worker)

```bash
docker-compose up --build
```

A API ficará disponível em `http://localhost:5000`.

---

## 🧪 Testes

### Executar todos os testes

```bash
dotnet test
```

### Apenas testes unitários

```bash
dotnet test tests/UnitTests
```

### Apenas testes de integração

```bash
dotnet test tests/IntegrationTests
```

### Cobertura dos testes

| Categoria | Cenários |
|-----------|----------|
| **Entidade Confirmacao** | Criação, validação de valor, transição de status |
| **ConfirmacaoHandler** | Processamento, idempotência, verificação de ID |
| **Validators** | Moedas, valores, origens, campos obrigatórios |
| **API Endpoints** | POST 202, POST 400, GET 404, lote, ping, health |

---

## 📁 Estrutura de Pastas

```
ArteEscala/
├── src/
│   ├── Domain/                         # Camada de domínio (zero dependências)
│   │   ├── Entities/
│   │   │   ├── Confirmacao.cs          # Entidade principal (DDD)
│   │   │   └── MensagemConfirmacao.cs  # Envelope de mensageria
│   │   ├── Enums/
│   │   │   └── StatusConfirmacao.cs
│   │   └── Interfaces/
│   │       ├── IConfirmacaoRepository.cs
│   │       └── IFilaMensageria.cs      # Abstração da fila
│   │
│   ├── Application/                    # Regras de negócio
│   │   ├── DTOs/
│   │   │   └── ConfirmacaoDTOs.cs      # Request/Response records
│   │   ├── Handlers/
│   │   │   └── ConfirmacaoHandler.cs   # Processamento + idempotência
│   │   ├── Interfaces/
│   │   │   └── IApplicationServices.cs
│   │   ├── Services/
│   │   │   ├── ConfirmacaoPublisher.cs # Produtor de mensagens
│   │   │   └── ConfirmacaoQueryService.cs
│   │   └── Validators/
│   │       └── ConfirmacaoValidators.cs # FluentValidation
│   │
│   ├── Infrastructure/                 # Implementações concretas
│   │   ├── Extensions/
│   │   │   └── ServiceCollectionExtensions.cs  # DI centralizada
│   │   ├── Messaging/
│   │   │   ├── SqsProdutor.cs          # Produtor AWS SQS (batch)
│   │   │   └── FilaInMemory.cs         # Fila local (Channels)
│   │   ├── Observability/
│   │   │   └── ConfirmacaoMetrics.cs   # Métricas OpenTelemetry
│   │   ├── Persistence/
│   │   │   ├── AppDbContext.cs          # EF Core + SQLite
│   │   │   └── ConfirmacaoRepository.cs
│   │   └── Resilience/
│   │       └── ResilienciaPolicies.cs   # Polly v8 pipelines
│   │
│   ├── ConfirmacaoAPI/                 # ASP.NET Core Web API
│   │   ├── Controllers/
│   │   │   └── ConfirmacaoController.cs
│   │   ├── Program.cs                  # Ponto de entrada
│   │   └── appsettings.json
│   │
│   └── Worker/                         # Consumidor BackgroundService
│       ├── Consumers/
│       │   ├── SqsConsumerService.cs   # Consumidor principal
│       │   └── DlqProcessorService.cs  # Processador da DLQ
│       ├── Program.cs
│       └── appsettings.json
│
├── tests/
│   ├── UnitTests/                      # xUnit + Moq + FluentAssertions
│   │   ├── Handlers/
│   │   │   ├── ConfirmacaoHandlerTests.cs
│   │   │   └── ConfirmacaoEntityTests.cs
│   │   └── Services/
│   │       └── ConfirmacaoValidatorTests.cs
│   └── IntegrationTests/              # WebApplicationFactory
│       └── ConfirmacaoApiTests.cs
│
├── scripts/
│   ├── load-test.cs                    # Script de teste de carga
│   └── LoadTest/                       # Projeto Console para carga
│
├── Dockerfile.api
├── Dockerfile.worker
├── docker-compose.yml
├── global.json
├── .gitignore
└── ArteEscala.sln
```

---

## ⚙️ Configurações Importantes

| Chave | Padrão | Descrição |
|-------|--------|-----------|
| `SQS:UseLocalQueue` | `true` | `true` = fila in-memory, `false` = AWS SQS |
| `SQS:QueueUrl` | — | URL da fila SQS principal |
| `SQS:DlqUrl` | — | URL da Dead Letter Queue |
| `SQS:MaxConcurrency` | `20` | Máximo de mensagens processadas em paralelo |
| `SQS:WaitTimeSeconds` | `20` | Tempo de long polling (máx: 20s) |
| `SQS:MaxNumberOfMessages` | `10` | Mensagens por chamada ReceiveMessage (máx: 10) |
| `SQS:VisibilityTimeoutSeconds` | `60` | Tempo antes da mensagem voltar à fila |
| `AWS:Region` | `us-east-1` | Região AWS |
| `ConnectionStrings:DefaultConnection` | SQLite local | Connection string do banco |

---

## 📚 Correspondência com o eBook

| Capítulo do eBook | Implementação no Projeto |
|-------------------|--------------------------|
| **Cap. 1:** Fundamentos de Alta Performance | `ServerGC`, Kestrel configurado, `async/await` correto em todo o código |
| **Cap. 2:** Desacoplando para Escalar | `ConfirmacaoController` (HTTP 202), `FilaInMemory` (Channels), `BackgroundService` |
| **Cap. 3:** Mundo da Mensageria | `IFilaMensageria`, `ConfirmacaoHandler` (idempotência), índice UNIQUE |
| **Cap. 4:** AWS SQS | `SqsProdutor` (batching), `SqsConsumerService` (long polling, concorrência) |
| **Cap. 5:** Resiliência | `ResilienciaPolicies` (Polly v8), Circuit Breaker, `DlqProcessorService` |
| **Cap. 6:** Observabilidade | Serilog JSON, `ConfirmacaoMetrics`, OpenTelemetry tracing, `CorrelationId` |

---

## 📄 Licença

Este projeto é parte do material educacional do eBook **"A Arte da Escala"** de Fabio Galante Mans.
Uso permitido para fins educacionais e de estudo. Para uso comercial, consulte o autor.

© 2026 Fabio Galante Mans — [www.aprendadotnet.com.br](https://www.aprendadotnet.com.br)
