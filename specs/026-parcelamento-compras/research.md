# Research: Parcelamento de compras e adiantamento de fatura

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md) | **Data**: 2026-12-09

Cada item registra a decisão, o motivo e as alternativas descartadas. O ponto de partida é o código
da `main` depois da spec 025 (módulo Cartões com bandeira externa).

## R1. Lançamento na aprovação, não mais no processamento diário

**Decisão**: a compra aprovada vira lançamento na fatura **na mesma transação da aprovação**, tanto à
vista quanto parcelada. Cada parcela é um lançamento na fatura da sua competência, e o total de cada
fatura é atualizado ali mesmo. O processamento diário (`ProcessarCartoesDoDia`) passa a só **liberar**
as faturas fechadas. O passo que lança compras sem lançamento continua, só para as compras aprovadas
antes do deploy (legado), e deixa de ter trabalho depois da primeira rodada.

**Motivo**: hoje a compra fica ligada à fatura e só entra no total no dia útil seguinte. A spec exige
que as parcelas apareçam nas faturas logo depois da aprovação (FR-009, FR-010) e que o adiantamento
pague "o total lançado no momento" (FR-016). Se o lançamento continuasse em D+1, uma compra de hoje
ficaria fora do total adiantado e cairia numa fatura já paga. Isso é justamente o que o FR-018 e o
SC-006 proíbem. A aprovação já acontece com o cartão bloqueado e dentro da transação de Cobranças, e
lançar ali só acrescenta `INSERT`s e um `UPDATE` de total por fatura.

**Alternativas**:

- Manter D+1 e fazer o adiantamento somar as compras ainda não lançadas: dois caminhos de total e
  uma regra de "compra pendente" na fatura paga. Descartada.
- Lançar só as parcelas 2..N na aprovação e a 1ª em D+1: dois comportamentos para a mesma compra.
  Descartada.

**Efeito colateral aceito**: uma compra à vista também aparece na fatura no mesmo dia. Isso é
compatível com o contrato e só melhora a consulta; os testes da spec 014 que esperavam o lançamento em
D+1 são ajustados.

## R2. Parcela como lançamento da fatura (sem tabela nova)

**Decisão**: `LancamentoFatura` ganha `NumeroParcela` e `QuantidadeParcelas` (1 e 1 na compra à
vista). O índice único `ux_lancamentos_fatura_compra_id` passa a ser `(compra_id, numero_parcela)`.
Não existe uma entidade `Parcela` separada: a parcela **é** o lançamento imutável.

**Motivo**: o lançamento já guarda a compra, o estabelecimento, a descrição, o valor e a fatura, e já
é imutável (Princípio IV). Uma tabela `parcelas` repetiria esses dados e precisaria de mais uma chave
estrangeira para o lançamento. O "quanto falta" (FR-013) é calculado a partir dos lançamentos da
mesma compra (R9).

**Alternativas**: tabela `parcelas_compra` com o lançamento apontando para ela. Mais uma
entidade sem regra própria. Descartada.

## R3. Cálculo das parcelas no Domain

**Decisão**: o value object `PlanoParcelamento` (Domain de Cartões) calcula, para `(valor, parcelas)`:
percentual de juros, total, valor da 1ª parcela e das demais, ou devolve o erro de validação no campo
`parcelas`. `OpcoesParcelamento.Para(valor)` lista os planos válidos de 1 a 24. As regras ficam em
constantes do Domain (não em configuração, porque a spec não pede isso):

| Constante | Valor |
| --- | --- |
| `MaximoParcelas` | 24 |
| `ParcelasSemJuros` | 12 |
| `JurosPorParcelaAcimaPercentual` | 2 |
| `ParcelaMinima` | R$ 30,00 |

Fórmulas:

- juros (%) = `max(0, n − 12) × 2`;
- total = `valor + Round(valor × juros / 100, 2, ToEven)` (arredondamento bancário, clarificação de
  2026-12-09);
- parcela base = `Truncate(total × 100 / n) / 100`;
- 1ª parcela = `total − base × (n − 1)`;
- válido se `1 ≤ n ≤ 24` e `base ≥ 30,00` (com `n = 1` sempre válido para valor > 0). Como a 1ª
  parcela ≥ base, basta testar a base.

**Motivo**: é regra de negócio pura e testável (Princípio VII). Ter uma única função para a tela
(opções) e para o pagamento garante o SC-003. O `MidpointRounding.ToEven` é explícito no código,
porque os juros de atraso (`JurosAtraso`) usam `AwayFromZero`, e a diferença tem que ficar visível
e testada.

