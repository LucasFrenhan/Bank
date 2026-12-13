# Implementation Plan: Módulo Notificações

**Branch**: `023-modulo-notificacoes` | **Date**: 2026-11-29 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/023-modulo-notificacoes/spec.md` (issue #61, parte da #58)

> **Nota (specs/028-notificacoes-clientes, issue #71)**: depois desta extração, o módulo passou a ter rotas
> (`/api/v1/notificacoes`: lista, contagem de não lidas e marcação de leitura), a notificação ao cliente
> (`notificacoes.notificacoes_cliente`, com retenção de 90 dias no Worker) e consumidores novos
> (`cartoes.fatura-liberada`, `cartoes.lembrete-vencimento-gerado` e `cobranca.emitida`), além dos de
> `transferencia.concluida` e `cobranca.paga`. A notificação de auditoria descrita aqui continua igual.

## Summary

Notificações sai do núcleo antigo para `Modulos/Notificacoes`, no formato da spec 017 com os ajustes
das specs 018 a 022: o módulo (`Bank.Modulos.Notificacoes`, interno) e o contrato (`.Contratos`,
público e vazio). Isso inclui a notificação de auditoria, os dois casos de uso, a verificação de
destinatários, as métricas, os leitores de `transferencia.concluida` e `cobranca.paga` e a
persistência.

RN-01, RN-02 e a ausência de FK já estão atendidas pelas specs 018, 020 e 022 (R2). Ainda falta mover o
código e trocar a forma como a mensageria entrega as mensagens:

1. **Entrada de eventos**: `IManipuladorDeEventos` no Shared Kernel, par da `ISaidaDeEventos`. A base
   de consumo do núcleo antigo passa a usar a `IUnidadeDeTrabalho` compartilhada e entrega cada
   mensagem ao manipulador registrado para a fila (R3 a R5).
2. **Extração**: domínio, casos de uso, métricas, leitores, manipuladores e persistência vão para o
   módulo, com `NotificacoesDbContext` ainda em `public` (R6 a R10).
3. **Hosts e testes** passam a usar o módulo.
4. **Schema `notificacoes`**: o núcleo tira a entidade do modelo sem `DropTable`. O módulo ganha uma
   linha de base vazia e a migration `MoverParaSchemaNotificacoes` (R12).
5. **Documentação e prova final**, com o comentário na #67.

O evento processado e as notificações continuam no mesmo commit, antes do ACK (FR-006). Topologia,
filas, nomes de consumidores, nova tentativa, DLQ, texto das notificações, métricas e logs não mudam.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: as das specs 002 a 022. **Nenhum pacote novo** (R14).

**Storage**: PostgreSQL 18, com o novo schema `notificacoes` (1 tabela e histórico próprio). São 3
migrations:

- 1 do núcleo antigo: `RemoverNotificacoesDoNucleo`, editada para não ter `DropTable`;
- 2 do módulo: `LinhaDeBase` (vazia) e `MoverParaSchemaNotificacoes`.

Em `public` ficam só o outbox e os eventos processados.

**Testing**: xUnit v3, ArchUnitNET, Testcontainers (PostgreSQL e RabbitMQ), `WebApplicationFactory`
e Playwright. Os testes novos e adaptados estão no R13.

**Target Platform**: contêineres Linux (Compose) e SDK local.

**Project Type**: web-service + worker (backend). O frontend não muda.

**Performance Goals**: nenhuma meta nova. Uma entrega continua sendo uma transação com um `INSERT` em
`eventos_processados`, uma consulta de existência, uma consulta a Identidade e um `INSERT` de duas
linhas. O escopo de DI passa a ser criado antes da leitura (custo desprezível).

**Constraints**:

- Topologia, nomes de consumidores, filas de espera, DLQs e política de nova tentativa idênticos
  (FR-005, SC-002).
- Evento processado e notificações no mesmo commit, antes do ACK; duas camadas de idempotência
  (FR-006, SC-005).
- Texto, tipo, canal e destinatário das notificações, medidor, instrumento, dimensão, `EventId`,
  mensagens e campos de log iguais (FR-003, FR-004).
- Lista de exceções vazia, sem emenda na constituição (FR-011).
- Contratos de Transferências e Cobranças e formato dos eventos intocados (FR-012).
- Nenhuma FK, join ou SQL atravessando `notificacoes` (FR-015, FR-016).
- Os testes só mudam referências (FR-019).

**Scale/Scope**:

- 2 projetos novos de produção: `Bank.Modulos.Notificacoes` e `.Contratos` (só o marcador).
- 1 arquivo novo no Shared Kernel: `Aplicacao/EntradaDeEventos.cs`.
- Cerca de 17 arquivos movidos para o módulo:
  - Domain: `NotificacaoAuditoria`, `NotificacaoAuditoriaId`, `TipoNotificacao`, `CanalNotificacao`;
  - Application: `NotificarTransferenciaConcluida`, `NotificarCobrancaPaga`,
    `DestinatariosNotificacao`, 3 abstrações e `MetricasNotificacoes`;
  - Infrastructure: `NotificacaoAuditoriaConfiguracao`, `NotificacoesAuditoriaRepositorio`,
    `LeitorTransferenciaConcluida` (com `LeituraMensagem<T>`) e `LeitorCobrancaPaga`.
- Novos no módulo: `ModuloNotificacoes`, `NotificacoesDbContext`, `ManipuladorDeEvento<T>`, 2
  manipuladores, migrations e `MigracoesNotificacoesNaInicializacao`.
- Núcleo antigo ajustado:
  - mensageria: `ConsumidorEventos` (entrada pelo manipulador e transação pela unidade), os dois
    consumidores (só o descritor da fila) e `MensagemRabbitMq` (novo);
  - persistência: `BankDbContext` sem notificações;
  - os dois `DependencyInjection`.
- Hosts: `RegistroModulos` da API e do Worker, `Program` e `TelemetriaWorker` do Worker.
- 4 histórias.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 5 clarificações; issue #61; branch = pasta | ✅ |
| II. Camadas e testes de arquitetura | Módulo com Domain, Application e Infrastructure. Sem endpoints. Os hosts só registram (MOD-06) | ✅ |
| III. ProblemDetails | Não se aplica: Notificações não tem contrato HTTP | ✅ |
| IV. Integridade financeira | Não movimenta saldo. A atomicidade do consumo (evento processado + notificações) passa a ser da unidade compartilhada, num só commit (R5). Sem saga | ✅ |
| V. Contratos | Eventos `transferencia.concluida` e `cobranca.paga` V1 sem mudança; topologia igual; contrato interno em `contracts/` | ✅ |
| VI. Observabilidade | Mesmo medidor, instrumento, dimensão `papel`, `EventId`, mensagens e campos; spans de consumo iguais. O Worker exporta pelo nome de `ModuloNotificacoes` (R8, R10). Sem nome, descrição nem cartão em logs ou métricas | ✅ |
| VII. Testes; lista que só diminui | Testes de migração, do adaptador, dos manipuladores e da partida sem manipulador (R13). `ExcecoesConhecidas` vazia | ✅ |
| VIII. Módulo com Domain, Application, Infrastructure e contrato; o resto `internal` | Dois projetos. `ModuloNotificacoes` é o único tipo público fora do contrato | ✅ |
| VIII. Só o contrato público de outro módulo | Notificações usa os contratos de Identidade, Transferências e Cobranças. O núcleo antigo e os hosts usam só `ModuloNotificacoes` | ✅ |
| VIII. Dados próprios, sem FK, join nem navegação | Schema `notificacoes`, sem FK para outros schemas (R12) | ✅ |
| VIII. Síncrono na transação quando o IV exige; eventos pelo outbox | Notificações reage a eventos publicados pelo outbox; consulta Identidade pelo contrato | ✅ |
| VIII. Shared Kernel mínimo | **Acréscimo**: `EntradaDeEventos.cs` (`IManipuladorDeEventos`, `MensagemDeEvento`, `LeituraDeEvento`). Justificativa no R3: abstração técnica, sem fila, broker, tipo de evento ou regra de contexto | ✅ |
| Restrições: estrutura `Modulos/<Nome>` | `Modulos/Notificacoes/` | ✅ |
| Restrições: SQL em `.sql` no módulo dono | O módulo não tem SQL puro; `RegistrarEventoProcessado.sql` continua no núcleo (tabela do núcleo) | ✅ |
| Restrições: identificadores tipados | `NotificacaoAuditoriaId` interno; `UsuarioId`, `TransferenciaId` e `CobrancaId` vêm dos contratos; `EventoId` do Shared Kernel | ✅ |
| Restrições: dependência nova justificada | Nenhuma (R14) | ✅ |
| Fluxo: branch e commits | Branch `023-modulo-notificacoes`; Conventional Commits; um commit por etapa | ✅ |

**Gate do Princípio VIII (template)**:

- **Módulo dono**: Notificações.
- **Código novo**: no módulo, mais a abstração de entrada de eventos no Shared Kernel. O núcleo antigo
  só recebe as adaptações exigidas pela extração: a base de consumo entrega ao manipulador e usa a
  unidade compartilhada, e a migration tira a entidade do modelo.
- **Contrato usado pelo núcleo antigo e pelos hosts**: nenhum tipo de negócio; só `ModuloNotificacoes`
  (registro e nome do medidor).
- **Dados**: em `notificacoes`, sem FK, join ou navegação com outros schemas.
- **Comunicação**: consome `transferencia.concluida` e `cobranca.paga` pelo outbox; consulta titulares
  em Identidade pelo contrato. Nenhum evento novo.
- **Shared Kernel**: `EntradaDeEventos.cs`, justificado no R3.
- **Exceções**: nenhuma; a lista continua vazia.

**Resultado pré-pesquisa**: aprovado. **Re-check pós-design**: aprovado. O acréscimo ao Shared Kernel
está justificado no R3 e não precisa de item em Complexity Tracking, porque a constituição o permite
com justificativa.

## Project Structure

### Documentation (this feature)

```text
specs/023-modulo-notificacoes/
├── plan.md
├── research.md                            # R1–R15
├── data-model.md                          # entidade, banco depois da migração, entrada de eventos
├── quickstart.md                          # roteiro de validação (suíte, fronteiras, migração, Worker, e2e, #67)
├── contracts/
│   ├── contrato-publico-notificacoes.md   # contrato vazio e ModuloNotificacoes
│   └── entrada-de-eventos.md              # IManipuladorDeEventos, MensagemDeEvento, LeituraDeEvento
├── checklists/requirements.md
└── tasks.md                               # /speckit-tasks
```

### Source Code (repository root)

```text
docs/desenvolvimento.md                                     # seção de módulos: Notificações; entrada de eventos
src/backend/
├── Bank.slnx                                               # + Modulos/Notificacoes (2)
├── Dockerfile                                              # COPY dos 2 .csproj novos
├── src/
│   ├── SharedKernel/Bank.SharedKernel/Aplicacao/
│   │   └── EntradaDeEventos.cs                             # novo (R3)
│   ├── Modulos/Notificacoes/
│   │   ├── Bank.Modulos.Notificacoes.Contratos/            # só o marcador do assembly (R7)
│   │   └── Bank.Modulos.Notificacoes/
│   │       ├── ModuloNotificacoes.cs                       # Add…, Add…Api (migrations), Add…Worker, NomeMedidor
│   │       ├── Domain/                                     # NotificacaoAuditoria, NotificacaoAuditoriaId,
│   │       │                                               # TipoNotificacao, CanalNotificacao
│   │       ├── Application/                                # Notificacoes/ (2 casos de uso + DestinatariosNotificacao),
│   │       │                                               # Abstracoes/ (3), Observabilidade/MetricasNotificacoes
│   │       └── Infrastructure/
│   │           ├── Mensageria/                             # LeituraMensagem, 2 leitores, ManipuladorDeEvento<T>,
│   │           │                                           # ManipuladorTransferenciaConcluida, ManipuladorCobrancaPaga
│   │           └── Persistencia/                           # NotificacoesDbContext, Configuracoes/, repositório,
│   │                                                       # Migrations/ (LinhaDeBase, MoverParaSchemaNotificacoes),
│   │                                                       # MigracoesNotificacoesNaInicializacao
│   ├── Bank.Domain/Notificacoes/                           # removido (fica só DomainAssemblyMarker)
│   ├── Bank.Application/
│   │   ├── Notificacoes/                                   # removido (módulo)
│   │   ├── Abstracoes/INotifica*.cs                        # removidos (módulo)
│   │   ├── Observabilidade/MetricasNotificacoes.cs         # removido (módulo)
│   │   └── DependencyInjection.cs                          # − AddNotificacoes
│   ├── Bank.Infrastructure/
│   │   ├── Mensageria/ConsumidorEventos.cs                 # entrada pelo manipulador keyed; IUnidadeDeTrabalho (R4, R5)
│   │   ├── Mensageria/ConsumidorNotificacoes*.cs           # só o DescritorFila
│   │   ├── Mensageria/MensagemRabbitMq.cs                  # novo: entrega → MensagemDeEvento
│   │   ├── Mensageria/Leitor*.cs                           # removidos (módulo)
│   │   ├── Persistencia/BankDbContext.cs                   # − DbSet e conversores de Notificações
│   │   ├── Persistencia/NotificacoesAuditoriaRepositorio.cs   # removido (módulo)
│   │   ├── Persistencia/Configuracoes/NotificacaoAuditoriaConfiguracao.cs   # removido (módulo)
│   │   ├── Persistencia/Migrations/                        # + RemoverNotificacoesDoNucleo (editada, vazia)
│   │   └── DependencyInjection.cs                          # − INotificacoesAuditoria
│   ├── Bank.Api/Modulos/RegistroModulos.cs                 # + AddModuloNotificacoes().AddModuloNotificacoesApi()
│   └── Bank.Worker/
│       ├── Modulos/RegistroModulos.cs                      # + AddModuloNotificacoes().AddModuloNotificacoesWorker()
│       ├── Program.cs                                      # − AddNotificacoes
│       └── Observability/TelemetriaWorker.cs               # MeterNotificacoes = ModuloNotificacoes.NomeMedidor
└── tests/
    ├── Bank.ArchitectureTests/                             # PontoDeRegistro, IdentificadoresTipados, carregador
    ├── Bank.UnitTests/                                     # testes de Notificações pelo módulo; MensagemRabbitMqTests,
    │                                                       # ManipuladoresDeEventosTests
    └── Bank.IntegrationTests/                              # MigracaoNotificacoesTests; NotificacoesDbContext nas
                                                            # asserções; dublê de gravação pelo contexto novo
