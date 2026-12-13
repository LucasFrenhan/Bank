# Data Model: Notificações para clientes PF e PJ (backend)

**Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md) | **Date**: 2026-12-12

Uma migration por módulo afetado: `notificacoes` (tabela nova), `cobrancas` (coluna nova) e
`cartoes` (coluna nova). Nenhuma chave estrangeira entre schemas: entre módulos, só ids.

## 1. Notificações: `NotificacaoCliente` (nova)

Tabela `notificacoes.notificacoes_cliente`.

| Campo | Coluna | Tipo | Regras |
| --- | --- | --- | --- |
| `Id` | `id` | `uuid` (`NotificacaoClienteId`, UUIDv7) | PK |
| `UsuarioId` | `usuario_id` | `uuid` | destinatário; existe em Identidade (verificado no consumo, FR-013) |
| `Tipo` | `tipo` | `varchar(30)` | `TipoNotificacaoCliente` gravado como texto |
| `Titulo` | `titulo` | `varchar(80)` | não vazio |
| `Mensagem` | `mensagem` | `varchar(300)` | não vazia; sem documento, número de conta ou de cartão (FR-003) |
| `RecursoTipo` | `recurso_tipo` | `varchar(20)` | `transferencia`, `cobranca` ou `fatura` |
| `RecursoId` | `recurso_id` | `uuid` | id no módulo dono; sem FK |
| `EventoId` | `evento_id` | `uuid` (`EventoId`) | evento de origem |
| `CriadoEm` | `criado_em` | `timestamptz` (µs) | |
| `LidaEm` | `lida_em` | `timestamptz NULL` | só muda de nulo para preenchido, uma vez (FR-018) |

**Índices** (R2, R10): `ux_notificacoes_cliente_evento` único em `(evento_id, usuario_id, tipo)`;
`ix_notificacoes_cliente_usuario_criado` em `(usuario_id, criado_em DESC, id DESC)`;
`ix_notificacoes_cliente_nao_lidas` em `(usuario_id) WHERE lida_em IS NULL`;
`ix_notificacoes_cliente_criado` em `(criado_em)`.

**Retenção** (FR-022, R11): visível enquanto `criado_em >= agora - 90 dias`; depois disso,
apagada pela limpeza.

### `TipoNotificacaoCliente`

| Valor | Gatilho | Destinatário | Recurso | Título | Mensagem (exemplo) |
| --- | --- | --- | --- | --- | --- |
| `TransferenciaRecebida` | `transferencia.concluida` | recebedor | `transferencia` | Transferência recebida | Você recebeu R$ 150,00 de Ana Souza. |
| `PagamentoCobrancaAprovado` | `cobranca.paga` | lojista | `cobranca` | Pagamento de cobrança aprovado | A sua cobrança de R$ 89,90 foi paga. |
| `NovaCobranca` | `cobranca.emitida` com destinatário | destinatária (PF) | `cobranca` | Nova cobrança | Loja Exemplo enviou uma cobrança de R$ 250,00 para você aprovar. |
| `FaturaFechada` | `cartoes.fatura-liberada` | titular | `fatura` | Fatura fechada | A fatura de dezembro do cartão final 1234 fechou em R$ 1.234,56, com vencimento em 10/01/2027. |
| `FaturaAVencer` | `cartoes.lembrete-vencimento-gerado` | titular | `fatura` | Fatura perto do vencimento | A fatura do cartão final 1234, de R$ 1.234,56, vence em 10/01/2027. |

Regras de texto: valor em reais no formato `1.234,56` (independe da cultura); nome da outra parte
cortado em `TitularIdentidade.TamanhoMaximoNome` e, ausente, omitido ("Você recebeu R$ 150,00.");
data como `dd/MM/yyyy`; mês da competência por extenso em português, com tabela própria (a
solução roda com `InvariantGlobalization`).

### Comportamento

