# Feature Specification: Módulo Notificações

**Feature Branch**: `023-modulo-notificacoes`

**Created**: 2026-11-29

**Status**: Implemented

**Input**: Issue #61, "Monólito modular: módulo Notificações". O objetivo é extrair o contexto
Notificações (as notificações de auditoria geradas pelos eventos `transferencia.concluida` e
`cobranca.paga`) do núcleo antigo para o módulo `Modulos/Notificacoes`, no formato da spec 017.
Faz parte da #58 e é o último da ordem de extrações (comentário de 2026-11-27), depois de
Identidade (spec 018), Contas (spec 019), Transferências (spec 020), Cartões (spec 021) e
Cobranças (spec 022). Depende da #60, já fechada.

## Contexto

Notificações é o contexto mais isolado: só reage a eventos publicados pelo outbox e não
participa de nenhuma transação financeira. Para cada `transferencia.concluida`, grava o
comprovante de envio (pagador) e o aviso de crédito (recebedor); para cada `cobranca.paga`, o
comprovante da cobrança (pagador) e o aviso de cobrança paga (lojista). Não há envio real: o
canal é "simulado" e o registro gravado é o envio.

As specs anteriores já resolveram parte das regras da issue:

- os eventos já estão nos contratos públicos dos módulos donos: `TransferenciaConcluidaV1` e
  `TransferenciaId` em Transferências (spec 020), `CobrancaPagaV1` e `CobrancaId` em Cobranças
  (spec 022). Os leitores das mensagens já usam só esses contratos;
- os eventos já carregam valores e nomes usados no texto das notificações; nenhum dado vem de
  tabelas de outros contextos (RN-02);
- `notificacoes_auditoria` já não tem chave estrangeira para `usuarios` (spec 018). Desde
  então, a existência dos destinatários é verificada por uma consulta ao contrato público de
  Identidade antes de gravar (spec 018, research R7).

Hoje Notificações ainda está no núcleo antigo, nestes pontos, que esta spec precisa resolver:

- a entidade de notificação, o tipo, o canal e o identificador estão no domínio do núcleo
  antigo; os casos de uso, as abstrações (`INotificadorTransferencia`, `INotificadorCobranca`,
  `INotificacoesAuditoria`), a verificação de destinatários e as métricas (medidor
  `Bank.Notificacoes`) estão na aplicação do núcleo antigo; o repositório e o mapeamento estão
  na infraestrutura do núcleo antigo;
- os consumidores `notificacoes-transferencias` e `notificacoes-cobrancas` e os leitores das
  mensagens estão na mensageria do núcleo antigo, sobre a base de consumo que registra
  `eventos_processados` e executa o efeito na mesma transação, com nova tentativa e DLQ;
- a tabela `notificacoes_auditoria` está no contexto de dados do núcleo antigo, no schema
  padrão, junto com o outbox e `eventos_processados`;
- o Worker registra os casos de uso pelo núcleo antigo (`AddNotificacoes`).

Depois desta extração, o núcleo antigo fica só com o cadastro de usuário (orquestração entre
Identidade e Contas), o outbox, `eventos_processados` e a mensageria técnica (conexão,
topologia, publicação, base de consumo, nova tentativa e DLQ).

Quem usa o Bank (clientes PF e PJ) não percebe nenhuma diferença. Os "usuários" desta spec são
as pessoas que desenvolvem, revisam e operam o backend.

## Clarifications

### Session 2026-11-29

- Q: Onde ficam os leitores e consumidores de `transferencia.concluida` e `cobranca.paga`? →
  A: Leitores e efeito vão para o módulo, registrados como manipuladores por uma abstração
  técnica de entrada de eventos no Shared Kernel (par de `ISaidaDeEventos`). Base de consumo,
  topologia, nova tentativa e DLQ continuam na mensageria técnica do núcleo antigo (FR-007).
- Q: A verificação de que os destinatários existem em Identidade continua? → A: Sim, pela
  consulta ao contrato público de Identidade, com a mesma falha de hoje (FR-009).
- Q: A API registra o módulo só para aplicar as migrations do schema `notificacoes`? → A:
  Sim. A API registra o módulo só com as migrations, sem endpoints; o Worker registra o
  consumo dos eventos (FR-002).
