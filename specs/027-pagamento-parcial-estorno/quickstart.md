# Quickstart: validação do pagamento parcial e do estorno

Formatos em [contracts/](contracts/) e modelo em [data-model.md](data-model.md).

## Pré-requisitos

Ambiente da spec 026 de pé (`docker compose up -d --build`, com os certificados da bandeira). Uma PF
com cartão ativo e saldo; uma PJ que emite cobranças. Chave do operador da bandeira na variável
`BANDEIRA_CHAVE_OPERADOR`.

## 1. Suítes

```powershell
dotnet test --solution src/backend/Bank.slnx
dotnet test --solution src/bandeira/Bandeira.slnx
cd src/frontend; npm test; npm run e2e
```

Esperado: tudo verde, com a lista de exceções de arquitetura vazia.

## 2. Pagamento parcial (US1)

Com uma fatura liberada de R$ 1.000,00:

1. `GET /faturas/{c}`: `pagamentoMinimo = 300.00`.
2. `POST .../pagar` com 299.99 e com 1000.01: `400` em `valor`, saldo igual.
3. `GET .../simulacao-pagamento?valor=300`: restante 700, juros 105.
4. Pagar 300: `pagamentoParcial = true`; a próxima fatura tem `SaldoAnterior` 700 e
   `JurosSaldoAnterior` 105; o limite sobe 300.
5. Repetir a chave: mesma resposta. Mesma chave com 400: `409 idempotencia-divergente`.

## 3. Estorno pelo cobrador (US2)

1. Compra de R$ 300,00 em 3x. A PJ pede o estorno: `202`, recebível `suspenso`, carteira igual.
2. Pedir de novo com outra chave: `409 estorno-ja-existente`.
3. Aprovar em `POST /operacao/v1/estornos/{id}/aprovacao`. Em até 1 minuto: três lançamentos
   `Estorno`, recebível `Cancelado` e o limite sobe 300.
4. Outra compra, de R$ 200,00, com o recebível antecipado: pedir debita 196,00; recusar como operador
   devolve 196,00 e mostra o motivo.

Crédito e limite (cenários 13 a 15 da US2) dependem de fatura paga e da rotina diária: são verificados
nos testes de integração, com relógio ajustável.

## 4. Estorno pela bandeira e dívida (US3)

1. Compra de R$ 200,00 antecipada; a PJ transfere o saldo até ficar com R$ 50,00.
2. `POST /operacao/v1/autorizacoes/{id}/estornos`. Esperado: estorno aplicado, saldo 0 e
   `dividaEmAberto = 146.00`.
3. A PJ recebe R$ 100,00: saldo 0 e dívida 46,00. Recebe R$ 80,00: saldo 34,00 e dívida 0.
4. `GET /v1/estornos/avisos` sem chave, e `/operacao/v1` com a chave do emissor: `401`.

## 5. Telas (US4)

Em 1280 px e 390 px: pagar parte da fatura, abrir a fatura seguinte, pedir o estorno e ver cada
estado, e ver o aviso de dívida na carteira.

## Resultado (12/12/2026, `docker compose --env-file .env.e2e.example up -d --build`)

Roteiro executado pela API do Compose com um script descartável do Playwright (o operador da bandeira por
`curl` dentro do contêiner) e pelos e2e:

- **§1:** `Bank.slnx` com 1.938 testes, `Bandeira.slnx` com 156, `npm test` com 578, `npm run lint` e
  `npm run e2e` com 129 (15 pulados, os que rodam só no desktop), tudo verde. Lista de exceções de
  arquitetura vazia; `has-pending-model-changes` limpo nos sete contextos do Bank e no da bandeira.
- **§2:** fatura liberada de 1.000,00 com `pagamentoMinimo = 300`; 299,99 e 1.000,01 dão `400` em `valor`,
  com o saldo igual; a simulação de 300 devolve restante 700, juros 105 (15%) e destino `2027-01`; pagar 300
  deixa a fatura `Paga` com `pagamentoParcial = true`, e a seguinte traz `SaldoAnterior` 700 e
  `JurosSaldoAnterior` 105 com a taxa de 15%; o limite vai de 4.000,00 a 4.300,00; a mesma chave devolve a
  mesma resposta e, com 400, `409 idempotencia-divergente`.
- **§3:** compra de 300,00 em 3x: o pedido dá `202`, `AguardandoBandeira`, recebível `suspenso` e a carteira
  da PJ igual; outra chave dá `409 estorno-ja-existente`; o operador aprova e o aviso é aplicado 15 s depois,
  com três lançamentos `Estorno`, recebível `Cancelado` e o limite de 4.700,00 a 5.000,00. Compra de 200,00
  antecipada: o pedido debita 196,00 (saldo 196 → 0); a recusa com o motivo "Produto entregue" devolve os
  196,00 e mostra o motivo.
- **§4:** compra de 200,00 antecipada (saldo 196,00); `POST /operacao/v1/autorizacoes/{id}/estornos` dá
  `200 aprovado`, e o estorno, com origem `Bandeira`, é aplicado 15 s depois, com o saldo a 0. A PJ não
  transfere nem gasta pelo Compose, então todo o saldo dela vem das antecipações e cobre o débito: a dívida
  (passos 1 e 3, R$ 146,00 quitados por créditos de 100,00 e 80,00) é verificada em
  `EstornoBandeiraTests.Quickstart4_DividaDe146_QuitadaPorCreditosEmOrdem_Saldo34`, que debita o saldo pelo
  contrato de Contas. `GET /v1/estornos/avisos` sem chave e `/operacao/v1` com a chave do emissor: `401`.
- **§5:** `e2e/pagamentoParcial.spec.ts`, `e2e/estorno.spec.ts` e `e2e/responsividade.spec.ts` em desktop e
  celular (axe sem violações). O pagamento parcial, da fatura à confirmação, leva cerca de 4 s nos dois. O
  pedido de estorno, da cobrança até "Aguardando a bandeira", leva poucos segundos; o resto dos 1,3 min do
  teste é a espera pelo Worker e pela decisão da bandeira, que não é tempo da pessoa. É tempo de máquina,
  mas fica bem abaixo de 1 minuto (SC-006).
