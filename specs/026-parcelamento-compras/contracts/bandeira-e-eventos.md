# Bandeira e eventos: o que muda na spec 026

**Research**: R8 | **Base**: `specs/025-bandeira-externa/contracts/bandeira-api.md` e
`specs/025-bandeira-externa/contracts/eventos-cartoes-bandeira.md`

## Contrato HTTP da bandeira (`/v1`)

Sem mudança de formato nem de versão.

- `POST /v1/autorizacoes`: o Bank passa a enviar `parcelas` de 1 a 24 e `valor` = **total com
  juros**. A bandeira continua decidindo e reservando pelo `valor`. O FR-023 da spec 025 (sempre 1
  parcela) deixa de valer. Exemplo novo de contrato, na pasta compartilhada pelos testes dos dois
  lados (`specs/025-bandeira-externa/contracts/exemplos/autorizar.aprovada-parcelada.json`, com a
  resposta aprovada no mesmo formato de `autorizar.aprovada.json`). A requisição é:

```json
{
  "numero": "4000123412341234",
  "validade": "11/31",
  "valor": 1040.00,
  "moeda": "BRL",
  "estabelecimento": "Loja Exemplo",
  "parcelas": 14
}
```

- `POST /v1/cartoes/{cartaoId}/pagamentos-fatura`: sem mudança. Cada fatura, inclusive a adiantada e
  as de sequência > 1, tem `faturaId` próprio, que é a `Idempotency-Key`. O `valor` é o total das
  parcelas e compras da fatura (sem juros de atraso). A soma das liberações das faturas de uma
  compra é o total reservado (SC-004).

## Eventos de Cartões

| Evento | Versão | Mudança |
| --- | --- | --- |
| `cartoes.compra-registrada` | 1 | nenhuma no schema; `valor` passa a ser o total com juros (o que a bandeira reservou). Até 12x é igual ao valor da cobrança |
| `cartoes.fatura-paga` | 1 | nenhuma; também é gravado no adiantamento, com `valorLiberado` = total da fatura |
| `cartoes.fatura-vencida` | 1 | nenhuma; nunca é gravado para fatura adiantada (já paga) |

O consumo continua no Worker de Cartões, com a mesma política de nova tentativa.
