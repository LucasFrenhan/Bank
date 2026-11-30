# Implementation Plan: Remover o núcleo antigo

**Branch**: `024-remover-nucleo-antigo` | **Date**: 2026-11-30 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/024-remover-nucleo-antigo/spec.md` (issue #67, última etapa da #58)

## Summary

Última etapa da #58. O que sobrou no núcleo antigo vai para o lugar definitivo, e os três projetos
saem da solução:

1. **Cadastro em Identidade** (US1): `RegistrarUsuario` e o endpoint `POST /api/v1/autenticacao/registrar`
   vão para o módulo, que passa a usar o contrato de Contas. `ICadastroIdentidade` deixa de ser
   público (R2).
2. **Assinaturas de eventos** (US2): o módulo Notificações declara as filas que consome
   (`AssinaturaDeEventos`), e um consumidor genérico substitui os dois específicos. A topologia fica
   idêntica (R4).
3. **Bloco de mensageria** (US2): `SharedKernel/Bank.SharedKernel.Mensageria`, referenciado só pelos
   hosts. Leva o outbox, os eventos processados, o SQL e todo o RabbitMQ (R3, R5).
4. **Migrations sem o núcleo** (US3):
   - uma `Inicial` por contexto, gerada do modelo, que cria o próprio schema num banco vazio (R6);
   - num banco na `main`, uma conversão em transação única move o outbox para `mensageria`,
     reescreve os históricos e limpa o `public`;
   - um coordenador único verifica todos os contextos antes de mudar qualquer coisa (R7, R8).
5. **Fronteiras sem núcleo antigo** (US4): regras de arquitetura reescritas e a mensageria coberta
   (R11).
6. **Documentação** (US5): guia de desenvolvimento, documento de extração de módulo, emenda da
   constituição em PR próprio e comentário na #67 (R12, R14).

Nenhum comportamento visível muda: contrato HTTP, eventos, topologia, métricas e logs ficam iguais.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: as das specs 002 a 023. **Nenhum pacote novo** (R13).
`Bank.SharedKernel.Mensageria` herda `RabbitMQ.Client`, `OpenTelemetry.Api` e EF Core/Npgsql de
`Bank.Infrastructure`.

**Storage**: PostgreSQL 18. Novo schema `mensageria` (2 tabelas e histórico). O `public` fica sem
objetos de aplicação. Migrations:

- removidas: 19 do núcleo antigo e 12 dos módulos (`LinhaDeBase` e `MoverParaSchema…`);
- novas: 7 `Inicial`, uma por contexto (6 módulos e a mensageria);
- conversão de banco existente feita pelo coordenador, fora das migrations (R7).

**Testing**: xUnit v3, ArchUnitNET, Testcontainers (PostgreSQL e RabbitMQ), `WebApplicationFactory`
e Playwright. Script congelado `BancoNaMain.sql` e `MigracaoBancoTests` (R9). Saem 10 testes de
migrations antigas.

**Target Platform**: contêineres Linux (Compose) e SDK local.

**Project Type**: web-service + worker (backend). O frontend não muda.

**Performance Goals**: nenhuma meta nova. Na partida da API, a classificação lê sete históricos
(uma consulta cada); a conversão roda uma vez. No caminho quente, nada muda: a mesma conexão e a
mesma transação, e as consultas do outbox só ganham o schema.

**Constraints**:

- Contrato HTTP do cadastro e documento OpenAPI idênticos (FR-003).
- Topologia, nomes de consumidores, eventos, métricas, `EventId` e mensagens de log idênticos.
  Só a categoria do logger do consumo muda (FR-009, R4).
- Evento no outbox no commit da operação; evento processado no commit do consumo (FR-008).
- Banco vazio e banco na `main` com a mesma estrutura; banco desatualizado falha sem mudar nada
  (FR-013, FR-014).
- `ExcecoesConhecidas` vazia (FR-018).
- Testes só mudam referências, exceto os de migrations antigas (FR-020).

**Scale/Scope**:

- Removidos 3 projetos: `Bank.Domain`, `Bank.Application` e `Bank.Infrastructure`.
- Criado 1 projeto: `Bank.SharedKernel.Mensageria`, com cerca de 25 arquivos vindos de
  `Bank.Infrastructure` e 4 novos:
  - `RegistroMensageria`;
  - `MensageriaDbContext`, antes `BankDbContext`;
  - `ConsumidoresDeEventos`;
  - `LegadoDoNucleoAntigo` e `HistoricoDoNucleoAntigo`, com os três `.sql` do legado.
- Shared Kernel:
  - `AssinaturaDeEventos` (puro);
  - `EntradaDeEventosRegistro`, `MigracoesRegistro` (com `ILegadoDeMigracoes`) e o coordenador
    `MigracoesNaInicializacao`, sem SQL próprio (infra comum).
- Módulos:
  - Identidade ganha o cadastro (caso de uso e endpoint) e a referência a `Contas.Contratos`;
  - Notificações ganha `AssinaturasNotificacoes`;
  - os seis trocam `Migrations/` por `Inicial` e `HistoricoDaMain` e perdem o
    `Migracoes<X>NaInicializacao`;
  - saem 6 `.sql` usados só pelas migrations antigas e entra `CriarFuncaoDigitoConta.sql`.
- Hosts: `Program` da API e do Worker, `RegistroModulos` (comentário), `SaudeEndpoints`,
  `TelemetriaWorker` e `AutenticacaoEndpoints` (removido do host).
- Testes: cerca de 30 arquivos com referências trocadas, 10 removidos, 1 teste de migração novo
  com o script congelado, e as regras de arquitetura reescritas.
- Docs: `desenvolvimento.md`, `extracao-de-modulo.md` (novo), e a constituição e o modelo de
  plano (PR próprio).
- 5 histórias.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 6 clarificações; issue #67; branch = pasta | ✅ |
| II. Camadas e testes de arquitetura | O cadastro fica em Application do módulo; o endpoint só transporta. As regras das camadas globais saem com elas; as das camadas dentro do módulo (MOD-04) e dos hosts ficam (R11) | ✅ |
| III. ProblemDetails | Mesmas respostas do cadastro (400 por campo e 409), pelo mesmo `ParaProblema` | ✅ |
| IV. Integridade financeira | O cadastro abre a conta pelo contrato de Contas na mesma unidade de trabalho. O outbox continua no commit da operação, pela mesma conexão (R5). Sem saga | ✅ |
| V. Contratos | HTTP e eventos sem mudança; topologia igual (R4). Contrato interno de Identidade encolhe (`ICadastroIdentidade` interno), ajustado no mesmo PR (R2). Contratos técnicos em `contracts/` | ✅ |
| VI. Observabilidade | Fonte e medidor `Bank.Mensageria`, métricas, spans e `EventId` iguais. A categoria do logger do consumo acompanha o tipo novo (edge case da spec) | ✅ |
| VII. Testes; lista que só diminui | `MigracaoBancoTests` com script congelado; iscas novas de arquitetura; `ExcecoesConhecidas` vazia. Os testes removidos são das migrations antigas, com o estado final coberto (R9) | ✅ |
| VIII. Módulo com contrato; o resto `internal` | Cadastro interno em Identidade; `ModuloIdentidade` continua o único tipo público fora do contrato | ✅ |
| VIII. Só o contrato público de outro módulo | Identidade → `Contas.Contratos` (`IAberturaContas`). Contas não ganha dependência (FR-004) | ✅ |
| VIII. Dados próprios, sem FK, join nem navegação | Cada `Inicial` só cria objetos do próprio schema. Outbox e processados no schema `mensageria`, compartilhados por decisão da RN-03 | ✅ |
| VIII. Síncrono na transação quando o IV exige; eventos pelo outbox | Cadastro síncrono (Identidade → Contas); outbox inalterado | ✅ |
| VIII. Shared Kernel mínimo | **Acréscimos**: `AssinaturaDeEventos` (puro), `EntradaDeEventosRegistro` e `MigracoesRegistro` (infra comum) e o projeto `Bank.SharedKernel.Mensageria`. Justificativa no R3, R4 e R8: técnicos, sem regra de contexto, sem nome de módulo. A mensageria é referenciada só pelos hosts | ✅ |
| Restrições: estrutura do repositório | A estrutura obrigatória já prevê `SharedKernel/`; o bloco fica lá. A emenda 1.4.0 passa a citá-lo (R12) | ✅ |
| Restrições: SQL em `.sql` no dono dos dados | SQL de módulo só no próprio schema. O SQL do outbox fica no bloco de mensageria, dono das tabelas. Os três `.sql` do legado citam `public` (ver Complexity Tracking). O coordenador não tem SQL escrito à mão: usa o `IHistoryRepository` do EF | ⚠️ justificado |
| Restrições: schema por migrations versionadas | Cada contexto tem uma migration versionada. A conversão reescreve históricos com o SQL do próprio EF, numa transação, só em banco na `main` (R7) | ✅ |
| Restrições: identificadores tipados | Sem mudança; `EventoId` do Shared Kernel no contexto da mensageria | ✅ |
| Restrições: dependência nova justificada | Nenhuma (R13) | ✅ |
| Governança: emenda em PR próprio | Constituição 1.4.0 e modelo de plano em issue, branch e PR próprios, mesclados antes deste (R12) | ✅ |
| Fluxo: branch e commits | Branch `024-remover-nucleo-antigo`; Conventional Commits; um commit por etapa | ✅ |

**Gate do Princípio VIII (template)**:

- **Módulos donos**: Identidade (cadastro) e Notificações (assinaturas). O bloco técnico de
  mensageria não é módulo.
- **Código novo**: nos módulos, no Shared Kernel (abstrações e registro) e no bloco de mensageria.
  O núcleo antigo deixa de existir.
- **Contratos usados**: Identidade usa `Contas.Contratos`. Os hosts usam `Modulo<X>`,
  `RegistroMensageria` e os três tipos públicos do bloco.
- **Dados**: cada contexto no próprio schema; outbox e processados em `mensageria`. Nenhuma FK,
  join ou navegação entre schemas.
- **Comunicação**: sem mudança.
- **Shared Kernel**: acréscimos justificados no R3, R4 e R8.
- **Exceções**: nenhuma; a lista continua vazia.

**Resultado pré-pesquisa**: aprovado, com um ponto a justificar (SQL que cruza `public` e
`mensageria`). **Re-check pós-design**: aprovado. A justificativa está em Complexity Tracking; a
emenda 1.4.0 descreve o bloco e o dono do SQL do outbox.

## Project Structure

### Documentation (this feature)

```text
specs/024-remover-nucleo-antigo/
├── plan.md
├── research.md                              # R1–R15
├── data-model.md                            # outbox em mensageria, históricos, public, SQL das Inicial
├── quickstart.md                            # suíte, remoção, fronteiras, migração, Worker, e2e, #67
├── contracts/
│   ├── assinatura-de-eventos.md             # AssinaturaDeEventos, AddEntradaDeEventos, nomes derivados
│   ├── migracoes-na-inicializacao.md        # coordenador, estados, conversão
│   └── registro-mensageria.md               # RegistroMensageria, hosts, cadastro em Identidade
├── checklists/requirements.md
└── tasks.md                                 # /speckit-tasks
```

### Source Code (repository root)

```text
.specify/memory/constitution.md                              # 1.4.0, em PR próprio (R12)
.specify/templates/plan-template.md                          # gate do VIII sem núcleo antigo (mesmo PR da emenda)
docs/
├── desenvolvimento.md                                       # sem núcleo antigo; Mensageria; Migrations
└── extracao-de-modulo.md                                    # novo (FR-022)
src/backend/
├── Bank.slnx                                                # − 3 projetos do núcleo; + Bank.SharedKernel.Mensageria
├── Dockerfile                                               # COPY dos .csproj
├── src/
│   ├── Bank.Domain/  Bank.Application/  Bank.Infrastructure/    # removidos
│   ├── SharedKernel/
│   │   ├── Bank.SharedKernel/Aplicacao/EntradaDeEventos.cs      # + AssinaturaDeEventos
│   │   ├── Bank.SharedKernel.Infrastructure/
│   │   │   ├── Mensageria/EntradaDeEventosRegistro.cs           # novo (R4)
│   │   │   └── Persistencia/MigracoesRegistro.cs,               # novos (R7, R8)
│   │   │       MigracoesNaInicializacao.cs
│   │   └── Bank.SharedKernel.Mensageria/                        # novo projeto (R3)
│   │       ├── RegistroMensageria.cs
│   │       ├── Transporte/                                      # git mv de Bank.Infrastructure/Mensageria (R3);
│   │       │                                                    # ConsumidoresDeEventos no lugar dos 2 consumidores
│   │       └── Persistencia/                                    # MensageriaDbContext, Configuracoes/, SqlEmbutido,
│   │                                                            # LegadoDoNucleoAntigo, HistoricoDoNucleoAntigo,
│   │                                                            # Migrations/Inicial, Sql/Consultas (2 + 2 do legado),
│   │                                                            # Sql/Migracoes/AssumirOutboxDoNucleoAntigo.sql
│   ├── Modulos/
│   │   ├── Identidade/Bank.Modulos.Identidade/
│   │   │   ├── Application/Usuarios/RegistrarUsuario.cs         # vindo de Bank.Application
│   │   │   ├── Application/Usuarios/CadastroIdentidade.cs       # + ICadastroIdentidade, NovoUsuario, UsuarioPreparado
│   │   │   └── Endpoints/AutenticacaoEndpoints.cs               # + POST /registrar (vindo do host)
│   │   ├── Identidade/Bank.Modulos.Identidade.Contratos/        # − ICadastroIdentidade.cs
│   │   ├── Notificacoes/…/Infrastructure/Mensageria/AssinaturasNotificacoes.cs   # novo
│   │   └── <cada módulo>/…/Infrastructure/Persistencia/
│   │       ├── Migrations/                                      # só Inicial + snapshot + HistoricoDaMain
│   │       ├── Sql/Procedures/                                  # sem os .sql de mover/remover; + CriarFuncaoDigitoConta (Contas)
│   │       └── Migracoes<X>NaInicializacao.cs                   # removido (coordenador)
│   ├── Bank.Api/
│   │   ├── Program.cs                                           # AddMensageria + AddMensageriaApi
│   │   ├── Endpoints/AutenticacaoEndpoints.cs                   # removido (módulo)
│   │   └── Bank.Api.csproj                                      # referências
│   └── Bank.Worker/
│       ├── Program.cs                                           # AddMensageria + AddMensageriaWorker
│       ├── Saude/SaudeEndpoints.cs, Observability/TelemetriaWorker.cs   # namespace novo
│       └── Bank.Worker.csproj                                   # referências
└── tests/
    ├── Bank.ArchitectureTests/                                  # RegrasFronteira, LayerDependencyTests, carregador,
    │                                                            # IdentificadoresTipados, SqlEmbutido
    ├── Bank.ArchitectureTests.Exemplos/Violacoes/               # iscas da mensageria
    ├── Bank.UnitTests/                                          # Infrastructure/* → mensageria; RegistrarUsuarioTests → Identidade
    └── Bank.IntegrationTests/
        ├── Migracao/BancoNaMain.sql                             # novo (script congelado)
        ├── MigracaoBancoTests.cs                                # novo (FR-020a)
        ├── Migracao*Tests.cs, *MigracaoTests.cs,                # removidos (R9)
        │   ScriptsDadosBancariosTests.cs
        └── demais                                               # BankDbContext → MensageriaDbContext; SQL com mensageria.
