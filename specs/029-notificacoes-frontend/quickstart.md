# Quickstart: Área de notificações para PF e PJ (frontend)

**Feature**: [spec.md](spec.md) | **Contratos**: [frontend v1.5.0](contracts/frontend.md),
[backend](contracts/bank-api.md) | **Visual**: [protótipo](../../docs/design/prototipo.md#notificações-spec-029)

## Pré-requisitos

- Docker, SDK do .NET 10 e Node da spec 004.
- `docker compose up -d --build --wait` na raiz (API, Worker e RabbitMQ: as notificações nascem de
  eventos, spec 028). Nenhuma migration nova.
- App em `http://localhost:3000`.

## Cenário 1 — Testes automatizados

```bash
dotnet test --solution src/backend/Bank.slnx
cd src/frontend && npm run api:tipos && git diff --stat src/api/schema.d.ts
npm run lint && npm run typecheck && npm test && npm run build && npm run e2e
```

**Esperado**: `schema.d.ts` regenerado sem diferença depois do commit; tudo verde, em `desktop` e
`mobile`, incluindo os testes anteriores (SC-008).

## Cenário 2 — Sino e painel (US1, US2)

1. Duas PFs, A e B. Com B no início, A transfere R$ 10,00 para B. Em até 30 s o sino de B mostra 1,
   sem recarregar (SC-003), e o leitor de tela anuncia "1 notificação não lida".
2. B clica no sino: o painel abre com "Transferência recebida" destacada e o foco no título do
   painel. Esc fecha e devolve o foco ao sino.
3. B abre o painel e clica na notificação: o comprovante abre e o sino zera (SC-001, SC-002).
4. DevTools → Network com a aba em segundo plano por 1 minuto: nenhuma consulta de contagem; ao
   voltar, uma consulta na hora (SC-004).

## Cenário 3 — PJ e cobrança (US2)

1. PJ emite uma cobrança por link; uma PF a paga.
2. No sino da PJ, "Pagamento de cobrança aprovado" → abre o detalhe daquela cobrança, com o
   endereço `/c/{codigo}`; "Voltar" do navegador não passa por `/cobrancas/id/...`.

## Cenário 4 — Fatura exata (FR-019)

Com uma PF que tem duas faturas na mesma competência (fatura adiantada, sequência 2) e as
notificações `FaturaFechada` geradas pela rotina diária (quickstart da spec 028, §4):

1. `GET /api/v1/notificacoes` (Scalar, com o token da PF): o recurso `fatura` traz `competencia` e
   `sequencia`; os de transferência e cobrança, `null`.
2. Clique em cada notificação: abre a fatura certa (`?sequencia=2` na segunda).
3. Uma notificação de fatura gravada antes desta versão também traz os dois campos.

## Cenário 5 — Cobrança direcionada (US4)

1. PJ emite uma cobrança direcionada ao CPF de uma PF com cartão.
2. A PF abre "Nova cobrança" pelo sino: vê lojista, valor, descrição e o aviso; não há botão de pagar
   (SC-007).
3. Uma cobrança por link pendente aberta pela mesma PF continua com o pagamento.

## Cenário 6 — Página, filtro e marcar todas (US3, US5)

1. "Ver todas" → `/notificacoes`. "Não lidas" → o endereço ganha `?situacao=nao-lidas`; recarregue: o
   filtro continua.
2. "Marcar todas como lidas" → "N notificações marcadas como lidas.", lista sem não lidas, sino zerado,
   botão some.
3. Usuário novo: "Ainda não há notificações". Com a API parada (`docker compose stop api`): erro com
   "Tentar de novo"; o sino fica sem número, sem mensagem na página.

## Cenário 7 — Teclado, leitor de tela e larguras (SC-005, SC-006)

Percorra sino, painel, página, filtros, paginação e "Marcar todas" só pelo teclado, em 320, 390, 768,
1024, 1440 e 1920 px, sem rolagem horizontal. Com NVDA, confira o nome do sino, o anúncio da contagem
e o "Não lida" de cada item.
