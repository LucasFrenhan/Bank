# Quickstart: Navegação das faturas sempre pelo mesmo caminho

**Feature**: [spec.md](spec.md) | **Contrato**: [frontend](contracts/frontend.md) | **Modelo**: [data-model](data-model.md)

## Pré-requisitos

- Docker e o Node da spec 004.
- `docker compose up -d --build --wait` na raiz. Não há migration nem mudança no backend.
- Uma PF com cartão ativo e:
  - uma compra em 6x (há faturas futuras);
  - uma fatura vencida de um mês anterior, antedatada com `prepararFatura` (`e2e/apoioCartao.ts`) ou pelo `psql` do
    Compose.
- App em `http://localhost:3000`.

## Cenário 1: testes automatizados

```bash
cd src/frontend
npm run lint && npm run typecheck && npm test && npm run build && npm run e2e
```

**Esperado**: tudo verde, em `desktop` e `mobile`, inclusive `faturas`, `notificacoes`, `parcelamento`, `teclado` e
`telasFaturas` (SC-005, SC-006). `npm run api:tipos` não gera diferença em `schema.d.ts`, porque a API não mudou.

## Cenário 2: caminho único a partir do cartão (US1)

1. Abra o Cartão. O bloco "Fatura atual" mostra o mês do ciclo atual, e não o da última parcela. Há um único link
   "Ver faturas" na tela e nenhum "Abrir fatura" (FR-002, FR-003).
2. Siga "Ver faturas". No topo, "Cartão › Faturas" e, logo abaixo, a "Fatura atual" em destaque, com o mesmo valor e
   a mesma situação do cartão. Nas seções, ela não aparece de novo (SC-004, FR-006).
3. Abra o destaque, use "Voltar às faturas" e depois "Voltar ao cartão": duas ações levam ao cartão (SC-002).
4. Vá à página 2 (com mais de 20 faturas), abra uma fatura e volte: a lista está na página 2, com o mesmo destaque
   (FR-012).
5. Abra direto `/cartao/faturas/AAAA-MM` numa aba nova: a fatura abre, e "Voltar às faturas" leva à lista na página 1
   (FR-004).

## Cenário 3: aviso do início e notificação (US2)

1. No Início, o aviso da fatura vencida tem "Ver faturas". Siga-o: a lista destaca a vencida ("Fatura em destaque"),
   e não a atual, que continua na seção "Fatura atual" (FR-008, FR-009).
2. Pelo sino, clique numa notificação de fatura de um mês com 2ª fatura. A notificação fica lida, e a lista destaca
   exatamente a fatura notificada (FR-010).
3. Uma notificação de fatura antiga, que estaria na página 2 ou além, aparece em destaque já na página 1 (SC-003).
4. Abra `/cartao/faturas?destaque=2020-01` e `/cartao/faturas?destaque=abc`: a lista abre com a atual em destaque e
   sem mensagem de erro.
5. Pague a fatura em destaque e volte: o destaque mostra "Paga".

## Cenário 4: orientação e acessibilidade (US3)

1. Na fatura de dezembro, o topo mostra "Cartão › Faturas › Dezembro de 2026". "Faturas" leva ao mesmo lugar que
   "Voltar às faturas" (FR-013).
2. Com a rede lenta (DevTools, "Slow 3G"), a trilha já aparece durante o carregamento. Em `/cartao/faturas/2020-01`,
   aparece com o erro (FR-014).
3. Com leitor de tela, a trilha é anunciada como navegação "Caminho", e o último nível como página atual (US3-4).
4. Percorra cartão → lista → fatura → lista → cartão só com Tab e Enter, de 320 a 1920 px, sem rolagem horizontal
   (FR-015, SC-005).

## Cenário 5: falhas parciais

1. Bloqueie `*/api/v1/faturas*` no DevTools e abra o Cartão: só o bloco mostra o erro, e "Ver faturas" continua lá.
2. Com `*/api/v1/faturas/20*` bloqueado, abra `/cartao/faturas?destaque=AAAA-MM`: só a região do destaque mostra o
   erro com "Tentar de novo", e a lista continua utilizável.
3. Com uma PJ, `/cartao/faturas` continua mostrando a tela de perfil sem acesso.

## Cenário 6: capturas

```bash
cd src/frontend
CAPTURAR_TELAS=1 npx playwright test e2e/telasFaturas.spec.ts --project=desktop
```

**Esperado**: atualiza `docs/design/telas/{desktop,mobile}-{11-cartao,14-faturas,15-inicio-aviso-fatura,16-fatura}.png`
e cria `-29-faturas-destaque.png` (FR-017).
