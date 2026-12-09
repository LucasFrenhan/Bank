---

description: "Lista de tarefas da feature 026-parcelamento-compras"
---

# Tasks: Parcelamento de compras e adiantamento de fatura

**Input**: Design documents from `specs/026-parcelamento-compras/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII). Comportamento novo tem o teste escrito antes,
falhando primeiro. Os testes existentes da spec 014 só mudam onde o lançamento passa de D+1 para a
aprovação (R1); as demais asserções continuam.

**Organization**: uma fase por história, na ordem de prioridade da spec (que segue a ordem de
implementação do plano). Cada fase termina num commit verde.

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
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `fe/` | `src/frontend/` |
| `ex/` | `specs/025-bandeira-externa/contracts/exemplos/` |

**Convenção para migrations**: `dotnet ef migrations add Parcelamento --project
back/src/Modulos/Cartoes/Bank.Modulos.Cartoes --startup-project back/src/Bank.Api --context
CartoesDbContext --output-dir Infrastructure/Persistencia/Migrations`, classe gerada `internal`. SQL
puro só em `.sql` com cabeçalho citando a spec (`mca/Infrastructure/Persistencia/Sql/Procedures/`).
Conferir com `dotnet ef migrations has-pending-model-changes`.

**Bandeira**: `src/bandeira/` não muda (R8). O único arquivo compartilhado novo é um exemplo em `ex/`.

---

## Phase 1: Setup

**Purpose**: confirmar a base verde antes de mudar o comportamento do lançamento.

- [X] T001 Rodar `dotnet test --solution src/backend/Bank.slnx`, `dotnet test --solution src/bandeira/Bandeira.slnx` e `npm test` em `fe/` na branch `026-parcelamento-compras` e registrar que tudo está verde (base para comparar os ajustes da spec 014 na Fase 2)
- [X] T002 Mover a issue #69 para "In progress" no projeto BANK com assignee `@me` (`gh issue edit 69 --add-assignee @me` e `gh project item-edit`)

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: cálculo de parcelas no Domain, modelo e migration, e lançamento na aprovação (R1, R2,
R3, R4, R11). Tudo isso bloqueia todas as histórias.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase estar verde.

### Cálculo das parcelas: testes primeiro

- [X] T003 [P] Criar `ut/Domain/Cartoes/PlanoParcelamentoTests.cs` com os casos nomeados (R3): R$ 100,00 em 3x → 33,34 + 33,33 + 33,33; R$ 360,00 em 12x → 12 × 30,00 sem juros; R$ 1.000,00 em 14x → juros 4%, total 1.040,00, parcelas 74,36 + 13 × 74,28; R$ 450,25 em 13x → juros R$ 9,00 (ToEven de 9,005), total 459,25; ToEven explícito (juros 2,005 → 2,00 e 2,015 → 2,02); R$ 59,99 em 2x → erro de validação no campo `parcelas`; R$ 60,00 em 2x → 30,00 + 30,00; 0 e 25 parcelas → erro "Escolha de 1 a 24 parcelas."; R$ 50,00 em 2x → mensagem "Neste valor, o máximo é 1 parcela(s) de pelo menos R$ 30,00."
- [X] T004 [P] Acrescentar em `ut/Domain/Cartoes/PlanoParcelamentoTests.cs` a varredura exaustiva (R3, SC-001, SC-002): para todo valor de R$ 0,01 a R$ 1.000,00 (passo 0,01) e n de 1 a 24, quando o plano é válido, a soma das parcelas é igual a `Total`, `ValorPrimeiraParcela ≥ ValorDemaisParcelas` e nenhuma parcela fica < 30,00 com n > 1; quando é inválido, `ValorDemaisParcelas < 30,00`; a quantidade máxima válida é a mesma de `OpcoesParcelamento.Para(valor)`
- [X] T005 [P] Criar `ut/Domain/Cartoes/OpcoesParcelamentoTests.cs`: R$ 59,99 → só `[1]`; R$ 360,00 → 1..12, todas com juros 0; R$ 10.000,00 → 1..24, 13x com 2% e 24x com 24%; ordem crescente; cada opção igual a `PlanoParcelamento.Criar(valor, n)` (SC-003)
- [X] T006 [P] Criar `ut/Domain/Cartoes/CompetenciaFaturaTests.cs` com os testes de `CompetenciaFatura.Somar(meses)`: 2026-12 + 1 = 2027-01; + 23 atravessando dois anos; `Somar(0)` = a mesma

### Cálculo das parcelas: implementação

- [X] T007 [P] Criar `mca/Domain/PlanoParcelamento.cs` (`internal sealed`, value object) com as constantes `MaximoParcelas = 24`, `ParcelasSemJuros = 12`, `JurosPorParcelaAcimaPercentual = 2`, `ParcelaMinima = 30,00m`; `Criar(decimal valor, int parcelas) → Resultado<PlanoParcelamento>`; `JurosPercentual = max(0, n − 12) × 2`; `Total = Valor + Math.Round(Valor × JurosPercentual / 100, 2, MidpointRounding.ToEven)`; `ValorDemaisParcelas = Math.Truncate(Total × 100 / n) / 100`; `ValorPrimeiraParcela = Total − ValorDemaisParcelas × (n − 1)`; `ValorDaParcela(int numero)`; erros de validação no campo `parcelas` com as mensagens de [contracts/bank-api.md](contracts/bank-api.md) (o `{k}` é a maior quantidade válida)
- [X] T008 [P] Criar `mca/Domain/OpcoesParcelamento.cs` com `Para(decimal valor) → IReadOnlyList<PlanoParcelamento>` (planos válidos de 1 a 24, em ordem) e `MaximoPara(decimal valor)` usado pela mensagem do T007
- [X] T009 [P] Acrescentar `Somar(int meses)` em `mca/Domain/CompetenciaFatura.cs`

### Modelo: testes primeiro

- [X] T010 [P] Acrescentar em `ut/Domain/Cartoes/FaturaTests.cs`: `Fatura.Abrir` com `sequencia` (≥ 1); `Lancar(compra, numeroParcela, valor, agora)` soma o valor da parcela no `Total` e cria o lançamento com `NumeroParcela`/`QuantidadeParcelas`; `Lancar` recusa fatura paga, além de liberada (FR-018); `Liberar` recusa fatura paga
- [X] T011 [P] Criar `ut/Domain/Cartoes/CompraCartaoTests.cs`: `CompraCartao.De(..., PlanoParcelamento)` guarda `Parcelas`, `JurosPercentual` e `Total`; compra à vista tem `Parcelas = 1`, `JurosPercentual = 0`, `Total = Valor`

### Modelo: implementação

- [X] T012 Alterar `mca/Domain/Fatura.cs`: propriedade `Sequencia` (short, ≥ 1); `Abrir(cartao, competencia, sequencia, agora)`; `Lancar(CompraCartao compra, int numeroParcela, decimal valor, DateTimeOffset agora)` recusando fatura liberada **ou paga**; `Liberar` recusando fatura paga
- [X] T013 [P] Alterar `mca/Domain/LancamentoFatura.cs`: `NumeroParcela` e `QuantidadeParcelas` (short; "numero_parcela BETWEEN 1 AND quantidade_parcelas AND quantidade_parcelas <= 24"); `Valor` é o valor desta parcela (na compra à vista, o da compra)
- [X] T014 [P] Alterar `mca/Domain/CompraCartao.cs`: `Parcelas` (1..24), `JurosPercentual` (numeric(5,2), ≥ 0) e `Total` (numeric(18,2), ≥ `Valor`) vindos do `PlanoParcelamento`; `FaturaId` continua sendo a fatura da parcela 1
- [X] T015 [P] Alterar `mca/Domain/AutorizacaoCartao.cs`: `Parcelas` (quantidade pedida, aprovada ou recusada) e `Total` (valor enviado à bandeira)
- [X] T016 Alterar `mca/Infrastructure/Persistencia/Configuracoes/FaturaConfiguracao.cs`: coluna `sequencia smallint not null default 1`; remover `ux_faturas_cartao_competencia`; criar `ux_faturas_cartao_competencia_sequencia` único `(cartao_id, competencia, sequencia)`, `ux_faturas_nao_paga_por_competencia` único `(cartao_id, competencia) WHERE paga_em IS NULL`; `ix_faturas_nao_liberadas` com filtro `liberada_em IS NULL AND paga_em IS NULL`; `ck_faturas_sequencia` (`sequencia >= 1`); `ck_faturas_pagamento_coerente` aceitando `paga_em` com `liberada_em` **ou** com `dias_atraso = 0 AND juros = 0`
- [X] T017 [P] Alterar `mca/Infrastructure/Persistencia/Configuracoes/CompraCartaoConfiguracao.cs`: `parcelas smallint not null default 1`, `juros_percentual numeric(5,2) not null default 0`, `total numeric(18,2) not null`, `ck_compras_cartao_parcelas` (`parcelas BETWEEN 1 AND 24 AND total >= valor AND juros_percentual >= 0`)
- [X] T018 [P] Alterar `mca/Infrastructure/Persistencia/Configuracoes/AutorizacaoCartaoConfiguracao.cs`: `parcelas smallint not null default 1` e `total numeric(18,2) not null`
- [X] T019 [P] Alterar `mca/Infrastructure/Persistencia/Configuracoes/LancamentoFaturaConfiguracao.cs`: `numero_parcela` e `quantidade_parcelas smallint not null default 1`; remover `ux_lancamentos_fatura_compra_id`; criar `ux_lancamentos_fatura_compra_parcela` único `(compra_id, numero_parcela)` e `ck_lancamentos_fatura_parcela` (`numero_parcela BETWEEN 1 AND quantidade_parcelas AND quantidade_parcelas <= 24`)
- [X] T020 Criar `mca/Infrastructure/Persistencia/Sql/Procedures/PreencherTotaisParcelamento.sql` (cabeçalho citando a spec 026, R11): `UPDATE cartoes.compras_cartao SET total = valor WHERE total IS NULL` e o mesmo em `cartoes.autorizacoes_cartao`; registrar como recurso embutido, como o `MigrarCartoesParaBandeira.sql`
- [X] T021 Gerar a migration `Parcelamento` (convenção acima) e editá-la para criar `total` nulo, executar o `PreencherTotaisParcelamento.sql` e só então tornar `total` `NOT NULL`; conferir com `has-pending-model-changes` em `mca/Infrastructure/Persistencia/Migrations/`
- [X] T022 Acrescentar em `it/MigracaoBancoTests.cs` (base anterior montada com `it/Migracao/MigracoesDeTeste.cs`) o caso: base com compra, autorização e lançamento anteriores à migration → depois dela `total = valor`, `parcelas = 1`, `numero_parcela = quantidade_parcelas = 1` e `sequencia = 1`
- [X] T023 Acrescentar em `it/FaturasTests.cs` os testes de restrição do banco: uma segunda fatura não paga na mesma competência viola `ux_faturas_nao_paga_por_competencia`; duas faturas da mesma competência com uma paga são aceitas; `(compra_id, numero_parcela)` repetido é rejeitado

### Lançamento na aprovação (R1): testes primeiro

- [X] T024 [P] Acrescentar em `ut/Application/Cartoes/PagamentosCartoesTests.cs`: compra à vista aprovada já cria o lançamento e atualiza o `Total` da fatura na mesma unidade de trabalho; compra recusada não lança nada (FR-011); competência com fatura paga abre a sequência seguinte (FR-018; depende do adiantamento, coberto no T057); compra depois do fechamento cai na competência seguinte
- [X] T025 [P] Ajustar `ut/Application/Cartoes/ProcessarCartoesDoDiaTests.cs`: a rotina só libera faturas fechadas não pagas e lança apenas compras legadas sem lançamento; fatura paga (adiantada) não é liberada (depende do adiantamento, coberto no T058); os casos que esperavam o lançamento em D+1 passam a esperar o lançamento já feito na aprovação
- [X] T026 [P] Ajustar em `it/FaturasTests.cs` e `it/PagamentoCobrancaTests.cs` os cenários da spec 014 que esperavam `comprasALancar > 0` ou o lançamento em D+1: a compra aparece na fatura no mesmo dia e `comprasALancar` fica 0

### Lançamento na aprovação (R1): implementação

- [X] T027 Alterar `mca/Application/Abstracoes/IFaturaRepositorio.cs` e `mca/Infrastructure/Persistencia/FaturaRepositorio.cs`: `ObterOuAbrirAsync` vira `ObterOuAbrirNaoPagaAsync(cartaoId, competencia, agora)` (devolve a fatura não paga da competência ou abre `max(sequencia) + 1`); as consultas da rotina filtram `paga_em IS NULL`
- [X] T028 Alterar `mca/Application/Cartoes/PagamentosCartoes.cs`: na aprovação, para cada parcela `n` do plano (à vista = 1), `ObterOuAbrirNaoPagaAsync(CompetenciaFatura.De(dataCompra).Somar(n − 1))` e `fatura.Lancar(compra, n, plano.ValorDaParcela(n), agora)`, tudo com o cartão já bloqueado (`BloquearCartao.sql`, R6); `CompraCartao.FaturaId` = fatura da parcela 1
- [X] T029 Alterar `mca/Application/Processamento/ProcessarCartoesDoDia.cs`: só liberar faturas fechadas não pagas; manter o passo de lançar compras sem lançamento (legado) chamando `Lancar(compra, 1, compra.Valor, agora)`
- [X] T030 Rodar a suíte completa do backend; corrigir regressões e commitar ("feat(cartoes): cálculo de parcelas e lançamento na aprovação (spec 026)")

**Checkpoint**: cálculo pronto, modelo migrado e compra à vista lançada na aprovação; tudo verde.

---

## Phase 3: User Story 1 - Pagar uma cobrança parcelada (Priority: P1) 🎯 MVP

**Goal**: o cliente paga uma cobrança em 1 a 24 parcelas; a bandeira recebe o total com juros e a
quantidade; as N parcelas são lançadas nas faturas das competências seguintes.

**Independent Test**: pagar uma cobrança de R$ 300,00 em 3x pela API e conferir a resposta
(`parcelas = 3`, `total = 300.00`), a bandeira simulada recebendo `parcelas = 3` e três faturas com
100,00 cada; R$ 1.000,00 em 14x envia `valor = 1040.00`.

### Testes da US1

- [X] T031 [P] [US1] Criar `ex/autorizar.aprovada-parcelada.json` no formato de `ex/autorizar.aprovada.json` (requisição com `valor = 1040.00`, `parcelas = 14`, resposta aprovada) e conferir que `ClienteBandeiraTests` (`ut/Infrastructure/Cartoes/ClienteBandeiraTests.cs`) e `ExemplosContratoTests` (`src/bandeira/tests/Bandeira.Tests/Contrato/ExemplosContratoTests.cs`) passam com ele sem mudar código da bandeira
- [X] T032 [P] [US1] Acrescentar em `ut/Application/Cartoes/PagamentosCartoesTests.cs`: `ValidarParcelas(valor, null)` → 1; `ValidarParcelas(50, 2)` → erro no campo `parcelas`; `AutorizarAsync` com 3 parcelas pede à bandeira `Total` e `Parcelas = 3` e lança 3 parcelas em 3 competências consecutivas; 14x pede 1.040,00; a decisão devolve `Parcelas` e `Total`; `Parcelas` inválido lança `ArgumentException`; repetição com a mesma chave e outra quantidade → divergência
- [X] T033 [P] [US1] Acrescentar em `ut/Application/Cobrancas/PagarCobrancaTests.cs`: `parcelas` repassado ao `PedidoAutorizacao`; erro de `ValidarParcelas` acumulado com os erros de dados do cartão no mesmo 400, sem chamar `AutorizarAsync` (FR-005); repetição com `parcelas` diferente → `idempotencia-divergente`
- [X] T034 [P] [US1] Criar `it/PagamentoParceladoTests.cs`: R$ 300,00 em 3x (resposta `parcelas`/`total`, três faturas com 100,00, bandeira simulada recebe `parcelas = 3`); R$ 1.000,00 em 14x (bandeira recebe 1.040,00; `cartoes.compra-registrada` com `valor = 1040.00`); R$ 50,00 em 2x → 400 `parcelas` sem chamada à bandeira; recusa da bandeira → nenhum lançamento (US1 cenário 5); bandeira aprova e a transação do banco falha (falha injetada ao salvar, como nos testes de atomicidade existentes) → nenhuma autorização aprovada, compra ou parcela gravada e a reserva devolvida pela regra da spec 025 (FR-011, FR-007 da 025); repetição idempotente sem novas parcelas e com `parcelas` diferente → 409 `idempotencia-divergente`; sem `parcelas` → à vista; R$ 450,25 em 13x → total 459,25; `GET /api/v1/cartoes/meu` com `limiteDisponivel` 300,00 menor depois que a bandeira simulada processa a confirmação (teste independente da US1)
- [X] T035 [P] [US1] Criar `it/DesempenhoParcelamentoTests.cs` (meta do plano): 50 aprovações em 24x num cartão de teste, medindo só o tempo da unidade de trabalho da aprovação (cronômetro em volta do `SalvarAsync`, sem HTTP nem bandeira); p95 abaixo de 100 ms localmente e de 250 ms no CI (variável `CI` definida), para não oscilar com a máquina
- [X] T036 [P] [US1] Conferir `it/ContratoHttpCobrancasTests.cs` contra `it/Contratos/openapi-cobrancas.main.json`: só acréscimos (`parcelas` opcional na requisição; `parcelas` e `total` na resposta)

### Implementação da US1

- [X] T037 [US1] Alterar `mcac/IPagamentosCartoes.cs` para o contrato 1.2.0 ([contracts/contrato-publico-cartoes.md](contracts/contrato-publico-cartoes.md)): `PedidoAutorizacao.Parcelas = 1` (último parâmetro), `ValidarParcelas(decimal valor, int? parcelas) → Resultado<int>`, `DecisaoBandeira` e `PagamentoAprovadoCartao` com `int Parcelas` e `decimal Total`, `PagamentoAprovadoCartao.Parcelas` para Cobranças comparar a quantidade na repetição
- [X] T038 [US1] Implementar em `mca/Application/Cartoes/PagamentosCartoes.cs`: `ValidarParcelas` via `PlanoParcelamento.Criar`; `AutorizarAsync` calcula o plano, envia `Total` e `Parcelas` ao cliente da bandeira, grava `Parcelas`/`Total` na autorização e na compra, e o evento `cartoes.compra-registrada` com `valor = Total`; `ObterAprovadoPorChaveAsync` sinaliza divergência de parcelas
- [X] T039 [US1] Remover o `Parcelas: 1` fixo de `mca/Application/Cartoes/PagamentosCartoes.cs` (hoje na montagem do `PedidoAutorizacaoBandeira`) em favor de `plano.Parcelas`, e acrescentar em `ut/Infrastructure/Cartoes/ClienteBandeiraTests.cs` um caso com `parcelas > 1` no corpo enviado (o `ClienteBandeira` já repassa `pedido.Parcelas`; o FR-023 da 025 deixa de valer)
- [X] T040 [US1] Alterar `mco/Application/Cobrancas/PagarCobranca.cs`: receber `int? parcelas`, chamar `ValidarParcelas(cobranca.Valor, parcelas)` depois de carregar a cobrança e acumular o erro com os do cartão; passar `Parcelas` no `PedidoAutorizacao`; responder `idempotencia-divergente` quando a quantidade não bater com a aprovada; devolver `Parcelas` e `Total`
- [X] T041 [US1] Alterar `mco/Endpoints/CobrancasEndpoints.cs`: `PagarCobrancaRequisicao.Parcelas` (int?, opcional) e `parcelas`/`total` na resposta do pagamento com cartão
- [X] T042 [US1] Acrescentar em `mca/Application/Observabilidade/MetricasCartoes.cs` o contador `bank.cartoes.compras_parceladas` (tags `parcelas` 1..24 e `com_juros`) e o log estruturado do lançamento das parcelas (compra, quantidade, total; nunca o número do cartão) em `PagamentosCartoes` (R10), com teste em `ut/Application/Cartoes/PagamentosCartoesTests.cs`
- [X] T043 [US1] Rodar backend e bandeira; commitar ("feat(cartoes): pagamento de cobrança parcelado (spec 026)")

**Checkpoint**: US1 completa e testável sozinha pela API.

---

## Phase 4: User Story 2 - Ver as opções de parcelamento antes de pagar (Priority: P1)

**Goal**: `GET /api/v1/cartoes/meu/opcoes-parcelamento?valor=` lista as opções válidas com a marca
`acimaDoLimiteDisponivel` (FR-007, FR-007a).

**Independent Test**: consultar as opções para R$ 59,99, R$ 360,00, R$ 10.000,00 e R$ 1.000,00 com
limite disponível de R$ 1.100,00 e comparar com a tabela do [quickstart.md](quickstart.md) §2.

### Testes da US2

- [X] T044 [P] [US2] Criar `ut/Application/Cartoes/ConsultarOpcoesParcelamentoTests.cs`: opções iguais a `OpcoesParcelamento.Para`; `acimaDoLimiteDisponivel = Total > limiteDisponivel` (R$ 1.000,00 com 1.100,00 → 1x–17x `false`, 18x–24x `true`); sem cópia do limite → `limiteDisponivel = null` e todas `false`; cartão inexistente → `cartao-nao-encontrado`
- [X] T045 [P] [US2] Criar `it/OpcoesParcelamentoTests.cs`: 200 com o formato de [contracts/bank-api.md](contracts/bank-api.md); 400 no campo `valor` (ausente, ≤ 0, mais de 2 casas); 401 sem sessão; 403 sem `UsarCartaoCredito`; 404 `cartao-nao-encontrado`; a opção escolhida paga pela US1 lança exatamente os valores mostrados (SC-003)
- [X] T046 [P] [US2] Acrescentar `/api/v1/cartoes/meu/opcoes-parcelamento` em `Caminhos` e os esquemas de resposta das opções em `Esquemas` de `it/ContratoHttpCartoesTests.cs`, e o recorte correspondente em `it/Contratos/openapi-cartoes.main.json`, para que a rota nova fique protegida contra quebra; o resto continua só com acréscimos

### Implementação da US2

- [X] T047 [US2] Criar `mca/Application/Cartoes/ConsultarOpcoesParcelamento.cs` (lê o cartão do usuário e a cópia do limite disponível; monta as opções com `OpcoesParcelamento.Para`) e registrá-lo na injeção de dependência do módulo
- [X] T048 [US2] Acrescentar em `mca/Endpoints/CartoesEndpoints.cs` a rota `GET /meu/opcoes-parcelamento` com `valor` (validação por campo → `ProblemDetails` 400), exigindo `UsarCartaoCredito`, e os records de resposta (`valor`, `moeda`, `limiteDisponivel`, `opcoes[]` com `parcelas`, `valorPrimeiraParcela`, `valorDemaisParcelas`, `jurosPercentual`, `total`, `acimaDoLimiteDisponivel`)
- [X] T049 [US2] Rodar a suíte; commitar ("feat(cartoes): opções de parcelamento (spec 026)")

**Checkpoint**: US1 e US2 completas; o MVP da API está pronto.

---

## Phase 5: User Story 3 - Ver as parcelas na fatura e quanto falta (Priority: P2)

**Goal**: a lista mostra faturas passadas, atual e futuras com `sequencia`; o detalhe mostra
"parcela N de X" e o "quanto falta" (FR-013, FR-014).

**Independent Test**: depois de uma compra de R$ 300,00 em 3x, listar as faturas (duas `futura`) e
abrir a da parcela 1 (`parcela = {1, 3}`, `restante = {200.00, 2, 0}`) e a da parcela 3 (última,
`restante.parcelas = 0`).

### Testes da US3

- [X] T050 [P] [US3] Criar `ut/Application/Cartoes/ConsultarFaturasTests.cs` com o cálculo de `periodo` (`passada`/`atual`/`futura` pela competência do ciclo de hoje, inclusive depois do fechamento) e a ordenação (competência e sequência decrescentes)
- [X] T051 [P] [US3] Acrescentar em `it/FaturasTests.cs`: lista com faturas futuras e `periodo`/`sequencia`; detalhe com `parcela` e `restante` na compra parcelada e `null` na à vista (US3 cenários 1–4); `?sequencia=2` inexistente → 404 `fatura-nao-encontrada`; competência futura sem fatura → 404; sem `sequencia` → a de sequência 1

### Implementação da US3

- [X] T052 [US3] Alterar `mca/Application/Abstracoes/IFaturaConsultas.cs` e `mca/Infrastructure/Persistencia/FaturaConsultas.cs`: obter por `(competencia, sequencia)`; listar com `sequencia`; para os lançamentos parcelados da fatura, uma consulta LINQ única (`IN` nas compras) que soma as parcelas seguintes de fatura não paga (`restante.valor`/`parcelas`) e conta as de fatura paga (`parcelasAdiantadas`) (R9)
- [X] T053 [US3] Alterar `mca/Application/Faturas/ConsultarFaturas.cs`: `periodo`, `sequencia`, `parcela` e `restante` nos modelos de leitura
- [X] T054 [US3] Alterar `mca/Endpoints/FaturasEndpoints.cs`: `?sequencia=` opcional (padrão 1) em `GET /{competencia}`; campos novos em `FaturaResposta` e `FaturaDetalhadaResposta` e nos lançamentos (`parcela`, `restante`)
- [X] T055 [US3] Rodar a suíte; commitar ("feat(cartoes): parcelas e faturas futuras na consulta (spec 026)")

**Checkpoint**: US3 completa; a fatura mostra as parcelas e o que falta.

---

## Phase 6: User Story 4 - Adiantar o pagamento da fatura para liberar limite (Priority: P2)

**Goal**: pagar uma fatura aberta ou futura com valor, sem juros, liberando o limite na bandeira;
recusar com `fatura-vencida-pendente` quando houver vencida (FR-016, FR-016a, FR-017–FR-020).

**Independent Test**: adiantar a fatura futura da parcela 3 de uma compra em 3x, conferir o débito,
`situacao = "Paga"`, `adiantada = true`, o aviso `cartoes.fatura-paga` e que uma compra nova naquela
competência vai para a `sequencia = 2`.

### Testes da US4

- [X] T056 [P] [US4] Acrescentar em `ut/Domain/Cartoes/FaturaTests.cs`: `Pagar` em `Aberta` com `Total > 0` e sem vencida → paga sem juros, `Adiantada = true`; total zero → `fatura-nao-disponivel`; `Fechada` não liberada → `fatura-nao-disponivel`; com vencida → `fatura-vencida-pendente`; `PodeAdiantar` devolve `{ disponivel, motivo }` (`fatura-vencida-pendente`, `sem-valor`, `nao-aberta`); fatura adiantada não vence nem gera juros
- [X] T057 [P] [US4] Acrescentar em `ut/Application/Cartoes/PagarFaturaTests.cs`: adiantamento debita o total em Contas e grava `cartoes.fatura-paga` com `valorLiberado = Total` (FR-017); consulta `ExisteVencidaAsync` antes de pagar `Aberta` e devolve `fatura-vencida-pendente` sem débito nem evento; repetição com a mesma chave devolve o mesmo resultado; `?sequencia` resolvido
- [X] T058 [P] [US4] Acrescentar em `ut/Application/Cartoes/ProcessarCartoesDoDiaTests.cs`: a rotina não libera nem marca vencida uma fatura adiantada e não grava `cartoes.fatura-vencida` para ela (US4 cenário 3); na mesma competência, a fatura de `sequencia = 2` é liberada no fechamento, vence, calcula juros de atraso e grava `cartoes.fatura-vencida` com o próprio `faturaId`, independente da adiantada (FR-018, FR-019)
- [X] T059 [P] [US4] Criar `it/AdiantamentoFaturaTests.cs`: US4 cenários 1, 2, 4, 5, 7, 8 e 9; `ProblemDetails` 422 `fatura-vencida-pendente` com título e detalhe de [contracts/bank-api.md](contracts/bank-api.md); bandeira fora do ar → pagamento conclui e o aviso sai pelo outbox depois (cenário 6); `adiantamento.disponivel = false` com o motivo na lista; detalhe da parcela 1 com `restante = {100.00, 1, 1}` depois de adiantar a parcela 3 (US3 cenário 5); adiantamento sem saldo na carteira → 422 `saldo-insuficiente` (`ProblemDetails`), sem débito, sem evento e fatura continua aberta; `GET /api/v1/cartoes/meu` com `limiteDisponivel` aumentado exatamente no valor pago depois que a bandeira simulada processa o aviso (SC-005); a fatura de `sequencia = 2` passa por liberação, vencimento com juros e pagamento pela rotina e pela API como qualquer fatura (FR-019)
- [X] T060 [P] [US4] Criar `it/ConcorrenciaAdiantamentoTests.cs` (R6, SC-006): N compras parceladas e um adiantamento simultâneos no mesmo cartão → nenhum lançamento em fatura paga, no máximo uma fatura não paga por competência e soma dos totais das faturas = soma dos totais das compras
- [X] T061 [P] [US4] Acrescentar em `it/AvisosBandeiraTests.cs`: a soma das liberações enviadas à bandeira pelas faturas de uma compra parcelada (incluindo uma adiantada e uma de sequência 2) é igual ao total da compra (SC-004, SC-005)
  - Feito em duas partes: a soma das liberações com fatura de sequência 2 e adiantada ficou em
    `it/AdiantamentoFaturaTests.cs` (precisa do relógio ajustável; os avisos são entregues pelo mesmo serviço
    que o Worker usa), e o adiantamento até a bandeira pelo Worker real em `it/AdiantamentoBandeiraWorkerTests.cs`,
    na mesma coleção de `it/AvisosBandeiraTests.cs` para não rodarem em paralelo (a carga abria o circuito da
    bandeira no teste de falha forçada)

### Implementação da US4

- [X] T062 [US4] Acrescentar `FaturaVencidaPendente` (`fatura-vencida-pendente`) em `mca/Domain/ErrosFatura.cs` e mapear para 422 com título "Fatura vencida pendente" e detalhe "Pague a fatura vencida antes de adiantar outra fatura." em `mca/Endpoints/ProblemasCartoes.cs`
- [X] T063 [US4] Alterar `mca/Domain/Fatura.cs`: `Pagar(hoje, taxa, chave, agora, existeVencida)` aceitando `Aberta` com `Total > 0` e `!existeVencida` (sem juros, `DiasAtraso = 0`); propriedade `Adiantada` (`PagaEm != null && LiberadaEm == null`); `PodeAdiantar(hoje, existeVencida)`
- [X] T064 [US4] Alterar `mca/Application/Faturas/PagarFatura.cs`: resolver `(competencia, sequencia)`; consultar `ExisteVencidaAsync` antes de pagar fatura `Aberta`; manter débito em Contas, outbox `cartoes.fatura-paga` e idempotência; log estruturado do adiantamento recusado por vencida
- [X] T065 [US4] Acrescentar a tag `tipo` (`total` | `adiantamento`) em `bank.faturas.pagamentos` (nome real da métrica) em `mca/Application/Observabilidade/MetricasCartoes.cs`, com teste em `ut/Application/Cartoes/PagarFaturaTests.cs`
- [X] T066 [US4] Acrescentar `adiantada` e `adiantamento` (`{ disponivel, motivo }`) nos modelos de `mca/Application/Faturas/ConsultarFaturas.cs` e nas respostas de `mca/Endpoints/FaturasEndpoints.cs`; `?sequencia=` opcional em `POST /{competencia}/pagar`
- [X] T067 [US4] Rodar backend e bandeira; conferir `it/ContratoHttpCartoesTests.cs` (só acréscimos); commitar ("feat(cartoes): adiantamento de fatura (spec 026)")

**Checkpoint**: API da spec completa (US1–US4).

---

## Phase 7: User Story 5 - Telas de parcelamento e adiantamento (Priority: P3)

**Goal**: escolher parcelas no pagamento, ver faturas por período, parcelas e "quanto falta", e
adiantar uma fatura, em desktop e mobile (FR-023, SC-007).

**Independent Test**: no navegador, pagar uma cobrança em 3x escolhendo na lista, ver as faturas
futuras, abrir a fatura com "parcela 1 de 3" e adiantar a fatura futura.

### Testes da US5

- [X] T068 [P] [US5] Acrescentar em `fe/src/paginas/cobrancas/PagarCobranca.test.tsx`: a lista "Parcelas" carrega as opções com o valor da cobrança; textos "3x de R$ 100,00 sem juros" e "14x de … juros de 4% (total R$ 1.040,00)"; opção acima do limite marcada e selecionável; abaixo de R$ 60,00 só "à vista" com o campo visível e desabilitado; `parcelas` enviado no pagamento; erro 400 no campo `parcelas` exibido no campo
- [X] T069 [P] [US5] Acrescentar em `fe/src/paginas/faturas/Faturas.test.tsx`: seções futuras, atual e passadas por `periodo`; "05/2027 · 2ª fatura" só quando `sequencia > 1`; no detalhe, "parcela N de X", "faltam R$ … (k parcelas)", "última parcela" e "k parcela(s) já adiantada(s)"; botão "Adiantar pagamento" em fatura aberta ou futura com valor, com confirmação avisando que compras novas vão para outra fatura; botão desabilitado com o motivo quando `adiantamento.disponivel = false`
- [X] T070 [P] [US5] Criar `fe/e2e/parcelamento.spec.ts` (com apoio de `fe/e2e/apoioCartao.ts`): pagamento parcelado em 3x, faturas futuras na lista, detalhe com a parcela e adiantamento da fatura futura; adiantamento desabilitado com fatura vencida
- [X] T071 [P] [US5] Acrescentar em `fe/e2e/responsividade.spec.ts` as telas de pagamento com parcelas e de fatura com parcelas e adiantamento nas larguras de desktop e mobile

### Implementação da US5

- [X] T072 [US5] Acrescentar em `fe/src/paginas/comum.ts` os tipos da API: opções de parcelamento, `parcelas`/`total` no pagamento com cartão, `sequencia`, `periodo`, `adiantada`, `adiantamento`, `parcela` e `restante`
- [X] T073 [US5] Alterar `fe/src/paginas/cobrancas/PagarCobranca.tsx`: carregar as opções ao abrir e mostrar o `<select>` "Parcelas" (R12), enviando `parcelas`; mostrar `parcelas`/`total` em `fe/src/paginas/cobrancas/ComprovanteCartao.tsx` (R12), com teste em `fe/src/paginas/cobrancas/PagarCobranca.test.tsx`
- [X] T074 [US5] Alterar `fe/src/paginas/faturas/Faturas.tsx` (seções por `periodo`, sequência > 1 no rótulo, link com `?sequencia=`) e `fe/src/paginas/faturas/Fatura.tsx` (parcela, "faltam", adiantadas; leitura de `?sequencia=` na rota `/faturas/:competencia`)
- [X] T075 [US5] Alterar `fe/src/paginas/faturas/PagarFatura.tsx` para o adiantamento: botão "Adiantar pagamento", confirmação, desabilitado com o motivo (FR-016a), envio com `?sequencia=` e tratamento de `fatura-vencida-pendente`; estilos em `fe/src/paginas/faturas/Faturas.module.css`
- [X] T076 [US5] Rodar `npm test`, `npm run lint` e `npm run e2e` em `fe/`; commitar ("feat(frontend): parcelamento e adiantamento de fatura (spec 026)")

**Checkpoint**: todas as histórias completas.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T077 [P] Acrescentar em `specs/025-bandeira-externa/contracts/bandeira-api.md` a nota de que o FR-023 da spec 025 (sempre 1 parcela) foi substituído pela spec 026 (R8)
- [X] T078 [P] Conferir `arq/` (camadas, SQL embutido, identificadores tipados e regras de módulos) com a lista de exceções vazia (SC-008)
- [X] T079 [P] Conferir que nenhum log, métrica ou span novo leva número de cartão (testes de `it/DadosSensiveisTelemetriaTests.cs` verdes com os fluxos de parcelamento e adiantamento)
- [X] T080 Executar o roteiro do [quickstart.md](quickstart.md) (§2 a §6) com `docker compose up -d --build` e registrar o resultado, incluindo o tempo para escolher as parcelas e concluir um pagamento parcelado em desktop e celular (SC-007, até 1 minuto)
- [X] T081 Rodar `dotnet test --solution src/backend/Bank.slnx`, `dotnet test --solution src/bandeira/Bandeira.slnx`, `npm test` e `npm run e2e`, e `dotnet ef migrations has-pending-model-changes`; tudo verde
- [ ] T082 Abrir o PR para `main` com `--assignee @me` e `Closes #69` na descrição, e ao finalizar marcar `[x]` na issue os itens executados

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Fase 1)**: sem dependência.
- **Foundational (Fase 2)**: depende da Fase 1 e **bloqueia todas as histórias**. Dentro dela:
  cálculo (T003–T009) → modelo (T010–T023) → lançamento na aprovação (T024–T030).
