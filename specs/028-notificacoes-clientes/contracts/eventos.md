# Eventos de mensageria: spec 028

**Spec**: [../spec.md](../spec.md) | **Research**: [../research.md](../research.md) (R3, R4, R8)

Três eventos novos, todos publicados pelo outbox na transação da operação de origem (Princípio IV),
nomeados no passado e versionados (Princípio V). JSON em camelCase, UTF-8. Identificadores como
UUID. Sem dado sensível: nem documento, nem número de cartão (só os 4 últimos dígitos), nem texto
livre. Todo valor monetário leva a moeda em `moeda` (ISO 4217; hoje sempre `BRL`), como manda o
Princípio IV. A routing key e o cabeçalho `type` usam o valor de `Tipo`.

Os eventos existentes `transferencia.concluida` v1 e `cobranca.paga` v1 **não mudam**.

## 1. `cobranca.emitida` v1

**Dono**: Cobranças (`Bank.Modulos.Cobrancas.Contratos.CobrancaEmitidaV1`).
**Quando**: toda emissão de cobrança, por link ou direcionada, na transação da emissão.

```json
{
  "eventoId": "0193a7c2-7b00-7000-8000-0000000000a1",
  "tipoEvento": "CobrancaEmitida",
  "versao": 1,
  "cobrancaId": "0193a7c2-7b00-7000-8000-0000000000c1",
  "lojistaUsuarioId": "0193a7c2-7b00-7000-8000-0000000000b1",
  "lojistaNome": "Loja Exemplo Ltda",
  "destinatarioUsuarioId": "0193a7c2-7b00-7000-8000-0000000000d1",
  "valor": 250.00,
  "moeda": "BRL",
  "ocorridoEm": "2026-12-12T15:00:00.000000+00:00"
}
```

`destinatarioUsuarioId` é omitido na cobrança por link. Obrigatórios: todos os outros.

**Consumo em Notificações** (`notificacoes-cobrancas-emitidas`): se houver destinatário, grava
`NovaCobranca` para ele; se não houver, só registra o evento como processado (métrica
`ignoradas{motivo=sem-destinatario}`).

## 2. `cartoes.fatura-liberada` v1

**Dono**: Cartões (`Bank.Modulos.Cartoes.Contratos.FaturaLiberadaV1`).
**Quando**: a rotina diária libera uma fatura com valor a pagar (`Fatura.Liberar`), na transação do
cartão. Faturas encerradas sem valor e faturas pagas antecipadamente não publicam.

```json
{
  "eventoId": "0193a7c2-7b00-7000-8000-0000000000a2",
  "tipoEvento": "FaturaLiberada",
  "versao": 1,
  "faturaId": "0193a7c2-7b00-7000-8000-0000000000f1",
  "cartaoId": "0193a7c2-7b00-7000-8000-0000000000e1",
  "titularUsuarioId": "0193a7c2-7b00-7000-8000-0000000000a9",
  "ultimosDigitosCartao": "1234",
  "competencia": "2026-12",
  "valor": 1234.56,
  "moeda": "BRL",
  "vencimento": "2027-01-10",
  "ocorridoEm": "2026-12-12T09:00:00.000000+00:00"
}
```

`valor` é o total a pagar da fatura liberada (`Fatura.Total`). Todos os campos são obrigatórios;
`ultimosDigitosCartao` tem exatamente 4 dígitos (validado no construtor, como em `CobrancaPagaV1`).

**Consumo em Notificações** (`notificacoes-faturas-liberadas`): grava `FaturaFechada` para o
titular.

## 3. `cartoes.lembrete-vencimento-gerado` v1

**Dono**: Cartões (`Bank.Modulos.Cartoes.Contratos.LembreteVencimentoGeradoV1`).
O nome descreve o fato consumado (o lembrete foi gerado), porque o Princípio V exige eventos no
passado.

**Quando**: uma vez por fatura, na primeira rodada da rotina diária em que ela está liberada, não
paga e a `AntecedenciaLembreteDias` (padrão 3) dias corridos do vencimento ou menos, com
`lembrete_vencimento_em` marcado na mesma transação.

```json
{
  "eventoId": "0193a7c2-7b00-7000-8000-0000000000a3",
  "tipoEvento": "LembreteVencimentoGerado",
  "versao": 1,
  "faturaId": "0193a7c2-7b00-7000-8000-0000000000f1",
  "cartaoId": "0193a7c2-7b00-7000-8000-0000000000e1",
  "titularUsuarioId": "0193a7c2-7b00-7000-8000-0000000000a9",
  "ultimosDigitosCartao": "1234",
  "competencia": "2026-12",
  "valor": 1234.56,
  "moeda": "BRL",
  "vencimento": "2027-01-10",
  "ocorridoEm": "2027-01-07T09:00:00.000000+00:00"
}
```

`valor` é o total da fatura no momento do lembrete. Todos os campos são obrigatórios.

**Consumo em Notificações** (`notificacoes-lembretes-vencimento`): grava `FaturaAVencer` para o
titular.

## 4. Leitura e falhas (todos)

Os leitores seguem `LeitorCobrancaPaga`: tipo diferente, versão não suportada, JSON inválido ou
campo obrigatório ausente (inclusive `moeda`) ou `moeda` diferente de `BRL` tornam a mensagem inválida, que vai para a DLQ sem nova tentativa.
Destinatário inexistente em Identidade lança exceção, com nova tentativa e depois DLQ (FR-013).
Exemplos JSON acima entram nos testes de contrato compartilhados.

## 5. Topologia (RabbitMQ)

| Consumidor | Fila | Routing key | Filas de espera e DLQ |
| --- | --- | --- | --- |
| `notificacoes-transferencias` (existente) | `notificacoes.transferencias.fila` | `transferencia.concluida` | sim |
| `notificacoes-cobrancas` (existente) | `notificacoes.cobrancas.fila` | `cobranca.paga` | sim |
| `notificacoes-cobrancas-emitidas` | `notificacoes.cobrancas-emitidas.fila` | `cobranca.emitida` | sim |
| `notificacoes-faturas-liberadas` | `notificacoes.faturas-liberadas.fila` | `cartoes.fatura-liberada` | sim |
| `notificacoes-lembretes-vencimento` | `notificacoes.lembretes-vencimento.fila` | `cartoes.lembrete-vencimento-gerado` | sim |

Os dois consumidores existentes passam a gravar também a notificação ao cliente, na mesma
transação (R3).
