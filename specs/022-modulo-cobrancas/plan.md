# Implementation Plan: Módulo Cobranças

**Branch**: `022-modulo-cobrancas` | **Date**: 2026-11-29 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/022-modulo-cobrancas/spec.md` (issue #65, parte da #58)

## Summary

Cobranças e Recebíveis saem do núcleo antigo para `Modulos/Cobrancas`, no formato da spec 017 com os
ajustes das specs 018 a 021: o módulo (`Bank.Modulos.Cobrancas`, interno) e o contrato
(`.Contratos`, público). Isso inclui emissão, código curto, consulta, cancelamento, pagamento com
cartão, recebíveis, antecipação e liquidação diária.

As regras RN-01 e RN-02 da issue já estão atendidas pelos contratos de Cartões, Contas e Identidade
(R2). O trabalho é mover o código e cortar o que ainda liga Cobranças ao núcleo antigo (R1):

1. **Contrato e evento**: `CobrancaId` e `CobrancaPagaV1` no contrato. O evento passa a ser gravado
   pela `ISaidaDeEventos`, e o consumidor de notificações (que fica no núcleo até a #61) passa a usar
   o contrato (R3 a R5).
2. **Extração**: domínio, casos de uso, persistência, `UnidadeDeCobrancas`, métricas, rotina de
   liquidação e endpoints vão para o módulo, com `CobrancasDbContext` ainda em `public` (R6 a R12).
3. **Hosts e testes** passam a usar o módulo.
4. **Schema `cobrancas`**: o núcleo tira as entidades do modelo sem `DropTable`, e o módulo tem uma
   linha de base vazia e a migration `MoverParaSchemaCobrancas` (R13, R14).
5. **Documentação e prova final**.

O recebível continua sendo criado na mesma transação do pagamento (FR-011). O contrato HTTP, o evento
`cobranca.paga`, as métricas e os logs não mudam.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: as das specs 002 a 021. **Nenhum pacote novo** (R16).

**Storage**: PostgreSQL 18, com o novo schema `cobrancas` (2 tabelas e histórico próprio). São 3
migrations:

- 1 do núcleo antigo: `RemoverCobrancasDoNucleo`, editada para não ter `DropTable`;
- 2 do módulo: `LinhaDeBase` (vazia) e `MoverParaSchemaCobrancas`.

Em `public` ficam só o outbox, os eventos processados e as notificações.

**Testing**: xUnit v3, ArchUnitNET, Testcontainers, `WebApplicationFactory`, Vitest e Playwright. Os
testes novos e adaptados estão no R15.

**Target Platform**: contêineres Linux (Compose) e SDK local.

**Project Type**: web-service + worker (backend). O frontend não muda.

**Performance Goals**: nenhuma meta nova. As consultas são as mesmas, agora sobre `cobrancas.*`, e a
rotina de liquidação continua com uma transação por recebível.

**Constraints**:

- Contrato HTTP (OpenAPI normalizado), evento `cobranca.paga` (payload byte a byte), métricas e logs
  idênticos (FR-003, FR-005, FR-012, FR-017, SC-002).
- Lista de exceções vazia, sem emenda na constituição (FR-019, FR-020).
- Pagamento, antecipação e liquidação atômicos e idempotentes, com a mesma ordem de bloqueio
  (cobrança → cartão; recebível → carteira) (FR-006, FR-007, Princípio IV).
- Nenhuma FK, join ou SQL de produção atravessando `cobrancas` (FR-024, FR-025).
- Os testes só mudam referências (FR-027).

**Scale/Scope**:

- 2 projetos novos de produção: `Bank.Modulos.Cobrancas` e `.Contratos`.
- Cerca de 40 arquivos movidos para o módulo:
  - Domain: `Cobranca`, `CodigoCobranca`, `DescricaoCobranca`, `ErrosCobranca`, `PagamentoCobranca`,
    `Recebivel`, `RecebivelId`, `ErrosRecebivel`;
  - Application: 9 casos de uso, `DetalheCobranca`, 5 abstrações, `MetricasCobrancas`,
    `MetricasProcessamentoRecebiveis` e `ProcessarRecebiveisDoDia`;
  - Infrastructure: 2 configurações, 2 repositórios, 2 consultas, `UnidadeDeCobrancas`,
    `EventoIntegracaoCobranca`, `CobrancasDbContext`, migrations, 2 SQL de bloqueio, `SqlCobrancas`,
    `MigracoesCobrancasNaInicializacao` e `ProcessamentoRecebiveisHospedado`;
  - Endpoints: `CobrancasEndpoints`, `RecebiveisEndpoints` e `ProblemasCobrancas`.
- No contrato: `CobrancaId` (que sai do domínio) e `CobrancaPagaV1` (que sai da mensageria do núcleo).
- Núcleo antigo ajustado:
  - mensageria: `LeitorCobrancaPaga`, `ConsumidorNotificacoesCobranca` e `EventoOutbox`;
  - notificações: `INotificadorCobranca`/`NotificacaoCobranca` e `NotificarCobrancaPaga`;
  - persistência: `BankDbContext`;
  - os dois `DependencyInjection`, `ResultadoHttpExtensions` e `Program`.
- Removidos do núcleo antigo: `IUnidadeDeTrabalhoNucleo` e `UnidadeDeTrabalho`.
- 6 histórias.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 2 clarificações; issue #65; branch = pasta | ✅ |
| II. Camadas e testes de arquitetura | Módulo com Domain, Application, Infrastructure e Endpoints (MOD-04). Os endpoints só transportam, e os hosts só registram (MOD-06) | ✅ |
| III. ProblemDetails | `type`, status, `detail` e títulos iguais, agora vindos de `ProblemasCobrancas` (R9) | ✅ |
| IV. Integridade financeira | Pagamento: cobrança, recebível e evento (Cobranças) e autorização, compra e limite (Cartões) num só commit da unidade compartilhada. Antecipação e liquidação: crédito por Contas no mesmo commit. Ordem de bloqueio e idempotência mantidas (R5 a R7, R11). Sem saga | ✅ |
| V. Contratos | OpenAPI sem diferença; evento `cobranca.paga` V1 sem mudança, agora no contrato público; contrato interno em `contracts/contrato-publico-cobrancas.md` | ✅ |
| VI. Observabilidade | Mesmos medidores, instrumentos, tags, span e logs, emitidos pelo módulo; os hosts exportam pelos nomes de `ModuloCobrancas` (R10). Só os 4 últimos dígitos do cartão no evento | ✅ |
| VII. Testes; lista que só diminui | Testes de migração, de contrato HTTP e da unidade do módulo (R15). `ExcecoesConhecidas` vazia | ✅ |
| VIII. Módulo com Domain, Application, Infrastructure e contrato; o resto `internal` | Dois projetos. `ModuloCobrancas` é o único tipo público fora do contrato | ✅ |
| VIII. Só o contrato público de outro módulo | Cobranças usa os contratos de Identidade, Contas e Cartões. O núcleo antigo e os hosts usam `Bank.Modulos.Cobrancas.Contratos` e `ModuloCobrancas` | ✅ |
| VIII. Dados próprios, sem FK, join nem navegação | Schema `cobrancas`. Não há FK para outros schemas; o join de recebíveis com cobranças fica dentro do módulo (R7, R13) | ✅ |
| VIII. Síncrono na transação quando o IV exige; eventos pelo outbox | Cartões e Contas são chamados de forma síncrona na transação. `cobranca.paga` vai pelo outbox, via `ISaidaDeEventos` | ✅ |
| VIII. Shared Kernel mínimo | Nada novo; usa `ISaidaDeEventos`, `IUnidadeDeTrabalho` e `RotinaDiariaHospedada`, que já existem | ✅ |
| Restrições: estrutura `Modulos/<Nome>` | `Modulos/Cobrancas/` | ✅ |
| Restrições: SQL em `.sql` no módulo dono | `BloquearCobranca.sql` e `BloquearRecebivel.sql` no módulo (R7) | ✅ |
| Restrições: identificadores tipados | `CobrancaId` no contrato; `RecebivelId` interno; `UsuarioId` e `CarteiraId` vêm dos contratos (R3) | ✅ |
| Restrições: dependência nova justificada | Nenhuma (R16) | ✅ |
| Fluxo: branch e commits | Branch `022-modulo-cobrancas`; Conventional Commits; um commit por etapa | ✅ |

**Gate do Princípio VIII (template)**:

- **Módulo dono**: Cobranças.
- **Código novo**: no módulo. O núcleo antigo só recebe as adaptações exigidas pela extração: o
  consumidor de notificações passa a usar o contrato, e a migration tira as entidades do modelo.
- **Contrato usado pelo núcleo antigo e pelos hosts**: `CobrancaId`, `CobrancaPagaV1` e
  `ModuloCobrancas` (registro e nomes de medidor e fonte).
- **Dados**: em `cobrancas`, sem FK, join ou navegação com outros schemas.
- **Comunicação**: síncrona com Identidade (nome do lojista), Contas (carteira e crédito) e Cartões
  (validação, autorização, compra e bandeira). `cobranca.paga` vai pelo outbox. Nenhum evento novo.
- **Shared Kernel**: nada novo.
- **Exceções**: nenhuma; a lista continua vazia.

**Resultado pré-pesquisa**: aprovado. **Re-check pós-design**: aprovado, sem item em Complexity
Tracking.

## Project Structure

### Documentation (this feature)

```text
specs/022-modulo-cobrancas/
├── plan.md
├── research.md                          # R1–R17
├── data-model.md                        # entidades, estados, evento, banco depois da migração
├── quickstart.md                        # roteiro de validação (suíte, fronteiras, migração, OpenAPI, Worker, e2e, #67)
├── contracts/
│   └── contrato-publico-cobrancas.md    # CobrancaId, CobrancaPagaV1 e ModuloCobrancas
├── checklists/requirements.md
└── tasks.md                             # /speckit-tasks
```

### Source Code (repository root)

```text
docs/desenvolvimento.md                                     # seção de módulos: Cobranças
src/backend/
├── Bank.slnx                                               # + Modulos/Cobrancas (2)
├── Dockerfile                                              # COPY dos 2 .csproj novos
├── src/
│   ├── Modulos/Cobrancas/
│   │   ├── Bank.Modulos.Cobrancas.Contratos/               # CobrancaId, CobrancaPagaV1
│   │   └── Bank.Modulos.Cobrancas/
│   │       ├── ModuloCobrancas.cs                          # Add…, Add…Api, Add…Worker, Map…, nomes de medidor e fonte
│   │       ├── Domain/                                     # Cobranca, CodigoCobranca, DescricaoCobranca, ErrosCobranca,
│   │       │                                               # PagamentoCobranca, Recebivel, RecebivelId, ErrosRecebivel
│   │       ├── Application/                                # Cobrancas/ (6 casos de uso + DetalheCobranca), Recebiveis/ (3),
│   │       │                                               # Processamento/ProcessarRecebiveisDoDia, Observabilidade/, Abstracoes/
│   │       ├── Infrastructure/
│   │       │   ├── Persistencia/                           # CobrancasDbContext, Configuracoes/ (2), repositórios, consultas,
│   │       │   │                                           # UnidadeDeCobrancas, EventoIntegracaoCobranca, SqlCobrancas,
│   │       │   │                                           # Migrations/ (LinhaDeBase, MoverParaSchemaCobrancas),
│   │       │   │                                           # Sql/Consultas/ (2), MigracoesCobrancasNaInicializacao
│   │       │   └── Processamento/                          # ProcessamentoRecebiveisHospedado
│   │       └── Endpoints/                                  # CobrancasEndpoints, RecebiveisEndpoints, ProblemasCobrancas
│   ├── Bank.Domain/{Cobrancas,Recebiveis}/                 # removidos (módulo e contrato)
│   ├── Bank.Application/
│   │   ├── {Cobrancas,Recebiveis,Processamento}/           # removidos (módulo)
│   │   ├── Abstracoes/                                     # − ICobranca*, IRecebivel*, IUnidadeDeTrabalhoNucleo;
│   │   │                                                   # INotificadorCobranca com CobrancaId do contrato
│   │   ├── Notificacoes/NotificarCobrancaPaga.cs           # CobrancaId do contrato
│   │   ├── Observabilidade/                                # − MetricasCobrancas, MetricasProcessamento
│   │   └── DependencyInjection.cs                          # − registros de Cobranças
│   ├── Bank.Infrastructure/
│   │   ├── Mensageria/                                     # LeitorCobrancaPaga e consumidor pelo contrato;
│   │   │                                                   # − Contratos/CobrancaPagaV1, − EventoOutbox.De(CobrancaPaga)
│   │   ├── Persistencia/BankDbContext.cs                   # − 2 DbSets e conversores de Cobranças
│   │   ├── Persistencia/{Cobranca*,Recebivel*,UnidadeDeTrabalho}.cs   # removidos (módulo)
│   │   ├── Persistencia/Configuracoes/                     # − CobrancaConfiguracao, RecebivelConfiguracao
│   │   ├── Persistencia/Sql/Consultas/                     # − BloquearCobranca.sql, BloquearRecebivel.sql
│   │   ├── Persistencia/Migrations/                        # + RemoverCobrancasDoNucleo (editada, vazia)
│   │   ├── Processamento/                                  # removido (módulo)
│   │   └── DependencyInjection.cs                          # − registros de Cobranças
│   ├── Bank.Api/
│   │   ├── Endpoints/{CobrancasEndpoints,RecebiveisEndpoints}.cs   # removidos (módulo)
│   │   ├── ErrorHandling/ResultadoHttpExtensions.cs        # − títulos de cobrança, recebível, cartão e fatura
│   │   ├── Observability/TelemetryExtensions.cs            # + ModuloCobrancas.NomeMedidor
│   │   ├── Modulos/RegistroModulos.cs                      # + AddModuloCobrancas().AddModuloCobrancasApi(); MapModuloCobrancas()
│   │   └── Program.cs                                      # − MapCobrancasEndpoints, MapRecebiveisEndpoints
│   └── Bank.Worker/                                        # RegistroModulos: + AddModuloCobrancas().AddModuloCobrancasWorker();
│                                                           # TelemetriaWorker: nomes do ModuloCobrancas
└── tests/
    ├── Bank.ArchitectureTests/                             # PontoDeRegistro, IdentificadoresTipados e SqlEmbutido com Cobranças
    ├── Bank.UnitTests/                                     # testes de Cobranças pelo módulo; UnidadeDeCobrancasTests
    └── Bank.IntegrationTests/                              # MigracaoCobrancasTests, ContratoHttpCobrancasTests;
                                                            # schema cobrancas no SQL de preparação (R14)
