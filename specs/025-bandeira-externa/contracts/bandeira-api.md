# Contrato HTTP: serviço de bandeira v1

**Spec**: [../spec.md](../spec.md) | **Research**: R3, R4, R10, R11

Único ponto de contato entre o Bank e a bandeira (RN-01). Os exemplos de requisição e resposta
usados pelos testes de contrato dos dois lados ficam em [exemplos/](exemplos/) (R13). A bandeira
publica o OpenAPI em `/openapi/v1.json` e o Scalar em `/scalar/v1` fora de produção.

> **Spec 027**: estornos (`POST /v1/autorizacoes/{id}/estornos`), avisos de decisão
> (`GET /v1/estornos/avisos` e `POST /v1/estornos/avisos/{id}/recebimento`), liberação de limite
> (`POST /v1/cartoes/{id}/liberacoes`) e as rotas do operador (`/operacao/v1`) estão em
> [specs/027-pagamento-parcial-estorno/contracts/bandeira-api.md](../../027-pagamento-parcial-estorno/contracts/bandeira-api.md).

## Convenções

- **Transporte**: só HTTPS (FR-031a). Base no Compose: `https://bandeira:8443`.
- **Autenticação**: cabeçalho `X-Api-Key` em todas as rotas, menos `/health`. Sem chave ou chave
  errada → `401` (FR-011).
- **Formato**: JSON UTF-8, `camelCase`. Valores monetários como número decimal com 2 casas (`1500.00`)
  e moeda ISO 4217 (`"BRL"`).
- **Identificadores**: UUID em texto, **gerados pela bandeira**. O `cartaoId` deste contrato é o
  id do cartão na bandeira, devolvido no registro; o emissor o guarda e usa nas demais rotas. O id
  do cartão no emissor nunca é chave na bandeira (só chega como `Idempotency-Key` do registro).
- **Emissor**: cada chave de API pertence a um emissor. Chaves de idempotência e cartões são
  separados por emissor: dois emissores podem usar a mesma chave sem colisão, e um emissor só
  enxerga os próprios cartões (`404` para os de outro).
- **Idempotência**: onde indicado, `Idempotency-Key` (UUID) obrigatório. A mesma chave com o mesmo
  corpo devolve a resposta original (mesmo status e corpo); com corpo diferente, `422`
  `idempotencia-divergente`.
- **Erros**: `application/problem+json` (RFC 9457) com `type`, `title`, `status`, `detail` e
  `traceId`. Validação → `400` com `errors` por campo. O `type` é `urn:bandeira:problema:<codigo>`;
  as tabelas abaixo mostram só o `<codigo>` (por exemplo `idempotencia-divergente`), que é estável.
  Sem chave ou com chave errada, o código é `nao-autenticado`.
- **Rastreamento**: `traceparent` / `tracestate` (W3C) aceitos e propagados.
- **Limite**: toda resposta de cartão, autorização ou aviso traz o bloco `limite`:

```json
"limite": { "total": 2000.00, "disponivel": 1700.00, "moeda": "BRL", "versao": 7 }
```

`versao` cresce a cada mudança do limite utilizado do cartão.

- **Dados sensíveis**: o número do cartão vai só no corpo, nunca na URL nem em cabeçalho. CVV não
  existe no contrato.

---

## POST /v1/cartoes

Registra o cartão (FR-003). `Idempotency-Key` obrigatório: o emissor usa um valor estável por
cartão (o Bank usa o próprio `CartaoId`), para que a nova tentativa depois de uma resposta perdida
receba o mesmo registro e o mesmo `cartaoId`.

Requisição:

```json
{
  "numero": "4000123412341234",
  "rede": "visa",
  "validade": "11/31",
  "limiteTotal": 2000.00,
  "limiteUtilizado": 0.00,
  "moeda": "BRL",
  "faturasEmAtraso": []
}
```

- `rede`: `visa` | `mastercard`; precisa bater com o primeiro dígito do número (4 / 5).
- `limiteUtilizado` e `faturasEmAtraso` (lista de UUIDs) só são diferentes de `0` / `[]` para
  cartões emitidos antes desta spec (FR-015).

Respostas:

| Status | Quando | Corpo |
| --- | --- | --- |
| `201` | registrado agora; cabeçalho `Location: /v1/cartoes/{cartaoId}` | `CartaoBandeira` |
| `200` | mesma chave e mesmo corpo (repetição) | `CartaoBandeira` (o atual, mesmo `cartaoId`) |
| `400` | validação | `ValidationProblemDetails` |
| `409` `numero-ja-registrado` | número já registrado com outra chave | `ProblemDetails` |
| `422` `idempotencia-divergente` | mesma chave com corpo diferente | `ProblemDetails` |

`CartaoBandeira`:

```json
{
  "cartaoId": "0194...",
  "rede": "visa",
  "ultimosDigitos": "1234",
  "estado": "ativo",
  "inadimplente": false,
  "limite": { "total": 2000.00, "disponivel": 2000.00, "moeda": "BRL", "versao": 1 }
}
```

## GET /v1/cartoes/{cartaoId}

Consulta (FR-010). `200` com `CartaoBandeira`, `404` `cartao-nao-encontrado`.

---

## POST /v1/autorizacoes

Autoriza uma compra (FR-004 a FR-007). `Idempotency-Key` obrigatório.