- `NotificacaoCliente.<Tipo>(...)`: fábricas que montam título e mensagem (R1).
- `MarcarLida(agora)`: `LidaEm ??= agora`.
- Nenhuma outra alteração depois de criada (FR-004).

### `NotificacaoAuditoria` (existente)

Sem mudança de tabela, textos ou consumidores (FR-014).

## 2. Cobranças: `Cobranca` (alterada)

| Campo novo | Coluna | Tipo | Regras |
| --- | --- | --- | --- |
| `DestinatarioUsuarioId` | `destinatario_usuario_id` | `uuid NULL` | definido em `Emitir`, imutável; PF com cartão ativo na emissão (FR-026) |

- **Tipo derivado**: `Direcionada => DestinatarioUsuarioId is not null`; sem coluna `tipo` (R5).
- **Índice**: `ix_cobrancas_destinatario` em `(destinatario_usuario_id, criado_em DESC)
  WHERE destinatario_usuario_id IS NOT NULL` (lista de recebidas da #70; consultas por destinatário).
- **Acesso** (R6): `PodeSerVistaPor(usuario) => !Direcionada || usuario == LojistaUsuarioId ||
  usuario == DestinatarioUsuarioId`.
- **Pagamento**: `MarcarPaga` continua igual; na direcionada, o pagador é sempre o destinatário
  (o caso de uso garante, e o Domain valida: `ArgumentException` se forem diferentes).
- **Estados**: sem mudança (`Pendente` → `Paga` | `Cancelada`; a recusa da bandeira mantém
  `Pendente`). O lojista pode cancelar uma direcionada pendente, como hoje.

### Evento de domínio `CobrancaEmitida` (novo)

Gerado em `Cobranca.Emitir` e gravado pela saída de eventos como `cobranca.emitida` v1
([contracts/eventos.md](contracts/eventos.md)). Leva `EventoId`, `CobrancaId`, `LojistaUsuarioId`,
`LojistaNome`, `DestinatarioUsuarioId?`, `Valor`, `Moeda` (`BRL`) e `OcorridoEm`.

## 3. Cartões: `Fatura` (alterada)

| Campo novo | Coluna | Tipo | Regras |
| --- | --- | --- | --- |
| `LembreteVencimentoEm` | `lembrete_vencimento_em` | `timestamptz NULL` | preenchido uma vez, quando `cartoes.lembrete-vencimento-gerado` é gravado (FR-010) |

- `MarcarLembreteVencimento(agora)`: `LembreteVencimentoEm ??= agora`; só para fatura liberada e
  não paga.
- **Índice**: `ix_faturas_lembrete_pendente` em `(vencimento) WHERE liberada_em IS NOT NULL AND
  paga_em IS NULL AND lembrete_vencimento_em IS NULL`, no estilo do índice de inadimplência que já
  existe (a situação da fatura é derivada, não é coluna).
- **Seleção do lembrete** (R4): liberada e não paga (`SituacaoFatura.Disponivel` no dia),
  `vencimento >= hoje`, `vencimento - hoje <= AntecedenciaLembreteDias` e
  `lembrete_vencimento_em IS NULL`.
- Faturas já liberadas na implantação e dentro da janela recebem o lembrete na primeira rodada.
  Não há notificação retroativa de "fatura fechada".

### `CartoesOptions` (alterada)

`AntecedenciaLembreteDias` (int, padrão 3, de 1 a 10).

### `Cartao` (sem mudança)

"Cartão ativo" (R5, R7): `Estado == Ativo` e validade (`ValidadeAno`/`ValidadeMes`) não vencida no
dia de Brasília. Um cartão por usuário (`ix` único em `usuario_id`).

## 4. Relações entre módulos (só ids)

```text
Identidade.usuarios.id ◄── notificacoes_cliente.usuario_id
                       ◄── cobrancas.destinatario_usuario_id
Transferências / Cobranças / Cartões ──(evento)──► notificacoes_cliente.evento_id
notificacoes_cliente.recurso_id ──► transferencia | cobranca | fatura (id do módulo dono)
```
