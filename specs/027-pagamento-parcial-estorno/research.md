# Research: Pagamento parcial de fatura e estorno de compra

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md) | **Data**: 2026-12-11

Ponto de partida: código da `main` depois da spec 026.

## R1. Pagamento parcial no `PagarFatura` existente

**Decisão**: `POST /faturas/{competencia}/pagar` ganha um corpo opcional `{ "valor" }`. Sem corpo ou
sem valor, paga o total. `Fatura.Pagar` recebe o valor e valida a faixa; na fatura aberta
(adiantamento) só o total é aceito. A fatura fica `Paga`, com `parcial` derivado de
`valor_pago < total + juros`.

**Motivo**: um só caminho para débito, idempotência, outbox e métricas. Manter `Paga` preserva os
consumidores e as consultas por `paga_em` (índices, inadimplência, "quanto falta").

**Alternativas**: rota nova (duplica a transação); situação `PagaParcialmente` (quebra quem compara
`situacao`).

**Idempotência**: a mesma chave com valor diferente do pago devolve `idempotencia-divergente`.

## R2. Juros e principal

**Decisão**: a fatura guarda `debitos`, `creditos` e `juros_lancados`, e
`total = max(0, debitos − creditos)`. O value object `QuitacaoFatura` (Domain) calcula:

- `jurosNoTotal = max(0, juros_lancados − creditos)` (o crédito quita primeiro os juros, FR-016);
- `jurosDevidos = jurosNoTotal + juros de atraso`;
- `aPagar = total + juros de atraso`; `minimo = teto ao centavo (aPagar × 30%)`;
- `jurosQuitados = min(pago, jurosDevidos)`; `valorLiberado = pago − jurosQuitados`;
- `restante = aPagar − pago`; `jurosNoRestante = jurosDevidos − jurosQuitados`.

O restante vira o lançamento `SaldoAnterior` (com `valor_juros = jurosNoRestante`) e o
`JurosSaldoAnterior` (`Round(restante × taxa, 2, ToEven)`, com a taxa). Juros de R$ 0,00 não geram
lançamento. O destino é a fatura não paga da competência `max(seguinte, ciclo de hoje)`, que está
sempre aberta (FR-004).

**Motivo**: sem `valor_juros` no saldo anterior, juros não pagos liberariam limite que nunca foi
reservado.

**Simulação**: `GET /faturas/{competencia}/simulacao-pagamento?valor=` usa o mesmo value object, para
a tela não recalcular o arredondamento bancário em JavaScript.

## R3. Estorno e crédito como lançamentos da fatura

**Decisão**: `lancamentos_fatura` ganha `tipo` (`Compra`, `SaldoAnterior`, `JurosSaldoAnterior`,
`Estorno`, `CreditoEstorno`, `CreditoTransferido`). Na aprovação, com o cartão bloqueado, para cada
lançamento `Compra` da compra:

- fatura aberta e não paga → `Estorno` negativo na mesma fatura (reduz `debitos`);
- senão → `CreditoEstorno` negativo na fatura não paga do ciclo de hoje (aumenta `creditos`).

**Apuração** (na liberação pela rotina diária e no adiantamento): se `creditos > debitos`, a sobra
sai por um `CreditoTransferido` positivo e entra como `CreditoEstorno` negativo na fatura seguinte.
Os créditos são usados do mais antigo para o mais novo, então a sobra mantém a compra de origem.
O `CreditoTransferido` soma em `debitos`, o `Estorno` subtrai de `debitos` e o `CreditoEstorno` soma
(em valor absoluto) em `creditos`. Depois da apuração, a soma dos lançamentos é o total.

**Fatura zerada**: ganha `encerrada_em` e a situação `Encerrada`. Não é liberada, não vence e sai das
consultas da rotina, que hoje só libera total > 0 e a reprocessaria todo dia.

**Motivo**: os lançamentos já são imutáveis por trigger (Princípio IV). Uma tabela à parte de créditos
exigiria compor a fatura de duas fontes.

**Nota**: "fecha", para a apuração, é quando a rotina libera a fatura, no primeiro dia útil depois do
fechamento. Entre os dois momentos ela já não aceita estorno nem crédito.

