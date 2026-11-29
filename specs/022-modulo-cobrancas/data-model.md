# Data Model: Módulo Cobranças

**Feature**: [spec.md](spec.md) · **Pesquisa**: [research.md](research.md)

Nenhuma coluna, índice, check ou regra muda. O que muda é o dono (módulo Cobranças, `CobrancasDbContext`)
e o schema (`public` → `cobrancas`).

## Entidades

### Cobrança (`cobrancas.cobrancas`)

| Campo | Tipo | Regra |
| --- | --- | --- |
| `id` | `uuid` (`CobrancaId`, contrato) | PK, UUIDv7 |
| `codigo` | `varchar(8)` | único (`ux_cobrancas_codigo`), `^[2-9A-HJKMNP-TV-Z]{8}$` |
| `lojista_usuario_id` | `uuid` (`UsuarioId`) | índice `ix_cobrancas_lojista` (com `criado_em`, `id`); sem FK |
| `carteira_destino_id` | `uuid` (`CarteiraId`) | índice; sem FK |
| `valor` | `numeric(18,2)` | `> 0` |
| `descricao` | texto | regra de `DescricaoCobranca` |
| `status` | texto | `Pendente`, `Paga`, `Cancelada` |
| `pagador_usuario_id`, `codigo_bandeira`, `ultimos_digitos_cartao`, `codigo_autorizacao`, `paga_em` | — | todos preenchidos se e só se `Paga`; bandeira com índice e sem FK |
| `cancelada_em` | `timestamptz` | preenchido se e só se `Cancelada` |
| `ultima_recusa_motivo`, `ultima_recusa_em` | — | juntos; motivo em `CartaoNaoAutorizado`, `FaturaVencida`, `LimiteInsuficiente` |
| `criado_em` | `timestamptz` | — |

**Estados**: `Pendente → Paga` (pagamento aprovado, com bloqueio da cobrança) e
`Pendente → Cancelada` (cancelamento pelo lojista). A recusa da bandeira mantém `Pendente` e atualiza
a última recusa.

### Recebível (`cobrancas.recebiveis`)

| Campo | Tipo | Regra |
| --- | --- | --- |
| `id` | `uuid` (`RecebivelId`, interno) | PK |
| `cobranca_id` | `uuid` (`CobrancaId`) | único (`ux_recebiveis_cobranca_id`); FK interna `fk_recebiveis_cobrancas` (Restrict) |
| `lojista_usuario_id` | `uuid` | índice `ix_recebiveis_lojista`; sem FK |
| `carteira_id` | `uuid` | índice; sem FK |
| `valor_bruto`, `taxa`, `valor_liquido` | `numeric(18,2)` | `valor_liquido = valor_bruto - taxa`, positivos |
| `data_prevista` | `date` | 30 dias úteis após a compra; índice parcial `ix_recebiveis_devidos` (`Pendente`) |
| `situacao` | texto | `Pendente`, `Liquidado`, `Antecipado`, coerente com `recebido_em` e `taxa` |
| `chave_idempotencia` | `uuid` | única por lojista quando não nula (`ux_recebiveis_chave`) |
| `criado_em`, `recebido_em` | `timestamptz` | — |

**Estados**: `Pendente → Liquidado` (rotina diária, taxa zero) e `Pendente → Antecipado` (antecipação,
taxa de 2%). As duas creditam a carteira pelo contrato de Contas, no mesmo commit.

**Criação**: na mesma transação em que a cobrança fica paga (FR-011).

## Evento `cobranca.paga` v1

Formato em [contracts/contrato-publico-cobrancas.md](contracts/contrato-publico-cobrancas.md). Gravado em
`public.outbox_eventos` pela `ISaidaDeEventos`, no commit do pagamento. Tabela, fila e publicador são
do núcleo antigo.

## Banco depois da migração

| Schema | Tabelas | Dono |
| --- | --- | --- |
| `cobrancas` | `cobrancas`, `recebiveis`, `__EFMigrationsHistory` | módulo Cobranças |
| `public` | `outbox_eventos`, `eventos_processados`, `notificacoes_auditoria`, `__EFMigrationsHistory` | núcleo antigo (Notificações, #61) |
| `identidade`, `contas`, `transferencias`, `cartoes` | sem mudança | módulos das specs 018 a 021 |

Nenhuma FK sai de `cobrancas` para outro schema. A função
`public.impedir_alteracao_de_registro_imutavel()` continua sem trigger (spec 021).