- Q: O módulo tem o assembly de contratos mesmo vazio? → A: Sim. Existe no formato da spec
  017, sem tipos de negócio (no máximo um marcador), até a #71 trazer um consumidor (FR-010).
- Q: `Bank.Domain`, vazio depois da extração, sai neste PR? → A: Não. Fica vazio; a remoção
  dos projetos esvaziados é da #67, registrada no comentário da #67 (FR-018, Assumptions).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Notificações como módulo, sem mudança de comportamento (Priority: P1)

Quem desenvolve encontra a notificação de auditoria, seus tipos e canal, os casos de uso de
transferência concluída e de cobrança paga, a gravação, a verificação de destinatários e as
métricas no módulo Notificações. Tudo do módulo é interno, exceto o contrato público e o ponto
de registro. API e Worker registram o módulo por uma linha em cada host (a API só para as
migrations). Para quem usa o banco, cada
transferência concluída e cada cobrança paga continua gerando as mesmas duas notificações, com
o mesmo texto.

**Why this priority**: é o objetivo da issue e fecha a sequência de módulos da #58.

**Independent Test**: rodar toda a suíte existente (unidade, integração, arquitetura e e2e)
sem alterar asserções de comportamento.

**Acceptance Scenarios**:

1. **Given** o módulo extraído, **When** uma transferência é concluída, **Then** o pagador
   recebe o comprovante de envio e o recebedor o aviso de crédito, com tipo, canal, texto
   (valor em formato brasileiro e nome da outra parte quando o evento traz) e instante iguais
   aos de antes.
2. **Given** o módulo extraído, **When** uma cobrança é paga, **Then** o pagador recebe o
   comprovante da cobrança (com o nome do lojista quando o evento traz) e o lojista o aviso de
   cobrança paga (sem o nome do pagador), como antes.
3. **Given** as métricas e os logs de notificação, **When** notificações são gravadas,
   **Then** o medidor, o instrumento, a dimensão `papel`, os identificadores de log, as
   mensagens e os campos são os mesmos de antes, sem nome, descrição nem dados de cartão.

---

### User Story 2 - Mesmas filas, mesma idempotência, mesmo retry e DLQ (Priority: P1)

Quem opera o banco vê os mesmos consumidores, as mesmas filas, filas de espera e DLQs, e o
mesmo comportamento diante de mensagens repetidas, inválidas ou de falhas no processamento
(RN-04).

**Why this priority**: é o critério de aceite "testes verdes, inclusive os do Worker
(idempotência e DLQ)". Uma mudança aqui perderia ou duplicaria notificações.

**Independent Test**: os testes de consumo idempotente, nova tentativa e DLQ, topologia,
leitura das mensagens, broker indisponível, rastreamento, dados sensíveis na mensageria e
evento pendente no outbox passam sem mudar asserções.

**Acceptance Scenarios**:

1. **Given** o mesmo evento entregue duas vezes, **When** processado, **Then** só um registro
   de evento processado e um par de notificações existem, como hoje (duas camadas de
   idempotência: evento processado e notificações já existentes para o evento).
2. **Given** uma falha ao gravar as notificações, **When** a mensagem é processada, **Then**
   nem o registro de evento processado nem notificação alguma ficam gravados, e a mensagem
   segue para a fila de espera e, esgotadas as tentativas, para a DLQ, como hoje.
3. **Given** uma mensagem com tipo, versão ou campos obrigatórios inválidos, **When** lida,
   **Then** vai para a DLQ sem nova tentativa, com o mesmo motivo de hoje.
4. **Given** a topologia declarada, **When** comparada com a de antes, **Then** exchanges,
   filas, filas de espera, DLQs, bindings e nomes de consumidores são idênticos.

---

### User Story 3 - Fronteira: o módulo só conhece contratos (Priority: P1)

Quem desenvolve o módulo Notificações não consegue usar nenhum tipo do núcleo antigo, dos
hosts ou interno de outro módulo. A verificação de arquitetura passa sem exceções conhecidas,
e nenhum código fora do módulo usa tipos internos de Notificações (RN-01).

**Why this priority**: é o critério de aceite "nenhuma dependência do módulo para fora
(ArchUnitNET)" e a condição para a #71 nascer dentro do módulo.

