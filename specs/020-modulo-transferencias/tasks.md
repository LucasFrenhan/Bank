---

description: "Lista de tarefas da feature 020-modulo-transferencias"
---

# Tasks: Módulo Transferências

**Input**: Design documents from `specs/020-modulo-transferencias/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII).

- Comportamento novo (saída de eventos, contrato byte a byte, contrato HTTP, migração de schema): o
  teste é escrito antes e falha primeiro.
- Código movido: a prova é a suíte existente, com as mudanças permitidas pelo FR-024 (só
  referências, exceto unidades divididas).

**Organization**: as fases seguem a **ordem de execução do plano** (research R1), não a prioridade.

- **US4 (parte 1)** tira do caminho o que não é de Transferências (calendário, valor e descrição),
  ainda no núcleo antigo.
- **US3 (parte 1)** cria a saída de eventos no Shared Kernel e passa a transferência a usá-la.
- **A fundação** cria os projetos, o contrato público e os itens dos kernels web e de aplicação.
- **US1** move o código para o módulo (commit intermediário, sem build nos hosts e testes).
- **US1, US2 e US4 (parte 2)** religam hosts e testes, provam idempotência e concorrência e fecham
  a verificação de fronteira. A T046 é o primeiro ponto verde depois da T030.
- **US5** leva os dados para o schema `transferencias`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `sk/` | `back/src/SharedKernel/Bank.SharedKernel/` |
| `skw/` | `back/src/SharedKernel/Bank.SharedKernel.Web/` |
| `mt/` | `back/src/Modulos/Transferencias/Bank.Modulos.Transferencias/` |
| `mtc/` | `back/src/Modulos/Transferencias/Bank.Modulos.Transferencias.Contratos/` |
| `mc/` | `back/src/Modulos/Contas/Bank.Modulos.Contas/` |
| `dom/` | `back/src/Bank.Domain/` |
| `app/` | `back/src/Bank.Application/` |
| `infra/` | `back/src/Bank.Infrastructure/` |
| `mig/` | `infra/Persistencia/Migrations/` |
| `api/` | `back/src/Bank.Api/` |
| `wrk/` | `back/src/Bank.Worker/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `fe/` | `src/frontend/` |

**Convenção para mover código**:

- usar `git mv`;
- trocar o namespace para `Bank.Modulos.Transferencias.<Camada>.<Pasta>`;
- trocar `public` por `internal` (exceto `ModuloTransferencias` e os tipos do contrato);
- manter nomes, membros, comentários e mensagens.

**Convenção para migrations**:

- gerar com `dotnet ef migrations add <Nome> --project <projeto> --startup-project back/src/Bank.Api --context <Contexto>`;
- trocar a classe gerada para `internal`;
- SQL em arquivo `.sql` embutido (`Sql/Procedures/`), lido pelo leitor de SQL do assembly
  (constituição, Restrições Técnicas).

---

## Phase 1: Setup

**Purpose**: linha de base para provar "sem mudança".

- [X] T001 Registrar a linha de base na `main` (worktree `../bank-main`, quickstart):
  - contagem de testes por projeto com `dotnet test --solution src/backend/Bank.slnx -c Release`;
  - OpenAPI normalizado com `jq -S '.tags |= sort_by(.name)'`, salvo no scratchpad como
    `openapi-main.json`;
  - trecho normalizado das cinco rotas de `/api/v1/transferencias` (realizar, consultar,
    destinatário, limites e extrato), com os schemas referenciados, salvo como
    `it/Contratos/openapi-transferencias.main.json` (base da T043);
  - JSON de referência de um `TransferenciaConcluidaV1` com valores fixos (com e sem descrição),
    serializado pelo código da `main`, para a T011;
  - anotar tudo no rascunho do PR (SC-001, SC-002).

---

## Phase 2: User Story 4 (parte 1) - Calendário, valor e descrição fora de Transferências (Priority: P1) — etapa 1

**Goal**: o calendário de Brasília e a regra de valor monetário passam para o Shared Kernel, e
Cobranças ganha a própria regra de descrição. Nada muda de comportamento (research R2, R3).

**Independent Test**: suíte inteira verde; `ValorMonetarioTests` e `CalendarioBrasiliaTests` com as
asserções de antes; `CobrancasTests`, `CobrancaTests` e `PagamentoCobrancaTests` sem mudança.

- [X] T002 [US4] `git mv app/Transferencias/CalendarioBrasilia.cs sk/Calendario/CalendarioBrasilia.cs`:
  - namespace `Bank.SharedKernel.Calendario`, junto de `CalendarioBancario`;
  - `CalendarioBrasilia` e `DiaBrasilia` continuam públicos e sem mudança de código (só
    `TimeZoneInfo`, cabe no kernel puro, MOD-05).
- [X] T003 [US4] Trocar o `using` em todos os usos (`rg -l "CalendarioBrasilia|DiaBrasilia" back/src back/tests`):
  - os 7 usos em produção: `app/Cartoes/SolicitarCartao.cs`, `app/Faturas/ConsultarFaturas.cs`,
    `app/Faturas/PagarFatura.cs`, `app/Cobrancas/PagarCobranca.cs`,
    `app/Recebiveis/AnteciparRecebivel.cs`, `app/Processamento/ProcessarDia.cs` e
    `infra/Processamento/ProcessamentoDiarioHospedado.cs`;
  - `app/Transferencias/RealizarTransferencia.cs`, `app/Transferencias/ConsultarLimites.cs`;
  - `app/DependencyInjection.cs` (os dois `TryAddSingleton<CalendarioBrasilia>()` continuam), `api/Program.cs`,
    `wrk/Program.cs` (a resolução antecipada continua);
  - dublês e testes que citam o calendário.
