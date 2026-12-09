# Data Model: Parcelamento de compras e adiantamento de fatura

**Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md)

Tudo no schema `cartoes` (módulo Cartões). Cobranças e a bandeira não mudam de estrutura (R7, R8).
Valores em `numeric(18,2)` e moeda `BRL` (Princípio IV). Migration: `Parcelamento` (R11).

## 1. Value objects (Domain, sem tabela)

### `PlanoParcelamento`

| Campo | Tipo | Regra |
| --- | --- | --- |
| `Valor` | decimal | valor da cobrança, > 0, até 2 casas |
| `Parcelas` | int | 1..24 |
| `JurosPercentual` | decimal | `max(0, Parcelas − 12) × 2` |
| `Total` | decimal | `Valor + Round(Valor × JurosPercentual / 100, 2, ToEven)` |
| `ValorDemaisParcelas` | decimal | `Truncate(Total / Parcelas)` ao centavo |
| `ValorPrimeiraParcela` | decimal | `Total − ValorDemaisParcelas × (Parcelas − 1)` |

- `Criar(valor, parcelas)` → `Resultado<PlanoParcelamento>`; erro de validação no campo `parcelas`
  se `Parcelas` estiver fora de 1..24 ou se `ValorDemaisParcelas < 30,00` com `Parcelas > 1`
  (FR-002, FR-005).
- `ValorDaParcela(n)`: a 1ª ou as demais.
- Invariantes verificadas em teste: soma = `Total`; `ValorPrimeiraParcela ≥ ValorDemaisParcelas`;
  nenhuma parcela < 30,00 quando `Parcelas > 1`.

### `OpcoesParcelamento`

`Para(valor)` → lista dos `PlanoParcelamento` válidos de 1 a 24, em ordem. Para valor < 60,00 a
lista é só `[1]`.

### `CompetenciaFatura` (existente)

Ganha `Somar(int meses)`: a competência da parcela N é `CompetenciaFatura.De(dataCompra).Somar(N − 1)`
(FR-009).

## 2. `faturas` (alterada)

| Coluna | Tipo | Mudança |
| --- | --- | --- |
| `sequencia` | smallint not null default 1 | **nova** (R4) |
| demais | | sem mudança |

Índices e restrições:

| Nome | Antes | Depois |
| --- | --- | --- |
| `ux_faturas_cartao_competencia` | único `(cartao_id, competencia)` | **removido** |
| `ux_faturas_cartao_competencia_sequencia` | | único `(cartao_id, competencia, sequencia)` |
| `ux_faturas_nao_paga_por_competencia` | | único `(cartao_id, competencia) WHERE paga_em IS NULL` (FR-019) |
| `ix_faturas_nao_liberadas` | `fechamento WHERE liberada_em IS NULL` | `fechamento WHERE liberada_em IS NULL AND paga_em IS NULL` |
| `ck_faturas_pagamento_coerente` | `paga_em` exige `liberada_em` | `paga_em` exige `liberada_em` **ou** `dias_atraso = 0 AND juros = 0` (adiantamento) |
| `ck_faturas_sequencia` | | `sequencia >= 1` |

### Situação (derivada, sem coluna)

```text
              lançamento de parcela/compra
                      │
   (criada) ──► Aberta ──(hoje > fechamento)──► Fechada ──(rotina: liberar)──► Disponível ──(hoje > vencimento)──► Vencida
                  │                                                              │                                  │
                  └──(adiantar: pagar com total > 0 e sem vencida)──► Paga ◄─────┴──────────(pagar)─────────────────┘
                                                (Adiantada = PagaEm ≠ nulo e LiberadaEm = nulo)
```

- `Aberta` cobre a fatura do ciclo atual e as futuras.
- `Paga` é terminal: não recebe lançamento, não é liberada, não vence, não gera juros nem aviso de
  inadimplência (FR-018).
- Uma compra ou parcela cuja competência só tem fatura paga abre a sequência seguinte, que segue o
  ciclo normal.

### Métodos do agregado

