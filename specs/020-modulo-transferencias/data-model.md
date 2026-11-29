# Data Model: Módulo Transferências

**Spec**: [spec.md](spec.md) | **Pesquisa**: [research.md](research.md)

Nenhuma coluna, índice ou regra de negócio muda. O que muda é o dono e o schema.

## Transferência (módulo, interna)

Tabela `transferencias.transferencias` (hoje `public.transferencias`).

| Coluna | Tipo | Regra |
| --- | --- | --- |
| `id` | `uuid` | PK `pk_transferencias`, UUIDv7 (`TransferenciaId`, no contrato) |
| `chave_idempotencia` | `uuid` | obrigatória; única por origem (`ux_transferencias_origem_chave`) |
| `carteira_origem_id` | `uuid` | `CarteiraId` de Contas, **sem FK** |
| `carteira_destino_id` | `uuid` | `CarteiraId` de Contas, **sem FK**, índice `ix_transferencias_carteira_destino_id` |
| `valor` | `numeric(18,2)` | `ck_transferencias_valor_positivo` (`valor > 0`) |
| `descricao` | `varchar(200)` | opcional |
| `status` | `varchar(20)` | `ck_transferencias_status` (`'Concluida'`) |
| `criado_em` | `timestamptz` | índice `ix_transferencias_origem_criado_em` (com a origem), para o limite diário |

Outras restrições: `ck_transferencias_origem_diferente_destino`.

**Imutabilidade**: trigger `tg_transferencias_imutavel` (`BEFORE UPDATE OR DELETE`), com a função
`transferencias.impedir_alteracao_de_transferencia()` (research R11). A função
`public.impedir_alteracao_de_registro_imutavel()` continua para os triggers de Cartões.

**Histórico de migrations**: `transferencias.__EFMigrationsHistory`, com `LinhaDeBase` (vazia) e
`MoverParaSchemaTransferencias`.

## Limites de transferência (módulo, interno, configuração)

`Transferencias:Limites:PessoaFisica:{PorOperacao,Diario}`, validados na inicialização da API:
maiores que zero, até 2 casas, diário não menor que o por operação. `null` = sem limite. O limite
diário soma as transferências enviadas no dia de Brasília (`CalendarioBrasilia`, agora no Shared
Kernel).

## Evento `transferencia.concluida` v1 (contrato)

Formato em [contracts/contrato-publico-transferencias.md](contracts/contrato-publico-transferencias.md).
Gravado em `public.outbox_eventos` (tabela do núcleo antigo, sem mudança) pela `ISaidaDeEventos`, na
mesma transação da transferência.

| Coluna do outbox | Valor |
| --- | --- |
| `id` | `EventoId` do evento |
| `tipo` | `transferencia.concluida` |
| `versao` | `1` |
| `payload` (`jsonb`) | JSON do `TransferenciaConcluidaV1` |
| `ocorrido_em` | instante da transferência |
| `trace_parent` / `trace_state` | contexto W3C ativo na gravação |

## Shared Kernel (novos tipos)

| Tipo | Onde | Conteúdo |
| --- | --- | --- |
| `CalendarioBrasilia`, `DiaBrasilia` | `Bank.SharedKernel.Calendario` | movidos sem mudança |
| `ValorMonetario` | `Bank.SharedKernel` | ex-`ValorTransferencia`: ≥ R$ 0,01, até 2 casas, ≤ `numeric(18,2)`; campo `valor` |
| `EventoDeIntegracao` | `Bank.SharedKernel.Aplicacao` | id, tipo, versão, payload JSON, instante |
| `ISaidaDeEventos` | `Bank.SharedKernel.Aplicacao` | `Adicionar(EventoDeIntegracao)` na unidade em andamento |
| `ErrosIdempotencia.Titulos` | `Bank.SharedKernel.Aplicacao` | título de `idempotencia-divergente` |
| `EndpointsIdempotentes` | `Bank.SharedKernel.Web` | `CabecalhoIdempotencia`, `ComChaveIdempotencia` |

## Núcleo antigo depois da extração

- `BankDbContext` sem `Transferencias` e sem o conversor de `TransferenciaId`.
- `Cobranca` usa `ValorMonetario` e `DescricaoCobranca` (nova, mesmas regras de normalização).
- `NotificacaoTransferencia` usa `TransferenciaId` do contrato.
- `outbox_eventos` e `eventos_processados` continuam em `public` (fora de escopo).

## Banco depois da migração

```text
public          núcleo antigo: cartões, faturas, cobranças, recebíveis, notificações, outbox, eventos processados
identidade      usuários, sessões (spec 018)
contas          carteiras, lançamentos, bancos, contas externas (spec 019)
transferencias  transferencias (esta spec)
```

Nenhuma FK entre schemas. Referências entre módulos guardam só o identificador tipado.
