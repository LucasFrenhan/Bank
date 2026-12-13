# Contrato HTTP do Bank: spec 028

**Spec**: [../spec.md](../spec.md) | **Research**: [../research.md](../research.md)

Todas as rotas exigem autenticação (`401` sem token) e respondem erros como ProblemDetails, no
formato do projeto (Princípio III). Erros de validação são `400`, por campo. Mudanças em rotas
existentes são só acréscimos (Princípio V).

> **Nota (spec 029)**: em execução, as rotas ficam sob `/api/v1` (`/api/v1/notificacoes`, e assim por
> diante), como as demais rotas do Bank. A spec 029 acrescentou `recurso.competencia` e
> `recurso.sequencia` às notificações de fatura
> ([specs/029 — bank-api.md](../../029-notificacoes-frontend/contracts/bank-api.md)).

## 1. Notificações (novas)

### `GET /api/notificacoes`

Query: `pagina` (padrão 1), `tamanhoPagina` (padrão 20, de 1 a 100), `somenteNaoLidas`
(`true`/`false`, padrão `false`).

`200`:

```json
{
  "itens": [
    {
      "notificacaoId": "0193a7c2-6a1e-7c3a-9f00-1b2c3d4e5f60",
      "tipo": "TransferenciaRecebida",
      "titulo": "Transferência recebida",
      "mensagem": "Você recebeu R$ 150,00 de Ana Souza.",
      "recurso": { "tipo": "transferencia", "id": "0193a7c2-0000-7000-8000-000000000001" },
      "criadoEm": "2026-12-12T14:03:21.123456+00:00",
      "lidaEm": null
    }
  ],
  "paginaAtual": 1,
  "tamanhoPagina": 20,
  "totalItens": 25
}
```

Ordem: `criadoEm` decrescente, depois `notificacaoId` decrescente. Só notificações do usuário do
token e dos últimos 90 dias. `400` com erros nos campos `pagina`, `tamanhoPagina` ou
`somenteNaoLidas`.

`tipo` ∈ `TransferenciaRecebida`, `PagamentoCobrancaAprovado`, `NovaCobranca`, `FaturaFechada`,
`FaturaAVencer`. `recurso.tipo` ∈ `transferencia`, `cobranca`, `fatura`. Novos valores podem
surgir; o cliente deve tolerar valores desconhecidos.

### `GET /api/notificacoes/nao-lidas/contagem`

`200`: `{ "naoLidas": 5 }`

### `POST /api/notificacoes/{notificacaoId}/lida`

Sem corpo. `200` com a notificação (mesmo formato de um item da lista), já com `lidaEm`.
Idempotente: repetir devolve a mesma `lidaEm`.
`400` (`notificacaoId` inválido); `404 notificacao-nao-encontrada` para id inexistente, de outro
usuário ou fora da retenção. É a mesma resposta nos três casos.

### `POST /api/notificacoes/lidas`

Sem corpo. Marca como lidas todas as não lidas do usuário. `200`: `{ "marcadas": 5 }` (`0` se não
havia nenhuma).

## 2. Cobranças (alteradas e nova)

### `POST /api/cobrancas`: acréscimo

Corpo:

```json
{ "valor": 250.00, "descricao": "Pedido 1234", "destinatarioDocumento": "123.456.789-09" }
```

`destinatarioDocumento` é opcional: ausente ou nulo, a cobrança é por link, como hoje. Presente,
a cobrança é direcionada. Erros `400` no campo `destinatarioDocumento`, somados aos outros campos:

| Situação | Mensagem |
| --- | --- |
| CPF/CNPJ inválido | a de `NormalizarDocumento` |
| nenhum usuário com o documento | Nenhum cliente encontrado com este CPF. |
| documento de PJ | A cobrança direcionada só pode ser emitida para pessoa física. |
| PF sem cartão ativo | Este cliente não tem cartão de crédito ativo. |

### `CobrancaResposta`: acréscimos

```json
{
  "tipo": "direcionada",
  "destinatario": { "usuarioId": "…", "nome": "Bruno Lima", "documento": "***.456.789-**" }
}
```

`tipo` ∈ `link`, `direcionada`, e está sempre presente. `destinatario` é `null` na cobrança por
link. O documento vem mascarado por `OcultarDocumento`. Vale para emissão, consulta por id, por
código e a lista `/minhas`.

### `GET /api/cobrancas/{cobrancaId}` e `GET /api/cobrancas/codigo/{codigo}`: regra nova

Cobrança direcionada: só o lojista emissor e a destinatária a veem. Qualquer outro usuário recebe
`404 cobranca-nao-encontrada`, igual a uma cobrança inexistente.

### `POST /api/cobrancas/{cobrancaId}/pagar`: regra nova

Numa cobrança direcionada, um terceiro recebe `404 cobranca-nao-encontrada`, e a destinatária
recebe `409 cobranca-direcionada`: "Esta cobrança deve ser aprovada com o seu cartão, pela aprovação
da compra." A cobrança por link não muda.

### `POST /api/cobrancas/{cobrancaId}/aprovar` (nova)

Políticas: as mesmas de `/pagar` (usuário autenticado e permissão `PagarCobrancaCartao`).
Cabeçalho `Idempotency-Key` obrigatório (UUID). Corpo opcional:

```json
{ "parcelas": 3 }
```

Sem `parcelas`, à vista. `200` com `PagamentoResposta`, igual ao de `/pagar`; repetir com a mesma
chave, a mesma cobrança e as mesmas parcelas devolve o resultado original.

| Status | `type` | Quando |
| --- | --- | --- |
| `400` | validação | chave ausente ou inválida; `parcelas` fora das regras da spec 026 |
| `401` | — | sem token ou com token inválido |
| `403` | — | token sem a permissão `PagarCobrancaCartao` (por exemplo, de PJ) |
| `404` | `cobranca-nao-encontrada` | inexistente, por link ou direcionada a outra pessoa |
| `409` | `cobranca-nao-pendente` | já paga ou cancelada |
| `409` | `idempotencia-divergente` | mesma chave com outra cobrança ou outras parcelas |
| `422` | `sem-cartao-credito` (novo) | a destinatária não tem cartão |
| `422` | `cartao-pendente-registro` | cartão ainda não registrado na bandeira |
| `422` | `cartao-vencido` (novo) | validade do cartão passou |
| `422` | recusas da bandeira | `limite-cartao-insuficiente`, `cartao-bloqueado`, `cartao-bloqueado-fatura-vencida`, `recusada-pela-bandeira`, `cartao-nao-autorizado` |
| `503` | `servico-pagamento-indisponivel` | a bandeira não respondeu; repetir com a mesma chave |

A recusa grava `ultimaRecusa` na cobrança, que continua `Pendente`, como no pagamento por link.

## 3. Tipos de problema novos

| `type` | Título | Status |
| --- | --- | --- |
| `notificacao-nao-encontrada` | Notificação não encontrada | 404 |
| `cobranca-direcionada` | Cobrança direcionada | 409 |
| `sem-cartao-credito` | Sem cartão de crédito | 422 |
| `cartao-vencido` | Cartão vencido | 422 |

Documentados no OpenAPI (`ProducesProblem`) e nos títulos de cada módulo (`TitulosProblema`).
