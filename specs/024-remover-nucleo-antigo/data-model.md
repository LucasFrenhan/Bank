# Data Model: Remover o núcleo antigo

**Spec**: [spec.md](spec.md) · **Research**: [research.md](research.md) (R5 a R9)

Nenhuma entidade de negócio muda. Mudam o lugar de duas tabelas técnicas, o histórico de
migrations de cada contexto e o conteúdo do schema `public`.

## Entidades técnicas da mensageria

Mapeamento sem mudança de colunas, tipos, chaves ou índices. Só muda o schema.

### `mensageria.outbox_eventos` (antes `public.outbox_eventos`)

| Coluna | Tipo | Regra |
| --- | --- | --- |
| `id` | `uuid` | PK `pk_outbox_eventos` (`EventoId`), sem geração no banco |
| `tipo` | `character varying(100)` | obrigatório |
| `versao` | `integer` | obrigatório |
| `payload` | `jsonb` | obrigatório |
| `ocorrido_em` | `timestamp with time zone` | obrigatório |
| `publicado_em` | `timestamp with time zone` | nulo = pendente |
| `trace_parent` | `character varying(55)` | opcional |
| `trace_state` | `character varying(512)` | opcional |

Índice parcial `ix_outbox_eventos_pendentes (ocorrido_em)` com filtro `publicado_em IS NULL`.

Ciclo de vida, igual ao de hoje: gravado pendente no commit da operação (`ISaidaDeEventos`),
reservado com `FOR UPDATE SKIP LOCKED` pelo despachante, `publicado_em` preenchido depois da
confirmação do broker.

### `mensageria.eventos_processados` (antes `public.eventos_processados`)

| Coluna | Tipo | Regra |
| --- | --- | --- |
| `evento_id` | `uuid` | PK composta `pk_eventos_processados`, sem geração no banco |
| `nome_consumidor` | `character varying(100)` | PK composta; igual a `AssinaturaDeEventos.NomeConsumidor` |
| `processado_em` | `timestamp with time zone` | obrigatório |

Inserida com `ON CONFLICT DO NOTHING` na transação do consumo: 1 linha = processar, 0 =
duplicado.

Os mapeamentos (`EventoOutboxConfiguracao` e `EventoProcessadoConfiguracao`) são copiados sem
mudança; só o schema padrão do contexto muda.

## Histórico de migrations por contexto

| Contexto | Tabela de histórico | Na `main` (antes) | Depois |
| --- | --- | --- | --- |
| Mensageria | `mensageria.__EFMigrationsHistory` | não existia; as 21 do núcleo em `public.__EFMigrationsHistory` | `Inicial` |
| Identidade | `identidade.__EFMigrationsHistory` | `LinhaDeBase`, `MoverParaSchemaIdentidade` | `Inicial` |
| Contas | `contas.__EFMigrationsHistory` | `LinhaDeBase`, `MoverParaSchemaContas` | `Inicial` |
| Transferências | `transferencias.__EFMigrationsHistory` | `LinhaDeBase`, `MoverParaSchemaTransferencias` | `Inicial` |
| Cartões | `cartoes.__EFMigrationsHistory` | `LinhaDeBase`, `MoverParaSchemaCartoes` | `Inicial` |
| Cobranças | `cobrancas.__EFMigrationsHistory` | `LinhaDeBase`, `MoverParaSchemaCobrancas` | `Inicial` |
| Notificações | `notificacoes.__EFMigrationsHistory` | `LinhaDeBase`, `MoverParaSchemaNotificacoes` | `Inicial` |

Os ids completos (com timestamp) da coluna "Na `main`" ficam em `HistoricoDaMain` de cada contexto
(research R8), copiados dos arquivos de migration em `1918b2e`.

Transições de estado (contrato em
[contracts/migracoes-na-inicializacao.md](contracts/migracoes-na-inicializacao.md)):

```text
Vazio ──MigrateAsync──────────────────────────────► Atual
Na main ──conversão (transação única)──► Atual ──MigrateAsync (nada pendente)──► Atual
Desatualizado / misto ──► falha na partida, nada muda
```

## Schema `public` depois da migração

| Objeto | Na `main` | Depois |
| --- | --- | --- |
| `outbox_eventos` | tabela | movida para `mensageria` |
| `eventos_processados` | tabela | movida para `mensageria` |
| `__EFMigrationsHistory` | 21 linhas do núcleo antigo | removida (por `AssumirOutboxDoNucleoAntigo.sql`) |
| `impedir_alteracao_de_registro_imutavel()` | função sem trigger | removida |

Depois da migração, `public` fica sem nenhum objeto de aplicação (SC-005). Extensões e o próprio
schema `public`, criados pelo PostgreSQL, continuam.

## Objetos criados por SQL nas `Inicial`

| Contexto | Arquivo `.sql` | Objetos |
| --- | --- | --- |
| Contas | `Procedures/CriarFuncaoDigitoConta.sql` (antes das tabelas) | `contas.calcular_digito_conta(text, text)` |
| Contas | `Procedures/ProtegerLancamentosEmContas.sql` | `contas.impedir_alteracao_de_lancamento()`, `tg_lancamentos_imutavel` |
| Transferências | `Procedures/ProtegerTransferencias.sql` | função de Transferências e `tg_transferencias_imutavel` |
| Cartões | `Procedures/ProtegerRegistrosDeCartao.sql` | função de Cartões e os três triggers de imutabilidade |

Os corpos são os que estão no banco da `main` (os `.sql` atuais dos módulos). A comparação de
estrutura do FR-020a confirma.

## Dados semeados

Gerados pelo `HasData` dos modelos: `contas.bancos` e `cartoes.bandeiras`. A comparação inclui o
conteúdo dessas tabelas.
