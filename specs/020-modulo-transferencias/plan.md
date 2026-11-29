# Implementation Plan: Módulo Transferências

**Branch**: `020-modulo-transferencias` | **Date**: 2026-11-29 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/020-modulo-transferencias/spec.md` (issue #64, parte da #58)

## Summary

Transferência, limites, consulta por identificador, consulta de destinatário e a contraparte do
extrato saem do núcleo antigo para `Modulos/Transferencias`, no formato da spec 017 com os ajustes
das specs 018 e 019. São dois projetos: `Bank.Modulos.Transferencias` (interno) e `.Contratos`
(público).

A movimentação pelo contrato de Contas e as consultas por Identidade e Contas já existem desde a
spec 019 (RN-01 e RN-02). O trabalho é quebrar o que ainda prende Transferências ao núcleo antigo,
nesta ordem (R1):

1. **O que não é de Transferências sai dela**, ainda no núcleo antigo:
   - `CalendarioBrasilia` vai para o Shared Kernel (R2);
   - `ValorTransferencia` vira `ValorMonetario` no Shared Kernel, e Cobranças ganha
     `DescricaoCobranca` (R3).
2. **Saída de eventos**: `ISaidaDeEventos` no Shared Kernel, implementada pelo núcleo antigo sobre
   `outbox_eventos`, na transação compartilhada. A transferência passa a gravar o evento por ela (R4).
3. **Extração**:
   - contrato com `TransferenciaId` e o formato `TransferenciaConcluidaV1`, de que o leitor de
     Notificações passa a depender (R5, R6);
   - domínio, casos de uso, persistência, métricas e as cinco rotas de `/transferencias` no módulo
     (R7 a R10);
   - `TransferenciasDbContext` com histórico próprio.
4. **Schema `transferencias`**: a migration do núcleo tira a entidade do modelo sem apagar a tabela;
   o módulo tem uma linha de base vazia e `MoverParaSchemaTransferencias`, com trigger de
   imutabilidade próprio (R11).

Contrato HTTP, evento, filas e métricas não mudam.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: as das specs 002 a 019. **Nenhum pacote novo**. O `Bank.SharedKernel.Web`
passa a referenciar `Microsoft.AspNetCore.OpenApi`, que a API já usa (R14).

**Storage**: PostgreSQL 18, com o novo schema `transferencias`: 1 tabela, 1 função, 1 trigger e
histórico próprio. São 3 migrations:

- 1 do núcleo antigo: `RemoverTransferenciasDoNucleo` (editada, sem `DropTable`);
- 2 do módulo: `LinhaDeBase` (vazia) e `MoverParaSchemaTransferencias`.

O outbox (`outbox_eventos`) e `eventos_processados` continuam em `public`.

**Testing**: xUnit v3, ArchUnitNET, Testcontainers, `WebApplicationFactory`, Vitest e Playwright. Os
testes novos e os adaptados estão no R13.

**Target Platform**: contêineres Linux (Compose) e SDK local.

**Project Type**: web-service + worker (backend). O frontend não muda (os e2e só usam HTTP para
transferências; R12).

**Performance Goals**: nenhuma meta nova. As consultas são as mesmas, agora sobre
`transferencias.transferencias`. A gravação do evento continua sendo um `INSERT` na mesma transação.

**Constraints**:

- Contrato HTTP, evento (formato, tipo, versão, fila), métricas e logs idênticos (FR-003, FR-005,
  FR-010, SC-002), com o OpenAPI comparado normalizado.
- Lista de exceções vazia, sem emenda na constituição (FR-014).
- Transferência atômica e idempotente, com a mesma ordem de bloqueio e o limite diário sob o
  bloqueio da origem (FR-006 a FR-009, Princípio IV).
- Transferências imutáveis antes e depois da migração; os triggers de Cartões continuam ativos
  (FR-021).
- Nenhuma FK, join ou SQL atravessando `transferencias` (FR-020, FR-022).
- Os testes só mudam referências, exceto os de unidades divididas (FR-024).

**Scale/Scope**:

- 2 projetos novos de produção: `Bank.Modulos.Transferencias` e `.Contratos`.
- Cerca de 20 arquivos movidos para o módulo:
  - Domain: `Transferencia` (com o evento de domínio), `ErrosTransferencia`, `LimitesTransferencia`,
    `DescricaoTransferencia`;
  - Application: os 5 casos de uso, `LimitesTransferenciaOptions`, `MetricasTransferencias` e as
    abstrações (`ITransferenciaRepositorio`, `IUnidadeDeTransferencia`, `IExtratoConsultas`);
  - Infrastructure: `TransferenciaConfiguracao`, `TransferenciaRepositorio`, `ExtratoConsultas`,
    `UnidadeDeTransferencia`, `TransferenciasDbContext`, migrations e SQL do trigger;
  - Endpoints: `TransferenciasEndpoints`.
- Shared Kernel: `CalendarioBrasilia`, `ValorMonetario`, `ISaidaDeEventos`, `EventoDeIntegracao`,
  `ErrosIdempotencia.Titulos` e `EndpointsIdempotentes`.
- Núcleo antigo ajustado: `Cobranca`, `EmitirCobranca`, 7 usos do calendário, `EventoOutbox`,
  `SaidaDeEventosOutbox` (nova), `LeitorTransferenciaConcluida`, `CobrancaPagaV1`,
  `NotificacaoTransferencia`, `NotificarTransferenciaConcluida`, `BankDbContext`, os dois
  `DependencyInjection`, `ResultadoHttpExtensions`, `EndpointsComuns` e os endpoints de Cobranças,
  Faturas e Recebíveis (cabeçalho de idempotência).
- 5 histórias.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 3 clarificações; issue #64; branch = pasta. As precisões do plano na spec estão no R15 e entram no mesmo PR | ✅ |
| II. Camadas e testes de arquitetura | Módulo com Domain, Application, Infrastructure e Endpoints (MOD-04). O endpoint do módulo só transporta. Os hosts só registram (MOD-06) | ✅ |
| III. ProblemDetails | `type`, status, `detail` e títulos iguais. Os títulos de transferência vão para o módulo; o de `idempotencia-divergente`, para o Shared Kernel (R7) | ✅ |
| IV. Integridade financeira | Débito e crédito por Contas na unidade compartilhada (já desde a 019). Transferência e evento no mesmo commit, agora por `ISaidaDeEventos` (R4). Ordem de bloqueio, `ReadCommitted`, idempotência e limite diário sob bloqueio mantidos. Imutabilidade com trigger próprio (R11). Sem saga | ✅ |
| V. Contratos | OpenAPI semanticamente idêntico; formato V1 do evento igual byte a byte; contrato interno em `contracts/contrato-publico-transferencias.md` | ✅ |
| VI. Observabilidade | Mesmo medidor, instrumentos e tags; mesmos logs; `trace_parent` do outbox capturado como hoje (R4, R8) | ✅ |
| VII. Testes; lista que só diminui | Testes de migração, de saída de eventos, de contrato HTTP e de formato do evento (R13). `ExcecoesConhecidas` vazia | ✅ |
| VIII. Módulo com Domain, Application, Infrastructure e contrato; o resto `internal` | Dois projetos. `ModuloTransferencias` é o único tipo público fora do contrato | ✅ |
| VIII. Só o contrato público de outro módulo | Núcleo antigo e hosts usam `Bank.Modulos.Transferencias.Contratos` e `ModuloTransferencias`. Transferências usa só os contratos de Identidade e Contas | ✅ |
| VIII. Dados próprios, sem FK, join nem navegação | Schema `transferencias`; nenhuma FK restante (removidas nas specs 018 e 019); extrato e comprovante compostos pelos contratos | ✅ |
| VIII. Comunicação síncrona na mesma transação quando o IV exige; eventos pelo outbox | Movimentação síncrona por Contas; `transferencia.concluida` pelo outbox, consumido por Notificações | ✅ |
| VIII. Shared Kernel mínimo | Seis itens novos, todos previstos pela constituição (calendário, dinheiro) ou abstrações técnicas comuns. Justificativa em Complexity Tracking | ✅ (justificado) |
| Restrições: estrutura `Modulos/<Nome>` | `Modulos/Transferencias/` | ✅ |
| Restrições: SQL em `.sql` no módulo dono | `ProtegerTransferencias.sql` e `RemoverProtecaoTransferencias.sql` no módulo, lidos pela migration (R11) | ✅ |
| Restrições: identificadores tipados | `TransferenciaId` no contrato; `CarteiraId` e `UsuarioId` dos contratos de Contas e Identidade | ✅ |
| Restrições: dependência nova justificada | Nenhuma | ✅ |
| Fluxo: branch e commits | Branch `020-modulo-transferencias`; Conventional Commits; um commit por etapa da ordem abaixo | ✅ |

**Gate do Princípio VIII (template)**:

- **Módulo dono**: Transferências.
- **Código novo**: no módulo e no Shared Kernel. O núcleo antigo só recebe as adaptações exigidas pela
  extração: calendário e valor pelo kernel, descrição própria de Cobranças, implementação da saída de
  eventos, leitor pelo contrato e a migration que tira a entidade do modelo.
- **Contrato usado pelo núcleo antigo e pelos hosts**: `TransferenciaId`, `TransferenciaConcluidaV1`
  e `ModuloTransferencias` (registro e `NomeMedidor`).
- **Dados**: em `transferencias`, sem FK, join ou navegação com outros schemas.
- **Comunicação**: síncrona com Contas e Identidade; evento `transferencia.concluida` pelo outbox,
  sem mudança.
- **Shared Kernel**: `CalendarioBrasilia`, `ValorMonetario`, `ISaidaDeEventos` + `EventoDeIntegracao`,
  `ErrosIdempotencia.Titulos` e `EndpointsIdempotentes` (justificados abaixo).
- **Exceções**: nenhuma, a lista continua vazia.

**Resultado pré-pesquisa**: aprovado com o Shared Kernel a justificar. **Re-check pós-design**:
aprovado; cada item do kernel está justificado em Complexity Tracking e nenhum carrega regra de
contexto.

## Project Structure

### Documentation (this feature)

```text
specs/020-modulo-transferencias/
├── plan.md
├── research.md                              # R1–R15
├── data-model.md                            # transferência, limites, evento, kernel, banco depois da migração
├── quickstart.md                            # roteiro de validação (suíte, evento, migração, OpenAPI, e2e, #67)
├── contracts/
│   └── contrato-publico-transferencias.md   # Contratos, ModuloTransferencias e ISaidaDeEventos
├── checklists/requirements.md
└── tasks.md                                 # /speckit-tasks
```

### Source Code (repository root)

```text
docs/desenvolvimento.md                                     # seção de módulos: Transferências
src/backend/
├── Bank.slnx                                               # + Modulos/Transferencias (2)
├── Dockerfile                                              # COPY dos 2 .csproj novos
├── src/
│   ├── SharedKernel/
│   │   ├── Bank.SharedKernel/
│   │   │   ├── ValorMonetario.cs                           # ex-ValorTransferencia (R3)
│   │   │   ├── Calendario/CalendarioBrasilia.cs            # movido (R2)
│   │   │   └── Aplicacao/SaidaDeEventos.cs                 # ISaidaDeEventos, EventoDeIntegracao (R4);
│   │   │                                                   # Entradas.cs: ErrosIdempotencia.Titulos (R7)
│   │   └── Bank.SharedKernel.Web/EndpointsIdempotentes.cs  # cabeçalho e ComChaveIdempotencia (R7)
│   ├── Modulos/Transferencias/
│   │   ├── Bank.Modulos.Transferencias.Contratos/          # TransferenciaId, TransferenciaConcluidaV1
│   │   └── Bank.Modulos.Transferencias/
│   │       ├── ModuloTransferencias.cs                     # Add…, Add…Api, Add…Worker, Map…, NomeMedidor
│   │       ├── Domain/                                     # Transferencia, TransferenciaConcluida, ErrosTransferencia,
│   │       │                                               # LimitesTransferencia, DescricaoTransferencia
│   │       ├── Application/                                # RealizarTransferencia, ConsultarDestinatario, ConsultarLimites,
│   │       │                                               # ConsultarTransferencia, ObterExtrato, LimitesTransferenciaOptions,
│   │       │                                               # Observabilidade/MetricasTransferencias, Abstracoes/
│   │       ├── Infrastructure/Persistencia/                # TransferenciasDbContext, Configuracoes/, TransferenciaRepositorio,
│   │       │                                               # ConsultasExtrato, UnidadeDeTransferencia, Migrations/ (LinhaDeBase,
│   │       │                                               # MoverParaSchemaTransferencias), Sql/Procedures/*.sql (2),
│   │       │                                               # MigracoesTransferenciasNaInicializacao
│   │       └── Endpoints/TransferenciasEndpoints.cs        # as cinco rotas
│   ├── Bank.Domain/                                        # − Transferencias/; Cobrancas: ValorMonetario + DescricaoCobranca
│   ├── Bank.Application/
│   │   ├── Abstracoes/                                     # − ITransferencias, IExtratoConsultas;
│   │   │                                                   # INotificadorTransferencia com TransferenciaId do contrato
│   │   ├── Transferencias/, Observabilidade/MetricasTransferencias.cs   # removidos (vão para o módulo)
│   │   ├── Cobrancas/, Cartoes/, Faturas/, Recebiveis/, Processamento/  # calendário e valor pelo kernel
│   │   └── DependencyInjection.cs                          # − registros de Transferências
│   ├── Bank.Infrastructure/
│   │   ├── Mensageria/EventoOutbox.cs                      # De(EventoDeIntegracao) no lugar de De(TransferenciaConcluida)
│   │   ├── Mensageria/SaidaDeEventosOutbox.cs              # nova (R4)
│   │   ├── Mensageria/Contratos/                           # − TransferenciaConcluidaV1; + JsonEventos; CobrancaPagaV1
│   │   ├── Mensageria/LeitorTransferenciaConcluida.cs      # pelo contrato (R5)
│   │   ├── Persistencia/BankDbContext.cs                   # − Transferencias
│   │   ├── Persistencia/{TransferenciaRepositorio,ExtratoConsultas,UnidadeDeTransferencia}.cs  # removidos (módulo)
│   │   ├── Persistencia/Migrations/                        # + RemoverTransferenciasDoNucleo (editada)
│   │   └── DependencyInjection.cs                          # − registros de Transferências; + ISaidaDeEventos
│   ├── Bank.Api/
│   │   ├── Endpoints/TransferenciasEndpoints.cs            # removido (módulo)
│   │   ├── Endpoints/EndpointsComuns.cs                    # − cabeçalho de idempotência (kernel web)
│   │   ├── ErrorHandling/ResultadoHttpExtensions.cs        # − 3 títulos; + ErrosIdempotencia.Titulos
│   │   ├── Observability/TelemetryExtensions.cs            # ModuloTransferencias.NomeMedidor
│   │   ├── Modulos/RegistroModulos.cs                      # + AddModuloTransferencias().AddModuloTransferenciasApi(); MapModuloTransferencias()
│   │   └── Program.cs                                      # − MapTransferenciasEndpoints; calendário do kernel
│   └── Bank.Worker/                                        # Program: calendário do kernel; RegistroModulos: + AddModuloTransferencias().AddModuloTransferenciasWorker()
└── tests/
    ├── Bank.ArchitectureTests/                             # IdentificadoresTipados, SqlEmbutido, PontoDeRegistro com Transferências
    ├── Bank.UnitTests/                                     # ValorMonetarioTests; testes de Transferências pelo módulo; usings
    └── Bank.IntegrationTests/                              # MigracaoTransferenciasTests, SaidaDeEventosTests, ContratoHttpTransferenciasTests;
                                                            # schema transferencias no SQL de RazaoEImutabilidade e AtomicidadeMovimentacao
