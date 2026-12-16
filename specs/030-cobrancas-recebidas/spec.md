# Feature Specification: Cobranças recebidas pela PF: aprovar, recusar e expirar

**Feature Branch**: `030-cobrancas-recebidas`

**Created**: 2026-12-15

**Status**: Draft

**Input**: Issue #70, "Cobranças: PJ emite para a PF, que é notificada e confirma a compra". Backend
e frontend. Completa a cobrança direcionada criada na spec 028 e a área de notificações da spec 029.

## Contexto

Existem dois tipos de cobrança. A **cobrança por link** é aberta: o lojista compartilha o link ou o
código curto e qualquer PF paga digitando os dados do cartão. A **cobrança direcionada** é emitida
para uma PF identificada pelo CPF, que é notificada e a aprova com o próprio cartão; só o lojista e
a destinatária a veem.

A cobrança direcionada ainda está pela metade:

| Etapa | Situação hoje | Nesta spec |
|-------|---------------|------------|
| Emitir para uma PF | só pela API (spec 028) | tela da PJ, com prazo de validade |
| Avisar a PF | pronto (specs 028 e 029) | nada muda |
| Ver as cobranças recebidas | não existe; a PF só chega pela notificação | lista de recebidas |
| Conferir e aprovar | pronto na API; a tela avisa que ainda não está disponível (spec 029) | tela de aprovação com as parcelas |
| Recusar | não existe | ação da PF, com aviso ao lojista |
| Prazo | a cobrança pendente nunca expira | prazo escolhido na emissão e expiração |
| Acompanhar o resultado | lista e detalhe só conhecem pendente, paga e cancelada | situações recusada e expirada, destinatária e prazo |

Nesta spec, **recusa** é a decisão da PF de não aceitar a cobrança, e encerra a cobrança. Ela é
diferente da **recusa da bandeira** (por exemplo, limite insuficiente), que já existe: essa mantém a
cobrança pendente e a PF pode tentar de novo.

## Clarifications

### Session 2026-12-15

- Q: Como é definido o prazo de validade da cobrança direcionada? → A: A PJ escolhe na emissão, de 1
  a 30 dias, com 7 dias como padrão. A cobrança vale até o fim do último dia (FR-001, FR-002).
- Q: A PJ pode limitar o número de parcelas? → A: Não. A PF escolhe entre as parcelas já permitidas
  pela spec 026 (FR-010).
- Q: Além da recusa e do pagamento, o que gera notificação? → A: A expiração avisa a PJ, e o
  cancelamento avisa a PF. Não há lembrete antes do fim do prazo (FR-019, FR-020).
- Q: O link aberto continua existindo (RN-07 da issue)? → A: Sim, decidido na spec 028. A cobrança
  por link continua como está, sem prazo e sem recusa (FR-006).
- Q: Ao recusar uma cobrança, a PF deve poder informar o motivo ao lojista? → A: Não. A PF só confirma
  a recusa (FR-013, FR-018).
- Q: Por onde a PF deve chegar à lista de cobranças recebidas no celular e no desktop? → A: Por um
  bloco "Cobranças" no Início, sempre visível e com a quantidade de pendentes; no desktop, também por
  um item no menu. A barra do celular continua com 4 itens (FR-017).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - PF confere e aprova a cobrança (Priority: P1)

A PF abre a cobrança enviada para ela, confere lojista, valor, descrição e prazo, vê o cartão que
será usado, escolhe as parcelas e confirma. Não digita dados do cartão. Aprovada, vê o comprovante;
recusada pela bandeira, vê o motivo e pode tentar de novo.

**Why this priority**: é o objetivo da issue. A aprovação já existe no backend, mas a PF não
consegue usá-la; sem esta história, a cobrança direcionada não pode ser paga pela interface.

**Independent Test**: com uma cobrança direcionada pendente, abrir pela notificação, escolher as
parcelas, confirmar e conferir o comprovante, a compra na fatura e a notificação ao lojista.

**Acceptance Scenarios**:

1. **Given** uma cobrança direcionada pendente, **When** a destinatária a abre pela notificação,
   **Then** vê lojista, valor, descrição, prazo, o cartão que será usado (bandeira e 4 últimos
   dígitos), as opções de parcelamento e as ações de aprovar e de recusar.
2. **Given** a cobrança aberta, **When** ela escolhe 3 parcelas e confirma, **Then** a compra é
   registrada no cartão dela em 3 parcelas, o comprovante é exibido e o lojista recebe a notificação
   de pagamento aprovado.
