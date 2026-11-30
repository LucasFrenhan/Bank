# Feature Specification: Remover o núcleo antigo

**Feature Branch**: `024-remover-nucleo-antigo`

**Created**: 2026-11-30

**Status**: Implemented

**Input**: Issue #67, "Monólito modular: um DbContext e um schema por módulo". É a última
etapa da #58: separar o contexto de dados único em um por módulo, cada um com schema e
histórico de migrations próprios, e remover o `BankDbContext`. Pedido do usuário: fazer também
a limpeza das camadas antigas (`Bank.Domain`, `Bank.Application` e `Bank.Infrastructure`) que
ficaram sem itens depois das extrações. Depende de #61, #62, #63, #64, #65 e #66, todas
concluídas (specs 018 a 023).

## Contexto

As specs 018 a 023 já fizeram a maior parte do que a issue pede. Cada módulo (Identidade,
Contas, Transferências, Cartões, Cobranças e Notificações) tem contexto de dados, schema e
histórico de migrations próprios, com uma linha de base que registra as tabelas existentes
(RN-01). A transação compartilhada entre contextos, pela mesma conexão do escopo, já existe e
é usada por todos (RN-02). Nenhuma chave estrangeira nem consulta atravessa schemas (RN-04), e
cada extração foi verificada num banco populado (RN-05). Os comentários da #67 registram, módulo
a módulo, o que foi migrado.

O que sobrou no núcleo antigo, e que esta spec precisa resolver:

- `Bank.Domain` está vazio (só o marcador do assembly);
- `Bank.Application` só tem o cadastro de usuário, que orquestra Identidade (valida e prepara o
  usuário) e Contas (abre a conta, com carteira e lançamento de abertura) numa única transação;
- `Bank.Infrastructure` tem:
  - o contexto de dados do núcleo antigo (`BankDbContext`), agora só com o outbox
    (`outbox_eventos`) e o registro de eventos processados (`eventos_processados`), no schema
    padrão `public`;
  - a gravação no outbox para os módulos (`ISaidaDeEventos`);
  - a mensageria técnica: conexão com o RabbitMQ, topologia, despachante do outbox, base de
    consumo com nova tentativa e DLQ, e os dois consumidores de Notificações que entregam as
    mensagens aos manipuladores do módulo;
  - o histórico de 19 migrations do núcleo antigo, que ainda é quem cria as tabelas dos módulos
    num banco vazio (as linhas de base dos módulos não criam nada) e depende de SQL antigo,
    como a função `public.impedir_alteracao_de_registro_imutavel()`, que ficou sem nenhum
    trigger;
  - a aplicação das migrations na inicialização da API, que roda o núcleo antigo antes dos
    módulos;
- os hosts (API e Worker), os testes e a verificação de arquitetura ainda referenciam os três
  projetos, e a verificação tem regras específicas para o núcleo antigo.

Quem usa o Bank (clientes PF e PJ) não percebe nenhuma diferença. Os "usuários" desta spec são
as pessoas que desenvolvem, revisam e operam o backend.

## Clarifications

### Session 2026-11-30

- Q: Para onde vai o cadastro de usuário, único caso de uso em `Bank.Application`? → A: Para
  o módulo Identidade, que passa a usar o contrato público de Contas para abrir a conta na
  mesma transação (FR-004).
- Q: Onde ficam o outbox, `eventos_processados` e a mensageria técnica, e as tabelas são
  compartilhadas ou uma por módulo (RN-03)? → A: Num bloco técnico próprio de mensageria, sem
  regra de negócio, com contexto de dados e histórico de migrations próprios no schema
  `mensageria`. As duas tabelas continuam compartilhadas, uma de cada, sem coluna de módulo
  nova (FR-007 a FR-010).
- Q: Como fica o histórico de migrations quando o `BankDbContext` sair, se hoje as tabelas
  dos módulos nascem das migrations antigas? → A: Cada contexto (módulos e mensageria) passa a
  criar o próprio schema e as próprias tabelas, mas só quando ainda não existem: num banco
  novo, cria tudo; num banco existente, não muda nada. As migrations antigas e o histórico do
  núcleo antigo são removidos (FR-011 a FR-015).