- [X] T004 [P] [US4] `git mv ut/Application/CalendarioBrasiliaTests.cs ut/SharedKernel/CalendarioBrasiliaTests.cs`,
  com namespace `Bank.UnitTests.SharedKernel`. Asserções iguais.
- [X] T005 [US4] Dividir `ut/Domain/ValorTransferenciaTests.cs` (unidade dividida, FR-024):
  - `git mv` para `ut/SharedKernel/ValorMonetarioTests.cs`, com os testes de valor
    (`Criar_ValorValido_Aceita`, `Criar_ValorInvalido_ErroNoCampoValor`, `Criar_Ausente_ErroNoCampoValor`)
    apontando para `ValorMonetario` (falha primeiro: o tipo ainda não existe);
  - os testes `Descricao_Normaliza` e `Descricao_ComMaisDe200Caracteres_Rejeita` vão para
    `ut/Domain/DescricaoTransferenciaTests.cs`, sem mudar asserções.
- [X] T006 [US4] Dividir `dom/Transferencias/ValorTransferencia.cs`:
  - `ValorTransferencia` vira `ValorMonetario` em `sk/ValorMonetario.cs` (namespace `Bank.SharedKernel`,
    ao lado de `Dinheiro`), com as mesmas regras e mensagens: "mínimo R$ 0,01, no máximo 2 casas
    decimais, dentro de `numeric(18,2)`", `Campo = "valor"`, mesmas constantes de mínimo e máximo;
  - `DescricaoTransferencia` fica em `dom/Transferencias/DescricaoTransferencia.cs` (arquivo novo,
    mesmo conteúdo);
  - trocar os usos em `dom/Transferencias/Transferencia.cs`, `app/Transferencias/RealizarTransferencia.cs`
    e nos testes.
- [X] T007 [US4] Criar `dom/Cobrancas/DescricaoCobranca.cs`, com a regra própria de Cobranças:
  "opcional, sem espaços nas pontas, até 200 caracteres", mesmo nome de campo e mesma mensagem de
  erro de hoje. Em `dom/Cobrancas/Cobranca.cs`:
  - `CampoDescricao` e `TamanhoMaximoDescricao` passam a apontar para `DescricaoCobranca`;
  - `Cobranca.Emitir` usa `ValorMonetario` e `DescricaoCobranca`;
  - a regra de descrição obrigatória da cobrança continua onde está.
  Ajustar `app/Cobrancas/EmitirCobranca.cs` e `app/Cobrancas/PagarCobranca.cs` se citarem
  `ValorTransferencia` ou `DescricaoTransferencia`. Cobranças não pode citar nenhum tipo de
  `Bank.Domain.Transferencias` (`rg -n "Transferencia" dom/Cobrancas app/Cobrancas` vazio).
- [X] T008 [US4] Verificar: `dotnet build back/Bank.slnx -warnaserror` e suíte verde, sem mudança de
  asserção. Commit `refactor(kernel): calendário de Brasília e valor monetário no Shared Kernel`.

**Checkpoint**: Transferências não é mais dona do calendário nem do valor; Cobranças não depende de
Transferências para validar.

---

## Phase 3: User Story 3 (parte 1) - Evento pela saída de eventos do Shared Kernel (Priority: P1) — etapa 2

**Goal**: a transferência grava `transferencia.concluida` no outbox por `ISaidaDeEventos`, no mesmo
commit, com o mesmo payload, tipo, versão e `traceparent` (research R4, R5).

**Independent Test**: `SaidaDeEventosTests` e `ContratoEventosTests` (byte a byte) verdes;
`PublicacaoOutboxTests`, `TopologiaMensageriaTests`, `ConsumoIdempotenteTests`,
`NotificacoesAuditoriaTests` e `RastreamentoMensageriaTests` sem mudança.

### Testes da US3 (escrever antes)

- [X] T009 [US3] Criar `it/SaidaDeEventosTests.cs` (falha primeiro: `ISaidaDeEventos` ainda não existe):
  - resolve `ISaidaDeEventos` e `IUnidadeDeTrabalho` no mesmo escopo, adiciona um
    `EventoDeIntegracao` e confirma: a linha aparece em `outbox_eventos` com `tipo`, `versao`,
    `payload` e `ocorrido_em` iguais;
  - antes da confirmação, nenhuma linha (outra conexão);
  - com `DesfazerAsync`, nenhuma linha;
  - com uma `Activity` ativa, `trace_parent` gravado igual ao da atividade.
- [X] T010 [US3] Só verificação: `it/AtomicidadeMovimentacaoTests.cs`
  (`Transferencia_FalhaNoLancamento_NadaGravado`) já confere a ausência do evento em `outbox_eventos`
  (US2, cenário 5). Confirmar que continua passando depois da T015, sem mudança.
- [X] T011 [US3] Em `ut/Infrastructure/ContratoEventosTests.cs`, acrescentar a comparação byte a byte do
  JSON de `TransferenciaConcluidaV1` com a referência da T001 (com e sem descrição). Deve passar já
  agora e continuar passando depois das T015 e T022.

### Implementação da US3

