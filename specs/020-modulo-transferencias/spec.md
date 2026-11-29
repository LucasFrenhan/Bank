# Feature Specification: Módulo Transferências

**Feature Branch**: `020-modulo-transferencias`

**Created**: 2026-11-29

**Status**: Implemented

**Input**: Issue #64, "Monólito modular: módulo Transferências". O objetivo é extrair o contexto
Transferências (transferências, limites por operação e diário, consulta por identificador,
consulta de destinatário e a contraparte do extrato) do núcleo antigo para o módulo
`Modulos/Transferencias`, no formato da spec 017. Faz parte da #58 e é o terceiro da ordem de
extrações (comentário de 2026-11-27), depois de Identidade (spec 018) e Contas (spec 019).

## Contexto

A spec 019 já fez a parte da movimentação: a transferência bloqueia as carteiras, debita e
credita pelo contrato de Contas, na mesma unidade de trabalho, e os dados do titular e do
destinatário já vêm dos contratos de Identidade e Contas. As regras RN-01 e RN-02 da issue
estão atendidas no comportamento. Falta tirar Transferências do núcleo antigo sem deixar
dependência dele.

Hoje Transferências depende do núcleo antigo, ou é usado por ele, nestes pontos, que esta spec
precisa resolver:

- a gravação da transferência e do evento `transferencia.concluida` usa o contexto de dados do
  núcleo antigo, inclusive a tabela do outbox;
- o mapeamento do evento para a mensagem publicada, a fila e o leitor da mensagem estão na
  infraestrutura do núcleo antigo;