**Testes**: um teste de unidade percorre todos os valores de R$ 0,01 a R$ 1.000,00 em todas as
quantidades de 1 a 24 (2,4 milhões de casos, só cálculo em memória), conferindo a parcela mínima, a
soma e a 1ª parcela ≥ demais (SC-001, SC-002). Os casos-limite da spec (R$ 59,99, R$ 60,00,
R$ 100,00 em 3x, R$ 360,00, R$ 450,25 em 13x, R$ 1.000,00 em 14x e R$ 10.000,00) ficam como casos
nomeados.

## R4. Várias faturas por competência: `sequencia`

**Decisão**: `Fatura` ganha `Sequencia` (smallint, começa em 1). Índices:

- único `(cartao_id, competencia, sequencia)`, que substitui `ux_faturas_cartao_competencia`;
- único parcial `(cartao_id, competencia) WHERE paga_em IS NULL`, que garante **no máximo uma fatura
  não paga por competência** (FR-019) também no banco.

`IFaturaRepositorio.ObterOuAbrirAsync` passa a ser `ObterOuAbrirNaoPagaAsync`: devolve a fatura não
paga da competência ou abre a próxima sequência. Na API do Bank a fatura continua endereçada pela
competência, com o parâmetro opcional `?sequencia=N` (padrão 1) em `GET /api/v1/faturas/{competencia}`
e `POST /api/v1/faturas/{competencia}/pagar`. A lista devolve `sequencia` em cada item.

**Motivo**: a mudança é aditiva (Princípio V). Antes desta spec só existe a sequência 1, então os
consumidores atuais continuam corretos sem enviar nada. O aviso à bandeira já usa o `faturaId`
(`Idempotency-Key` = `faturaId`), então várias faturas da mesma competência liberam limite sem
colidir.

**Alternativas**:

- Rotas por `faturaId` (`/faturas/id/{uuid}`): expõe UUID na URL do frontend e duplica as rotas.
  Descartada.
- `GET /{competencia}` devolver "a fatura relevante" (a não paga ou a última): fica ambíguo e quebra
  o link de uma fatura adiantada. Descartada.

## R5. Adiantamento no mesmo `PagarFatura`

**Decisão**: `Fatura.Pagar` aceita também a situação `Aberta` (não fechada, inclusive futura) com
`Total > 0`. O valor é o `Total` no momento, sem juros. A fatura fica com `PagaEm` preenchido e
`LiberadaEm` nulo; isso é o que caracteriza a "fatura adiantada" (`Adiantada => PagaEm != null &&
LiberadaEm == null`), sem coluna nova. Ajustes:

- `ck_faturas_pagamento_coerente`: `paga_em` deixa de exigir `liberada_em` (o adiantamento tem
  `dias_atraso = 0` e `juros = 0`);
- `Fatura.Lancar` recusa fatura paga, além de liberada;
- `Fatura.Liberar` e as consultas da rotina diária ignoram faturas pagas (`paga_em IS NULL` nos
  filtros e no índice `ix_faturas_nao_liberadas`);
- FR-016a: antes de pagar uma fatura `Aberta`, o caso de uso consulta
  `IFaturaRepositorio.ExisteVencidaAsync` (já existe, FR-016 da spec 014) e devolve o erro novo
  `fatura-vencida-pendente` (422). Fatura `Fechada` (entre o fechamento e a liberação) continua
  indisponível (`fatura-nao-disponivel`), e fatura aberta com total zero também.

O aviso à bandeira é o mesmo `cartoes.fatura-paga` v1, com `valorLiberado = Total` (FR-017). A
idempotência é a de hoje (chave única por cartão), e a chave passa a resolver `(competencia,
sequencia)`.

**Motivo**: o adiantamento é um pagamento total de fatura em outra situação. Reaproveitar o caso de
uso mantém um único caminho para o débito em Contas, a idempotência, o outbox e as métricas.

**Alternativas**: endpoint `/adiantar` separado. O cliente teria duas ações para "pagar" e a mesma
transação seria repetida. Descartada.

## R6. Concorrência: o bloqueio do cartão já serializa

**Decisão**: não há mecanismo novo. A aprovação (`PagamentosCartoes.AutorizarAsync`), o pagamento
(`PagarFatura`) e a rotina diária já bloqueiam o cartão com `SELECT ... FOR UPDATE`
(`BloquearCartao.sql`) antes de mexer em faturas. Lançamento e pagamento da mesma fatura ficam em
série: ou o lançamento vem antes (e entra no total pago), ou vem depois e encontra a fatura paga, e
`ObterOuAbrirNaoPagaAsync` abre a próxima sequência (FR-020). O índice parcial do R4 é a defesa no
banco.