- [X] T012 [P] [US3] Criar `sk/Aplicacao/SaidaDeEventos.cs` (contrato em
  [contracts/contrato-publico-transferencias.md](contracts/contrato-publico-transferencias.md)):
  - `public sealed record EventoDeIntegracao(EventoId Id, string Tipo, int Versao, string Payload, DateTimeOffset OcorridoEm);`
  - `public interface ISaidaDeEventos { void Adicionar(EventoDeIntegracao evento); }`, com o comentário
    "registra para gravação na unidade em andamento; não grava nem publica sozinha".
- [X] T013 [US3] Em `infra/Mensageria/EventoOutbox.cs`, substituir `De(TransferenciaConcluida)` por
  `De(EventoDeIntegracao)`, capturando `traceparent` e `tracestate` ativos como hoje. `De(CobrancaPaga)`
  continua. Ajustar `ut/Infrastructure/EventoOutboxTests.cs` só nas referências.
- [X] T014 [US3] Criar `infra/Mensageria/SaidaDeEventosOutbox.cs` (`internal sealed`), que chama
  `contexto.EventosOutbox.Add(EventoOutbox.De(evento))` sobre o `BankDbContext`. Registrar como
  `AddScoped<ISaidaDeEventos, SaidaDeEventosOutbox>()` no `AddPersistencia` de
  `infra/DependencyInjection.cs` (API e Worker).
- [X] T015 [US3] Em `infra/Persistencia/UnidadeDeTransferencia.cs`, gravar o evento por
  `ISaidaDeEventos`: montar o `TransferenciaConcluidaV1`, serializar e adicionar um `EventoDeIntegracao`
  com o `EventoId`, o tipo `transferencia.concluida`, a versão 1 e o `OcorridoEm` do evento de domínio.
  A duplicidade em `ux_transferencias_origem_chave` continua sendo `ResultadoConfirmacao.ChaveDuplicada`.
- [X] T016 [P] [US3] Criar `infra/Mensageria/Contratos/JsonEventos.cs` com `Opcoes`
  (`JsonSerializerDefaults.Web`, os mesmos padrões de `TransferenciaConcluidaV1.Json`). Trocar
  `infra/Mensageria/Contratos/CobrancaPagaV1.cs` para usar `JsonEventos.Opcoes`.
- [X] T017 [US3] Verificar: build, suíte verde (T009 passa, T011 continua passando). Commit
  `refactor(mensageria): saída de eventos no Shared Kernel`.

**Checkpoint**: a transferência não usa mais `EventosOutbox` nem o `EventoOutbox` diretamente.

---

## Phase 4: Foundational - Esqueleto do módulo e contrato público — etapa 3

**Purpose**: projetos, contrato (`TransferenciaId`, `TransferenciaConcluidaV1`), ponto de registro e
os itens dos kernels que o módulo e o host vão compartilhar. Tudo com build e suíte verdes.

**⚠️ CRITICAL**: nenhuma tarefa das fases 5 e 6 começa antes desta fase terminar.

- [X] T018 [P] Criar `mtc/Bank.Modulos.Transferencias.Contratos.csproj`, no padrão do
  `Bank.Modulos.Contas.Contratos.csproj`: referência só a `Bank.SharedKernel`, comentário de cabeçalho
  citando a spec 020.
- [X] T019 [P] Criar `mt/Bank.Modulos.Transferencias.csproj`, no padrão de
  `mc/Bank.Modulos.Contas.csproj`:
  - `FrameworkReference` `Microsoft.AspNetCore.App`;
  - referências a `.Contratos` de Transferências, Identidade e Contas, e aos três projetos do Shared Kernel;
  - `Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.EntityFrameworkCore.Relational` e `.Design` (`PrivateAssets="all"`);
  - `EmbeddedResource Include="Infrastructure/Persistencia/Sql/**/*.sql"`;
  - `InternalsVisibleTo` de `Bank.UnitTests`, `Bank.IntegrationTests`, `Bank.ArchitectureTests` e
    `DynamicProxyGenAssembly2`.
- [X] T020 Incluir os dois projetos em `back/Bank.slnx` (pasta `Modulos/Transferencias`) e nos `COPY` de
  `.csproj` do `back/Dockerfile`. Referenciar `.Contratos` em `dom`, `app` e `infra` (quem precisar) e o
  módulo em `api`, `wrk`, `ut`, `it` e `arq`.
- [X] T021 `git mv dom/Transferencias/TransferenciaId.cs mtc/TransferenciaId.cs`, namespace
  `Bank.Modulos.Transferencias.Contratos`, público. Trocar os usings em `dom/Transferencias/Transferencia.cs`,
  `infra/Persistencia/BankDbContext.cs` (conversor), `infra/Persistencia/TransferenciaRepositorio.cs`,
  `app/Abstracoes/INotificadorTransferencia.cs` (onde está o `NotificacaoTransferencia`),
  `app/Notificacoes/NotificarTransferenciaConcluida.cs` e nos testes (`rg -l "TransferenciaId" back`).