**Independent Test**: a verificação de arquitetura passa com a lista de exceções vazia. Uma
referência de teste do módulo a um tipo do núcleo antigo, ou do núcleo antigo a um tipo
interno do módulo, faz a verificação falhar.

**Acceptance Scenarios**:

1. **Given** o módulo Notificações, **When** a verificação de arquitetura roda, **Then** ele
   não depende de nenhum tipo do núcleo antigo nem dos hosts. De outros módulos, usa só os
   contratos públicos permitidos em FR-008.
2. **Given** o núcleo antigo e os hosts depois da mudança, **When** a verificação roda,
   **Then** eles só usam o contrato público e o ponto de registro de Notificações, e a lista
   de exceções continua vazia.

---

### User Story 4 - Dados de Notificações num schema próprio (Priority: P2)

Quem opera o banco encontra a tabela de notificações no schema `notificacoes`, com mapeamento,
migrations e histórico de migrations próprios do módulo (RN-03). Não sobra chave estrangeira,
join nem navegação entre esse schema e tabelas de outros contextos. A migração funciona num
banco novo e num banco já populado, sem perder nem alterar dados.

**Why this priority**: o Princípio VIII exige que o módulo seja dono dos próprios dados, e a
infraestrutura do módulo não pode usar o contexto de dados do núcleo antigo (MOD-03). Entra no
mesmo PR, depois das US1 a US3.

**Independent Test**: aplicar as migrations num banco vazio e num banco populado na versão da
`main`, depois conferir linhas, schemas, restrições e a suíte nos dois casos.

**Acceptance Scenarios**:

1. **Given** um banco vazio, **When** as migrations rodam, **Then** a tabela de notificações é
   criada no schema `notificacoes`.
2. **Given** um banco populado na versão da `main`, **When** as migrations rodam, **Then** a
   tabela passa para o schema `notificacoes` com todas as linhas, índices e restrições
   internas (uma notificação por evento e tipo, tipos e canal válidos, índice por destinatário).
3. **Given** o banco migrado, **When** se inspecionam as restrições, **Then** nenhuma chave
   estrangeira liga o schema `notificacoes` a outro schema.
4. **Given** o banco migrado, **When** se procuram consultas no código e nos scripts, **Then**
   nenhuma consulta fora do módulo, inclusive SQL puro, lê ou escreve a tabela de
   notificações, e nenhuma consulta junta tabelas de schemas diferentes.
5. **Given** o PR desta spec, **When** a migração de dados estiver pronta, **Then** a issue #67
   recebe um comentário com o que foi migrado neste módulo: schema, tabela e objetos movidos,
   linha de base, histórico de migrations próprio e o que sobrou no contexto de dados do
   núcleo antigo.

---

### Edge Cases

- Evento gravado no outbox antes do deploy e ainda não publicado, ou mensagem já na fila,
  na fila de espera ou na DLQ: é consumida (ou reprocessada) normalmente depois dele.
- Evento já processado antes da migração e reentregue depois: a idempotência continua
  reconhecendo o evento (registro de evento processado e notificações existentes no schema
  `notificacoes`).
- Falha entre a gravação das notificações e o registro do evento processado: os dois ficam
  na mesma transação, agora atravessando dois contextos de dados; nada parcial fica gravado.
- Destinatário inexistente em Identidade: a falha é a mesma de hoje (exceção, nova tentativa
  e DLQ; FR-009).
- Evento antigo sem os nomes opcionais: o texto continua sem o nome da outra parte.
- Nomes de tipos que mudam de lugar aparecem em mensagens, logs ou métricas: o formato
  externo não muda. A categoria do logger acompanha o namespace novo do tipo, como nas specs
  018 a 022.
- Banco com histórico de migrations anterior a esta spec: as migrations do núcleo antigo e as
  de Notificações rodam numa ordem que funciona em banco novo e em banco populado. A linha de
  base de Notificações nunca recria a tabela.
- Um teste existente acessa diretamente a entidade, o repositório ou os casos de uso de
  Notificações: muda só a referência (namespace, projeto, acesso interno para testes ou o
  schema `notificacoes` no SQL de preparação), nunca a asserção.

## Requirements *(mandatory)*

### Functional Requirements

**Módulo Notificações (US1)**