## R4. Liberação de limite (FR-018a)

**Decisão**: operação nova na bandeira, `POST /v1/cartoes/{id}/liberacoes`, idempotente por
`liberacaoId` e com a mesma recusa `liberacao-acima-do-utilizado`. O Bank a chama por um evento novo
do outbox, `cartoes.limite-liberado` v1:

| Origem | `liberacaoId` | Valor |
| --- | --- | --- |
| abatimento (R3) | id do estorno | soma dos abatimentos |
| crédito usado na apuração | id da fatura | crédito usado − parte que quitou juros |

Valor zero não gera evento. O pagamento de fatura segue por `cartoes.fatura-paga`; o evento e a
bandeira passam a aceitar `valor = 0` (FR-007), que só retira a inadimplência.

**Conservação** (SC-003): cada real reservado é liberado uma vez, por pagamento do principal, por
abatimento ou por uso do crédito.

**Alternativa**: reusar `pagamentos-fatura` com ids inventados. Descartada: mistura significados e
interfere na inadimplência.

## R5. Dono do estorno e ordem dos bloqueios

**Decisão**: o estorno da compra é de **Cartões** (decisão, faturas, bandeira); o efeito no cobrador é
de **Cobranças** (recebível, carteira).

- Pedido: Cobranças chama `IEstornosCartoes.SolicitarAsync` na transação dela.
- Decisão: Cartões chama `IReacaoEstorno`, **declarada no contrato de Cartões e implementada por
  Cobranças**, na mesma transação.

Ordem única de bloqueio: cobrança → recebível → cartão → carteira. Por isso `IReacaoEstorno` tem dois
passos: `PrepararAsync` (bloqueia cobrança e recebível, antes do cartão) e `ConcluirAsync` (movimenta
a carteira, por último).

**Motivo**: o Princípio IV exige a mesma transação para o dinheiro, então evento não serve. Cartões
não referencia Cobranças, e inverter a interface evita a dependência circular entre módulos. Sem os
dois passos, pedido e decisão bloqueariam em ordens opostas e poderiam travar entre si.

## R6. Canal de retorno da bandeira: o Bank busca os avisos

**Decisão**: a bandeira guarda os avisos (`estorno-aprovado`, `estorno-recusado`) até o Bank confirmar
o recebimento. O Worker, a cada 30 s (configurável), chama `GET /v1/estornos/avisos`, processa cada
aviso na própria transação e só depois confirma com `POST /v1/estornos/avisos/{id}/recebimento`.

**Motivo**: reaproveita o cliente que já tem TLS, chave de API, tempo limite e circuit breaker, como a
constituição exige. A API do Bank só fala HTTP no Compose; receber chamadas exigiria TLS nela, uma
credencial no sentido inverso e outbox na bandeira. Com decisão em até 48 horas, 30 s de atraso não
importam.

**Entrega**: pelo menos uma vez; a repetição é barrada por `avisos_estorno` (chave = id do aviso).
Confirmar por id, e não por cursor sequencial, evita perder um aviso cujo commit saiu fora de ordem.

**Alternativa**: webhook na API do Bank. Descartada pelo custo acima; pode substituir a busca depois,
sem mudar as regras.

## R7. Decisão na bandeira simulada (FR-012a)

**Decisão**: `POST /v1/autorizacoes/{id}/estornos` (emissor) cria o estorno `pendente`. Se já houver
um pendente ou aprovado da autorização, devolve esse. Uma rotina aprova os pendentes mais antigos que
`Bandeira:Estorno:AprovacaoAutomaticaApos` (padrão 24 h; 1 min em desenvolvimento). O operador decide
ou inicia um estorno em `/operacao/v1`, com chave própria: uma chave não vale nas rotas da outra.

**Expiração no Bank**: uma rotina do Worker marca `Expirado` quem aguarda há 48 h desde `enviado_em`,
preenchido quando a bandeira aceita o pedido.

**Aprovação tardia**: o aviso é resolvido pela **compra**. Se houver estorno em andamento, conclui
esse; senão, o expirado vira aprovado. Uma recusa só vale se o id da bandeira for o do estorno em
andamento.

