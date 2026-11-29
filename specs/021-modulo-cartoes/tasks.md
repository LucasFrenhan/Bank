---

description: "Lista de tarefas da feature 021-modulo-cartoes"
---

# Tasks: Módulo Cartões

**Input**: Design documents from `specs/021-modulo-cartoes/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII).

- Comportamento novo (rotina diária no kernel, contrato de pagamento, contrato HTTP, migração de
  schema): o teste é escrito antes e falha primeiro.
- Código movido: a prova é a suíte existente, com as mudanças permitidas pelo FR-026 (só
  referências, exceto as unidades divididas `PagarCobrancaTests` e `ProcessarDiaTests`).

**Organization**: as fases seguem a **ordem de execução do plano** (research R1), não a prioridade.

- **US3 (parte 1)** separa o processamento diário em duas rotinas, ainda no núcleo antigo.
- **US1/US4 (parte 1)** separa as métricas de cobranças e recebíveis das de cartões.
- **A fundação** cria os projetos e o contrato público.
- **US2** passa o pagamento de cobrança a usar só o contrato, ainda com Cartões no núcleo antigo.
- **US1** move o código para o módulo (commit intermediário, sem build nos hosts e testes).
- **US1 e US4 (parte 2)** religam hosts e testes e fecham a verificação de fronteira. A T058 é o
  primeiro ponto verde desde a T037.
- **US5** leva os dados para o schema `cartoes`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `sk/` | `back/src/SharedKernel/Bank.SharedKernel/` |
| `ski/` | `back/src/SharedKernel/Bank.SharedKernel.Infrastructure/` |
| `mca/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes/` |
| `mcc/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes.Contratos/` |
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
- trocar o namespace para `Bank.Modulos.Cartoes.<Camada>.<Pasta>`;
- trocar `public` por `internal` (exceto `ModuloCartoes` e os tipos do contrato);
- manter nomes, membros, comentários e mensagens.

**Convenção para migrations**:

- gerar com `dotnet ef migrations add <Nome> --project <projeto> --startup-project back/src/Bank.Api --context <Contexto>`;
- trocar a classe gerada para `internal`;
- SQL em arquivo `.sql` embutido (`Sql/Procedures/` ou `Sql/Consultas/`), lido pelo leitor de SQL do
  assembly (constituição, Restrições Técnicas).

---

## Phase 1: Setup

**Purpose**: linha de base para provar "sem mudança".

- [X] T001 Registrar a linha de base na `main` (worktree `../bank-main`, quickstart):
  - contagem de testes por projeto com `dotnet test --solution src/backend/Bank.slnx -c Release`;
  - OpenAPI normalizado com `jq -S '.tags |= sort_by(.name)'`, salvo no scratchpad como
    `openapi-main.json`;
  - trecho normalizado das rotas de `/api/v1/cartoes` (solicitar, `meu`, `meu/dados`) e
    `/api/v1/faturas` (listar, obter, pagar), com os schemas referenciados (inclusive
    `BandeiraResposta`), salvo como `it/Contratos/openapi-cartoes.main.json` (base da T055);
  - anotar tudo no rascunho do PR (SC-001, SC-002).

---

## Phase 2: User Story 3 (parte 1) - Processamento diário em duas rotinas (Priority: P1) — etapa 1

**Goal**: o lançamento de compras e a liberação de faturas viram uma rotina separada da liquidação
de recebíveis, cada uma com o próprio serviço hospedado, sobre uma base de agendamento no Shared
Kernel. Tudo ainda no núcleo antigo (research R9, R10).

**Independent Test**: `RotinaDiariaHospedadaTests`, `ProcessarCartoesDoDiaTests` e `ProcessarDiaTests`
verdes; `ProcessamentoDiarioTests` e `VolumeProcessamentoTests` sem mudança de asserção.

### Testes da US3 (escrever antes)

- [X] T002 [P] [US3] Criar `ut/SharedKernel/RotinaDiariaHospedadaTests.cs` (falha primeiro: o tipo ainda
  não existe), com uma rotina de teste que herda `RotinaDiariaHospedada` e um `FakeTimeProvider`:
  - `EsperaAteAProximaRodada` devolve o intervalo quando a 00:00 de Brasília está mais longe;
  - devolve o tempo até a 00:00 de Brasília quando ela está mais perto que o intervalo;
  - com `Habilitado = false`, `ExecuteAsync` termina sem chamar a rodada;
  - uma exceção na rodada é registrada e o laço continua;
  - duas rotinas hospedadas no mesmo host, uma lançando exceção (ou presa num `Task.Delay` longo) a
    cada rodada: a outra executa a própria rodada normalmente, sem depender dela (US3, cenário 6);
  - `ValidadorRotinaDiariaOptions` recusa `IntervaloSegundos < 1` com a mensagem
    "ProcessamentoDiario:IntervaloSegundos deve ser de pelo menos 1 segundo.".
- [X] T003 [US3] Dividir `ut/Application/ProcessarDiaTests.cs` (unidade dividida, FR-026):
  - os casos de lançamento de compras, liberação de faturas, cartão com falha e dia não útil vão para
    `ut/Application/ProcessarCartoesDoDiaTests.cs`, chamando `ProcessarCartoesDoDia` (falha primeiro);
  - `ProcessarDiaTests` fica com liquidação, recebível já resolvido, recebível com falha e dia não
    útil;
  - as asserções de cada caso não mudam, exceto os campos do resumo, que passam a ser os da parte
    (`ResumoProcessamentoCartoes`: `ComprasLancadas`, `FaturasLiberadas`, `Falhas`;
    `ResumoProcessamento`: `RecebiveisLiquidados`, `Falhas`).

### Implementação da US3

- [X] T004 [US3] Em `ski/Bank.SharedKernel.Infrastructure.csproj`, acrescentar
  `<FrameworkReference Include="Microsoft.AspNetCore.App" />` (research R19). Nenhum pacote novo.
- [X] T005 [US3] Criar `ski/Hospedagem/RotinaDiariaHospedada.cs` (research R10):
  - `RotinaDiariaOptions` (pública), `Secao = "ProcessamentoDiario"`, `Habilitado = true`,
    `IntervaloSegundos = 60`; `ValidadorRotinaDiariaOptions` com a mesma mensagem de
    `ValidadorProcessamentoDiarioOptions`;
  - `RotinaDiariaHospedada` (abstrata, `BackgroundService`), com `IServiceScopeFactory`,
    `IOptions<RotinaDiariaOptions>`, `CalendarioBrasilia` e `TimeProvider`: o laço de
    `ProcessamentoDiarioHospedado.ExecuteAsync`, o `EsperaAteAProximaRodada` (interno) e dois pontos
    abstratos, `ExecutarRodadaAsync(IServiceProvider, CancellationToken)` e
    `RegistrarFalha(Exception)`;
  - extensão `AddRotinaDiaria<TRotina>()` que registra as opções (com `ValidateOnStart` e o validador,
    com `TryAdd` para não duplicar) e o serviço hospedado.
- [X] T006 [US3] Criar `app/Processamento/ProcessarCartoesDoDia.cs` com `ResumoProcessamentoCartoes`:
  - a parte de lançamento e liberação de `ProcessarDia` (`ListarCartoesAProcessarAsync`,
    `LancarELiberarAsync`), com o cartão bloqueado e uma transação por cartão;
  - dia útil de Brasília; sem cartões a processar, devolve o vazio sem span nem métrica;
  - span `processamento diario` da fonte `Bank.Processamento`;
  - log de conclusão "Processamento de {Dia}: {ComprasLancadas} compra(s) lançada(s),
    {FaturasLiberadas} fatura(s) liberada(s), {Falhas} falha(s), {DuracaoMs} ms" e o log de falha por
    item com a mensagem de hoje (etapa `lancamento`).
- [X] T007 [US3] Criar `app/Observabilidade/MetricasProcessamentoCartoes.cs` (medidor
  `Bank.Processamento`): `bank.processamento.execucoes`, `compras_lancadas`, `faturas_liberadas`,
  `falhas` e `duracao`, com os mesmos nomes, unidades e descrições de `MetricasProcessamento`
  (research R11).
- [X] T008 [US3] Reduzir `app/Processamento/ProcessarDia.cs` e `app/Observabilidade/MetricasProcessamento.cs`
  à liquidação:
  - `ProcessarDia` sem `ICartaoRepositorio` e `IFaturaRepositorio`; `ResumoProcessamento(RecebiveisLiquidados, Falhas)`;
  - log de conclusão "Processamento de {Dia}: {RecebiveisLiquidados} recebível(is) liquidado(s),
    {Falhas} falha(s), {DuracaoMs} ms";
  - `MetricasProcessamento` sem `compras_lancadas`, `faturas_liberadas` e `RegistrarLancamentos`; os
    instrumentos que ficam mantêm nomes, unidades e descrições.
- [X] T009 [US3] Serviços hospedados:
  - `infra/Processamento/ProcessamentoDiarioHospedado.cs` herda `RotinaDiariaHospedada` e chama
    `ProcessarDia`, com o log de falha de hoje;
  - criar `infra/Processamento/ProcessamentoCartoesHospedado.cs`, que chama `ProcessarCartoesDoDia`,
    com a mesma mensagem de falha;
  - remover `infra/Processamento/ProcessamentoDiarioOptions.cs`.
- [X] T010 [US3] Registro:
  - `app/DependencyInjection.cs` (`AddProcessamento`): + `MetricasProcessamentoCartoes` e
    `ProcessarCartoesDoDia`;
  - `infra/DependencyInjection.cs` (`AddProcessamentoDiario`): `AddRotinaDiaria<ProcessamentoDiarioHospedado>()`
    e `AddRotinaDiaria<ProcessamentoCartoesHospedado>()`.
- [X] T011 [US3] Verificar: `dotnet build back/Bank.slnx -warnaserror` e suíte verde, com
  `ProcessamentoDiarioTests` e `VolumeProcessamentoTests` sem mudança de asserção. Commit
  `refactor(processamento): rotinas separadas para cartões e recebíveis`.

**Checkpoint**: as duas partes do processamento diário rodam independentes, sem chamar uma à outra.

---

## Phase 3: User Story 1/4 (parte 1) - Métricas separadas por dono (Priority: P1) — etapa 2

**Goal**: cobranças e recebíveis deixam de emitir pela classe de métricas de Cartões, sem mudar
medidor, instrumentos nem tags (research R11).

**Independent Test**: `DadosSensiveisCartaoTests` verde sem mudança de asserção.

- [X] T012 [US4] Criar `app/Observabilidade/MetricasCobrancas.cs` (medidor `Bank.Cartoes`), com
  `bank.cobrancas.emitidas`, `bank.cobrancas.canceladas` e `bank.recebiveis.antecipados`, mesmos nomes,
  unidades e descrições de hoje.
- [X] T013 [US4] Em `app/Observabilidade/MetricasCartoes.cs`, deixar só `bank.cartoes.emitidos`,
  `bank.cobrancas.autorizacoes` e `bank.faturas.pagamentos`.
- [X] T014 [US4] Trocar `MetricasCartoes` por `MetricasCobrancas` em `app/Cobrancas/EmitirCobranca.cs`,
  `app/Cobrancas/CancelarCobranca.cs` e `app/Recebiveis/AnteciparRecebivel.cs`; registrar
  `MetricasCobrancas` em `app/DependencyInjection.cs`; ajustar dublês em `ut/Application/` que
  constroem esses casos de uso.
- [X] T015 [US4] Verificar: build e suíte verdes. Commit
  `refactor(cobrancas): métricas de cobranças e recebíveis separadas das de cartões`.

---

## Phase 4: Foundational - Projetos e contrato público — etapa 3

**Purpose**: projetos do módulo, ponto de registro vazio e os tipos do contrato
([contracts/contrato-publico-cartoes.md](contracts/contrato-publico-cartoes.md)).

**⚠️ CRITICAL**: as Phases 5 a 8 dependem desta.

- [X] T016 [P] Criar `mcc/Bank.Modulos.Cartoes.Contratos.csproj`: referências a `Bank.SharedKernel` e
  `Bank.Modulos.Identidade.Contratos`; `InternalsVisibleTo` para `Bank.Modulos.Cartoes`,
  `Bank.UnitTests`, `Bank.IntegrationTests` e `Bank.ArchitectureTests`. Sem pacotes (MOD-04).
- [X] T017 [P] Criar `mca/Bank.Modulos.Cartoes.csproj` no formato de
  `Bank.Modulos.Transferencias.csproj`: `Microsoft.AspNetCore.App`; referências ao contrato próprio, aos
  contratos de Identidade e Contas e aos três kernels; Npgsql, EF Relational e EF Design; recurso
  embutido `Infrastructure/Persistencia/Sql/**/*.sql`; `InternalsVisibleTo` dos três projetos de teste e
  `DynamicProxyGenAssembly2`.
- [X] T018 Incluir os dois projetos em `back/Bank.slnx` e os `COPY` dos dois `.csproj` em
  `back/Dockerfile`; referências do núcleo antigo (`Bank.Domain`, `Bank.Application`,
  `Bank.Infrastructure`, `Bank.Api`) ao contrato e dos hosts e projetos de teste ao módulo.
- [X] T019 Criar `mca/ModuloCartoes.cs` com `NomeMedidor = "Bank.Cartoes"`,
  `NomeMedidorProcessamento = "Bank.Processamento"`, `NomeFonteProcessamento = "Bank.Processamento"` e
  `AddModuloCartoes`, `AddModuloCartoesApi`, `AddModuloCartoesWorker` e `MapModuloCartoes` vazios.
  Registrar nos hosts: `api/Modulos/RegistroModulos.cs`
  (`AddModuloCartoes().AddModuloCartoesApi()`, `MapModuloCartoes()`) e `wrk/Modulos/RegistroModulos.cs`
  (`AddModuloCartoes().AddModuloCartoesWorker()`), depois de Transferências.
- [X] T020 [P] Criar no contrato `mcc/ReferenciaCobranca.cs`
  (`readonly record struct ReferenciaCobranca(Guid Valor) : IIdentificador<ReferenciaCobranca>`, com
  `De`, `Novo(agora)` e `ToString`) e `mcc/MotivoRecusa.cs` (`MotivoRecusa` com
  `CartaoNaoAutorizado = 1`, `FaturaVencida = 2`, `LimiteInsuficiente = 3`; `ResultadoDecisao` com
  `Aprovada = 1`, `Recusada = 2`).
- [X] T021 [P] Criar `mcc/ErrosCartoes.cs`: `NaoAutorizado`, `BloqueadoPorFaturaVencida` e
  `LimiteInsuficiente` com códigos, mensagens e tipos copiados de `dom/Cartoes/ErrosCartao.cs`;
  `De(MotivoRecusa)` (copiado de `AutorizadorBandeira.ErroDe`); `Titulos` com
  `cartao-nao-autorizado` → "Cartão não autorizado", `cartao-bloqueado-fatura-vencida` → "Cartão
  bloqueado por fatura vencida" e `limite-cartao-insuficiente` → "Limite do cartão insuficiente".
- [X] T022 [P] Criar `mcc/RestricoesCartoes.cs` com a constante **interna**
  `IndicePagamentoAprovado = "ux_autorizacoes_cartao_chave"` e
  `EhPagamentoDuplicado(string restricao) => restricao == IndicePagamentoAprovado`. O nome fica escrito
  só aqui: `AutorizacaoCartaoConfiguracao.IndiceChave` passa a ser
  `RestricoesCartoes.IndicePagamentoAprovado` (visível ao núcleo antigo agora e ao módulo depois, pelo
  `InternalsVisibleTo` do contrato; acrescentar `Bank.Infrastructure` à lista da T016 enquanto a
  configuração estiver no núcleo antigo e tirá-lo na T043).
- [X] T023 [P] Criar `mcc/BandeiraResposta.cs` (`sealed record BandeiraResposta(string Codigo, string Nome)`)
  e `mcc/IConsultasCartoes.cs` (`BandeiraResposta? ObterBandeira(string codigo)`).
- [X] T024 [P] Criar `mcc/IPagamentosCartoes.cs` com `DadosCartaoInformados` (classe selada, construtor
  e propriedades `internal`: número, validade `MM/AA` e CVV; `ToString` mascarado), `PedidoAutorizacao`,
  `DecisaoBandeira`, `PagamentoAprovadoCartao` e a interface com `ValidarDados`,
  `ObterAprovadoPorChaveAsync` e `AutorizarAsync`, com os comentários do contrato.
- [X] T025 Usar o contrato no núcleo antigo, sem mudar comportamento:
  - `dom/Cartoes/AutorizacaoCartao.cs`: remover o enum `MotivoRecusa` local; usar o do contrato;
  - `dom/Cartoes/ErrosCartao.cs`: os três erros de recusa passam a apontar para `ErrosCartoes`;
  - `dom/Cobrancas/Cobranca.cs` (`UltimaRecusaMotivo`) e `infra/Persistencia/Configuracoes/CobrancaConfiguracao.cs`
    e `AutorizacaoCartaoConfiguracao.cs`: mesma conversão para texto;
  - `api/Endpoints/EndpointsComuns.cs`: remover `BandeiraResposta`; `api/Endpoints/CartoesEndpoints.cs` e
    `CobrancasEndpoints.cs` usam a do contrato, com um auxiliar `De(Bandeira)` local;
  - `api/ErrorHandling/ResultadoHttpExtensions.cs`: tirar os três títulos de recusa do `TitulosNucleo` e
    combinar `ErrosCartoes.Titulos`.
- [X] T026 `ReferenciaCobranca` nas autorizações e compras, sem FK para cobranças (research R3, R16):
  - em `dom/Cartoes/AutorizacaoCartao.cs` e `dom/Cartoes/CompraCartao.cs`, `CobrancaId` passa a ser
    `ReferenciaCobranca` (mesma coluna `cobranca_id`, mesmo `IdentificadorConverter`; registrar o
    conversor em `infra/Persistencia/BankDbContext.cs`);
  - **no mesmo passo**, tirar `HasOne<Cobranca>().WithMany().HasForeignKey(...)` de
    `AutorizacaoCartaoConfiguracao` e `CompraCartaoConfiguracao`: o EF não aceita FK com tipo CLR
    diferente do da chave principal (`ReferenciaCobranca` × `CobrancaId`). Os índices
    `ux_autorizacoes_cartao_cobranca_aprovada` e `ux_compras_cartao_cobranca_id` continuam;
  - gerar a migration do núcleo `RemoverFksDeCartoesParaCobrancas` (`BankDbContext`): só os dois
    `DropForeignKey` (`autorizacoes_cartao → cobrancas` e `compras_cartao → cobrancas`, nomes do
    snapshot), com `Down` recriando as duas;
  - ajustar `CobrancaRepositorio.ObterPagamentoPorChaveAsync` com `CobrancaId.De(autorizacao.CobrancaId.Valor)`.
- [X] T027 Verificar: build e suíte verdes; `dotnet ef migrations has-pending-model-changes` do
  `BankDbContext` sem mudança depois da migration da T026. Commit
  `refactor(cartoes): projetos e contrato público do módulo Cartões`.

**Checkpoint**: o contrato existe e já é usado pelo núcleo antigo para motivo, erros e bandeira.

---

## Phase 5: User Story 2 - Cobranças autoriza e registra a compra pelo contrato (Priority: P1) — etapa 4

**Goal**: o pagamento de cobrança usa só `IPagamentosCartoes` e `IConsultasCartoes`. A implementação
fica, por enquanto, no núcleo antigo, sobre o `BankDbContext` (research R4 a R8).

**Independent Test**: `PagarCobrancaTests` (dividido) e `PagamentosCartoesTests` verdes;
`it/PagamentoCobrancaTests.cs`, `ConcorrenciaPagamentoTests`, `AtomicidadeMovimentacaoTests` e
`DadosSensiveisCartaoTests` sem mudança de asserção.

### Testes da US2 (escrever antes)

- [X] T028 [P] [US2] Criar `ut/Application/PagamentosCartoesTests.cs` (falha primeiro), com os dublês de
  `ut/Application/DublesCartoes.cs`:
  - `ValidarDados` acumula, nesta ordem, titular ("Informe o nome do titular do cartão.", campo
    `nomeTitularCartao`), número, validade, "O cartão está vencido." e CVV;
  - `ObterAprovadoPorChaveAsync` devolve `DadosConferem` verdadeiro e falso conforme os dados;
  - `AutorizarAsync` sem unidade iniciada lança `InvalidOperationException`;
  - aprovação consome o limite, cria autorização aprovada e compra na fatura do ciclo e devolve
    código de autorização, bandeira, 4 últimos dígitos, `CartaoId`, `DataCompra` e `Em`;
  - fatura do dia já liberada: a compra vai para o primeiro dia do ciclo seguinte;
  - recusa por dados (sem cartão, bandeira do número informado ou nula), por fatura vencida e por
    limite, nessa ordem de precedência;
  - `bank.cobrancas.autorizacoes` emitido na decisão, com `resultado` e `bandeira`;
  - `DadosCartaoInformados.ToString()` não contém o número, a validade nem o CVV informados
    (Princípio VI);
  - `ConsultasCartoes.ObterBandeira("001")` devolve `("001", "Visa")`, `"002"` devolve
    `("002", "Mastercard")` e um código inexistente devolve `null` (Princípio VII).
- [X] T029 [US2] Dividir `ut/Application/PagarCobrancaTests.cs` (unidade dividida, FR-026): trocar os
  dublês de cartão, fatura e dados do cartão por um dublê de `IPagamentosCartoes`. Mantêm-se, com as
  mesmas asserções: validação acumulada (chave, identificador e os campos do cartão), cobrança não
  encontrada, não pendente, reenvio igual, reenvio divergente, chave duplicada na confirmação,
  aprovação (resposta, cobrança paga, recebível, evento) e recusa (erro, `UltimaRecusaMotivo`,
  `UltimaRecusaEm`). Os casos que testavam só a decisão da bandeira vão para a T028.

### Implementação da US2

- [X] T030 [US2] Ajustar o domínio de Cartões ainda no núcleo antigo (research R15):
  - `AutorizacaoCartao.Aprovar(ReferenciaCobranca, decimal valor, Cartao, Guid chave, DateTimeOffset)` e
    `Recusar(ReferenciaCobranca, decimal valor, UsuarioId, CartaoId?, NumeroCartao, MotivoRecusa, Guid, DateTimeOffset)`;
  - `CompraCartao.De(AutorizacaoCartao, ReferenciaCobranca, string descricao, decimal valor, Fatura, string estabelecimento, DateOnly, DateTimeOffset)`;
  - nenhum tipo de `dom/Cartoes` cita `Bank.Domain.Cobrancas` (`rg -n "Cobrancas" dom/Cartoes` vazio).
- [X] T031 [US2] Criar `app/Cartoes/PagamentosCartoes.cs` (implementa `IPagamentosCartoes`) e
  `app/Cartoes/ConsultasCartoes.cs` (implementa `IConsultasCartoes` sobre `Bandeira.Todas`), seguindo o
  research R4 a R6:
  - `ValidarDados` com `NumeroCartao`, `ValidadeCartao`, `Cvv`, `CalendarioBrasilia` e `TimeProvider`;
  - `ObterAprovadoPorChaveAsync`: a consulta de hoje (autorização aprovada + compra, sai de
    `CobrancaRepositorio`) vira o método novo `ICartaoRepositorio.ObterAprovadoPorChaveAsync(UsuarioId, Guid)`
    em `CartaoRepositorio`, mais a conferência com `IDadosCartao` sobre o cartão do pagador;
  - `AutorizarAsync`: o trecho de `PagarCobranca` desde a conferência até `PagamentoCobranca.Executar`
    (bloqueio, relógio, `ExisteVencidaAsync`, `AutorizadorBandeira.Decidir`, `ObterFaturaAsync` com a
    virada de ciclo, consumo de limite, autorização, compra) e `MetricasCartoes.RegistrarAutorizacao`;
  - autorização e compra acrescentadas ao contexto sem gravar.
- [X] T032 [US2] Ajustar Cobranças (research R7):
  - `dom/Cobrancas/Cobranca.cs`: `RegistrarRecusa(MotivoRecusa, DateTimeOffset)` e
    `MarcarPaga(UsuarioId pagador, DecisaoBandeira aprovada)`, sem tipos de `Bank.Domain.Cartoes`;
  - `dom/Cobrancas/PagamentoCobranca.cs`: `ExecucaoPagamento(Recebivel, CobrancaPaga)` e
    `Executar(Cobranca, UsuarioId pagador, DecisaoBandeira, string lojistaNome)`; o evento usa
    `UltimosDigitos` e `Em` da decisão;
  - `app/Abstracoes/ICobrancaRepositorio.cs` e `infra/Persistencia/CobrancaRepositorio.cs`: sem
    `Adicionar(AutorizacaoCartao)` e `ObterPagamentoPorChaveAsync`; `Adicionar(ExecucaoPagamento)` grava
    recebível e evento.
- [X] T033 [US2] Reescrever `app/Cobrancas/PagarCobranca.cs` pelo fluxo do research R7: dependências
  `ICobrancaRepositorio`, `IPagamentosCartoes`, `IConsultasIdentidade`, `IUnidadeDeTrabalhoNucleo` e o
  logger. Mensagens e campos dos dois logs iguais (`{CartaoId}` vem de `DecisaoBandeira.CartaoId`).
  `PagamentoAprovado` montado de `PagamentoAprovadoCartao` com `CobrancaId.De(...)`.
- [X] T034 [US2] Bandeira pelo contrato (research R8): `app/Cobrancas/DetalheCobranca.cs`
  (`PagamentoDaCobranca` com `BandeiraResposta`) e `api/Endpoints/CobrancasEndpoints.cs` (resposta do
  pagamento) usam `IConsultasCartoes.ObterBandeira`.
- [X] T035 [US2] `infra/Persistencia/UnidadeDeTrabalho.cs`: `AutorizacaoCartaoConfiguracao.IndiceChave` sai do
  `Traduzir` e entra `RestricoesCartoes.EhPagamentoDuplicado(restricao)` → `ChaveDuplicada`. Os demais
  índices de Cartões continuam aqui até a Phase 6.
- [X] T036 [US2] Registrar `IPagamentosCartoes` e `IConsultasCartoes` (scoped) em `app/DependencyInjection.cs`
  e tirar de `PagarCobranca` o calendário e as métricas.
- [X] T037 [US2] Verificar: `rg -n "Domain\.Cartoes|ICartaoRepositorio|IFaturaRepositorio|IDadosCartao" app/Cobrancas dom/Cobrancas infra/Persistencia/Cobranca*`
  vazio; build e suíte verdes, com `ConcorrenciaPagamentoTests` e `it/PagamentoCobrancaTests.cs` sem
  mudança de asserção. Commit `refactor(cobrancas): pagamento de cobrança pelo contrato de Cartões`.

**Checkpoint**: Cobranças não depende de nenhum tipo interno de Cartões; o ciclo está quebrado.

---

## Phase 6: User Story 1 - Cartões como módulo (Priority: P1) — etapa 5

**Goal**: domínio, aplicação, infraestrutura, rotina do Worker e endpoints de Cartões no módulo, com
`CartoesDbContext` ainda em `public` (research R12 a R15). **Commit intermediário**: hosts e testes
ainda não compilam (religados na Phase 7).

- [X] T038 [US1] `git mv dom/Cartoes/*.cs mca/Domain/` (6 entidades, value objects, `AutorizadorBandeira`,
  `ErrosCartao`, `ErrosFatura`, identificadores), com a convenção de mover código.
- [X] T039 [US1] `git mv` da aplicação para `mca/Application/`:
  - `app/Cartoes/{SolicitarCartao,ObterMeuCartao,CartoesOptions,PagamentosCartoes,ConsultasCartoes}.cs` →
    `mca/Application/Cartoes/`;
  - `app/Faturas/{ConsultarFaturas,PagarFatura}.cs` → `mca/Application/Faturas/`;
  - `app/Processamento/ProcessarCartoesDoDia.cs` → `mca/Application/Processamento/`;
  - `app/Observabilidade/{MetricasCartoes,MetricasProcessamentoCartoes}.cs` → `mca/Application/Observabilidade/`;
  - `app/Abstracoes/{ICartaoRepositorio,IFaturaRepositorio,IFaturaConsultas,IDadosCartao}.cs` →
    `mca/Application/Abstracoes/`;
  - criar `mca/Application/Abstracoes/IUnidadeDeCartoes.cs` com `ResultadoGravacaoCartoes`
    (`Ok`, `ChaveDuplicada`, `CartaoDoUsuarioDuplicado`, `NumeroDeCartaoDuplicado`) e trocar
    `IUnidadeDeTrabalhoNucleo` por ela em `SolicitarCartao`, `PagarFatura` e `ProcessarCartoesDoDia`;
    `PagamentosCartoes` não usa unidade própria (quem confirma é quem chama).
- [X] T040 [US1] Infraestrutura no módulo:
  - `git mv` das 6 configurações para `mca/Infrastructure/Persistencia/Configuracoes/`, sem as FKs para
    `Cobranca` em `AutorizacaoCartaoConfiguracao` e `CompraCartaoConfiguracao` (já removidas na T026;
    FR-022);
  - `git mv infra/Persistencia/{CartaoRepositorio,FaturaRepositorio,FaturaConsultas}.cs mca/Infrastructure/Persistencia/`;
  - `git mv infra/Persistencia/Sql/Consultas/BloquearCartao.sql mca/Infrastructure/Persistencia/Sql/Consultas/`
    e criar `SqlCartoes` (leitor do assembly, como `SqlTransferencias`);
  - `git mv infra/Seguranca/{DadosCartaoHmac,ChaveCartoesOptions}.cs mca/Infrastructure/Seguranca/`;
  - `git mv infra/Processamento/ProcessamentoCartoesHospedado.cs mca/Infrastructure/Processamento/`;
  - criar `CartoesDbContext` (6 `DbSet`, conversores dos identificadores, de `ReferenciaCobranca` e de
    `UsuarioId`; sem schema padrão ainda) e `UnidadeDeCartoes` (traduz `ux_autorizacoes_cartao_chave`
    e `ux_faturas_chave` em chave duplicada, `ux_cartoes_usuario_id` e `ux_cartoes_impressao_digital`);
  - criar `MigracoesCartoesNaInicializacao` e `PersistenciaCartoesOptions`, no padrão de Transferências.
- [X] T041 [US1] `git mv api/Endpoints/{CartoesEndpoints,FaturasEndpoints}.cs mca/Endpoints/`, com os
  mesmos grupos, tags, nomes de operação, resumos, políticas e DTOs. Títulos internos
  (`cartao-ja-existente`, `cartao-nao-encontrado`, `fatura-nao-encontrada`, `fatura-nao-disponivel`) em
  `ErrosCartao.Titulos`/`ErrosFatura.Titulos`, combinados com `ErrosCartoes`, `ErrosIdempotencia`,
  `ErrosIdentidade` e `ErrosContas`. Tirar esses quatro do `TitulosNucleo` do host.
- [X] T042 [US1] Preencher `mca/ModuloCartoes.cs` conforme a tabela do research R13 (`AddModuloCartoes`,
  `AddModuloCartoesApi`, `AddModuloCartoesWorker` com `AddRotinaDiaria<ProcessamentoCartoesHospedado>()`,
  `MapModuloCartoes`).
- [X] T043 [US1] Núcleo antigo sem Cartões:
  - `infra/Persistencia/BankDbContext.cs`: sem os 6 `DbSet`, configurações e conversores de Cartões;
  - `infra/Persistencia/Configuracoes/CobrancaConfiguracao.cs`: sem a FK para `Bandeira` (índice
    `ix_cobrancas_codigo_bandeira` continua);
  - `infra/Persistencia/UnidadeDeTrabalho.cs`: só `RestricoesCartoes.EhPagamentoDuplicado`,
    `RecebivelConfiguracao.IndiceChave` e `CobrancaConfiguracao.IndiceCodigo`;
    `app/Abstracoes/IUnidadeDeTrabalhoNucleo.cs` sem `CartaoDoUsuarioDuplicado` e `NumeroDeCartaoDuplicado`;
  - tirar `Bank.Infrastructure` do `InternalsVisibleTo` do contrato (acrescentado na T022): a
    configuração que usa `RestricoesCartoes.IndicePagamentoAprovado` já está no módulo;
  - `app/DependencyInjection.cs` e `infra/DependencyInjection.cs` sem os registros de Cartões
    (opções, chave, dados do cartão, repositórios, casos de uso, métricas, `ProcessarCartoesDoDia`,
    `ProcessamentoCartoesHospedado`).
- [X] T044 [US1] Migrations:
  - núcleo: `RemoverCartoesDoNucleo` (`BankDbContext`), **editada** conforme o research R16: sem
    `DropTable` e sem `DeleteData`; só `DropForeignKey` de `cobrancas → bandeiras` (nome do snapshot),
    com `Down` recriando essa FK. As de `autorizacoes_cartao → cobrancas` e `compras_cartao → cobrancas`
    já saíram na `RemoverFksDeCartoesParaCobrancas` (T026);
  - módulo: `LinhaDeBase` (`CartoesDbContext`, em `mca/Infrastructure/Persistencia/Migrations/`) com
    `Up` e `Down` vazios.
- [X] T045 [US1] Commit intermediário `refactor(cartoes): Cartões como módulo` (o build dos hosts e testes
  volta na Phase 7; o projeto do módulo compila sozinho:
  `dotnet build back/src/Modulos/Cartoes/Bank.Modulos.Cartoes`).

---

## Phase 7: User Story 1/4 (parte 2) - Hosts, testes e fronteiras (Priority: P1) — etapa 6

**Goal**: os hosts só registram o módulo, os testes usam as referências novas e a verificação de
fronteira passa com a lista vazia.

**Independent Test**: suíte inteira verde (T058); `FronteirasTests` com `ExcecoesConhecidas.Todas`
vazia; `ContratoHttpCartoesTests` igual à `main`.

- [X] T046 [US1] Hosts:
  - `api/Program.cs`: sem `MapCartoesEndpoints` e `MapFaturasEndpoints`;
  - `api/Observability/TelemetryExtensions.cs`: `ModuloCartoes.NomeMedidor` no lugar de
    `MetricasCartoes.NomeMeter`;
  - `wrk/Observability/TelemetriaWorker.cs`: `ModuloCartoes.NomeFonteProcessamento` e
    `ModuloCartoes.NomeMedidorProcessamento` (mesmos valores de hoje).
- [X] T047 [P] [US1] Testes de domínio para `ut/Domain/Cartoes/` com `git mv`: `CartaoTests`, `FaturaTests`,
  `LancamentoCartaoTests`, `DadosDeCartaoTests`; namespace `Bank.UnitTests.Domain.Cartoes`; só usings.
- [X] T048 [P] [US1] Testes de aplicação para `ut/Application/Cartoes/` com `git mv`: `SolicitarCartaoTests`,
  `PagarFaturaTests`, `CartoesOptionsTests`, `PagamentosCartoesTests`, `ProcessarCartoesDoDiaTests`,
  `DublesCartoes` e `ut/CartoesDeTeste.cs`; dublês de unidade passam a implementar `IUnidadeDeCartoes`.
- [X] T049 [P] [US1] `git mv ut/Infrastructure/DadosCartaoHmacTests.cs ut/Infrastructure/Cartoes/`; só
  usings.
- [X] T050 [P] [US1] Usings nos demais testes unitários que citam Cartões: `CobrancasTests`,
  `CobrancaTests`, `PagarCobrancaTests`, `ProcessarDiaTests`, `LeitorCobrancaPagaTests`.
- [X] T051 [P] [US1] Testes de integração: `BankApiFactory`, `CartoesApiFactory`, `CartoesTests`,
  `PagamentoCobrancaTests`, `PagamentoFaturaTests`, `ProcessamentoDiarioTests`,
  `RestricoesCartoesTests` e os demais que resolvem tipos de Cartões passam a usar `CartoesDbContext`
  e os tipos internos via `InternalsVisibleTo`. Só referências.
- [X] T052 [US4] Arquitetura:
  - `arq/IdentificadoresTipadosTests.cs`: `"Cartoes"` em `Contextos()` com o `CartoesDbContext`;
  - `arq/SqlEmbutidoTests.cs`: `ModuloCartoes_ArquivosSqlEstaoEmbutidosEPodemSerLidos` com
    `Consultas/BloquearCartao.sql` (os de procedures entram na T062);
  - `arq/Modulos/PontoDeRegistroTests` (e demais testes de módulo) com Cartões;
  - `ExcecoesConhecidas` continua vazia.
- [X] T053 [US4] Fronteira por busca (quickstart, passo 1): os dois `grep` devolvem só o esperado.
- [X] T054 [US4] Teste de fronteira negativo (US4, Independent Test): acrescentar em
  `back/tests/Bank.ArchitectureTests.Exemplos`, no padrão dos exemplos das specs 018 a 020, um caso em
  que um tipo do núcleo antigo referencia `Bank.Modulos.Cartoes.Domain.Cartao` e conferir que a regra
  de `FronteirasTests` o acusa.
- [X] T055 [US1] Criar o teste de contrato HTTP (falha primeiro se algo mudou):
  `it/Contratos/ContratoHttpCartoesTests.cs`, no padrão do `ContratoHttpTransferenciasTests`, comparando
  as rotas de `/api/v1/cartoes` e `/api/v1/faturas` e o schema `BandeiraResposta` com
  `it/Contratos/openapi-cartoes.main.json` (T001).
- [X] T056 [US1] Conferir no OpenAPI que há um só schema `BandeiraResposta` (sem `BandeiraResposta2`).
- [X] T057 [US2] Só verificação, sem mudança de asserção:
  - pagamento de cobrança: `ConcorrenciaPagamentoTests`, `it/PagamentoCobrancaTests.cs`,
    `AtomicidadeMovimentacaoTests` (casos de cobrança) e `DadosSensiveisCartaoTests`;
  - pagamento de fatura (US1, cenários 2 a 4; FR-004): `it/PagamentoFaturaTests.cs`, `FaturasTests` e os
    casos de fatura de `AtomicidadeMovimentacaoTests` (saldo insuficiente e falha depois do débito sem
    débito, lançamento, mudança de fatura nem de limite).
- [X] T058 [US1] Verificar: `dotnet build back/Bank.slnx -warnaserror` e suíte inteira verde (**primeiro
  ponto verde desde a T037**). Commit `refactor(cartoes): hosts e testes pelo módulo Cartões`.

**Checkpoint**: Cartões extraído; contrato HTTP idêntico; fronteira com zero exceções.

---

## Phase 8: User Story 5 - Dados no schema `cartoes` (Priority: P2) — etapa 7

**Goal**: as seis tabelas e os três triggers no schema `cartoes`, com função própria, histórico próprio
e nenhuma FK entre schemas (research R16, R17).

**Independent Test**: `MigracaoCartoesTests` verde em banco vazio e populado; os cinco
`has-pending-model-changes` sem mudança.

### Testes da US5 (escrever antes)

- [ ] T059 [US5] Criar `it/MigracaoCartoesTests.cs` (falha primeiro), no padrão de
  `MigracaoTransferenciasTests`:
  - banco vazio: as seis tabelas em `cartoes`, bandeiras `001` Visa e `002` Mastercard;
  - banco populado na versão da `main` (anterior a `RemoverFksDeCartoesParaCobrancas`; cartão, autorização aprovada e
    recusada, compra, fatura, lançamento, cobrança paga com bandeira): linhas preservadas, índices e
    checks (`ux_cartoes_usuario_id`, `ux_cartoes_impressao_digital`, `ux_autorizacoes_cartao_chave`,
    `ux_faturas_chave`, `ck_*`) presentes;
  - nenhuma FK com `nspname` de origem diferente do de destino;
  - os três triggers ativos com `cartoes.impedir_alteracao_de_registro_de_cartao`; `UPDATE` e `DELETE`
    em `cartoes.compras_cartao` falham com "Registro imutável";
  - os triggers de `transferencias.transferencias` e `contas.lancamentos` continuam ativos, com as
    funções dos próprios schemas (FR-023);
  - reenvio do pagamento de cobrança com a chave de antes devolve o pagamento original;
  - detalhe da cobrança paga antes mostra código e nome da bandeira;
  - `cartoes."__EFMigrationsHistory"` com `LinhaDeBase` e `MoverParaSchemaCartoes`.

### Implementação da US5

- [ ] T060 [US5] `HasDefaultSchema("cartoes")` e `Schema = "cartoes"` no `CartoesDbContext`; histórico em
  `cartoes.__EFMigrationsHistory` (já configurado na T042).
- [ ] T061 [US5] Criar `mca/Infrastructure/Persistencia/Sql/Procedures/ProtegerRegistrosDeCartao.sql`
  (cria `cartoes.impedir_alteracao_de_registro_de_cartao()` com a mensagem
  `'Registro imutável: % em % não é permitido.'` e `ERRCODE = 'restrict_violation'`, e recria os três
  triggers apontando para ela) e `RemoverProtecaoRegistrosDeCartao.sql` (devolve os triggers à função
  de `public` e apaga a função de `cartoes`). Cabeçalho `-- Origem: specs/021-modulo-cartoes ...`.
- [ ] T062 [US5] Gerar `MoverParaSchemaCartoes` (`CartoesDbContext`) e editar: `EnsureSchema("cartoes")`,
  `RenameTable` das seis tabelas com `newSchema: "cartoes"`, depois o SQL da T061; `Down` com o SQL de
  remoção, `RenameTable` de volta para `public` e `DropSchema` só se vazio. Acrescentar os dois
  arquivos de procedure ao teste da T052.
- [ ] T063 [US5] `mca/Infrastructure/Persistencia/Sql/Consultas/BloquearCartao.sql` com `cartoes.cartoes`.
- [ ] T064 [P] [US5] SQL de preparação dos testes de integração com `cartoes.<tabela>` (research R17):
  `ProcessamentoDiarioTests`, `FaturasTests`, `RestricoesCartoesTests`, `ConcorrenciaPagamentoTests`,
  `AtomicidadeMovimentacaoTests`, `SegurancaCartoesTests`, `VolumeProcessamentoTests`,
  `DadosSensiveisCartaoTests`, `ApiCartoes`. Não mexer em `MigracaoIdentidadeTests`,
  `MigracaoOrigemLancamentoTests` e `MigracaoTransferenciasTests`.
- [ ] T065 [P] [US5] `fe/e2e/apoioCartao.ts` (`prepararFatura`): `cartoes.faturas`, `cartoes.cartoes`,
  `cartoes.compras_cartao` e `cartoes.lancamentos_fatura`; o join com `identidade.usuarios` continua.
- [ ] T066 [US5] Verificar:
  - os cinco `has-pending-model-changes` (quickstart, passo 4), build e suíte verdes;
  - nenhum SQL fora do módulo toca tabelas de Cartões (FR-024; US5, cenário 5):
    `rg -n "autorizacoes_cartao|compras_cartao|lancamentos_fatura|\bfaturas\b|\bbandeiras\b|cartoes\." back/src scripts -g '*.sql' -g '*.cs' | rg -v "Modulos/Cartoes/|/Migrations/"`
    devolve zero linhas.

  Commit `feat(cartoes): dados no schema cartoes`.

**Checkpoint**: nenhuma FK, join ou SQL de produção atravessa `cartoes`.

---

## Phase 9: Polish & Cross-Cutting Concerns — etapa 8

- [ ] T067 [P] `docs/desenvolvimento.md`, seção de módulos:
  - Cartões e o contrato público (`IPagamentosCartoes`, `IConsultasCartoes`, `ReferenciaCobranca`);
  - as duas rotinas do processamento diário e a `RotinaDiariaHospedada`;
  - as métricas emitidas por dono, com as duas mudanças de contagem (research R11): o contador de
    autorizações conta a decisão na corrida de chave duplicada, e `bank.processamento.execucoes` e
    `bank.processamento.duracao` passam a ter um registro por rotina (até dois por rodada);
  - a ordem dos serviços hospedados e o schema `cartoes`.
- [ ] T068 [P] Aplicar na `spec.md` as precisões do research R20 (FR-015, FR-005/clarificação 3,
  FR-014a, FR-023 e SC-002: "diferença zero" nas métricas vale para nomes de medidor, instrumentos e
  tags, não para as contagens que o R11 muda).
- [ ] T069 Seguir o [quickstart.md](quickstart.md), passos 3 e 5:
  - Worker com as duas conclusões por rodada e `ProcessamentoDiario:IntervaloSegundos=0` recusado;
  - OpenAPI normalizado igual ao `openapi-main.json`;
  - `npm --prefix src/frontend run api:tipos`, com o diff de `fe/src/api/schema.d.ts` limitado à
    posição dos blocos de `/api/v1/cartoes` e `/api/v1/faturas`; commit `chore(frontend): …` se mudar.
- [ ] T070 Banco populado (quickstart, passo 4): Compose da `main` com cartão, cobranças paga e recusada,
  rodada do Worker; subir a branch sobre o mesmo volume e conferir linhas, schema, FKs, triggers,
  histórico, imutabilidade, reenvio com a chave guardada e o detalhe da cobrança.
- [ ] T071 Testes e2e com os prazos de sessão do CI (quickstart, passo 6).
- [ ] T072 Fechamento:
  - comentar na #67 o que foi migrado (quickstart, passo 7);
  - marcar na #66 os checkboxes efetivamente concluídos;
  - pôr `**Status**: Implemented` em `spec.md`;
  - commit `docs(cartoes): guia de desenvolvimento e fechamento da spec 021`.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependências.
- **US3 parte 1 (Phase 2)**: depende da T001.
- **Métricas (Phase 3)**: depende da Phase 2 (`MetricasProcessamento` já reduzida).
- **Foundational (Phase 4)**: depende da Phase 3.
- **US2 (Phase 5)**: depende da Phase 4 (contrato e `ReferenciaCobranca`).
- **US1 (Phase 6) → US1/US4 (Phase 7)**: um único bloco de compilação, em sequência. A T058 é o
  primeiro ponto verde desde a T037.
- **US5 (Phase 8)**: depende da T058.
- **Polish (Phase 9)**: depende de todas.

### Within Each User Story

- Testes de comportamento novo antes da implementação: T002 e T003 (antes das T005 a T009), T028 e
  T029 (antes das T030 a T036), T055 (rede de segurança do contrato HTTP), T059 (antes das T060 a
  T063).
- Domínio → aplicação → infraestrutura → endpoints → registro.
- Migrations geradas só depois da mudança de modelo correspondente (`RemoverFksDeCartoesParaCobrancas`
  dentro da T026, depois da troca de tipo; T044 depois das T040 e T043; T062 depois da T060).

### Parallel Opportunities

- T002 com T003.
- T016 e T017; T020, T021, T022, T023 e T024.
- T028 com T029.
- T047, T048, T049, T050 e T051.
- T064 e T065.
- T067 e T068.

## Parallel Example: Foundational

```text
T020 ReferenciaCobranca e MotivoRecusa no contrato
T021 ErrosCartoes
T022 RestricoesCartoes
T023 BandeiraResposta e IConsultasCartoes
T024 IPagamentosCartoes e tipos de apoio
```

## Parallel Example: User Story 1 (testes)

```text
T047 Testes de domínio em ut/Domain/Cartoes/
T048 Testes de aplicação em ut/Application/Cartoes/
T049 DadosCartaoHmacTests
T050 Usings dos demais testes unitários
T051 Testes de integração
```

## Implementation Strategy

### MVP First

O menor incremento que cumpre o objetivo da issue é **Phases 1 a 7** (até a T058): Cartões extraído,
Cobranças usando só o contrato, processamento separado, contrato HTTP idêntico e fronteira com zero
exceções. As Phases 2, 3 e 5 já são entregáveis sozinhas (verdes e sem mudança de fronteira).

### Incremental Delivery

1. Setup e US3 parte 1: commit verde (rotinas separadas).
2. Métricas: commit verde.
3. Fundação: commit verde (projetos e contrato).
4. US2: commit verde (pagamento de cobrança pelo contrato).
5. US1: commit intermediário; Phase 7: commit verde, com o contrato HTTP na T055.
6. US5: schema `cartoes`, verde.
7. Polish: Worker, OpenAPI, banco populado, e2e, #67 e #66.

## Notes

- Commits em Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- O PR só é aberto quando pedido, com `--assignee @me`.
- Os checkboxes da #66 só são marcados quando o item está efetivamente feito.
- Nenhuma asserção de comportamento muda. Quando um teste precisar mudar além de referências, o
  motivo tem de estar no FR-026 (unidade dividida: T003 e T029).
