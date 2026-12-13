# Quickstart: validação das notificações para clientes

Formatos em [contracts/](contracts/) e modelo em [data-model.md](data-model.md).

## Pré-requisitos

Ambiente da spec 027 de pé (`docker compose up -d --build`, com os certificados da bandeira).
Usuários:

- **Ana** e **Bruno**: PFs com saldo. Bruno tem cartão ativo (registrado na bandeira).
- **Carla**: PF sem cartão.
- **Loja**: PJ que emite cobranças.

O Worker precisa estar rodando para os eventos serem consumidos.

## 1. Suítes

```powershell
dotnet test --solution src/backend/Bank.slnx
```

Esperado: tudo verde, incluindo os testes de integração dos cinco gatilhos com reentrega, o
isolamento entre usuários, a retenção, o desempenho com 10.000 notificações e a regressão da
auditoria. A lista de exceções de arquitetura continua vazia.

## 2. Consulta e leitura (US1) e transferência recebida (US2)

1. Ana transfere R$ 150,00 para Bruno.
2. Em até 1 minuto, Bruno faz `GET /api/notificacoes`: um item `TransferenciaRecebida`, com "Você
   recebeu R$ 150,00 de Ana …" e `recurso.tipo = transferencia`. A mesma consulta feita por Ana não
   traz notificação dessa transferência.
3. `GET /api/notificacoes/nao-lidas/contagem` (Bruno): `naoLidas = 1`.
4. `POST /api/notificacoes/{id}/lida`: `lidaEm` preenchido. Repetir devolve a mesma `lidaEm`, e a
   contagem fica em 0.
5. Ana faz `POST /api/notificacoes/{id de Bruno}/lida`: `404 notificacao-nao-encontrada`.
6. Sem token, qualquer uma das quatro rotas: `401`.
7. `GET /api/notificacoes?tamanhoPagina=0` e `?tamanhoPagina=101`: `400` no campo `tamanhoPagina`.
8. Duas transferências novas e `POST /api/notificacoes/lidas`: `marcadas = 2`. Repetir: `marcadas = 0`.

## 3. Cobrança direcionada e pagamento ao lojista (US5, US3)

1. A Loja faz `POST /api/cobrancas` com `destinatarioDocumento` de Carla: `400` em
   `destinatarioDocumento` ("Este cliente não tem cartão de crédito ativo."). O mesmo com o CNPJ de
   outra PJ ou com um CPF que não é de cliente: `400` com a mensagem de cada caso, e nenhuma
   cobrança criada.
2. A Loja emite uma cobrança de R$ 250,00 com o CPF de Bruno: `201`, `tipo = direcionada`,
   `destinatario.nome = Bruno …` e o documento mascarado.
3. Em até 1 minuto, Bruno tem `NovaCobranca`, com o nome da Loja, o valor e
   `recurso = { cobranca, id }`.
4. Ana faz `GET /api/cobrancas/{id}` e `GET /api/cobrancas/codigo/{codigo}`: `404`. Ana faz
   `POST .../pagar` com os dados do cartão dela: `404`.
5. Bruno faz `POST .../pagar` com os dados do cartão: `409 cobranca-direcionada`.
6. Bruno faz `POST .../aprovar` com `Idempotency-Key` e `{ "parcelas": 2 }`: `200`, compra em 2x no
   cartão de Bruno; a cobrança fica `Paga`.
7. Repetir com a mesma chave: mesma resposta, sem nova compra. Mesma chave com
   `{ "parcelas": 3 }`: `409 idempotencia-divergente`.
8. Em até 1 minuto, a Loja tem `PagamentoCobrancaAprovado`, "A sua cobrança de R$ 250,00 foi paga.",
   e a notificação de auditoria da cobrança paga continua sendo gravada como antes.
9. Uma cobrança por link (sem `destinatarioDocumento`): `tipo = link`, `destinatario = null`, e
   nenhuma `NovaCobranca` é criada.

Recusa pela bandeira (limite insuficiente), cartão pendente de registro e cartão vencido na
aprovação são verificados nos testes de integração, com a bandeira de teste e o relógio ajustável.

## 4. Faturas (US4)

Dependem da data do fechamento e da rotina diária, então são verificados nos testes de integração,
com relógio ajustável:

1. No dia seguinte ao fechamento de uma fatura com valor, a rotina libera a fatura e grava
   `cartoes.fatura-liberada`; o titular recebe `FaturaFechada` com valor, vencimento e o final do
   cartão.
2. Uma fatura encerrada sem valor, ou paga antecipadamente, não gera notificação.
3. A 3 dias do vencimento, com a fatura não paga: um `FaturaAVencer`. Rodar a rotina de novo no mesmo
   dia e no dia seguinte não gera outro.
4. Fatura paga antes da janela: nenhum lembrete.
5. Fatura liberada já dentro da janela: `FaturaFechada` e `FaturaAVencer` na mesma rodada.

No ambiente local, dá para conferir as filas novas no painel do RabbitMQ:
`notificacoes.cobrancas-emitidas.fila`, `notificacoes.faturas-liberadas.fila` e
`notificacoes.lembretes-vencimento.fila`, cada uma com as filas de espera e a DLQ.

## 5. Retenção e resiliência

- Retenção (teste de integração com relógio ajustável): uma notificação com 91 dias some da lista e
  da contagem antes da limpeza; depois da limpeza, a linha não existe mais, e
  `bank.notificacoes.cliente.removidas` aumenta.
- Com o Worker parado, transferências, emissões e aprovações de cobrança continuam respondendo
  normalmente; ao voltar, as notificações aparecem uma vez só (SC-005).

## 6. Métricas

No endpoint de métricas do Worker: `bank.notificacoes.cliente.criadas{tipo=…}`,
`bank.notificacoes.cliente.ignoradas{motivo=…}`, `bank.notificacoes.cliente.removidas` e
`bank.cartoes.lembretes-vencimento`; na API, `bank.cobrancas.autorizacoes{origem=aprovacao}` depois
da aprovação. Nenhuma tag leva nome, documento ou id.

## Resultado da validação (12/12/2026)

Roteiro executado contra `docker compose up -d --build` (T076), por script, com usuários novos:

- §2 (8 passos) e §3 (9 passos): 21 de 21 conferências OK. Como em Development a PF começa com
  R$ 10,00, a transferência do passo 2.1 foi de R$ 5,00 em vez de R$ 150,00.
- SC-003: a notificação ficou visível cerca de 2 s depois da operação (transferência, emissão
  direcionada e aprovação), com a consulta repetida a cada 1 s.
- §4: `notificacoes.cobrancas-emitidas.fila`, `notificacoes.faturas-liberadas.fila` e
  `notificacoes.lembretes-vencimento.fila` com um consumidor cada, e as DLQs criadas. As faturas
  e o lembrete foram conferidos nos testes de integração com relógio ajustável.
- §5 e §6: cobertos pelos testes de integração (`LimpezaNotificacoesTests`,
  `ResilienciaNotificacoesClienteTests` e os testes de métricas e de dados sensíveis).