3. **Given** limite insuficiente, **When** ela confirma, **Then** vê o motivo da recusa da bandeira,
   a cobrança continua pendente e ela pode tentar de novo ou recusar.
4. **Given** uma PF cujo cartão não está ativo (vencido ou ainda não registrado na bandeira),
   **When** abre a cobrança ou confirma, **Then** é informada de que precisa de um cartão ativo, a
   cobrança continua pendente e ainda pode ser recusada.
5. **Given** a confirmação já enviada, **When** ela clica de novo ou a resposta se perde e o envio é
   repetido, **Then** existe uma única compra.

---

### User Story 2 - PF vê as cobranças recebidas (Priority: P1)

A PF tem uma lista das cobranças enviadas para ela, das mais recentes para as mais antigas, com
lojista, valor, situação e prazo, e filtra por situação. Dali abre cada cobrança.

**Why this priority**: sem a lista, a PF depende da notificação, que some em 90 dias e pode já ter
sido lida. É o que permite encontrar a cobrança "sem precisar de link externo".

**Independent Test**: com cobranças direcionadas a duas PFs em situações diferentes, cada uma vê só
as próprias, filtra as pendentes e abre uma delas.

**Acceptance Scenarios**:

1. **Given** uma PF com 25 cobranças recebidas, **When** abre a lista, **Then** vê a primeira página
   das mais recentes, com o total para paginar.
2. **Given** cobranças em várias situações, **When** ela filtra por pendentes, **Then** vê só as que
   ainda pode aprovar ou recusar; a escolha continua ao recarregar e ao voltar da cobrança.
3. **Given** cobranças enviadas a outra PF e cobranças por link que ela pagou, **When** abre a lista,
   **Then** nenhuma delas aparece.
4. **Given** uma PF sem cobranças recebidas, **When** abre a lista, **Then** vê uma mensagem própria.
5. **Given** uma PJ, **When** tenta consultar a lista de recebidas, **Then** é recusada por falta de
   permissão.
6. **Given** uma PF com 2 cobranças pendentes e 1 expirada, **When** abre o Início, **Then** o bloco
   "Cobranças" indica 2 pendentes e leva à lista; sem pendentes, o bloco continua visível e diz isso.

---

### User Story 3 - PF recusa a cobrança e a PJ é avisada (Priority: P1)

A PF que não reconhece ou não quer a cobrança a recusa, depois de confirmar a intenção. A cobrança é
encerrada e o lojista recebe uma notificação.

**Why this priority**: é critério de aceite da issue e dá à PF uma saída para cobranças indevidas.

**Independent Test**: recusar uma cobrança pendente e conferir a situação para os dois lados, uma
única notificação ao lojista e a impossibilidade de aprovar depois.

**Acceptance Scenarios**:

1. **Given** uma cobrança direcionada pendente, **When** a destinatária a recusa e confirma, **Then**
   ela passa a recusada, com data, e o lojista recebe uma notificação com o valor que abre a cobrança.
2. **Given** o pedido de confirmação da recusa, **When** ela desiste, **Then** nada muda.
3. **Given** uma cobrança já paga, recusada, cancelada ou expirada, **When** ela tenta recusar,
   **Then** é informada de que a cobrança não está mais pendente e nada muda.
4. **Given** uma cobrança direcionada a outra PF, **When** alguém tenta recusá-la, **Then** recebe a
   mesma resposta de "não encontrada" de uma cobrança inexistente.
5. **Given** uma cobrança por link, **When** uma PF tenta recusá-la, **Then** a recusa é rejeitada.

---

### User Story 4 - PJ emite para uma PF e acompanha o resultado (Priority: P2)

Na tela de nova cobrança, a PJ escolhe entre gerar um link ou enviar para uma pessoa. Para enviar,
informa o CPF e o prazo. Na lista e no detalhe, vê para quem enviou, até quando vale e se foi paga,
recusada, cancelada ou expirada.

**Why this priority**: a emissão direcionada já funciona pela API e a PF já consegue agir com as
histórias anteriores; esta leva a emissão à interface.

**Independent Test**: emitir pela tela para uma PF com cartão, conferir destinatária e prazo no
detalhe e acompanhar a mudança de situação depois da resposta da PF.

**Acceptance Scenarios**:

