# Contrato HTTP do Bank: spec 030

**Spec**: [../spec.md](../spec.md) | **Base**: [spec 028](../../028-notificacoes-clientes/contracts/bank-api.md)

Rotas sob `/api/v1`. Só acréscimos (Princípio V). Erros em ProblemDetails.

| Rota | Permissão | Situação |
| --- | --- | --- |
| `GET /cobrancas/recebidas` | `PagarCobrancaCartao` (PF) | nova |
| `POST /cobrancas/{cobrancaId}/recusar` | `PagarCobrancaCartao` (PF) | nova |
| `POST /cobrancas` | `GerarCobrancaCartao` (PJ) | ganha `prazoDias` |
| `GET /cobrancas/minhas` | `GerarCobrancaCartao` (PJ) | `status` aceita `Recusada` e `Expirada` |
| `GET /cobrancas/{id}`, `/codigo/{codigo}`, `POST .../cancelar` | como hoje | resposta com os campos novos |
| `POST .../aprovar` | como hoje | 409 também para recusada e expirada |

## `GET /cobrancas/recebidas`

Cobranças direcionadas ao usuário do token, por `criadoEm` decrescente e depois `cobrancaId` decrescente.

Query: `status` (`Pendente`, `Paga`, `Cancelada`, `Recusada`, `Expirada`), `pagina` (padrão 1) e `tamanhoPagina`
(padrão 20, de 1 a 100).

`200`: `PaginaCobrancasResposta`, a mesma de `/minhas`. Cobrança por link, mesmo paga pelo usuário, não aparece.

Erros: `400` por campo; `401`; `403` para PJ.

## `POST /cobrancas/{cobrancaId}/recusar`

Sem corpo. `200`: `CobrancaResposta` com `status: "Recusada"` e `recusadaEm`.

| Situação | Resposta |
| --- | --- |
| `cobrancaId` malformado | `400` no campo `cobrancaId` |
| sem token | `401` |
| PJ, inclusive a lojista | `403` |
| inexistente, direcionada a outra PF ou por link | `404 cobranca-nao-encontrada` |
| paga, recusada, cancelada ou expirada | `409 cobranca-nao-pendente` |

## `POST /cobrancas`: acréscimo

```json
{ "valor": 250.00, "descricao": "Pedido 1234", "destinatarioDocumento": "123.456.789-09", "prazoDias": 7 }
```

`prazoDias` é opcional: inteiro de 1 a 30, padrão 7, só com `destinatarioDocumento`. Erros `400` no campo
`prazoDias`, somados aos outros: "Informe um prazo de 1 a 30 dias." e "O prazo só vale para cobrança enviada a uma
pessoa."

Valor que não é um inteiro (`1.5`, `"abc"`) é corpo inválido: `400` em ProblemDetails, sem erro por campo, como nos
outros campos numéricos da API. O frontend só envia inteiros.

## `CobrancaResposta`: acréscimos

| Campo | Tipo | Quando |
| --- | --- | --- |
| `validaAte` | data (`AAAA-MM-DD`) ou `null` | direcionada; `null` na cobrança por link e nas encerradas antes desta spec |
| `recusadaEm` | data e hora ou `null` | só em `Recusada` |

`status` pode ser também `Recusada` ou `Expirada`. Ele já considera o prazo: uma pendente vencida aparece como
`Expirada` mesmo antes da rotina. A data da expiração é `validaAte`.

## Erro `cobranca-nao-pendente` (409)

O `type` não muda. Título: "Cobrança não está mais pendente". Detalhe: "Esta cobrança não está mais pendente."
