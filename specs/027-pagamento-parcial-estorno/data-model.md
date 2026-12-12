# Data Model: Pagamento parcial de fatura e estorno de compra

**Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md)

Valores em `numeric(18,2)`, moeda BRL. Entre módulos, só identificadores.

## 1. Cartões (`cartoes`)

### `faturas` (alterada)

| Coluna | Tipo | Regra |
| --- | --- | --- |
| `debitos` | numeric not null | nova; compras, saldo anterior, juros e créditos transferidos, menos abatimentos; preenchida com `total` |
| `creditos` | numeric not null default 0 | nova; créditos na fatura |
| `juros_lancados` | numeric not null default 0 | nova; parte de `debitos` que é juros |
| `valor_liberado` | numeric null | nova; principal quitado no pagamento |
| `encerrada_em` | timestamptz null | nova; fechou sem valor a pagar |
| `total` | numeric | passa a ser `max(0, debitos − creditos)` |

Checks:

- `total = GREATEST(0, debitos - creditos)` e `juros_lancados BETWEEN 0 AND debitos`;
- `encerrada_em` exige `paga_em` e `liberada_em` nulos e `total = 0`;
- `ck_faturas_pagamento_coerente`: o grupo de pagamento passa a ter 7 colunas (com `valor_liberado`);
  `valor_pago = total + juros` vira `valor_pago > 0 AND valor_pago <= total + juros AND
  valor_liberado BETWEEN 0 AND valor_pago`; sem `liberada_em` (adiantamento) continua exigindo o total.

`ix_faturas_nao_liberadas` e `ux_faturas_nao_paga_por_competencia` ganham `encerrada_em IS NULL`.

```text
Aberta ─► Fechada ─┬─(apuração, total > 0)─► Disponivel ─► Vencida
  │                └─(apuração, total = 0)─► Encerrada        │
  └─(adiantar)──► Paga ◄──────(pagar do mínimo ao total)──────┘
                  parcial = valor_pago < total + juros
```

### `lancamentos_fatura` (alterada; imutável)

| Coluna | Tipo | Regra |
| --- | --- | --- |
| `tipo` | varchar(20) not null default `Compra` | R3 |
| `compra_id` | uuid null | obrigatória, exceto em `SaldoAnterior` e `JurosSaldoAnterior` |
| `estorno_id` | uuid null | obrigatória em `Estorno` e nos créditos |
| `fatura_origem_id` | uuid null | obrigatória em `SaldoAnterior` e `JurosSaldoAnterior` |
| `lancamento_origem_id` | uuid null | crédito de que a sobra veio |
| `taxa_percentual` | numeric(5,2) null | só em `JurosSaldoAnterior` |
| `valor_juros` | numeric not null default 0 | parte do valor que é juros |
| `valor` | numeric | `> 0`, ou `< 0` em `Estorno` e `CreditoEstorno` |

Índices únicos:

- `(compra_id, numero_parcela) WHERE tipo = 'Compra'`;
- `(estorno_id, numero_parcela) WHERE tipo IN ('Estorno', 'CreditoEstorno') AND lancamento_origem_id
  IS NULL`: cada parcela é estornada uma vez;
- `(lancamento_origem_id, tipo)` e `(fatura_origem_id, tipo)`.

"Quanto falta" e as compras legadas passam a olhar só `tipo = 'Compra'`; compra com estorno aprovado
não tem "quanto falta".

### `estornos` (nova)

| Coluna | Regra |
| --- | --- |
| `id` | `EstornoId` (UUIDv7) |
| `compra_id`, `cobranca_id` | compra e referência da cobrança |
| `origem` | `Cobrador`, `Bandeira` |
| `estado` | `AguardandoBandeira`, `Aprovado`, `Recusado`, `Expirado` |
| `chave_idempotencia` | nula na origem `Bandeira` |
| `estorno_bandeira_id` | nulo até a bandeira aceitar |
| `valor` | total da compra com juros |
| `motivo` | só na recusa |
| `solicitado_em`, `enviado_em`, `decidido_em` | |

Índices: único `(compra_id) WHERE estado IN ('AguardandoBandeira', 'Aprovado')` (FR-014); único
`(compra_id, chave_idempotencia)`; `(enviado_em) WHERE estado = 'AguardandoBandeira'`.

```text
AguardandoBandeira ─► Aprovado
        ├──► Recusado
        └──► Expirado ──(aprovação tardia)──► Aprovado
```