- [X] T022 `git mv infra/Mensageria/Contratos/TransferenciaConcluidaV1.cs mtc/TransferenciaConcluidaV1.cs`,
  namespace `Bank.Modulos.Transferencias.Contratos`, público, com as propriedades **na mesma ordem**
  e o acréscimo de:
  - `public const string Tipo = "transferencia.concluida";`
  - `public const int VersaoAtual = 1;`
  - `public const string TipoEventoValor = "TransferenciaConcluida";`
  - `Json` (`JsonSerializerDefaults.Web`) e `Serializar()`.
  Ajustar:
  - `infra/Mensageria/LeitorTransferenciaConcluida.cs` para usar as constantes do contrato, mantendo a
    validação dos obrigatórios com `ConteudoLido` nulável;
  - `infra/Persistencia/UnidadeDeTransferencia.cs` para usar `Tipo`, `VersaoAtual` e `Serializar()`;
  - as constantes `Tipo` e `Versao` do evento de domínio `TransferenciaConcluida` deixam de ser usadas
    fora do domínio (remover se ficarem sem uso);
  - `ut/Infrastructure/LeitorTransferenciaConcluidaTests.cs`, `ContratoEventosTests.cs` e
    `TopologiaMensageriaTests.cs` só nas referências.
- [X] T023 Criar `mt/ModuloTransferencias.cs` (`public static class`, único tipo público do assembly):
  - `public const string NomeMedidor = "Bank.Transferencias";`
  - `AddModuloTransferencias`, `AddModuloTransferenciasApi`, `AddModuloTransferenciasWorker` (vazios por
    enquanto) e `MapModuloTransferencias` (sem rotas por enquanto);
  - registrar em `api/Modulos/RegistroModulos.cs` (`AddModuloTransferencias().AddModuloTransferenciasApi()`
    e `MapModuloTransferencias()`, depois de Contas) e em `wrk/Modulos/RegistroModulos.cs`
    (`AddModuloTransferencias().AddModuloTransferenciasWorker()`).
- [X] T024 [P] Em `sk/Aplicacao/Entradas.cs`, acrescentar `ErrosIdempotencia.Titulos` com o título de
  `idempotencia-divergente` (texto atual do `TitulosNucleo`). Em `api/ErrorHandling/ResultadoHttpExtensions.cs`,
  tirar o título do `TitulosNucleo` e combinar `ErrosIdempotencia.Titulos`.
  `ut/ErrorHandling/ResultadoHttpExtensionsTests.cs` sem mudança de asserção.
- [X] T025 [P] Criar `skw/EndpointsIdempotentes.cs` com `CabecalhoIdempotencia` e
  `ComChaveIdempotencia`, movidos de `api/Endpoints/EndpointsComuns.cs` sem mudança (o transformador do
  OpenAPI continua igual). `skw/Bank.SharedKernel.Web.csproj` passa a referenciar
  `Microsoft.AspNetCore.OpenApi` (já no `Directory.Packages.props`, R14). `BandeiraResposta` fica em
  `EndpointsComuns`. Trocar os usos em `api/Endpoints/CobrancasEndpoints.cs`, `FaturasEndpoints.cs`,
  `RecebiveisEndpoints.cs` e `TransferenciasEndpoints.cs`.
- [X] T026 Verificar: build, suíte verde, `OpenApiTests` sem mudança. Commit
  `feat(transferencias): esqueleto do módulo e contrato público`.

**Checkpoint**: o núcleo antigo já lê a mensagem e a notificação pelo contrato de Transferências.

---

## Phase 5: User Story 1 - Transferências como módulo (Priority: P1) — etapa 4 🎯 MVP

**Goal**: domínio, casos de uso, abstrações, métricas, opções, persistência e endpoints no módulo,
tudo `internal`, com `TransferenciasDbContext` ainda em `public` (research R7 a R10).

**Independent Test**: só ao fim da Phase 6 (T046). Esta fase termina num commit intermediário em que o
módulo compila e os hosts e testes ainda não.

- [X] T027 [US1] Mover o domínio para `mt/Domain/` (namespace `Bank.Modulos.Transferencias.Domain`, `internal`):
  - `dom/Transferencias/Transferencia.cs` (com `StatusTransferencia`, `TransferenciaConcluida`,
    `NomesTitulares`, `ExecucaoTransferencia`);
  - `dom/Transferencias/ErrosTransferencia.cs`, com `Titulos` próprios para `destinatario-nao-encontrado`,
    `autotransferencia` e `limite-excedido` (textos tirados do `TitulosNucleo` em
    `api/ErrorHandling/ResultadoHttpExtensions.cs`, que deixa de tê-los);
  - `dom/Transferencias/LimitesTransferencia.cs` (com `TipoLimite`);
  - `dom/Transferencias/DescricaoTransferencia.cs`.
  A pasta `dom/Transferencias/` deve ficar vazia e ser removida.
- [X] T028 [US1] Mover a aplicação para `mt/Application/` (`internal`):
  - `app/Transferencias/{RealizarTransferencia,ConsultarDestinatario,ConsultarLimites,ConsultarTransferencia,ObterExtrato,LimitesTransferenciaOptions}.cs`
    → `mt/Application/Transferencias/`;
  - `app/Observabilidade/MetricasTransferencias.cs` → `mt/Application/Observabilidade/`, com o medidor
    `ModuloTransferencias.NomeMedidor` e os mesmos instrumentos e tags;
  - `app/Abstracoes/ITransferencias.cs` (`Comprovante`, `PagadorComprovante`, `RecebedorComprovante`,
    `ITransferenciaRepositorio`, `ResultadoConfirmacao`, `IUnidadeDeTransferencia`) e
    `app/Abstracoes/IExtratoConsultas.cs` (`ContraparteExtrato`, `ItemExtrato`, `PaginaExtrato`,
    `IExtratoConsultas`) → `mt/Application/Abstracoes/`.
  Logs de conclusão e de recusa por limite com a mesma mensagem, nível e campos (FR-005).