- Q: Como os testes montam um "banco existente na versão da `main`" sem as migrations
  antigas? → A: Com um script SQL congelado, gerado da `main` atual (estrutura de todos os
  schemas e os históricos de migrations). Os testes de migração por módulo (specs 018 a 023)
  são substituídos por um teste de migração desta spec: banco vazio, banco existente, banco
  desatualizado e comparação de estrutura (FR-020a).
- Q: Onde fica fisicamente o bloco técnico de mensageria? → A: Em `SharedKernel/`, como o
  projeto técnico `Bank.SharedKernel.Mensageria`, referenciado só pelos hosts. Os módulos usam
  apenas as abstrações de `Bank.SharedKernel`. Não muda a estrutura obrigatória da
  constituição; a inclusão no Shared Kernel é justificada no `plan.md` (FR-005).
- Q: Quem declara as filas, os bindings e os consumidores de Notificações? → A: O módulo
  Notificações, que registra as próprias assinaturas (nome do consumidor, fila, routing keys e
  filas de espera) por uma abstração técnica do Shared Kernel, ao lado do manipulador de
  eventos. A mensageria monta a topologia e sobe um consumidor genérico por assinatura; os
  consumidores específicos de Notificações deixam de existir (FR-006, FR-006a).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cadastro de usuário no módulo Identidade (Priority: P1)

Quem desenvolve encontra o cadastro de usuário no módulo Identidade, como os demais casos de
uso do contexto. Para quem se cadastra, nada muda: as mesmas validações, os mesmos erros por
campo, a mesma conta aberta com saldo inicial e, se algo falhar, nem usuário nem conta ficam
gravados.

**Why this priority**: é o último caso de uso fora de um módulo e o que impede remover
`Bank.Application`.

**Independent Test**: os testes de cadastro (unidade, integração, atomicidade e e2e) passam sem
mudar asserções.

**Acceptance Scenarios**:

1. **Given** o cadastro no módulo Identidade, **When** uma pessoa se cadastra com dados
   válidos, **Then** o usuário, a carteira e o lançamento de abertura são gravados num único
   commit, e a resposta é a mesma de antes.
2. **Given** dados inválidos ou duplicados, **When** o cadastro é enviado, **Then** os erros
   por campo e o erro de duplicidade são os mesmos de antes, sem gastar número de conta nas
   falhas de validação.
3. **Given** uma falha ao abrir a conta ou ao confirmar a transação, **When** o cadastro é
   processado, **Then** nada fica gravado, como hoje.

---

### User Story 2 - Outbox e mensageria num bloco técnico próprio (Priority: P1)

Quem opera o banco vê o outbox e o registro de eventos processados no schema `mensageria`, com
histórico de migrations próprio, e a mesma topologia, os mesmos consumidores e o mesmo
comportamento de publicação, idempotência, nova tentativa e DLQ de antes.

**Why this priority**: é o que sobra no contexto de dados do núcleo antigo e decide a RN-03.
Uma mudança aqui perderia ou duplicaria eventos.

**Independent Test**: os testes de outbox, despachante, consumo idempotente, nova tentativa e
DLQ, topologia, broker indisponível, rastreamento e dados sensíveis na mensageria passam sem
mudar asserções.

**Acceptance Scenarios**:

1. **Given** uma transferência ou uma cobrança paga, **When** confirmada, **Then** o evento é
   gravado no outbox no mesmo commit da operação e publicado depois, com o mesmo formato,
   tipo, versão e fila.
2. **Given** o mesmo evento entregue duas vezes, **When** processado, **Then** só um registro
   de evento processado e um par de notificações existem.
3. **Given** uma falha ao processar um evento, **When** a mensagem é tratada, **Then** nada
   parcial fica gravado e a mensagem segue para a fila de espera e, esgotadas as tentativas,
   para a DLQ.
4. **Given** a topologia declarada, **When** comparada com a de antes, **Then** exchanges,
   filas, filas de espera, DLQs, bindings e nomes de consumidores são idênticos.

---