### `avisos_estorno` (nova)

`aviso_id` (PK), `tipo`, `autorizacao_bandeira_id`, `estorno_bandeira_id`, `resultado` (`Aplicado`,
`Ignorado`, `CompraDesconhecida`), `recebido_em`.

## 2. Cobranças (`cobrancas`)

### `recebiveis` (alterada)

`suspenso_em` timestamptz null (só com `Pendente`); `situacao` ganha `Cancelado`. Coerência:
`recebido_em` é nulo em `Pendente` e `Cancelado`. `ix_recebiveis_devidos` ganha `suspenso_em IS NULL`.

### `estornos_cobranca` (nova)

| Coluna | Regra |
| --- | --- |
| `estorno_id` | PK; id do estorno em Cartões, sem FK |
| `cobranca_id`, `recebivel_id` | FK no próprio schema |
| `forma` | `RecebivelSuspenso`, `DebitoCarteira` |
| `valor` | debitado ou devido; zero na suspensão |
| `debito_id`, `devolucao_id`, `debito_tardio_id` | ids de origem no razão (R8) |
| `criado_em`, `concluido_em` | |

A cobrança continua `Paga`; o estado do estorno vem do contrato de Cartões.

## 3. Contas (`contas`)

- `dividas` (nova): `id` (`DividaId`), `carteira_id`, `tipo_origem`, `origem_id`, `valor_original`,
  `valor_restante` (0 ≤ restante ≤ original), `criada_em`, `quitada_em` (preenchida se e só se o
  restante for 0). Único `(tipo_origem, origem_id)`; índice `(carteira_id, criada_em) WHERE quitada_em
  IS NULL`.
- `pagamentos_divida` (nova, imutável): `id` (`PagamentoDividaId`), `divida_id`, `valor`, `pago_em`.
- `lancamentos`: os checks passam a aceitar os tipos abaixo.

| `TipoLancamento` | Direção | `TipoOrigem` |
| --- | --- | --- |
| `EstornoCompra` | Saída | `Estorno` |
| `DevolucaoEstorno` | Entrada | `Estorno` |
| `QuitacaoDivida` | Saída | `Divida` (origem = id do pagamento) |

## 4. Bandeira (`bandeira`)

- `estornos`: `id`, `autorizacao_id`, `origem` (`emissor`, `operador`), `chave_idempotencia`,
  `situacao` (`pendente`, `aprovado`, `recusado`), `motivo`, `criado_em`, `decidido_em`. Único
  `(autorizacao_id) WHERE situacao IN ('pendente', 'aprovado')`.
- `avisos_estorno`: `id`, `estorno_id` (único), `recebido_em` nulo até o emissor confirmar.
- `liberacoes_limite`: PK `(cartao_id, liberacao_id)`, `valor`, `recebida_em`.
- `pagamentos_fatura`: `valor_liberado >= 0`.

## 5. Fluxos (uma transação cada)

| Fluxo | Bloqueia | Escreve |
| --- | --- | --- |
| Pagamento parcial | cartão → carteira | fatura paga; saldo anterior e juros; débito; `fatura-paga` |
| Pedido de estorno | cobrança → recebível → cartão → carteira | estorno; suspensão ou débito; `estorno-solicitado` |
| Estorno aprovado | cobrança → recebível → cartão → carteira | estorno; lançamentos; recebível, débito ou dívida; `limite-liberado`; aviso |
| Recusado ou expirado | idem | estorno; recebível ou devolução; aviso |
| Apuração (rotina) | cartão | transferência de crédito; liberar ou encerrar; `limite-liberado` |
| Crédito em carteira | carteira | lançamento; quitação de dívidas |

## 6. Configuração

| Chave | Padrão |
| --- | --- |
| `Cartoes:PagamentoMinimoPercentual` | 30 |
| `Cartoes:JurosSaldoAnteriorMensalPercentual` | 15 |
| `Cartoes:PrazoEstornoDias` | 30 |
| `Cartoes:Estorno:ExpiraApos` | 48 h |
| `Cartoes:Estorno:IntervaloAvisos` | 30 s |
| `Bandeira:Estorno:AprovacaoAutomaticaApos` | 24 h (1 min em desenvolvimento) |
| `Autenticacao:Operador:Chaves` (bandeira) | obrigatória, fora do repositório |
