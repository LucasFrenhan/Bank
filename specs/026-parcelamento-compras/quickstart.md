# Quickstart: validação do parcelamento e do adiantamento de fatura

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

Roteiro para provar a spec de ponta a ponta. Os formatos estão em [contracts/](contracts/) e o
modelo em [data-model.md](data-model.md); aqui ficam só os passos e o resultado esperado.

## Pré-requisitos

- Ambiente da spec 025 funcionando: Docker com Compose, SDK do .NET, Node e os certificados da
  bandeira (`./scripts/gerar-certificados-bandeira.ps1`).
- `docker compose up -d --build`, com todos os serviços saudáveis (API, Worker, bandeira e os dois
  PostgreSQL).
- Uma PF com cartão ativo de limite R$ 5.000,00 e saldo na carteira, e uma PJ que emite cobranças.

## 1. Suítes automatizadas

```powershell
dotnet test --solution src/backend/Bank.slnx
dotnet test --solution src/bandeira/Bandeira.slnx
cd src/frontend; npm test; npm run e2e
```

Esperado: tudo verde. Isso inclui a varredura de R$ 0,01 a R$ 1.000,00 × 1..24 (SC-001, SC-002), o
exemplo de contrato `autorizar.aprovada-parcelada.json` nos dois lados, o teste de concorrência de
compras com adiantamento (SC-006) e a lista de exceções de arquitetura vazia (SC-008).

## 2. Opções de parcelamento (US2)

`GET /api/v1/cartoes/meu/opcoes-parcelamento?valor=…` como a PF:

| valor | Esperado |
| --- | --- |
| 59.99 | só `parcelas = 1` |
| 360.00 | 1 a 12, todas com `jurosPercentual = 0`; 12x de 30,00 |
| 10000.00 | 1 a 24; 13x com 2% … 24x com 24% |
| 1000.00 com limite disponível 1.100,00 | 18x a 24x com `acimaDoLimiteDisponivel = true` |

## 3. Pagamento parcelado (US1, US3)

1. A PJ emite uma cobrança de R$ 300,00; a PF paga com `parcelas = 3`.
2. Esperado na resposta: `parcelas = 3`, `total = 300.00`.
3. `GET /api/v1/faturas`: aparecem a fatura da competência da compra e duas futuras
   (`periodo = "futura"`), cada uma com total 100,00, **já no mesmo dia** (sem esperar a rotina).
4. Na fatura da competência da compra: lançamento com `parcela = {1, 3}` e `restante = {200.00, 2, 0}`.
5. `GET /api/v1/cartoes/meu`: `limiteDisponivel` caiu 300,00 depois que a bandeira processa a
   confirmação.
6. Repetir o pagamento com a mesma chave: mesma resposta, sem novas parcelas. Com a mesma chave e
   `parcelas = 2`: `409 idempotencia-divergente`.
7. Cobrança de R$ 50,00 com `parcelas = 2`: `400` no campo `parcelas`, sem autorização na bandeira
   (conferir na tabela `bandeira.autorizacoes`).
8. Cobrança de R$ 1.000,00 em 14x: a bandeira registra `valor = 1040.00` e `parcelas = 14`.

## 4. Adiantamento (US4)

1. Adiantar a última fatura futura do passo 3: `POST /api/v1/faturas/{competencia}/pagar` com uma
   chave nova.
2. Esperado: débito de 100,00 na carteira, `situacao = "Paga"`, `adiantada = true`; o limite
   disponível sobe 100,00 depois do aviso `cartoes.fatura-paga`.
3. Na fatura da parcela 1: `restante = {100.00, 1, 1}` (a parcela 3 conta como adiantada).
4. Nova compra parcelada com uma parcela naquela competência: ela vai para a fatura de
   `sequencia = 2` da mesma competência (`GET …/{competencia}?sequencia=2`).
5. Fatura atual com total zero: `409 fatura-nao-disponivel`.
6. Com uma fatura vencida sem pagamento (ajustar a data no ambiente de teste, como na spec 014):
   adiantar dá `422 fatura-vencida-pendente`, e a lista mostra
   `adiantamento.disponivel = false` com esse motivo.
7. Bandeira parada (`docker compose stop bandeira`) durante o adiantamento: o pagamento conclui, e a
   liberação chega quando ela volta.

## 5. Rotina diária

Rodar o processamento depois do fechamento: a fatura adiantada não é liberada nem vence, e não gera
aviso de inadimplência. A fatura de `sequencia = 2` segue o ciclo normal (liberada, depois vencida
se não for paga).

## 6. Telas (US5)

No navegador, em largura de desktop e de celular:

- pagamento da cobrança com a lista de parcelas ("3x de R$ 100,00 sem juros", "14x … juros de 4%",
  as acima do limite marcadas e ainda selecionáveis; abaixo de R$ 60,00 só "à vista");
- faturas separadas em futuras, atual e passadas;
- fatura com "parcela N de X" e "faltam …";
- botão "Adiantar pagamento" com a confirmação, e desabilitado com o motivo quando há fatura vencida.

## Resultado (09/12/2026, `docker compose --env-file .env.e2e.example up -d --build`)

Roteiro executado pela API do Compose com um script descartável do Playwright e pelos e2e:

- **§2:** 59,99 → só 1x; 360,00 → 1 a 12 sem juros, 12x de 30,00; 10.000,00 → 1 a 24, 13x com 2% até
  24x com 24% (todas acima do limite de 5.000,00); 1.000,00 com 1.100,00 disponíveis → 18x a 24x
  marcadas acima do limite, 17x (1.100,00) não.
- **§3:** 3x de 300,00 → `parcelas = 3`, `total = 300`; na hora, a fatura atual e duas futuras de 100,00;
  parcela `{1, 3}` e restante `{200, 2, 0}`; limite 4.700,00; repetição com a mesma chave devolve o mesmo
  pagamento, sem novas faturas, e com `parcelas = 2` dá `409 idempotencia-divergente`; 50,00 em 2x dá
  `400` em `parcelas`, sem autorização nova na bandeira; 1.000,00 em 14x → bandeira com `1040.00|14`.
- **§4:** adiantar a última futura debita 100,00, `Paga` e `adiantada = true`; o limite sobe para
  4.800,00; restante na parcela 1 `{100, 1, 1}`; compra nova cai na `sequencia = 2` da mesma
  competência; fatura sem valor dá `409 fatura-nao-disponivel`; com vencida pendente, a lista mostra
  `fatura-vencida-pendente` e o pagamento dá `422`; com a bandeira parada, o adiantamento conclui e a
  liberação chega 39 s depois que ela volta.
- **§5:** coberto pelos testes de integração da rotina (`ProcessarCartoesDoDiaTests` e
  `AdiantamentoFaturaTests`, dias 8 a 12), sem mexer no relógio do Compose.
- **§6:** `e2e/parcelamento.spec.ts` e `e2e/responsividade.spec.ts` em desktop e celular (320 a 1920 px,
  axe sem violações). O fluxo de escolher 3x e concluir o pagamento leva cerca de 6 s no desktop e 4 s no
  celular no e2e. É tempo de máquina, não de uma pessoa, mas fica bem abaixo do limite de 1 minuto da SC-007.
