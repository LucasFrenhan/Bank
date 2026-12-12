# Feature Specification: Notificações para clientes PF e PJ (backend)

**Feature Branch**: `028-notificacoes-clientes`

**Created**: 2026-12-12

**Status**: Draft

**Input**: Issue #71, "Backend: notificações para clientes PF e PJ". O frontend fica na #72. Nasce
no módulo Notificações (spec 023), que hoje só tem a notificação de auditoria e um contrato
público vazio "até a #71".

## Contexto

Hoje o cliente não é avisado de nada. A única notificação que existe é a de auditoria
(spec 011, extraída para o módulo Notificações na spec 023): para cada `transferencia.concluida`
e cada `cobranca.paga`, o Worker grava um registro interno de envio simulado, que nenhuma API
expõe.

Esta spec cria a **notificação ao cliente**: uma mensagem curta, guardada para o usuário, que ele
consulta, conta e marca como lida. O frontend (#72) consulta essas notificações periodicamente;
entrega em tempo real fica fora de escopo.

As notificações nascem de eventos publicados pelo outbox e consumidos pelo Worker, como as de
auditoria: nenhuma operação financeira espera por elas, e uma falha ao notificar nunca desfaz
uma transferência, um pagamento ou o processamento de uma fatura.

Situação de cada gatilho pedido na issue:

| Gatilho | Destinatário | Evento hoje |
|---------|--------------|-------------|
| Transferência recebida | quem recebe | `transferencia.concluida` (Transferências) |
| Pagamento de cobrança aprovado | o lojista (PJ) | `cobranca.paga` (Cobranças) |
| Fatura fechada | o titular do cartão (PF) | não existe: a fatura é liberada pela rotina diária de Cartões, sem evento |
| Fatura perto do vencimento | o titular do cartão (PF) | não existe |
| Nova cobrança emitida | a PF destinatária | não existe: hoje a cobrança não tem pagador até ser paga |

Os gatilhos de fatura exigem que Cartões passe a publicar eventos próprios pelo outbox, na mesma
transação da rotina diária que já libera as faturas.

O gatilho de nova cobrança exige um segundo tipo de cobrança, a **cobrança direcionada**: o
lojista a emite para uma PF do sistema que tenha cartão de crédito, e ela simula uma compra que a
PF faria em outro sistema (a loja, o checkout) e que é registrada no cartão de crédito dela. A
**cobrança por link**, que já existe, continua como está: aberta, compartilhada por link ou
código curto e paga por quem a abrir. Na cobrança direcionada, a PF é avisada pela notificação e
aprova a compra no sistema, no lugar da etapa que aconteceria fora dele. Recusa pela PF,
expiração e lista de cobranças recebidas continuam na #70.

A notificação de auditoria continua exatamente como está. As duas convivem: a de auditoria é o
registro interno do envio; a do cliente é o que ele vê.

## Clarifications

### Session 2026-12-12

- Q: O gatilho "nova cobrança emitida para a PF" entra nesta spec, se hoje a cobrança só ganha
  pagador quando é paga? → A: Entra. O lojista passa a poder emitir a cobrança para uma pessoa do
  sistema, e só para quem tem cartão de crédito, que é quem pode aprová-la. A aprovação pela PF
  simula uma etapa feita fora do sistema (US5, FR-025 a FR-029).
- Q: Por quanto tempo as notificações ficam guardadas? → A: 90 dias a partir da criação, lidas
  ou não; depois disso a limpeza periódica as remove (FR-022).
- Q: O que é a cobrança emitida para uma PF, em relação à cobrança por link? → A: Um tipo
  diferente, a cobrança direcionada. Ela simula uma compra que a PF faz em outro sistema e que é
  registrada no cartão de crédito dela; a cobrança por link continua como está. Por isso a
  cobrança direcionada não é compartilhada por link ou código curto, e só a destinatária pode
  vê-la e aprová-la, além do lojista que a emitiu (FR-025, FR-030, FR-031).
- Q: Como a PF aprova a cobrança direcionada? → A: Escolhe um dos próprios cartões de crédito
  ativos e as parcelas e confirma, sem digitar os dados do cartão; a autorização segue para a
  bandeira como no pagamento atual (FR-031, FR-032).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Ver e marcar as próprias notificações (Priority: P1)

O cliente (PF ou PJ) consulta as notificações dele, da mais recente para a mais antiga, em
páginas, podendo ver só as não lidas. Ele também consulta quantas não lidas tem (o número do
"sino" no frontend), marca uma notificação como lida ao abri-la ou marca todas como lidas de uma
vez. Nunca vê, conta ou altera notificações de outra pessoa.

**Why this priority**: sem a consulta, nenhum gatilho tem valor para o cliente; é a base que a
#72 consome.

**Independent Test**: com notificações gravadas para dois usuários, cada um lista, conta e marca
as próprias, e não alcança as do outro.

**Acceptance Scenarios**:

1. **Given** um usuário com 25 notificações, 5 delas não lidas, **When** ele lista a primeira
   página com tamanho 20, **Then** recebe as 20 mais recentes, em ordem decrescente de criação,
   com o total de 25 para paginar.
2. **Given** o mesmo usuário, **When** ele lista só as não lidas, **Then** recebe as 5 não lidas.
3. **Given** o mesmo usuário, **When** ele consulta a contagem, **Then** recebe 5.
4. **Given** uma notificação não lida dele, **When** ele a marca como lida, **Then** ela passa a
   ter data de leitura e a contagem cai para 4; marcar de novo não muda a data de leitura.
5. **Given** notificações não lidas dele, **When** ele marca todas como lidas, **Then** a
   contagem passa a 0 e as notificações de outros usuários não mudam.
6. **Given** uma notificação de outro usuário, **When** ele tenta marcá-la como lida, **Then**
   recebe a mesma resposta de "não encontrada" que receberia para um identificador inexistente.
7. **Given** uma requisição sem autenticação, **When** chega a qualquer uma dessas operações,
   **Then** é rejeitada como não autenticada.

---

### User Story 2 - Ser avisado ao receber uma transferência (Priority: P1)

Quem recebe uma transferência ganha uma notificação com quem enviou e o valor, com link para a
transferência.

**Why this priority**: é o gatilho mais frequente e o evento já existe; entrega valor junto com
a US1.

**Independent Test**: concluir uma transferência e verificar que o recebedor tem exatamente uma
notificação nova, e o pagador nenhuma.

**Acceptance Scenarios**:

1. **Given** uma transferência concluída de Ana para Bruno, **When** o evento é consumido,
   **Then** Bruno tem uma notificação "transferência recebida" com o nome de Ana, o valor e o
   link para a transferência; Ana não recebe notificação de cliente.
2. **Given** o mesmo evento entregue de novo, **When** é consumido, **Then** nenhuma notificação
   nova é criada.

---

### User Story 3 - Lojista avisado do pagamento da cobrança (Priority: P2)

Quando uma cobrança é paga, o lojista (PJ) ganha uma notificação com o valor, com link para a
cobrança.

**Why this priority**: o evento já existe; avisa a PJ de que recebeu.

**Independent Test**: pagar uma cobrança e verificar uma única notificação para o lojista.

**Acceptance Scenarios**:

1. **Given** uma cobrança paga, **When** o evento é consumido, **Then** o lojista tem uma
   notificação "pagamento de cobrança aprovado" com o valor e o link para a cobrança.
2. **Given** o mesmo evento entregue de novo, **When** é consumido, **Then** nenhuma notificação
   nova é criada.

---

### User Story 4 - Titular avisado da fatura fechada e do vencimento próximo (Priority: P2)

Quando a fatura do cartão é liberada para pagamento depois do fechamento, o titular (PF) ganha
uma notificação com o valor e o vencimento. Alguns dias antes do vencimento, se a fatura ainda
não foi paga, ele ganha um lembrete.

**Why this priority**: evita a inadimplência, mas depende de novos eventos em Cartões.

**Independent Test**: rodar a rotina diária num dia em que uma fatura fecha e, depois, num dia
dentro da antecedência do vencimento, e verificar uma notificação de cada tipo.

**Acceptance Scenarios**:

1. **Given** uma fatura com valor a pagar que fecha, **When** a rotina diária a libera, **Then**
   o titular recebe uma notificação "fatura fechada" com o valor, o vencimento e o link para a
   fatura.
2. **Given** uma fatura que fecha sem valor a pagar (encerrada) ou que já foi paga
   antecipadamente, **When** a rotina diária passa por ela, **Then** nenhuma notificação de
   fatura fechada é criada.
3. **Given** uma fatura liberada e não paga, **When** a rotina diária roda a 3 dias do
   vencimento ou menos, **Then** o titular recebe um único lembrete "fatura perto do vencimento".
4. **Given** uma fatura já paga, **When** chega a antecedência do vencimento, **Then** nenhum
   lembrete é criado.
5. **Given** a rotina diária que roda mais de uma vez no mesmo dia, ou em dias seguintes dentro
   da antecedência, **When** ela passa pela mesma fatura, **Then** o lembrete continua sendo um
   só.

---

### User Story 5 - PF avisada de nova cobrança emitida para ela (Priority: P3)

O lojista (PJ) emite uma cobrança direcionada informando o CPF de uma pessoa do sistema que
tenha cartão de crédito. É a simulação de uma compra que essa PF faria em outro sistema. Ela
ganha uma notificação "nova cobrança" com o nome do lojista e o valor, com link para a cobrança,
e aprova a compra, que é registrada no cartão de crédito dela. A cobrança por link continua como
hoje: aberta, compartilhada por link ou código curto e sem notificação de cliente na emissão.

**Why this priority**: completa os gatilhos da issue e prepara a #70, mas exige mudar a emissão
de Cobranças e é o único gatilho sem evento algum hoje.

**Independent Test**: emitir uma cobrança para uma PF com cartão e verificar uma única
notificação para ela; emitir para uma PF sem cartão e verificar a rejeição.

**Acceptance Scenarios**:

1. **Given** uma PF com cartão de crédito ativo, **When** o lojista emite uma cobrança informando
   o CPF dela, **Then** a cobrança é emitida com essa destinatária e, consumido o evento, a PF tem
   uma notificação "nova cobrança" com o nome do lojista, o valor e o link para a cobrança.
2. **Given** o mesmo evento entregue de novo, **When** é consumido, **Then** nenhuma notificação
   nova é criada.
3. **Given** um CPF que não pertence a nenhum usuário, um documento de PJ ou uma PF sem cartão
   de crédito ativo, **When** o lojista emite a cobrança para ele, **Then** a emissão é rejeitada
   como erro de validação no campo da destinatária e nenhuma cobrança é criada.
4. **Given** uma cobrança por link, **When** é emitida, **Then** ela funciona como hoje e
   ninguém recebe notificação de cliente.
5. **Given** uma cobrança direcionada, **When** o lojista consulta a cobrança, **Then** vê o
   nome da destinatária e o documento dela mascarado.
6. **Given** uma cobrança direcionada, **When** outra pessoa tenta consultá-la ou pagá-la, pelo
   identificador ou pelo código, **Then** recebe a mesma resposta de "não encontrada" que
   receberia para uma cobrança inexistente.
7. **Given** uma cobrança direcionada pendente, **When** a destinatária escolhe um dos próprios
   cartões ativos e as parcelas e confirma, **Then** a autorização vai para a bandeira e, aprovada,
   a compra é registrada nesse cartão e o lojista recebe a notificação "pagamento de cobrança
   aprovado" (US3).
8. **Given** uma cobrança direcionada pendente, **When** a destinatária tenta aprová-la sem
   cartão ativo (por exemplo, com o cartão ainda pendente de registro na bandeira ou vencido),
   **Then** a aprovação é rejeitada e a cobrança continua pendente.
9. **Given** uma aprovação recusada pela bandeira (por exemplo, limite insuficiente), **When** a
   destinatária confirma, **Then** recebe o motivo da recusa e a cobrança continua pendente, como
   no pagamento por link.

### Edge Cases

- Evento reentregue, ou entregue fora de ordem: no máximo uma notificação por evento e
  destinatário; a ordem da lista é pela data de criação da notificação.
- Destinatário que não existe em Identidade: o consumo falha como no consumidor de auditoria e
  segue a política de nova tentativa e DLQ, sem gravar nada.
- Falha ao gravar a notificação: o evento volta para nova tentativa e, esgotadas as tentativas,
  vai para a DLQ; a operação de origem já foi confirmada e não é afetada.
- Página além do fim: lista vazia, com o total correto.
- Tamanho de página ausente, zero, negativo ou acima do máximo: usa o padrão quando ausente e
  rejeita como erro de validação quando inválido.
- Marcar como lida uma notificação já lida: sucesso, sem alterar a data de leitura.
- Marcar todas como lidas sem nenhuma não lida: sucesso, nada muda.
- Fatura liberada já dentro da antecedência do vencimento (por exemplo, liberada com atraso do
  sistema): recebe a notificação de fatura fechada e o lembrete.
- Fatura paga parcialmente: o pagamento parcial quita a fatura e leva o restante para a fatura
  seguinte (spec 027), então ela não recebe lembrete; a fatura seguinte terá os próprios.
- Notificação com mais de 90 dias: deixa de aparecer na lista e na contagem e é removida pela
  limpeza periódica, mesmo que não tenha sido lida.
- Cartão da destinatária que vence depois da emissão: a cobrança e a notificação continuam, mas
  a aprovação é rejeitada como no pagamento por link com cartão vencido.
- Cobrança direcionada acessada por outra pessoa (pelo identificador ou pelo código): tratada
  como inexistente, sem revelar que existe; só o lojista emissor e a destinatária a alcançam.

## Requirements *(mandatory)*

### Functional Requirements

**Notificação**

- **FR-001**: Cada notificação MUST ter destinatário (usuário), tipo, título, mensagem, uma
  referência ao recurso (tipo do recurso e identificador: transferência, cobrança ou fatura),
  data de criação e data de leitura (vazia enquanto não lida).
- **FR-002**: Os tipos iniciais MUST ser: transferência recebida, pagamento de cobrança aprovado,
  fatura fechada, fatura perto do vencimento e nova cobrança.
- **FR-003**: Título e mensagem MUST ser montados no momento da criação, em português, com os
  dados do evento (nome da contraparte, valor em reais, vencimento), e MUST NOT conter dados
  sensíveis (documento, número completo de conta ou de cartão; no máximo os 4 últimos dígitos do
  cartão).
- **FR-004**: A notificação MUST NOT ser alterada depois de criada, exceto a data de leitura.

**Geração por eventos**

- **FR-005**: As notificações MUST nascer de eventos publicados pelo outbox e consumidos pelo
  Worker com o mesmo mecanismo das notificações de auditoria: registro do evento processado na
  mesma transação da gravação, nova tentativa e DLQ.
- **FR-006**: Cada evento MUST gerar no máximo uma notificação por destinatário e tipo, mesmo
  com reentrega ou com mais de um consumidor do mesmo evento.
- **FR-007**: `transferencia.concluida` MUST gerar a notificação "transferência recebida" para o
  recebedor, e somente para ele.
- **FR-008**: `cobranca.paga` MUST gerar a notificação "pagamento de cobrança aprovado" para o
  lojista, e somente para ele.
- **FR-009**: Cartões MUST publicar, pelo outbox e na mesma transação da rotina diária, um
  evento versionado quando uma fatura com valor a pagar é liberada (fatura fechada). Faturas
  encerradas sem valor ou pagas antecipadamente MUST NOT publicar esse evento.
- **FR-010**: Cartões MUST publicar, pelo outbox, um evento versionado de vencimento próximo uma
  única vez por fatura, na primeira execução da rotina diária em que a fatura está liberada, não
  paga e a 3 dias corridos do vencimento ou menos (antecedência configurável).
- **FR-011**: Os eventos de fatura MUST levar no próprio conteúdo o que a notificação precisa
  (titular, fatura, cartão pelos 4 últimos dígitos, valor com a moeda e vencimento), de modo que Notificações
  não consulte dados de Cartões para montar o texto.
- **FR-012**: Os eventos de fatura MUST gerar as notificações "fatura fechada" e "fatura perto do
  vencimento" para o titular do cartão.
- **FR-013**: Antes de gravar, a existência do destinatário MUST ser verificada pelo contrato
  público de Identidade, como no consumidor de auditoria.
- **FR-014**: Os consumidores de auditoria existentes MUST continuar gravando o que gravam hoje;
  as notificações de cliente não substituem nem alteram as de auditoria.
- **FR-015**: Nenhuma operação financeira, nem a rotina diária de Cartões, MUST esperar pela
  criação da notificação ou falhar por causa dela.

**Consulta e leitura (API)**

- **FR-016**: O usuário autenticado MUST poder listar as próprias notificações, da mais recente
  para a mais antiga, paginadas (padrão de 20 por página, máximo de 100), com filtro opcional de
  só não lidas, recebendo o total para paginar.
- **FR-017**: O usuário autenticado MUST poder consultar quantas notificações não lidas tem.
- **FR-018**: O usuário autenticado MUST poder marcar uma notificação dele como lida; a operação
  é idempotente e preserva a primeira data de leitura.
- **FR-019**: O usuário autenticado MUST poder marcar todas as próprias notificações não lidas
  como lidas de uma vez.
- **FR-020**: Toda operação MUST considerar só as notificações do usuário autenticado. Uma
  notificação de outro usuário MUST ser tratada como inexistente (mesma resposta de "não
  encontrada"), sem revelar que existe.
- **FR-021**: As operações MUST estar disponíveis para PF e PJ, exigir autenticação e responder
  erros no formato padronizado do projeto.

**Retenção**

- **FR-022**: As notificações MUST ser guardadas por 90 dias a partir da criação, lidas ou não
  (RN-06). Depois disso MUST deixar de ser listadas e contadas e ser removidas por uma limpeza
  periódica.

**Observabilidade e módulo**

- **FR-023**: O módulo MUST expor métricas de notificações criadas por tipo, de eventos
  ignorados por reentrega e de notificações removidas pela retenção, sem dados sensíveis.
- **FR-024**: Tudo MUST ficar dentro do módulo Notificações e respeitar as fronteiras dos
  módulos: os eventos são lidos pelos contratos públicos dos módulos donos (Transferências,
  Cobranças e Cartões), sem ler tabelas de outros contextos; os novos eventos de fatura ficam no
  contrato público de Cartões, e o de cobrança emitida, no de Cobranças.

**Cobrança direcionada**

- **FR-025**: O lojista MUST poder emitir dois tipos de cobrança: a cobrança por link, que já
  existe e MUST continuar exatamente como hoje, e a cobrança direcionada, em que informa o CPF
  de uma PF destinatária. A cobrança direcionada simula uma compra que a PF faz em outro sistema
  e, aprovada por ela, MUST ser registrada no cartão de crédito dela como compra.
- **FR-026**: A emissão da cobrança direcionada MUST ser aceita só se o CPF for válido e pertencer a
  uma PF cadastrada que tenha cartão de crédito ativo; caso contrário MUST ser rejeitada como
  erro de validação no campo da destinatária, sem criar a cobrança. Identidade e Cartões são
  consultados pelos contratos públicos.
- **FR-027**: Cobranças MUST publicar, pelo outbox e na mesma transação da emissão, um evento
  versionado de cobrança emitida, com cobrança, lojista (nome), destinatária quando houver e
  valor, de modo que Notificações não consulte dados de Cobranças para montar o texto.
- **FR-028**: O evento de uma cobrança direcionada MUST gerar a notificação "nova
  cobrança" para a PF destinatária, e somente para ela; o de uma cobrança por link MUST NOT gerar
  notificação de cliente.
- **FR-029**: A consulta da cobrança pelo lojista e pela própria destinatária MUST mostrar a
  destinatária, quando houver, pelo nome e pelo documento mascarado.
- **FR-030**: A cobrança direcionada MUST NOT ser compartilhada por link ou código curto: só o
  lojista emissor e a destinatária MUST poder consultá-la, e qualquer outra pessoa MUST receber a
  mesma resposta de "não encontrada" de uma cobrança inexistente.
- **FR-031**: Só a destinatária MUST poder aprovar a cobrança direcionada; a aprovação gera o
  mesmo resultado de um pagamento aprovado (compra no cartão, evento `cobranca.paga` e
  notificação ao lojista).
- **FR-032**: Para aprovar, a destinatária MUST escolher um dos próprios cartões de crédito
  ativos e as parcelas (mesmas regras de parcelamento da spec 026), sem informar número,
  validade ou CVV. A autorização MUST seguir para a bandeira e respeitar limite e recusas como no
  pagamento por link. Sem cartão ativo (pendente de registro na bandeira ou vencido), a aprovação
  MUST ser rejeitada, mantendo a cobrança pendente.

### Key Entities *(include if feature involves data)*

- **Notificação ao cliente** (Notificações): mensagem guardada para um usuário. Destinatário
  (identificador de usuário de Identidade), tipo, título, mensagem, referência ao recurso (tipo
  e identificador, só o identificador do outro contexto), evento de origem (para garantir uma
  por evento e destinatário), data de criação e data de leitura.
- **Fatura liberada** (evento `cartoes.fatura-liberada` de Cartões): fatura com valor a pagar
  liberada depois do fechamento; leva titular, fatura, 4 últimos dígitos do cartão, valor e vencimento.
- **Lembrete de vencimento** (evento `cartoes.lembrete-vencimento-gerado` de Cartões; gera a
  notificação "fatura perto do vencimento"): lembrete único por fatura liberada e
  não paga dentro da antecedência; leva os mesmos dados. Cartões guarda, na fatura, que o
  lembrete já foi publicado.
- **Cobrança** (Cobranças): existente; ganha o tipo (por link ou direcionada) e, na
  direcionada, a destinatária (identificador de usuário de Identidade da PF), definidos na
  emissão e imutáveis.
- **Cobrança emitida** (evento de Cobranças): publicado em toda emissão; leva cobrança, nome do
  lojista, destinatária quando houver e valor.
- **Notificação de auditoria** (Notificações): existente, sem mudança.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Cada gatilho gera exatamente uma notificação para o destinatário certo, mesmo
  quando o evento é entregue duas ou mais vezes (verificado por testes do Worker com reentrega).
- **SC-002**: Em testes com dois ou mais usuários, nenhum usuário consegue listar, contar ou
  marcar notificação de outro (0 vazamentos).
- **SC-003**: Em condições normais, a notificação aparece para o cliente em até 1 minuto depois
  da operação que a originou (transferência, pagamento, emissão da cobrança ou liberação da
  fatura).
- **SC-004**: A contagem de não lidas e a primeira página da lista respondem em menos de 1
  segundo para um usuário com até 10.000 notificações guardadas.
- **SC-005**: Com o consumo de notificações parado ou falhando, transferências, pagamentos,
  emissões de cobrança e a rotina diária de faturas continuam concluindo normalmente.
- **SC-006**: Toda fatura liberada e não paga recebe o lembrete antes do vencimento, desde que a
  rotina diária rode em algum dia da janela de antecedência.

## Assumptions

- A antecedência do lembrete de vencimento é de 3 dias corridos, configurável; fica fixa para
  todos os clientes nesta etapa (sem preferência por usuário).
- "Fatura fechada" é avisada quando a fatura é liberada para pagamento (o dia seguinte ao
  fechamento, pela rotina diária), porque só então o valor é definitivo.
- O pagador de uma transferência e o pagador de uma cobrança não recebem notificação de cliente;
  já têm o comprovante na própria tela e a issue não pede.
- Não há envio por e-mail, SMS ou push: o canal é a consulta pela API. Tempo real (SSE ou
  WebSocket) fica fora de escopo (RN-05).
- Não há preferências de notificação (silenciar tipos) nem exclusão manual pelo usuário.
- Notificações de eventos anteriores à implantação não são geradas retroativamente.
- A cobrança direcionada é a parte mínima da #70 de que esta spec precisa. Ficam na #70: a
  lista de cobranças recebidas da PF, a recusa pela PF (com notificação ao lojista) e a
  expiração. As telas de emissão e de aprovação da cobrança direcionada são da #72 ou da #70.
- Hoje cada PF tem no máximo um cartão, e o cartão não é cancelado nem bloqueado: "cartão de
  crédito ativo" é o cartão já registrado na bandeira e dentro da validade. "Escolher um dos
  próprios cartões" é, nesta etapa, usar esse cartão; se a PF passar a ter mais de um, a escolha
  entra como acréscimo no contrato.
- A retenção de 90 dias vale igual para todos os tipos de notificação.
- O link para o recurso é a referência (tipo e identificador); a rota de tela é decisão do
  frontend (#72).
- A spec 023 previu o contrato público do módulo vazio "até a #71"; esta spec pode colocar nele
  o que outro módulo precisar, mas nenhum módulo precisa chamar Notificações agora.
- Dependências: módulo Notificações (spec 023), eventos `transferencia.concluida` e
  `cobranca.paga` (specs 010, 014, 020, 022), rotina diária e faturas de Cartões (specs 014,
  026, 027), emissão de cobranças (specs 014 e 022). A #72 e a #70 dependem desta spec.