### User Story 3 - Banco novo e banco existente migram sem o núcleo antigo (Priority: P1)

Quem opera o banco sobe a aplicação num banco vazio ou num banco já populado na versão da
`main` e, nos dois casos, as migrations rodam sem erro. Num banco vazio, cada contexto cria o
próprio schema e as próprias tabelas. Num banco existente, nenhum dado muda, o outbox e os
eventos processados passam para o schema `mensageria`, e não sobra nada do núcleo antigo no
schema `public`.

**Why this priority**: é o critério de aceite "banco novo e banco existente migram sem erro"
(RN-05). Sem ele, remover o `BankDbContext` quebra a criação de bancos novos.

**Independent Test**: aplicar as migrations num banco vazio e num banco populado na versão da
`main` (com usuários, transferências, cartões, cobranças, recebíveis, notificações e eventos no
outbox, publicados e pendentes), depois conferir schemas, linhas, restrições, triggers e a
suíte nos dois casos.

**Acceptance Scenarios**:

1. **Given** um banco vazio, **When** a aplicação sobe, **Then** os sete schemas (`identidade`,
   `contas`, `transferencias`, `cartoes`, `cobrancas`, `notificacoes` e `mensageria`) são
   criados com tabelas, índices, restrições, sequências, funções, triggers e dados semeados
   iguais aos de um banco migrado pela `main`.
2. **Given** um banco populado na versão da `main`, **When** a aplicação sobe, **Then** todas
   as linhas dos módulos continuam iguais, e o outbox e os eventos processados passam para o
   schema `mensageria` com todas as linhas, índices e restrições.
3. **Given** um banco migrado (novo ou existente), **When** se inspeciona o schema `public`,
   **Then** não há tabela, função, trigger, sequência nem histórico de migrations do núcleo
   antigo.
4. **Given** um evento gravado no outbox antes do deploy e ainda não publicado, **When** a
   aplicação sobe depois da migração, **Then** ele é publicado normalmente. Um evento
   processado antes da migração e reentregue depois é reconhecido como duplicado.
5. **Given** um banco já migrado por esta versão, **When** a aplicação sobe de novo, **Then**
   nenhuma migration roda e nada muda.

---

### User Story 4 - Núcleo antigo removido e regras de fronteira sem exceções (Priority: P2)

Quem desenvolve não encontra mais `Bank.Domain`, `Bank.Application`, `Bank.Infrastructure`
nem o `BankDbContext` na solução. Os hosts registram só os módulos e o bloco de mensageria. A
verificação de arquitetura não tem mais regras nem exceções sobre o núcleo antigo e passa a
cobrir o bloco de mensageria.

**Why this priority**: é a tarefa "remover o `BankDbContext` único" e o pedido de limpeza das
camadas antigas. Depende das US1 a US3.

**Independent Test**: a solução compila sem os três projetos; a verificação de arquitetura
passa com a lista de exceções vazia; uma referência do bloco de mensageria a um tipo de
módulo, ou de um módulo a um tipo interno do bloco, faz a verificação falhar.

**Acceptance Scenarios**:

1. **Given** a solução depois da mudança, **When** se procuram os três projetos do núcleo
   antigo e o `BankDbContext`, **Then** nenhum existe, e nenhum código, teste, script de
   build ou de container os referencia.
2. **Given** o bloco de mensageria, **When** a verificação de arquitetura roda, **Then** ele
   não depende de nenhum módulo nem dos hosts, e os módulos só usam as abstrações do Shared
   Kernel para gravar e receber eventos.
3. **Given** a documentação do projeto, **When** consultada, **Then** não descreve mais o
   núcleo antigo como existente, e o período de transição da #58 aparece como concluído.

---

### User Story 5 - Caminho documentado para extrair um módulo como serviço (Priority: P3)

Quem estuda a arquitetura encontra um documento que explica, passo a passo, como um módulo
seria extraído como serviço, usando Notificações (com banco próprio) como exemplo.

**Why this priority**: é a última tarefa da issue e o "objetivo declarado" da constituição,
mas não muda código.

**Independent Test**: o documento existe, cita o exemplo de Notificações e cobre dados,
comunicação, transação e implantação.

