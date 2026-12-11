---

description: "Lista de tarefas da feature 027-pagamento-parcial-estorno"
---

# Tasks: Pagamento parcial de fatura e estorno de compra no cartão

**Input**: Design documents from `specs/027-pagamento-parcial-estorno/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII). Comportamento novo tem o teste escrito antes,
falhando primeiro. Testes existentes só mudam onde a spec muda o comportamento (por exemplo,
`valorLiberado = 0` passa a ser aceito).

**Organization**: uma fase por história, na ordem de prioridade da spec. Cada fase termina num commit
verde. A US1 é entregável sozinha (plan.md, "Riscos").

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `mca/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes/` |
| `mcac/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes.Contratos/` |
| `mco/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas/` |
| `mct/` | `back/src/Modulos/Contas/Bank.Modulos.Contas/` |
| `mctc/` | `back/src/Modulos/Contas/Bank.Modulos.Contas.Contratos/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `ban/` | `src/bandeira/src/Bandeira.Api/` |
| `bt/` | `src/bandeira/tests/Bandeira.Tests/` |
| `fe/` | `src/frontend/` |
| `ex/` | `specs/025-bandeira-externa/contracts/exemplos/` |

**Convenção para migrations**: `dotnet ef migrations add <Nome> --project <projeto do módulo>
--startup-project back/src/Bank.Api --context <Modulo>DbContext --output-dir
Infrastructure/Persistencia/Migrations`, classe gerada `internal`. Na bandeira, `--project ban/
--context BandeiraDbContext`. SQL puro só em `.sql` com cabeçalho citando a spec 027, registrado como
recurso embutido. Conferir com `dotnet ef migrations has-pending-model-changes`.

**Ordem de bloqueio** (R5), válida para todas as tarefas que mexem em estorno: cobrança → recebível →
cartão → carteira.

---

## Phase 1: Setup

**Purpose**: confirmar a base verde.

- [X] T001 Rodar `dotnet test --solution src/backend/Bank.slnx`, `dotnet test --solution src/bandeira/Bandeira.slnx` e `npm test` em `fe/` na branch `027-pagamento-parcial-estorno` e registrar que tudo está verde
- [X] T002 Mover a issue #92 para "In progress" no projeto BANK com assignee `@me` (feito no início do specify)

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: modelo novo de fatura e lançamento e a migration de Cartões (R2, R3, R11), sem mudar
nenhum comportamento visível. Bloqueia todas as histórias.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase estar verde.

**Nota**: a entidade e as tabelas de estorno (T010, T011) nascem aqui, sem uso até a US2, porque o R11
prevê uma só migration de Cartões; assim a US1 sai sem uma segunda migration no meio.

### Modelo da fatura: testes primeiro

- [X] T003 [P] Acrescentar em `ut/Domain/Cartoes/FaturaTests.cs`: `Total` = `max(0, Debitos − Creditos)`; lançar compra soma em `Debitos`; `JurosLancados` começa em 0; fatura com `Total = 0` depois do fechamento fica `Encerrada` ao ser apurada e não aceita `Pagar` nem `Liberar`; uma fatura `Encerrada` não aparece como `Vencida` em nenhuma data
- [X] T004 [P] Acrescentar em `ut/Domain/Cartoes/LancamentoCartaoTests.cs`: tipo `Compra` exige `compra_id` e valor > 0; `SaldoAnterior` e `JurosSaldoAnterior` exigem `fatura_origem_id`, aceitam `compra_id` nulo e valor > 0; `JurosSaldoAnterior` exige `taxa_percentual`; `Estorno` e `CreditoEstorno` exigem `estorno_id` e valor < 0; `CreditoTransferido` exige `lancamento_origem_id` e valor > 0; `valor_juros` entre 0 e o valor absoluto

### Modelo da fatura: implementação

