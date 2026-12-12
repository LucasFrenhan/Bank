# Contrato da bandeira e eventos: mudanças da spec 027

**Research**: R4, R6, R7 | **Base**: `specs/025-bandeira-externa/contracts/bandeira-api.md`

Continua `v1`, só com acréscimos. Exemplos JSON em `specs/025-bandeira-externa/contracts/exemplos/`.

## Emissor (`/v1`, `X-Api-Key` do emissor)

### POST /v1/autorizacoes/{autorizacaoId}/estornos

`Idempotency-Key` = id do estorno no Bank. Sem corpo. `200`:

```json
{ "estornoId": "0193…", "autorizacaoId": "0193…", "situacao": "pendente" }
```

Se já houver estorno pendente ou aprovado, devolve esse. `404 autorizacao-nao-encontrada`;
`422 autorizacao-nao-confirmada` (o Bank tenta de novo).

### GET /v1/estornos/avisos?limite=50

Avisos ainda não recebidos pelo emissor, do mais antigo para o mais novo.

```json
{ "avisos": [ { "avisoId": "0193…", "tipo": "estorno-recusado", "estornoId": "0193…", "autorizacaoId": "0193…", "origem": "emissor", "motivo": "Prazo da loja", "decididoEm": "2026-12-11T13:00:00Z" } ] }
```

`tipo`: `estorno-aprovado` ou `estorno-recusado`. `origem`: `emissor` ou `operador`. `motivo` só na
recusa.

### POST /v1/estornos/avisos/{avisoId}/recebimento

`204`, também na repetição. `404 aviso-nao-encontrado`.

### POST /v1/cartoes/{cartaoId}/liberacoes

`Idempotency-Key` = `liberacaoId`. Corpo `{ "liberacaoId": "0193…", "valor": 200.00, "moeda": "BRL" }`.
`200` com o bloco `limite`. `422 liberacao-acima-do-utilizado`; `404 cartao-nao-encontrado`.

### POST /v1/cartoes/{cartaoId}/pagamentos-fatura

`valor` passa a aceitar 0: registra o pagamento e retira a inadimplência, sem liberar limite.

## Operador (`/operacao/v1`, `X-Api-Key` do operador)

A chave do emissor não vale aqui, nem a do operador em `/v1` (`401`).

| Rota | Efeito |
| --- | --- |
| `GET /operacao/v1/estornos?situacao=pendente` | lista |
| `POST /operacao/v1/estornos/{id}/aprovacao` | aprova |
| `POST /operacao/v1/estornos/{id}/recusa` | recusa; corpo `{ "motivo": "…" }` (1 a 200 caracteres) |
| `POST /operacao/v1/autorizacoes/{id}/estornos` | inicia um estorno já aprovado; conclui o pendente, se houver |

Já decidido: `409 estorno-ja-decidido`; repetir a mesma decisão devolve `200`.

## Eventos de Cartões (outbox do Bank, consumidos pelo próprio módulo)

| Evento | Versão | Campos |
| --- | --- | --- |
| `cartoes.estorno-solicitado` | 1 (novo) | `eventoId`, `estornoId`, `autorizacaoBandeiraId`, `ocorridoEm` |
| `cartoes.limite-liberado` | 1 (novo) | `eventoId`, `cartaoId`, `cartaoBandeiraId`, `liberacaoId`, `valor`, `moeda`, `ocorridoEm` |
| `cartoes.fatura-paga` | 1 | `valorLiberado` passa a aceitar 0 |

Mesma nova tentativa longa e DLQ dos eventos da spec 025.
