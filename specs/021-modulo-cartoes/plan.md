# Implementation Plan: Módulo Cartões

**Branch**: `021-modulo-cartoes` | **Date**: 2026-11-29 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/021-modulo-cartoes/spec.md` (issue #66, parte da #58)

## Summary

Cartões, bandeiras, dados derivados, autorizações, compras, faturas, lançamentos, consulta e pagamento
de fatura e a parte de Cartões do processamento diário saem do núcleo antigo para `Modulos/Cartoes`,
no formato da spec 017 com os ajustes das specs 018 a 020. São dois projetos: `Bank.Modulos.Cartoes`
(interno) e `.Contratos` (público).

O pagamento de fatura já debita por Contas (RN-01). O trabalho é quebrar o que ainda prende Cartões
ao núcleo antigo, nesta ordem (R1):

1. **Processamento diário em duas rotinas**, ainda no núcleo antigo, com a base de agendamento no
   Shared Kernel (R9, R10).
2. **Métricas separadas**: cobranças e recebíveis num tipo do núcleo antigo, cartões e faturas noutro,
   no mesmo medidor (R11).
3. **Contrato de Cartões** (`IPagamentosCartoes`, `IConsultasCartoes`, `ReferenciaCobranca` e tipos de
   apoio), implementado ainda sobre o `BankDbContext` (R2 a R6).
4. **Pagamento de cobrança pelo contrato**: a cobrança deixa de conhecer cartão, fatura e autorização
   (R7, R8).
5. **Extração**: domínio, casos de uso, persistência, dados do cartão, opções, métricas, endpoints e a
   rotina do Worker no módulo, com `CartoesDbContext` ainda em `public` (R12 a R15).
6. **Schema `cartoes`**: a migration do núcleo tira as entidades do modelo e remove as três FKs entre
   contextos; o módulo tem linha de base vazia e `MoverParaSchemaCartoes`, com trigger de
   imutabilidade próprio (R16, R17).

Contrato HTTP, evento `cobranca.paga`, métricas e logs não mudam.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: as das specs 002 a 020. **Nenhum pacote novo**. O
`Bank.SharedKernel.Infrastructure` passa a referenciar o framework `Microsoft.AspNetCore.App`, que os
módulos e os hosts já usam (R19).

**Storage**: PostgreSQL 18, com o novo schema `cartoes`: 6 tabelas, 1 função, 3 triggers e histórico
próprio. São 4 migrations:

- 2 do núcleo antigo: `RemoverFksDeCartoesParaCobrancas` (as 2 FKs de autorizações e compras para
  cobranças, junto com a troca para `ReferenciaCobranca`) e `RemoverCartoesDoNucleo` (editada: sem
  `DropTable`, só remove a FK de cobranças para bandeiras);
- 2 do módulo: `LinhaDeBase` (vazia) e `MoverParaSchemaCartoes`.

Cobranças, recebíveis, outbox e eventos processados continuam em `public`.

**Testing**: xUnit v3, ArchUnitNET, Testcontainers, `WebApplicationFactory`, Vitest e Playwright. Os
testes novos, divididos e adaptados estão no R18.

**Target Platform**: contêineres Linux (Compose) e SDK local.

**Project Type**: web-service + worker (backend). O frontend só muda no SQL de apoio do e2e (R17).

**Performance Goals**: nenhuma meta nova. As consultas são as mesmas, agora sobre `cartoes.*`. O
pagamento de cobrança faz uma leitura a mais em Identidade nas recusas (R7). O processamento diário
passa a selecionar cartões e recebíveis em rotinas separadas, cada uma com a própria consulta de hoje.

**Constraints**:

- Contrato HTTP (OpenAPI normalizado), evento `cobranca.paga`, métricas e logs idênticos (FR-003,
  FR-005, FR-014, FR-018, SC-002).
- Lista de exceções vazia, sem emenda na constituição (FR-016, FR-017).
- Pagamento de cobrança e de fatura atômicos e idempotentes, com a mesma ordem de bloqueio (cobrança →
  cartão; cartão → carteira) (FR-004, FR-009, FR-011, Princípio IV).
- Autorizações, compras e lançamentos imutáveis antes e depois da migração (FR-020).
- Nenhuma FK, join ou SQL de produção atravessando `cartoes` (FR-022, FR-024).
- Os testes só mudam referências, exceto os de unidades divididas: `PagarCobrancaTests` e
  `ProcessarDiaTests` (FR-026).

**Scale/Scope**:

- 2 projetos novos de produção: `Bank.Modulos.Cartoes` e `.Contratos`.
- Cerca de 45 arquivos movidos para o módulo:
  - Domain: as 6 entidades, 8 value objects e regras, 2 classes de erros e 5 identificadores (R15);
  - Application: `SolicitarCartao`, `ObterMeuCartao`/`ExibirDadosCartao`, `ConsultarFaturas`,
    `PagarFatura`, `CartoesOptions`, `MetricasCartoes`, as abstrações de repositório, consultas e dados
    do cartão; novos `PagamentosCartoes`, `ConsultasCartoes`, `ProcessarCartoesDoDia` e
    `MetricasProcessamentoCartoes`;
  - Infrastructure: 6 configurações, `CartaoRepositorio`, `FaturaRepositorio`, `FaturaConsultas`,
    `DadosCartaoHmac`, `ChaveCartoesOptions`, `UnidadeDeCartoes`, `CartoesDbContext`, migrations,
    `BloquearCartao.sql` e o SQL do trigger, `ProcessamentoCartoesHospedado`;
  - Endpoints: `CartoesEndpoints` e `FaturasEndpoints`.
- Shared Kernel: `RotinaDiariaHospedada` e `RotinaDiariaOptions` (R10).
- Núcleo antigo ajustado: `Cobranca`, `PagamentoCobranca`, `PagarCobranca`, `DetalheCobranca`,
  `ICobrancaRepositorio`/`CobrancaRepositorio`, `IUnidadeDeTrabalhoNucleo`/`UnidadeDeTrabalho`,
  `ProcessarDia`, `ProcessamentoDiarioHospedado`, `MetricasCobrancas` (nova), `MetricasProcessamento`,
  `CobrancaConfiguracao`, `BankDbContext`, os dois `DependencyInjection`, `ResultadoHttpExtensions`,
  `EndpointsComuns` e `CobrancasEndpoints`.
- 5 histórias.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 3 clarificações; issue #66; branch = pasta. As precisões do plano na spec estão no R20 e entram no mesmo PR | ✅ |
| II. Camadas e testes de arquitetura | Módulo com Domain, Application, Infrastructure e Endpoints (MOD-04). Os endpoints só transportam. Os hosts só registram (MOD-06) | ✅ |
| III. ProblemDetails | `type`, status, `detail` e títulos iguais. Os três títulos de recusa vão para `ErrosCartoes.Titulos` no contrato; os demais de cartão e fatura, para o módulo (R14) | ✅ |
| IV. Integridade financeira | Pagamento de cobrança: cobrança, recebível e evento (núcleo) com autorização, compra e limite (Cartões) num commit da unidade compartilhada, por chamada síncrona ao contrato. Pagamento de fatura: débito por Contas na mesma unidade. Ordem de bloqueio, idempotência e imutabilidade mantidas (R5 a R7, R16). Sem saga | ✅ |
| V. Contratos | OpenAPI semanticamente idêntico, com um só schema `BandeiraResposta` (R14); evento `cobranca.paga` sem mudança; contrato interno em `contracts/contrato-publico-cartoes.md` | ✅ |
| VI. Observabilidade | Mesmos medidores, instrumentos, tags, spans e logs, agora emitidos pelo dono (R11). Nenhum dado de cartão em log ou métrica (`DadosCartaoInformados` mascarado) | ✅ |
| VII. Testes; lista que só diminui | Testes de migração, de contrato HTTP, do contrato de pagamento e da rotina diária (R18). `ExcecoesConhecidas` vazia | ✅ |
| VIII. Módulo com Domain, Application, Infrastructure e contrato; o resto `internal` | Dois projetos. `ModuloCartoes` é o único tipo público fora do contrato | ✅ |
| VIII. Só o contrato público de outro módulo | Núcleo antigo e hosts usam `Bank.Modulos.Cartoes.Contratos` e `ModuloCartoes`. Cartões usa só os contratos de Identidade e Contas | ✅ |
| VIII. Dados próprios, sem FK, join nem navegação | Schema `cartoes`; as três FKs com `cobrancas` saem; a idempotência e a bandeira deixam de juntar tabelas de contextos diferentes (R6, R8, R16) | ✅ |
| VIII. Comunicação síncrona na mesma transação quando o IV exige; eventos pelo outbox | Autorização e compra síncronas na transação da cobrança; `cobranca.paga` continua pelo outbox do núcleo antigo; o processamento diário não tem comunicação entre as rotinas | ✅ |
| VIII. Shared Kernel mínimo | `RotinaDiariaHospedada` + `RotinaDiariaOptions`, abstração técnica de hospedagem. Justificativa em Complexity Tracking | ✅ (justificado) |
| Restrições: estrutura `Modulos/<Nome>` | `Modulos/Cartoes/` | ✅ |
| Restrições: SQL em `.sql` no módulo dono | `BloquearCartao.sql`, `ProtegerRegistrosDeCartao.sql` e `RemoverProtecaoRegistrosDeCartao.sql` no módulo (R16, R17) | ✅ |
| Restrições: identificadores tipados | `ReferenciaCobranca` no contrato; identificadores de Cartões internos; `UsuarioId` e `CarteiraId` dos contratos (R3) | ✅ |
| Restrições: dependência nova justificada | Nenhum pacote; só o framework compartilhado no kernel de infraestrutura (R19) | ✅ |
| Fluxo: branch e commits | Branch `021-modulo-cartoes`; Conventional Commits; um commit por etapa da ordem abaixo | ✅ |

**Gate do Princípio VIII (template)**:

- **Módulo dono**: Cartões.
- **Código novo**: no módulo e no Shared Kernel. O núcleo antigo só recebe as adaptações exigidas pela
  extração: pagamento de cobrança pelo contrato, rotina de recebíveis separada, métricas de cobranças
  separadas e a migration que tira as entidades do modelo.
- **Contrato usado pelo núcleo antigo e pelos hosts**: `IPagamentosCartoes`, `IConsultasCartoes`,
  `ReferenciaCobranca`, `DadosCartaoInformados`, `PedidoAutorizacao`, `DecisaoBandeira`,
  `PagamentoAprovadoCartao`, `MotivoRecusa`, `ResultadoDecisao`, `ErrosCartoes`, `RestricoesCartoes`,
  `BandeiraResposta` e `ModuloCartoes` (registro e nomes de medidor e fonte).
- **Dados**: em `cartoes`, sem FK, join ou navegação com outros schemas.
- **Comunicação**: síncrona com Identidade (titular), Contas (débito da fatura) e, no sentido oposto,
  do núcleo antigo para Cartões (autorização). Nenhum evento novo.
- **Shared Kernel**: `RotinaDiariaHospedada` e `RotinaDiariaOptions` (justificados abaixo).
- **Exceções**: nenhuma, a lista continua vazia.

**Resultado pré-pesquisa**: aprovado com o Shared Kernel a justificar. **Re-check pós-design**:
aprovado; a base de agendamento não carrega regra de contexto e é usada pelas duas rotinas.

## Project Structure

### Documentation (this feature)

```text
specs/021-modulo-cartoes/
├── plan.md
├── research.md                          # R1–R20
├── data-model.md                        # entidades, restrições, imutabilidade, Cobranças, banco depois da migração
├── quickstart.md                        # roteiro de validação (suíte, pagamento, Worker, migração, OpenAPI, e2e, #67)
├── contracts/
│   └── contrato-publico-cartoes.md      # Contratos e ModuloCartoes
├── checklists/requirements.md
└── tasks.md                             # /speckit-tasks
```

### Source Code (repository root)

```text
docs/desenvolvimento.md                                     # seção de módulos: Cartões
src/frontend/e2e/apoioCartao.ts                             # prepararFatura com o schema cartoes (R17)
src/backend/
├── Bank.slnx                                               # + Modulos/Cartoes (2)
├── Dockerfile                                              # COPY dos 2 .csproj novos
├── src/
│   ├── SharedKernel/Bank.SharedKernel.Infrastructure/
│   │   └── Hospedagem/RotinaDiariaHospedada.cs             # base + RotinaDiariaOptions e validador (R10)
│   ├── Modulos/Cartoes/
│   │   ├── Bank.Modulos.Cartoes.Contratos/                 # IPagamentosCartoes, IConsultasCartoes, ReferenciaCobranca,
│   │   │                                                   # DadosCartaoInformados, PedidoAutorizacao, DecisaoBandeira,
│   │   │                                                   # PagamentoAprovadoCartao, MotivoRecusa, ResultadoDecisao,
│   │   │                                                   # ErrosCartoes, RestricoesCartoes, BandeiraResposta
│   │   └── Bank.Modulos.Cartoes/
│   │       ├── ModuloCartoes.cs                            # Add…, Add…Api, Add…Worker, Map…, nomes de medidor e fonte
│   │       ├── Domain/                                     # Cartao, Bandeira, AutorizacaoCartao, CompraCartao, Fatura,
│   │       │                                               # LancamentoFatura, value objects, ErrosCartao, ErrosFatura, ids
│   │       ├── Application/                                # SolicitarCartao, ObterMeuCartao, ExibirDadosCartao, ListarFaturas,
│   │       │                                               # ObterFatura, PagarFatura, PagamentosCartoes, ConsultasCartoes,
│   │       │                                               # ProcessarCartoesDoDia, CartoesOptions, Observabilidade/, Abstracoes/
│   │       ├── Infrastructure/
│   │       │   ├── Persistencia/                           # CartoesDbContext, Configuracoes/ (6), CartaoRepositorio,
│   │       │   │                                           # FaturaRepositorio, FaturaConsultas, UnidadeDeCartoes,
│   │       │   │                                           # Migrations/ (LinhaDeBase, MoverParaSchemaCartoes),
│   │       │   │                                           # Sql/Consultas/BloquearCartao.sql, Sql/Procedures/*.sql (2),
│   │       │   │                                           # MigracoesCartoesNaInicializacao
│   │       │   ├── Seguranca/                              # DadosCartaoHmac, ChaveCartoesOptions
│   │       │   └── Processamento/                          # ProcessamentoCartoesHospedado
│   │       └── Endpoints/                                  # CartoesEndpoints, FaturasEndpoints
│   ├── Bank.Domain/
│   │   ├── Cartoes/                                        # removido (módulo)
│   │   └── Cobrancas/                                      # Cobranca e PagamentoCobranca pelo contrato (R7)
│   ├── Bank.Application/
│   │   ├── Cartoes/, Faturas/                              # removidos (módulo)
│   │   ├── Abstracoes/                                     # − ICartaoRepositorio, IFaturaRepositorio, IFaturaConsultas,
│   │   │                                                   # IDadosCartao; ICobrancaRepositorio e IUnidadeDeTrabalhoNucleo ajustados
│   │   ├── Cobrancas/                                      # PagarCobranca e DetalheCobranca pelo contrato
│   │   ├── Processamento/ProcessarDia.cs                   # só recebíveis (R9)
│   │   ├── Observabilidade/                                # − MetricasCartoes; + MetricasCobrancas; MetricasProcessamento só liquidação
│   │   └── DependencyInjection.cs                          # − registros de Cartões
│   ├── Bank.Infrastructure/
│   │   ├── Persistencia/BankDbContext.cs                   # − 6 DbSets e conversores de Cartões
│   │   ├── Persistencia/Configuracoes/                     # − 6 configurações; CobrancaConfiguracao sem FK para bandeiras
│   │   ├── Persistencia/{CartaoRepositorio,FaturaRepositorio,FaturaConsultas}.cs   # removidos (módulo)
│   │   ├── Persistencia/CobrancaRepositorio.cs             # sem autorização, compra e consulta por chave
│   │   ├── Persistencia/UnidadeDeTrabalho.cs               # RestricoesCartoes.EhPagamentoDuplicado
│   │   ├── Persistencia/Sql/Consultas/BloquearCartao.sql   # removido (módulo)
│   │   ├── Persistencia/Migrations/                        # + RemoverFksDeCartoesParaCobrancas, RemoverCartoesDoNucleo (editada)
│   │   ├── Processamento/                                  # ProcessamentoDiarioHospedado herda RotinaDiariaHospedada
│   │   ├── Seguranca/                                      # removido (módulo)
│   │   └── DependencyInjection.cs                          # − registros de Cartões
│   ├── Bank.Api/
│   │   ├── Endpoints/{CartoesEndpoints,FaturasEndpoints}.cs   # removidos (módulo)
│   │   ├── Endpoints/EndpointsComuns.cs                    # − BandeiraResposta (contrato)
│   │   ├── Endpoints/CobrancasEndpoints.cs                 # BandeiraResposta e IConsultasCartoes do contrato
│   │   ├── ErrorHandling/ResultadoHttpExtensions.cs        # − títulos de cartão e fatura; + ErrosCartoes.Titulos
│   │   ├── Observability/TelemetryExtensions.cs            # ModuloCartoes.NomeMedidor
│   │   ├── Modulos/RegistroModulos.cs                      # + AddModuloCartoes().AddModuloCartoesApi(); MapModuloCartoes()
│   │   └── Program.cs                                      # − MapCartoesEndpoints, MapFaturasEndpoints
│   └── Bank.Worker/                                        # RegistroModulos: + AddModuloCartoes().AddModuloCartoesWorker();
│                                                           # TelemetriaWorker: nomes do ModuloCartoes
└── tests/
    ├── Bank.ArchitectureTests/                             # IdentificadoresTipados, SqlEmbutido, PontoDeRegistro com Cartões
    ├── Bank.UnitTests/                                     # testes de Cartões pelo módulo; PagarCobrancaTests e ProcessarDiaTests
    │                                                       # divididos; PagamentosCartoesTests, ProcessarCartoesDoDiaTests,
    │                                                       # RotinaDiariaHospedadaTests
    └── Bank.IntegrationTests/                              # MigracaoCartoesTests, ContratoHttpCartoesTests;
                                                            # schema cartoes no SQL de preparação (R17)