- [X] T029 [US1] Mover a infraestrutura para `mt/Infrastructure/Persistencia/` (`internal`):
  - `infra/Persistencia/Configuracoes/TransferenciaConfiguracao.cs` → `Configuracoes/`, sem mudar
    nomes de tabela, colunas, índices e checks (data-model);
  - `infra/Persistencia/TransferenciaRepositorio.cs` e `infra/Persistencia/UnidadeDeTransferencia.cs`;
  - `infra/Persistencia/ExtratoConsultas.cs` → `ConsultasExtrato.cs` (classe renomeada, implementa
    `IExtratoConsultas`), lendo o razão por `IConsultasContas` e a contraparte por `IConsultasIdentidade`;
  - criar `TransferenciasDbContext` (`DbSet<Transferencia>`, conversores de `TransferenciaId` e
    `CarteiraId`, configuração aplicada do assembly, **ainda sem** `HasDefaultSchema`);
  - `UnidadeDeTransferencia` passa a adaptar a unidade genérica, o `TransferenciasDbContext` e a
    `ISaidaDeEventos`;
  - criar `MigracoesTransferenciasNaInicializacao.cs`, no padrão de `mc/Infrastructure/Persistencia/MigracoesContasNaInicializacao.cs`.
- [X] T030 [US1] `git mv api/Endpoints/TransferenciasEndpoints.cs mt/Endpoints/TransferenciasEndpoints.cs`
  (`internal`): mesmo grupo `/api/v1/transferencias`, mesma tag, nomes de operação, resumos, descrições,
  políticas e **mesmos nomes de tipo dos DTOs** (ids de schema do OpenAPI). Responder com
  `ErrosTransferencia.Titulos.Combinar(ErrosIdempotencia.Titulos).Combinar(ErrosIdentidade.Titulos).Combinar(ErrosContas.Titulos)`
  e usar `EndpointsIdempotentes`.
- [X] T031 [US1] Preencher `mt/ModuloTransferencias.cs` conforme o research R9:
  - `AddModuloTransferencias`: `AddBancoCompartilhado`, `AddContextoDeDados<TransferenciasDbContext>` com
    histórico em `transferencias.__EFMigrationsHistory`, `ITransferenciaRepositorio`,
    `IUnidadeDeTransferencia`, `IExtratoConsultas`;
  - `AddModuloTransferenciasApi`: `LimitesTransferenciaOptions` com validador e `ValidateOnStart`,
    `TryAddSingleton<CalendarioBrasilia>()`, `MetricasTransferencias`, os cinco casos de uso e
    `MigracoesTransferenciasNaInicializacao`;
  - `AddModuloTransferenciasWorker`: nada;
  - `MapModuloTransferencias`: as cinco rotas.
- [X] T032 [US1] Em `infra/Persistencia/BankDbContext.cs`, tirar `Transferencias` e o conversor de
  `TransferenciaId`. Gerar `mig/RemoverTransferenciasDoNucleo` e **editar o `Up` e o `Down` para não ter
  `DropTable`/`CreateTable`** (a tabela passa a ser do módulo; nenhuma FK a remover).
- [X] T033 [US1] Gerar a migration `LinhaDeBase` do `TransferenciasDbContext` em
  `mt/Infrastructure/Persistencia/Migrations/` e **esvaziar o `Up` e o `Down`** (registra a tabela
  existente sem recriá-la, FR-019).
- [X] T034 [US1] Verificar que `mt` compila (`dotnet build mt/Bank.Modulos.Transferencias.csproj`).
  **Executado sem commit intermediário**: as Phases 5 e 6 foram para um único commit verde (T046), como
  na spec 019 ("Contas como módulo"). Assim nenhum commit da branch fica sem build (constituição, fluxo).

**Checkpoint**: Transferências está no módulo; falta religar hosts e testes.

---

## Phase 6: User Stories 1, 2 e 4 (parte 2) - Hosts, testes e fronteira — etapa 5

**Goal**: hosts só registram o módulo, testes passam com mudanças só de referência, idempotência e
concorrência provadas sem mudar asserção, e a verificação de fronteira passa com a lista de exceções
vazia.

**Independent Test**: `dotnet build -warnaserror` e suíte inteira verdes; `ContratoHttpTransferenciasTests`
verde; `FronteirasTests` com `ExcecoesConhecidas.Todas` vazia e o assembly de Transferências carregado.

### Hosts (US1)

- [X] T035 [US1] Tirar os registros de Transferências de `app/DependencyInjection.cs` (opções de limite,
  validador, `MetricasTransferencias`, casos de uso; os `TryAddSingleton<CalendarioBrasilia>()` do
  `AddApplication` e do `AddProcessamento` ficam) e de `infra/DependencyInjection.cs`
  (`ITransferenciaRepositorio`, `IUnidadeDeTransferencia`, `IExtratoConsultas`). `ISaidaDeEventos`
  continua no `AddPersistencia`.
- [X] T036 [US1] Em `api/Program.cs`, tirar `MapTransferenciasEndpoints()` e o `using Bank.Application.Transferencias`
  (o calendário vem do kernel). Em `wrk/Program.cs`, só o `using`. Em
  `api/Observability/TelemetryExtensions.cs`, trocar `MetricasTransferencias.NomeMeter` por
  `ModuloTransferencias.NomeMedidor`.