- [X] T005 Criar `mca/Domain/TipoLancamentoFatura.cs` (`Compra`, `SaldoAnterior`, `JurosSaldoAnterior`, `Estorno`, `CreditoEstorno`, `CreditoTransferido`) e alterar `mca/Domain/LancamentoFatura.cs` com as fábricas por tipo e os campos `Tipo`, `EstornoId?`, `FaturaOrigemId?`, `LancamentoOrigemId?`, `TaxaPercentual?`, `ValorJuros` (data-model §1)
- [X] T006 Criar `mca/Domain/EstornoId.cs` (id tipado UUIDv7, como `CompraCartaoId`)
- [X] T007 Alterar `mca/Domain/Fatura.cs`: campos `Debitos`, `Creditos`, `JurosLancados`, `ValorLiberado?`, `EncerradaEm?`; `Total` derivado; situação `Encerrada`; `Lancar` passa a atualizar `Debitos`/`Creditos`/`JurosLancados` conforme o tipo (`Compra`, `SaldoAnterior`, `JurosSaldoAnterior` e `CreditoTransferido` somam em `Debitos`; `Estorno` subtrai de `Debitos`; `CreditoEstorno` soma o valor absoluto em `Creditos`; R3); `Liberar` só com `Total > 0` e novo `Encerrar(agora)` quando `Total = 0` (R3)
- [X] T008 Alterar `mca/Infrastructure/Persistencia/Configuracoes/FaturaConfiguracao.cs`: colunas `debitos numeric not null`, `creditos numeric not null default 0`, `juros_lancados numeric not null default 0`, `valor_liberado numeric null`, `encerrada_em timestamptz null`; checks "`total = GREATEST(0, debitos - creditos)`", "`juros_lancados BETWEEN 0 AND debitos`", "`encerrada_em` exige `paga_em` e `liberada_em` nulos e `total = 0`"; `ck_faturas_pagamento_coerente` com 7 colunas e "`valor_pago > 0 AND valor_pago <= total + juros AND valor_liberado BETWEEN 0 AND valor_pago`", exigindo o total quando `liberada_em` é nulo; `ix_faturas_nao_liberadas` e `ux_faturas_nao_paga_por_competencia` com `encerrada_em IS NULL`
- [X] T009 Alterar `mca/Infrastructure/Persistencia/Configuracoes/LancamentoFaturaConfiguracao.cs`: `tipo varchar(20) not null default 'Compra'`, `compra_id` nulo, `estorno_id`, `fatura_origem_id`, `lancamento_origem_id`, `taxa_percentual numeric(5,2)`, `valor_juros numeric not null default 0`; check de valor por tipo ("`> 0`, ou `< 0` em `Estorno` e `CreditoEstorno`"); índices únicos "`(compra_id, numero_parcela) WHERE tipo = 'Compra'`", "`(estorno_id, numero_parcela) WHERE tipo IN ('Estorno', 'CreditoEstorno') AND lancamento_origem_id IS NULL`", "`(lancamento_origem_id, tipo)`" e "`(fatura_origem_id, tipo)`"; manter o trigger de imutabilidade
- [X] T010 Criar `mca/Domain/Estorno.cs` (entidade, estados `AguardandoBandeira`, `Aprovado`, `Recusado`, `Expirado`; origem `Cobrador`, `Bandeira`; transições do diagrama do data-model §1, inclusive `Expirado → Aprovado`; decisão imutável) e `mca/Domain/ErrosEstorno.cs`, com testes em `ut/Domain/Cartoes/EstornoTests.cs` escritos antes (todas as transições válidas e inválidas)
- [X] T011 Criar `mca/Infrastructure/Persistencia/Configuracoes/EstornoConfiguracao.cs` (tabela `estornos`: colunas do data-model §1; índices "único `(compra_id) WHERE estado IN ('AguardandoBandeira', 'Aprovado')`", "único `(compra_id, chave_idempotencia)`" e "`(enviado_em) WHERE estado = 'AguardandoBandeira'`") e `AvisoEstornoConfiguracao.cs` (tabela `avisos_estorno`: `aviso_id` PK, `tipo`, `autorizacao_bandeira_id`, `estorno_bandeira_id`, `resultado` em `Aplicado`/`Ignorado`/`CompraDesconhecida`, `recebido_em`); registrar no `mca/Infrastructure/Persistencia/CartoesDbContext.cs`
- [X] T012 Criar `mca/Infrastructure/Persistencia/Sql/Procedures/PreencherFaturasPagamentoParcial.sql` (R11): `UPDATE cartoes.faturas SET debitos = total` e `valor_liberado = total WHERE paga_em IS NOT NULL`; só em `faturas`, nenhum `UPDATE` em `lancamentos_fatura`
- [X] T013 Gerar a migration `PagamentoParcialEstorno` de Cartões chamando o `.sql` do T012 entre a criação das colunas (nulas) e o `NOT NULL`; teste em `it/MigracaoBancoTests.cs` com uma fatura paga e uma aberta preexistentes
- [X] T014 Alterar `mca/Infrastructure/Persistencia/FaturaConsultas.cs` e `mca/Infrastructure/Persistencia/FaturaRepositorio.cs` para considerar só `tipo = 'Compra'` no "quanto falta" e nas compras, e excluir faturas encerradas das consultas da rotina diária; teste de regressão em `it/FaturasTests.cs`
- [X] T015 Rodar a suíte completa do backend (nenhuma mudança visível esperada); commitar ("feat(cartoes): modelo de fatura para pagamento parcial e estorno (spec 027)")

**Checkpoint**: modelo e migration prontos; comportamento igual ao da spec 026.

---

## Phase 3: User Story 1 - Pagar só parte da fatura (Priority: P1) 🎯 MVP

**Goal**: pagar de 30% ao total de uma fatura liberada; o restante vai com juros para a fatura seguinte;
só o principal libera limite (FR-001 a FR-008, SC-001).

**Independent Test**: com uma fatura liberada de R$ 1.000,00, pagar R$ 300,00 e verificar o débito,
a fatura quitada, a fatura seguinte com saldo anterior de R$ 700,00 e juros de R$ 105,00, e o limite
com R$ 300,00 a mais (quickstart §2).

### Testes da US1

- [ ] T016 [P] [US1] Criar `ut/Domain/Cartoes/QuitacaoFaturaTests.cs` com os cenários da US1 (R2): R$ 1.000,00 → mínimo 300,00; R$ 333,33 → mínimo 100,00 (teto); pagar 300 → restante 700, juros 105, liberado 300; fatura com R$ 105,00 de juros lançados e pagamento de 100 → liberado 0 e `jurosNoRestante` 5; crédito que cobre parte dos juros (`jurosNoTotal = max(0, juros_lancados − creditos)`); juros de atraso entrando em `jurosDevidos` e em `aPagar`; arredondamento `ToEven` (restante × 15% terminando em 0,005); valor abaixo do mínimo, acima do total, com 3 casas e ≤ 0 → erro de validação no campo `valor`; restante cujo juros arredonda a 0 não gera lançamento de juros
- [ ] T017 [P] [US1] Acrescentar em `ut/Domain/Cartoes/QuitacaoFaturaTests.cs` a varredura do SC-001: para todo total de R$ 0,01 a R$ 2.000,00 (passo 0,37) e todo pago válido de 10 valores entre o mínimo e o total, `pago ≥ minimo`, `jurosQuitados + valorLiberado = pago`, `restante + pago = aPagar` e `valorLiberado ≤ total − jurosNoTotal`
- [ ] T018 [P] [US1] Acrescentar em `ut/Domain/Cartoes/FaturaTests.cs`: `Pagar` com valor parcial em fatura disponível ou vencida fica `Paga` com `Parcial = true` e `ValorLiberado` do T016; adiantamento (fatura aberta) com valor diferente do total → erro (FR-008); segundo pagamento → erro `fatura-ja-paga`
- [ ] T019 [P] [US1] Acrescentar em `ut/Application/Cartoes/PagarFaturaTests.cs`: sem valor paga o total; valor parcial lança `SaldoAnterior` e `JurosSaldoAnterior` (com `taxa_percentual` 15,00) na fatura não paga da competência `max(seguinte, ciclo de hoje)`, criando-a se preciso; mesma chave com outro valor → `idempotencia-divergente`; evento `cartoes.fatura-paga` com `valorLiberado` do principal, inclusive 0 (FR-007); cartão `PendenteRegistro` abate do `RegistroInicial` só o principal
- [ ] T020 [P] [US1] Criar `ut/Application/Cartoes/SimularPagamentoTests.cs`: resposta do contracts/bank-api.md (`valor`, `valorAPagar`, `restante`, `taxaJurosPercentual`, `juros`, `competenciaDestino`); com o total, `restante = 0`, `juros = 0`, `competenciaDestino = null`; fatura aberta → `fatura-nao-disponivel`
- [ ] T021 [P] [US1] Acrescentar em `bt/Dominio/CartaoBandeiraTests.cs` e `bt/Integracao/AvisosTests.cs`: `pagamentos-fatura` com `valor = 0` registra, retira a inadimplência e não libera limite; criar `ex/pagamento-fatura.valor-zero.json` e incluí-lo em `bt/Contrato/ExemplosContratoTests.cs`
- [ ] T022 [P] [US1] Acrescentar em `ut/Mensageria/ContratoEventosTests.cs`: `FaturaPagaV1` com `valorLiberado = 0` serializa, desserializa e passa na conformidade de schema (constituição, Princípio VII)
- [ ] T023 [P] [US1] Criar `it/PagamentoParcialFaturaTests.cs`: quickstart §2 completo pela API (mínimo, 400 em `valor` com saldo igual, simulação, pagamento de 300, fatura seguinte com os dois lançamentos, limite +300 na bandeira simulada); pagamento de fatura com saldo anterior quitando juros primeiro; fatura paga parcialmente não vence nem gera inadimplência no dia seguinte ao vencimento (rotina diária, US1 cenário 5); com outra fatura vencida no cartão, ele continua inadimplente pela outra; parcela de compra em fatura paga parcialmente conta como paga no "quanto falta"; 401, 403 e 404
- [ ] T024 [P] [US1] Acrescentar em `it/ConcorrenciaPagamentoTests.cs`: dois pagamentos parciais simultâneos da mesma fatura → um só débito; pagamento parcial simultâneo a uma compra nova → a compra vai para a fatura aberta e o saldo anterior também, sem perda