```

**Structure Decision**: é o sexto e último `Modulos/<Nome>` da #58, no formato das specs 018 a 022, e o
primeiro que consome mensagens. Os testes do módulo ficam nos três projetos de teste existentes, com
`InternalsVisibleTo`. Depois desta spec, o núcleo antigo fica só com o cadastro de usuário
(`Bank.Application`), o outbox, os eventos processados e a mensageria técnica (`Bank.Infrastructure`),
e `Bank.Domain` fica vazio.

## Ordem de implementação

Cada etapa vira um commit. Build e suíte ficam verdes ao fim de todas as etapas, exceto a 2, que é
intermediária (ver a etapa 3).

1. **Entrada de eventos** (US2):
   - `EntradaDeEventos.cs` no Shared Kernel;
   - `MensagemRabbitMq` e `ConsumidorEventos` com o manipulador keyed, a verificação na partida e a
     `IUnidadeDeTrabalho`;
   - os dois manipuladores ainda no núcleo antigo, chamando os notificadores de hoje; os leitores
     recebem `MensagemDeEvento`;
   - `MensagemRabbitMqTests`, testes dos leitores pelo auxiliar novo e toda a suíte do Worker
     (idempotência, nova tentativa e DLQ, topologia, rastreamento, broker indisponível) verdes.
2. **Domínio, aplicação e infraestrutura no módulo** (US1, US3):
   - os 2 projetos, `ModuloNotificacoes` e a linha nos dois `RegistroModulos`;
   - `git mv` do domínio, dos casos de uso, das abstrações, das métricas, dos leitores, dos
     manipuladores e da persistência;
   - `NotificacoesDbContext` ainda em `public`, a migration do núcleo `RemoverNotificacoesDoNucleo`
     (editada) e a `LinhaDeBase` vazia do módulo.
3. **Hosts e testes pelo módulo** (US1, US3):
   - `Program` e `TelemetriaWorker` do Worker e os `DependencyInjection` sem Notificações;
   - testes movidos e com as referências novas; `ManipuladoresDeEventosTests`;
   - arquitetura com Notificações.

   **Primeiro ponto verde desde a etapa 1**, porque a etapa 2 torna internos os tipos que o Worker e
   os testes usam.
4. **Schema** (US4):
   - `HasDefaultSchema("notificacoes")` e a migration `MoverParaSchemaNotificacoes`;
   - SQL de preparação dos testes de integração, se algum tocar a tabela depois da migração completa;
   - `MigracaoNotificacoesTests`;
   - `has-pending-model-changes` nos sete contextos.
5. **Documentação e prova final**:
   - `docs/desenvolvimento.md`;
   - roteiro do [quickstart.md](quickstart.md) (Worker, e2e);
   - comentário na #67 (FR-018);
   - checkboxes da #61.

## Complexity Tracking

Nenhum item. O acréscimo ao Shared Kernel está justificado no R3, e não há exceção de fronteira.