- [X] T037 [US1] Conferir a ordem dos serviços hospedados na API: migrations do núcleo antigo →
  Identidade → Contas → Transferências (research R9), pela ordem em `api/Modulos/RegistroModulos.cs`.

### Testes movidos e adaptados (US1, só referências)

- [X] T038 [P] [US1] Mover os testes unitários do domínio para `ut/Domain/Transferencias/`
  (namespace `Bank.UnitTests.Domain.Transferencias`): `TransferenciaTests.cs`,
  `LimitesTransferenciaTests.cs` e `DescricaoTransferenciaTests.cs`.
- [X] T039 [P] [US1] Mover os testes unitários da aplicação para `ut/Application/Transferencias/`:
  `RealizarTransferenciaTests.cs`, `ConsultarDestinatarioTests.cs`, `ConsultarLimitesTests.cs`,
  `ConsultarTransferenciaTests.cs`, `ObterExtratoTests.cs`, `LimitesTransferenciaOptionsTests.cs` e
  `DublesTransferencia.cs`.
- [X] T040 [P] [US1] Ajustar os usings dos demais testes unitários que citam Transferências
  (`NotificarTransferenciaConcluidaTests`, `Dubles`, `DublesCartoes`, `PagarFaturaTests`,
  `ProcessarDiaTests`, `RecebiveisTests`, `CartoesDeTeste`, `UsuarioComCarteira`,
  `Api/PermissaoRequirementHandlerTests`, `Domain/Contas/*` e os de `Infrastructure/`). Só referências.
- [X] T041 [P] [US1] Ajustar os usings dos testes de integração que citam tipos movidos
  (`rg -l "Bank.Domain.Transferencias|Bank.Application.Transferencias|MetricasTransferencias|ExtratoConsultas" it`),
  em especial `ApiTransferencias.cs`, `CartoesApiFactory.cs`, `LimiteTransferenciaTests.cs`,
  `LimiteDiarioTests.cs`, `DadosSensiveisTelemetriaTests.cs` e `OpenApiTests.cs`. Só referências.
- [X] T042 [US1] Testes novos que protegem o que a extração muda de lugar (escrever antes da T035 e
  rodar verdes na T046):
  - `it/LimitesInicializacaoTests.cs`: uma factory com `Transferencias:Limites:PessoaFisica:Diario`
    menor que o `PorOperacao` faz a API falhar na subida com `OptionsValidationException` e a mesma
    mensagem do `ValidadorLimitesTransferenciaOptions` (prova que o `ValidateOnStart` continua ligado
    no `AddModuloTransferenciasApi`);
  - `ut/Application/Transferencias/MetricasTransferenciasNomesTests.cs`: com `MetricasCapturadasBase`,
    confere **por texto literal** o medidor `Bank.Transferencias` e os 7 instrumentos
    (`bank.transferencias.concluidas`, `.recusadas`, `.replays`, `.valor`, `.destinatario.consultas`,
    `.consultas`, `.limites.consultas`), com unidade e tags (FR-005, SC-002).
- [X] T043 [US1] Criar `it/ContratoHttpTransferenciasTests.cs`, no padrão de `it/ContratoHttpContasTests.cs`:
  compara o trecho normalizado das cinco rotas de `/api/v1/transferencias` e dos schemas referenciados
  com `it/Contratos/openapi-transferencias.main.json` (T001).

### Idempotência e concorrência (US2)

- [X] T044 [US2] Rodar, **sem mudar asserções**, `ConcorrenciaTransferenciaTests`, `ConcorrenciaLimiteTests`,
  `IdempotenciaTransferenciaTests`, `AtomicidadeMovimentacaoTests`, `LimiteDiarioTests`,
  `TransferenciasTests`, `ConsultaTransferenciaTests`, `DestinatarioTests` e `ExtratoTests`. Conferir no
  código do módulo: bloqueio ordenado por `IMovimentacaoContas`, `ReadCommitted`, idempotência antes e
  depois do bloqueio e limite diário calculado depois do bloqueio da origem (FR-006 a FR-009).

### Fronteira (US4)

- [X] T045 [US4] Testes de arquitetura:
  - `arq/IdentificadoresTipadosTests.cs`, `arq/SqlEmbutidoTests.cs` e `arq/Modulos/PontoDeRegistroTests.cs`
    passam a incluir Transferências, no padrão de Contas;
  - `arq/Modulos/DeteccaoRegrasTests.cs`: caso em que uma referência do núcleo antigo a um tipo interno de
    Transferências faz a regra falhar, no padrão dos casos existentes;
  - `arq/Modulos/ExcecoesConhecidas.cs` continua vazia.

  **Como ficou**: `IdentificadoresTipadosTests` ganhou o `TransferenciasDbContext`; `PontoDeRegistroTests` e
  `FronteirasTests` já cobrem o módulo pelo `CarregadorArquitetura` (todo `Bank.Modulos.*.dll`), sem mudança;
  `SqlEmbutidoTests` entra na T049, quando o módulo passa a ter SQL. Em `DeteccaoRegrasTests` nada mudou: a
  detecção de núcleo antigo ou host usando tipo interno de módulo (MOD-03 e MOD-06) é provada pelos módulos
  de exemplo, que não podem referenciar um módulo real; foi assim também nas specs 018 e 019.