## R8. Cobrador: recebível e carteira

**Decisão**:

| Recebível | No pedido | Aprovado | Recusado ou expirado |
| --- | --- | --- | --- |
| `Pendente` | `suspenso_em` preenchido | `Cancelado` | `suspenso_em` nulo |
| `Liquidado` ou `Antecipado` | débito de `valor_liquido` (sem saldo → erro) | nada | crédito de volta |

No estorno da bandeira e na aprovação tardia, o pendente vira `Cancelado` e o recebido gera débito com
dívida (R9). Liquidação e antecipação ignoram recebível suspenso.

**Motivo**: com prazo de 30 dias **corridos** para o pedido e liquidação no 30º dia **útil**, o
cobrador só recebeu antes do pedido se antecipou. Debitar quem não recebeu cobraria duas vezes: o
débito e o recebível perdido. No antecipado, o banco pagou o líquido e recupera o líquido.

**Origem no razão**: o índice único é `(tipo_origem, origem_id, direcao)`, e a aprovação tardia faz um
segundo débito do mesmo estorno. Por isso cada movimento usa um id próprio, guardado em
`estornos_cobranca`.

## R9. Dívida da carteira em Contas (FR-020, FR-020a)

**Decisão**: tabelas `contas.dividas` e `contas.pagamentos_divida`.

- `IMovimentacaoContas.DebitarOuEndividarAsync` debita o que houver e registra o resto como dívida.
- `CreditarAsync`, depois do crédito e com a carteira já bloqueada, quita as dívidas abertas da mais
  antiga para a mais nova, com um lançamento de saída `QuitacaoDivida` por pagamento.

**Motivo**: todo crédito de outros módulos passa por `CreditarAsync`. A regra ali cobre transferência,
recebível e devolução sem mudar quem chama. O custo é uma consulta por índice parcial em cada crédito.
A abertura da carteira não passa por ali, mas carteira nova não tem dívida.

## R10. Observabilidade

**Decisão** (Princípio VI):

- `bank.cartoes.faturas_pagas`: a tag `tipo` ganha `parcial`;
- `bank.cartoes.estornos` (contador; tags `origem` e `resultado`) e
  `bank.cartoes.estornos_desconhecidos`;
- `bank.contas.dividas` (contador; tag `evento` = `criada` ou `quitada`);
- bandeira: `bandeira.estornos` (tags `origem` e `resultado`).

Logs só com identificadores e valores. Um span por rodada de avisos e de expiração.

## R11. Migração

| Dono | Migration | Conteúdo |
| --- | --- | --- |
| Cartões | `PagamentoParcialEstorno` | faturas, lançamentos, `estornos`, `avisos_estorno` |
| Cobranças | `EstornoCobranca` | recebíveis, `estornos_cobranca` |
| Contas | `DividasCarteira` | dívidas, pagamentos, checks do razão |
| Bandeira | `PagamentoFaturaValorZero` | check `valor_liberado >= 0` (US1, entregável sozinha) |
| Bandeira | `Estornos` | estornos, avisos, liberações |

Preenchimento: `faturas.debitos = total` e, nas pagas, `valor_liberado = total`. É um `UPDATE` só em
`faturas`, que não tem trigger de imutabilidade; `lancamentos_fatura` recebe as colunas com `DEFAULT`,
sem `UPDATE`.

## R12. Testes

- **Unidade**: `QuitacaoFatura` com os cenários da US1 e os limites do SC-001; apuração de créditos;
  aplicação do estorno; dívida.
- **Propriedade**: sequências geradas (semente fixa) de compras, pagamentos parciais, estornos e
  apurações; no fim, liberado = reservado e nenhum total negativo (SC-002, SC-003).
- **Integração**: Testcontainers; concorrência (pagar × estornar, pedido × decisão, dois créditos com
  dívida), 401/403/404 e ProblemDetails.
- **Contrato**: exemplos JSON compartilhados entre Bank e bandeira.
- **e2e**: pagamento parcial e estorno, em desktop e celular.