- **FR-001**: A notificação de auditoria (entidade, identificador, tipo e canal), os casos de
  uso de transferência concluída e de cobrança paga, a gravação, a verificação de
  destinatários e as métricas MUST ficar no módulo Notificações, no formato da spec 017. Tudo
  é interno, exceto o contrato público e o ponto de registro.
- **FR-002**: O Worker MUST registrar o módulo pelo ponto único do host, com o consumo dos
  eventos. A API MUST registrar o módulo pelo ponto único do host só para aplicar as
  migrations do schema `notificacoes` na inicialização, como os demais módulos; não há
  endpoint de notificações.
- **FR-003**: O texto, o tipo, o canal e o destinatário de cada notificação MUST permanecer
  idênticos aos de hoje para os dois eventos.
- **FR-004**: As métricas (medidor `Bank.Notificacoes`, instrumento
  `bank.notificacoes.enviadas`, dimensão `papel`) e os logs de notificação (identificadores,
  mensagens e campos) MUST manter os nomes de hoje, sem dados pessoais, descrição nem dados de
  cartão.

**Consumo de eventos (US2)**

- **FR-005**: Os consumidores, as filas, as filas de espera, as DLQs, a topologia, a política
  de nova tentativa e os nomes dos consumidores MUST permanecer idênticos (RN-04).
- **FR-006**: O registro do evento processado e a gravação das notificações MUST continuar na
  mesma transação, confirmada antes do ACK. A segunda camada de idempotência (notificações já
  existentes para o evento) MUST continuar no módulo.
- **FR-007**: A leitura das mensagens (tipo, versão, campos obrigatórios, motivo de
  invalidade) MUST manter as regras de hoje, usando só os contratos públicos dos eventos. Os
  leitores e o efeito de cada evento MUST ficar no módulo, registrados como manipuladores por
  uma abstração técnica de entrada de eventos no Shared Kernel (o par de `ISaidaDeEventos`),
  sem regra de contexto. A base de consumo, a topologia, a nova tentativa e a DLQ continuam na
  mensageria técnica do núcleo antigo, que entrega cada mensagem ao manipulador registrado
  para a fila, dentro da transação do evento processado.

**Contrato público e fronteiras (US3)**

- **FR-008**: O módulo Notificações MUST NOT depender do núcleo antigo nem dos hosts. De
  outros módulos, MAY depender só dos contratos públicos dos eventos que consome
  (Transferências e Cobranças) e do contrato público de Identidade (identificador de usuário e
  consulta de titulares, FR-009) (RN-01).
- **FR-009**: A verificação de que os destinatários existem em Identidade antes de gravar
  MUST continuar, pela consulta ao contrato público de Identidade, com a mesma falha de hoje
  para destinatário inexistente (exceção, nova tentativa e DLQ; RN-04). É uma consulta ao
  contrato, não a tabelas de outro contexto: os dados da notificação continuam vindo só do
  evento (RN-02).
- **FR-010**: O contrato público de Notificações MUST expor só o que outros contextos usam de
  fato. Como hoje nenhum contexto usa tipos de Notificações, o assembly de contratos MUST
  existir, no formato da spec 017, sem tipos de negócio (no máximo um marcador do assembly),
  até a #71 trazer um consumidor real. Entidade, tipos, canal, identificador, casos de uso e
  repositório continuam internos.
- **FR-011**: Nenhum código fora do módulo MUST usar entidades, repositórios, casos de uso,
  contexto de dados ou mapeamento de Notificações. A verificação de arquitetura MUST passar com
  a lista de exceções conhecidas vazia. As regras que deixam de ter caso (dependências do
  núcleo antigo para Notificações) MUST sair da verificação, se existirem.
- **FR-012**: Os contratos públicos de Transferências e Cobranças e o formato dos eventos MUST
  NOT mudar (Princípio V).

**Dados (US4)**

- **FR-013**: A tabela de notificações MUST ficar no schema `notificacoes`, com mapeamento,
  migrations e histórico de migrations próprios do módulo (RN-03).
- **FR-014**: A migração MUST funcionar num banco novo e num banco já populado, preservando
  todas as linhas, índices e restrições internas. A primeira migration do módulo MUST
  registrar a tabela existente sem recriá-la.
- **FR-015**: Nenhuma chave estrangeira MUST ligar o schema `notificacoes` a outro schema. A
  coluna do destinatário MUST permanecer com índice.
