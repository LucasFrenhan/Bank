# Feature Specification: Navegação das faturas sempre pelo mesmo caminho

**Feature Branch**: `031-navegacao-faturas`

**Created**: 2026-12-16

**Status**: Draft

**Input**: Issue #73, "Frontend: fluxo cartão → faturas → fatura sempre pelo mesmo caminho". Só
navegação e apresentação: nenhuma regra de fatura, pagamento ou notificação muda.

## Contexto

Hoje a fatura é aberta por vários caminhos, mas o "voltar" dela leva sempre à lista. Quem veio do
cartão, do início ou de uma notificação volta para uma tela em que não esteve.

| Ponto de entrada | Hoje | Nesta spec |
|------------------|------|------------|
| Cartão, bloco "Fatura atual" | "Abrir fatura" vai direto à fatura | o bloco leva à lista |
| Cartão, link "Ver faturas" no topo | lista | um único link para a lista na tela |
| Início, aviso de fatura a pagar ou vencida | "Ver fatura" vai direto à fatura | lista, com essa fatura em destaque |
| Notificação de fatura | direto à fatura exata (spec 029) | lista, com essa fatura em destaque |
| Comprovante da compra no cartão | lista | nada muda |
| Avisos de erro com "Ver faturas" | lista | nada muda |

O caminho passa a ser um só: **Cartão › Faturas › fatura escolhida**.

**Problema encontrado na análise**: o bloco "Fatura atual" do cartão mostra a primeira fatura da
lista, que vai da mais nova para a mais antiga. Desde o parcelamento (spec 026), a lista inclui
faturas futuras; com parcelas a vencer, o bloco mostra a fatura futura mais distante como se fosse a
atual. Como o bloco passa a ser a referência para a lista, a correção faz parte desta spec.

## Clarifications

### Session 2026-12-16

- Q: Onde fica o resumo da fatura atual (RN-02 da issue)? → A: No cartão e na lista. O cartão mantém o
  resumo, com um único link para a lista; a lista mostra a fatura atual em destaque no topo, e só
  ali ela é aberta (FR-002, FR-003, FR-005).
- Q: A notificação de fatura continua abrindo a fatura exata, como na spec 029? → A: Não. Ela abre a
  lista com a fatura exata em destaque, como o aviso do início (FR-009, FR-010).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Ir do cartão à fatura e voltar pelo mesmo caminho (Priority: P1)

A PF vê no cartão o resumo da fatura atual e segue para a lista de faturas. Lá, a fatura atual está em
destaque no topo. Ela abre a fatura, volta à lista e, da lista, volta ao cartão.

**Why this priority**: é o objetivo da issue e o caminho mais usado. Sozinha, já elimina a confusão
de voltar para uma tela em que a pessoa não esteve.

**Independent Test**: com um cartão que tem faturas passadas, atual e futuras, ir do cartão à fatura
atual e voltar até o cartão usando só os links da tela.

**Acceptance Scenarios**:

1. **Given** a tela do cartão, **When** a PF procura as faturas, **Then** há um único link para elas,
   que leva à lista, e nenhum que abra uma fatura diretamente.
2. **Given** a lista aberta pelo cartão, **When** ela carrega, **Then** a fatura atual aparece em
   destaque antes das demais.
3. **Given** uma fatura aberta, **When** a PF usa o "voltar" da tela, **Then** chega à lista; **When**
   usa o "voltar" da lista, **Then** chega ao cartão.
4. **Given** compras parceladas com faturas futuras, **When** a PF abre o cartão e depois a lista,
   **Then** as duas telas mostram como atual a fatura do ciclo atual, com os mesmos valor e situação.
5. **Given** a segunda página da lista, **When** a PF abre uma fatura e volta, **Then** retorna à
   segunda página.

---

### User Story 2 - Chegar pela tela inicial ou por uma notificação (Priority: P1)

A PF é avisada de uma fatura a pagar, no início ou no sino. Ao seguir o aviso, chega à lista com a
fatura em questão em destaque e a abre dali.

**Why this priority**: sem ela, a regra "a fatura só é aberta pela lista" não se cumpre. O destaque
evita que a pessoa tenha de procurar a fatura do aviso.

**Independent Test**: com uma fatura vencida que não seja a atual, seguir o aviso do início e a
notificação dela e conferir, nos dois casos, a lista com essa fatura em destaque.