**Acceptance Scenarios**:

1. **Given** o documento, **When** lido, **Then** explica o que mudaria nos dados (banco
   próprio), na entrada de eventos (fila consumida pelo serviço), na verificação de
   destinatários (hoje síncrona com Identidade), na idempotência, na observabilidade e na
   implantação, e o que já está pronto por causa das specs 017 a 024.

---

### Edge Cases

- Banco populado em uma versão anterior à `main` atual (sem alguma das migrations das specs
  018 a 023): fora do escopo. A migração exige a `main` mais recente, e a aplicação MUST falhar
  na inicialização com uma mensagem clara em vez de migrar pela metade (FR-014).
- Evento pendente no outbox, mensagem na fila, na fila de espera ou na DLQ no momento do
  deploy: é publicada ou consumida normalmente depois.
- Assinatura de fila registrada sem manipulador, ou manipulador sem assinatura: o Worker falha
  na inicialização com mensagem clara, em vez de consumir e mandar tudo para a DLQ (FR-006a).
- Worker subindo antes da API terminar as migrations: o comportamento é o de hoje (o Worker
  não migra e espera o banco). No deploy desta spec, as tabelas do outbox mudam de schema. Um
  Worker de qualquer versão falha nas consultas do outbox enquanto o banco e o código não
  coincidem, e tenta de novo a cada sessão, sem perder eventos. A sequência documentada é parar
  o Worker, subir a API (que migra) e então subir o Worker novo.
- Cadastro concorrente com o mesmo e-mail ou documento: a base continua sendo a garantia
  final, com o mesmo erro de duplicidade.
- Um teste existente usa diretamente o cadastro, o outbox, a mensageria ou o SQL do núcleo
  antigo: muda só a referência (namespace, projeto, acesso interno para testes ou o schema
  `mensageria` no SQL de preparação), nunca a asserção.
- Testes de migração das specs anteriores que dependem das migrations antigas (por exemplo, o
  preenchimento da origem dos lançamentos ou dos códigos de cobrança): deixam de ter o que
  testar e saem, desde que o comportamento que verificavam no banco final continue coberto
  (FR-020).
- Nomes de tipos que mudam de lugar aparecem em logs ou métricas: o formato externo não muda.
  A categoria do logger acompanha o namespace novo do tipo, como nas specs 018 a 023.

## Requirements *(mandatory)*

### Functional Requirements

**Cadastro de usuário (US1)**

- **FR-001**: O cadastro de usuário MUST ficar no módulo Identidade, interno, exposto pelo
  ponto de registro do módulo como os demais casos de uso.
- **FR-002**: O cadastro MUST continuar abrindo a conta pelo contrato público de Contas, na
  mesma transação do usuário, com as mesmas validações, erros, resposta e regra de não gastar
  número de conta em falhas de validação.
- **FR-003**: O endpoint de cadastro MUST manter rota, contrato HTTP, respostas e
  idempotência.
- **FR-004**: O módulo Identidade MAY depender do contrato público de Contas, e só dele.
  Contas MUST NOT passar a depender de Identidade além do que já depende.

**Mensageria (US2)**

- **FR-005**: A gravação no outbox, o despachante, a conexão, a topologia, a base de consumo,
  a nova tentativa, a DLQ e os consumidores que entregam mensagens aos manipuladores dos
  módulos MUST ficar num bloco técnico de mensageria, fora dos módulos de negócio: o projeto
  `SharedKernel/Bank.SharedKernel.Mensageria`, referenciado só pelos hosts (API e Worker) e
  pelos testes. Nenhum módulo MUST referenciá-lo. A inclusão no Shared Kernel MUST ser
  justificada no `plan.md` (Princípio VIII).
- **FR-006**: O bloco de mensageria MUST NOT conter regra de um contexto de negócio nem
  depender de módulos ou dos hosts. Os módulos MUST continuar usando só as abstrações do Shared
  Kernel para gravar e receber eventos. A associação entre fila e manipulador MUST continuar
  sendo feita pelo nome do consumidor. O bloco MUST NOT conhecer tipos nem nomes de filas,
  routing keys ou consumidores de nenhum módulo.