- **FR-016**: Nenhuma consulta fora do módulo, inclusive SQL puro, MUST tocar a tabela de
  notificações. O SQL de teste que a toca MUST usar o schema `notificacoes`.
- **FR-017**: O outbox e `eventos_processados` MUST continuar no contexto de dados do núcleo
  antigo, no schema de hoje.
- **FR-018**: O PR MUST comentar na issue #67 a migração feita por este módulo: schema, tabela
  e objetos movidos, linha de base, histórico de migrations próprio, o que sobrou no contexto
  de dados do núcleo antigo e que `Bank.Domain` ficou vazio, para ser removido na #67.

**Sem mudança de comportamento e espaço para a #71**

- **FR-019**: Os testes existentes de unidade, integração, arquitetura e e2e MUST continuar
  passando. Mudanças neles se limitam a referências (namespaces, projetos, acesso interno para
  testes e o schema `notificacoes` no SQL de preparação), sem alterar asserções de
  comportamento.
- **FR-020**: O módulo MUST permitir que a #71 (notificações para clientes) acrescente tipos,
  canais e consultas dentro dele, sem tocar no núcleo antigo. Nenhuma funcionalidade da #71
  MUST ser feita nesta spec.

### Key Entities *(include if feature involves data)*

- **Notificação de auditoria**: registro imutável de uma notificação gerada para um titular a
  partir de um evento, com identificador do evento, destinatário, tipo (comprovante de envio,
  aviso de crédito, comprovante de cobrança, cobrança paga), canal (simulado), mensagem e
  instante. Uma por evento e tipo. Guarda só o identificador do destinatário, sem chave
  estrangeira.
- **Evento consumido**: `transferencia.concluida` e `cobranca.paga`, nos formatos V1 dos
  contratos de Transferências e Cobranças. Formatos inalterados.
- **Contrato público de Notificações**: vazio nesta spec (FR-010); a #71 acrescenta o que
  outros contextos precisarem.
- **Evento processado**: registro técnico de idempotência por consumidor e evento. Continua na
  mensageria do núcleo antigo.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos testes que passavam antes continuam passando, sem alteração de
  asserções de comportamento, incluindo os de idempotência, nova tentativa e DLQ do Worker.
- **SC-002**: A topologia de mensageria, os eventos consumidos, o texto das notificações, as
  métricas e os logs têm diferença zero em relação à `main` anterior à mudança.
- **SC-003**: A verificação de fronteiras passa com zero exceções conhecidas e zero
  dependências do módulo Notificações para o núcleo antigo, os hosts ou tipos internos de
  outros módulos.
- **SC-004**: Zero chaves estrangeiras ou consultas atravessando o schema `notificacoes`.
- **SC-005**: Em 100% das falhas simuladas durante o processamento de um evento, nenhum dado
  parcial fica no banco (evento processado sem notificações, ou notificações sem evento
  processado).
- **SC-006**: A migração roda sem erro num banco vazio e num banco populado, preservando 100%
  das notificações, e um evento já processado antes dela não gera notificação nova.
- **SC-007**: A issue #67 tem o registro da migração deste módulo quando o PR é aberto.

## Assumptions

- O formato do módulo, o registro nos hosts e as regras de fronteira são os da spec 017 com os
  ajustes das specs 018 a 022: `Modulos/Notificacoes`, um assembly interno e outro de
  contratos, `RegistroModulos` na API (só migrations) e no Worker.
- A transação compartilhada entre contextos de dados é a das specs 018 e 020; o consumo passa
  a usá-la para gravar o evento processado (núcleo antigo) e as notificações (módulo) num só
  commit.
- O outbox, `eventos_processados` e a mensageria técnica continuam no núcleo antigo; separá-los
  é da #67.
- `Bank.Domain` fica vazio depois desta extração (só o marcador do assembly). Remover os
  projetos esvaziados do núcleo antigo é da #67 (limpeza final), não desta spec; o comentário
  na #67 (FR-018) registra isso.
- A descrição do instrumento de métricas (hoje "Notificações de transferência enviadas") não
  muda, para manter diferença zero nas métricas.
- Fora de escopo: as notificações para clientes (#71 e #72), envio real (e-mail, push),
  novos eventos públicos, mudar formatos de eventos, mudar regras de texto das notificações,
  separar o outbox e `eventos_processados`, extrair serviços.