**Teste**: integração com N compras parceladas e um adiantamento disparados ao mesmo tempo no
mesmo cartão. O teste confere que nenhum lançamento ficou em fatura paga e que a soma dos totais é a
soma das compras (SC-006).

## R7. Contrato público de Cartões 1.2.0 (Cobranças)

**Decisão**: mudanças no contrato interno ao processo, ajustadas no mesmo PR (Princípio V, contrato
interno):

- `PedidoAutorizacao` ganha `int Parcelas` (último parâmetro, padrão 1);
- `IPagamentosCartoes.ValidarParcelas(decimal valor, int? parcelas)` devolve `Resultado<int>` (nulo
  vira 1) com o erro no campo `parcelas`. Cobranças chama depois de carregar a cobrança e antes de
  `AutorizarAsync`, sem consultar a bandeira (FR-005);
- `DecisaoBandeira` e `PagamentoAprovadoCartao` ganham `Parcelas` e `Total` (com juros);
- `ObterAprovadoPorChaveAsync`: a repetição com a mesma chave e quantidade de parcelas diferente vira
  `idempotencia-divergente`, como a cobrança diferente hoje.

A requisição `POST /api/v1/cobrancas/{id}/pagar` ganha `parcelas` (opcional), e a resposta de
pagamento ganha `parcelas` e `total`. Ver [contracts/](contracts/).

**Motivo**: Cobranças não conhece a regra de parcelamento. Ela só repassa a quantidade e pergunta ao
contrato se ela é válida para o valor.

## R8. Bandeira: sem mudança de código

**Decisão**: o serviço `src/bandeira/` não muda. Ele já aceita `parcelas >= 1`, decide pelo `valor`
e reserva o valor pedido. O Bank envia o **total com juros** e a quantidade escolhida (FR-008).
`cartoes.compra-registrada` v1 leva `valor` = total com juros (é o valor reservado; o schema não
muda). A liberação continua por fatura paga, pelo valor das parcelas e compras dela (FR-015), e a
soma das liberações das faturas de uma compra é o total dela (SC-004). O FR-023 da spec 025 deixa de
valer, e o contrato `bandeira-api.md` da 025 ganha uma nota apontando para esta spec.

**Motivo**: o teto de 24 parcelas é regra do emissor (Bank), validada antes de chamar a bandeira. Uma
bandeira real aceitaria outras quantidades.

**Alternativas**: a bandeira validar `parcelas <= 24`. Acoplaria a regra do emissor ao serviço
externo e exigiria uma nova versão do contrato. Descartada.

## R9. Consultas: opções, "quanto falta" e faturas futuras

**Decisão**:

- **Opções** (FR-007, FR-007a): `GET /api/v1/cartoes/meu/opcoes-parcelamento?valor=300.00`, no
  módulo Cartões, exige `UsarCartaoCredito`. Cada opção traz `parcelas`, `valorPrimeiraParcela`,
  `valorDemaisParcelas`, `jurosPercentual`, `total` e `acimaDoLimiteDisponivel` (`total >` cópia do
  limite disponível do cartão; `false` se a cópia não existir). Valor inválido gera 400 no campo
  `valor`.
- **Quanto falta** (FR-013): para cada lançamento parcelado do detalhe, uma consulta agrupa os
  lançamentos da mesma compra com `numero_parcela >` o atual e separa os de fatura não paga (somam
  em `restante`) dos de fatura paga (contam em `parcelasAdiantadas`). É uma única consulta LINQ por
  fatura (`IN` nas compras da fatura), sem SQL puro.
- **Faturas futuras** (FR-014): já são linhas em `faturas` (criadas pelas parcelas). A lista ganha
  `periodo` (`passada` | `atual` | `futura`, pela competência em relação ao ciclo de hoje),
  `sequencia`, `adiantada` e `adiantamento` (`{ disponivel, motivo }`, com o motivo
  `fatura-vencida-pendente`, `sem-valor` ou `nao-aberta`), que a tela usa para desabilitar o botão (FR-016a). A
  ordem continua por competência decrescente e, dentro da competência, por sequência.

## R10. Observabilidade

**Decisão** (Princípio VI), no medidor de Cartões já existente (`MetricasCartoes`):

- `bank.cartoes.compras_parceladas` (contador), com as tags `parcelas` (1..24) e `com_juros`
  (bool);