**Acceptance Scenarios**:

1. **Given** uma fatura vencida de um mês anterior, **When** a PF segue o aviso do início, **Then** a
   lista abre com a fatura vencida em destaque no topo, e não a atual.
2. **Given** uma notificação de fatura de um mês com mais de uma fatura, **When** a PF clica nela,
   **Then** a notificação é marcada como lida e a lista destaca exatamente a fatura notificada.
3. **Given** uma fatura antiga, que estaria em outra página da lista, **When** a PF segue a notificação
   dela, **Then** a fatura aparece em destaque sem que seja preciso trocar de página.
4. **Given** a lista aberta por um aviso, **When** a PF abre a fatura em destaque e volta, **Then**
   a lista mostra o mesmo destaque; **When** volta de novo, **Then** chega ao cartão.
5. **Given** uma notificação sem a informação do mês da fatura, **When** a PF clica nela, **Then** a
   lista abre com a fatura atual em destaque.

---

### User Story 3 - Saber onde está (Priority: P2)

Na lista e na fatura, a PF vê o caminho até a tela em que está, por exemplo "Cartão › Faturas ›
Dezembro de 2026", e pode ir a qualquer nível anterior.

**Why this priority**: reforça a previsibilidade, mas o caminho único já funciona sem ela.

**Independent Test**: abrir a lista e uma fatura, em desktop e celular, e conferir os níveis exibidos
e o destino de cada um.

**Acceptance Scenarios**:

1. **Given** a lista aberta, **When** a PF olha o topo, **Then** vê "Cartão › Faturas", com "Cartão"
   levando ao cartão e "Faturas" indicada como a tela atual.
2. **Given** a fatura de dezembro de 2026 aberta, **When** a PF olha o topo, **Then** vê "Cartão ›
   Faturas › Dezembro de 2026", com os dois primeiros níveis levando às respectivas telas.
3. **Given** a segunda fatura de um mesmo mês, **When** ela é aberta, **Then** o último nível a distingue
   da primeira.
4. **Given** uma pessoa que usa leitor de tela, **When** chega ao caminho, **Then** ele é anunciado como
   navegação e a tela atual é identificada.

### Edge Cases

- **Endereço direto da fatura** (favorito, link antigo ou recarregar a página): continua abrindo a
  fatura; "voltar" leva à lista. A regra do caminho único vale para os links do aplicativo.
- **Fatura inexistente**: a tela de erro mantém o caminho e o "voltar" para a lista.
- **Destaque pedido para uma fatura inexistente ou inválida**: a lista abre normalmente, com a fatura
  atual em destaque e sem mensagem de erro.
- **Sem fatura atual ou sem nenhuma fatura**: a lista aparece sem destaque; sem faturas, mantém a
  mensagem de lista vazia. No cartão, o link para a lista continua disponível.
- **Falha ao carregar o resumo no cartão**: só o bloco mostra o erro; o link para a lista continua
  disponível.
- **Mais de uma fatura no mês atual** (uma já adiantada): a fatura atual é a mais recente do mês, a que
  ainda recebe compras, no cartão e na lista.
- **Fatura paga a partir de um aviso**: ao voltar, o destaque mostra a situação atualizada.
- **Botão "voltar" do navegador**: segue o histórico normal; a spec trata só dos links da tela.
- **Perfil PJ**: continua sem acesso às telas de cartão e faturas.

## Requirements *(mandatory)*

### Functional Requirements

**Caminho único**

- **FR-001**: Todo link do aplicativo relacionado a faturas MUST levar à lista de faturas; só os itens
  da lista, inclusive o destacado, MUST abrir uma fatura.
- **FR-002**: A tela do cartão MUST manter o resumo da fatura atual (mês, situação, valor, fechamento e
  vencimento) e MUST ter um único link para as faturas, que leva à lista. O link MUST continuar
  disponível quando o resumo não carregar ou não houver fatura.
- **FR-003**: A fatura atual MUST ser a do ciclo atual, nunca uma futura ou passada, e MUST ser a mesma
  no cartão e na lista. Com mais de uma no mês atual, vale a mais recente.
- **FR-004**: O endereço direto de uma fatura MUST continuar funcionando.

**Destaque na lista**