```

**Structure Decision**: é o quinto `Modulos/<Nome>` real, no formato das specs 018 a 021. Os testes do
módulo ficam nos três projetos de teste existentes, com `InternalsVisibleTo`. Depois desta spec, o
núcleo antigo fica só com Notificações (#61): outbox, eventos processados, notificações, mensageria e
o endpoint de autenticação.

## Ordem de implementação

Cada etapa vira um commit. Build e suíte ficam verdes ao fim de todas as etapas, exceto a 2, que é
intermediária (ver a etapa 3).

1. **Contrato e evento** (US3, US5):
   - os 2 projetos, `ModuloCobrancas` (sem serviços ainda) e a linha nos dois `RegistroModulos`;
   - `CobrancaId` no contrato, com os usings do núcleo antigo;
   - `CobrancaPagaV1` no contrato;
   - `EventoIntegracaoCobranca` ainda no núcleo antigo, e o `CobrancaRepositorio` gravando o evento
     pela `ISaidaDeEventos`;
   - leitor, consumidor e notificação de cobrança pelo contrato;
   - `ContratoEventosTests`, `EventoOutboxTests`, `LeitorCobrancaPagaTests` e
     `NotificacoesCobrancaTests` verdes.
2. **Domínio, aplicação, infraestrutura e endpoints no módulo** (US1, US2, US4):
   - `git mv` do domínio, dos casos de uso, das abstrações, das métricas, da rotina, da persistência,
     do SQL e dos endpoints;
   - `UnidadeDeCobrancas` no lugar da unidade do núcleo;
   - `CobrancasDbContext` ainda em `public`, a migration do núcleo `RemoverCobrancasDoNucleo`
     (editada) e a `LinhaDeBase` vazia do módulo;
   - `ProblemasCobrancas`, com os nomes de medidor e fonte no `ModuloCobrancas`.
3. **Hosts e testes pelo módulo** (US1, US5):
   - `RegistroModulos`, `Program`, telemetria e `DependencyInjection` sem Cobranças;
   - testes movidos e com as referências novas; `UnidadeDeCobrancasTests` e
     `ContratoHttpCobrancasTests`;
   - arquitetura com Cobranças.

   **Primeiro ponto verde desde a etapa 1**, porque a etapa 2 torna internos os tipos que os hosts e
   os testes usam.
4. **Schema** (US6):
   - `HasDefaultSchema("cobrancas")` e a migration `MoverParaSchemaCobrancas`;
   - os dois SQL de bloqueio com `cobrancas.<tabela>`;
   - SQL de preparação dos testes de integração (R14);
   - `MigracaoCobrancasTests`;
   - `has-pending-model-changes` nos seis contextos.
5. **Documentação e prova final**:
   - `docs/desenvolvimento.md`;
   - roteiro do [quickstart.md](quickstart.md) (OpenAPI normalizado, `schema.d.ts`, Worker, e2e);
   - comentário na #67;
   - checkboxes da #65.

## Complexity Tracking

Nenhum item. O Shared Kernel não muda, e não há exceção de fronteira.