1. **Given** a tela de nova cobrança, **When** a PJ escolhe enviar para uma pessoa, informa CPF,
   valor e descrição e mantém o prazo padrão, **Then** a cobrança é emitida com prazo de 7 dias e a
   PF é notificada.
2. **Given** a opção de gerar link, **When** a PJ emite, **Then** tudo funciona como hoje, sem CPF
   nem prazo.
3. **Given** um CPF inválido, sem cadastro ou sem cartão ativo, **When** a PJ emite, **Then** vê o
   erro no campo do CPF, os outros campos preenchidos são mantidos e nenhuma cobrança é criada.
4. **Given** um prazo menor que 1 ou maior que 30 dias, **When** a PJ emite, **Then** vê o erro no
   campo do prazo e nenhuma cobrança é criada.
5. **Given** uma cobrança direcionada, **When** a PJ abre o detalhe, **Then** vê o nome e o documento
   mascarado da destinatária, o prazo e a situação, e nenhuma opção de compartilhar link ou código.
6. **Given** cobranças recusadas e expiradas, **When** a PJ filtra a lista por essas situações,
   **Then** vê só elas.
7. **Given** uma cobrança direcionada pendente, **When** a PJ a cancela, **Then** a destinatária
   recebe uma notificação de cobrança cancelada.

---

### User Story 5 - Cobrança não respondida expira (Priority: P2)

Uma cobrança direcionada que não foi respondida até o fim do prazo expira: a PF não pode mais
aprová-la nem recusá-la, e o lojista é avisado.

**Why this priority**: evita cobranças pendentes para sempre, mas o fluxo principal já entrega valor
sem ela.

**Independent Test**: com uma cobrança cujo prazo terminou, conferir que a aprovação é rejeitada,
que a situação é expirada para os dois lados e que o lojista tem uma única notificação.

**Acceptance Scenarios**:

1. **Given** uma cobrança emitida no dia 10 com prazo de 7 dias, **When** a PF a aprova no dia 17 às
   23h, horário de Brasília, **Then** a aprovação segue normalmente.
2. **Given** a mesma cobrança sem resposta, **When** começa o dia 18, **Then** ela aparece como
   expirada para os dois, e aprovar, recusar ou cancelar é rejeitado.
3. **Given** uma cobrança expirada, **When** a expiração é processada, **Then** o lojista recebe uma
   única notificação, mesmo que o processamento rode várias vezes.
4. **Given** uma cobrança paga, recusada ou cancelada antes do fim do prazo, **When** o prazo acaba,
   **Then** a situação não muda e ninguém é notificado.
5. **Given** uma cobrança por link pendente há meses, **When** a expiração é processada, **Then** ela
   continua pendente.

### Edge Cases

- **Respostas simultâneas** (aprovar e recusar em duas abas, aprovar enquanto o lojista cancela, ou
  aprovar no instante em que expira): só um resultado vale, e o outro recebe "não está mais
  pendente". Se a aprovação perder, não sobra compra nem limite comprometido no cartão.
- **Aprovação iniciada dentro do prazo** e respondida pela bandeira logo depois dele: vale o momento
  em que a PF confirmou. Exceção: se a expiração for registrada antes de a aprovação começar a ser
  processada, a cobrança fica expirada, a aprovação é rejeitada e nada é comprado.
- **Bandeira fora do ar na aprovação**: a PF é informada, a cobrança continua pendente e o prazo não
  é estendido.
- **Processamento da expiração parado ou atrasado**: a cobrança vencida já aparece como expirada e
  não pode ser aprovada; só a notificação ao lojista atrasa.
- **Cobranças direcionadas pendentes anteriores a esta spec**, sem prazo: recebem 7 dias contados da
  implantação, para não expirarem de surpresa.
- **Cobrança que muda de situação com a tela aberta**: a ação mostra a situação atual, sem erro
  genérico.
- **Notificação de nova cobrança aberta depois de encerrada**: mostra a situação (paga, recusada,
  cancelada ou expirada), sem ações.
- **Emissão direcionada sem prazo**, por quem já usa a API: recebe o padrão de 7 dias. **Prazo numa
  cobrança por link**: rejeitado como erro de validação.
- **Cobrança paga e depois estornada**: continua com as regras da spec 027.
- **PJ destinatária, ou o próprio lojista**: já rejeitados na emissão (spec 028).

## Requirements *(mandatory)*

### Functional Requirements

**Prazo e expiração**

