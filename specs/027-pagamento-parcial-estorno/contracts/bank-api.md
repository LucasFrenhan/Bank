# Contrato HTTP do Bank: mudanças da spec 027

**Research**: R1, R2, R5, R8 | **Base**: `specs/026-parcelamento-compras/contracts/bank-api.md`

Tudo aditivo (FR-024).

## POST /api/v1/faturas/{competencia}/pagar?sequencia={n}

Corpo opcional: `{ "valor": 300.00 }`. Ausente = total.

| Status | `type` | Quando |
| --- | --- | --- |
| `400` | `validacao`, campo `valor` | abaixo do mínimo, acima do total, mais de 2 casas, ≤ 0, ou diferente do total no adiantamento |
| `409` | `idempotencia-divergente` | mesma chave com outro valor |

## GET /api/v1/faturas/{competencia}/simulacao-pagamento?valor={v}&sequencia={n} (nova)

Só para fatura disponível ou vencida. Mesmos erros de `valor`; `409 fatura-nao-disponivel`; 401, 403 e
404.

```json
{ "valor": 300.00, "valorAPagar": 1000.00, "restante": 700.00, "taxaJurosPercentual": 15.00, "juros": 105.00, "competenciaDestino": "2027-01" }
```

Com o total, `restante` e `juros` são 0 e `competenciaDestino` é `null`.

## GET /api/v1/faturas e /faturas/{competencia}

| Campo | Regra |
| --- | --- |
| `pagamentoMinimo` | número; `null` se não estiver disponível nem vencida |
| `pagamentoParcial` | booleano |
| `situacao` | valor novo `Encerrada` |
| `creditoDisponivel` | crédito ainda não usado na fatura aberta |
| `lancamentos[].tipo` | `Compra`, `SaldoAnterior`, `JurosSaldoAnterior`, `Estorno`, `CreditoEstorno`, `CreditoTransferido` |
| `lancamentos[].taxaPercentual` | só em `JurosSaldoAnterior` |
| `lancamentos[].estorno` | na compra com estorno, `{ "estado": "AguardandoBandeira" }`; senão `null` |

`valor` é negativo em `Estorno` e `CreditoEstorno`, que repetem `estabelecimento`, `descricao` e
`dataCompra` da compra. `SaldoAnterior` e `JurosSaldoAnterior` têm `estabelecimento` "One Bank" e a
competência de origem na descrição.

## POST /api/v1/cobrancas/{cobrancaId}/estorno (nova)

Permissão `GerarCobrancaCartao`; `Idempotency-Key` obrigatória; sem corpo. Devolve `202` com a
`CobrancaResposta`.

| Status | `type` | Quando |
| --- | --- | --- |
| `404` | `cobranca-nao-encontrada` | inexistente ou de outro cobrador |
| `409` | `cobranca-nao-estornavel` (novo) | não foi paga com cartão |
| `409` | `estorno-ja-existente` (novo) | aprovado ou em andamento |
| `422` | `prazo-estorno-encerrado` (novo) | mais de 30 dias |
| `422` | `saldo-insuficiente` | já recebeu e não tem saldo |

Também 400, 401 e 403.

## GET de cobranças

`CobrancaResposta` ganha, só para o emissor e o pagador:

```json
{
  "estorno": { "estado": "AguardandoBandeira", "origem": "Cobrador", "motivo": null, "solicitadoEm": "2026-12-11T10:00:00-03:00", "decididoEm": null, "valorDebitado": 196.00 },
  "estornoDisponivel": { "disponivel": false, "motivo": "estorno-ja-existente", "valorADebitar": null }
}
```

`valorDebitado` e `estornoDisponivel` só para o emissor. O `motivo` da indisponibilidade é um dos
`type` da tabela acima, exceto `saldo-insuficiente` e `cobranca-nao-encontrada`.

`valorADebitar` (só com `disponivel = true`, senão `null`) é o que o pedido debitaria agora (R8): 0
com o recebível pendente, o valor da cobrança se liquidado, o `valor_liquido` se antecipado. A tela o
mostra antes da confirmação (US4, cenário 4).

## Recebíveis e carteira

- `RecebivelResposta`: `situacao` ganha `Cancelado`; campo novo `suspenso` (booleano). Antecipar um
  suspenso: `409 recebivel-nao-antecipavel`.
- `GET /carteiras/minha`: campo novo `dividaEmAberto` (número; 0 sem dívida).
- Extrato: tipos novos `EstornoCompra`, `DevolucaoEstorno` e `QuitacaoDivida`.
