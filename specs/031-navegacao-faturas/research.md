# Research: Navegação das faturas sempre pelo mesmo caminho

**Spec**: [spec.md](spec.md) · **Issue**: #73 · **Data**: 2026-12-25

Levantamento feito no código da `main` em `9e19a29` (depois da spec 030).

## Estado atual

| Arquivo | O que faz hoje |
|---------|----------------|
| `src/frontend/src/paginas/cartao/Cartao.tsx` | "Ver faturas" no cabeçalho, só quando o cartão carrega. O bloco `FaturaAtual` lê `listarFaturas({ tamanhoPagina: 1 })`, pega `itens[0]` e liga "Abrir fatura" a `/cartao/faturas/{competencia}`, sem a sequência |
| `src/frontend/src/paginas/faturas/Faturas.tsx` | Lista paginada (20 por página, `?pagina=N`) em seções futura, atual e passada; "Voltar ao cartão" fixo |
| `src/frontend/src/paginas/faturas/Fatura.tsx` | Detalhe em `/cartao/faturas/:competencia?sequencia=N`; "Voltar às faturas" fixo em `/cartao/faturas` (perde página) |
| `src/frontend/src/paginas/faturas/AvisoFatura.tsx` | Aviso no início: lê 100 faturas, escolhe a mais antiga vencida ou disponível e liga "Ver fatura" ao detalhe |
| `src/frontend/src/notificacoes/destino.ts` | Notificação de fatura vai ao detalhe exato (spec 029, R2); sem competência, à lista |
| `src/frontend/src/paginas/useConsulta.ts` | Sem cache entre montagens: cada tela busca de novo ao abrir |

API usada (sem mudança): `GET /api/v1/faturas?pagina&tamanhoPagina` (máximo 100 por página, da mais nova para a
mais antiga, com `periodo` = `futura`, `atual` ou `passada`) e `GET /api/v1/faturas/{competencia}?sequencia=N`
(`FaturaDetalhadaResposta`, que também traz `periodo`, situação, valores e datas).

## R1 — Qual é a fatura atual (FR-003, SC-004)

**Decisão**: a fatura atual é a de `periodo === 'atual'` com a **maior sequência**, lida de
`listarFaturas({ tamanhoPagina: 100 })`. Se ela não estiver na primeira página e houver mais itens (`totalItens > 100`),
as páginas seguintes são lidas até encontrá-la. Uma função única, `faturaAtual(itens)`, e um hook único,
`useFaturaAtual()`, servem ao cartão e à lista, que assim mostram sempre a mesma fatura.

**Por quê**:

- O backend já calcula o período: `CompetenciaFatura.De(hoje)` depende do dia de fechamento, então a competência atual
  pode ser o mês seguinte ao do calendário. Repetir essa regra no frontend duplicaria uma regra de domínio.
- A API devolve sempre a fatura do ciclo atual, mesmo sem compras (spec 014, FR-027). A busca termina sempre.
- Na prática basta uma página: as futuras são no máximo 24 competências (`PlanoParcelamento.MaximoParcelas`), com uma
  segunda sequência só quando há adiantamento. A leitura das páginas seguintes cobre o caso extremo sem custo no caso
  comum.
- Com mais de uma fatura no mês atual (uma adiantada), a de maior sequência é a que ainda recebe compras (edge case da
  spec).

**Alternativas rejeitadas**:

- `itens[0]` com `tamanhoPagina: 1` (o que existe hoje): mostra a futura mais distante quando há parcelas. É o defeito
  descrito na spec.
- Filtro novo na API (`?periodo=atual` ou `GET /faturas/atual`): resolveria em uma chamada, mas muda o contrato HTTP,
  exige testes de integração, regenerar `schema.d.ts` e atualizar `docs/arquitetura.md`. O contrato atual já basta.
- Calcular a competência atual no navegador: repete a regra de fechamento e erra perto do fechamento.

## R2 — Como indicar a fatura em destaque (FR-005, FR-009, FR-010)

**Decisão**: query string da lista: `/cartao/faturas?destaque=AAAA-MM`, com `&sequencia=N` só quando `N > 1` (a mesma
convenção do endereço do detalhe). Uma função `enderecoLista(fatura?)` monta o endereço, ao lado de `enderecoFatura`.

