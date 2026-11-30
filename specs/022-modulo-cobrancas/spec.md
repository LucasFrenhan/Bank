# Feature Specification: Módulo Cobranças

**Feature Branch**: `022-modulo-cobrancas`

**Created**: 2026-11-29

**Status**: Implemented

**Input**: Issue #65, "Monólito modular: módulo Cobranças". O objetivo é extrair o contexto
Cobranças (emissão, consulta por identificador e por código curto, listagem, cancelamento e
pagamento com cartão de cobranças, e os recebíveis do lojista: consulta, antecipação e
liquidação diária) do núcleo antigo para o módulo `Modulos/Cobrancas`, no formato da spec 017.
Faz parte da #58 e é o quinto da ordem de extrações (comentário de 2026-11-27), depois de
Identidade (spec 018), Contas (spec 019), Transferências (spec 020) e Cartões (spec 021), e
antes de Notificações (#61). Depende de #62 e #63, já fechadas.

## Contexto

Como Cobranças é extraído antes de Notificações, as notificações e a auditoria (o consumidor
de `cobranca.paga`, o leitor da mensagem e o caso de uso que grava as notificações de pagador e
lojista) continuam no núcleo antigo durante esta spec. O núcleo antigo pode usar o contrato
público de Cobranças. O contrário não: Cobranças não pode depender de nenhum tipo do núcleo
antigo (MOD-03, lista de exceções vazia, sem emenda na constituição).

As specs anteriores já resolveram parte das regras da issue:

- o pagamento de cobrança com cartão já usa Cartões só pelo contrato público (validação dos
  dados do cartão, autorização e registro da compra ou da recusa, pagamento aprovado por chave
  e consulta da bandeira; spec 021). A RN-01 da issue vira "manter isso dentro do módulo";
- a antecipação e a liquidação de recebíveis já creditam a carteira do lojista pelo contrato
  de Contas, na unidade de trabalho compartilhada (spec 019). A RN-02 vira "manter isso dentro
  do módulo";
- as cobranças e os recebíveis já não têm chave estrangeira para usuários nem carteiras
  (specs 018 e 019); sobra só a chave estrangeira interna de recebíveis para cobranças;
- a liquidação diária de recebíveis já é uma rotina separada da de Cartões, com a base de
  agendamento no Shared Kernel (spec 021).

Hoje Cobranças ainda depende do núcleo antigo, ou é usado por ele, nestes pontos, que esta
spec precisa resolver:

- entidades, regras, erros, casos de uso, repositórios, consultas, mapeamento, SQL embutido de
  bloqueio, endpoints, métricas e a rotina de liquidação estão espalhados pelo domínio, pela
  aplicação, pela infraestrutura e pela API do núcleo antigo;
- o pagamento de cobrança grava o evento `cobranca.paga` no outbox pelo contexto de dados do
  núcleo antigo, e o formato V1 da mensagem fica na mensageria do núcleo antigo;
- o consumidor de notificações de cobrança (núcleo antigo) lê a mensagem com o identificador
  tipado da cobrança, que é do domínio do núcleo antigo;
- a unidade de trabalho do núcleo antigo traduz as violações dos índices de código curto e de
  chave de antecipação em resultados de gravação próprios, e também a chave duplicada de
  pagamento de Cartões;
- as métricas de cobranças emitidas, canceladas e recebíveis antecipados (medidor
  `Bank.Cartoes`) e as de liquidação (medidor `Bank.Processamento`) estão no núcleo antigo;
- as tabelas de cobranças e recebíveis estão no contexto de dados do núcleo antigo, no schema
  padrão.

A RN-03 da issue pede avaliar se a criação do recebível depois do pagamento pode passar a ser
por evento. Hoje o recebível é criado na mesma transação em que a cobrança fica paga e o evento
é gravado.

Quem usa o Bank (clientes PF e PJ) não percebe nenhuma diferença. Os "usuários" desta spec são
as pessoas que desenvolvem, revisam e operam o backend.

## Clarifications

### Session 2026-11-29

- Q: O recebível continua sendo criado na mesma transação do pagamento ou passa a ser criado
  por um consumidor de `cobranca.paga` dentro do módulo (RN-03)? → A: Continua na mesma
  transação. A spec registra a avaliação: cobrança e recebível são do mesmo módulo, então o
  evento não tiraria dependência entre módulos e só traria consistência eventual e mudança de
  comportamento (FR-011).
- Q: O identificador tipado da cobrança (`CobrancaId`) vai para o contrato público, junto do
  formato V1 de `cobranca.paga`? → A: Sim. O contrato tem `CobrancaId` e o formato V1 do evento,
  como Transferências (`TransferenciaId` e `TransferenciaConcluidaV1`). O leitor e o consumidor
  de notificações do núcleo antigo usam esses dois tipos (FR-014, FR-018).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cobranças como módulo, sem mudança de comportamento (Priority: P1)

Quem desenvolve encontra cobranças, código curto, descrição, recebíveis, pagamento de cobrança,
antecipação, liquidação, erros e métricas de cobranças e recebíveis no módulo Cobranças. Tudo
do módulo é interno, exceto o contrato público e o ponto de registro. API e Worker registram o
módulo por uma linha em cada host. Para quem usa o banco, emitir, listar, consultar (por
identificador e por código curto), cancelar e pagar cobranças, e listar, consultar e antecipar
recebíveis funcionam exatamente como antes.

**Why this priority**: é o objetivo da issue e o quinto módulo real da #58.

**Independent Test**: rodar toda a suíte existente (unidade, integração, arquitetura e e2e)
sem alterar asserções de comportamento e comparar o documento OpenAPI com o da `main`.

**Acceptance Scenarios**:

1. **Given** o módulo extraído, **When** uma PJ emite uma cobrança, lista as suas, consulta uma
   por identificador e a cancela, e uma PF a consulta pelo código curto, **Then** as respostas,
   os códigos HTTP e os erros (`type` incluído) são idênticos aos de antes.
2. **Given** a emissão de muitas cobranças, **When** os códigos curtos são gerados, **Then** o
   formato (8 caracteres do alfabeto de hoje), a unicidade e a nova tentativa em caso de
   colisão são os mesmos de antes (RN-05).
3. **Given** uma PJ com recebíveis, **When** lista, consulta e antecipa um recebível, **Then**
   a taxa, o valor líquido, o crédito na carteira, o lançamento e a idempotência são os mesmos
   de antes.
4. **Given** o contrato HTTP publicado (documento OpenAPI normalizado), **When** comparado com
   o da `main` antes da mudança, **Then** não há diferença.

---

### User Story 2 - Pagamento com cartão e antecipação só por contratos (Priority: P1)

Quem paga uma cobrança com o cartão One Bank e quem antecipa um recebível têm a mesma
experiência de hoje. Por dentro, o pagamento de cobrança usa Cartões só pelo contrato público
e Identidade só pelo contrato público, e a antecipação usa Contas só pelo contrato público,
sempre na mesma unidade de trabalho (RN-01, RN-02).

**Why this priority**: é o critério de aceite "`PagarCobranca` e `AnteciparRecebivel` sem
acesso direto a repositórios de outros módulos".

**Independent Test**: os testes de pagamento de cobrança (aprovação, cada motivo de recusa,
validação, idempotência, concorrência, atomicidade e evento) e de antecipação (sucesso,
recebível de outro lojista, já liquidado ou antecipado, idempotência, atomicidade) passam sem
mudar asserções.

**Acceptance Scenarios**:

1. **Given** uma cobrança pendente e dados do cartão do pagador válidos, **When** paga,
   **Then** a cobrança fica paga, a compra fica registrada em Cartões, o recebível é criado e
   o evento `cobranca.paga` é gravado, com a mesma resposta e as mesmas garantias de hoje.
2. **Given** uma recusa da bandeira, campos inválidos, um reenvio com a mesma chave (igual ou
   divergente) ou duas requisições simultâneas, **When** processados, **Then** os erros, os
   registros de recusa e os resultados de idempotência são os mesmos de hoje.
3. **Given** um recebível pendente do lojista, **When** antecipado, **Then** a carteira é
   creditada pelo contrato de Contas no mesmo commit da antecipação; uma falha antes da
   confirmação não deixa crédito, lançamento nem recebível antecipado.
4. **Given** o código do módulo, **When** a verificação de arquitetura roda, **Then** o
   pagamento de cobrança e a antecipação não usam repositório, entidade, contexto de dados nem
   caso de uso de Cartões, Contas ou Identidade, só os contratos públicos.

---

### User Story 3 - Evento `cobranca.paga` igual, consumido pelo contrato (Priority: P1)

Pagador e lojista continuam recebendo as notificações de cobrança paga exatamente como hoje. O
evento `cobranca.paga` mantém formato, versão, tipo, fila e garantia de publicação pelo outbox,
gravado no mesmo commit do pagamento. O consumidor de notificações (que continua no núcleo
antigo até a #61) lê a mensagem usando só o contrato público de Cobranças.

**Why this priority**: é a RN-05 ("`cobranca.paga` igual"). Uma mudança no evento quebraria o
consumidor e as notificações.

**Independent Test**: os testes de contrato de eventos, de publicação do outbox, de leitura da
mensagem, de topologia e de notificações de cobrança passam sem mudar asserções. Uma mensagem
gravada antes da mudança e ainda pendente no outbox é publicada e consumida normalmente.

**Acceptance Scenarios**:

1. **Given** uma cobrança paga, **When** o evento é publicado, **Then** o corpo, os cabeçalhos,
   o tipo, a versão e a fila são idênticos aos de antes, com só os 4 últimos dígitos do cartão.
2. **Given** o evento publicado, **When** o consumidor de notificações o processa, **Then**
   pagador e lojista recebem o comprovante e o aviso, como hoje, uma única vez por evento.
3. **Given** um pagamento desfeito antes da confirmação, **When** se procura o evento, **Then**
   ele não existe no outbox.

---

### User Story 4 - Liquidação diária de recebíveis no módulo (Priority: P1)

Quem opera o banco continua vendo, em cada dia útil de Brasília, os recebíveis devidos
liquidados com crédito na carteira do lojista, sem duplicar nada ao repetir, atrasar ou rodar
em várias instâncias. A rotina passa a ser do módulo Cobranças, registrada pelo módulo no
Worker, com o mesmo agendamento, as mesmas métricas e o mesmo registro de conclusão.

**Why this priority**: sem isso o módulo dependeria do núcleo antigo, ou o núcleo antigo leria
as tabelas do módulo.

**Independent Test**: os testes do processamento diário de recebíveis (dia útil e não útil,
liquidação, idempotência, falha isolada por item, concorrência com antecipação, métricas)
passam sem mudar asserções de comportamento.

**Acceptance Scenarios**:

1. **Given** um dia útil com recebíveis devidos, **When** a rotina roda, **Then** cada
   recebível é liquidado e creditado uma vez, numa transação própria, como hoje.
2. **Given** um dia não útil, **When** a rotina roda, **Then** nada é feito.
3. **Given** duas instâncias, uma rodada repetida ou uma antecipação simultânea, **When**
   processam, **Then** nenhum recebível é creditado duas vezes.
4. **Given** as métricas e o rastreamento da rotina, **When** uma rodada termina, **Then** o
   medidor, os instrumentos, a etapa `liquidacao`, o nome do span e o registro de conclusão são
   os mesmos de antes.

---

### User Story 5 - Outros contextos usam só o contrato de Cobranças (Priority: P1)

Quem desenvolve um caso de uso de outro contexto (hoje, notificações) usa de Cobranças só o
contrato público. A verificação de arquitetura barra qualquer acesso a tipos internos do
módulo, sem exceção conhecida.

**Why this priority**: é a condição para extrair Notificações (#61) depois e para o novo fluxo
de cobrança (#70) respeitar as fronteiras.

**Independent Test**: a verificação de arquitetura passa com a lista de exceções vazia. Uma
referência de teste a um tipo interno de Cobranças a partir do núcleo antigo faz a
verificação falhar.

**Acceptance Scenarios**:

1. **Given** o núcleo antigo depois da mudança, **When** a verificação de arquitetura roda,
   **Then** ele só usa o contrato público e o ponto de registro de Cobranças, e a lista de
   exceções continua vazia.
2. **Given** o módulo Cobranças, **When** a verificação roda, **Then** ele não depende de
   nenhum tipo do núcleo antigo nem dos hosts. De outros módulos, usa só os contratos públicos
   de Identidade, Contas e Cartões.

---

### User Story 6 - Dados de Cobranças num schema próprio (Priority: P2)

Quem opera o banco encontra as tabelas de cobranças e recebíveis no schema `cobrancas`, com
mapeamento, migrations e histórico de migrations próprios. Não sobra chave estrangeira, join
nem navegação entre esse schema e as tabelas de outros contextos. A migração funciona num banco
novo e num banco já populado, sem perder nem alterar dados.

**Why this priority**: o Princípio VIII exige que o módulo seja dono dos próprios dados, e a
infraestrutura do módulo não pode usar o contexto de dados do núcleo antigo (MOD-03). Entra no
mesmo PR, depois das US1 a US5.

**Independent Test**: aplicar as migrations num banco vazio e num banco populado na versão da
`main`, depois conferir linhas, schemas, restrições e a suíte nos dois casos.

**Acceptance Scenarios**:

1. **Given** um banco vazio, **When** as migrations rodam, **Then** as tabelas de cobranças e
   recebíveis são criadas no schema `cobrancas`.
2. **Given** um banco populado na versão da `main`, **When** as migrations rodam, **Then** as
   tabelas passam para o schema `cobrancas` com todas as linhas, índices e restrições internas
   (código curto único, valores positivos, status e situação coerentes, um recebível por
   cobrança, chave de antecipação única por lojista).
3. **Given** o banco migrado, **When** se inspecionam as restrições, **Then** nenhuma chave
   estrangeira liga o schema `cobrancas` a outro schema. As colunas que guardam
   identificadores de outros contextos (lojista, pagador, carteira de destino, bandeira)
   continuam com índice.
4. **Given** o banco migrado, **When** se procuram consultas no código e nos scripts, **Then**
   nenhuma consulta fora do módulo, inclusive SQL puro, lê ou escreve tabelas do schema
   `cobrancas`, e nenhuma consulta junta tabelas de schemas diferentes.
5. **Given** o PR desta spec, **When** a migração de dados estiver pronta, **Then** a issue #67
   recebe um comentário com o que foi migrado neste módulo: schema, tabelas e objetos movidos,
   linha de base, histórico de migrations próprio, chaves estrangeiras removidas e o que sobrou
   no contexto de dados do núcleo antigo.

---

### Edge Cases

- Evento `cobranca.paga` gravado no outbox antes do deploy e ainda não publicado: é publicado
  e consumido normalmente depois dele.
- Reenvio de pagamento ou de antecipação feito antes da migração: a idempotência continua
  achando o resultado original depois dela.
- Colisão de código curto na emissão: a nova tentativa continua acontecendo, agora pela
  tradução de restrição do próprio módulo.
- Antecipação e liquidação simultâneas do mesmo recebível: o bloqueio do recebível continua
  serializando as duas; só uma credita.
- Pagamento de cobrança e cancelamento simultâneos: o bloqueio da cobrança continua decidindo
  quem vence, com o mesmo erro para quem perde.
- Pagamento de cobrança e pagamento de fatura simultâneos no mesmo cartão: a ordem de bloqueio
  de hoje (cobrança → cartão; cartão → carteira) é mantida, sem deadlock.
- Chave duplicada de pagamento detectada por Cartões no commit: continua voltando como
  reenvio idempotente, sem que Cobranças conheça nomes de restrições do schema `cartoes`.
- Recebível de cobrança paga antes da migração: a descrição usada no lançamento de crédito
  continua vindo da cobrança, agora dentro do mesmo schema.
- Banco com histórico de migrations anterior a esta spec: as migrations do núcleo antigo e as
  de Cobranças rodam numa ordem que funciona em banco novo e em banco populado. A linha de base
  de Cobranças nunca recria as tabelas.
- Nomes de tipos que mudam de lugar aparecem no documento OpenAPI, em mensagens, em logs ou em
  métricas: o formato externo não pode mudar. A categoria do logger acompanha o namespace novo
  do tipo, como nas specs 018 a 021.
- Um teste existente acessa diretamente entidades, repositórios ou casos de uso de Cobranças:
  muda só a referência (namespace, projeto, acesso interno para testes ou o schema `cobrancas`
  no SQL de preparação), nunca a asserção.

## Requirements *(mandatory)*

### Functional Requirements

**Módulo Cobranças (US1)**

- **FR-001**: Cobranças, código curto, descrição, recebíveis, pagamento de cobrança,
  antecipação, liquidação diária, erros, consultas, SQL embutido de bloqueio e métricas de
  cobranças e recebíveis MUST ficar no módulo Cobranças, no formato da spec 017. Tudo é
  interno, exceto o contrato público e o ponto de registro.
- **FR-002**: API e Worker MUST registrar o módulo pelo ponto único de cada host.
- **FR-003**: As rotas de cobranças (`/api/v1/cobrancas`, inclusive `/minhas`,
  `/codigo/{codigo}`, `/{cobrancaId}`, `/{cobrancaId}/cancelar` e `/{cobrancaId}/pagar`) e de
  recebíveis (`/api/v1/recebiveis`, inclusive `/{recebivelId}` e `/{recebivelId}/antecipar`),
  as respostas, os erros (`type` incluído) e o documento OpenAPI MUST permanecer idênticos
  (RN-05).
- **FR-004**: O código curto MUST manter formato, alfabeto, unicidade e nova tentativa em caso
  de colisão (RN-05).
- **FR-005**: As métricas de cobranças e recebíveis (medidor `Bank.Cartoes`: cobranças
  emitidas, canceladas e recebíveis antecipados) MUST manter os nomes de medidor, instrumentos
  e dimensões, agora emitidas pelo módulo. Os logs de cobrança paga com o cartão, de pagamento
  recusado pela bandeira e de recebível antecipado MUST manter mensagem e campos.

**Contratos com outros módulos (US2)**

- **FR-006**: O pagamento de cobrança MUST usar Cartões só pelo contrato público já existente
  (validação dos dados do cartão, autorização e registro da compra ou da recusa, pagamento
  aprovado por pagador e chave, consulta da bandeira), e Identidade só pelo contrato público
  (nome do lojista), na unidade de trabalho compartilhada, com a ordem de bloqueio de hoje
  (cobrança, depois cartão) e a gravação atômica de cobrança, compra, recebível e evento
  (RN-01).
- **FR-007**: A antecipação e a liquidação MUST creditar a carteira do lojista só pelo
  contrato de Contas, na unidade de trabalho compartilhada e no mesmo commit da mudança do
  recebível (RN-02).
- **FR-008**: A emissão MUST obter a carteira de destino do lojista só pelo contrato público de
  Contas, e o catálogo de bandeiras do detalhe só pelo contrato público de Cartões, com os mesmos
  erros de hoje (inclusive lojista sem carteira).
- **FR-009**: O detalhe da cobrança MUST continuar mostrando código e nome da bandeira, os
  últimos dígitos e o código de autorização, com o nome da bandeira vindo do contrato de
  Cartões.
- **FR-010**: Os resultados de gravação ligados a índices de Cobranças (código curto
  duplicado, chave de antecipação duplicada) e a chave duplicada de pagamento reconhecida pelo
  contrato de Cartões MUST manter o comportamento de hoje, traduzidos pelo próprio módulo, sem
  que o núcleo antigo conheça nomes de restrições do schema `cobrancas`.
- **FR-011**: O recebível MUST continuar sendo criado na mesma transação em que a cobrança fica
  paga, junto da compra em Cartões e do evento `cobranca.paga` (RN-03). Avaliação: cobrança e
  recebível são do mesmo módulo, então a criação por evento não removeria nenhuma dependência
  entre módulos e traria consistência eventual (recebível ausente logo depois do pagamento),
  fila, idempotência por evento e DLQ novas, contrariando a RN-05. A geração por evento MUST NOT
  ser feita nesta spec.

**Evento (US3)**

- **FR-012**: O evento `cobranca.paga` MUST manter corpo, cabeçalhos, tipo, versão, fila e
  topologia, com só os 4 últimos dígitos do cartão (RN-05; Princípio VI).
- **FR-013**: O evento MUST ser gravado no outbox dentro da mesma transação do pagamento, pela
  abstração técnica de saída de eventos do Shared Kernel (a mesma usada por Transferências na
  spec 020).
- **FR-014**: O formato V1 da mensagem (campos, tipo e versão) MUST ficar no contrato público
  de Cobranças. O módulo serializa o evento e o grava pela abstração. O leitor da mensagem e o
  consumidor de notificações continuam no núcleo antigo e usam só o contrato (formato V1 e
  `CobrancaId`), sem o identificador tipado do domínio do núcleo antigo. Fila, topologia e
  publicador continuam na mensageria do núcleo antigo.

**Liquidação diária (US4)**

- **FR-015**: A liquidação de recebíveis devidos MUST ser feita pelo módulo Cobranças, só em
  dia útil de Brasília, com o recebível bloqueado e uma transação por recebível, numa rotina
  registrada pelo módulo no Worker com o mesmo agendamento de hoje (na partida, à 00:00 de
  Brasília e a cada intervalo), sobre a base de agendamento do Shared Kernel.
- **FR-016**: Repetir, atrasar ou rodar a rotina em várias instâncias MUST NOT duplicar
  liquidação. Uma falha num recebível MUST NOT impedir os demais.
- **FR-017**: As métricas da rotina (medidor `Bank.Processamento`, instrumentos, etapa
  `liquidacao`), o rastreamento (fonte e nome do span) e o registro de conclusão MUST manter os
  nomes e campos de hoje.

**Contrato público e fronteiras (US5)**

- **FR-018**: O contrato público de Cobranças MUST expor só o que outros contextos usam, com
  dados próprios: o identificador tipado da cobrança (`CobrancaId`) e o formato V1 do evento
  `cobranca.paga` (FR-014), no mesmo formato do contrato de Transferências. `RecebivelId`,
  erros, entidades e consultas continuam internos: nada mais sem um consumidor real.
- **FR-019**: Nenhum código fora do módulo MUST usar entidades, repositórios, casos de uso,
  contexto de dados ou mapeamento de Cobranças. A verificação de arquitetura MUST passar com a
  lista de exceções conhecidas vazia.
- **FR-020**: O módulo Cobranças MUST NOT depender do núcleo antigo nem dos hosts. De outros
  módulos, só dos contratos públicos de Identidade, Contas e Cartões.
- **FR-021**: O contrato público de Cartões MUST NOT mudar. A referência de cobrança guardada
  por Cartões continua sendo um tipo do contrato de Cartões, sem dependência de Cartões para
  Cobranças.

**Dados (US6)**

- **FR-022**: As tabelas de cobranças e recebíveis MUST ficar no schema `cobrancas`, com
  mapeamento, migrations e histórico de migrations próprios do módulo (RN-04).
- **FR-023**: A migração MUST funcionar num banco novo e num banco já populado, preservando
  todas as linhas, índices e restrições internas. A primeira migration do módulo MUST registrar
  as tabelas existentes sem recriá-las.
- **FR-024**: Nenhuma chave estrangeira MUST ligar o schema `cobrancas` a outro schema. As
  colunas que guardam identificadores de outros contextos (lojista, pagador, carteira de
  destino, bandeira) MUST permanecer com índice. A chave estrangeira interna de recebíveis
  para cobranças MAY permanecer.
- **FR-025**: Nenhuma consulta fora do módulo, inclusive SQL puro, MUST tocar tabelas do
  schema `cobrancas`, e nenhuma MUST juntar tabelas de schemas diferentes. O SQL de teste que
  toca essas tabelas MUST usar o schema `cobrancas`.
- **FR-026**: O PR MUST comentar na issue #67 a migração feita por este módulo: schema, tabelas
  e objetos movidos, linha de base, histórico de migrations próprio, chaves estrangeiras
  removidas e o que sobrou no contexto de dados do núcleo antigo.

**Sem mudança de comportamento**

- **FR-027**: Os testes existentes de unidade, integração, arquitetura e e2e MUST continuar
  passando. Mudanças neles se limitam a referências (namespaces, projetos, acesso interno para
  testes e o schema `cobrancas` no SQL de preparação), sem alterar asserções de comportamento.

### Key Entities *(include if feature involves data)*

- **Cobrança**: pedido de pagamento emitido por uma PJ, com código curto único, valor,
  descrição, carteira de destino, status (pendente, paga, cancelada), última recusa e, quando
  paga, pagador, bandeira, 4 últimos dígitos e código de autorização. Guarda só os
  identificadores de lojista, pagador, carteira e bandeira, sem chave estrangeira.
- **Recebível**: valor a receber pelo lojista por uma cobrança paga (um por cobrança), com
  valor bruto, taxa, valor líquido, data prevista (30 dias úteis), situação (pendente,
  liquidado, antecipado) e chave de antecipação.
- **Evento de cobrança paga**: fato publicado pelo outbox, com identificador do evento, da
  cobrança, lojista, pagador, valor, 4 últimos dígitos, data e nome do lojista. Formato
  inalterado.
- **Contrato público de Cobranças**: identificador tipado da cobrança (`CobrancaId`) e formato
  V1 do evento `cobranca.paga`.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos testes que passavam antes continuam passando, sem alteração de
  asserções de comportamento, incluindo os de concorrência, idempotência e atomicidade de
  pagamento de cobrança, antecipação e liquidação.
- **SC-002**: O contrato HTTP publicado (documento OpenAPI normalizado, como nas specs 018 a
  021), o evento `cobranca.paga` e as métricas têm diferença zero em relação à `main` anterior
  à mudança.
- **SC-003**: A verificação de fronteiras passa com zero exceções conhecidas e zero
  referências do núcleo antigo ou dos hosts a tipos internos de Cobranças.
- **SC-004**: O pagamento de cobrança e a antecipação têm zero dependências de repositórios,
  entidades ou contextos de dados de outros módulos.
- **SC-005**: Zero chaves estrangeiras ou consultas atravessando o schema `cobrancas`.
- **SC-006**: Em 100% das falhas simuladas no meio de um pagamento de cobrança, de uma
  antecipação ou de uma liquidação, nenhum dado parcial fica no banco (cobrança paga sem
  compra, compra sem cobrança paga, crédito sem recebível resolvido, evento sem pagamento).
- **SC-007**: A migração roda sem erro num banco vazio e num banco populado, preservando 100%
  das cobranças e recebíveis, e a idempotência dos pagamentos e antecipações já feitos.
- **SC-008**: A issue #67 tem o registro da migração deste módulo quando o PR é aberto.

## Assumptions

- O formato do módulo, o registro nos hosts e as regras de fronteira são os da spec 017 com os
  ajustes das specs 018 a 021: `Modulos/Cobrancas`, um assembly interno e outro de contratos,
  `RegistroModulos` em cada host.
- A unidade de trabalho genérica, a transação compartilhada entre contextos de dados e a
  abstração de saída de eventos são as das specs 018 e 020. Cobranças usa as mesmas.
- As tabelas do outbox, de eventos processados e de notificações/auditoria continuam no núcleo
  antigo; separá-las é da #61 e da #67.
- Notificações (consumidor, leitor da mensagem e gravação das notificações) continuam no núcleo
  antigo até a #61, usando o contrato de Cobranças.
- O catálogo de bandeiras e a referência de cobrança guardada por Cartões continuam de Cartões.
  Cobranças guarda só o código da bandeira, como já faz.
- O lançamento de crédito do recebível em Contas já usa origem genérica (`tipo_origem` +
  `origem_id`, spec 019). Esta spec não muda Contas.
- As permissões de cobranças e recebíveis continuam no contrato de Identidade.
- O novo fluxo de cobrança (#70), a API externa de bandeira (#68), o parcelamento (#69) e as
  notificações para clientes (#71) virão depois e devem respeitar estas fronteiras: emissão,
  pagamento e recebíveis são de Cobranças; decisão da bandeira e compra são de Cartões; crédito
  é de Contas; notificação é de quem consome os eventos.
- Fora de escopo: extrair Notificações; mudar regras de emissão, código curto, pagamento,
  recebível, taxa, prazo ou liquidação; separar as tabelas do outbox e de eventos processados;
  novos eventos públicos; mudar o contrato de Cartões; extrair serviços.
