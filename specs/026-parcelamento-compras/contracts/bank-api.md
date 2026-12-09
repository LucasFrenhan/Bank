# Contrato HTTP do Bank: mudanças da spec 026

**Spec**: [../spec.md](../spec.md) | **Research**: R4, R5, R7, R9 | **Base**:
`specs/014-cartao-credito-cobrancas/contracts/cartoes-cobrancas-api.md` e
`specs/025-bandeira-externa/contracts/cartoes-api.md`

Todas as mudanças são compatíveis (FR-021, Princípio V): parâmetros e campos novos opcionais na
requisição, campos novos na resposta, uma rota nova e um `type` de erro novo numa rota que já
devolvia `409`/`422`. Nenhuma versão nova.

## POST /api/v1/cobrancas/{cobrancaId}/pagar

Requisição: ganha `parcelas` (opcional; ausente = 1, à vista, FR-006).

```json
{
  "nomeTitularCartao": "MARIA SILVA",
  "numeroCartao": "4000123412341234",
  "validade": "11/31",
  "cvv": "123",
  "parcelas": 3
}
```

Validação (`400`, campo `parcelas`, sem consultar a bandeira, FR-005):

| Caso | Mensagem |
| --- | --- |
| fora de 1 a 24 | "Escolha de 1 a 24 parcelas." |
| parcela abaixo de R$ 30,00 (inclui valor < R$ 60,00 com mais de 1) | "Neste valor, o máximo é {k} parcela(s) de pelo menos R$ 30,00." |

Resposta `200` (pagamento aprovado) ganha:

| Campo | Tipo | Regra |
| --- | --- | --- |
| `parcelas` | inteiro | quantidade aprovada (1 à vista) |
| `total` | número | total no cartão, com juros quando houver; igual ao valor da cobrança até 12x |

Repetição com a mesma `Idempotency-Key` e `parcelas` diferente: `422` `idempotencia-divergente`
(como a repetição para outra cobrança). As recusas da bandeira não mudam.

## GET /api/v1/cartoes/meu/opcoes-parcelamento?valor={valor} (nova)

Opções de parcelamento do cartão do usuário para um valor (FR-007, FR-007a). Exige sessão e a
permissão `UsarCartaoCredito`, como as outras rotas de cartões.

Resposta `200`:

```json
{
  "valor": 1000.00,
  "moeda": "BRL",
  "limiteDisponivel": 1100.00,
  "opcoes": [
    { "parcelas": 1,  "valorPrimeiraParcela": 1000.00, "valorDemaisParcelas": 1000.00, "jurosPercentual": 0, "total": 1000.00, "acimaDoLimiteDisponivel": false },
    { "parcelas": 3,  "valorPrimeiraParcela": 333.34,  "valorDemaisParcelas": 333.33,  "jurosPercentual": 0, "total": 1000.00, "acimaDoLimiteDisponivel": false },
    { "parcelas": 18, "valorPrimeiraParcela": 62.26,   "valorDemaisParcelas": 62.22,   "jurosPercentual": 12, "total": 1120.00, "acimaDoLimiteDisponivel": true }
  ]
}
```

(exemplo com opções omitidas; a resposta traz todas as válidas, de 1 até o máximo.)

- `limiteDisponivel`: a cópia guardada pelo Bank (spec 025, FR-026); `null` se o cartão ainda não
  tiver a cópia, e aí `acimaDoLimiteDisponivel` é sempre `false`.
- `acimaDoLimiteDisponivel`: só informativo; a opção continua válida no pagamento.

Erros: `400` campo `valor` (ausente, ≤ 0 ou com mais de 2 casas); `401`; `403`; `404`
`cartao-nao-encontrado`.

## GET /api/v1/faturas

Cada item (`FaturaResposta`) ganha:

| Campo | Tipo | Regra |
| --- | --- | --- |
| `sequencia` | inteiro | 1 normalmente; > 1 quando a competência teve fatura adiantada (R4) |
| `periodo` | `"passada"` \| `"atual"` \| `"futura"` | competência anterior, igual ou posterior ao ciclo de hoje (FR-014) |
| `adiantada` | booleano | paga antes do fechamento |
| `adiantamento` | objeto | `{ "disponivel": bool, "motivo": null \| "fatura-vencida-pendente" \| "sem-valor" \| "nao-aberta" }` (FR-016a) |

A lista passa a incluir as faturas futuras que têm parcelas. A ordem é competência decrescente e,
dentro da mesma competência, sequência decrescente. A fatura do ciclo atual sem compras continua
aparecendo (só para exibição), com `sequencia = 1`.

## GET /api/v1/faturas/{competencia}?sequencia={n}

- `sequencia` é opcional; o padrão é 1. Sequência inexistente: `404` `fatura-nao-encontrada`. Uma
  competência futura sem fatura também dá `404`, como uma passada.
- A resposta (`FaturaDetalhadaResposta`) ganha os campos novos da lista e, em cada lançamento:

| Campo | Tipo | Regra |
| --- | --- | --- |
| `parcela` | objeto \| `null` | `null` na compra à vista; senão `{ "numero": 1, "quantidade": 3 }` |
| `restante` | objeto \| `null` | `null` na compra à vista; senão `{ "valor": 100.00, "parcelas": 1, "parcelasAdiantadas": 1 }`: parcelas seguintes **não pagas** e quantas seguintes já foram pagas por adiantamento (FR-013) |

Exemplo de lançamento (compra de R$ 300,00 em 3x, parcela 3 adiantada, vista na fatura da parcela 1):

```json
{
  "estabelecimento": "Loja Exemplo",
  "descricao": "Pedido 123",
  "valor": 100.00,
  "dataCompra": "2026-12-09",
  "parcela": { "numero": 1, "quantidade": 3 },
  "restante": { "valor": 100.00, "parcelas": 1, "parcelasAdiantadas": 1 }
}
```

## POST /api/v1/faturas/{competencia}/pagar?sequencia={n}

- `sequencia` é opcional; o padrão é 1.
- Passa a aceitar fatura **não fechada** (do ciclo atual ou futura) com total > 0: o adiantamento
  (FR-016). Paga o total do momento, sem juros, e devolve a fatura com `situacao = "Paga"` e
  `adiantada = true`.
- Erros:

| Status | `type` | Quando |
| --- | --- | --- |
| `409` | `fatura-nao-disponivel` (existente) | total zero; fatura fechada ainda não liberada; já paga |
| `422` | `fatura-vencida-pendente` (**novo**) | adiantamento com fatura vencida sem pagamento no cartão (FR-016a). Título "Fatura vencida pendente"; detalhe "Pague a fatura vencida antes de adiantar outra fatura." |
| `422` | `saldo-insuficiente` (existente) | carteira sem saldo |

O pagamento de fatura liberada (disponível ou vencida) não muda.

## GET /api/v1/cartoes/meu

Sem mudança de formato. `comprasALancar` fica 0 para compras feitas depois do deploy, porque o
lançamento passa a acontecer na aprovação (R1); o campo continua existindo.