```

**Structure Decision**: o terceiro `Modulos/<Nome>` real, no formato das specs 018 e 019. Os testes
do módulo ficam nos três projetos de teste existentes, com `InternalsVisibleTo`.

## Ordem de implementação

Cada etapa vira um commit. Build e suíte ficam verdes ao fim de todas as etapas, exceto a 4, que é
intermediária (ver a etapa 5).

1. **Calendário e valor no Shared Kernel** (US4):
   - `git mv` de `CalendarioBrasilia` para `Bank.SharedKernel.Calendario` e usings dos 7 usos;
   - `ValorMonetario` no lugar de `ValorTransferencia`; `DescricaoCobranca` em Cobranças;
   - `ValorMonetarioTests` e `CalendarioBrasiliaTests` com as referências novas.
2. **Saída de eventos** (US3):
   - `ISaidaDeEventos` e `EventoDeIntegracao` no kernel; `SaidaDeEventosOutbox` e
     `EventoOutbox.De(EventoDeIntegracao)` no núcleo antigo;
   - `UnidadeDeTransferencia` grava o evento pela abstração;
   - `JsonEventos` no núcleo antigo, usado por `CobrancaPagaV1`;
   - `SaidaDeEventosTests` e `ContratoEventosTests` (referência byte a byte).
3. **Esqueleto do módulo e contrato** (US3, US4):
   - os 2 projetos, `ModuloTransferencias` e o registro nos hosts;
   - `TransferenciaId` e `TransferenciaConcluidaV1` no contrato, com os usings do núcleo antigo, do
     leitor, da notificação e dos testes;
   - `ErrosIdempotencia.Titulos` e `EndpointsIdempotentes` nos kernels.
4. **Domínio, aplicação, infraestrutura e endpoints no módulo** (US1, US2):
   - `git mv` do domínio, dos casos de uso, das abstrações, das métricas, das opções de limite, da
     persistência e dos endpoints;
   - `TransferenciasDbContext` ainda em `public`; migration do núcleo `RemoverTransferenciasDoNucleo`
     (editada) e `LinhaDeBase` vazia do módulo;
   - títulos de transferência no módulo; `NomeMedidor` no `TelemetryExtensions`.
5. **Hosts e testes pelo módulo** (US1, US2, US4):
   - `RegistroModulos`, `Program`, `DependencyInjection` sem Transferências;
   - testes movidos e dublês com as referências novas; `ContratoHttpTransferenciasTests`;
   - arquitetura com Transferências.

   **Primeiro ponto com build e suíte verdes desde a etapa 3**, porque a etapa 4 torna internos os
   tipos que os hosts e os testes usam.
6. **Schema** (US5):
   - `HasDefaultSchema("transferencias")` e a migration `MoverParaSchemaTransferencias`, com o
     trigger próprio;
   - SQL de `RazaoEImutabilidadeTests` e `AtomicidadeMovimentacaoTests`;
   - `MigracaoTransferenciasTests` e o caso de evento pendente em `PublicacaoOutboxTests`;
   - `has-pending-model-changes` nos quatro contextos.
7. **Documentação e prova final**:
   - `docs/desenvolvimento.md`;
   - precisões do R15 na spec;
   - roteiro do [quickstart.md](quickstart.md) (OpenAPI normalizado, `schema.d.ts`, e2e);
   - comentário na #67;
   - checkboxes da #64.

## Complexity Tracking

| Item no Shared Kernel | Por que é necessário | Alternativa mais simples rejeitada porque |
| --- | --- | --- |
| `CalendarioBrasilia` | Usado por Transferências, Cartões, Faturas, Cobranças, Recebíveis e Processamento; a constituição já põe o calendário no kernel | No contrato de Transferências, Cartões e Cobranças dependeriam de Transferências; uma cópia por contexto duplicaria a regra do horário de verão |
| `ValorMonetario` | Regra de dinheiro usada por Transferências e Cobranças (clarificação 2) | Cópia em Cobranças duplicaria a regra; no contrato de Transferências, Cobranças dependeria dela |
| `ISaidaDeEventos` + `EventoDeIntegracao` | Gravar no outbox na mesma transação sem usar o contexto de dados do núcleo antigo (MOD-03, clarificação 1); reaproveitável por Cartões e Cobranças | Outbox por módulo muda o despachante e a operação; mover o outbox inteiro é escopo de outra issue |
| `ErrosIdempotencia.Titulos` | O título de `idempotencia-divergente` é usado por Transferências (módulo) e Cobranças (núcleo antigo); o código já está no kernel | Duplicar o texto no módulo e no host deixaria dois lugares para manter o mesmo título |
| `EndpointsIdempotentes` (kernel web) | O cabeçalho `Idempotency-Key` obrigatório no OpenAPI é usado pelo módulo e por Cobranças, Faturas e Recebíveis no host | Duplicar o transformador do OpenAPI no módulo arrisca diferença no documento publicado |