- **US1 (Fase 3)**: depende da Fase 2.
- **US2 (Fase 4)**: depende da Fase 2; o teste SC-003 do T045 usa o pagamento da US1.
- **US3 (Fase 5)**: depende da Fase 2; os dados de teste usam compras parceladas (US1).
- **US4 (Fase 6)**: depende da Fase 2 e da US1 (compras parceladas); o T059 usa o `restante` da US3.
- **US5 (Fase 7)**: depende da API das US1–US4.
- **Polish (Fase 8)**: depois de todas as histórias.

### Within Each User Story

- Testes escritos e falhando antes da implementação.
- Domain → Application → Infrastructure → Endpoints.
- Commit verde no fim de cada fase.

### Parallel Opportunities

- Fase 2: T003–T006 em paralelo; T007–T009 em paralelo; T013–T015 e T017–T019 em paralelo; T024–T026
  em paralelo.
- Em cada história, todos os testes marcados [P] podem ser escritos em paralelo.
- Depois da US1, US2 e US3 podem andar em paralelo (arquivos diferentes: `CartoesEndpoints.cs` e
  `ConsultarOpcoesParcelamento.cs` × `FaturaConsultas.cs`, `ConsultarFaturas.cs` e
  `FaturasEndpoints.cs`).
- T077–T079 em paralelo.

