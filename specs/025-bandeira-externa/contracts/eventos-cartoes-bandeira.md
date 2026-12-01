# Contrato: eventos de Cartões para a bandeira

**Spec**: [../spec.md](../spec.md) | **Research**: R7

Eventos de integração gravados pelo módulo Cartões no outbox e consumidos pelo próprio módulo no
Worker, que chama a bandeira ([bandeira-api.md](bandeira-api.md)). Seguem as regras de mensageria da
constituição (Princípio V): nome no passado, versão no envelope, payload JSON `camelCase`, mesmo
envelope e cabeçalhos da spec 010 (`message_id` = id do evento, `type`, `x-versao`, `traceparent`).

Nenhum outro módulo consome esses eventos hoje. Nenhum dado de cartão sensível vai no payload.

## Assinaturas (Worker)

| Consumidor (`nome_consumidor`) | Fila | Routing key | Nova tentativa (R7) |
| --- | --- | --- | --- |
| `cartoes.bandeira.compra-registrada` | `cartoes.bandeira.compra-registrada.fila` | `cartoes.compra-registrada` | 5 s, 30 s, 2 min, 10 min, 30 min, 1 h ×19 (≈ 24 h) |
| `cartoes.bandeira.fatura-paga` | `cartoes.bandeira.fatura-paga.fila` | `cartoes.fatura-paga` | idem |
| `cartoes.bandeira.fatura-vencida` | `cartoes.bandeira.fatura-vencida.fila` | `cartoes.fatura-vencida` | idem |

Os intervalos vêm de `AssinaturaDeEventos.IntervalosNovaTentativaMs` (campo novo, opcional) e podem
ser trocados por configuração (`Cartoes:Bandeira:IntervalosNovaTentativaMs`).

## `cartoes.compra-registrada` v1

Gerado no commit do pagamento de cobrança aprovado.

```json
{
  "eventoId": "0193...",
  "cartaoId": "0193...",
  "cartaoBandeiraId": "0194...",
  "autorizacaoBandeiraId": "0193...",
  "valor": 300.00,
  "moeda": "BRL",
  "ocorridoEm": "2026-12-01T13:00:00.123456Z"
}
```

Efeito: `POST /v1/autorizacoes/{autorizacaoBandeiraId}/confirmacao`; a resposta atualiza a cópia do
limite (R8).

## `cartoes.fatura-paga` v1

Gerado no commit de `PagarFatura`.

```json
{
  "eventoId": "0193...",
  "cartaoId": "0193...",
  "cartaoBandeiraId": "0194...",
  "faturaId": "0193...",
  "competencia": "2026-11",
  "valorLiberado": 800.00,
  "moeda": "BRL",
  "ocorridoEm": "2026-12-01T13:00:00.123456Z"
}
```

`valorLiberado` = total das compras da fatura, sem juros. Efeito:
`POST /v1/cartoes/{cartaoBandeiraId}/pagamentos-fatura` com `Idempotency-Key = faturaId`.

## `cartoes.fatura-vencida` v1

Gerado pela rotina diária, uma vez por fatura (`faturas.inadimplencia_avisada_em`).

```json
{
  "eventoId": "0193...",
  "cartaoId": "0193...",
  "cartaoBandeiraId": "0194...",
  "faturaId": "0193...",
  "competencia": "2026-10",
  "vencimento": "2026-11-10",
  "ocorridoEm": "2026-11-11T06:00:00.123456Z"
}
```

Efeito: `POST /v1/cartoes/{cartaoBandeiraId}/inadimplencias` com `Idempotency-Key = faturaId`.

## Garantias

- Gravado no mesmo commit da operação; publicado pelo menos uma vez (outbox).
- O consumo registra o evento processado e confirma depois da resposta da bandeira; uma reentrega
  depois de uma resposta perdida é absorvida pela idempotência da bandeira.
- Leitura inválida (JSON, campos obrigatórios, versão desconhecida) → DLQ sem nova tentativa
  (comportamento existente da mensageria).
- Os testes de serialização e de schema ficam junto aos dos outros eventos (Princípio VII).
