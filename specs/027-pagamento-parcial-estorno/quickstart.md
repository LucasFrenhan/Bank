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
