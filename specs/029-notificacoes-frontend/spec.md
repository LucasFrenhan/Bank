# Feature Specification: Área de notificações para PF e PJ (frontend)

**Feature Branch**: `029-notificacoes-frontend`

**Created**: 2026-12-13

**Status**: Draft

**Input**: Issue #72, "Frontend: área de notificações para PF e PJ". Usa a API de notificações
criada na spec 028 (issue #71), já mergeada.

## Contexto

A spec 028 passou a gerar notificações para o cliente e as expõe por quatro operações: listar
(paginado, com filtro de não lidas), contar as não lidas, marcar uma como lida e marcar todas
como lidas. Cada notificação tem tipo, título, mensagem, data de criação, data de leitura e o
recurso a que se refere (transferência, cobrança ou fatura). Hoje nada disso aparece na
interface.

Esta spec cria a área de notificações no frontend: um sino no cabeçalho com a contagem de não
lidas e uma página com a lista, de onde o cliente abre o recurso de cada notificação.

Situação de cada destino ao abrir a notificação:

| Tipo | Recurso | Destino hoje | Ajuste nesta spec |
|------|---------|--------------|-------------------|
| Transferência recebida | transferência | comprovante, que já abre para quem recebe (spec 008) | nenhum |
| Pagamento de cobrança aprovado | cobrança | página da cobrança pelo código; o lojista vê o detalhe | chegar ao código a partir do id |
| Nova cobrança | cobrança | página da cobrança, que oferece "pagar", e a API recusa o pagamento de cobrança direcionada | aviso sem a ação de pagar; a aprovação fica para a #70 |
| Fatura fechada / a vencer | fatura | página da fatura, aberta por competência; a notificação só traz o id da fatura | acréscimo no contrato da notificação |

## Clarifications

### Session 2026-12-13

- Q: Como o clique numa notificação de fatura leva à fatura, se a notificação só traz o id e a
  tela abre por competência? → A: Esta spec faz um acréscimo no backend (só acréscimo,
  Princípio V) para a notificação de fatura informar o necessário para abrir a fatura exata.
- Q: A aprovação da cobrança direcionada (com o cartão da PF) entra nesta spec? → A: Não. Esta
  spec mostra a cobrança direcionada sem a ação de pagar, com um aviso de que a aprovação ainda
  não está disponível pela interface. A aprovação, a recusa, a expiração e a lista de recebidas
  ficam para a #70.
- Q: Ao clicar no sino, o cliente vai direto para a página ou vê primeiro um painel com as mais
  recentes? → A: Abre um painel, no desktop e no celular, com as notificações mais recentes e o
  link "Ver todas"; a página `/notificacoes` fica para o histórico completo.
- Q: Na página de histórico, lidas e não lidas ficam em blocos separados ou numa lista única? →
  A: Lista única por data, com as não lidas destacadas e o filtro "Todas / Não lidas"; é assim
  que a página atende a separação pedida na RN-02 da issue.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Ver quantas notificações não lidas existem (Priority: P1)

Em qualquer página autenticada com cabeçalho, o cliente (PF ou PJ) vê um sino com o número de
notificações não lidas. O número se atualiza sozinho de tempos em tempos, sem recarregar a
página.

**Why this priority**: é o ponto de entrada da área e o que faz o cliente perceber que algo
aconteceu. Sozinho, já avisa que há novidades.

**Independent Test**: com um usuário que tem notificações não lidas, abrir o início e conferir o
número no sino; gerar uma nova notificação e conferir que o número aumenta sem recarregar.

**Acceptance Scenarios**:

1. **Given** um cliente com 3 notificações não lidas, **When** ele abre qualquer página com
   cabeçalho, **Then** o sino mostra 3.
2. **Given** um cliente sem notificações não lidas, **When** ele abre o início, **Then** o sino
   aparece sem número e o nome acessível diz que não há notificações não lidas.
3. **Given** a página aberta e uma nova notificação gerada, **When** passa o intervalo de
   atualização, **Then** o número aumenta e o leitor de tela anuncia a nova contagem.
4. **Given** mais de 99 não lidas, **When** o sino é exibido, **Then** mostra "99+" e o nome
   acessível informa o número exato.

---

### User Story 2 - Ler as notificações e abrir o recurso (Priority: P1)

O cliente clica no sino e um painel abre com as notificações mais recentes, as não lidas
destacadas. Ao clicar numa notificação (no painel ou na página de histórico), ela é marcada como
lida e o cliente é levado ao recurso: comprovante da transferência, cobrança ou fatura. Pelo link
"Ver todas", chega à página `/notificacoes`, com o histórico completo.

**Why this priority**: é o objetivo da issue: ver e abrir as notificações pela interface.

**Independent Test**: com notificações dos tipos transferência, cobrança e fatura, abrir o
painel, clicar em cada uma e conferir o destino e que o sino diminui; repetir pela página.

**Acceptance Scenarios**:

1. **Given** notificações lidas e não lidas, **When** o cliente clica no sino, **Then** um painel
   abre com as 5 notificações mais recentes (lidas ou não), cada uma com título, mensagem e há
   quanto tempo foi criada, as não lidas destacadas de forma visível e anunciada ao leitor de
   tela, e o link "Ver todas".
2. **Given** o painel aberto, **When** o cliente tecla Esc, clica fora ou clica de novo no sino,
   **Then** o painel fecha e o foco volta ao sino.
3. **Given** o painel aberto, **When** o cliente usa "Ver todas", **Then** a página
   `/notificacoes` abre com o histórico, das mais recentes para as mais antigas.
4. **Given** uma notificação não lida de transferência recebida, no painel ou na página, **When**
   o cliente clica nela, **Then** ela fica lida, o sino diminui em 1, o painel fecha e o
   comprovante da transferência abre.
5. **Given** uma notificação de pagamento de cobrança aprovado (lojista PJ), **When** o lojista
   clica nela, **Then** abre o detalhe daquela cobrança.
6. **Given** uma notificação de fatura fechada ou a vencer (PF), **When** a cliente clica nela,
   **Then** abre exatamente aquela fatura, mesmo quando há mais de uma fatura na competência.
7. **Given** uma notificação já lida, **When** o cliente clica nela, **Then** o recurso abre e a
   contagem não muda.
8. **Given** mais notificações do que cabem numa página da lista do histórico, **When** o cliente
   avança na lista, **Then** vê as seguintes, na mesma ordem.
9. **Given** uma tela de celular, **When** o cliente abre o painel, **Then** ele ocupa a largura
   da tela, sem rolagem horizontal, com as mesmas ações do desktop.

---

### User Story 3 - Filtrar e marcar todas como lidas (Priority: P2)

Na página de notificações, o cliente alterna entre "Todas" e "Não lidas" e pode marcar todas
como lidas de uma vez.

**Why this priority**: organiza a lista quando há muitas notificações, mas a área já é útil sem
isso.

**Independent Test**: com 5 não lidas, filtrar por não lidas, marcar todas e conferir que a lista
de não lidas fica vazia e o sino zera.

**Acceptance Scenarios**:

1. **Given** notificações lidas e não lidas, **When** o cliente escolhe "Não lidas", **Then** só
   as não lidas aparecem, e a escolha continua ao recarregar a página.
2. **Given** 5 não lidas, **When** o cliente usa "Marcar todas como lidas", **Then** todas ficam
   lidas, o sino zera e uma mensagem confirma quantas foram marcadas.
3. **Given** nenhuma não lida, **When** a página é exibida, **Then** a ação "Marcar todas como
   lidas" não aparece ou fica indisponível.

---

### User Story 4 - PF abre a nova cobrança direcionada a ela (Priority: P2)

A PF que recebe uma notificação de nova cobrança abre a cobrança e vê quem cobrou, o valor e a
descrição, com um aviso de que a aprovação pelo cartão ainda não está disponível pela interface.
Ela não vê a ação de pagar, que a API recusaria.

**Why this priority**: evita um caminho quebrado (pagar uma cobrança que só pode ser aprovada),
mas a aprovação em si é da #70.

**Independent Test**: emitir uma cobrança direcionada a uma PF, abrir pela notificação e
conferir os dados, o aviso e a ausência do botão de pagar.

**Acceptance Scenarios**:

1. **Given** uma cobrança direcionada pendente, **When** a PF destinatária a abre pela
   notificação, **Then** vê lojista, valor e descrição, um aviso de que a aprovação ainda não
   está disponível pela interface e nenhuma ação de pagamento.
2. **Given** uma cobrança direcionada já paga ou cancelada, **When** a PF a abre, **Then** vê a
   situação da cobrança, como já acontece com as outras cobranças.
3. **Given** uma cobrança por link pendente, **When** uma PF a abre, **Then** o pagamento
   continua como hoje.

---

### User Story 5 - Estados vazio, de carregamento e de erro (Priority: P2)

O cliente entende o que está acontecendo quando não há notificações, enquanto a lista carrega e
quando a API falha.

**Why this priority**: faz parte dos critérios da issue (RN-04) e evita telas em branco.

**Independent Test**: com usuário sem notificações e com a API respondendo erro, abrir a página
e conferir as mensagens e a opção de tentar de novo.

**Acceptance Scenarios**:

1. **Given** um cliente sem notificações, **When** abre a página, **Then** vê uma mensagem
   própria de que ainda não há notificações.
2. **Given** o filtro "Não lidas" e nenhuma não lida, **When** a página é exibida, **Then** vê
   uma mensagem de que não há notificações não lidas, com acesso a "Todas".
3. **Given** a API de lista falhando, **When** o cliente abre a página, **Then** vê uma mensagem
   de erro com a opção de tentar de novo, no padrão das outras telas.
4. **Given** a contagem falhando, **When** o cabeçalho é exibido, **Then** o sino continua
   acessível, sem número, e nenhuma mensagem de erro interrompe a página atual.

---

### Edge Cases

- Tipo de notificação ou tipo de recurso desconhecido (a API avisa que podem surgir novos):
  a notificação aparece com título e mensagem; se o tipo de recurso for desconhecido, o clique
  só a marca como lida, sem navegar.
- Marcar como lida falha (rede ou erro da API): o recurso abre mesmo assim; a notificação
  continua não lida e o sino se corrige na próxima atualização.
- Notificação que deixou de existir (fora dos 90 dias de retenção ou removida enquanto a página
  estava aberta): marcar como lida responde "não encontrada"; o recurso abre se ainda existir e
  a lista se atualiza.
- Recurso que não abre mais (por exemplo, cobrança que o usuário não pode ver): a página de
  destino mostra o seu estado de "não encontrado", como já faz hoje.
- Duas abas abertas: marcar como lida numa aba atualiza o sino da outra no máximo na próxima
  atualização.
- Aba em segundo plano: a contagem não é consultada enquanto a aba está oculta e é atualizada ao
  voltar.
- Sessão expirada durante a atualização: segue o tratamento de sessão já existente, sem mensagem
  de erro própria do sino.
- Marcar todas enquanto chega uma notificação nova: a nova continua não lida (a API só marca as
  existentes no momento) e aparece na próxima atualização.
- Cliques repetidos na mesma notificação ou em "marcar todas": não geram erro nem contagem
  negativa.

## Requirements *(mandatory)*

### Functional Requirements

**Indicador (sino)**

- **FR-001**: O cabeçalho das páginas autenticadas MUST mostrar um sino, para PF e PJ, com a
  quantidade de notificações não lidas do usuário. "Cabeçalho", nesta spec, é o topo do menu
  lateral no desktop, ao lado da marca, e uma barra superior nova no celular (marca e sino),
  como no [protótipo](../../docs/design/prototipo.md#notificações-spec-029).
- **FR-002**: Sem não lidas, o sino MUST aparecer sem número; acima de 99, MUST mostrar "99+".
- **FR-003**: A contagem MUST ser consultada ao abrir a página e depois a cada 30 segundos
  enquanto a aba estiver visível, e MUST ser consultada de novo ao voltar a uma aba oculta.
- **FR-004**: A contagem MUST ser atualizada logo após o usuário marcar uma ou todas como lidas,
  sem esperar o próximo intervalo.
- **FR-005**: O sino MUST ter nome acessível com a contagem exata (por exemplo,
  "Notificações, 3 não lidas") e a mudança da contagem MUST ser anunciada por leitor de tela de
  forma educada (sem interromper), uma vez por mudança.
- **FR-006**: O sino MUST abrir e fechar o painel de notificações e ser acionável por teclado,
  informando ao leitor de tela se o painel está aberto ou fechado.
- **FR-007**: Falha na contagem MUST NOT interromper a página atual: o sino continua acessível,
  sem número.

**Painel de notificações**

- **FR-025**: O painel MUST abrir junto ao sino, no desktop e no celular (no celular, na largura
  da tela), com as 5 notificações mais recentes do usuário, lidas ou não, consultadas a cada
  abertura, e o link "Ver todas" para a página `/notificacoes`.
- **FR-026**: O painel MUST fechar com Esc, clique fora, novo clique no sino, uso de "Ver todas"
  ou abertura de uma notificação; ao fechar sem navegar, o foco MUST voltar ao sino. Com o
  painel aberto, o foco MUST ir para o painel e a navegação por teclado MUST percorrer as
  notificações e o link "Ver todas".
- **FR-027**: O painel MUST ter estado de carregamento, estado vazio ("Nenhuma notificação por
  aqui") e estado de erro com "Tentar de novo", sem afetar a página por trás dele.
- **FR-028**: "Marcar todas como lidas" fica só na página `/notificacoes`; o painel não tem
  filtro nem paginação.

**Página de notificações (histórico)**

- **FR-008**: MUST existir a página `/notificacoes`, só para usuários autenticados, com as
  notificações do usuário das mais recentes para as mais antigas, como a API devolve.
- **FR-009**: A página MUST mostrar uma lista única, lidas e não lidas juntas na ordem da API,
  sem blocos separados. Cada notificação MUST mostrar título, mensagem e data de criação
  (relativa e, ao inspecionar, completa), e as não lidas MUST ser distinguidas por mais de um
  sinal visual (não só cor) e por texto acessível. A separação entre lidas e não lidas é feita
  por esse destaque e pelo filtro da FR-011.
- **FR-010**: A lista MUST ser paginada, no padrão de listas paginadas do sistema.
- **FR-011**: O usuário MUST poder alternar entre "Todas" e "Não lidas"; a escolha MUST ficar na
  URL, para sobreviver ao recarregar e ao voltar do recurso.
- **FR-012**: MUST existir a ação "Marcar todas como lidas", disponível só quando há não lidas;
  ao concluir, MUST informar quantas foram marcadas e atualizar a lista e o sino.
- **FR-013**: A página MUST ter estado de carregamento, estado vazio próprio para "Todas" e
  para "Não lidas", e estado de erro com "Tentar de novo", no padrão das outras telas.

**Abrir uma notificação**

- **FR-014**: Clicar numa notificação não lida, no painel ou na página, MUST marcá-la como lida
  e levar ao recurso; numa já lida, MUST só levar ao recurso. O comportamento é o mesmo nos dois
  lugares.
- **FR-015**: A falha ao marcar como lida MUST NOT impedir a navegação ao recurso.
- **FR-016**: Os destinos MUST ser: transferência → comprovante da transferência; cobrança →
  página da cobrança (detalhe para o lojista, cobrança para a PF); fatura → a fatura exata da
  notificação.
- **FR-017**: Notificação com tipo de recurso desconhecido MUST aparecer na lista e, ao ser
  clicada, só ser marcada como lida, sem navegar; tipo de notificação desconhecido MUST ser
  exibido com o título e a mensagem recebidos.
- **FR-018**: Cada notificação MUST ser um elemento interativo único, acionável por teclado, com
  nome acessível que inclua o título e o estado de lida ou não lida.

**Acréscimos de apoio**

- **FR-019**: O contrato da notificação de fatura MUST passar a informar o necessário para abrir
  a fatura exata (competência e sequência), só por acréscimo (Princípio V), inclusive para as
  notificações de fatura já gravadas.
- **FR-020**: A partir do id de uma cobrança, o frontend MUST chegar à página da cobrança, sem
  exigir do usuário o código.
- **FR-021**: Na página de uma cobrança direcionada pendente, a PF destinatária MUST ver lojista,
  valor e descrição e um aviso de que a aprovação ainda não está disponível pela interface, sem
  ação de pagamento. As cobranças por link e as outras situações MUST continuar como hoje.

**Layout e qualidade**

- **FR-022**: O sino, o painel e a página MUST ter versão desktop e mobile, no design system
  atual, e funcionar só com teclado, com foco visível.
- **FR-023**: Os tipos do cliente da API MUST ser regenerados a partir do OpenAPI atual, e as
  respostas da API de notificações MUST ter mocks para os testes.
- **FR-024**: MUST haver testes de componente do sino, do painel, da página e da abertura de
  cada tipo de recurso, e testes de ponta a ponta para PF e PJ abrindo uma notificação pelo
  painel e vendo o contador diminuir.

### Key Entities *(include if feature involves data)*

- **Notificação** (Notificações): já existe (spec 028). O frontend só a lê e a marca como lida:
  tipo, título, mensagem, recurso (tipo e id), criada em, lida em. Recebe um acréscimo de
  leitura para o recurso fatura (FR-019).
- **Contagem de não lidas** (Notificações): número derivado, consultado periodicamente.
- **Recurso** (Transferências, Cobranças ou Cartões): referenciado só pelo id (e, na fatura,
  pela competência e sequência). O frontend abre a página que já existe de cada módulo; os dados
  ficam com o módulo dono.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: PF e PJ abrem, a partir de uma notificação, o recurso correto em 100% dos tipos
  conhecidos (transferência, cobrança e fatura), em no máximo 2 interações a partir de qualquer
  página com cabeçalho (sino e notificação).
- **SC-002**: Depois de marcar uma ou todas como lidas, o sino mostra a contagem correta assim
  que a ação termina, sem recarregar a página.
- **SC-003**: Uma notificação nova aparece na contagem em até 30 segundos com a aba visível.
- **SC-004**: Com a aba oculta, nenhuma consulta de contagem é feita.
- **SC-005**: Todas as ações da área (abrir e fechar o painel, filtrar, paginar, abrir uma
  notificação, marcar todas) são concluídas só com teclado, e a mudança de contagem é anunciada por leitor
  de tela.
- **SC-006**: A área funciona em telas de celular e de desktop sem rolagem horizontal.
- **SC-007**: A PF destinatária de uma cobrança direcionada nunca vê uma ação de pagamento que a
  API recusaria.
- **SC-008**: Testes de componente e de ponta a ponta da área ficam verdes no CI.

## Assumptions

- O sino abre um painel com as 5 mais recentes, em desktop e mobile; a página `/notificacoes` é
  o histórico completo, com filtro, paginação e "Marcar todas como lidas".
- Atualização por consulta periódica, como decidido na spec 028; tempo real fica fora de escopo.
  O intervalo de 30 segundos segue o equilíbrio entre aviso rápido e carga, e as listas que já se
  atualizam sozinhas no sistema usam o mesmo cuidado de parar com a aba oculta.
- A lista exibe só o que a API devolve: notificações dos últimos 90 dias (retenção da spec 028).
- As listas não se atualizam sozinhas: o painel é consultado a cada abertura, e a página ao
  abrir, ao filtrar, ao paginar e depois das ações. Só a contagem é periódica.
- O sino aparece nas páginas autenticadas que usam o layout padrão (menu lateral no desktop,
  barra inferior no celular). Páginas em fluxo de etapas, sem esse layout (por exemplo,
  transferir e pagar cobrança), não ganham o sino.
- O app não tinha cabeçalho: o protótipo aprovado põe o sino no topo do menu lateral (o painel
  abre para a direita, por cima do conteúdo) e cria no celular uma barra superior com a marca e
  o sino; a barra inferior continua com 4 itens (spec 015).
- O comprovante de transferência já abre para quem recebe (spec 008), e o detalhe de cobrança já
  abre para o lojista; esta spec só os usa como destino.
- O acréscimo da fatura (FR-019) é feito no backend, no módulo dono da notificação ou da fatura,
  respeitando as fronteiras dos módulos (Princípio VIII); a forma exata fica para o plano.
- A aprovação da cobrança direcionada, a recusa, a expiração e a lista de cobranças recebidas
  ficam para a #70.
- Textos em português, com datas no fuso e no formato já usados no frontend.