- **FR-001**: Na emissão da cobrança direcionada, a PJ MUST poder informar o prazo em dias corridos,
  de 1 a 30; sem informar, MUST valer 7 dias. Fora do intervalo, a emissão MUST ser rejeitada como
  erro de validação no campo do prazo.
- **FR-002**: A cobrança MUST valer até o fim do dia que resulta da data de emissão mais o prazo, no
  horário de Brasília. O prazo MUST NOT mudar depois da emissão.
- **FR-003**: Encerrado o prazo, a cobrança pendente MUST ser tratada como expirada em toda consulta,
  filtro e ação, mesmo antes de a expiração ser processada.
- **FR-004**: O sistema MUST registrar a expiração periodicamente e sem ação do usuário, uma única
  vez por cobrança, inclusive depois de uma parada.
- **FR-005**: As cobranças direcionadas pendentes já existentes MUST receber prazo de 7 dias contados
  da implantação.
- **FR-006**: A cobrança por link MUST continuar como está: sem prazo, sem expiração e sem recusa;
  informar prazo nela MUST ser rejeitado como erro de validação.

**Situações**

- **FR-007**: A cobrança direcionada MUST ter, além de pendente, paga e cancelada, as situações
  recusada e expirada, ambas definitivas e com a data em que ocorreram.
- **FR-008**: Aprovar, recusar, cancelar e expirar a mesma cobrança MUST resultar em uma única
  situação definitiva. A ação que perder MUST ser informada de que a cobrança não está mais pendente
  e MUST NOT deixar compra, limite comprometido nem notificação.

**Aprovação e recusa pela PF**

- **FR-009**: A tela da cobrança direcionada pendente MUST mostrar à destinatária lojista, valor,
  descrição, prazo e cartão (bandeira e 4 últimos dígitos), e permitir aprovar ou recusar. Ela
  substitui o aviso de "ainda não disponível" da spec 029.
- **FR-010**: Para aprovar, a PF MUST escolher entre as parcelas permitidas pela spec 026, vendo o
  valor de cada parcela e o total, sem digitar dados do cartão.
- **FR-011**: Aprovada, a PF MUST ver o comprovante; recusada pela bandeira, MUST ver o motivo e
  continuar podendo aprovar ou recusar.
- **FR-012**: Repetir o envio da mesma aprovação MUST NOT gerar mais de uma compra.
- **FR-013**: Só a destinatária MUST poder recusar a cobrança, só enquanto pendente e depois de
  confirmar a intenção. Para qualquer outra pessoa, exceto o lojista, a cobrança MUST ser tratada
  como inexistente; o lojista MUST ser recusado por falta de permissão. A recusa MUST NOT pedir nem
  registrar motivo.

**Lista de recebidas**

- **FR-014**: A PF MUST poder listar as cobranças direcionadas a ela, das mais recentes para as mais
  antigas, paginadas no padrão do sistema, com lojista, valor, descrição e situação. O
  prazo MUST aparecer nas pendentes e nas expiradas.
- **FR-015**: A lista MUST poder ser filtrada por situação (pendentes, pagas, recusadas, canceladas e
  expiradas), e a escolha MUST sobreviver ao recarregar e ao voltar da cobrança.
- **FR-016**: A lista MUST conter só cobranças do próprio usuário, e só PF MUST poder consultá-la.
- **FR-017**: O Início da PF MUST ter um bloco "Cobranças", sempre visível, com a quantidade de
  pendentes, que leva à lista. No desktop, o menu da PF MUST ter também um item para a lista; a barra
  do celular MUST continuar com os 4 itens atuais. A falha ao consultar as pendentes MUST NOT impedir
  o uso do resto do Início nem o acesso à lista.

**Notificações**

- **FR-018**: A recusa pela PF MUST gerar uma notificação ao lojista, e só a ele.
- **FR-019**: A expiração MUST gerar uma notificação ao lojista, e só a ele.
- **FR-020**: O cancelamento de uma cobrança direcionada MUST gerar uma notificação à destinatária, e
  só a ela. O cancelamento de uma cobrança por link MUST NOT gerar notificação.
- **FR-021**: Cada uma MUST ser criada no máximo uma vez por cobrança, conter o valor e a contraparte
  sem dados sensíveis, e abrir a cobrança ao ser clicada. A falha ao notificar MUST NOT desfazer nem
  atrasar a operação de origem.
- **FR-022**: Recusa, expiração e cancelamento MUST ser publicados como eventos versionados, de forma
  consistente com a mudança de situação e com o que a notificação precisa no próprio conteúdo.