Requisição:

```json
{
  "numero": "4000123412341234",
  "validade": "11/31",
  "valor": 300.00,
  "moeda": "BRL",
  "estabelecimento": "Loja Exemplo",
  "parcelas": 1
}
```

> **Nota (specs/026-parcelamento-compras, R8):** o FR-023 desta spec (o Bank sempre envia 1 parcela)
> foi substituído pela spec 026. O Bank envia `parcelas` de 1 a 24 e, em `valor`, o total com os
> juros do parcelamento, que é o que a bandeira reserva no limite. O contrato da bandeira não muda:
> `parcelas >= 1` já era aceito (exemplo `autorizar.aprovada-parcelada.json`).

Resposta `200` (aprovada):

```json
{
  "autorizacaoId": "0193...",
  "resultado": "aprovada",
  "codigoAutorizacao": "A1B2C3",
  "reservadaAte": "2026-12-01T13:14:00Z",
  "cartaoId": "0194...",
  "limite": { "total": 2000.00, "disponivel": 1700.00, "moeda": "BRL", "versao": 2 }
}
```

Resposta `200` (recusada):

```json
{
  "autorizacaoId": "0193...",
  "resultado": "recusada",
  "motivo": "limite-insuficiente",
  "cartaoId": "0194...",
  "limite": { "total": 2000.00, "disponivel": 200.00, "moeda": "BRL", "versao": 2 }
}
```

Motivos (ordem da decisão):

| `motivo` | Quando | `cartaoId` / `limite` |
| --- | --- | --- |
| `cartao-nao-registrado` | número sem cartão registrado, ou validade diferente | ausentes |
| `cartao-bloqueado` | cartão `Bloqueado` | presentes |
| `inadimplencia` | cartão com fatura em atraso | presentes |
| `limite-insuficiente` | `valor > disponivel` | presentes |

Consumidores MUST tratar um motivo desconhecido como recusa genérica (FR-022); novos motivos não são
quebra de contrato.

O `cartaoId` da resposta é o cartão que a bandeira achou pelo número. O Bank confere com o id que
guardou no registro; se for outro, trata como resposta inválida (`ServicoPagamentoIndisponivel`,
log de erro), e a reserva, se houver, expira sozinha.

Outros status: `400` (validação: valor `<= 0` ou com mais de 2 casas, moeda diferente de `BRL`,
`parcelas < 1`, número fora do formato), `422` `idempotencia-divergente`.

## POST /v1/autorizacoes/{autorizacaoId}/confirmacao

Confirma a reserva depois que o Bank gravou a compra (FR-007, FR-020). Idempotente pelo id. Corpo
vazio.

| Status | Quando | Corpo |
| --- | --- | --- |
| `200` | confirmada agora, já confirmada, ou confirmada depois de desfeita (tardia) | `{ "autorizacaoId", "estado": "confirmada", "tardia": bool, "limite" }` |
| `404` `autorizacao-nao-encontrada` | id desconhecido | `ProblemDetails` |
| `422` `autorizacao-recusada` | a autorização foi recusada | `ProblemDetails` |

---

## POST /v1/cartoes/{cartaoId}/pagamentos-fatura

Libera o limite pelo pagamento de uma fatura (FR-008). `Idempotency-Key` = `faturaId`. Se forem diferentes,
`400` com o erro no campo `Idempotency-Key`.

```json
{ "faturaId": "0193...", "valor": 800.00, "moeda": "BRL" }
```

| Status | Quando | Corpo |
| --- | --- | --- |
| `200` | aplicado agora ou repetido | `{ "faturaId", "repetido": bool, "inadimplente": bool, "limite" }` |
| `404` `cartao-nao-encontrado` | | `ProblemDetails` |
| `422` `liberacao-acima-do-utilizado` | `valor > limite utilizado` | `ProblemDetails` |

## POST /v1/cartoes/{cartaoId}/inadimplencias

Marca uma fatura em atraso (FR-009). `Idempotency-Key` = `faturaId` (diferentes: `400`).

```json
{ "faturaId": "0193..." }
```

| Status | Quando | Corpo |
| --- | --- | --- |
| `200` | aplicado, repetido, ou ignorado por fatura já paga | `{ "faturaId", "efeito": "marcada" \| "repetida" \| "ignorada-fatura-paga", "inadimplente": bool, "limite" }` |
| `404` `cartao-nao-encontrado` | | `ProblemDetails` |

---

## GET /health

Sem autenticação. `200` quando o processo e o banco da bandeira estão de pé. Usado pelo healthcheck
do Compose.

## Como o Bank interpreta as respostas (R5, R9)

| Resposta | Resultado no Bank |
| --- | --- |
| `200` `aprovada` | aprovação |
| `200` `recusada` | recusa com o motivo traduzido |
| `401`, `404`, `409`, `422`, `5xx`, tempo esgotado, circuito aberto, TLS inválido, JSON inválido | `ServicoPagamentoIndisponivel` (autorização) ou falha que leva à nova tentativa (registro e avisos) |
| `422` `liberacao-acima-do-utilizado` | falha com log de erro e métrica; segue a política de nova tentativa da fila e termina na DLQ para diagnóstico (a mensageria não tem desvio direto para a DLQ a partir do processamento) |