### Implementação da US1

- [ ] T025 [US1] Criar `mca/Domain/QuitacaoFatura.cs` (value object do R2) e alterar `mca/Application/Cartoes/CartoesOptions.cs` com `PagamentoMinimoPercentual` (30) e `JurosSaldoAnteriorMensalPercentual` (15), validados em `ut/Application/Cartoes/CartoesOptionsTests.cs`
- [ ] T026 [US1] Alterar `mca/Domain/Fatura.cs` (`Pagar(valor?, ...)`, `Parcial`, `ValorLiberado`, `CalcularPagamento` via `QuitacaoFatura`) e criar a fábrica do restante (`SaldoAnterior` + `JurosSaldoAnterior`)
- [ ] T027 [US1] Alterar `mca/Application/Faturas/PagarFatura.cs`: valor opcional, destino do restante via `IFaturaRepositorio.ObterOuAbrirNaoPagaAsync` na competência do R2, tudo na mesma transação com cartão → carteira bloqueados; idempotência com o valor; evento sempre emitido (inclusive `valorLiberado = 0`)
- [ ] T028 [US1] Criar `mca/Application/Faturas/SimularPagamento.cs` e alterar `mca/Endpoints/FaturasEndpoints.cs`: corpo opcional `{ "valor" }` em `POST /faturas/{competencia}/pagar` e `GET /faturas/{competencia}/simulacao-pagamento?valor=&sequencia=`; erros em `mca/Endpoints/ProblemasCartoes.cs`
- [ ] T029 [US1] Alterar `mca/Application/Faturas/ConsultarFaturas.cs` e `FaturaConsultas.cs`: `pagamentoMinimo`, `pagamentoParcial`, `lancamentos[].tipo`, `lancamentos[].taxaPercentual`; `SaldoAnterior`/`JurosSaldoAnterior` com estabelecimento "One Bank" e competência de origem na descrição
- [ ] T030 [US1] Relaxar para `valor ≥ 0` o manipulador de `cartoes.fatura-paga` em `mca/Application/BandeiraExterna/AvisosBandeira.cs`, `ExigirValor` em `mca/Infrastructure/BandeiraExterna/ClienteBandeira.cs` e, na bandeira, `ban/Application/Avisos/RegistrarAvisos.cs`, `ban/Domain/CartaoBandeira.cs` e o check `valor_liberado >= 0` em `ban/Infrastructure/Persistencia/Configuracoes/Configuracoes.cs` (migration `PagamentoFaturaValorZero` da bandeira, a primeira das duas do R11)
- [ ] T031 [US1] Alterar `mca/Application/Observabilidade/MetricasCartoes.cs`: tag `tipo = parcial` em `bank.cartoes.faturas_pagas` (R10), com teste em `ut/Application/Cartoes/PagarFaturaTests.cs`
- [ ] T032 [US1] Atualizar `it/Contratos/openapi-cartoes.main.json` só com acréscimos e conferir `it/ContratoHttpCartoesTests.cs` (FR-024)
- [ ] T033 [US1] Rodar backend e bandeira; commitar ("feat(cartoes): pagamento parcial de fatura (spec 027)")

**Checkpoint**: US1 completa e entregável sozinha pela API.

---

## Phase 4: User Story 2 - Estorno de compra pelo cobrador (Priority: P1)

**Goal**: o cobrador pede o estorno até 30 dias depois da compra; a bandeira decide; o banco aplica nas
faturas, libera o limite e ajusta recebível e carteira, ou devolve tudo (FR-009 a FR-018a, FR-022,
FR-023, SC-002 a SC-005).

**Independent Test**: compra de R$ 300,00 em 3x; a PJ pede o estorno; o operador aprova; três
lançamentos de estorno, recebível cancelado e limite +300 (quickstart §3).

### Bandeira: testes primeiro

