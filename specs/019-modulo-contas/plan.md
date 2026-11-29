# Implementation Plan: Módulo Contas

**Branch**: `019-modulo-contas` | **Date**: 2026-11-28 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/019-modulo-contas/spec.md` (issue #63, parte da #58)

## Summary

Carteiras, lançamentos, bancos, contas externas, o razão do extrato e a abertura de conta saem do
núcleo antigo para `Modulos/Contas`, no formato da spec 017 com os ajustes da 018. São dois
projetos: `Bank.Modulos.Contas` (interno) e `.Contratos` (público).

O trabalho tem duas partes, nesta ordem (R1):

1. **Origem do lançamento em quatro fases**, ainda no núcleo antigo (R2, R3):
   - expandir: `tipo_origem` + `origem_id`, preenchidos a partir das colunas atuais, com o trigger
     de imutabilidade desligado só dentro da migration;
   - gravar nos dois formatos;
   - parar de gravar nas colunas antigas;
   - contrair: remover as 3 colunas e as 3 FKs e criar a restrição de coerência e a unicidade por
     origem e direção.

   Cada fase é um commit com a suíte verde e um teste de migração.
2. **Extração**: segue a spec 018.
   - O contrato público expõe:
     - `CarteiraId` e os enums do lançamento;
     - as consultas (carteira do usuário, usuários das carteiras, razão paginado);
     - a movimentação (`BloquearAsync`, `DebitarAsync` e `CreditarAsync`, com origem, na unidade de
       trabalho de quem chama), a abertura de conta e `ErrosContas` (R4, R7, R8, R11).
   - Transferência, fatura, antecipação, liquidação e cadastro passam a movimentar pelo contrato.
     A unidade de transferência vira adaptador da unidade genérica (R5, R6).
   - O módulo implementa a porta `ICarteiraDoTitular` de Identidade (R9) e mapeia
     `/carteiras/minha` (R10).
   - O extrato continua em Transferências, que compõe a contraparte sobre o razão de Contas (R8).
   - Dados no schema `contas`: uma migration do núcleo remove as 4 FKs para `carteiras`; o módulo
     tem uma linha de base vazia e `MoverParaSchemaContas` (tabelas, sequência, função de dígito e
     trigger próprio) (R13).

Contrato HTTP, eventos e métricas não mudam.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: as das specs 002 a 018. **Nenhum pacote novo** (R18).

**Storage**: PostgreSQL 18, com o novo schema `contas`: 4 tabelas, 1 sequência, 2 funções e
histórico próprio. São 6 migrations:

- 4 do núcleo antigo: as fases 1, 3 e 4 e `RemoverDependenciasDeContas`;
- 2 do módulo: `LinhaDeBase` e `MoverParaSchemaContas`.

**Testing**: xUnit v3, ArchUnitNET, Testcontainers, `WebApplicationFactory`, Vitest e Playwright. Os
testes novos e os adaptados estão no R15.

**Target Platform**: contêineres Linux (Compose) e SDK local.

**Project Type**: web-service + worker (backend). O frontend só muda no SQL de apoio dos testes e2e.

**Performance Goals**: nenhuma meta nova.

- O comprovante e o extrato trocam um join por uma leitura indexada a mais, em lote (usuários das
  carteiras pela chave primária).
- O débito e o crédito fazem o mesmo `FOR UPDATE` de hoje.
- A fase 1 atualiza todos os lançamentos uma vez, na migration. No volume de demonstração isso leva
  segundos.

**Constraints**:

- Contrato HTTP, eventos e meters idênticos (FR-008, FR-024, SC-002), com o OpenAPI comparado
  normalizado.
- Lista de exceções vazia, sem emenda na constituição (FR-013).
- Movimentações atômicas e na mesma ordem de bloqueio (FR-004, FR-005, Princípio IV).
- Lançamentos imutáveis em todas as fases (FR-018).
- Nenhuma FK, join ou SQL atravessando `contas` (FR-021, FR-022).
- Os testes só mudam referências, exceto os dublês das unidades divididas (FR-025).

**Scale/Scope**:

- 2 projetos novos de produção: `Bank.Modulos.Contas` e `.Contratos`.
- Cerca de 25 arquivos movidos para o módulo:
  - Domain: `Carteiras` e `Bancos`, mais `Lancamento` e `LancamentoId`;
  - Application: `ObterMinhaCarteira`, `SaldoInicialOptions` e as interfaces internas;
  - Infrastructure: 4 mapeamentos e `ConversoresBancarios`, consultas, movimentação, abertura,
    gerador de número, aberturas na inicialização e 4 arquivos SQL;
  - Endpoints: `CarteirasEndpoints`.
- 10 casos de uso do núcleo antigo ajustados: `RealizarTransferencia`, `ObterExtrato` (via
  `ExtratoConsultas`), `ConsultarLimites`, `ConsultarTransferencia` (via `TransferenciaRepositorio`),
  `EmitirCobranca`, `PagarFatura`, `AnteciparRecebivel`, `ProcessarDia`, `RegistrarUsuario` e a
  porta da carteira do titular.
- Cerca de 60 arquivos com o `using` de `CarteiraId` ajustado.
- 5 histórias.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 3 clarificações; issue #63; branch = pasta. Os ajustes do plano na spec estão no R17 e entram no mesmo PR | ✅ |
| II. Camadas e testes de arquitetura | Módulo com Domain, Application, Infrastructure e Endpoints (MOD-04). O endpoint do módulo só transporta. Os hosts só registram (MOD-06) | ✅ |
| III. ProblemDetails | `type`, status, `detail` e títulos iguais. `saldo-insuficiente` e `carteira-nao-encontrada` passam a ser publicados por `ErrosContas.Titulos` (R11) | ✅ |
| IV. Integridade financeira | Débito e crédito na unidade de quem chama, sem transação própria (R4). A transferência passa para a unidade compartilhada (R5). Ordem de bloqueio, `ReadCommitted`, `xmin` e idempotência mantidos. Imutabilidade garantida em todas as fases (R2). Sem saga | ✅ |
| V. Contratos | OpenAPI semanticamente idêntico; eventos iguais; contrato interno em `contracts/contrato-publico-contas.md` | ✅ |
| VI. Observabilidade | Nenhum meter, instrumento ou tag muda. O log de aberturas vai para o namespace do módulo (R16) | ✅ |
| VII. Testes; lista que só diminui | Testes de migração por fase e de schema, testes de movimentação e de contrato HTTP (R15). `ExcecoesConhecidas` vazia | ✅ |
| VIII. Módulo com Domain, Application, Infrastructure e contrato; o resto `internal` | Dois projetos. `ModuloContas` é o único tipo público fora do contrato | ✅ |
| VIII. Só o contrato público de outro módulo | Núcleo antigo e hosts usam `Bank.Modulos.Contas.Contratos` e `ModuloContas`. Contas usa só `Bank.Modulos.Identidade.Contratos` | ✅ |
| VIII. Dados próprios, sem FK, join nem navegação | Schema `contas`; 3 FKs de `lancamentos` e 4 para `carteiras` removidas; comprovante e extrato sem join (R8, R13) | ✅ |
| VIII. Comunicação síncrona na mesma transação quando o IV exige | Movimentação e abertura pelo contrato, dentro da unidade de quem chama (R4, R7) | ✅ |
| VIII. Shared Kernel mínimo | Nada novo no kernel | ✅ |
| Restrições: estrutura `Modulos/<Nome>` | `Modulos/Contas/` | ✅ |
| Restrições: SQL em `.sql` no módulo dono | 4 arquivos movidos e qualificados com `contas.` (R14) | ✅ |
| Restrições: identificadores tipados | `CarteiraId` e `LancamentoId` no contrato. `OrigemId` (tipado) guarda o id da operação de outro módulo sem conhecer o tipo dela; `TipoOrigem` diz qual é (R3; ajustado na implementação, `IdentificadoresTipadosTests`) | ✅ |
| Restrições: dependência nova justificada | Nenhuma | ✅ |
| Fluxo: branch e commits | Branch `019-modulo-contas`; Conventional Commits; um commit por etapa da ordem abaixo, com as fases da origem em commits separados | ✅ |

**Gate do Princípio VIII (template)**:

- **Módulo dono**: Contas.
- **Código novo**: no módulo. O núcleo antigo só recebe as adaptações exigidas pela extração: os
  casos de uso pelo contrato, os adaptadores da unidade e as migrations de FK e das fases.
- **Contrato usado pelo núcleo antigo e pelos hosts**: `CarteiraId`, `LancamentoId`,
  `TipoLancamento`, `DirecaoLancamento`, `TipoOrigem`, `OrigemLancamento`, `TipoContaBancaria`,
  `IConsultasContas`, `IMovimentacaoContas`, `IAberturaContas`, `RestricoesContas` e `ErrosContas`.
- **Dados**: em `contas`, sem FK, join ou navegação com outros schemas.
- **Comunicação**: síncrona, numa transação. Nenhum evento novo.
- **Shared Kernel**: sem mudança.
- **Exceções**: nenhuma, a lista continua vazia.

**Resultado pré-pesquisa**: aprovado. **Re-check pós-design**: aprovado, sem itens em Complexity
Tracking.

## Project Structure

### Documentation (this feature)

```text
specs/019-modulo-contas/
├── plan.md
├── research.md                       # R1–R18
├── data-model.md                     # entidades, fases da origem, banco depois da migração
├── quickstart.md                     # roteiro de validação (suíte, fases, migração, OpenAPI, e2e, #67)
├── contracts/
│   └── contrato-publico-contas.md    # Bank.Modulos.Contas.Contratos e ModuloContas
├── checklists/requirements.md
└── tasks.md                          # /speckit-tasks
```

### Source Code (repository root)

```text
docs/desenvolvimento.md                                   # seção de módulos: Contas
scripts/sql/dados-bancarios/*.sql                         # schema contas (R14)
src/frontend/e2e/{apoio,apoioCartao}.ts, inicio.spec.ts, telemetria.spec.ts   # schema contas
src/backend/
├── Bank.slnx                                             # + Modulos/Contas (2)
├── Dockerfile                                            # COPY dos 2 .csproj novos
├── src/
│   ├── Modulos/Contas/
│   │   ├── Bank.Modulos.Contas.Contratos/                # CarteiraId, LancamentoId, enums, OrigemLancamento, DTOs,
│   │   │                                                 # IConsultasContas, IMovimentacaoContas, IAberturaContas,
│   │   │                                                 # RestricoesContas, ErrosContas
│   │   └── Bank.Modulos.Contas/
│   │       ├── ModuloContas.cs                           # Add…, Add…Api, Add…Worker, Map…
│   │       ├── Domain/Carteiras/                         # Carteira, Lancamento (DeMovimentacao, Abertura)
│   │       ├── Domain/Bancos/                            # Banco, ContaBancaria, ContaExterna, ContaExternaId
│   │       ├── Application/                              # ObterMinhaCarteira, SaldoInicialOptions, MovimentacaoContas,
│   │       │                                             # AberturaContas, Abstracoes (IGeradorNumeroConta, repositório)
│   │       ├── Infrastructure/Persistencia/              # ContasDbContext, Configuracoes/ (4 + ConversoresBancarios),
│   │       │                                             # ConsultasContas, CarteiraRepositorio, GeradorNumeroConta,
│   │       │                                             # Sql/Consultas/*.sql (4), SqlContas, Migrations/ (LinhaDeBase, MoverParaSchemaContas),
│   │       │                                             # MigracoesContasNaInicializacao, LancamentosDeAberturaNaInicializacao
│   │       ├── Infrastructure/Identidade/CarteiraDoTitular.cs   # porta de Identidade (R9)
│   │       └── Endpoints/CarteirasEndpoints.cs           # /carteiras/minha
│   ├── Bank.Domain/                                      # − Carteiras/, Bancos/, Lancamento*; Transferencia sem Carteira (R5);
│   │                                                     # Fatura e Recebivel montam a descrição do lançamento (R6)
│   ├── Bank.Application/
│   │   ├── Abstracoes/                                   # − ICarteiraConsultas, ICarteiraRepositorio, IGeradorNumeroConta;
│   │   │                                                 # IUnidadeDeTransferencia sem BloquearCarteirasAsync; IExtratoConsultas
│   │   ├── Transferencias/                               # RealizarTransferencia, ConsultarLimites, ObterExtrato
│   │   ├── Faturas/PagarFatura.cs, Recebiveis/AnteciparRecebivel.cs, Processamento/ProcessarDia.cs
│   │   ├── Cobrancas/EmitirCobranca.cs
│   │   └── Usuarios/RegistrarUsuario.cs                  # chama IAberturaContas (R7); − SaldoInicialOptions
│   ├── Bank.Infrastructure/
│   │   ├── Persistencia/BankDbContext.cs                 # − Carteiras, Lancamentos, Bancos, ContasExternas, sequência
│   │   ├── Persistencia/UnidadeDeTransferencia.cs        # adaptador da genérica (R5)
│   │   ├── Persistencia/ExtratoConsultas.cs              # razão de Contas + contraparte (R8)
│   │   ├── Persistencia/TransferenciaRepositorio.cs      # usuários das carteiras pelo contrato
│   │   ├── Persistencia/Configuracoes/                   # − HasOne<Carteira>() em 3; − 4 mapeamentos de Contas
│   │   ├── Persistencia/Migrations/                      # + 3 fases + RemoverDependenciasDeContas (editada)
│   │   └── DependencyInjection.cs                        # − registros de Contas
│   ├── Bank.Api/
│   │   ├── Endpoints/CarteirasEndpoints.cs               # removido (vai para o módulo)
│   │   ├── ErrorHandling/ResultadoHttpExtensions.cs      # + ErrosContas.Titulos
│   │   ├── Modulos/RegistroModulos.cs                    # + AddModuloContas().AddModuloContasApi(); MapModuloContas()
│   │   └── Program.cs                                    # − MapCarteirasEndpoints
│   └── Bank.Worker/Modulos/RegistroModulos.cs            # + AddModuloContas().AddModuloContasWorker()
└── tests/
    ├── Bank.ArchitectureTests/                           # IdentificadoresTipados, SqlEmbutido, PontoDeRegistro com Contas
    ├── Bank.UnitTests/                                   # CarteiraTests; dublês do contrato; usings
    └── Bank.IntegrationTests/                            # MigracaoOrigemLancamentoTests, MigracaoContasTests,
                                                          # MovimentacaoContasTests, ContratoHttpContasTests; schema contas no SQL
```

**Structure Decision**: segue o "Option 0" do template, com o segundo `Modulos/<Nome>` real. Os
testes do módulo ficam nos três projetos de teste existentes, com `InternalsVisibleTo`, como em
Identidade.

## Ordem de implementação

Cada etapa vira um commit. Build e suíte ficam verdes ao fim de todas as etapas, exceto a 6, que é
intermediária (ver a etapa 7).

1. **Fase 1, expandir** (US4):
   - migration `AdicionarOrigemAosLancamentos` com o preenchimento e o trigger desligado só dentro
     dela;
   - `TipoOrigem?` e `OrigemId?` no `Lancamento`;
   - `MigracaoOrigemLancamentoTests` para a fase.
2. **Fase 2, gravar nos dois formatos** (US4):
   - as fábricas preenchem a origem e as colunas antigas;
   - o extrato acha a transferência por `origem_id`;
   - teste da fase.
3. **Fase 3, parar de gravar nas antigas** (US4):
   - migration `DeixarDeExigirColunasAntigasDeOrigem`;
   - as fábricas só preenchem a origem;
   - teste da fase.
4. **Fase 4, contrair** (US4):
   - migration `RemoverColunasAntigasDeOrigem`, com as restrições novas;
   - as propriedades antigas saem;
   - `InserirLancamentoDeAbertura.sql` ajustado;
   - teste da fase e do `Down`.
5. **Esqueleto do módulo e contrato** (US2, US3):
   - os 2 projetos, `ModuloContas` e o registro nos hosts;
   - `CarteiraId`, `LancamentoId`, `TipoLancamento`, `DirecaoLancamento` e `TipoContaBancaria`
     movidos para o contrato, com os usings do núcleo antigo, dos hosts e dos testes;
   - `ErrosContas` e os títulos.
6. **Domínio, aplicação e infraestrutura no módulo** (US1, US2):
   - `git mv` de Carteiras, Bancos e Lancamento;
   - `ContasDbContext` ainda no schema `public`, com mapeamentos e consultas;
   - movimentação, abertura e gerador de número;
   - aberturas na inicialização;
   - porta `ICarteiraDoTitular`;
   - `/carteiras/minha`;
   - migration do núcleo `RemoverDependenciasDeContas`, editada, e `LinhaDeBase` vazia do módulo.
7. **Consumidores pelo contrato** (US1, US3):
   - `Transferencia` sem `Carteira`;
   - `UnidadeDeTransferencia` como adaptador;
   - transferência, limites, comprovante, extrato, cobrança, fatura, antecipação, liquidação e
     cadastro;
   - `MovimentacaoContasTests` e `CarteiraTests`.

   **Primeiro ponto com build e suíte verdes desde a etapa 5**, porque a etapa 6 torna internos os
   tipos que esses casos de uso usam.
8. **Schema** (US5):
   - `HasDefaultSchema("contas")` e a migration `MoverParaSchemaContas`;
   - SQL qualificado, scripts operacionais, SQL de testes e e2e;
   - `MigracaoContasTests`;
   - `has-pending-model-changes` nos três contextos.
9. **Documentação e prova final**:
   - `docs/desenvolvimento.md`;
   - roteiro do [quickstart.md](quickstart.md) (OpenAPI normalizado, `schema.d.ts`, e2e);
   - comentário na #67;
   - checkboxes da #63.

## Complexity Tracking

Nenhuma violação nem complexidade extra a justificar. Nada novo no Shared Kernel, nenhuma regra de
fronteira nova e nenhum pacote novo.
