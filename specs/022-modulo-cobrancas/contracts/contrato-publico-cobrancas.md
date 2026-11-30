# Contrato público: `Bank.Modulos.Cobrancas.Contratos`

**Feature**: [../spec.md](../spec.md) · FR-014, FR-018 · research R3 a R5

Só a BCL e `Bank.SharedKernel` (MOD-04). Tudo o mais do módulo é `internal`, exceto `ModuloCobrancas`.

## `CobrancaId`

```csharp
public readonly record struct CobrancaId(Guid Valor) : IIdentificador<CobrancaId>
{
    public static CobrancaId De(Guid valor);
    public static CobrancaId Novo(DateTimeOffset agora); // UUIDv7
}
```

Consumidores: `NotificacaoCobranca`, `LeitorCobrancaPaga` e `NotificarCobrancaPaga` (núcleo antigo, até a #61).

## `CobrancaPagaV1`

Mensagem `cobranca.paga`, versão 1 (specs/010-mensageria-rabbitmq e specs/014-cartao-credito-cobrancas,
contracts/evento-cobranca-paga.md). **Sem mudança de formato.**

| Membro | Valor |
| --- | --- |
| `Tipo` | `"cobranca.paga"` (outbox, routing key, cabeçalho `type`) |
| `VersaoAtual` | `1` |
| `TipoEventoValor` | `"CobrancaPaga"` |
| `Json` | `JsonSerializerDefaults.Web` (camelCase, UTF-8) |
| `Serializar()` | payload JSON |

Propriedades, na ordem do payload: `eventoId`, `tipoEvento`, `versao`, `cobrancaId`, `lojistaUsuarioId`,
`pagadorUsuarioId`, `valor`, `ultimosDigitosCartao` (exatamente 4 dígitos, validados no construtor),
`ocorridoEm` e `lojistaNome` (opcional, omitido quando nulo).

Produtor: o módulo Cobranças, pela `ISaidaDeEventos`, no commit do pagamento. Consumidor: a fila
`notificacoes.cobrancas.fila` (núcleo antigo).

## `ModuloCobrancas` (ponto de registro, fora do contrato)

| Membro | Uso |
| --- | --- |
| `AddModuloCobrancas(servicos, configuracao)` | API e Worker: contexto de dados, repositórios, consultas, unidade |
| `AddModuloCobrancasApi(...)` | casos de uso, métricas, calendário, migrations na inicialização |
| `AddModuloCobrancasWorker(...)` | rotina de liquidação de recebíveis |
| `MapModuloCobrancas(rotas)` | `/api/v1/cobrancas` e `/api/v1/recebiveis` |
| `NomeMedidor` | `"Bank.Cartoes"` (cobranças emitidas e canceladas, recebíveis antecipados) |
| `NomeMedidorProcessamento`, `NomeFonteProcessamento` | `"Bank.Processamento"` |

## O que não está no contrato

`RecebivelId`, `Cobranca`, `Recebivel`, erros, consultas, casos de uso, `CobrancasDbContext` e
mapeamento. Novos membros só com consumidor real (#70, #71).