- **FR-006a**: Cada módulo que consome eventos MUST declarar as próprias assinaturas (nome do
  consumidor, fila, routing keys e uso de filas de espera) por uma abstração técnica do Shared
  Kernel, junto com o manipulador. A mensageria MUST montar a topologia (filas, filas de
  espera, DLQs e bindings) e subir um consumidor genérico para cada assinatura registrada. Os
  nomes e argumentos resultantes no RabbitMQ MUST ser idênticos aos de hoje (FR-009). Uma
  assinatura sem manipulador, ou um manipulador sem assinatura, MUST ser detectado na
  inicialização do Worker.
- **FR-007**: O outbox e o registro de eventos processados MUST ficar no schema `mensageria`,
  com contexto de dados, mapeamento e histórico de migrations próprios do bloco. As duas
  tabelas continuam compartilhadas por todos os módulos, sem coluna de módulo nova (decisão da
  RN-03).
- **FR-008**: A gravação no outbox e o registro do evento processado MUST continuar na mesma
  transação da operação de negócio que os gera, pela transação compartilhada entre contextos
  (RN-02, Princípio IV).
- **FR-009**: Formato, tipo, versão e fila dos eventos, a topologia, os nomes dos consumidores,
  a política de nova tentativa, as métricas, os logs e o rastreamento da mensageria MUST
  permanecer idênticos. A única exceção é a categoria do logger, que acompanha o tipo e o
  namespace novos (ver Edge Cases).
- **FR-010**: O SQL de consulta do outbox e dos eventos processados MUST ficar no bloco de
  mensageria e só tocar o schema `mensageria`.

**Migrations e dados (US3)**

- **FR-011**: Cada contexto de dados (os seis módulos e o bloco de mensageria) MUST ser capaz
  de criar o próprio schema e todos os próprios objetos (tabelas, índices, restrições,
  sequências, funções, triggers e dados semeados) num banco vazio, sem depender de migrations
  de outro contexto.
- **FR-012**: Num banco populado na versão da `main`, as migrations MUST NOT recriar, apagar
  nem alterar dados dos módulos. O outbox e os eventos processados MUST passar para o schema
  `mensageria` sem cópia, preservando linhas, índices e restrições.
- **FR-013**: O banco resultante de um banco vazio e o de um banco populado MUST ter a mesma
  estrutura em todos os sete schemas (mesmas tabelas, colunas, índices, restrições, sequências,
  funções e triggers).
- **FR-014**: As migrations do núcleo antigo, o histórico de migrations no schema `public` e
  os objetos de banco que só elas usavam (como a função
  `public.impedir_alteracao_de_registro_imutavel()`) MUST ser removidos. Se o banco não estiver
  na versão da `main` imediatamente anterior a esta spec (falta alguma migration do núcleo
  antigo ou dos módulos), a inicialização MUST falhar com mensagem clara, sem migrar nada.
- **FR-015**: A aplicação das migrations na inicialização MUST continuar só na API, numa ordem
  que funcione nos dois casos, e uma segunda inicialização MUST NOT aplicar nada.
- **FR-016**: O PR MUST comentar na issue #67 o fechamento da migração: o que foi para o
  schema `mensageria`, o que saiu do `public` e como bancos novos passaram a ser criados.

**Remoção do núcleo antigo e fronteiras (US4)**

- **FR-017**: `Bank.Domain`, `Bank.Application`, `Bank.Infrastructure` e o `BankDbContext` MUST
  ser removidos da solução, dos hosts, dos testes, do build e do container.
- **FR-018**: A verificação de arquitetura MUST passar com a lista de exceções conhecidas
  vazia. As regras que só existiam para o núcleo antigo MUST sair, e MUST haver regras para o
  bloco de mensageria (não depende de módulos nem dos hosts; nenhum módulo o referencia).
- **FR-019**: A constituição, o modelo de plano do Spec Kit e o guia de desenvolvimento
  (`docs/desenvolvimento.md`) MUST deixar de descrever o núcleo antigo como existente,
  registrar a transição da #58 como concluída e indicar onde ficam o bloco de mensageria e o
  SQL dele. A mudança na constituição segue o processo de emenda dela.

