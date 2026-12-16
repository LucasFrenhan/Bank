# Quickstart: Cobranças recebidas pela PF

**Feature**: [spec.md](spec.md) | **Contratos**: [API](contracts/bank-api.md), [eventos](contracts/eventos.md),
[frontend](contracts/frontend.md)

## Pré-requisitos

- Docker, SDK do .NET 10 e Node da spec 004.
- `docker compose up -d --build --wait` na raiz. A migration `CobrancasRecebidas` roda na partida da API.
- Uma PJ e duas PFs (A e B) com cartão ativo. App em `http://localhost:3000`.

## Cenário 1: testes automatizados

```bash
dotnet test --solution src/backend/Bank.slnx
cd src/frontend && npm run api:tipos
npm run lint && npm run typecheck && npm test && npm run build && npm run e2e
```

**Esperado**: tudo verde, em `desktop` e `mobile`, inclusive os testes da cobrança por link (SC-007, SC-008).
`schema.d.ts` regenerado sem diferença em relação ao commit.

## Cenário 2: emitir e aprovar (US4, US1)

1. PJ → Cobranças → Nova cobrança → "Enviar para uma pessoa": CPF de A, R$ 300,00, prazo 7. O detalhe mostra A com o
   CPF mascarado e "Vale até", sem link nem código.
2. A abre "Nova cobrança" pelo sino, escolhe 3 parcelas e aprova: vê o comprovante. A fatura tem a compra em 3x, e a
   PJ recebe "Pagamento de cobrança aprovado" (SC-001, SC-002).
3. Emita com CPF inválido e prazo 31: um erro em cada campo, com valor e descrição mantidos.

## Cenário 3: recusar (US3)

1. Emita outra para A. Em "Recusar cobrança", "Voltar" não muda nada; "Recusar" mostra a situação e some com as ações.
2. A PJ recebe uma única "Cobrança recusada", com o nome de A, que abre a cobrança.
3. Com o token de B, `POST .../recusar` e `GET` da cobrança de A: 404. Com o da PJ, `recusar`: 403.

## Cenário 4: lista e Início (US2)

1. O Início de A mostra a quantidade de pendentes e leva à lista. No celular, a barra continua com 4 itens.
2. Filtre "Recusadas", recarregue, abra uma e use "Voltar às cobranças": o filtro continua.
3. B não vê nenhuma cobrança de A, nem por link que tenha pago.
4. Com a consulta de recebidas falhando (bloqueie `*/cobrancas/recebidas*` no DevTools), o Início funciona, e o link
   para a lista continua no bloco.

## Cenário 5: expiração (US5)

1. `docker compose stop worker` e antedate uma pendente:

   ```bash
   docker compose exec -T postgres sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB"' <<'SQL'
   UPDATE cobrancas.cobrancas SET valida_ate = (now() AT TIME ZONE 'America/Sao_Paulo')::date - 1
   WHERE id = '<cobrancaId>';
   SQL
   ```

2. Sem o Worker, a cobrança já aparece como "Expirada" para os dois, e aprovar, recusar e cancelar dão 409 (SC-003).
3. `docker compose start worker`: a PJ recebe uma única "Cobrança expirada". Reinicie o Worker: não há outra (SC-005).
4. Uma cobrança por link antiga continua pendente.

## Cenário 6: cancelamento (US4)

Cancele uma direcionada: A recebe "Cobrança cancelada". Cancele uma por link: ninguém é notificado, e a fila
`notificacoes.cobrancas-canceladas.fila` fica vazia.

## Cenário 7: cobranças anteriores (FR-005)

Num banco na versão da `main`, com uma direcionada pendente e uma cancelada, suba esta versão: a pendente vale até hoje
+ 7 dias, e a cancelada fica sem prazo. O teste de integração da migration cobre o mesmo caso.

## Cenário 8: teclado e larguras

Percorra lista, aprovação, recusa e nova cobrança só pelo teclado, de 320 a 1920 px, sem rolagem horizontal.