```

**Structure Decision**: o quarto `Modulos/<Nome>` real, no formato das specs 018 a 020. Os testes do
módulo ficam nos três projetos de teste existentes, com `InternalsVisibleTo`.

## Ordem de implementação

Cada etapa vira um commit. Build e suíte ficam verdes ao fim de todas as etapas, exceto a 5, que é
intermediária (ver a etapa 6).

1. **Processamento diário em duas rotinas** (US3):
   - `RotinaDiariaHospedada` e `RotinaDiariaOptions` no kernel de infraestrutura, com
     `RotinaDiariaHospedadaTests`;
   - `ProcessarCartoesDoDia`, `MetricasProcessamentoCartoes` e `ProcessamentoCartoesHospedado`, ainda
     no núcleo antigo; `ProcessarDia` e `MetricasProcessamento` só com recebíveis;
   - `ProcessarDiaTests` dividido; `ProcessamentoDiarioTests` e `VolumeProcessamentoTests` verdes.
2. **Métricas separadas** (US1, US4): `MetricasCobrancas` no núcleo antigo; `MetricasCartoes` só com
   cartões, autorizações e faturas; `DadosSensiveisCartaoTests` verde.
3. **Esqueleto do módulo e contrato** (US2, US4):
   - os 2 projetos, `ModuloCartoes` e o registro nos hosts;
   - tipos do contrato; `ReferenciaCobranca` em `AutorizacaoCartao` e `CompraCartao`, com a migration
     `RemoverFksDeCartoesParaCobrancas` no mesmo commit (R16);
   - `MotivoRecusa` e `ErrosCartoes` no contrato, com os usings do núcleo antigo;
   - `BandeiraResposta` no contrato.
4. **Pagamento de cobrança pelo contrato** (US2):
   - `PagamentosCartoes` e `ConsultasCartoes` implementados no núcleo antigo, sobre o `BankDbContext`,
     ainda com os tipos de Cartões lá;
   - `PagarCobranca`, `PagamentoCobranca`, `Cobranca`, `DetalheCobranca`, `CobrancaRepositorio` e
     `UnidadeDeTrabalho` pelo contrato (R7, R8);
   - `PagarCobrancaTests` dividido e `PagamentosCartoesTests`; `ConcorrenciaPagamentoTests` verde.
5. **Domínio, aplicação, infraestrutura e endpoints no módulo** (US1):
   - `git mv` do domínio, dos casos de uso, das abstrações, das métricas, das opções, dos dados do
     cartão, da persistência, da rotina do Worker, da implementação do contrato e dos endpoints;
   - `CartoesDbContext` ainda em `public`; migration do núcleo `RemoverCartoesDoNucleo` (editada) e
     `LinhaDeBase` vazia do módulo;
   - títulos de cartão e fatura no módulo; nomes de medidor e fonte no `ModuloCartoes`.
6. **Hosts e testes pelo módulo** (US1, US4):
   - `RegistroModulos`, `Program`, telemetria e `DependencyInjection` sem Cartões;
   - testes movidos e dublês com as referências novas; `ContratoHttpCartoesTests`;
   - arquitetura com Cartões.

   **Primeiro ponto com build e suíte verdes desde a etapa 4**, porque a etapa 5 torna internos os
   tipos que os hosts e os testes usam.
7. **Schema** (US5):
   - `HasDefaultSchema("cartoes")` e a migration `MoverParaSchemaCartoes`, com o trigger próprio;
   - `BloquearCartao.sql` com `cartoes.cartoes`;
   - SQL de preparação dos testes de integração e do e2e (R17);
   - `MigracaoCartoesTests`;
   - `has-pending-model-changes` nos cinco contextos.
8. **Documentação e prova final**:
   - `docs/desenvolvimento.md` (inclui a nota da métrica na corrida de chave duplicada, R11);
   - precisões do R20 na spec;
   - roteiro do [quickstart.md](quickstart.md) (OpenAPI normalizado, `schema.d.ts`, Worker, e2e);
   - comentário na #67;
   - checkboxes da #66.

## Complexity Tracking

| Item no Shared Kernel | Por que é necessário | Alternativa mais simples rejeitada porque |
| --- | --- | --- |
| `RotinaDiariaHospedada` + `RotinaDiariaOptions` | Laço, escopo, captura de falha e espera até a próxima 00:00 de Brasília, usados pela rotina de Cartões (módulo) e pela de recebíveis (núcleo antigo, depois Cobranças na #65) com a mesma seção de configuração | Copiar o `ProcessamentoDiarioHospedado` no módulo deixaria duas cópias da regra de agendamento e da validação da seção `ProcessamentoDiario` para manter iguais |
