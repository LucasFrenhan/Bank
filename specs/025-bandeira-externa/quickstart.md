# Quickstart: validação da API externa de bandeira

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

Roteiro para provar a spec de ponta a ponta. Os formatos estão nos [contratos](contracts/); aqui
ficam só os passos e o resultado esperado.

## Pré-requisitos

- Docker com Compose, SDK do .NET (`global.json`) e Node (`.nvmrc`).
- Certificados de desenvolvimento da bandeira (fora do repositório, R10):

```powershell
./scripts/gerar-certificados-bandeira.ps1   # ou ./scripts/gerar-certificados-bandeira.sh
```

Gera `docker/certs/bandeira/` (AC, certificado do servidor e chave).

## 1. Suítes automatizadas

```powershell
dotnet test --solution src/backend/Bank.slnx
dotnet test --solution src/bandeira/Bandeira.slnx
cd src/frontend; npm test; npm run e2e
```

Esperado: tudo verde, incluindo os testes de contrato dos dois lados (exemplos em
`contracts/exemplos/`), arquitetura do Bank (lista de exceções vazia) e da bandeira, TLS e o teste
de dados sensíveis (SC-008, SC-009).

## 2. Subir o ambiente

```powershell
docker compose up -d --build --wait
```

Esperado: `bandeira` e `bandeira-postgres` saudáveis, além dos serviços de antes. A bandeira só
responde em HTTPS. O Scalar da bandeira abre em `https://localhost:8443/scalar/v1` (aceitar o aviso
do navegador, que não confia na AC de desenvolvimento).

Se a `api` ficar unhealthy com "o banco precisa estar vazio ou na main imediatamente anterior à
spec 024", o volume `bank_postgres-data` é de uma versão mais antiga que isso (ex.: anterior à
extração de Notificações). A conversão só aceita um passo; recrie o banco local:
`docker compose down; docker volume rm bank_postgres-data` (resultado da T111).

## 3. Registro com limite escolhido (US3)

1. Criar uma conta PF e solicitar cartão Visa com limite de R$ 2.000,00 pela tela.
2. Esperado: cartão **ativo**, limite disponível R$ 2.000,00. `GET /v1/cartoes/{cartaoBandeiraId}` (id em `cartoes.cartoes.cartao_bandeira_id`) na
   bandeira (com `X-Api-Key`) mostra o mesmo limite.
3. `docker compose stop bandeira`, criar outra conta e solicitar cartão.
4. Esperado: cartão **pendente de registro**, com aviso na tela.
5. `docker compose start bandeira`. Esperado: cartão ativo em até 5 min sem ação (SC-005).
6. Limite R$ 50,00 ou R$ 10.000,00 → erro de validação no campo.

## 4. Compras pela bandeira (US1)

1. Emitir cobrança de R$ 300,00 (outra conta) e pagar com o cartão de R$ 2.000,00.
   Esperado: aprovada com código da bandeira; limite exibido R$ 1.700,00.
2. Cobrança de R$ 2.500,00. Esperado: recusa "limite insuficiente".
3. Repetir o pagamento do passo 1 com a mesma `Idempotency-Key` (Scalar do Bank).
   Esperado: mesmo comprovante; limite na bandeira continua R$ 1.700,00.
4. Pagar com o cartão pendente (passo 3.3, com a bandeira ainda parada). Esperado: "cartão
   pendente de registro".

## 5. Bandeira fora do ar (US2)

1. `docker compose stop bandeira` e pagar uma cobrança. Esperado: "serviço de pagamento
   indisponível" em até 5 s; cobrança continua pendente; nenhuma compra na fatura.
2. Repetir 5 pagamentos seguidos. Esperado: a partir do circuito aberto, recusa em menos de 1 s
   (SC-002); evento de circuito nas métricas do Polly.
3. Com a bandeira parada: transferir, ver extrato, ver cartão e faturas, pagar uma fatura.
   Esperado: tudo funciona (SC-003).
4. `docker compose start bandeira`; em até 15 s os pagamentos voltam a ser aprovados, sem
   reiniciar o Bank.
5. Reserva órfã (SC-006): coberta por teste de integração da bandeira com relógio controlado;
   manualmente, chamar `POST /v1/autorizacoes` direto na bandeira e não confirmar. Esperado: limite
   devolvido em até 15 min (reserva de 14 min + rotina de 60 s).

## 6. Pagamento de fatura e inadimplência (US4)

Usar o endpoint de testes do Bank para avançar a data (como na spec 014) ou os testes de integração.

1. Pagar a fatura com compras de R$ 800,00. Esperado: limite liberado na bandeira e na tela.
2. Republicar o mesmo evento `cartoes.fatura-paga` pela UI do RabbitMQ (`cartoes.bandeira.fatura-paga.fila`).
   Esperado: `repetido: true`; limite inalterado (SC-004).
3. Pagar a fatura com a bandeira parada. Esperado: pagamento concluído; limite liberado quando ela
   volta.
4. Deixar uma fatura vencer. Esperado: compras recusadas com a mensagem de fatura vencida; após o
   pagamento, voltam a ser aprovadas.

## 7. Diagnóstico e segurança (US5)

1. No Aspire Dashboard, abrir o trace de um pagamento com cartão. Esperado: spans do Bank e da
   bandeira no mesmo trace; o mesmo para um aviso (Worker → bandeira) (SC-007).
2. Métricas: `bank.cartoes.bandeira.duracao`, `bank.cobrancas.autorizacoes` por resultado,
   `bandeira.autorizacoes` por motivo.
3. `curl -k https://localhost:8443/v1/cartoes/<id>` sem `X-Api-Key`. Esperado: `401`.
4. Trocar `Cartoes__Bandeira__Url` para `http://bandeira:8080` (ou a AC por outra). Esperado: a API
   não sobe com `http://` (validação de opções); com AC errada, recusa "serviço de pagamento
   indisponível" e log do erro de TLS.
5. Procurar o número completo do cartão (tela "ver dados") nos logs dos contêineres e no
   dashboard. Esperado: nenhuma ocorrência.

## 8. Telas (US6)

Desktop e celular (DevTools, 390 px): solicitação com faixa de limite e erros; cartão pendente;
mensagens de cada recusa nova; "tentar de novo" após 503.