- [ ] T034 [P] [US2] Criar `bt/Dominio/EstornoBandeiraTests.cs`: `pendente → aprovado` e `pendente → recusado` (motivo de 1 a 200 caracteres); decisão imutável (`estorno-ja-decidido`), mesma decisão repetida é aceita; um só pendente ou aprovado por autorização; estorno de autorização não confirmada → `autorizacao-nao-confirmada`
- [ ] T035 [P] [US2] Acrescentar em `bt/Dominio/CartaoBandeiraTests.cs`: liberação idempotente por `liberacaoId`; acima do utilizado → `liberacao-acima-do-utilizado`
- [ ] T036 [P] [US2] Criar `bt/Integracao/EstornosTests.cs`: `POST /v1/autorizacoes/{id}/estornos` com `Idempotency-Key` (200, repetição devolve o mesmo, existente devolve o existente, 404, 422); `GET /v1/estornos/avisos?limite=` em ordem, sem os recebidos; `POST /v1/estornos/avisos/{id}/recebimento` 204 também na repetição e 404; rotas do operador (listar, aprovar, recusar, 409); chave do emissor em `/operacao/v1` e do operador em `/v1` → 401; aprovação automática depois de `Bandeira:Estorno:AprovacaoAutomaticaApos` com `bt/Apoio/RelogioAjustavel.cs`; `POST /v1/cartoes/{id}/liberacoes`
- [ ] T037 [P] [US2] Criar os exemplos em `ex/`: `estorno.pendente.json`, `estorno.autorizacao-nao-confirmada.json`, `avisos-estorno.lista.json`, `liberacao.aplicada.json`, `liberacao.acima-do-utilizado.json`; incluir em `bt/Contrato/ExemplosContratoTests.cs` e no `ex/README.md`
- [ ] T038 [P] [US2] Acrescentar em `bt/Aplicacao/CasosDeUsoTests.cs` (com `bt/Aplicacao/Dubles.cs`) os testes unitários de `SolicitarEstorno`, `DecidirEstorno` (aviso gerado na mesma unidade de trabalho), `ListarAvisosEstorno`, `ConfirmarRecebimentoAviso` e `LiberarLimite` (constituição, Princípio VII)

### Bandeira: implementação

- [ ] T039 [US2] Criar `ban/Domain/EstornoBandeira.cs` e `ban/Domain/AvisoEstorno.cs`, ids em `ban/Domain/Ids.cs`, e `LiberacaoLimite` em `ban/Domain/CartaoBandeira.cs` (data-model §4)
- [ ] T040 [US2] Configurar as tabelas `estornos` ("único `(autorizacao_id) WHERE situacao IN ('pendente', 'aprovado')`"), `avisos_estorno` (`estorno_id` único, `recebido_em` nulo até o emissor confirmar) e `liberacoes_limite` (PK `(cartao_id, liberacao_id)`) em `ban/Infrastructure/Persistencia/Configuracoes/Configuracoes.cs` e repositórios em `Repositorios.cs`; migration `Estornos` da bandeira
- [ ] T041 [US2] Criar `ban/Application/Estornos/SolicitarEstorno.cs`, `DecidirEstorno.cs` (aprovar/recusar, gera o aviso na mesma transação), `ListarAvisosEstorno.cs`, `ConfirmarRecebimentoAviso.cs` e `ban/Application/Cartoes/LiberarLimite.cs`
- [ ] T042 [US2] Criar a autenticação do operador em `ban/Endpoints/Autenticacao/Autenticacao.cs` (`Autenticacao:Operador:Chaves`, obrigatória, esquema separado do emissor) e as rotas em `ban/Endpoints/RotasV1.cs` e no novo `ban/Endpoints/RotasOperacao.cs` (contracts/bandeira-api.md)
- [ ] T043 [US2] Criar `ban/Infrastructure/Estornos/AprovacaoAutomaticaHospedada.cs` (como `ExpiracaoReservasHospedada`), registrar em `ban/Infrastructure/RegistroInfraestrutura.cs`, e métrica `bandeira.estornos` (tags `origem`, `resultado`) em `ban/Application/Observabilidade/MetricasBandeira.cs`
- [ ] T044 [US2] Alterar `docker-compose.yml` e `.env.example` com a chave do operador e `Bandeira__Estorno__AprovacaoAutomaticaApos`; rodar a suíte da bandeira e commitar ("feat(bandeira): estornos, avisos e liberação de limite (spec 027)")

### Contas: testes primeiro

- [ ] T045 [P] [US2] Criar `ut/Domain/Contas/DividaTests.cs`: `0 ≤ restante ≤ original`; pagamento parcial e total; `quitada_em` preenchida se e só se restante = 0
- [ ] T046 [P] [US2] Acrescentar em `it/MovimentacaoContasTests.cs`: `DebitarOuEndividarAsync` com saldo suficiente (sem dívida), parcial (debita o saldo, dívida do resto) e saldo zero; `CreditarAsync` quitando dívidas da mais antiga para a mais nova, com um lançamento `QuitacaoDivida` por pagamento e sobra no saldo; crédito sem dívida inalterado; `QuitacaoDivida` recusado em `Movimentacao`; repetição por origem idempotente
- [ ] T047 [P] [US2] Acrescentar em `it/AtomicidadeMovimentacaoTests.cs`: dois créditos simultâneos com uma dívida aberta → a dívida é quitada uma vez e o saldo final é exato (FR-020a)

### Contas: implementação

- [ ] T048 [US2] Acrescentar em `mctc/TipoLancamento.cs` (`EstornoCompra`, `DevolucaoEstorno`, `QuitacaoDivida`) e `mctc/TipoOrigem.cs` (`Estorno`, `Divida`); `ResultadoDebito` e `DebitarOuEndividarAsync` em `mctc/IMovimentacaoContas.cs` (contracts/contratos-publicos.md)
- [ ] T049 [US2] Criar `mct/Domain/Carteiras/Divida.cs`, `DividaId`, `PagamentoDivida` e `PagamentoDividaId`; configurações `dividas` ("único `(tipo_origem, origem_id)`", índice "`(carteira_id, criada_em) WHERE quitada_em IS NULL`") e `pagamentos_divida` (imutável) em `mct/Infrastructure/Persistencia/Configuracoes/`; checks de `lancamentos` com os tipos novos em `LancamentoConfiguracao.cs`; migration `DividasCarteira`
- [ ] T050 [US2] Alterar `mct/Application/Movimentacoes/MovimentacaoContas.cs`: `DebitarOuEndividarAsync` e quitação de dívidas no fim de `CreditarAsync` com a carteira já bloqueada (R9); métrica `bank.contas.dividas` (tag `evento`)
- [ ] T051 [US2] Rodar a suíte do backend; commitar ("feat(contas): dívida da carteira (spec 027)")

