# Feature Specification: Módulo Cartões

**Feature Branch**: `021-modulo-cartoes`

**Created**: 2026-11-29

**Status**: Implemented

**Input**: Issue #66, "Monólito modular: módulo Cartões". O objetivo é extrair o contexto
Cartões (cartões, bandeiras, autorizações, compras, faturas, lançamentos de fatura, pagamento
de fatura e a parte de cartões do processamento diário) do núcleo antigo para o módulo
`Modulos/Cartoes`, no formato da spec 017. Faz parte da #58 e é o quarto da ordem de extrações
(comentário de 2026-11-27), depois de Identidade (spec 018), Contas (spec 019) e Transferências
(spec 020), e antes de Cobranças (#65).

## Contexto

Como Cartões é extraído antes de Cobranças, Cobranças e Recebíveis continuam no núcleo antigo
durante esta spec. O núcleo antigo pode usar o contrato público de Cartões. O contrário não:
Cartões não pode depender de nenhum tipo do núcleo antigo (MOD-03, lista de exceções vazia, sem
emenda na constituição).

Hoje Cartões depende do núcleo antigo, ou é usado por ele, nestes pontos, que esta spec precisa
resolver:

- a autorização e a compra recebem a cobrança inteira e guardam o identificador tipado da
  cobrança, que é do núcleo antigo. O comentário de 2026-11-27 na #58 já decidiu: a autorização
  passa a usar uma referência própria de Cartões, o que quebra o ciclo Cartões ↔ Cobranças;
- o pagamento de cobrança com cartão é uma única regra de domínio que mexe ao mesmo tempo na
  cobrança, no cartão, na fatura, na autorização, na compra e no recebível. Ele usa os
  repositórios de cartões e faturas e o serviço de dados do cartão (número e CVV derivados);
- a recusa da bandeira grava uma autorização recusada, inclusive quando os dados informados não
  são de nenhum cartão do pagador;
- a idempotência do pagamento de cobrança é consultada sobre autorizações e cobranças juntas;
- a cobrança guarda o código da bandeira com chave estrangeira para a tabela de bandeiras, e o
  detalhe da cobrança mostra o nome da bandeira;
- o processamento diário lança compras e libera faturas (Cartões) e liquida recebíveis
  (Cobranças, com crédito pelo contrato de Contas) numa só rotina, com um só registro de
  conclusão e as métricas `Bank.Processamento`;
- as métricas `Bank.Cartoes` reúnem instrumentos de cartões, faturas, cobranças e recebíveis;
- a unidade de trabalho do núcleo antigo traduz violações de índices de cartões, faturas e
  autorizações em resultados de gravação próprios (chave duplicada, cartão do usuário
  duplicado, número de cartão duplicado);
- as tabelas de Cartões ficam no contexto de dados do núcleo antigo, com chaves estrangeiras
  para cobranças e entre si, e com a proteção contra alteração de autorizações, compras e
  lançamentos de fatura num gatilho do núcleo antigo;
- as opções de cartões, a chave de derivação dos dados do cartão, os endpoints e o registro do
  processamento diário ficam no núcleo antigo e nos hosts.

As regras RN-01 a RN-05 da issue se traduzem assim: o pagamento de fatura já debita pelo
contrato de Contas na mesma transação (spec 019) e só precisa ir para o módulo (RN-01); o
processamento diário é separado por dono (RN-02); Cobranças passa a autorizar e registrar a
compra pelo contrato de Cartões (RN-03); os dados vão para o schema `cartoes` sem chave
estrangeira para outros schemas (RN-04); nada muda para quem usa o banco (RN-05). A regra RN-02
da issue cita "fechamento, vencimento e juros": hoje o fechamento e a liberação da fatura são
do processamento diário, e o vencimento e os juros são calculados na consulta e no pagamento da
fatura, que já são de Cartões.

Quem usa o Bank (clientes PF e PJ) não percebe nenhuma diferença. Os "usuários" desta spec são
as pessoas que desenvolvem, revisam e operam o backend.

## Clarifications

### Session 2026-11-29

- Q: Como separar o processamento diário entre Cartões e Recebíveis? → A: Em rotinas
  independentes. Cartões ganha a própria rotina no Worker (lançar compras e liberar faturas) e
  o núcleo antigo fica só com a liquidação de recebíveis. Nomes de medidor, instrumentos e
  etapas ficam iguais; o registro único de conclusão vira um por rotina. Nenhum contrato de
  processamento nem evento novo entre elas.
- Q: Quem é dono da chave de idempotência do pagamento de cobrança com cartão? → A: Cartões,
  como hoje. A chave fica na autorização aprovada (única por pagador e chave). O contrato de
  Cartões expõe o pagamento aprovado por pagador e chave, e o módulo traduz a violação desse
  índice em chave duplicada. Cobranças não ganha coluna nem tabela nova, e nenhum dado é
  copiado.
- Q: Quem emite a métrica de decisões da bandeira e os logs de cobrança paga ou recusada? → A:
  O contador `bank.cobrancas.autorizacoes` (por resultado e bandeira) é emitido por Cartões, no
  momento da decisão. Os logs "cobrança paga com o cartão" e "pagamento recusado pela bandeira"
  continuam no pagamento de cobrança (núcleo antigo). Nomes, mensagens e campos não mudam.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cartões como módulo, sem mudança de comportamento (Priority: P1)

Quem desenvolve encontra cartões, bandeiras, dados derivados do cartão, autorizações, compras,
faturas, lançamentos de fatura, consulta e pagamento de fatura, erros, opções e métricas de
cartões no módulo Cartões. Tudo do módulo é interno, exceto o contrato público e o ponto de
registro. API e Worker registram o módulo por uma linha em cada host. Para quem usa o banco,
solicitar cartão, ver o cartão e seus dados, listar e consultar faturas e pagar fatura
funcionam exatamente como antes.

**Why this priority**: é o objetivo da issue e o quarto módulo real da #58.

**Independent Test**: rodar toda a suíte existente (unidade, integração, arquitetura e e2e)
sem alterar asserções de comportamento e comparar o documento OpenAPI com o da `main`.

**Acceptance Scenarios**:

1. **Given** o módulo extraído, **When** uma pessoa solicita o cartão, consulta o cartão, exibe
   os dados completos, lista as faturas, consulta uma fatura e a paga, **Then** as respostas,
   os códigos HTTP e os erros (`type` incluído) são idênticos aos de antes.
2. **Given** uma fatura vencida, **When** consultada e paga, **Then** os juros do dia, o valor
   a pagar, o débito na carteira e a liberação do limite são os mesmos de antes.
3. **Given** um reenvio do pagamento de fatura com a mesma chave (mesma competência ou outra),
   **When** processado, **Then** o resultado é o mesmo de hoje (fatura paga ou erro de
   idempotência divergente), sem novo débito.
4. **Given** o pagamento de fatura com saldo insuficiente ou uma falha depois do débito,
   **When** a unidade de trabalho é desfeita, **Then** não fica débito, lançamento, mudança de
   fatura nem de limite (RN-01).
5. **Given** o contrato HTTP publicado (documento OpenAPI normalizado), **When** comparado com
   o da `main` antes da mudança, **Then** não há diferença.

---

### User Story 2 - Cobranças autoriza e registra a compra pelo contrato de Cartões (Priority: P1)

Quem paga uma cobrança com o cartão One Bank tem a mesma experiência de hoje: mesma validação
dos dados do cartão, mesma decisão da bandeira (dados do cartão, fatura vencida, limite), mesma
compra na fatura do ciclo, mesmo recebível para o lojista, mesmo evento `cobranca.paga` e mesma
idempotência. Por dentro, o pagamento de cobrança (que continua no núcleo antigo até a #65)
usa só o contrato público de Cartões para validar os dados do cartão, autorizar e registrar a
compra ou a recusa, na mesma unidade de trabalho da cobrança (RN-03).

**Why this priority**: é a regra RN-03 e o que quebra o ciclo Cartões ↔ Cobranças, condição
para extrair Cobranças (#65) depois.

**Independent Test**: os testes de pagamento de cobrança (aprovação, cada motivo de recusa,
validação, idempotência, concorrência, atomicidade e evento) passam sem mudar asserções.

**Acceptance Scenarios**:

1. **Given** uma cobrança pendente e dados do cartão do pagador válidos, com limite e sem
   fatura vencida, **When** paga, **Then** a cobrança fica paga, o limite é consumido, a
   autorização aprovada e a compra ficam registradas na fatura do ciclo, o recebível é criado
   e o evento `cobranca.paga` é gravado, tudo num único commit, com a mesma resposta de hoje.
2. **Given** dados que não são do cartão do pagador, uma fatura vencida ou limite insuficiente,
   **When** a cobrança é paga, **Then** a recusa tem o mesmo erro, a mesma autorização recusada
   (bandeira do número informado e 4 últimos dígitos) e o mesmo registro na cobrança de hoje.
3. **Given** campos inválidos (chave, identificador, titular, número, validade, cartão vencido,
   CVV), **When** enviados, **Then** os erros são os mesmos, acumulados nos mesmos campos.
4. **Given** um reenvio com a mesma chave, igual ou divergente, ou duas requisições simultâneas
   com a mesma chave, **When** processados, **Then** o resultado é o mesmo de hoje, sem segundo
   consumo de limite nem segunda compra.
5. **Given** uma falha depois do consumo do limite e antes da confirmação, **When** a unidade
   de trabalho é desfeita, **Then** não fica cobrança paga, autorização, compra, limite
   consumido, recebível nem evento.
6. **Given** o detalhe de uma cobrança paga, **When** consultado, **Then** a bandeira (código e
   nome), os últimos dígitos e o código de autorização são os mesmos de antes.

---

### User Story 3 - Processamento diário separado por dono (Priority: P1)

Quem opera o banco continua vendo, em cada dia útil de Brasília, as compras de dias anteriores
lançadas nas faturas, as faturas fechadas liberadas e os recebíveis devidos liquidados, sem
duplicar nada ao repetir, atrasar ou rodar em várias instâncias. A parte de Cartões (lançar
compras e liberar faturas) é do módulo Cartões, e a parte de Recebíveis (liquidar com crédito
pelo contrato de Contas) fica no núcleo antigo até a #65 (RN-02).

**Why this priority**: é a regra RN-02 e uma tarefa explícita da issue. Sem ela, o módulo
dependeria do núcleo antigo ou o núcleo antigo leria as tabelas do módulo.

**Independent Test**: os testes do processamento diário (dia útil e não útil, lançamento,
liberação, liquidação, idempotência, falha isolada por item, métricas) passam sem mudar
asserções de comportamento.

**Acceptance Scenarios**:

1. **Given** um dia útil com compras de dias anteriores, faturas fechadas e recebíveis devidos,
   **When** o processamento roda, **Then** as compras são lançadas, as faturas liberadas e os
   recebíveis liquidados como hoje.
2. **Given** um dia não útil, **When** o processamento roda, **Then** nada é feito, como hoje.
3. **Given** duas instâncias rodando ao mesmo tempo ou uma rodada repetida, **When**
   processam, **Then** nenhuma compra é lançada duas vezes, nenhuma fatura é liberada duas
   vezes e nenhum recebível é creditado duas vezes.
4. **Given** uma falha num cartão ou num recebível, **When** a rodada continua, **Then** os
   demais itens são processados e o item com falha é tentado na próxima rodada, como hoje.
5. **Given** as métricas do processamento, **When** uma rodada termina, **Then** os nomes do
   medidor, dos instrumentos e das dimensões (etapas `lancamento` e `liquidacao`) são os mesmos
   de antes. Cada rotina registra a própria conclusão.
6. **Given** a rotina de Cartões e a de recebíveis, **When** uma falha ou atrasa, **Then** a
   outra roda normalmente, sem depender dela.

---

### User Story 4 - Outros contextos usam só o contrato de Cartões (Priority: P1)

Quem desenvolve um caso de uso de outro contexto (cobranças, recebíveis, notificações) usa de
Cartões só o contrato público. A verificação de arquitetura barra qualquer acesso a tipos
internos do módulo, sem exceção conhecida.

**Why this priority**: é o critério de aceite "nenhum outro módulo acessa cartões ou faturas
sem passar pelo contrato".

**Independent Test**: a verificação de arquitetura passa com a lista de exceções vazia. Uma
referência de teste a um tipo interno de Cartões a partir do núcleo antigo faz a verificação
falhar.

**Acceptance Scenarios**:

1. **Given** o núcleo antigo depois da mudança, **When** a verificação de arquitetura roda,
   **Then** ele só usa o contrato público e o ponto de registro de Cartões, e a lista de
   exceções continua vazia.
2. **Given** o módulo Cartões, **When** a verificação roda, **Then** ele não depende de nenhum
   tipo do núcleo antigo nem dos hosts. De outros módulos, usa só contratos públicos.
3. **Given** emissão, cancelamento, pagamento, consulta e antecipação de cobranças e
   recebíveis, **When** feitos, **Then** as respostas, os erros e as métricas são idênticos
   aos de antes, sem que o núcleo antigo use tipos internos de Cartões.

---

### User Story 5 - Dados de Cartões num schema próprio (Priority: P2)

Quem opera o banco encontra as tabelas de cartões, bandeiras, autorizações, compras, faturas e
lançamentos de fatura no schema `cartoes`, com mapeamento, migrations e histórico de
migrations próprios, e com a proteção contra alteração e exclusão das autorizações, compras e
lançamentos de fatura. Não sobra chave estrangeira, join nem navegação entre esse schema e as
tabelas de outros contextos. A migração funciona num banco novo e num banco já populado, sem
perder nem alterar dados.

**Why this priority**: o Princípio VIII exige que o módulo seja dono dos próprios dados, e a
infraestrutura do módulo não pode usar o contexto de dados do núcleo antigo (MOD-03). Entra no
mesmo PR, depois das US1 a US4.

**Independent Test**: aplicar as migrations num banco vazio e num banco populado na versão da
`main`, depois conferir linhas, schemas, restrições e a suíte nos dois casos.

**Acceptance Scenarios**:

1. **Given** um banco vazio, **When** as migrations rodam, **Then** as tabelas de Cartões são
   criadas no schema `cartoes`, com as bandeiras Visa e Mastercard.
2. **Given** um banco populado na versão da `main`, **When** as migrations rodam, **Then** as
   tabelas passam para o schema `cartoes` com todas as linhas, índices e restrições internas
   (um cartão por usuário, impressão digital única, chaves de idempotência, valores positivos,
   status e competências).
3. **Given** o banco migrado, **When** se inspecionam as restrições, **Then** nenhuma chave
   estrangeira liga o schema `cartoes` a outro schema (inclusive cobranças → bandeiras,
   autorizações → cobranças e compras → cobranças). As colunas que guardam identificadores de
   outros contextos continuam com índice.
4. **Given** o banco migrado, **When** se tenta alterar ou apagar uma autorização, uma compra
   ou um lançamento de fatura, **Then** a operação é recusada, como hoje.
5. **Given** o banco migrado, **When** se procuram consultas no código e nos scripts, **Then**
   nenhuma consulta fora do módulo, inclusive SQL puro, lê ou escreve tabelas do schema
   `cartoes`, e nenhuma consulta junta tabelas de schemas diferentes.
6. **Given** o PR desta spec, **When** a migração de dados estiver pronta, **Then** a issue #67
   recebe um comentário com o que foi migrado neste módulo: schema, tabelas e objetos movidos,
   linha de base, histórico de migrations próprio, chaves estrangeiras removidas e o que sobrou
   no contexto de dados do núcleo antigo.

---

### Edge Cases

- Recusa por dados que não são do cartão do pagador (ou pagador sem cartão): a autorização
  recusada continua sendo gravada sem cartão, com a bandeira deduzida do número informado (ou
  sem bandeira) e os 4 últimos dígitos.
- Compra autorizada no instante da virada do ciclo, com a fatura do dia já liberada por outra
  instância: a compra vai para o primeiro dia do ciclo seguinte, como hoje.
- Pagamento de cobrança e pagamento de fatura simultâneos no mesmo cartão: a ordem de bloqueio
  de hoje (cobrança → cartão; cartão → carteira) é mantida, sem deadlock.
- Processamento diário e pagamento de cobrança simultâneos no mesmo cartão: o bloqueio do
  cartão continua serializando o lançamento e a nova compra.
- Reenvio de pagamento de cobrança feito antes da migração: a idempotência continua achando o
  pagamento original depois dela.
- Cobranças pagas antes da migração, com código de bandeira: o detalhe continua mostrando o
  nome da bandeira, sem chave estrangeira para a tabela de bandeiras.
- Troca da chave de derivação dos dados do cartão: a recuperação continua falhando do mesmo
  jeito (impressão digital não confere).
- Configuração de cartões inválida (limite, dia de vencimento, juros, chave): a aplicação
  continua recusando subir, com a mesma mensagem.
- Banco com histórico de migrations anterior a esta spec: as migrations do núcleo antigo e as
  de Cartões rodam numa ordem que funciona em banco novo e em banco populado. A linha de base
  de Cartões nunca recria as tabelas.
- Dia com só compras a lançar ou só recebíveis devidos: só a rotina com trabalho registra
  execução nas métricas, como hoje acontece com rodadas sem trabalho.
- Gatilho de imutabilidade compartilhado: tirar as tabelas de Cartões do gatilho do núcleo
  antigo não pode desligar a proteção das demais tabelas.
- Nomes de tipos que mudam de lugar aparecem no documento OpenAPI, em mensagens, em logs de
  auditoria ou em métricas: o formato externo não pode mudar. A categoria do logger acompanha
  o namespace novo do tipo, como nas specs 018 a 020.
- Um teste existente acessa diretamente entidades, repositórios ou casos de uso de Cartões:
  muda só a referência (namespace, projeto, acesso interno para testes ou o schema `cartoes`
  no SQL de preparação), nunca a asserção.

## Requirements *(mandatory)*

### Functional Requirements

**Módulo Cartões (US1)**

- **FR-001**: Cartões, bandeiras, dados derivados do cartão (número, validade e CVV, com a
  chave de derivação), autorizações, compras, faturas, lançamentos de fatura, consulta e
  pagamento de fatura, juros de atraso, erros, opções e métricas de cartões e faturas MUST
  ficar no módulo Cartões, no formato da spec 017. Tudo é interno, exceto o contrato público e
  o ponto de registro.
- **FR-002**: API e Worker MUST registrar o módulo pelo ponto único de cada host.
- **FR-003**: As rotas de cartões (`/api/v1/cartoes`) e de faturas, as respostas, os erros
  (`type` incluído) e o documento OpenAPI MUST permanecer idênticos (RN-05).
- **FR-004**: O pagamento de fatura MUST continuar debitando pelo contrato de Contas, na
  unidade de trabalho compartilhada, com a mesma ordem de bloqueio (cartão, depois carteira),
  os mesmos juros, a mesma idempotência e a mesma liberação de limite (RN-01).
- **FR-005**: As métricas de cartões e faturas MUST manter o nome do medidor, dos instrumentos
  e das dimensões. Isso inclui o contador de decisões da bandeira (`bank.cobrancas.autorizacoes`,
  por resultado e bandeira), que passa a ser emitido por Cartões no momento da decisão. Na corrida
  de duas requisições com a mesma chave, a perdedora passa a contar a decisão que a bandeira tomou antes de o índice
  desfazer a gravação (research R11). Os logs
  de auditoria de Cartões (cartão emitido, fatura paga) MUST manter mensagem e campos.

**Contrato com Cobranças (US2)**

- **FR-006**: O contrato público de Cartões MUST expor uma operação que, dado o pagador, os
  dados informados do cartão, o valor, a descrição, o nome do estabelecimento, a referência da
  cobrança e a chave de idempotência, decide pela bandeira (dados do cartão, fatura vencida,
  limite, nesta ordem) e registra, na unidade de trabalho compartilhada, a autorização aprovada
  com o consumo do limite e a compra na fatura do ciclo, ou a autorização recusada. O resultado
  traz o que a cobrança, o recebível e o evento precisam (resultado, motivo da recusa, bandeira,
  4 últimos dígitos, código de autorização e dia da compra) (RN-03).
- **FR-007**: A validação dos dados do cartão (titular, número, validade, cartão vencido no dia
  de Brasília e CVV) MUST ser de Cartões e estar disponível pelo contrato, com os mesmos
  campos e mensagens, para que o pagamento de cobrança continue acumulando todos os erros de
  campo numa única resposta.
- **FR-008**: A autorização e a compra MUST guardar a cobrança só como uma referência própria
  de Cartões (o identificador, sem tipo do núcleo antigo e sem chave estrangeira). Cartões MUST
  NOT receber nem conhecer a entidade cobrança.
- **FR-009**: A idempotência do pagamento de cobrança MUST manter o resultado de hoje para
  reenvio igual, reenvio divergente e chave duplicada simultânea, sem consulta que junte
  tabelas de Cartões e de Cobranças. A chave MUST continuar sendo de Cartões, na autorização
  aprovada (única por pagador e chave): o contrato expõe o pagamento aprovado por pagador e
  chave (referência da cobrança, valor, bandeira, 4 últimos dígitos, código de autorização,
  estabelecimento e data), e a chave duplicada no commit é reconhecida pelo módulo. Cobranças
  MUST NOT guardar cópia dessa chave.
- **FR-010**: O detalhe da cobrança MUST continuar mostrando código e nome da bandeira, com o
  nome vindo do contrato de Cartões, sem chave estrangeira entre cobranças e bandeiras.
- **FR-011**: O pagamento de cobrança MUST manter a ordem de bloqueio (cobrança, depois
  cartão), a gravação atômica de cobrança, autorização, compra, limite, recebível e evento, e
  nenhum saldo alterado.

**Processamento diário (US3)**

- **FR-012**: O lançamento de compras de dias anteriores e a liberação de faturas fechadas MUST
  ser feitos pelo módulo Cartões, com o cartão bloqueado e uma transação por cartão, só em dia
  útil de Brasília. A liquidação de recebíveis MUST continuar no núcleo antigo, com crédito
  pelo contrato de Contas e uma transação por recebível (RN-02).
- **FR-013**: Repetir, atrasar ou rodar o processamento em várias instâncias MUST NOT duplicar
  lançamento, liberação ou liquidação. Uma falha num item MUST NOT impedir os demais.
- **FR-014**: As métricas do processamento (medidor `Bank.Processamento`, instrumentos e etapas)
  e o rastreamento MUST manter os nomes de hoje: Cartões emite as de lançamento e liberação, o
  núcleo antigo as de liquidação, e cada rotina registra a própria execução e duração.
- **FR-014a**: As duas partes MUST rodar como rotinas independentes no Worker, cada uma
  registrada pelo seu dono, com o mesmo agendamento de hoje (na partida, à 00:00 de Brasília e
  a cada intervalo). O registro único de conclusão MUST ser substituído por um registro por
  rotina, com os mesmos campos da sua parte. Nenhuma rotina chama a outra nem publica evento
  para ela. A base de agendamento (laço, escopo, captura de falha e espera até a 00:00 de
  Brasília) fica no Shared Kernel, como `RotinaDiariaHospedada` (research R10).

**Contrato público e fronteiras (US4)**

- **FR-015**: O contrato público de Cartões MUST expor só o que outros contextos usam, com
  dados próprios: a operação de autorização e registro de compra (FR-006), a validação dos
  dados do cartão (FR-007), o pagamento aprovado por pagador e chave (FR-009) e a consulta da
  bandeira por código (FR-010). O contrato também tem os tipos de apoio dessas operações
  (`ReferenciaCobranca`, `DadosCartaoInformados`, `MotivoRecusa`, `ErrosCartoes`, `RestricoesCartoes`) e o formato HTTP
  `BandeiraResposta`, compartilhado com as rotas de Cobranças. A conferência dos dados informados vem no pagamento
  aprovado por chave (research R2, R6, R14). Nada mais: o processamento diário não passa pelo contrato (FR-014a).
- **FR-016**: Nenhum código fora do módulo MUST usar entidades, repositórios, casos de uso,
  contexto de dados ou mapeamento de Cartões. A verificação de arquitetura MUST passar com a
  lista de exceções conhecidas vazia.
- **FR-017**: O módulo Cartões MUST NOT depender do núcleo antigo nem dos hosts. De outros
  módulos, só dos contratos públicos de Identidade e Contas.
- **FR-018**: As métricas de cobranças e recebíveis que hoje estão junto das de cartões (no
  medidor `Bank.Cartoes`: cobranças emitidas, cobranças canceladas e recebíveis antecipados)
  MUST continuar com os mesmos nomes de medidor, instrumentos e dimensões, emitidas pelo núcleo
  antigo. Os logs de cobrança paga com o cartão e de pagamento recusado pela bandeira MUST
  continuar no pagamento de cobrança, com a mesma mensagem e os mesmos campos.
- **FR-019**: Os resultados de gravação ligados a índices de Cartões (chave duplicada de
  autorização e de pagamento de fatura, cartão do usuário duplicado, número de cartão
  duplicado) MUST manter o comportamento de hoje, sem que o núcleo antigo conheça nomes de
  restrições do schema `cartoes`.

**Dados (US5)**

- **FR-020**: As tabelas de cartões, bandeiras, autorizações, compras, faturas e lançamentos de
  fatura, e a proteção contra alteração e exclusão de autorizações, compras e lançamentos de
  fatura, MUST ficar no schema `cartoes`, com mapeamento, migrations e histórico de migrations
  próprios do módulo (RN-04).
- **FR-021**: A migração MUST funcionar num banco novo e num banco já populado, preservando
  todas as linhas, índices e restrições internas. A primeira migration do módulo MUST registrar
  as tabelas existentes sem recriá-las.
- **FR-022**: Nenhuma chave estrangeira MUST ligar o schema `cartoes` a outro schema; as de
  autorizações e compras para cobranças e a de cobranças para bandeiras MUST ser removidas. As
  colunas que guardam identificadores de outros contextos (usuário, cobrança) MUST permanecer
  com índice. As chaves estrangeiras internas ao schema `cartoes` MAY permanecer.
- **FR-023**: A proteção contra alteração das demais tabelas do núcleo antigo MUST continuar
  valendo depois que as de Cartões saírem dela. Depois desta spec, nenhuma tabela do núcleo antigo continua protegida:
  a função `public.impedir_alteracao_de_registro_imutavel()` fica sem trigger, porque os `Down` das migrations antigas
  dependem dela, e os triggers de Transferências e de Contas usam as funções dos próprios schemas (research R16).
- **FR-024**: Nenhuma consulta fora do módulo, inclusive SQL puro, MUST tocar tabelas do schema
  `cartoes`, e nenhuma MUST juntar tabelas de schemas diferentes. O SQL de teste que toca essas
  tabelas MUST usar o schema `cartoes`.
- **FR-025**: O PR MUST comentar na issue #67 a migração feita por este módulo: schema, tabelas
  e objetos movidos, linha de base, histórico de migrations próprio, chaves estrangeiras
  removidas e o que sobrou no contexto de dados do núcleo antigo.

**Sem mudança de comportamento**

- **FR-026**: Os testes existentes de unidade, integração, arquitetura e e2e MUST continuar
  passando. Mudanças neles se limitam a referências (namespaces, projetos, acesso interno para
  testes e o schema `cartoes` no SQL de preparação), sem alterar asserções de comportamento. A
  exceção, como nas specs 018 a 020, são os testes unitários de unidades divididas pela
  extração (pagamento de cobrança e processamento diário).

### Key Entities *(include if feature involves data)*

- **Cartão**: cartão de crédito One Bank de um usuário (um por usuário), com bandeira, limite
  total e disponível, validade e impressão digital do número. Número e CVV nunca são gravados.
  Guarda só o identificador do usuário, sem chave estrangeira.
- **Bandeira**: catálogo (Visa, Mastercard) com código de 3 dígitos e nome.
- **Autorização**: decisão imutável da bandeira sobre uma tentativa de pagamento, aprovada ou
  recusada (com motivo), com bandeira, 4 últimos dígitos, valor, código de autorização, chave
  de idempotência e a referência da cobrança, sem chave estrangeira para ela.
- **Compra**: compra aprovada e imutável, ligada à fatura do ciclo, com estabelecimento,
  descrição, valor, dia da compra e a referência da cobrança.
- **Fatura**: ciclo mensal do cartão (competência, fechamento, vencimento), com total,
  liberação, pagamento, juros de atraso e chave de idempotência do pagamento.
- **Lançamento de fatura**: compra lançada na fatura pelo processamento diário. Imutável.
- **Contrato público de Cartões**: autorização e registro de compra, validação dos dados do
  cartão, pagamento aprovado por pagador e chave, e consulta da bandeira.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos testes que passavam antes continuam passando, sem alteração de
  asserções de comportamento, incluindo os de concorrência, idempotência e atomicidade de
  pagamento de cobrança, pagamento de fatura e processamento diário.
- **SC-002**: O contrato HTTP publicado (documento OpenAPI normalizado, como nas specs 018 a
  020), o evento `cobranca.paga` e as métricas têm diferença zero em relação à `main` anterior
  à mudança. Nas métricas, a diferença zero vale para nomes de medidor, instrumentos e tags; as contagens de
  `bank.processamento.execucoes` e `bank.processamento.duracao` (um registro por rotina) e do contador de autorizações
  na corrida de chave duplicada mudam como descrito no research R11.
- **SC-003**: A verificação de fronteiras passa com zero exceções conhecidas e zero referências
  do núcleo antigo ou dos hosts a tipos internos de Cartões.
- **SC-004**: Zero chaves estrangeiras ou consultas atravessando o schema `cartoes`.
- **SC-005**: Em 100% das falhas simuladas no meio de um pagamento de cobrança ou de fatura,
  nenhum dado parcial fica no banco (limite consumido sem compra, compra sem cobrança paga,
  débito sem fatura paga, evento sem pagamento).
- **SC-006**: A migração roda sem erro num banco vazio e num banco populado, preservando 100%
  dos cartões, autorizações, compras, faturas e lançamentos, e a idempotência dos pagamentos
  já feitos.
- **SC-007**: A issue #67 tem o registro da migração deste módulo quando o PR é aberto.

## Assumptions

- O formato do módulo, o registro nos hosts e as regras de fronteira são os da spec 017 com os
  ajustes das specs 018 a 020: `Modulos/Cartoes`, um assembly interno e outro de contratos,
  `RegistroModulos` em cada host.
- A unidade de trabalho genérica e a transação compartilhada entre contextos de dados são as da
  spec 018. Cartões usa as mesmas.
- Cobranças e Recebíveis continuam no núcleo antigo até a #65. O pagamento de cobrança, a
  criação do recebível e o evento `cobranca.paga` continuam lá, agora chamando o contrato de
  Cartões. A geração do recebível por evento (RN-03 da #65) fica para a #65.
- A referência da cobrança guardada por Cartões é o mesmo valor do identificador da cobrança,
  sem tipo do núcleo antigo; quando Cobranças virar módulo (#65), o tipo vem do contrato dela.
- O autorizador continua simulado. A API externa de bandeira (#68) e o parcelamento (#69) virão
  depois e devem respeitar estas fronteiras: a decisão da bandeira e o registro da compra são de
  Cartões.
- O catálogo de bandeiras é de Cartões. Cobranças guarda só o código da bandeira, como já faz.
- A chave de derivação dos dados do cartão e as opções de cartões passam a ser do módulo, com
  as mesmas seções de configuração e a mesma validação na inicialização.
- O lançamento de pagamento de fatura em Contas já usa origem genérica (`tipo_origem` +
  `origem_id`, spec 019). Esta spec não muda Contas.
- As permissões de cartões, faturas e cobranças continuam no contrato de Identidade.
- Fora de escopo: extrair Cobranças, Recebíveis ou Notificações; mudar regras de limite,
  fatura, juros, bandeira ou processamento; separar as tabelas do outbox e de eventos
  processados; novos eventos; API externa de bandeira; parcelamento; extrair serviços.
