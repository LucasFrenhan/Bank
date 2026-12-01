# Contrato HTTP do Bank: mudanças em Cartões e Cobranças

**Spec**: [../spec.md](../spec.md) | **Research**: R6, R8, R9, R14 | **Base**:
`specs/014-cartao-credito-cobrancas/contracts/cartoes-cobrancas-api.md`

Todas as mudanças são compatíveis (FR-036): campos novos opcionais na requisição, campos novos na
resposta e novos `type` de erro numa rota que já devolvia erros de recusa. Nenhuma versão nova.

## POST /api/v1/cartoes

Requisição: ganha `limite` (opcional para compatibilidade; sem ele, vale `Cartoes:LimitePadrao`).

```json
{ "bandeira": "001", "limite": 2000.00 }
```

Validação (`400`, campo `limite`): entre `Cartoes:LimiteMinimo` (padrão 100,00) e
`Cartoes:LimiteMaximo` (padrão 5.000,00), com no máximo 2 casas.

Resposta `201`: `CartaoResposta` com os campos novos abaixo. Se a bandeira não confirmar o registro,
o cartão volta com `estado = "pendente-registro"` (FR-014); a solicitação não falha.

## GET /api/v1/cartoes/meu

`CartaoResposta` ganha:

| Campo | Tipo | Regra |
| --- | --- | --- |
| `estado` | `"pendente-registro"` \| `"ativo"` | novo |
| `limiteDisponivel` | número | passa a ser a cópia informada pela bandeira (R8); pode ser negativo (confirmação tardia) |

`limiteTotal`, `comprasALancar` e os demais campos não mudam.

## GET /api/v1/cartoes/limites (novo)

Faixa do limite para a tela de solicitação (R14). Exige sessão, como as outras rotas de cartões.

```json
{ "minimo": 100.00, "maximo": 5000.00, "padrao": 5000.00, "moeda": "BRL" }
```

`401` sem token; `403` sem a policy de PF (mesmas regras de `POST /api/v1/cartoes`).

## POST /api/v1/cobrancas/{cobrancaId}/pagar

Mesma requisição e resposta de sucesso. Novos erros de recusa (R9):

| Status | `type` | Título | Quando |
| --- | --- | --- | --- |
| 422 | `cartao-pendente-registro` | Cartão pendente de registro | cartão ainda não registrado na bandeira |
| 422 | `cartao-bloqueado` | Cartão bloqueado | bandeira recusou por bloqueio |
| 422 | `recusada-pela-bandeira` | Compra recusada pela bandeira | motivo desconhecido da bandeira |
| 503 | `servico-pagamento-indisponivel` | Serviço de pagamento indisponível | bandeira sem resposta válida; `Retry-After: 5`; repetir com a mesma `Idempotency-Key` consulta de novo |

Os tipos existentes não mudam: `cartao-nao-autorizado`, `cartao-bloqueado-fatura-vencida` (agora
vindo da inadimplência na bandeira) e `limite-cartao-insuficiente`.

O detalhe da cobrança (`GET /api/v1/cobrancas/{cobrancaId}`) mostra a última recusa com os novos motivos.

## POST /api/v1/faturas/{competencia}/pagar

Sem mudança de contrato. O pagamento não depende da bandeira (FR-024).