| Método | Mudança |
| --- | --- |
| `Abrir(cartao, competencia, sequencia, agora)` | recebe a sequência |
| `Lancar(compra, numeroParcela, valor, agora)` | lança uma parcela; recusa fatura liberada **ou paga** |
| `Pagar(hoje, taxa, chave, agora, existeVencida)` | aceita `Aberta` com `Total > 0` e `!existeVencida` (sem juros); erros `fatura-nao-disponivel` (zero, fechada) e `fatura-vencida-pendente` |
| `Liberar` | recusa fatura paga |
| `Adiantada` | propriedade derivada |
| `PodeAdiantar(hoje, existeVencida)` | `{ disponivel, motivo }` para a consulta (FR-016a) |

## 3. `compras_cartao` (alterada)

| Coluna | Tipo | Mudança |
| --- | --- | --- |
| `valor` | numeric(18,2) | sem mudança: valor da cobrança (o que o cobrador recebe) |
| `parcelas` | smallint not null default 1 | **nova** |
| `juros_percentual` | numeric(5,2) not null default 0 | **nova** |
| `total` | numeric(18,2) not null | **nova**, preenchida com `valor` (R11): total com juros, reservado na bandeira |
| `fatura_id` | uuid | sem mudança: fatura da parcela 1 |

`ck_compras_cartao_parcelas`: `parcelas BETWEEN 1 AND 24 AND total >= valor AND juros_percentual >= 0`.

`CompraCartao.De(...)` recebe o `PlanoParcelamento`. A compra continua imutável.

## 4. `autorizacoes_cartao` (alterada)

| Coluna | Tipo | Mudança |
| --- | --- | --- |
| `parcelas` | smallint not null default 1 | **nova**: quantidade pedida (aprovada ou recusada) |
| `total` | numeric(18,2) not null | **nova**, preenchida com `valor`: valor enviado à bandeira |

Servem para a repetição idempotente (`ObterAprovadoPorChaveAsync`) e para a divergência de parcelas
(R7).

## 5. `lancamentos_fatura` (alterada)

| Coluna | Tipo | Mudança |
| --- | --- | --- |
| `numero_parcela` | smallint not null default 1 | **nova** |
| `quantidade_parcelas` | smallint not null default 1 | **nova** |
| `valor` | numeric(18,2) | valor **desta parcela** (na compra à vista, o valor da compra) |

| Nome | Antes | Depois |
| --- | --- | --- |
| `ux_lancamentos_fatura_compra_id` | único `(compra_id)` | **removido** |
| `ux_lancamentos_fatura_compra_parcela` | | único `(compra_id, numero_parcela)` |
| `ck_lancamentos_fatura_parcela` | | `numero_parcela BETWEEN 1 AND quantidade_parcelas AND quantidade_parcelas <= 24` |

Lançamentos continuam imutáveis (FR-012).

## 6. Relações

```text
cartoes 1 ── * faturas (cartao_id, competencia, sequencia)
cartoes 1 ── * compras_cartao ── 1 autorizacoes_cartao
compras_cartao 1 ── 1..24 lancamentos_fatura ── * ── 1 faturas
compras_cartao.cobranca_id ──► Cobranças (só identificador, sem FK)
```

## 7. Fluxos de escrita (todos com o cartão bloqueado)

| Fluxo | Escreve |
| --- | --- |
| Aprovação parcelada | `autorizacoes_cartao` + `compras_cartao` + N × (`faturas` abertas ou criadas, `lancamentos_fatura`, `UPDATE faturas.total`) + outbox `cartoes.compra-registrada` (valor = total) |
| Recusa | só `autorizacoes_cartao` (nenhum lançamento, FR-011) |
| Adiantamento | `UPDATE faturas` (paga) + débito em Contas (mesma transação) + outbox `cartoes.fatura-paga` |
| Rotina diária | libera faturas fechadas não pagas; lança compras legadas sem lançamento |

## 8. Configuração

Nenhuma opção nova. As regras de parcelamento são constantes do Domain (R3).