### Cartões e Cobranças: testes primeiro

- [ ] T052 [P] [US2] Criar `ut/Domain/Cartoes/AplicacaoEstornoTests.cs`: compra à vista em fatura aberta → `Estorno` negativo na mesma fatura; compra em 3x com a 1ª parcela em fatura paga → `CreditoEstorno` da 1ª na fatura não paga do ciclo de hoje e `Estorno` das demais; soma dos lançamentos do estorno = −total da compra com juros (SC-002); nenhum total negativo
- [ ] T053 [P] [US2] Criar `ut/Domain/Cartoes/ApuracaoCreditosTests.cs`: créditos > débitos → `CreditoTransferido` + `CreditoEstorno` na seguinte com o `lancamento_origem_id`, fatura `Encerrada`; créditos usados do mais antigo para o mais novo; crédito quita juros antes do principal (FR-016); valor liberado = crédito usado − parte que quitou juros (FR-018a, R4)
- [ ] T054 [P] [US2] Criar `ut/Application/Cartoes/EstornosCartoesTests.cs`: `SolicitarAsync` dentro do prazo (30º dia incluso, `Cartoes:PrazoEstornoDias`), fora dele (`prazo-estorno-encerrado`), cobrança não paga com cartão (`cobranca-nao-estornavel`), estorno ativo (`estorno-ja-existente`), nova solicitação depois de recusa/expiração, mesma chave → `Repetido = true`; evento `cartoes.estorno-solicitado` no outbox
- [ ] T055 [P] [US2] Criar `ut/Application/Cartoes/ReceberAvisosEstornoTests.cs`: aprovado aplica nas faturas, emite `cartoes.limite-liberado` (id do estorno, soma dos abatimentos; nada se zero) e chama `IReacaoEstorno.PrepararAsync` antes de bloquear o cartão e `ConcluirAsync` depois; recusado guarda o motivo; aviso repetido ignorado por `aviso_id`; aprovação tardia de expirado (`Tardia = true`); aprovação de E1 com E2 em andamento conclui E2; recusa com id que não é o ativo → `Ignorado`; confirmação de recebimento só depois do commit
- [ ] T056 [P] [US2] Criar `ut/Application/Cartoes/ExpirarEstornosTests.cs`: aguardando há mais de `Cartoes:Estorno:ExpiraApos` (48 h) desde `enviado_em` → `Expirado` com `ConcluirAsync`; sem `enviado_em` não expira
- [ ] T057 [P] [US2] Acrescentar em `ut/Application/Cartoes/ProcessarCartoesDoDiaTests.cs` e `ut/Application/Cartoes/PagarFaturaTests.cs`: apuração na liberação e no adiantamento; fatura zerada é encerrada e não reaparece no dia seguinte (FR-017)
- [ ] T058 [P] [US2] Acrescentar em `ut/Domain/Cobrancas/RecebivelTests.cs`: suspender só `Pendente`; suspenso não liquida nem antecipa (`recebivel-nao-antecipavel`); retomar; cancelar → `Cancelado` com `recebido_em` nulo
- [ ] T059 [P] [US2] Criar `ut/Application/Cobrancas/EstornoCobrancaTests.cs`: pedido com recebível pendente suspende sem débito nem exigência de saldo (FR-010a); com recebível liquidado debita o valor da cobrança e com antecipado o `valor_liquido`; sem saldo → `saldo-insuficiente` sem nada gravado; aprovado cancela o pendente; recusado ou expirado retoma o pendente ou devolve o débito (`DevolucaoEstorno`); tardia faz novo débito com `debito_tardio_id` via `DebitarOuEndividarAsync`; ids de origem distintos por movimento (R8); `estornoDisponivel.valorADebitar` = 0 com recebível pendente, o valor da cobrança se liquidado e o `valor_liquido` se antecipado
- [ ] T060 [P] [US2] Criar `it/EstornoCobradorTests.cs`: quickstart §3 completo com a bandeira real de teste (`it/Bandeira/BandeiraSimulada.cs` ganha estornos, avisos e liberações) e `Cartoes:Estorno:IntervaloAvisos` de 1 s, verificando que o aviso é aplicado em até dois intervalos depois da decisão (meta de 1 minuto do plan.md com o padrão de 30 s); cenários 13 a 15 da US2 com relógio ajustável (crédito em fatura paga liberando limite só na apuração); expiração e devolução; aprovação tardia; 401, 403, 404 e ProblemDetails dos erros novos
- [ ] T061 [P] [US2] Criar `it/ConcorrenciaEstornoTests.cs`: pagar fatura × aplicar estorno na mesma fatura (FR-023); pedido × decisão de outro estorno da mesma cobrança; dois pedidos simultâneos com chaves diferentes → um aceito e um `estorno-ja-existente`; nenhum deadlock em 50 repetições
- [ ] T062 [P] [US2] Criar `ut/Domain/Cartoes/ConservacaoLimiteTests.cs` (propriedade, semente fixa): sequências geradas de compras, pagamentos parciais, estornos e apurações; no fim, liberado = reservado e nenhum total negativo (SC-002, SC-003)
- [ ] T063 [P] [US2] Acrescentar em `ut/Mensageria/ContratoEventosTests.cs` os testes de serialização e conformidade de schema de `EstornoSolicitadoV1` e `LimiteLiberadoV1` (campos de contracts/bandeira-api.md), e em `ut/Infrastructure/Cartoes/ClienteBandeiraTests.cs` os de `SolicitarEstornoAsync`, `ListarAvisosEstornoAsync`, `ConfirmarAvisoEstornoAsync` e `LiberarLimiteAsync` (corpo, `Idempotency-Key` e mapeamento dos erros)
- [ ] T064 [P] [US2] Acrescentar em `ut/Application/Cobrancas/ProcessarRecebiveisDoDiaTests.cs` (recebível suspenso não é liquidado; retomado com data passada é liquidado na rodada seguinte) e `ut/Application/Cobrancas/RecebiveisTests.cs` (antecipar suspenso → `recebivel-nao-antecipavel`)