- [X] T046 Verificar (primeiro ponto verde desde a T026):
  - `dotnet build back/Bank.slnx -warnaserror` e `dotnet test --solution back/Bank.slnx`;
  - `rg -n "Bank.Modulos.Transferencias\." back/src --glob "*.cs" | rg -v "Modulos/Transferencias/|\.Contratos"`
    só com os `RegistroModulos` e o `TelemetryExtensions`;
  - contagem de testes igual à da T001 mais os novos.
  Commit `feat(transferencias): módulo Transferências nos hosts`.

**Checkpoint**: US1, US2, US3 e US4 completas. Falta o schema.

---

## Phase 7: User Story 5 - Dados no schema `transferencias` (Priority: P2) — etapa 6

**Goal**: tabela, trigger e função de imutabilidade no schema `transferencias`, com histórico próprio,
sem FK nem SQL atravessando schemas (research R11, R12).

**Independent Test**: `MigracaoTransferenciasTests` em banco vazio e populado; `has-pending-model-changes`
limpo nos quatro contextos.

### Testes da US5 (escrever antes)

- [ ] T047 [US5] Criar `it/MigracaoTransferenciasTests.cs`, no padrão de `it/MigracaoContasTests.cs`
  (falha primeiro):
  - **banco vazio**: todas as migrations; tabela em `transferencias`; histórico
    `transferencias.__EFMigrationsHistory` com `LinhaDeBase` e `MoverParaSchemaTransferencias`;
  - **banco populado**: migrar o núcleo até a migration anterior a `RemoverTransferenciasDoNucleo`
    (`IMigrator.MigrateAsync(alvo)`), popular por SQL (usuários, carteiras, transferências com e sem
    descrição), rodar o resto e conferir: linhas iguais, `pk_transferencias`,
    `ux_transferencias_origem_chave`, `ix_transferencias_carteira_destino_id`,
    `ix_transferencias_origem_criado_em`, `ck_transferencias_valor_positivo`,
    `ck_transferencias_origem_diferente_destino` e `ck_transferencias_status`;
  - nenhuma FK cruzando schemas (consulta do quickstart, passo 3);
  - `tg_transferencias_imutavel` ativo com `transferencias.impedir_alteracao_de_transferencia`;
    `UPDATE` e `DELETE` falham com "Registro imutável";
  - os três triggers de Cartões ainda com `public.impedir_alteracao_de_registro_imutavel` (FR-021);
  - reenvio pela API com a chave de uma transferência antiga devolve o comprovante original;
  - o `Down` de `MoverParaSchemaTransferencias` devolve tabela e trigger a `public`.
- [ ] T048 [US3] Em `it/PublicacaoOutboxTests.cs`, acrescentar um caso com um evento
  `transferencia.concluida` gravado direto em `outbox_eventos` com o payload da referência da T001
  (formato anterior à mudança): é publicado e consumido, com notificação do pagador e do recebedor uma
  vez cada.

### Implementação da US5

- [ ] T049 [P] [US5] Criar os SQL do módulo, com cabeçalho de origem:
  - `mt/Infrastructure/Persistencia/Sql/Procedures/ProtegerTransferencias.sql`: cria
    `transferencias.impedir_alteracao_de_transferencia()` (mesma mensagem "Registro imutável") e recria
    `tg_transferencias_imutavel` (`BEFORE UPDATE OR DELETE`) apontando para ela;
  - `mt/Infrastructure/Persistencia/Sql/Procedures/RemoverProtecaoTransferencias.sql`: recria o trigger
    com `public.impedir_alteracao_de_registro_imutavel()` e apaga a função do schema;
  - `mt/Infrastructure/Persistencia/SqlTransferencias.cs`, no padrão de `mc/Infrastructure/Persistencia/SqlContas.cs`.
  A função `public.impedir_alteracao_de_registro_imutavel()` **não** é apagada.
- [ ] T050 [US5] Em `TransferenciasDbContext`, `HasDefaultSchema("transferencias")`. Gerar
  `MoverParaSchemaTransferencias` e editar:
  - `Up`: `EnsureSchema("transferencias")`, `RenameTable("transferencias", newSchema: "transferencias")`
    (linhas, índices, checks e trigger vão junto) e `Sql(ProtegerTransferencias.sql)`;
  - `Down` explícito: `Sql(RemoverProtecaoTransferencias.sql)` e `RenameTable` de volta a `public`.
- [ ] T051 [P] [US5] Qualificar o SQL dos testes com `transferencias.transferencias` em
  `it/RazaoEImutabilidadeTests.cs` e `it/AtomicidadeMovimentacaoTests.cs`. `DadosBancariosMigracaoTests`,
  `MigracaoOrigemLancamentoTests` e `MigracaoContasTests` não mudam (rodam numa versão anterior do banco).
- [ ] T052 [P] [US5] Confirmar que `fe/e2e/` e `scripts/sql/` não citam a tabela
  (`rg -n "transferencias" fe/e2e scripts/sql` só com rotas HTTP). Nada a mudar, só registrar no PR.
- [ ] T053 [US5] Verificar:
  - `has-pending-model-changes` nos quatro contextos (quickstart, passo 3), todos limpos;
  - `rg -n "FROM transferencias|JOIN transferencias|INTO transferencias|UPDATE transferencias" back/src`
    só no módulo ou em migrations históricas;
  - suíte verde.
  Commit `feat(transferencias): dados no schema transferencias`.