**Emissão e acompanhamento pela PJ**

- **FR-023**: A tela de nova cobrança MUST permitir escolher entre gerar um link e enviar para uma
  pessoa; ao enviar, MUST pedir CPF e prazo, com o prazo padrão preenchido e a data final visível.
- **FR-024**: Erros no CPF ou no prazo MUST aparecer no respectivo campo, sem perder o que foi
  preenchido.
- **FR-025**: A lista e o detalhe da PJ MUST mostrar, na cobrança direcionada, a destinatária (no
  detalhe, com o documento mascarado) e a situação, incluindo recusada e expirada, com filtro por
  elas. O prazo MUST aparecer sempre no detalhe, se a cobrança o tiver, e, na lista, nas pendentes e
  nas expiradas.
- **FR-026**: O detalhe da cobrança direcionada MUST NOT oferecer compartilhamento por link ou código.

**Qualidade e compatibilidade**

- **FR-027**: As mudanças nos contratos existentes MUST ser só acréscimos: quem emite sem prazo ou
  usa cobrança por link MUST continuar funcionando sem alteração.
- **FR-028**: O sistema MUST medir as cobranças recusadas e expiradas, sem dados sensíveis.
- **FR-029**: As telas MUST ter versão desktop e mobile, funcionar só com teclado, com foco visível, e
  ter estados de carregamento, vazio e erro no padrão das outras telas.
- **FR-030**: MUST haver testes de integração de cada regra e testes de ponta a ponta de emitir,
  aprovar e recusar pela interface, com PF e PJ.

### Key Entities *(include if feature involves data)*

- **Cobrança** (Cobranças): existente. A direcionada ganha prazo de validade e as situações recusada
  e expirada, com as datas. Lojista e destinatária são só identificadores de usuário; nome e
  documento mascarado são consultados em Identidade, como hoje.
- **Cobrança recusada, cobrança expirada e cobrança cancelada** (eventos de Cobranças): levam
  cobrança, lojista, destinatária, nome da contraparte e valor.
- **Notificação ao cliente** (Notificações): existente. Ganha os tipos cobrança recusada, cobrança
  expirada e cobrança cancelada, com a cobrança como recurso.
- **Cartão e parcelas** (Cartões): existentes, sem mudança. A tela de aprovação só consulta o cartão
  da PF e as opções de parcelamento.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Uma PF que recebeu uma cobrança consegue conferi-la e aprová-la em menos de 1 minuto a
  partir da notificação ou da lista, sem link externo e sem digitar dados do cartão.
- **SC-002**: Em condições normais, o lojista é avisado do pagamento ou da recusa em até 1 minuto, e
  da expiração em até 15 minutos depois do fim do prazo.
- **SC-003**: Nenhuma cobrança é aprovada depois do fim do prazo, mesmo com o processamento da
  expiração parado.
- **SC-004**: Em testes com ações simultâneas sobre a mesma cobrança, 100% terminam com uma única
  situação definitiva, sem compra ou limite comprometido indevidos.
- **SC-005**: Cada recusa, expiração ou cancelamento gera exatamente uma notificação, mesmo com
  processamento repetido.
- **SC-006**: Nenhum usuário consegue ver, aprovar ou recusar cobrança direcionada a outra pessoa.
- **SC-007**: A cobrança por link continua com o mesmo comportamento, com os testes existentes verdes.
- **SC-008**: Os testes de integração e de ponta a ponta do fluxo ficam verdes no CI.

## Assumptions

- A recusa não bloqueia novas cobranças do mesmo lojista.
- Recusa e expiração são definitivas: para cobrar de novo, a PJ emite outra cobrança. Não há
  prorrogação nem edição do prazo.
- Cada PF tem no máximo um cartão (spec 028): a tela mostra o cartão que será usado, sem escolha.
- A lista de recebidas traz só cobranças direcionadas. As compras por link continuam aparecendo na
  fatura.
- A recusa da bandeira não notifica o lojista; como hoje, ele vê a última recusa no detalhe.
- A PF não é notificada da expiração: a cobrança aparece como expirada na lista dela.
- Recebíveis, antecipação e estorno da cobrança paga não mudam.
- `docs/arquitetura.md` muda nesta spec: novas rotas, eventos, filas e rotina de expiração.
- Dependências, todas mergeadas: bandeira (spec 025), parcelamento (spec 026), estorno (spec 027),
  cobrança direcionada e notificações (specs 028 e 029).