### Cartões: implementação

- [ ] T065 [US2] Criar em `mcac/` `EstornoRef`, `EstadoEstorno`, `OrigemEstorno`, `EstornoDaCobranca`, `EstornoSolicitado`, `DecisaoEstorno`, `IEstornosCartoes` e `IReacaoEstorno` (contracts/contratos-publicos.md) e os erros novos em `mcac/ErrosCartoes.cs`
- [ ] T066 [US2] Criar `mca/Domain/AplicacaoEstorno.cs` e `mca/Domain/ApuracaoCreditos.cs` (R3, R4)
- [ ] T067 [US2] Criar `mca/Application/Abstracoes/IEstornoRepositorio.cs` e `mca/Infrastructure/Persistencia/EstornoRepositorio.cs` (bloqueio explícito, consulta por compra e por cobrança); `.sql` em `mca/Infrastructure/Persistencia/Sql/Consultas/` se precisar de `FOR UPDATE`
- [ ] T068 [US2] Criar `mca/Application/Estornos/EstornosCartoes.cs` (implementa `IEstornosCartoes`: prazo, unicidade, idempotência, evento `cartoes.estorno-solicitado`) e registrar `Cartoes:PrazoEstornoDias` (30) e `Cartoes:Estorno:ExpiraApos`/`IntervaloAvisos` em `CartoesOptions.cs`
- [ ] T069 [US2] Acrescentar em `mca/Application/BandeiraExterna/Eventos/EventosCartoesBandeira.cs` `EstornoSolicitadoV1` e `LimiteLiberadoV1` (contracts/bandeira-api.md); consumidores em `mca/Application/BandeiraExterna/AvisosBandeira.cs` e topologia em `mca/Infrastructure/Mensageria/MensageriaCartoes.cs`, com nova tentativa longa e DLQ; em `estorno-solicitado` gravar `estorno_bandeira_id` e `enviado_em`
- [ ] T070 [US2] Acrescentar em `mca/Application/Abstracoes/IBandeira.cs` e `mca/Infrastructure/BandeiraExterna/ClienteBandeira.cs`/`ContratoBandeira.cs` `SolicitarEstornoAsync`, `ListarAvisosEstornoAsync`, `ConfirmarAvisoEstornoAsync` e `LiberarLimiteAsync`, com a resiliência existente
- [ ] T071 [US2] Criar `mca/Application/Estornos/ReceberAvisosEstorno.cs` (R6, R7: por aviso, uma transação; ordem `PrepararAsync` → cartão → aplicação → `ConcluirAsync`; `avisos_estorno`; confirmação depois do commit) e `mca/Infrastructure/BandeiraExterna/AvisosEstornoHospedado.cs` com `PeriodicTimer` (como `RegistroPendentesHospedado`), registrado só no Worker
- [ ] T072 [US2] Criar `mca/Application/Estornos/ExpirarEstornos.cs` e `mca/Infrastructure/Processamento/ExpiracaoEstornosHospedada.cs`, registrado só no Worker
- [ ] T073 [US2] Alterar `mca/Application/Processamento/ProcessarCartoesDoDia.cs` e `mca/Application/Faturas/PagarFatura.cs` (adiantamento) para apurar créditos, encerrar faturas zeradas e emitir `cartoes.limite-liberado` com o id da fatura
- [ ] T074 [US2] Acrescentar métricas `bank.cartoes.estornos` (tags `origem`, `resultado`) e spans por rodada de avisos e de expiração em `mca/Application/Observabilidade/MetricasCartoes.cs` (R10)

### Cobranças: implementação

- [ ] T075 [US2] Alterar `mco/Domain/Recebivel.cs` (`Suspender`, `Retomar`, `Cancelar`, situação `Cancelado`) e `mco/Infrastructure/Persistencia/Configuracoes/RecebivelConfiguracao.cs` (`suspenso_em timestamptz null` só com `Pendente`; "`recebido_em` é nulo em `Pendente` e `Cancelado`"; `ix_recebiveis_devidos` com `suspenso_em IS NULL`); `mco/Application/Processamento/ProcessarRecebiveisDoDia.cs` e `mco/Application/Recebiveis/AnteciparRecebivel.cs` ignoram suspensos
- [ ] T076 [US2] Criar `mco/Domain/EstornoCobranca.cs` e a configuração `estornos_cobranca` (colunas do data-model §2; `forma` em `RecebivelSuspenso`/`DebitoCarteira`); migration `EstornoCobranca`
- [ ] T077 [US2] Criar `mco/Application/Estornos/SolicitarEstorno.cs`: bloqueia cobrança → recebível, chama `IEstornosCartoes.SolicitarAsync`, suspende o recebível ou debita `EstornoCompra` (bloqueio da carteira por último), tudo numa transação
- [ ] T078 [US2] Criar `mco/Application/Estornos/ReacaoEstorno.cs` (implementa `IReacaoEstorno`, R8) e registrá-la em `mco/ModuloCobrancas.cs`
- [ ] T079 [US2] Alterar `mco/Endpoints/CobrancasEndpoints.cs` (`POST /cobrancas/{id}/estorno`, permissão `GerarCobrancaCartao`, `Idempotency-Key`, 202), `mco/Endpoints/ProblemasCobrancas.cs` (erros novos), `mco/Application/Cobrancas/DetalheCobranca.cs`/`ConsultarCobranca.cs` (`estorno` e `estornoDisponivel` via `IEstornosCartoes.ObterAsync`/`VerificarAsync`, com `valorADebitar` calculado pelo recebível; `valorDebitado` só para o emissor) e `mco/Endpoints/RecebiveisEndpoints.cs` (`suspenso`, `Cancelado`)
- [ ] T080 [US2] Acrescentar `lancamentos[].estorno` na consulta de fatura (`FaturaConsultas.cs`), `creditoDisponivel` e os tipos `Estorno`/`CreditoEstorno`/`CreditoTransferido` com os dados da compra (contracts/bank-api.md)
- [ ] T081 [US2] Conferir `arq/Modulos/FronteirasTests.cs`: Cobranças referencia só `Cartoes.Contratos`; Cartões não referencia Cobranças; lista de exceções vazia
- [ ] T082 [US2] Atualizar `it/Contratos/openapi-cartoes.main.json` e `openapi-cobrancas.main.json` só com acréscimos; rodar backend e bandeira; commitar ("feat(cartoes): estorno de compra pelo cobrador (spec 027)")