**Sem mudança de comportamento (todas)**

- **FR-020**: Os testes existentes de unidade, integração, arquitetura e e2e MUST continuar
  passando. Mudanças neles se limitam a referências (namespaces, projetos, acesso interno para
  testes e o schema `mensageria` no SQL de preparação). Testes que verificavam migrations
  antigas removidas (inclusive os testes de migração por módulo das specs 018 a 023) MAY sair,
  desde que o estado final que verificavam continue coberto pelo teste de FR-020a.
- **FR-020a**: O "banco existente na versão da `main`" MUST ser reproduzido nos testes por um
  script SQL congelado, gerado da `main` imediatamente anterior a esta spec, com a estrutura de
  todos os schemas e os históricos de migrations. Um teste de migração desta spec MUST cobrir:
  banco vazio; banco existente semeado com dados de todos os módulos e eventos no outbox
  (publicados e pendentes), com as linhas preservadas; banco desatualizado, que falha na
  inicialização sem migrar (FR-014); e a comparação de estrutura entre o banco vazio migrado e
  o existente migrado (FR-013).
- **FR-021**: Os testes de atomicidade (cadastro, movimentação, pagamento e consumo de eventos)
  MUST passar sem mudar asserções.

**Documentação da extração (US5)**

- **FR-022**: MUST existir um documento que descreve como um módulo seria extraído como
  serviço, usando Notificações com banco próprio como exemplo: dados, entrada de eventos,
  dependências síncronas, idempotência, observabilidade, implantação e o que as specs 017 a
  024 já deixaram pronto. Nenhuma extração é feita nesta spec.

### Key Entities *(include if feature involves data)*

- **Evento do outbox**: evento de integração gravado na mesma transação da operação de negócio
  e publicado depois. Passa para o schema `mensageria`; formato inalterado.
- **Evento processado**: registro técnico de idempotência por consumidor e evento. Passa para o
  schema `mensageria`.
- **Histórico de migrations**: um por contexto, no schema do contexto. O do núcleo antigo, no
  `public`, deixa de existir.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos testes que passavam antes continuam passando, sem alteração de
  asserções de comportamento, exceto os testes de migrations antigas removidos conforme FR-020.
- **SC-002**: Zero projetos, tipos, referências ou arquivos do núcleo antigo na solução.
- **SC-003**: A verificação de fronteiras passa com zero exceções conhecidas.
- **SC-004**: A migração roda sem erro num banco vazio e num banco populado na versão da
  `main`, com 100% das linhas preservadas, e a comparação de estrutura entre os dois bancos
  resultantes tem diferença zero.
- **SC-005**: Zero objetos de aplicação no schema `public` depois da migração.
- **SC-006**: A topologia de mensageria, os eventos publicados, as notificações geradas, as
  métricas e os logs (exceto a categoria do logger, FR-009) têm diferença zero em relação à
  `main` anterior à mudança.
- **SC-007**: Em 100% das falhas simuladas no cadastro, na movimentação, no pagamento e no
  consumo de eventos, nenhum dado parcial fica no banco.
- **SC-008**: A issue #67 tem o registro de fechamento da migração quando o PR é aberto, e o
  documento de extração existe.

## Assumptions

- O formato dos módulos, o registro nos hosts e a transação compartilhada são os das specs 017
  a 023. O bloco de mensageria segue a mesma ideia de interno mais ponto de registro, mas é
  técnico: não é um contexto de negócio e não tem contrato de domínio.
- O schema se chama `mensageria` e o projeto, `Bank.SharedKernel.Mensageria`.
- Bancos em produção ou de desenvolvimento estão na `main` mais recente antes do deploy desta
  spec; não há suporte a pular versões.
- O Worker continua sem aplicar migrations.
- O frontend não muda.
- Fora de escopo: extrair qualquer módulo como serviço, separar o outbox por módulo, mudar
  formatos de eventos, novas funcionalidades (#71 e seguintes) e mudanças de comportamento
  visíveis para clientes.
