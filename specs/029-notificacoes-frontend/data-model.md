# Data Model: Área de notificações para PF e PJ (frontend)

**Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md)

Nenhuma tabela, coluna ou migration nova. O backend ganha um tipo público em Cartões e campos de
leitura na resposta de Notificações; o frontend ganha estado em memória.

## Backend

### `ReferenciaFatura` (Cartões, contrato público, novo)

Identificador público da fatura, no padrão de `ReferenciaCobranca`:
`readonly record struct ReferenciaFatura(Guid Valor) : IIdentificador<ReferenciaFatura>`.

### `LocalizacaoFatura` (Cartões, contrato público, novo)

| Campo | Tipo | Regra |
| --- | --- | --- |
| `Fatura` | `ReferenciaFatura` | a fatura pedida |
| `Competencia` | `string` | `AAAA-MM`, a competência da fatura |
| `Sequencia` | `int` | ≥ 1; 2 em diante para a fatura adiantada da mesma competência |

Lido de `Fatura` (Cartões) pela chave primária, sem rastreamento. Só faturas de cartões do titular
informado; as outras ficam fora do resultado.

### Notificação: recurso na resposta (Notificações, leitura)

| Campo | Tipo | Regra |
| --- | --- | --- |
| `recurso.tipo` | `string` | como na spec 028 |
| `recurso.id` | UUID | como na spec 028 |
| `recurso.competencia` | `string?` | só em `fatura`: `AAAA-MM`; nulo nos outros tipos ou se a fatura não for localizada |
| `recurso.sequencia` | `int?` | só em `fatura`: ≥ 1; nulo como acima |

Nada é gravado: a entidade `NotificacaoCliente` não muda. A localização acontece na Application de
Notificações, em lote, depois da leitura da página (e da notificação marcada como lida).

## Frontend

### `Notificacao` (tipo gerado de `NotificacaoResposta`)

`notificacaoId`, `tipo`, `titulo`, `mensagem`, `recurso` (acima), `criadoEm`, `lidaEm`. Não lida ⇔
`lidaEm === null`. `tipo` e `recurso.tipo` são tratados como `string`: valores desconhecidos não
quebram a tela (FR-017).

### Destino (derivado; `notificacoes/destino.ts`)

`destinoDe(notificacao): string | null`, pela tabela de [research R5](research.md#r5-abrir-uma-notificação-fr-014-a-fr-018).
`null` = sem navegação.

### Contagem de não lidas (`ProvedorNotificacoes`)

| Estado | Sino |
| --- | --- |
| `desconhecida` (antes da 1ª resposta ou após falha) | sem número; nome "Notificações" |
| `0` | sem número; nome "Notificações, nenhuma não lida" |
| `1..99` | o número; nome "Notificações, N não lida(s)" |
| `> 99` | "99+"; nome com o número exato |

Transições: consulta ao montar o sino → a cada 30 s com a aba visível → ao voltar à aba → depois de
marcar uma ou todas. Uma falha volta a `desconhecida` sem mensagem. A primeira resposta da página
não gera anúncio; as mudanças seguintes geram um anúncio cada.

### Painel

Estados: `fechado` → `aberto/carregando` → `aberto/pronto` (até 5 itens) · `aberto/vazio` ·
`aberto/erro` ("Tentar de novo" consulta de novo). Abrir sempre consulta de novo; fechar descarta a
lista.

### Página `/notificacoes`

| Parâmetro | Valores | Padrão |
| --- | --- | --- |
| `situacao` | `nao-lidas`; outro valor é ignorado | todas |
| `pagina` | inteiro ≥ 1 | 1 |

Estados: carregando · pronto · vazio "Todas" · vazio "Não lidas" (com "Ver todas") · erro com
"Tentar de novo". "Marcar todas" aparece com contagem > 0 ou, com a contagem desconhecida, quando a
página mostra alguma não lida.