```

**Structure Decision**: a solução fica com os dois hosts, seis módulos e o Shared Kernel, este
com quatro projetos: puro, infra comum, web comum e mensageria. É o estado final da #58. Os testes
continuam nos três projetos de teste existentes, com `InternalsVisibleTo`.

## Ordem de implementação

Cada etapa vira um commit. Build e suíte ficam verdes ao fim de cada etapa.

1. **Script congelado** (US3), ainda sobre o código da `main`:
   - gerar `BancoNaMain.sql` (R9) e conferir que reaplicá-lo num banco vazio dá o mesmo dump;
   - nenhum código muda.
2. **Cadastro em Identidade** (US1):
   - `git mv` de `RegistrarUsuario` para o módulo, com a referência a `Contas.Contratos`;
   - endpoint de cadastro no módulo e `AutenticacaoEndpoints` fora do host;
   - `ICadastroIdentidade`, `NovoUsuario` e `UsuarioPreparado` internos;
   - `Bank.Application` removido da solução, dos hosts, dos testes e do Dockerfile;
   - `RegistrarUsuarioTests` e `CadastroIdentidadeTests` com as referências novas;
   - `OpenApiTests` verde (R2).
3. **Assinaturas e consumidor genérico** (US2), ainda em `Bank.Infrastructure`:
   - `AssinaturaDeEventos` e `AddEntradaDeEventos`;
   - `AssinaturasNotificacoes`;
   - `ConsumidoresDeEventos` com a verificação na partida;
   - topologia pelas assinaturas;
   - os dois consumidores e `DescritorFila`/`Filas` removidos;
   - `TopologiaTests`, `TopologiaMensageriaTests`, `ConsumidorSemManipuladorTests` (mais os
     casos de assinatura sem manipulador e repetida) e a suíte do Worker verdes.
4. **Bloco de mensageria** (US2, US4):
   - projeto `Bank.SharedKernel.Mensageria` e `git mv` de `Mensageria/` e `Persistencia/`;
   - `BankDbContext` vai junto, com as 19 migrations e ainda em `public`, para a etapa ser só
     mudança de lugar;
   - `RegistroMensageria` e os hosts;
   - `Bank.Infrastructure` e `Bank.Domain` removidos;
   - testes e carregadores de arquitetura com as referências novas;
   - `KernelMensageria` em `RegrasFronteira`, com a regra MOD-05 dela. Sem isso, o bloco seria
     tratado como kernel puro e o build ficaria vermelho (R11).
5. **Migrations sem o núcleo** (US3):
   - coordenador e `MigracoesRegistro` no lugar dos sete serviços;
   - `BankDbContext` → `MensageriaDbContext` com `HasDefaultSchema("mensageria")`;
   - em cada contexto: apagar `Migrations/`, gerar `Inicial`, acrescentar as chamadas aos `.sql`
     de funções e triggers e criar `HistoricoDaMain`;
   - `AssumirOutboxDoNucleoAntigo.sql`, as consultas com `mensageria.` e os `.sql` antigos
     removidos;
   - `MigracaoBancoTests` e o SQL de preparação dos testes com `mensageria.`;
   - os 10 testes de migrations antigas removidos, depois de conferida a cobertura (R9);
   - `dotnet ef migrations has-pending-model-changes` nos sete contextos.
6. **Fronteiras** (US4):
   - `RegrasFronteira` sem núcleo antigo, com MOD-03 cobrindo módulo → mensageria;
   - `LayerDependencyTests` só com as regras dos hosts;
   - iscas novas e `DeteccaoRegrasTests`;
   - `ExcecoesConhecidas` vazia.
7. **Documentação e prova final** (US4, US5):
   - `docs/desenvolvimento.md` e `docs/extracao-de-modulo.md`;
   - emenda 1.4.0 e o modelo de plano em PR próprio (R12), mesclado antes;
   - roteiro do [quickstart.md](quickstart.md) (Compose, Worker e e2e);
   - comentário na #67 (R14) e checkboxes da #67 e da #58.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
| --- | --- | --- |
| Três `.sql` do bloco de mensageria citam `public` além de `mensageria` (regra "o SQL de um módulo só toca o schema dele"): `ExisteHistoricoDoNucleoAntigo.sql`, `LerHistoricoDoNucleoAntigo.sql` e `AssumirOutboxDoNucleoAntigo.sql` | O bloco herda os objetos que o núcleo antigo deixou em `public`. Reconhecer um banco na `main` exige ler o histórico de `public`. Mover as tabelas, apagar a função e apagar o histórico sem cópia exige citar os dois schemas, uma vez, só num banco na `main` (R7). O coordenador comum não tem SQL próprio | Copiar para `mensageria` e apagar de `public` em dois passos perderia a atomicidade e copiaria dados. Parametrizar schema e tabela no coordenador exigiria montar SQL por string no C#. Deixar a limpeza a cargo do operador viola US3 |