**Checkpoint**: todas as histórias funcionando. Falta a prova final.

---

## Phase 8: Polish & Cross-Cutting Concerns — etapa 7

- [ ] T054 [P] Atualizar `docs/desenvolvimento.md`, seção de módulos:
  - Transferências e o contrato público (`TransferenciaId`, `TransferenciaConcluidaV1`);
  - `ISaidaDeEventos` como forma de um módulo gravar no outbox;
  - os itens novos do Shared Kernel (calendário, valor monetário, idempotência);
  - a ordem dos serviços hospedados e o schema `transferencias`.
- [ ] T055 [P] Aplicar na `spec.md` as precisões do research R15:
  - FR-013 com o contrato só com `TransferenciaId` e `TransferenciaConcluidaV1`;
  - Assumptions com o título de `idempotencia-divergente` no Shared Kernel;
  - FR-022 e US5, cenário 5: o e2e não tem SQL sobre a tabela, então a exceção do SQL de apoio do e2e
    sai do texto.
- [ ] T056 Seguir o [quickstart.md](quickstart.md), passo 4:
  - OpenAPI normalizado igual ao `openapi-main.json`;
  - `npm --prefix src/frontend run api:tipos`, com o diff de `fe/src/api/schema.d.ts` limitado à
    posição dos blocos de `/api/v1/transferencias`; commit `chore(frontend): …` se o arquivo mudar;
  - métricas: transferência, recusa por limite e reenvio no medidor `Bank.Transferencias`, com os
    mesmos instrumentos e tags.
- [ ] T057 Banco populado (quickstart, passo 3): Compose da `main` com transferências (uma com
  descrição), subir a branch sobre o mesmo volume e conferir linhas, schema, FKs, triggers, histórico,
  imutabilidade e o reenvio com a chave guardada.
- [ ] T058 Testes e2e com os prazos de sessão do CI (quickstart, passo 5), com o mesmo resultado da
  spec 019.
- [ ] T059 Fechamento:
  - comentar na #67 o que foi migrado (quickstart, passo 6);
  - marcar na #64 os checkboxes efetivamente concluídos;
  - pôr `**Status**: Implemented` em `spec.md`;
  - commit `docs(transferencias): …`.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependências.
- **US4 parte 1 (Phase 2)**: depende da T001.
- **US3 parte 1 (Phase 3)**: depende da Phase 2 (`UnidadeDeTransferencia` e o valor já no estado final).
- **Foundational (Phase 4)**: depende da Phase 3 (a T022 usa a gravação da T015).
- **US1 (Phase 5) → US1/US2/US4 (Phase 6)**: um único bloco de compilação, em sequência. A T046 é o
  primeiro ponto verde depois da T026.
- **US5 (Phase 7)**: depende da T046. A T048 é da US3, mas fica nesta fase de propósito: o evento
  pendente gravado antes da mudança só faz sentido com o banco já no estado final.
- **Polish (Phase 8)**: depende de todas.

### Within Each User Story

- Testes de comportamento novo antes da implementação: T005 (antes da T006), T009 (antes das T012 a
  T015), T042 (antes da T035), T047 e T048 (antes das T049 e T050). A T011 é a rede de segurança do formato e roda verde
  desde o início.
- Domínio → aplicação → infraestrutura → endpoints → registro.
- Migrations geradas só depois da mudança de modelo correspondente (T032 depois da T029; T033 depois
  da T029; T050 depois da T049).

### Parallel Opportunities

- T004 com T002 e T003.
- T012 e T016.
- T018 e T019; T024 e T025.
- T038, T039, T040 e T041.
- T049, T051 e T052.
- T054 e T055.

## Parallel Example: Foundational

```text
T018 Criar mtc/Bank.Modulos.Transferencias.Contratos.csproj
T019 Criar mt/Bank.Modulos.Transferencias.csproj
T024 ErrosIdempotencia.Titulos no Shared Kernel
T025 EndpointsIdempotentes no kernel web
```

## Parallel Example: User Story 1 (testes)

```text
T038 Testes de domínio em ut/Domain/Transferencias/
T039 Testes de aplicação em ut/Application/Transferencias/
T040 Usings dos demais testes unitários
T041 Usings dos testes de integração
```

## Implementation Strategy

### MVP First

O menor incremento entregável que cumpre o objetivo da issue é **Phases 1 a 6** (até a T046):
Transferências extraído, hosts registrando o módulo, contrato HTTP e evento idênticos e fronteira com
zero exceções. As Phases 2 e 3 já são entregáveis sozinhas (verdes e sem mudança de fronteira).

### Incremental Delivery

1. Setup e US4 parte 1: commit verde (calendário e valor no kernel).
2. US3 parte 1: commit verde (saída de eventos).
3. Fundação: commit verde (projetos e contrato).
4. US1: commit intermediário; Phase 6: commit verde, com o contrato HTTP na T043.
5. US5: schema `transferencias`, verde.
6. Polish: OpenAPI, banco populado, e2e, #67 e #64.

## Notes

- Commits em Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- O PR só é aberto quando pedido, com `--assignee @me`.
- Os checkboxes da #64 só são marcados quando o item está efetivamente feito.
- Nenhuma asserção de comportamento muda. Quando um teste precisar mudar além de referências, o
  motivo tem de estar no FR-024 (unidade dividida, como a T005).
- `IExtratoConsultas` mantém o nome (research R9 e R10).