## Parallel Example: Phase 2 (cálculo)

```text
Task: "T003 PlanoParcelamentoTests casos nomeados"
Task: "T005 OpcoesParcelamentoTests"
Task: "T006 CompetenciaFatura.Somar"
```

## Parallel Example: User Story 1 (testes)

```text
Task: "T031 exemplo autorizar.aprovada-parcelada.json"
Task: "T032 PagamentosCartoesTests (parcelas)"
Task: "T033 PagarCobrancaTests (parcelas)"
Task: "T034 it/PagamentoParceladoTests.cs"
Task: "T035 it/DesempenhoParcelamentoTests.cs"
```

## Parallel Example: User Story 4 (testes)

```text
Task: "T056 FaturaTests adiantamento"
Task: "T057 PagarFaturaTests adiantamento"
Task: "T059 it/AdiantamentoFaturaTests.cs"
Task: "T060 it/ConcorrenciaAdiantamentoTests.cs"
```

## Implementation Strategy

### MVP First

1. Fases 1 e 2 (cálculo, migration, lançamento na aprovação).
2. Fase 3 (US1): pagamento parcelado pela API.
3. **Parar e validar**: quickstart §3, passos 1–3 e 6–8.
4. Fase 4 (US2) completa o MVP da API: opções antes de pagar.

### Incremental Delivery

1. Fundação → US1 → US2 (pagar parcelado sabendo as opções).
2. US3 (ver parcelas e faturas futuras).
3. US4 (adiantamento).
4. US5 (telas), depois o polimento e o PR.