**Por quê**: o endereço continua o mesmo (`/cartao/faturas`), o destaque sobrevive a recarregar e ao "voltar" do
navegador, e a notificação monta o link só com o que já recebe (`competencia` e `sequencia`).

**Validação**: `destaque` precisa casar `^\d{4}-(0[1-9]|1[0-2])$`; `sequencia` precisa ser inteiro ≥ 1, senão vale 1.
Fora disso, o parâmetro é ignorado e vale a fatura atual, sem mensagem (edge case "destaque inválido").

**Alternativas rejeitadas**: `location.state` (some ao copiar o endereço e não serve à notificação aberta em outra aba);
um parâmetro só, como `destaque=2026-11-2` (parece uma data).

## R3 — Como obter a fatura em destaque em qualquer página (FR-006)

**Decisão**:

- **Destaque indicado**: `api.obterFatura(competencia, sequencia)`, numa consulta própria, independente da página da
  lista. A resposta traz tudo o que o destaque mostra (mês, situação, valor, vencimento e período).
- **Sem indicação**: a fatura atual de R1.
- **Destaque inválido**: com 404 (`fatura-nao-encontrada`) ou 400 (`validacao`), a lista passa para a fatura atual,
  sem aviso.
- **Outra falha**: só a região do destaque mostra `AvisoErro` com "Tentar de novo". A lista continua utilizável.
- **Sem duplicata**: o item igual ao destaque (mesma competência e sequência) sai da página exibida. Se ele for o único
  da seção "Fatura atual", a seção some, porque o destaque já é a atual.
- **Falha ao ler a atual** (sem destaque indicado): não há destaque. A lista já mostra o mesmo erro, e repeti-lo na
  região seria ruído (decidido na implementação).
- **Uma região só**: a `section` "Fatura em destaque" é a mesma nos estados carregando, erro e pronta, e só o
  conteúdo muda. Assim o leitor de tela não perde a região, e os testes não ficam presos a um elemento que já saiu da
  tela (decidido na implementação).
- **Página sem outras faturas**: quando a página só tem a fatura em destaque, a lista mostra "Nenhuma outra fatura.",
  em vez de um quadro vazio.

**Por quê**: uma notificação de uma fatura antiga (página 3, por exemplo) aparece no topo sem trocar de página. A
alternativa de procurar a fatura página por página custa N chamadas e atrasa a tela.

**Custo**: o detalhe inclui os lançamentos, mas é uma chamada só, e a lista carrega em paralelo.

## R4 — Voltar da fatura para a mesma lista (FR-011, FR-012, FR-013)

**Decisão**: cada item da lista (inclusive o destaque) leva a lista de origem no estado da navegação:
`<Link to={enderecoFatura(f)} state={{ lista: '/cartao/faturas?pagina=2&destaque=…' }}>`. Na fatura, o "voltar" e o
nível "Faturas" do caminho usam `location.state.lista` quando ele existe e começa com `/cartao/faturas`. Fora disso,
vão para `/cartao/faturas`. Na lista, o "voltar" e o nível "Cartão" levam sempre a `/cartao`.

**Por quê**: o endereço do detalhe continua limpo e o mesmo (FR-004). O estado fica no histórico do navegador, então
recarregar a fatura mantém a volta para a lista certa. No endereço direto não há estado e a fatura volta para a lista
no estado inicial, como pede a FR-012.

**Alternativa rejeitada**: `?voltar=` no endereço da fatura (polui favoritos e links compartilhados e pede validação
contra redirecionamento aberto).

## R5 — Componente de caminho (FR-013, FR-014, US3)

**Decisão**: componente novo `design/componentes/Trilha.tsx`:
`<nav aria-label="Caminho"><ol>…</ol></nav>`. Os níveis anteriores são `Link`; o atual é texto com
`aria-current="page"`. O separador "›" é decorativo (`aria-hidden`). Os links têm altura mínima de 44 px, exigência do
`telasCartao.spec.ts`. A trilha quebra linha no celular em vez de rolar.

A lista mostra "Cartão › Faturas". A fatura mostra "Cartão › Faturas › {tituloFatura}" ("Dezembro de 2026" ou
"Maio de 2027 · 2ª fatura", o que já distingue a segunda fatura do mês, US3-3). Durante o carregamento e no erro, o
último nível vem do endereço (competência e sequência), sem esperar a API (FR-014).

O link "voltar" continua acima do título, junto da trilha (premissa da spec). Os textos ficam "Voltar ao cartão" na
lista e "Voltar às faturas" na fatura.

