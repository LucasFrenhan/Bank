# Eventos de mensageria: spec 030

**Spec**: [../spec.md](../spec.md) | **Base**: [spec 028](../../028-notificacoes-clientes/contracts/eventos.md)

Três eventos novos de Cobranças, publicados pelo outbox na transação da mudança de situação. `cobranca.emitida` v1 e
`cobranca.paga` v1 não mudam. JSON em camelCase, sem documento, cartão, descrição nem outro texto livre. Todo valor
leva `moeda` (`BRL`).

## 1. `cobranca.recusada` v1

Quando a destinatária recusa. Contrato `CobrancaRecusadaV1`. Todos os campos são obrigatórios.

```json
{
  "eventoId": "0193c700-0000-7000-8000-0000000000a1",
  "tipoEvento": "CobrancaRecusada",
  "versao": 1,
  "cobrancaId": "0193c700-0000-7000-8000-0000000000c1",
  "lojistaUsuarioId": "0193c700-0000-7000-8000-0000000000b1",
  "destinatarioUsuarioId": "0193c700-0000-7000-8000-0000000000d1",
  "destinatarioNome": "Ana Souza",
  "valor": 250.00,
  "moeda": "BRL",
  "ocorridoEm": "2026-12-16T15:00:00.000000+00:00"
}
```

## 2. `cobranca.expirada` v1

Uma vez por cobrança, quando a rotina registra a expiração. Contrato `CobrancaExpiradaV1`. Mesmos campos do anterior,
com `tipoEvento: "CobrancaExpirada"` e `validaAte` (`"2026-12-22"`), todos obrigatórios. `ocorridoEm` é o
processamento, não o fim do prazo.

## 3. `cobranca.cancelada` v1

Todo cancelamento pelo lojista, por link ou direcionada. Contrato `CobrancaCanceladaV1`.

```json
{
  "eventoId": "0193c700-0000-7000-8000-0000000000a3",
  "tipoEvento": "CobrancaCancelada",
  "versao": 1,
  "cobrancaId": "0193c700-0000-7000-8000-0000000000c1",
  "lojistaUsuarioId": "0193c700-0000-7000-8000-0000000000b1",
  "lojistaNome": "Loja Exemplo Ltda",
  "destinatarioUsuarioId": "0193c700-0000-7000-8000-0000000000d1",
  "valor": 250.00,
  "moeda": "BRL",
  "ocorridoEm": "2026-12-16T15:00:00.000000+00:00"
}
```

`destinatarioUsuarioId` é omitido na cobrança por link. Os outros são obrigatórios.

## 4. Consumo em Notificações

| Consumidor | Fila | Routing key | Efeito |
| --- | --- | --- | --- |
| `notificacoes-cobrancas-recusadas` | `notificacoes.cobrancas-recusadas.fila` | `cobranca.recusada` | `CobrancaRecusada` para o lojista |
| `notificacoes-cobrancas-expiradas` | `notificacoes.cobrancas-expiradas.fila` | `cobranca.expirada` | `CobrancaExpirada` para o lojista |
| `notificacoes-cobrancas-canceladas` | `notificacoes.cobrancas-canceladas.fila` | `cobranca.cancelada` | `CobrancaCancelada` para a destinatária; sem ela, só a métrica `sem-destinatario` |

Todas com filas de espera e DLQ. Leitura e falhas como na spec 028, §4: mensagem inválida vai direto para a DLQ;
destinatário inexistente em Identidade é tentado de novo e depois vai para a DLQ. Os exemplos acima entram nos testes
de contrato.