- `bank.cartoes.faturas_pagas` (existente) ganha a tag `tipo` = `total` | `adiantamento`;
- logs estruturados de lançamento de parcelas (compra, quantidade e total; nunca o número do
  cartão) e do adiantamento recusado por fatura vencida.

O span da autorização já existe; os `INSERT`s das parcelas ficam dentro dele.

## R11. Migração de dados

**Decisão**: migration `Parcelamento` em Cartões:

- `faturas.sequencia smallint NOT NULL DEFAULT 1`; troca dos índices (R4); novo check de pagamento
  (R5); `ix_faturas_nao_liberadas` com `paga_em IS NULL`;
- `compras_cartao`: `parcelas smallint NOT NULL DEFAULT 1`, `juros_percentual numeric(5,2) NOT NULL
  DEFAULT 0`, `total numeric(18,2)` preenchido com `valor` e depois `NOT NULL`;
  `ck_compras_cartao_parcelas` (`parcelas BETWEEN 1 AND 24`, `total >= valor`);
- `autorizacoes_cartao`: `parcelas smallint NOT NULL DEFAULT 1` e `total numeric(18,2)`
  (preenchido com `valor`);
- `lancamentos_fatura`: `numero_parcela` e `quantidade_parcelas smallint NOT NULL DEFAULT 1`,
  `ck_lancamentos_fatura_parcela` (`1 <= numero_parcela <= quantidade_parcelas <= 24`) e o índice
  único `(compra_id, numero_parcela)`.

O preenchimento de `total` com o `valor` atual é um `UPDATE`. Pela constituição, SQL de produção não
pode ficar como string no C#, então o comando vai para
`Persistencia/Sql/Procedures/PreencherTotaisParcelamento.sql` e é executado pela migration, como o
`MigrarCartoesParaBandeira.sql` da 025. Os demais campos usam `DEFAULT` e dispensam preenchimento.

## R12. Frontend

**Decisão** (US5):

- `PagarCobranca`: carrega as opções ao abrir (com o valor da cobrança) e mostra um `<select>`
  "Parcelas" com "N x R$ valor", "sem juros" / "juros de X% (total R$ …)" e a marca "acima do limite
  disponível" ainda selecionável. Abaixo de R$ 60,00 a lista tem só "à vista", e o campo continua
  visível e desabilitado (o layout não muda conforme o valor). O valor escolhido vai em `parcelas`. O comprovante do pagamento com cartão
  (`ComprovanteCartao`) mostra a quantidade de parcelas e o total.
- `Faturas`: três seções (futuras, atual, passadas) pela `periodo`; a sequência aparece só quando
  for > 1 ("05/2027 · 2ª fatura").
- `Fatura`: lançamento parcelado com "parcela N de X" e "faltam R$ … (k parcelas)" ou "última
  parcela", com nota "k parcela(s) já adiantada(s)". O botão "Adiantar pagamento" aparece em fatura
  aberta ou futura com valor; fica desabilitado com o motivo quando `adiantamento.disponivel =
  false`. A confirmação avisa que compras novas vão para outra fatura da mesma competência.
- Rotas: `/faturas/:competencia` aceita `?sequencia=`.
- Desktop e mobile validados nos testes de responsividade existentes (`responsividade.spec.ts`).

## R13. Estratégia de testes

| Camada | O quê |
| --- | --- |
| Unidade (Domain) | `PlanoParcelamento` (varredura do R3, ToEven, limites), `OpcoesParcelamento`, `Fatura.Pagar` em `Aberta`, `Lancar` em paga, `Liberar` ignorando paga, situação `Adiantada` |
| Unidade (Application) | `PagamentosCartoes` lançando N parcelas nas competências certas, inclusive depois do fechamento e com fatura paga na competência; `PagarFatura` com adiantamento e FR-016a; `ListarFaturas` com períodos |
| Integração (Testcontainers + bandeira simulada) | pagamento parcelado ponta a ponta (bandeira recebe parcelas e total), recusa sem lançamento, idempotência e divergência de parcelas, opções e `acimaDoLimiteDisponivel`, adiantamento (débito, evento, nova sequência), concorrência (R6), detalhe com "quanto falta", 400 nos campos `parcelas` e `valor`, 401/403 no endpoint novo, `ProblemDetails` de `fatura-vencida-pendente` |
| Contrato | exemplos do Bank → bandeira com `parcelas > 1` (requisição de autorização) |
| Arquitetura | sem exceções novas |
| e2e (Playwright) | pagamento parcelado, faturas futuras, adiantamento e botão desabilitado com vencida, em desktop e mobile |