**Checkpoint**: US1 e US2 completas pela API.

---

## Phase 5: User Story 3 - Estorno iniciado pela bandeira (Priority: P2)

**Goal**: a bandeira (operador) estorna uma compra; o banco aplica igual, cancela o recebível pendente
ou debita o cobrador, deixando dívida se faltar saldo (FR-019 a FR-021, SC-007).

**Independent Test**: compra de R$ 200,00 antecipada, cobrador com R$ 50,00; o operador estorna; saldo
0 e dívida de R$ 146,00, quitada pelos créditos seguintes (quickstart §4).

### Testes da US3

- [ ] T083 [P] [US3] Acrescentar em `bt/Integracao/EstornosTests.cs`: `POST /operacao/v1/autorizacoes/{id}/estornos` cria estorno já aprovado (origem `operador`) com aviso; com pendente do emissor, conclui esse; autorização inexistente 404
- [ ] T084 [P] [US3] Acrescentar em `bt/Aplicacao/CasosDeUsoTests.cs` os testes unitários de `IniciarEstornoOperador` (cria aprovado com aviso; conclui o pendente do emissor)
- [ ] T085 [P] [US3] Acrescentar em `ut/Application/Cartoes/ReceberAvisosEstornoTests.cs`: aprovado sem estorno no banco cria `Estorno` com origem `Bandeira` (sem chave) e aplica; compra desconhecida → `CompraDesconhecida` guardado, métrica `bank.cartoes.estornos_desconhecidos`, confirmação enviada; compra com estorno já aprovado → `Ignorado`
- [ ] T086 [P] [US3] Acrescentar em `ut/Application/Cobrancas/EstornoCobrancaTests.cs`: origem `Bandeira` com recebível pendente → `Cancelado` sem débito; recebido → `DebitarOuEndividarAsync`; débito + dívida = valor recebido (SC-007)
- [ ] T087 [P] [US3] Acrescentar em `ut/Application/ObterMinhaCarteiraTests.cs`: `dividaEmAberto` é a soma dos restantes das dívidas abertas e 0 sem dívida
- [ ] T088 [P] [US3] Criar `it/EstornoBandeiraTests.cs`: quickstart §4 completo (dívida 146, créditos de 100 e 80 por transferência quitando em ordem, saldo final 34); estorno de compra em fatura paga vira crédito; `GET /carteiras/minha` com `dividaEmAberto`; extrato com `EstornoCompra` e `QuitacaoDivida`; credenciais erradas → 401 (cenário 4)

### Implementação da US3

- [ ] T089 [US3] Criar `ban/Application/Estornos/IniciarEstornoOperador.cs` e a rota em `ban/Endpoints/RotasOperacao.cs`
- [ ] T090 [US3] Alterar `mca/Application/Estornos/ReceberAvisosEstorno.cs` para o estorno de origem `Bandeira` e o caso de compra desconhecida (R7, FR-021)
- [ ] T091 [US3] Alterar `mco/Application/Estornos/ReacaoEstorno.cs` para a origem `Bandeira` (cancelar pendente ou debitar com dívida)
- [ ] T092 [US3] Alterar `mct/Application/Carteiras/ObterMinhaCarteira.cs` e `mct/Endpoints/CarteirasEndpoints.cs` (`dividaEmAberto`) e o extrato (tipos novos); atualizar `it/Contratos/openapi-contas.main.json` só com acréscimos
- [ ] T093 [US3] Rodar backend e bandeira; commitar ("feat(cartoes): estorno iniciado pela bandeira e dívida do cobrador (spec 027)")

**Checkpoint**: todas as regras disponíveis pela API.

---

## Phase 6: User Story 4 - Telas de pagamento parcial e estorno (Priority: P3)

**Goal**: pagar parte da fatura vendo o restante e os juros, ver os lançamentos novos, pedir e acompanhar
o estorno, ver a dívida, em desktop e celular (FR-025, SC-006).

**Independent Test**: no navegador, em 1280 px e 390 px, pagar R$ 300,00 de R$ 1.000,00, abrir a fatura
seguinte, pedir um estorno e acompanhar cada estado, e ver o aviso de dívida (quickstart §5).

### Testes da US4

- [ ] T094 [P] [US4] Acrescentar em `fe/src/paginas/faturas/Faturas.test.tsx`: campo de valor preenchido com o total, mínimo exibido, simulação ao digitar (restante, juros e competência de destino vindos da API, sem cálculo local), erro 400 no campo `valor`; fatura com `pagamentoParcial` marcada; lançamentos `SaldoAnterior`, `JurosSaldoAnterior` (com a taxa), `Estorno` e créditos com valor negativo; situação `Encerrada`; estado do estorno no lançamento da compra
- [ ] T095 [P] [US4] Acrescentar em `fe/src/paginas/cobrancas/DetalheCobranca.test.tsx`: botão "Pedir estorno" só com `estornoDisponivel.disponivel`, desabilitado com o motivo; confirmação mostrando `valorADebitar` (ou, quando 0, que o recebível fica suspenso); estados aguardando, aprovado, recusado (com motivo) e expirado; erro `saldo-insuficiente`
- [ ] T096 [P] [US4] Acrescentar em `fe/src/paginas/recebiveis/Recebiveis.test.tsx` (`suspenso`, `Cancelado`), `fe/src/paginas/Extrato.test.tsx` (tipos novos) e `fe/src/paginas/Inicio.test.tsx` (aviso de `dividaEmAberto`)
- [ ] T097 [P] [US4] Criar `fe/e2e/pagamentoParcial.spec.ts` e `fe/e2e/estorno.spec.ts` (com apoio de `fe/e2e/apoioCartao.ts` e a aprovação pelo operador da bandeira); acrescentar as telas em `fe/e2e/responsividade.spec.ts` nas larguras de desktop e celular