**Por quê**: o projeto não tem componente de trilha (busca por `breadcrumb`/`trilha` sem resultado). O padrão de
`nav` + `aria-current` é o que leitores de tela anunciam como navegação (US3-4).

**Dependências**: nenhuma nova.

## R6 — Pontos de entrada (FR-001, FR-002, FR-009, FR-010, SC-001)

| Ponto | Mudança |
|-------|---------|
| Cartão | O link "Ver faturas" sai do cabeçalho e vai para o fim do bloco "Fatura atual", que vira o único link da tela para as faturas. Ele aparece em todos os estados do bloco: carregando, erro, sem fatura e pronto (FR-002). "Abrir fatura" sai. O resumo usa `useFaturaAtual()` (R1) |
| Início (`AvisoFatura`) | "Ver fatura" vira "Ver faturas", com destino `enderecoLista(fatura)` |
| Notificação (`destinoDe`) | `fatura` com competência vai para `enderecoLista({ competencia, sequencia })`; sem competência, para `/cartao/faturas` (destaque da atual, US2-5). A marcação como lida não muda |
| Comprovante da compra, avisos de erro | Já levam à lista; nada muda |

Uma verificação no Vitest garante que só `Faturas.tsx` usa `enderecoFatura` em links (SC-001). Os demais pontos usam
`enderecoLista`.

## R7 — Paginação com destaque

**Decisão**: `irParaPagina` preserva `destaque` e `sequencia` ao trocar de página. Hoje ele substitui toda a query por
`pagina`. O destaque fica no topo em todas as páginas (FR-006).

## R8 — Situação atualizada ao voltar (edge case "fatura paga a partir de um aviso")

**Decisão**: nada a fazer além de R3. Como `useConsulta` não guarda cache entre montagens, ao voltar a lista e o
destaque são lidos de novo e mostram a situação nova.

## R9 — Testes

- **Vitest + Testing Library + MSW**:
  - `faturaAtual` (futuras, duas sequências no mês atual, ausência);
  - `useFaturaAtual` lendo a segunda página;
  - `enderecoLista` e a leitura dos parâmetros (válidos e inválidos);
  - lista com destaque indicado, destaque inexistente (cai na atual), destaque em outra página, sem duplicata e erro
    só na região;
  - "voltar" com e sem `state`;
  - `Trilha` (papéis, `aria-current`);
  - cartão com um único link em todos os estados;
  - `AvisoFatura` e `destinoDe` com os destinos novos.

  São atualizados `Cartao.test.tsx`, `Faturas.test.tsx`, `Inicio.test.tsx` e `destino.test.ts`.
- **Playwright**:
  - `faturas.spec.ts`: caminho cartão → lista → fatura → lista → cartão, segunda página e aviso do início com fatura
    vencida antiga;
  - `notificacoes.spec.ts`: destino da notificação de fatura;
  - `parcelamento.spec.ts`: cartão e lista com a mesma atual havendo futuras;
  - `teclado.spec.ts`: o caminho só pelo teclado;
  - novo `telasFaturas.spec.ts`: larguras de 320 a 1920, axe e capturas.

  Os prazos do CI não mudam.
- **Backend**: nenhum teste novo, porque nada no backend muda.

## R10 — Capturas e documentação (FR-017)

- **Capturas**: `CAPTURAR_TELAS=1 npx playwright test e2e/telasFaturas.spec.ts --project=desktop` regenera
  `docs/design/telas/{desktop,mobile}-{11-cartao,14-faturas,15-inicio-aviso-fatura,16-fatura}.png`. Também cria a
  captura nova `-29-faturas-destaque` (lista aberta pelo aviso, com a fatura vencida em destaque).
- **Documentação**:
  - `docs/design/prototipo.md`: nota de que a spec 031 mudou a navegação das faturas sem protótipo próprio;
  - `docs/desenvolvimento.md`: seção "Navegação das faturas (spec 031)";
  - `specs/029-notificacoes-frontend/contracts/frontend.md`: destino `fatura` marcado como substituído pela spec 031.
- **`docs/arquitetura.md`**: nenhum impacto. Não mudam módulos, contratos entre módulos, rotas HTTP da API, eventos,
  filas nem rotinas, e as rotas do frontend continuam as mesmas, só com parâmetros de query novos.
