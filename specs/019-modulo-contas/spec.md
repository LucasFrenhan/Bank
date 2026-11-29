# Feature Specification: Módulo Contas

**Feature Branch**: `019-modulo-contas`

**Created**: 2026-11-28

**Status**: Implemented

**Input**: Issue #63, "Monólito modular: módulo Contas". O objetivo é extrair o contexto Contas
(carteiras, lançamentos, bancos, contas externas e extrato) do núcleo antigo para o módulo
`Modulos/Contas`, no formato da spec 017. Contas é o módulo central do dinheiro: todo débito e
crédito passa por ele. Faz parte da #58 e é o segundo da ordem de extrações (comentário de
2026-11-27), depois de Identidade (spec 018, PR #77).

## Contexto

A spec 018 deixou prontos o primeiro módulo (Identidade), a unidade de trabalho genérica com
transação compartilhada entre contextos de dados e o padrão de migração por módulo (schema
próprio, linha de base, remoção das chaves estrangeiras que atravessam schemas).

Hoje Contas depende do núcleo antigo em três pontos que esta spec precisa quebrar (#58):

- o lançamento guarda os identificadores tipados de transferência, fatura e recebível, com
  chave estrangeira para as três tabelas;
- o erro de saldo insuficiente é de Transferências;
- os outros contextos movimentam saldo direto na entidade carteira e criam os lançamentos
  eles mesmos. Fazem isso a transferência, o pagamento de fatura, a antecipação e a
  liquidação de recebíveis e o cadastro, que cria a carteira com o lançamento de abertura.

A lista de exceções conhecidas continua vazia e a constituição não será emendada. Por isso,
todas as dependências de Contas no núcleo antigo precisam ser eliminadas neste PR. O
contrário continua permitido: o núcleo antigo passa a usar o contrato público de Contas, e
Contas pode usar o contrato público de Identidade.

As operações que movimentam saldo continuam atômicas. Quem chama o contrato de Contas o faz
de forma síncrona, dentro da mesma unidade de trabalho (constituição, Princípio IV), sem saga
nem compensação.

Quem usa o Bank (clientes PF e PJ) não percebe nenhuma diferença. Os "usuários" desta spec
são as pessoas que desenvolvem, revisam e operam o backend.

## Clarifications

### Session 2026-11-28

- Q: As quatro fases da origem do lançamento entram todas neste PR ou a contração fica para
  um PR posterior? → A: Todas neste PR, como migrations e commits sucessivos, cada fase com
  teste de migração. As fases intermediárias de código existem no histórico de commits.
- Q: Uma movimentação repetida para a mesma origem devolve sucesso sem efeito ou avisa
  duplicidade? → A: Avisa duplicidade. Nada é gravado, a unidade de trabalho devolve
  duplicidade com a restrição violada e quem chama trata ou falha, como hoje.
- Q: O tipo da origem fica numa coluna própria ou é deduzido do tipo do lançamento? → A:
  Coluna própria (tipo de origem: transferência, fatura ou recebível) junto com o
  identificador da origem. Uma restrição garante a coerência com o tipo do lançamento, e a
  unicidade passa a ser por origem e direção.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Movimentação de saldo pelo contrato de Contas (Priority: P1)

Quem desenvolve um caso de uso que mexe em dinheiro (transferência, pagamento de fatura,
antecipação ou liquidação de recebível) pede a Contas um débito ou um crédito numa carteira,
informando o valor, a origem (tipo e identificador da operação) e a descrição. Contas aplica
a regra de saldo, grava o lançamento e atualiza o saldo dentro da unidade de trabalho de
quem chamou. Assim, a operação inteira é confirmada ou desfeita junto.

**Why this priority**: é a regra RN-02 da issue e o que permite separar Contas sem perder a
atomicidade do Princípio IV. Sem ela, os outros contextos continuariam usando a carteira por
dentro.

**Independent Test**: os testes de integração de transferência, pagamento de fatura,
antecipação e liquidação de recebível passam sem mudar asserções. Um teste que força falha
depois do débito confirma que nada fica no banco.

**Acceptance Scenarios**:

1. **Given** uma carteira com saldo suficiente, **When** uma transferência é feita, **Then**
   origem e destino recebem os lançamentos de saída e de entrada e os saldos mudam, como
   hoje, num único commit com a transferência e o evento.
2. **Given** saldo insuficiente, **When** uma transferência ou um pagamento de fatura é
   pedido, **Then** a resposta é a mesma de hoje (status, `type` e `detail`) e nada é gravado.
3. **Given** uma movimentação já registrada para a mesma origem e direção na mesma carteira,
   **When** ela é pedida de novo, **Then** a confirmação devolve duplicidade, nenhum
   lançamento novo é criado e o saldo não muda.
4. **Given** uma falha depois do débito e antes da confirmação (por exemplo, ao gravar o
   evento ou ao liberar o limite do cartão), **When** a unidade de trabalho é desfeita,
   **Then** nem o lançamento nem a mudança de saldo ficam no banco.
5. **Given** transferências simultâneas entre as mesmas carteiras, em sentidos opostos,
   **When** são processadas, **Then** não há deadlock nem saldo negativo, como hoje.

---

### User Story 2 - Contas como módulo, sem mudança de comportamento (Priority: P1)

Quem desenvolve encontra carteiras, lançamentos, bancos, contas externas, extrato, abertura
de conta (número, dígito e lançamento de abertura) e o erro de saldo insuficiente no módulo
Contas. Tudo do módulo é interno, exceto o contrato público e o ponto de registro. API e
Worker registram o módulo por uma linha em cada host. Para quem usa o banco, cadastro, "minha
carteira", extrato, limites, transferência, fatura e recebíveis funcionam exatamente como
antes.

**Why this priority**: é o objetivo da issue e o segundo módulo real da #58.

**Independent Test**: rodar toda a suíte existente (unidade, integração, arquitetura e e2e)
sem alterar asserções de comportamento e comparar o documento OpenAPI com o da `main`.

**Acceptance Scenarios**:

1. **Given** o módulo extraído, **When** uma pessoa se cadastra, consulta a carteira e o
   extrato (com e sem filtro de direção, com paginação), transfere, paga a fatura e antecipa
   um recebível, **Then** as respostas, os códigos HTTP e os erros são idênticos aos de antes.
2. **Given** o extrato de uma carteira com transferências, **When** consultado, **Then** cada
   item de transferência traz a mesma contraparte (nome, documento ocultado e tipo de conta)
   de antes.
3. **Given** o contrato HTTP publicado (documento OpenAPI) e os eventos de mensageria,
   **When** comparados com os da `main` antes da mudança, **Then** não há diferença.
4. **Given** um cadastro novo, **When** ele termina, **Then** a carteira tem número e dígito
   no mesmo formato e na mesma sequência de antes, e o lançamento de abertura tem o valor de
   demonstração.
5. **Given** a aplicação iniciando com a criação de lançamentos de abertura ligada, **When**
   há carteiras antigas sem abertura, **Then** elas recebem o lançamento uma única vez, com a
   data do cadastro do titular.

---

### User Story 3 - Outros contextos usam só o contrato de Contas (Priority: P1)

Quem desenvolve um caso de uso de outro contexto (transferências, limites, consulta de
destinatário, cartões, cobranças, recebíveis, processamento do dia, cadastro, claim da
carteira no token) obtém dados de carteira e movimenta saldo só pelo contrato público de
Contas, que tem dados próprios. Não acessa entidades, repositórios nem dados internos do
módulo. A verificação de arquitetura barra qualquer tentativa contrária, sem exceção
conhecida.

**Why this priority**: é o que permite extrair Transferências (#64), Cartões (#66) e
Cobranças (#65) depois, cada uma usando só contratos.

**Independent Test**: a verificação de arquitetura passa com a lista de exceções vazia. Uma
referência de teste a um tipo interno de Contas a partir do núcleo antigo faz a verificação
falhar.

**Acceptance Scenarios**:

1. **Given** o núcleo antigo depois da mudança, **When** a verificação de arquitetura roda,
   **Then** ele só usa o contrato público e o ponto de registro de Contas, e a lista de
   exceções continua vazia.
2. **Given** o módulo Contas, **When** a verificação roda, **Then** ele não depende de nenhum
   tipo do núcleo antigo nem dos hosts. De outros módulos, usa só contratos públicos.
3. **Given** a consulta de destinatário, a emissão de cobrança, os limites e a claim da
   carteira no token, **When** usados, **Then** devolvem o mesmo resultado de antes, com os
   dados da carteira vindos do contrato de Contas.

---

### User Story 4 - Origem do lançamento sem chave estrangeira, em fases (Priority: P1)

Quem opera o banco vê que cada lançamento registra a origem (tipo da operação e
identificador), sem chave estrangeira para transferências, faturas ou recebíveis. A mudança
segue expandir e depois contrair:

1. adicionar a origem, ainda opcional, e preenchê-la a partir das colunas atuais;
2. o código grava nos dois formatos e lê da origem;
3. o código para de gravar nas colunas antigas;
4. remover as três colunas e as chaves estrangeiras, e a origem passa a ser validada por
   restrição.

Em cada fase os dados ficam consistentes, e cada passo tem teste de migração.

**Why this priority**: é a regra RN-03 da issue e o critério de aceite "nenhuma FK de
`lancamentos` para tabelas de outros módulos". Sem ela, Contas continuaria dependendo dos
tipos de Transferências, Cartões e Recebíveis.

**Independent Test**: aplicar as migrations, uma a uma, num banco populado com lançamentos
de todos os tipos. A cada passo, conferir que todo lançamento tem a origem certa, que
nenhuma linha foi perdida e que saldos e extratos não mudaram.

**Acceptance Scenarios**:

1. **Given** um banco com lançamentos de abertura, transferência, pagamento de fatura,
   liquidação e antecipação, **When** a fase de expansão roda, **Then** todo lançamento que
   não é de abertura tem a origem preenchida com o tipo e o identificador da coluna antiga
   correspondente, e os de abertura ficam sem origem.
2. **Given** a fase de contração aplicada, **When** se inspecionam as restrições, **Then**
   `lancamentos` não tem chave estrangeira para tabelas de outros módulos nem as três colunas
   antigas. Uma restrição garante que só a abertura fica sem origem e que o tipo de origem
   combina com o tipo do lançamento.
3. **Given** a fase de contração aplicada, **When** se tenta registrar uma segunda saída para
   a mesma fatura ou um segundo crédito para o mesmo recebível, **Then** a gravação é
   recusada, como hoje.
4. **Given** qualquer fase, **When** se compara saldo e extrato de todas as carteiras antes e
   depois, **Then** não há diferença.

---

### User Story 5 - Dados de Contas num schema próprio (Priority: P2)

Quem opera o banco encontra as tabelas de carteiras, lançamentos, bancos e contas externas no
schema `contas`, com histórico de migrations próprio. O mesmo vale para a sequência do
número da conta, o cálculo do dígito e a proteção contra alteração de lançamentos. Não sobra
chave estrangeira, join nem navegação entre esse schema e as tabelas de outros contextos. A
migração funciona num banco novo e num banco já populado, sem perder nem alterar dados.

**Why this priority**: o Princípio VIII exige que o módulo seja dono dos próprios dados, e a
infraestrutura do módulo não pode usar o contexto de dados do núcleo antigo (MOD-03). Entra
no mesmo PR, depois das US1 a US4, das quais depende.

**Independent Test**: aplicar as migrations num banco vazio e num banco populado na versão
da `main`, depois conferir linhas, schemas, restrições e a suíte nos dois casos.

**Acceptance Scenarios**:

1. **Given** um banco vazio, **When** as migrations rodam, **Then** as tabelas de Contas são
   criadas no schema `contas`.
2. **Given** um banco populado na versão da `main`, **When** as migrations rodam, **Then**
   carteiras, lançamentos, bancos e contas externas passam para o schema `contas` com todas
   as linhas, índices e restrições internas. A sequência do número da conta continua do
   ponto em que estava.
3. **Given** o banco migrado, **When** se inspecionam as restrições, **Then** nenhuma chave
   estrangeira liga o schema `contas` a outro schema. Transferências (origem e destino),
   cobranças e recebíveis mantêm a coluna do identificador da carteira, com índice. As
   chaves de carteiras e de contas externas para bancos ficam, dentro do schema `contas`.
4. **Given** o banco migrado, **When** se tenta alterar ou apagar um lançamento, **Then** a
   operação é recusada, como hoje.
5. **Given** o banco migrado, **When** se procuram consultas no código e nos scripts
   operacionais, **Then** nenhuma consulta fora do módulo, inclusive SQL puro, lê ou escreve
   tabelas de Contas. A exceção são os scripts de operação e de apoio aos testes, que passam
   a usar o schema `contas`. Nenhuma consulta junta tabelas de schemas diferentes.
6. **Given** o PR desta spec, **When** a migração de dados estiver pronta, **Then** a issue
   #67 recebe um comentário com o que foi migrado neste módulo: schema, tabelas e objetos
   movidos, linha de base, chaves estrangeiras removidas, fases da origem do lançamento e o
   que sobrou no contexto de dados do núcleo antigo.

---

### Edge Cases

- Duas transferências simultâneas em sentidos opostos entre as mesmas carteiras: o bloqueio
  continua em ordem determinística, sem deadlock (US1, cenário 5).
- Débito que deixaria o saldo negativo: recusado sem gravar nada, com o mesmo erro (`type`
  `saldo-insuficiente`) para transferência e fatura.
- Movimentação pedida para uma carteira inexistente: falha inesperada, sem gravação parcial,
  como hoje no bloqueio.
- Preenchimento da origem num banco com lançamentos imutáveis: a proteção contra alteração
  não pode impedir a fase de expansão nem ficar desligada depois dela.
- Lançamento antigo cuja coluna de origem aponta para uma linha que não existe mais: não
  acontece hoje (chaves estrangeiras com restrição e registros imutáveis). Ainda assim, a
  expansão copia o identificador como está, sem consultar a outra tabela.
- Cadastro que falha depois de reservar o número da conta: o número fica sem uso (lacuna
  aceita desde a spec 012) e nada mais fica gravado.
- Extrato de uma transferência cuja contraparte não aparece em Identidade: o item sai sem
  contraparte, como hoje.
- Banco com histórico de migrations anterior a esta spec: as migrations do núcleo antigo
  (remoção das chaves estrangeiras para carteiras e das três colunas de origem) e as de
  Contas rodam numa ordem que funciona em banco novo e em banco populado. A linha de base de
  Contas nunca recria tabelas.
- Nomes de tipos que mudam de lugar aparecem no documento OpenAPI, em mensagens ou em
  métricas: o formato externo não pode mudar. A categoria do logger acompanha o namespace
  novo do tipo, como na spec 018.
- Um teste existente acessa diretamente entidades ou repositórios de Contas: muda só a
  referência (namespace, projeto, acesso interno para testes ou o schema `contas` no SQL de
  preparação), nunca a asserção. Nos testes unitários de unidades divididas pela extração,
  os dublês passam a ser das novas interfaces. Cada asserção continua no teste da unidade
  que ficou com o comportamento.

## Requirements *(mandatory)*

### Functional Requirements

**Movimentação (US1)**

- **FR-001**: O contrato público de Contas MUST oferecer o débito e o crédito numa carteira,
  com valor, origem (tipo e identificador da operação) e descrição. Os dois MUST rodar na
  unidade de trabalho de quem chama, sem abrir nem confirmar transação própria.
- **FR-002**: O débito MUST recusar, sem alterar nada, um valor maior que o saldo e devolver
  o erro de saldo insuficiente. Esse erro passa a ser de Contas, com o mesmo código, o mesmo
  `type` e o mesmo status HTTP de hoje.
- **FR-003**: Uma segunda movimentação com a mesma origem e direção na mesma carteira MUST
  NOT criar lançamento nem mudar o saldo. O banco MUST continuar garantindo a unicidade de
  hoje (uma saída por fatura e um crédito por recebível) e MUST passar a garantir também uma
  saída e uma entrada por transferência, que hoje dependem só do caso de uso. A repetição MUST aparecer na confirmação da unidade de trabalho como
  duplicidade, com o nome da restrição violada. Nada da operação é gravado, e quem chamou
  trata ou falha, como hoje.
- **FR-004**: Atualizações concorrentes do mesmo saldo MUST manter o controle de hoje:
  bloqueio explícito da carteira e, na transferência, bloqueio das duas carteiras em ordem
  determinística.
- **FR-005**: Transferência, pagamento de fatura, antecipação e liquidação de recebível MUST
  movimentar saldo só pelo contrato de Contas, mantendo a ordem de bloqueios, o nível de
  isolamento e a atomicidade com as demais gravações da operação (transferência, evento,
  fatura, limite do cartão e recebível).

**Módulo Contas (US2)**

- **FR-006**: Carteiras, lançamentos, bancos, contas externas, o razão paginado do extrato e a
  abertura de conta MUST ficar no módulo Contas, no formato da spec 017. A abertura de conta
  inclui número, dígito, carteira e lançamento de abertura, e também a criação de aberturas
  pendentes na inicialização. Tudo é interno, exceto o contrato público e o ponto de registro.
  A contraparte das transferências no extrato é dado de Transferências e é composta por ela
  sobre o razão de Contas (ajustado no plano, research R8).
- **FR-007**: API e Worker MUST registrar o módulo pelo ponto único de cada host.
- **FR-008**: As rotas de carteira e de extrato, as respostas, os erros (`type` incluído) e o
  documento OpenAPI MUST permanecer idênticos.
- **FR-009**: O extrato MUST devolver os mesmos itens, na mesma ordem, com os mesmos totais e
  as mesmas contrapartes de hoje. Contas MUST NOT depender de Transferências para isso.
- **FR-010**: O cadastro MUST continuar orquestrado pelo núcleo antigo, de forma síncrona e
  na mesma transação. Ele chama o contrato de Identidade para o usuário e o contrato de
  Contas para abrir a conta (número, carteira e lançamento de abertura). O número MUST
  continuar sendo gerado só depois das validações, com a mesma sequência e o mesmo cálculo
  de dígito.

**Contrato público (US3)**

- **FR-011**: O contrato público de Contas MUST expor, com dados próprios, o identificador
  tipado da carteira, a consulta da carteira de um usuário (saldo, moeda e dados bancários
  com o nome do banco), a abertura de conta, o débito e o crédito com origem, e o erro de
  saldo insuficiente.
- **FR-012**: Transferências (realizar, consultar destinatário, limites e consulta de
  transferência), cartões, cobranças, recebíveis, processamento do dia e cadastro MUST usar
  só o contrato público de Contas. A porta da carteira do titular para o token, declarada no
  contrato de Identidade, MUST passar a ser implementada pelo módulo Contas (ajustado no
  plano, research R9).
- **FR-013**: Nenhum código fora do módulo MUST usar entidades, repositórios, contexto de
  dados ou mapeamento de Contas. A verificação de arquitetura MUST passar com a lista de
  exceções conhecidas vazia.
- **FR-014**: O módulo Contas MUST NOT depender do núcleo antigo nem dos hosts. De outros
  módulos, só do contrato público (por exemplo, de Identidade, para o identificador do
  usuário e a data do cadastro).

**Origem do lançamento (US4)**

- **FR-015**: Todo lançamento que não é de abertura MUST registrar a origem: o tipo de
  origem (transferência, fatura ou recebível), guardado separado do tipo do lançamento, e o
  identificador da operação, sem chave estrangeira. Uma restrição MUST garantir a coerência
  entre o tipo de origem e o tipo do lançamento: transferência com Transferencia, fatura com
  PagamentoFatura, recebível com LiquidacaoRecebivel ou AntecipacaoRecebivel. A abertura fica
  sem origem. A unicidade do FR-003 MUST ser uma só regra, por origem (tipo e
  identificador) e direção, no lugar dos três índices de hoje.
- **FR-016**: A troca MUST ser feita em fases, nesta ordem: (1) adicionar a origem como
  opcional e preenchê-la a partir das colunas atuais; (2) gravar nos dois formatos e ler da
  origem; (3) parar de gravar nas colunas antigas; (4) remover as três colunas e as chaves
  estrangeiras e validar a origem por restrição. As quatro fases entram neste PR, como
  migrations e commits sucessivos. As fases 2 e 3 existem no histórico de commits, já que o
  deploy é único.
- **FR-017**: Cada fase com migration (1, 3 e 4) MUST ter teste de migração, inclusive do
  `Down`, que confirme a origem de todo lançamento, a preservação das linhas e a igualdade de
  saldos e extratos. Toda fase MUST ter teste de gravação que confirme quais colunas o código
  preenche.
- **FR-018**: A proteção contra alteração e exclusão de lançamentos MUST continuar valendo
  depois de cada fase.

**Dados (US5)**

- **FR-019**: As tabelas de carteiras, lançamentos, bancos e contas externas, a sequência do
  número da conta, o cálculo do dígito e a proteção contra alteração de lançamentos MUST
  ficar no schema `contas`, com mapeamento, migrations e histórico de migrations próprios do
  módulo.
- **FR-020**: A migração MUST funcionar num banco novo e num banco já populado, preservando
  todas as linhas, índices, restrições internas e o valor atual da sequência. A primeira
  migration do módulo MUST registrar as tabelas existentes sem recriá-las.
- **FR-021**: As chaves estrangeiras de transferências (carteira de origem e de destino),
  cobranças e recebíveis para carteiras MUST ser removidas. A coluna do identificador e um
  índice sobre ela MUST permanecer. As chaves de carteiras e de contas externas para bancos
  e de lançamentos para carteiras MUST permanecer, dentro do schema `contas`.
- **FR-022**: Nenhuma consulta fora do módulo, inclusive SQL puro, MUST tocar tabelas de
  Contas, e nenhuma MUST juntar tabelas de schemas diferentes. Os scripts de operação (dados
  bancários) e o SQL de apoio dos testes e2e MUST passar a usar o schema `contas`.
- **FR-023**: O PR MUST comentar na issue #67 a migração feita por este módulo: schema,
  tabelas e objetos movidos, linha de base, chaves estrangeiras removidas, fases da origem do
  lançamento e o que sobrou no contexto de dados do núcleo antigo.

**Sem mudança de comportamento**

- **FR-024**: Os contratos e a serialização dos eventos de mensageria MUST permanecer
  idênticos.
- **FR-025**: Os testes existentes de unidade, integração, arquitetura e e2e MUST continuar
  passando. Mudanças neles se limitam a referências (namespaces, projetos, acesso interno
  para testes e o schema `contas` no SQL de preparação), sem alterar asserções de
  comportamento. A exceção, como na spec 018, são os testes unitários de unidades divididas
  pela extração.

### Key Entities *(include if feature involves data)*

- **Carteira**: conta do usuário no banco 001 (1:1), com saldo nunca negativo, moeda e dados
  bancários. Guarda só o identificador do usuário.
- **Lançamento**: entrada imutável do razão da carteira (abertura, transferência, pagamento
  de fatura, liquidação ou antecipação de recebível), com direção, valor, descrição e
  origem (tipo e identificador da operação), sem chave estrangeira para outros módulos.
- **Banco e conta externa**: os cinco bancos conhecidos e as contas registradas nos bancos
  002 a 005 para simular outros bancos (spec 012).
- **Origem do lançamento**: par formado pelo tipo de origem (transferência, fatura ou
  recebível) e pelo identificador da operação que gerou a movimentação. É guardado separado
  do tipo do lançamento, que continua sendo o que o extrato mostra. Garante a unicidade por
  origem e direção.
- **Contrato público de Contas**: identificador da carteira, dados da carteira do usuário,
  abertura de conta, débito e crédito com origem, e erro de saldo insuficiente.
- **Transferência, cobrança e recebível**: continuam no núcleo antigo e guardam só o
  identificador da carteira.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos testes que passavam antes continuam passando, sem alteração de
  asserções de comportamento.
- **SC-002**: O contrato HTTP publicado (documento OpenAPI normalizado, como na spec 018) e os
  eventos têm diferença zero em relação à `main` anterior à mudança.
- **SC-003**: A verificação de fronteiras passa com zero exceções conhecidas e zero
  referências do núcleo antigo ou dos hosts a tipos internos de Contas.
- **SC-004**: Zero chaves estrangeiras de `lancamentos` para tabelas de outros módulos e zero
  chaves estrangeiras ou consultas atravessando o schema `contas`.
- **SC-005**: Em 100% das falhas simuladas no meio de transferência, pagamento de fatura,
  antecipação e liquidação, nenhum dado parcial fica no banco (lançamento sem operação,
  saldo alterado sem lançamento, operação sem lançamento).
- **SC-006**: A migração roda sem erro num banco vazio e num banco populado. Ficam
  preservadas 100% das linhas, 100% dos lançamentos não de abertura com origem preenchida e
  saldo e extrato iguais em todas as carteiras.
- **SC-007**: A issue #67 tem o registro da migração deste módulo quando o PR é aberto.

## Assumptions

- O formato do módulo, o registro nos hosts e as regras de fronteira são os da spec 017 com
  os ajustes da spec 018 (formato 1.1.0): `Modulos/Contas`, um assembly interno e outro de
  contratos, `RegistroModulos` em cada host.
- A unidade de trabalho genérica e a transação compartilhada entre contextos de dados são as
  da spec 018. Contas usa as mesmas.
- As chaves estrangeiras de outras tabelas para carteiras são removidas, como na spec 018
  para usuários. Fica só a coluna do identificador, com índice, que é o estado final previsto
  na #58.
- Transferências, limites, cartões, faturas, cobranças, recebíveis e o processamento do dia
  continuam no núcleo antigo. Esta spec só troca o acesso direto à carteira pelo contrato de
  Contas. As extrações deles são as issues #64, #66 e #65.
- O erro de saldo insuficiente muda de dono, mas mantém código, `type`, título e texto.
- A contraparte do extrato é composta por Transferências sobre o razão de Contas (decidido no
  plano, research R8).
- As rotas atuais não mudam, inclusive o extrato em `/transferencias/extrato`. O endpoint
  `/carteiras/minha` passa a ser mapeado pelo módulo, e os de Transferências ficam no host
  (decidido no plano, research R10).
- Fora de escopo: extrair Transferências, Cartões, Cobranças ou Notificações; mudar regras de
  saldo, extrato, limites ou dados bancários; separar as tabelas de eventos (outbox e eventos
  processados); extrair serviços.