- o consumidor da notificação de transferência (Notificações, #61) usa o identificador e os
  dados da transferência;
- a contraparte das transferências no extrato é composta lendo a tabela de transferências pelo
  contexto de dados do núcleo antigo (spec 019, research R8);
- Cobranças usa o valor e a descrição de transferência para validar a cobrança;
- cartões, faturas, cobranças, recebíveis e o processamento do dia usam o calendário de
  Brasília, que hoje fica junto de Transferências;
- a proteção contra alteração e exclusão das transferências é um gatilho do núcleo antigo;
- as métricas de transferência, as opções de limite e os endpoints ficam no núcleo antigo e
  nos hosts.

A lista de exceções conhecidas continua vazia e a constituição não será emendada (MOD-03). Por
isso, todas as dependências de Transferências no núcleo antigo precisam ser eliminadas neste
PR. O contrário continua permitido: o núcleo antigo pode usar o contrato público de
Transferências, e Transferências usa os contratos públicos de Identidade e Contas.

Quem usa o Bank (clientes PF e PJ) não percebe nenhuma diferença. Os "usuários" desta spec são
as pessoas que desenvolvem, revisam e operam o backend.

## Clarifications

### Session 2026-11-29

- Q: Como a transferência grava o evento no outbox, se a tabela fica no núcleo antigo e o
  módulo não pode depender dele? → A: Por uma abstração técnica de gravação no outbox no
  Shared Kernel. O núcleo antigo a implementa sobre a tabela atual, dentro da transação
  compartilhada. Fila, publicador e formato ficam iguais.
- Q: Como Cobranças valida valor e descrição sem as regras internas de Transferências? → A: A
  regra do valor monetário positivo (mínimo R$ 0,01, até 2 casas, dentro de `numeric(18,2)`)
  vai para o Shared Kernel, junto de `Dinheiro`. Cobranças ganha a própria regra de descrição.
  Campos e mensagens ficam iguais.
- Q: Quem é dono do formato da mensagem `transferencia.concluida`? → A: Transferências. O
  formato V1 (campos, tipo e versão) fica no contrato público. O módulo serializa e grava no
  outbox pela abstração do Shared Kernel. Leitor e consumidor de notificações continuam no
  núcleo antigo e usam o contrato. Fila e topologia continuam na mensageria do núcleo antigo.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Transferências como módulo, sem mudança de comportamento (Priority: P1)

Quem desenvolve encontra a transferência, os limites (por operação e diário), a consulta por
identificador, a consulta de destinatário, os erros de transferência e a contraparte do extrato
no módulo Transferências. Tudo do módulo é interno, exceto o contrato público e o ponto de
registro. API e Worker registram o módulo por uma linha em cada host. Para quem usa o banco,
transferir, consultar destinatário, ver limites, consultar um comprovante e ver o extrato
funcionam exatamente como antes.

**Why this priority**: é o objetivo da issue e o terceiro módulo real da #58.

**Independent Test**: rodar toda a suíte existente (unidade, integração, arquitetura e e2e)
sem alterar asserções de comportamento e comparar o documento OpenAPI com o da `main`.

**Acceptance Scenarios**:

1. **Given** o módulo extraído, **When** uma pessoa consulta o destinatário, transfere,
   consulta os limites e consulta o comprovante como pagadora e como recebedora, **Then** as
   respostas, os códigos HTTP e os erros (`type` incluído) são idênticos aos de antes.
2. **Given** uma transferência acima do limite por operação ou do limite diário, **When**
   pedida, **Then** a recusa tem o mesmo status, `type`, detalhes e log de auditoria de hoje.
3. **Given** o extrato de uma carteira com transferências enviadas e recebidas, **When**
   consultado, **Then** cada item traz a mesma contraparte (nome, documento ocultado e tipo de
   conta), na mesma ordem e com os mesmos totais de antes.
4. **Given** o contrato HTTP publicado (documento OpenAPI normalizado), **When** comparado com
   o da `main` antes da mudança, **Then** não há diferença.
5. **Given** as métricas de transferência, **When** uma transferência é concluída, recusada ou
   reenviada, **Then** o medidor, os nomes e as dimensões são os mesmos de antes.

---

### User Story 2 - Idempotência e concorrência preservadas (Priority: P1)

Quem opera o banco confia que uma transferência continua atômica e idempotente depois da
extração: bloqueio ordenado das carteiras, débito e crédito em Contas, gravação da
transferência e do evento num único commit, reenvio com a mesma chave devolvendo o comprovante
original e o limite diário calculado sob o bloqueio da origem.

**Why this priority**: é o critério de aceite da issue ("testes de concorrência e
idempotência de transferência verdes") e o Princípio IV da constituição.

**Independent Test**: os testes de concorrência de transferência, de concorrência de limite,
de idempotência e de atomicidade passam sem mudar asserções.

**Acceptance Scenarios**:

1. **Given** duas requisições simultâneas com a mesma chave de idempotência, **When**
   processadas, **Then** só uma transferência é gravada, o saldo muda uma única vez e as duas
   respostas trazem o mesmo comprovante.
2. **Given** um reenvio com a mesma chave e destinatário ou valor diferentes, **When**
   processado, **Then** a resposta é o mesmo erro de idempotência divergente de hoje e nada é
   gravado.
3. **Given** transferências simultâneas em sentidos opostos entre as mesmas carteiras, **When**
   processadas, **Then** não há deadlock nem saldo negativo.
4. **Given** transferências simultâneas da mesma origem que, somadas, passam do limite diário,
   **When** processadas, **Then** só as que cabem no limite são concluídas.
5. **Given** uma falha depois do débito e antes da confirmação (por exemplo, ao gravar o
   evento), **When** a unidade de trabalho é desfeita, **Then** não fica no banco transferência,
   lançamento, mudança de saldo nem evento.

---

### User Story 3 - Evento `transferencia.concluida` igual (Priority: P1)

Quem consome a mensagem de transferência concluída (hoje, as notificações e a auditoria) recebe
o mesmo evento: mesmo formato, mesma versão, mesmo tipo, mesma fila e mesma garantia de
publicação pelo outbox, gravado no mesmo commit da transferência.

**Why this priority**: é a regra RN-03 da issue. Uma mudança no evento quebraria o consumidor
de notificações e qualquer consumidor futuro.

**Independent Test**: os testes de contrato de eventos, de publicação do outbox, de topologia,
de consumo idempotente e de notificação de transferência passam sem mudar asserções. Uma
mensagem gravada antes da mudança e ainda pendente no outbox é publicada e consumida
normalmente depois dela.

**Acceptance Scenarios**:

1. **Given** uma transferência concluída, **When** o evento é publicado, **Then** o corpo, os
   cabeçalhos, o tipo, a versão e a fila são idênticos aos de antes.
2. **Given** o evento publicado, **When** o consumidor de notificações o processa, **Then**
   pagador e recebedor recebem a notificação e a auditoria, como hoje, uma única vez por evento.
3. **Given** uma transferência desfeita antes da confirmação, **When** se procura o evento,
   **Then** ele não existe no outbox.

---

### User Story 4 - Outros contextos usam só o contrato de Transferências (Priority: P1)

Quem desenvolve um caso de uso de outro contexto (notificações, cobranças, extrato, cartões,
faturas, recebíveis, processamento do dia) usa de Transferências só o contrato público. O que
não é de Transferências e só estava junto dela (o calendário de Brasília, por exemplo) passa a
morar onde a constituição manda. A verificação de arquitetura barra qualquer acesso a tipos
internos do módulo, sem exceção conhecida.

**Why this priority**: é o critério de aceite "nenhuma exceção do ArchUnitNET restante para
este módulo" e o que permite extrair Cartões (#66), Cobranças (#65) e Notificações (#61)
depois.

**Independent Test**: a verificação de arquitetura passa com a lista de exceções vazia. Uma
referência de teste a um tipo interno de Transferências a partir do núcleo antigo faz a
verificação falhar.

**Acceptance Scenarios**:

1. **Given** o núcleo antigo depois da mudança, **When** a verificação de arquitetura roda,
   **Then** ele só usa o contrato público e o ponto de registro de Transferências, e a lista de
   exceções continua vazia.
2. **Given** o módulo Transferências, **When** a verificação roda, **Then** ele não depende de
   nenhum tipo do núcleo antigo nem dos hosts. De outros módulos, usa só contratos públicos.
3. **Given** a emissão e o pagamento de cobrança, **When** feitos com valores e descrições
   válidos e inválidos, **Then** as respostas e os erros são idênticos aos de antes, sem que
   Cobranças use tipos internos de Transferências.

---

### User Story 5 - Dados de Transferências num schema próprio (Priority: P2)

Quem opera o banco encontra a tabela de transferências no schema `transferencias`, com
mapeamento, migrations e histórico de migrations próprios, e com a proteção contra alteração e
exclusão. Não sobra chave estrangeira, join nem navegação entre esse schema e as tabelas de
outros contextos. A migração funciona num banco novo e num banco já populado, sem perder nem
alterar dados.

**Why this priority**: o Princípio VIII exige que o módulo seja dono dos próprios dados, e a
infraestrutura do módulo não pode usar o contexto de dados do núcleo antigo (MOD-03). Entra no
mesmo PR, depois das US1 a US4.

**Independent Test**: aplicar as migrations num banco vazio e num banco populado na versão da
`main`, depois conferir linhas, schemas, restrições e a suíte nos dois casos.

**Acceptance Scenarios**:

1. **Given** um banco vazio, **When** as migrations rodam, **Then** a tabela de transferências
   é criada no schema `transferencias`.
2. **Given** um banco populado na versão da `main`, **When** as migrations rodam, **Then** as
   transferências passam para o schema `transferencias` com todas as linhas, índices e
   restrições internas (chave de idempotência por origem, valor positivo, origem diferente do
   destino, status).
3. **Given** o banco migrado, **When** se inspecionam as restrições, **Then** nenhuma chave
   estrangeira liga o schema `transferencias` a outro schema. As colunas das carteiras de
   origem e de destino continuam com índice.
4. **Given** o banco migrado, **When** se tenta alterar ou apagar uma transferência, **Then** a
   operação é recusada, como hoje.
5. **Given** o banco migrado, **When** se procuram consultas no código e nos scripts, **Then**
   nenhuma consulta fora do módulo, inclusive SQL puro, lê ou escreve a tabela de
   transferências. Os testes e2e não têm SQL sobre essa tabela (research R12). Nenhuma consulta
   junta tabelas de schemas diferentes.
6. **Given** o PR desta spec, **When** a migração de dados estiver pronta, **Then** a issue #67
   recebe um comentário com o que foi migrado neste módulo: schema, tabela e objetos movidos,
   linha de base, histórico de migrations próprio, chaves estrangeiras removidas e o que sobrou
   no contexto de dados do núcleo antigo.

---

### Edge Cases

- Reenvio com a mesma chave depois da migração de uma transferência feita antes dela: devolve
  o comprovante original (a unicidade da chave por origem é preservada com os dados).
- Duas requisições simultâneas com a mesma chave: a segunda espera no bloqueio da origem ou, se
  passar, a unicidade no banco devolve duplicidade e o comprovante existente, como hoje.
- Evento gravado no outbox antes do deploy e ainda não publicado: é publicado e consumido
  normalmente depois dele.
- Consulta de comprovante por quem não é pagador nem recebedor: mesmo erro de hoje (não
  encontrado), sem revelar a existência da transferência.
- Extrato com uma transferência cuja contraparte não aparece em Identidade: o item sai sem
  contraparte, como hoje.
- Limite diário na virada do dia em Brasília: o cálculo do dia continua o mesmo, com o
  calendário fora de Transferências.
- Configuração de limites inválida na inicialização: a aplicação continua recusando subir,
  com a mesma mensagem.
- Banco com histórico de migrations anterior a esta spec: as migrations do núcleo antigo
  (remoção da tabela do seu mapeamento) e as de Transferências rodam numa ordem que funciona em
  banco novo e em banco populado. A linha de base de Transferências nunca recria a tabela.
- Gatilho de imutabilidade compartilhado com outras tabelas do núcleo antigo: tirar a tabela
  de transferências dele não pode desligar a proteção das demais.
- Nomes de tipos que mudam de lugar aparecem no documento OpenAPI, em mensagens ou em
  métricas: o formato externo não pode mudar. A categoria do logger acompanha o namespace novo
  do tipo, como nas specs 018 e 019.
- Um teste existente acessa diretamente entidades, repositórios ou casos de uso de
  Transferências: muda só a referência (namespace, projeto, acesso interno para testes ou o
  schema `transferencias` no SQL de preparação), nunca a asserção.

## Requirements *(mandatory)*

### Functional Requirements

**Módulo Transferências (US1)**

- **FR-001**: Transferência, limites (por operação e diário, com as opções e sua validação),
  consulta por identificador, consulta de destinatário, consulta de limites, erros de
  transferência, métricas e a composição da contraparte do extrato MUST ficar no módulo
  Transferências, no formato da spec 017. Tudo é interno, exceto o contrato público e o ponto
  de registro.
- **FR-002**: API e Worker MUST registrar o módulo pelo ponto único de cada host.
- **FR-003**: As rotas de transferência (realizar, consultar, destinatário, limites e extrato),
  as respostas, os erros (`type` incluído) e o documento OpenAPI MUST permanecer idênticos.
- **FR-004**: O extrato MUST devolver os mesmos itens, na mesma ordem, com os mesmos totais e
  as mesmas contrapartes de hoje, com o razão vindo do contrato de Contas e os dados da
  contraparte do contrato de Identidade.
- **FR-005**: As métricas de transferência MUST manter o nome do medidor, dos instrumentos e
  das dimensões. Os logs de auditoria de recusa por limite e de conclusão MUST manter mensagem
  e campos.

**Idempotência e concorrência (US2)**

- **FR-006**: A transferência MUST continuar movimentando saldo só pelo contrato de Contas
  (bloqueio ordenado, débito e crédito com origem), na unidade de trabalho compartilhada,
  gravando transferência e evento no mesmo commit (RN-01).
- **FR-007**: Dados do pagador e do destinatário MUST continuar vindo dos contratos de
  Identidade e Contas, sem consulta direta a dados de outro módulo (RN-02).
- **FR-008**: A idempotência por pagador e chave MUST continuar garantida pela aplicação
  (antes e depois do bloqueio) e pela unicidade no banco, com o mesmo resultado de hoje para
  reenvio igual, reenvio divergente e chave duplicada simultânea (RN-05).
- **FR-009**: O limite diário MUST continuar calculado dentro da transação, depois do bloqueio
  da origem, com o mesmo dia de Brasília e o mesmo nível de isolamento de hoje.

**Evento (US3)**

- **FR-010**: O evento `transferencia.concluida` MUST manter corpo, cabeçalhos, tipo, versão,
  fila e serialização (RN-03).
- **FR-011**: O evento MUST ser gravado no outbox dentro da mesma transação da transferência,
  por uma abstração técnica de gravação no outbox no Shared Kernel, que o núcleo antigo
  implementa sobre a tabela atual dentro da transação compartilhada. O módulo MUST NOT usar
  tipos nem o contexto de dados do núcleo antigo. A inclusão da abstração no Shared Kernel MUST
  ser justificada no `plan.md` (Princípio VIII).
- **FR-012**: Transferências MUST ser dono do formato da mensagem: o formato V1 (campos, tipo
  e versão) fica no contrato público, e o módulo serializa o evento e o grava no outbox. O
  leitor e o consumidor de notificações (que continuam no núcleo antigo até a #61) MUST ler a
  mensagem usando, de Transferências, só esse contrato. A fila e a topologia continuam na
  infraestrutura de mensageria do núcleo antigo, com os mesmos nomes.

**Contrato público (US4)**

- **FR-013**: O contrato público de Transferências MUST expor só o que outros contextos usam,
  com dados próprios: o identificador tipado da transferência e o formato V1 da mensagem de
  transferência concluída (campos, tipo e versão). Nada mais: nenhum código fora do módulo lê
  transferências (research R6).
- **FR-014**: Nenhum código fora do módulo MUST usar entidades, repositórios, casos de uso,
  contexto de dados ou mapeamento de Transferências. A verificação de arquitetura MUST passar
  com a lista de exceções conhecidas vazia.
- **FR-015**: O módulo Transferências MUST NOT depender do núcleo antigo nem dos hosts. De
  outros módulos, só dos contratos públicos de Identidade e Contas.
- **FR-016**: O calendário de Brasília MUST sair de Transferências para o Shared Kernel, que a
  constituição já define como dono do calendário. Cartões, faturas, cobranças, recebíveis e o
  processamento do dia MUST continuar com o mesmo cálculo de dia.
- **FR-017**: A regra do valor monetário positivo (mínimo R$ 0,01, no máximo 2 casas decimais,
  dentro de `numeric(18,2)`) MUST ir para o Shared Kernel, junto de `Dinheiro`, e ser usada
  por Transferências e Cobranças. A regra de descrição (opcional, sem espaços nas pontas, até
  200 caracteres) MUST ficar em cada contexto: Transferências com a sua e Cobranças com uma
  própria. Campos, limites e mensagens de erro MUST permanecer idênticos, e Cobranças MUST
  NOT usar tipos de Transferências para isso.

**Dados (US5)**

- **FR-018**: A tabela de transferências e sua proteção contra alteração e exclusão MUST
  ficar no schema `transferencias`, com mapeamento, migrations e histórico de migrations
  próprios do módulo (RN-04).
- **FR-019**: A migração MUST funcionar num banco novo e num banco já populado, preservando
  todas as linhas, índices e restrições internas. A primeira migration do módulo MUST
  registrar a tabela existente sem recriá-la.
- **FR-020**: Nenhuma chave estrangeira MUST ligar o schema `transferencias` a outro schema. As
  colunas das carteiras de origem e de destino MUST permanecer com índice.
- **FR-021**: A proteção contra alteração das demais tabelas do núcleo antigo MUST continuar
  valendo depois que a de transferências sair dela.
- **FR-022**: Nenhuma consulta fora do módulo, inclusive SQL puro, MUST tocar a tabela de
  transferências, e nenhuma MUST juntar tabelas de schemas diferentes. O SQL de teste que
  toca a tabela (testes de integração) MUST usar o schema `transferencias`; os testes e2e não
  têm SQL sobre ela (research R12).
- **FR-023**: O PR MUST comentar na issue #67 a migração feita por este módulo: schema, tabela
  e objetos movidos, linha de base, histórico de migrations próprio, chaves estrangeiras
  removidas e o que sobrou no contexto de dados do núcleo antigo.

**Sem mudança de comportamento**

- **FR-024**: Os testes existentes de unidade, integração, arquitetura e e2e MUST continuar
  passando. Mudanças neles se limitam a referências (namespaces, projetos, acesso interno para
  testes e o schema `transferencias` no SQL de preparação), sem alterar asserções de
  comportamento. A exceção, como nas specs 018 e 019, são os testes unitários de unidades
  divididas pela extração.

### Key Entities *(include if feature involves data)*

- **Transferência**: operação concluída entre duas carteiras, com valor, descrição, chave de
  idempotência única por carteira de origem, status e data. Imutável. Guarda só os
  identificadores das carteiras de origem e destino, sem chave estrangeira.
- **Limites de transferência**: limite por operação e limite diário (hoje aplicados à pessoa
  física), vindos da configuração e validados na inicialização.
- **Comprovante**: visão da transferência para pagador e recebedor, com documento do pagador
  ocultado, composta com dados de Identidade.
- **Evento de transferência concluída**: fato publicado pelo outbox, com identificador do
  evento, da transferência, pagador, recebedor, valor e data. Formato inalterado.
- **Contrato público de Transferências**: identificador da transferência e formato V1 da
  mensagem de transferência concluída, no mínimo.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos testes que passavam antes continuam passando, sem alteração de
  asserções de comportamento, incluindo todos os testes de concorrência e idempotência de
  transferência.
- **SC-002**: O contrato HTTP publicado (documento OpenAPI normalizado, como nas specs 018 e
  019), os eventos e as métricas têm diferença zero em relação à `main` anterior à mudança.
- **SC-003**: A verificação de fronteiras passa com zero exceções conhecidas e zero referências
  do núcleo antigo ou dos hosts a tipos internos de Transferências.
- **SC-004**: Zero chaves estrangeiras ou consultas atravessando o schema `transferencias`.
- **SC-005**: Em 100% das falhas simuladas no meio de uma transferência, nenhum dado parcial
  fica no banco (transferência sem lançamento, lançamento sem transferência, evento sem
  transferência ou saldo alterado).
- **SC-006**: A migração roda sem erro num banco vazio e num banco populado, preservando 100%
  das transferências e a idempotência das já existentes.
- **SC-007**: A issue #67 tem o registro da migração deste módulo quando o PR é aberto.

## Assumptions

- O formato do módulo, o registro nos hosts e as regras de fronteira são os da spec 017 com os
  ajustes das specs 018 e 019: `Modulos/Transferencias`, um assembly interno e outro de
  contratos, `RegistroModulos` em cada host.
- A unidade de trabalho genérica e a transação compartilhada entre contextos de dados são as da
  spec 018. Transferências usa as mesmas.
- As tabelas do outbox e de eventos processados continuam no núcleo antigo (separá-las ficou
  fora de escopo desde a spec 019). O módulo grava nelas pela abstração do Shared Kernel
  (FR-011), que Cartões e Cobranças poderão reutilizar.
- O consumidor da notificação e a auditoria de transferência são de Notificações e continuam no
  núcleo antigo até a #61. Só passam a usar o contrato público de Transferências.
- A contraparte do extrato continua sendo composta por Transferências sobre o razão de Contas
  (spec 019, research R8), agora dentro do módulo.
- As rotas de `/transferencias` (realizar, consultar, destinatário, limites e extrato) passam a
  ser mapeadas pelo módulo, como `/carteiras/minha` em Contas (spec 019, research R10). Os
  caminhos não mudam.
- A proteção contra alteração da tabela de transferências passa a ser do módulo, no schema
  `transferencias`, como fez Contas com os lançamentos.
- A chave estrangeira das transferências para carteiras já foi removida na spec 019. Esta spec
  não remove nenhuma outra, só confirma que não sobra nenhuma.
- As permissões de transferência continuam no contrato de Identidade.
- O título do erro `idempotencia-divergente` vai para o Shared Kernel, ao lado do código, porque
  Transferências e Cobranças o usam (research R7).
- Fora de escopo: extrair Cartões, Cobranças ou Notificações; mudar regras de transferência,
  limites, idempotência ou extrato; separar as tabelas do outbox e de eventos processados;
  novos eventos; extrair serviços.