- **FR-005**: A lista MUST mostrar uma fatura em destaque no topo, antes das demais: a indicada pelo
  ponto de entrada ou, sem indicação válida, a atual.
- **FR-006**: A fatura em destaque MUST aparecer qualquer que seja a página da lista em que estaria, e
  MUST NOT aparecer duas vezes na mesma tela.
- **FR-007**: O destaque MUST mostrar mês, situação, valor e vencimento, MUST ser percebido sem depender
  só de cor e MUST ser identificado para leitores de tela.
- **FR-008**: Quando a fatura em destaque não for a atual, a atual MUST continuar na lista,
  identificada como tal.

**Atalhos**

- **FR-009**: O aviso de fatura do início MUST levar à lista com a fatura do aviso em destaque, e o
  texto do link MUST corresponder a esse destino.
- **FR-010**: A notificação de fatura MUST levar à lista com a fatura exata em destaque, inclusive
  quando o mês tiver mais de uma. A marcação como lida não muda. Esta regra substitui a da spec 029
  para faturas; transferências e cobranças não mudam.

**Voltar e orientação**

- **FR-011**: O "voltar" da fatura MUST levar à lista, e o da lista MUST levar ao cartão, de onde quer
  que a pessoa tenha vindo.
- **FR-012**: Ao voltar da fatura, a lista MUST manter a página e o destaque de quando a fatura foi
  aberta. Sem essa informação (por exemplo, no endereço direto), abre no estado inicial.
- **FR-013**: A lista e a fatura MUST mostrar o caminho (Cartão › Faturas › mês e ano), com os níveis
  anteriores como links e o atual identificado. O nível "Faturas" MUST ter o mesmo destino do
  "voltar" da fatura.
- **FR-014**: O caminho MUST aparecer também durante o carregamento e em caso de erro na fatura.

**Geral**

- **FR-015**: As telas alteradas MUST funcionar em desktop e celular, sem rolagem horizontal, e por
  teclado.
- **FR-016**: Valores, situações, pagamento, adiantamento e notificações enviadas MUST continuar
  como estão.
- **FR-017**: As capturas de tela e a documentação afetadas MUST ser atualizadas na mesma entrega,
  inclusive a regra substituída da spec 029.

### Key Entities

- **Fatura** (Cartões): já existe. Identificada pelo mês e pela ordem dentro dele; tem situação,
  valores, datas e período (futura, atual ou passada). Nada é gravado nesta spec.
- **Notificação** (Notificações): já existe e já informa o mês e a ordem da fatura. Só muda o destino do
  clique.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em 100% dos pontos de entrada do aplicativo (cartão, início, notificações, comprovante e
  avisos de erro), a fatura só é aberta a partir da lista.
- **SC-002**: A partir de qualquer fatura, a pessoa chega ao cartão com exatamente 2 acionamentos de
  "voltar", passando pela lista.
- **SC-003**: De um aviso do início ou de uma notificação, a pessoa chega à fatura certa com no máximo 2
  cliques, sem procurá-la nem trocar de página.
- **SC-004**: Com qualquer quantidade de faturas futuras, cartão e lista mostram a mesma fatura atual,
  a do ciclo em curso.
- **SC-005**: As telas alteradas não têm rolagem horizontal em nenhuma das larguras já validadas pelo
  projeto, e todo o caminho pode ser percorrido só com o teclado.
- **SC-006**: As verificações automatizadas de navegação cobrem todos os pontos de entrada e passam no
  CI.

## Assumptions

- Os três níveis (cartão, lista e fatura) continuam como telas separadas, com os mesmos endereços.
- O link "voltar" permanece junto do caminho exibido: os critérios de aceite da issue o citam, e ele é o
  alvo mais fácil no celular.
- O comprovante da compra já leva à lista e não precisa indicar uma fatura: vale o destaque da atual. Seu
  link "Voltar ao cartão" também permanece.
- As informações necessárias já são fornecidas pelos serviços atuais. Se o planejamento mostrar que
  falta algo para localizar a fatura em destaque, o acréscimo deve ser compatível com o contrato
  existente.
- A mudança não cria módulos, rotas, eventos nem rotinas; o plano confirma se `docs/arquitetura.md`
  é afetado.
- Fora do escopo: filtros ou busca na lista, mudanças no detalhe da fatura além do topo, e o caminho de
  navegação em outras áreas (cobranças, recebíveis e extrato).