### Implementação da US4

- [ ] T098 [US4] Acrescentar em `fe/src/paginas/comum.ts` os tipos da API: `pagamentoMinimo`, `pagamentoParcial`, `creditoDisponivel`, `Encerrada`, tipos de lançamento, `taxaPercentual`, `estorno`, `estornoDisponivel` (com `valorADebitar`), simulação, `suspenso`, `dividaEmAberto`
- [ ] T099 [US4] Alterar `fe/src/paginas/faturas/PagarFatura.tsx` (campo de valor, mínimo, simulação, envio de `{ valor }`) e `fe/src/paginas/faturas/Fatura.tsx`/`Faturas.tsx` (lançamentos novos, parcial, encerrada, estado do estorno); estilos em `Faturas.module.css`
- [ ] T100 [US4] Alterar `fe/src/paginas/cobrancas/DetalheCobranca.tsx` e `Cobranca.tsx` (pedido com `Idempotency-Key`, confirmação, estados) e `fe/src/paginas/recebiveis/Recebiveis.tsx`
- [ ] T101 [US4] Alterar `fe/src/paginas/Inicio.tsx`/`useCarteira.ts` (aviso de dívida) e `fe/src/paginas/lancamentos.ts` (rótulos `EstornoCompra`, `DevolucaoEstorno`, `QuitacaoDivida`)
- [ ] T102 [US4] Rodar `npm test`, `npm run lint` e `npm run e2e` em `fe/`; commitar ("feat(frontend): pagamento parcial e estorno (spec 027)")

**Checkpoint**: todas as histórias completas.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [ ] T103 [P] Acrescentar em `specs/025-bandeira-externa/contracts/bandeira-api.md` a nota apontando para as operações novas da spec 027 (contracts/bandeira-api.md)
- [ ] T104 [P] Conferir `arq/` (camadas, SQL embutido, identificadores tipados `EstornoId`, `DividaId`, `PagamentoDividaId`, regras de módulos) e `bt/Arquitetura/CamadasTests.cs`, com a lista de exceções vazia
- [ ] T105 [P] Conferir que nenhum log, métrica ou span novo leva número de cartão ou dado pessoal (`it/DadosSensiveisTelemetriaTests.cs` com os fluxos de estorno e pagamento parcial)
- [ ] T106 [P] Criar `it/DesempenhoEstornoTests.cs`: aplicar o estorno de uma compra em 24x em menos de 200 ms de banco (p95, plan.md)
- [ ] T107 Executar o roteiro do [quickstart.md](quickstart.md) (§2 a §5) com `docker compose up -d --build` e registrar o resultado, incluindo o tempo para concluir um pagamento parcial e um pedido de estorno em desktop e celular (SC-006, até 1 minuto)
- [ ] T108 Rodar `dotnet test --solution src/backend/Bank.slnx`, `dotnet test --solution src/bandeira/Bandeira.slnx`, `npm test`, `npm run e2e` e `dotnet ef migrations has-pending-model-changes` em cada módulo alterado; tudo verde
- [ ] T109 Abrir o PR para `main` com `--assignee @me` e `Closes #92` na descrição, e ao finalizar marcar `[x]` na issue os itens executados

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Fase 1)**: sem dependência.
- **Foundational (Fase 2)**: depende da Fase 1 e **bloqueia todas as histórias**.
- **US1 (Fase 3)**: depende da Fase 2.
- **US2 (Fase 4)**: depende da Fase 2. Dentro dela: bandeira (T034–T044) e Contas (T045–T051) podem
  andar em paralelo; Cartões e Cobranças (T052–T082) dependem das duas. Usa o `valorLiberado ≥ 0` do
  T030 (US1) só no consumidor de `fatura-paga`; sem a US1, fazer o T030 aqui.
- **US3 (Fase 5)**: depende da US2 (avisos, reação e dívida).
- **US4 (Fase 6)**: depende da API das US1–US3.
- **Polish (Fase 7)**: depois de todas as histórias.

### Within Each User Story

- Testes escritos e falhando antes da implementação.
- Domain → Application → Infrastructure → Endpoints.
- Commit verde no fim de cada bloco marcado com "commitar".

### Parallel Opportunities

- Fase 2: T003 e T004.
- US1: T016–T024 em paralelo.
- US2: T034–T037, T045–T047 e T052–T064 em paralelo; os blocos da bandeira e de Contas entre si.
- US3: T083–T088 em paralelo.
- US4: T094–T097 em paralelo.
- T103–T106 em paralelo.

## Parallel Example: User Story 1 (testes)

```text
Task: "T016 QuitacaoFaturaTests cenários"
Task: "T019 PagarFaturaTests parcial"
Task: "T020 SimularPagamentoTests"
Task: "T021 bandeira valor zero"
Task: "T023 it/PagamentoParcialFaturaTests.cs"
```

## Parallel Example: User Story 2 (bandeira e Contas)

```text
Task: "T034 EstornoBandeiraTests"
Task: "T036 bt/Integracao/EstornosTests.cs"
Task: "T045 DividaTests"
Task: "T046 MovimentacaoContasTests dívida"
```

## Implementation Strategy

### MVP First

1. Fases 1 e 2 (modelo e migration de Cartões).
2. Fase 3 (US1): pagamento parcial pela API.
3. **Parar e validar**: quickstart §2. Pode virar um PR próprio (plan.md, "Riscos").

### Incremental Delivery

1. Fundação → US1 (pagamento parcial).
2. US2 (estorno pelo cobrador), com bandeira e Contas antes.
3. US3 (estorno pela bandeira e dívida).
4. US4 (telas), depois o polimento e o PR.
