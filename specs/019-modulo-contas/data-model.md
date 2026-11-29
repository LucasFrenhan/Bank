# Data Model: Módulo Contas

**Spec**: [spec.md](spec.md) · **Research**: R2, R3, R13

## Entidades do módulo (internas, `Bank.Modulos.Contas.Domain`)

| Entidade | Origem | Mudança |
| --- | --- | --- |
| `Carteira` | `Bank.Domain.Carteiras` | Movida. `Debitar` falha com `ErrosContas.SaldoInsuficiente`. Continua com `UsuarioId` (contrato de Identidade) e `xmin` |
| `Lancamento` | `Bank.Domain.Transferencias` | Movido depois da fase 4. Sem `TransferenciaId`, `FaturaId` e `RecebivelId`; com `TipoOrigem?` e `OrigemId?`. Fábricas: `Abertura` e `DeMovimentacao`; as de transferência, fatura e recebível saem |
| `Banco`, `ContaBancaria`, `ContaExterna`, `ContaExternaId` | `Bank.Domain.Bancos` | Movidos sem mudança |
| `TipoContaBancaria`, `CarteiraId`, `LancamentoId`, `TipoLancamento`, `DirecaoLancamento` | núcleo antigo | Vão para o contrato |

`Lancamento`:

| Campo | Coluna | Regra |
| --- | --- | --- |
| `Id` | `id uuid` PK | UUIDv7 |
| `CarteiraId` | `carteira_id uuid` | FK `fk_lancamentos_carteiras` (mesmo schema) |
| `Tipo` | `tipo varchar(20)` | `ck_lancamentos_tipo` (como hoje) |
| `Direcao` | `direcao varchar(10)` | `ck_lancamentos_direcao` (como hoje) |
| `Valor` | `valor numeric(18,2)` | `> 0` |
| `TipoOrigem` | `tipo_origem varchar(20) NULL` | `ck_lancamentos_tipo_origem`: `Transferencia`, `Fatura` ou `Recebivel` |
| `OrigemId` (`OrigemId?`, identificador tipado) | `origem_id uuid NULL` | sem FK |
| `Descricao` | `descricao varchar(200) NULL` | `Movimentacao.TamanhoMaximoDescricao` |
| `CriadoEm` | `criado_em timestamptz` | |

Restrições de `lancamentos` depois da fase 4 (R3):

- `ck_lancamentos_origem`:
  - abertura ⇔ sem origem;
  - `tipo_origem` e `origem_id` são ambos nulos ou ambos preenchidos;
  - o tipo de origem combina com o tipo (Transferencia ⇔ Transferencia, PagamentoFatura ⇔ Fatura,
    Liquidacao/AntecipacaoRecebivel ⇔ Recebivel), com `IS NOT DISTINCT FROM`.
- `ux_lancamentos_origem` (`tipo_origem`, `origem_id`, `direcao`) com `WHERE origem_id IS NOT NULL`.
  Substitui `ux_lancamentos_fatura_id`, `ux_lancamentos_recebivel_id` e
  `ix_lancamentos_transferencia_id`.
- Continuam: `ix_lancamentos_extrato`, `ux_lancamentos_abertura_por_carteira`,
  `ck_lancamentos_valor_positivo`, `ck_lancamentos_tipo`, `ck_lancamentos_direcao` e o trigger
  `tg_lancamentos_imutavel`, que passa a usar `contas.impedir_alteracao_de_lancamento()`.

## Preenchimento da origem (fase 1)

| `tipo` | `tipo_origem` | `origem_id` |
| --- | --- | --- |
| `Abertura` | `NULL` | `NULL` |
| `Transferencia` | `Transferencia` | `transferencia_id` |
| `PagamentoFatura` | `Fatura` | `fatura_id` |
| `LiquidacaoRecebivel`, `AntecipacaoRecebivel` | `Recebivel` | `recebivel_id` |

O identificador é copiado como está, sem consultar a outra tabela.

## Estados de `lancamentos` em cada fase

| Depois da fase | Colunas de origem | Restrições de origem | Quem o código preenche |
| --- | --- | --- | --- |
| (antes) | `transferencia_id`, `fatura_id`, `recebivel_id` + 3 FKs | `ck_lancamentos_origem_coerente`, `ux_lancamentos_fatura_id`, `ux_lancamentos_recebivel_id` | antigas |
| 1 | antigas + `tipo_origem`, `origem_id` (nulas) | as antigas + `ux_lancamentos_origem` | antigas |
| 2 | idem | idem | antigas e origem |
| 3 | idem | `ck_lancamentos_origem` e `ck_lancamentos_tipo_origem` no lugar de `ck_lancamentos_origem_coerente`; índices antigos e `ux_lancamentos_origem` | origem |
| 4 | só `tipo_origem` e `origem_id` | `ck_lancamentos_origem`, `ck_lancamentos_tipo_origem`, `ux_lancamentos_origem` | origem |

## Banco depois da migração

**Schema `contas`** (`ContasDbContext`, histórico em `contas.__EFMigrationsHistory`):

| Objeto | Observação |
| --- | --- |
| `bancos` | os 5 bancos (dados de semente no modelo do módulo) |
| `carteiras` | `ux_carteiras_usuario_id`, `ux_carteiras_conta_bancaria`, checks; `ck_carteiras_digito_conta` cita `contas.calcular_digito_conta` |
| `lancamentos` | ver acima |
| `contas_externas` | `ck_contas_externas_digito_conta` cita `contas.calcular_digito_conta` |
| `seq_numero_conta_one_bank` | valor atual preservado |
| `calcular_digito_conta(text, text)` | movida de `public` |
| `impedir_alteracao_de_lancamento()` | nova, usada por `tg_lancamentos_imutavel` |

FKs internas que continuam: `fk_carteiras_bancos_codigo_banco`,
`fk_contas_externas_bancos_codigo_banco` e `fk_lancamentos_carteiras`.

**Núcleo antigo (`public`)**, colunas que só guardam o identificador da carteira, com índice e sem
FK:

| Tabela | Coluna | Índice |
| --- | --- | --- |
| `transferencias` | `carteira_origem_id` | `ux_transferencias_…_chave` (prefixo) e `ix_transferencias_origem_criado_em` |
| `transferencias` | `carteira_destino_id` | `ix_transferencias_carteira_destino_id` |
| `cobrancas` | `carteira_destino_id` | `ix_cobrancas_carteira_destino_id` |
| `recebiveis` | `carteira_id` | `ix_recebiveis_carteira_id` |

`impedir_alteracao_de_registro_imutavel()` continua em `public`, só para `tg_transferencias_imutavel`.

## Migrations

| Contexto | Migration | Conteúdo |
| --- | --- | --- |
| núcleo antigo | `AdicionarOrigemAosLancamentos` | fase 1 (R2) |
| núcleo antigo | `DeixarDeExigirColunasAntigasDeOrigem` | fase 3 |
| núcleo antigo | `RemoverColunasAntigasDeOrigem` | fase 4 |
| núcleo antigo | `RemoverDependenciasDeContas` | 4 FKs para `carteiras`; editada para não apagar tabelas, sequência nem semente (R13) |
| Contas | `LinhaDeBase` | vazia |
| Contas | `MoverParaSchemaContas` | tabelas, sequência, função de dígito, trigger e checks qualificados (R13) |
