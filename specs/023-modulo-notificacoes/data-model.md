# Data Model: Módulo Notificações

**Feature**: [spec.md](spec.md) · **Pesquisa**: [research.md](research.md)

Nenhuma coluna, índice, check ou regra muda. Mudam o dono (módulo Notificações,
`NotificacoesDbContext`) e o schema (`public` → `notificacoes`).

## Entidades

### Notificação de auditoria (`notificacoes.notificacoes_auditoria`)

| Campo | Tipo | Regra |
| --- | --- | --- |
| `id` | `uuid` (`NotificacaoAuditoriaId`, interno) | PK `pk_notificacoes_auditoria`, UUIDv7 |
| `evento_id` | `uuid` (`EventoId`, Shared Kernel) | com `tipo`, único (`ux_notificacoes_auditoria_evento_tipo`) |
| `usuario_destino_id` | `uuid` (`UsuarioId`, contrato de Identidade) | índice `ix_notificacoes_auditoria_usuario_destino_id`; sem FK |
| `tipo` | `varchar(30)` | `comprovante_envio`, `aviso_credito`, `comprovante_cobranca`, `cobranca_paga` (`ck_notificacoes_auditoria_tipo`) |
| `canal` | `varchar(30)` | `simulado` (`ck_notificacoes_auditoria_canal`) |
| `mensagem` | `varchar(500)` | texto gerado pela entidade; sem descrição nem dados de cartão |
| `criado_em` | `timestamptz` | instante do consumo |

**Estados**: nenhum. O registro é imutável e criado só pelas fábricas da entidade:

| Evento | Fábrica | Destinatário | Texto |
| --- | --- | --- | --- |
| `transferencia.concluida` | `ComprovanteEnvio` | pagador | `Você enviou R$ {valor}[ para {recebedor}].` |
| `transferencia.concluida` | `AvisoCredito` | recebedor | `Você recebeu R$ {valor}[ de {pagador}].` |
| `cobranca.paga` | `ComprovanteCobranca` | pagador | `Você pagou R$ {valor}[ para {lojista}] no cartão de crédito.` |
| `cobranca.paga` | `CobrancaPaga` | lojista | `A sua cobrança de R$ {valor} foi paga.` |

Valor em formato brasileiro (`1.234,56`) sem depender da cultura do processo. Nome ausente ou em
branco omite o trecho entre colchetes.

### Evento processado (`public.eventos_processados`, núcleo antigo)

Sem mudança: chave (`evento_id`, `nome_consumidor`), gravado por `RegistrarEventoProcessado.sql` com
`ON CONFLICT DO NOTHING`. Nomes de consumidor: `notificacoes-transferencias` e
`notificacoes-cobrancas`.

## Banco depois da migração

| Schema | Tabelas | Histórico de migrations |
| --- | --- | --- |
| `public` | `outbox_eventos`, `eventos_processados` | `public.__EFMigrationsHistory` (núcleo antigo) |
| `notificacoes` | `notificacoes_auditoria` | `notificacoes.__EFMigrationsHistory` |
| `identidade`, `contas`, `transferencias`, `cartoes`, `cobrancas` | sem mudança | cada um no próprio schema |

Nenhuma FK entra ou sai de `notificacoes`.

## Sequência das migrations

1. Núcleo antigo, até `RemoverNotificacoesDoNucleo` (vazia): a tabela continua em `public`.
2. Módulo, `LinhaDeBase` (vazia): o histórico de Notificações passa a existir, sem recriar a tabela.
3. Módulo, `MoverParaSchemaNotificacoes`: `ALTER TABLE notificacoes_auditoria SET SCHEMA notificacoes`
   (linhas, PK, índices e checks vão junto).

Banco novo: o núcleo cria a tabela em `public` nas migrations antigas, e o módulo a move. Banco
populado: o mesmo caminho, sem cópia de dados.

## Entrada de eventos (tipos técnicos)

Os tipos do Shared Kernel estão em [contracts/entrada-de-eventos.md](contracts/entrada-de-eventos.md).
No módulo:

| Tipo | Papel |
| --- | --- |
| `NotificacaoTransferencia` | conteúdo lido de `transferencia.concluida` V1: `EventoId`, `TransferenciaId`, pagador, recebedor, valor, `OcorridoEm`, nomes opcionais |
| `NotificacaoCobranca` | conteúdo lido de `cobranca.paga` V1: `EventoId`, `CobrancaId`, lojista, pagador, valor, nome do lojista opcional |
| `LeituraMensagem<T>` | resultado tipado do leitor, convertido em `LeituraDeEvento` pelo manipulador |

Regras de leitura (iguais às de hoje): `type` diferente do contrato, corpo inválido ou vazio, versão
(cabeçalho `versao`, senão o campo `versao` do corpo) diferente de 1 ou campo obrigatório ausente
tornam a mensagem inválida, e ela vai para a DLQ sem nova tentativa, com o mesmo motivo.
