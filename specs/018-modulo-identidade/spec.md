# Feature Specification: Módulo Identidade

**Feature Branch**: `018-modulo-identidade`

**Created**: 2026-11-27

**Status**: Implemented

**Input**: Issue #62 — "Monólito modular: módulo Identidade". Extrair o contexto Identidade
(usuários, autenticação com sessões e permissões) do núcleo antigo para o primeiro módulo
real em `Modulos/Identidade`, seguindo o formato da spec 017. Faz parte da #58, que define a
nova ordem das extrações (comentário de 2026-11-27): Identidade sai primeiro porque todos os
contextos dependem dela.

## Contexto

A spec 017 entregou o Shared Kernel, o formato de módulo, o registro nos hosts e as regras de
fronteira (MOD-01 a MOD-07). Nenhum contexto virou módulo ainda.

Identidade é o primeiro porque todos os outros contextos usam o usuário (identificador, tipo
de conta e permissões) e ela não depende de nenhum outro, exceto por três pontos que esta
spec precisa quebrar:

- o usuário nasce com a carteira e com o lançamento de abertura (navegação para Contas);
- o token de acesso leva o identificador da carteira do titular;
- a consulta de destinatário de transferência devolve usuário e carteira juntos.

A lista de exceções conhecidas não recebe entradas (constituição, Princípio VII) e a
constituição não será emendada. Por isso, todas as dependências de Identidade no núcleo
antigo precisam ser eliminadas neste PR. O contrário é permitido: o núcleo antigo passa a
usar o contrato público de Identidade.

O cadastro grava, num único commit, o usuário (que passa a ser dado de Identidade) e a
carteira com o lançamento de abertura (que continuam no núcleo antigo). Por isso, a primeira
parte desta spec cria a transação compartilhada entre os contextos de dados, pendência
registrada na #58 e adiada pela spec 017 (research R2).

Quem usa o Bank (clientes PF e PJ) não percebe nenhuma diferença. Os "usuários" desta spec
são as pessoas que desenvolvem e revisam o backend.

## Clarifications

### Session 2026-11-27

- Q: A transação compartilhada entre contextos de dados entra nesta spec ou numa issue
  própria antes dela? → A: Nesta spec, como primeira user story. O cadastro é o primeiro
  consumidor real e valida o contrato genérico.
- Q: O que fazer com as chaves estrangeiras das tabelas do núcleo antigo (carteiras, cartões,
  cobranças, autorizações de cartão, recebíveis) que apontam para usuários? → A: São
  removidas. Fica só a coluna do identificador, com índice, que é o estado final previsto na
  #58. As sessões vão para Identidade e mantêm a chave estrangeira para usuários dentro do
  mesmo schema.
- Q: Como o cadastro cria a carteira? → A: De forma síncrona, na mesma transação,
  orquestrado pelo núcleo antigo, que chama o contrato de Identidade (#58). Sem evento.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Transação compartilhada entre módulos (Priority: P1)

Quem desenvolve um caso de uso que grava dados de mais de um módulo (por exemplo, o cadastro:
usuário em Identidade, carteira e lançamento de abertura no núcleo antigo) abre uma única
unidade de trabalho, e as gravações de todos os contextos de dados envolvidos são confirmadas
ou desfeitas juntas. A unidade de trabalho genérica fica no Shared Kernel, sem regra de
nenhum contexto.

**Why this priority**: sem ela, o cadastro deixaria de ser atômico ao separar os dados de
Identidade, o que viola o Princípio IV. As próximas extrações (Contas, pagamentos) dependem
dela.

**Independent Test**: um caso de uso de teste grava em dois contextos de dados dentro da
mesma unidade de trabalho; uma falha depois da primeira gravação desfaz as duas; o sucesso
confirma as duas num único commit.

**Acceptance Scenarios**:

1. **Given** uma unidade de trabalho aberta, **When** o caso de uso grava em dois contextos de
   dados e confirma, **Then** as duas gravações aparecem juntas no banco.
2. **Given** uma unidade de trabalho aberta, **When** a segunda gravação falha (por exemplo,
   por violação de unicidade), **Then** nada da primeira gravação fica no banco.
3. **Given** os casos de uso atuais que usam a unidade de trabalho (cartão, cobrança, fatura,
   recebível, processamento do dia), **When** a suíte roda, **Then** o comportamento deles,
   inclusive as respostas para duplicidades, é o mesmo de antes.
4. **Given** o Shared Kernel, **When** a verificação de arquitetura roda, **Then** a unidade
   de trabalho genérica não enumera casos de nenhum contexto específico.

---

### User Story 2 - Identidade como módulo, sem mudança de comportamento (Priority: P1)

Quem desenvolve encontra usuários, autenticação (login, renovação e encerramento de sessão,
limpeza de sessões vencidas) e permissões no módulo Identidade. Tudo do módulo é interno,
exceto o contrato público e o ponto de registro. API e Worker registram o módulo por uma
linha em cada host. Para quem usa o banco, cadastro, login, renovação de sessão, logout e
"meus dados" funcionam exatamente como antes.

**Why this priority**: é o objetivo da issue e o primeiro módulo real da #58.

**Independent Test**: rodar toda a suíte existente (unidade, integração, arquitetura e e2e)
sem alterar asserções de comportamento; comparar o documento OpenAPI e as claims do token
com os da `main`.

**Acceptance Scenarios**:

1. **Given** o módulo extraído, **When** uma pessoa se cadastra, faz login, renova a sessão,
   consulta os próprios dados e encerra a sessão, **Then** as respostas, os códigos HTTP, os
   cookies de renovação e os erros são idênticos aos de antes.
2. **Given** um token emitido depois da mudança, **When** comparado a um emitido antes,
   **Then** ele tem as mesmas claims, com os mesmos nomes e valores (inclusive o
   identificador da carteira do titular).
3. **Given** o contrato HTTP publicado (documento OpenAPI) e os eventos de mensageria,
   **When** comparados com os da `main` antes da mudança, **Then** não há diferença.
4. **Given** o Worker, **When** ele sobe, **Then** a limpeza de sessões vencidas continua
   rodando, agora registrada pelo módulo.

---

### User Story 3 - Outros contextos usam só o contrato de Identidade (Priority: P1)

Quem desenvolve um caso de uso de outro contexto (transferência, consulta de destinatário,
cartão, cobrança) obtém os dados do usuário pelo contrato público de Identidade, com dados
próprios do contrato, sem acessar entidades, repositórios ou dados internos do módulo. A
verificação de arquitetura barra qualquer tentativa contrária, sem exceção conhecida.

**Why this priority**: é o critério de aceite principal da issue e o que permite a extração
das próximas partes do sistema.

**Independent Test**: a verificação de arquitetura passa com a lista de exceções vazia; uma
referência de teste a um tipo interno de Identidade a partir do núcleo antigo faz a
verificação falhar.

**Acceptance Scenarios**:

1. **Given** o núcleo antigo depois da mudança, **When** a verificação de arquitetura roda,
   **Then** ele só usa o contrato público e o ponto de registro de Identidade, e a lista de
   exceções continua vazia.
2. **Given** o módulo Identidade, **When** a verificação roda, **Then** ele não depende de
   nenhum tipo do núcleo antigo nem dos hosts.
3. **Given** uma transferência para um destinatário encontrado pelo documento, **When** ela
   é feita, **Then** o resultado é o mesmo de antes: o nome e o tipo de conta vêm de
   Identidade e a carteira vem de Contas, pelo identificador do usuário.
4. **Given** a matriz de permissões por perfil, **When** um endpoint de outro contexto
   verifica uma permissão, **Then** a decisão é a mesma de antes e usa a matriz exposta pelo
   contrato de Identidade.

---

### User Story 4 - Dados de Identidade num schema próprio (Priority: P2)

Quem opera o banco encontra as tabelas de usuários, sessões e credenciais de renovação no
schema `identidade`, com histórico de migrations próprio. Não sobra chave estrangeira, join
nem navegação entre esse schema e as tabelas do núcleo antigo. A migração funciona num banco
novo e num banco já populado, sem perder nem alterar dados.

**Why this priority**: o Princípio VIII exige que o módulo seja dono dos próprios dados, e a
infraestrutura do módulo não pode usar o contexto de dados do núcleo antigo (MOD-03). Fica
depois das US1 a US3 porque depende delas para compilar, mas entra no mesmo PR.

**Independent Test**: aplicar as migrations num banco vazio e num banco com usuários,
sessões, carteiras, cartões, cobranças e recebíveis já gravados; conferir que todas as
linhas continuam lá, nas tabelas e schemas esperados, e que a suíte passa nos dois casos.

**Acceptance Scenarios**:

1. **Given** um banco vazio, **When** as migrations rodam, **Then** as tabelas de Identidade
   são criadas no schema `identidade` e as do núcleo antigo no schema atual.
2. **Given** um banco já populado na versão da `main`, **When** as migrations rodam, **Then**
   as tabelas de Identidade passam para o schema `identidade` com todas as linhas,
   índices e restrições internas, e o histórico de migrations de Identidade registra a
   linha de base sem tentar recriar as tabelas.
3. **Given** o banco migrado, **When** se inspecionam as restrições, **Then** nenhuma chave
   estrangeira liga o schema `identidade` a outro schema; carteiras, cartões, cobranças
   (lojista e pagador), autorizações de cartão, recebíveis e notificações de auditoria mantêm
   a coluna do identificador do usuário, com índice.
4. **Given** o banco migrado, **When** se procuram consultas no código, **Then** nenhuma
   consulta (inclusive SQL puro) lê ou escreve tabelas de Identidade fora do módulo, nem
   junta tabelas de schemas diferentes.
5. **Given** o PR desta spec, **When** a migração de dados estiver pronta, **Then** a issue
   #67 recebe um comentário com o que foi migrado neste módulo (schema, tabelas movidas,
   linha de base, chaves estrangeiras removidas e o que sobrou no contexto de dados do
   núcleo antigo).

---

### Edge Cases

- Dois cadastros simultâneos com o mesmo e-mail ou documento: um sucesso e um erro de
  duplicidade, como hoje, sem carteira nem número de conta órfão gravados para o que falhou.
- Falha ao gravar a carteira depois de o usuário ter sido gravado na mesma transação: nada
  fica no banco (US1, cenário 2).
- Renovação de sessão de um usuário cuja carteira não é encontrada: tratada como falha
  inesperada, sem emitir token incompleto (hoje a carteira é obrigatória).
- Linhas órfãs depois da remoção das chaves estrangeiras: não podem surgir pelos fluxos
  existentes, porque os identificadores vêm do token ou de consulta a Identidade; usuários
  não são excluídos.
- Lançamentos de abertura gerados na inicialização a partir de carteiras e usuários (consulta
  nativa atual): continuam corretos sem juntar tabelas de schemas diferentes.
- Banco com histórico de migrations anterior a esta spec: a migração do núcleo antigo roda
  sempre antes da linha de base de Identidade, e a linha de base nunca recria tabelas
  existentes (ajustado no plano, research R11).
- Nomes de tipos que mudam de lugar aparecem no documento OpenAPI, em mensagens ou em
  métricas: o formato externo não pode mudar. A categoria do logger acompanha o namespace
  novo do tipo, porque não é contrato (ajustado no plano, research R13).
- Um teste existente acessa diretamente entidades ou repositórios de Identidade: muda só a
  referência (namespace, projeto ou acesso interno para testes), nunca a asserção. Nos testes
  unitários de unidades divididas pela extração, os dublês passam a ser das novas interfaces,
  e cada asserção continua no teste da unidade que ficou com o comportamento (research R14).

## Requirements *(mandatory)*

### Functional Requirements

**Transação compartilhada (US1)**

- **FR-001**: O sistema MUST oferecer uma unidade de trabalho genérica no Shared Kernel que
  abre, confirma e desfaz uma única transação compartilhada por todos os contextos de dados
  envolvidos num caso de uso.
- **FR-002**: A unidade de trabalho genérica MUST NOT enumerar casos de contextos
  específicos. As duplicidades esperadas (cartão do usuário, número de cartão, código de
  cobrança, chave de idempotência) MUST continuar distinguíveis pelos casos de uso, com as
  mesmas respostas de hoje.
- **FR-003**: Os casos de uso que usam a unidade de trabalho atual MUST passar a usar a
  genérica sem mudança de comportamento, inclusive na ordem de bloqueios e no nível de
  isolamento.
- **FR-004**: O cadastro MUST gravar usuário, carteira e lançamento de abertura numa única
  transação: ou tudo é confirmado, ou nada fica no banco.

**Módulo Identidade (US2)**

- **FR-005**: Usuários, autenticação (login, renovação, encerramento e limpeza de sessões) e
  permissões MUST ficar no módulo Identidade, no formato da spec 017, com tudo interno
  exceto o contrato público e o ponto de registro.
- **FR-006**: API e Worker MUST registrar o módulo pelo ponto único de cada host; o Worker
  MUST manter a limpeza periódica de sessões vencidas, registrada pelo módulo.
- **FR-007**: O token de acesso MUST manter as mesmas claims, nomes e valores (assunto,
  e-mail, tipo de conta, identificador da carteira e sessão). Identidade MUST NOT conhecer a
  carteira: o identificador da carteira do titular MUST ser obtido por uma porta declarada no
  contrato de Identidade e fornecida de fora do módulo.
- **FR-008**: As rotas de cadastro, `/autenticacao/*` e `/usuarios/me`, os cookies de
  renovação, as respostas de erro (`type` incluído) e o documento OpenAPI MUST permanecer
  idênticos.
- **FR-009**: O usuário MUST deixar de ter navegação para a carteira e para o lançamento de
  abertura; a relação com Contas fica só pelo identificador.
- **FR-010**: O cadastro MUST ser orquestrado pelo núcleo antigo, de forma síncrona e na
  mesma transação: ele chama o contrato de Identidade para validar e criar o usuário e cria a
  carteira e o lançamento de abertura em Contas. As validações por campo, as verificações
  de duplicidade e a ordem de geração do número da conta (só depois das validações) MUST
  ficar como estão.

**Contrato público (US3)**

- **FR-011**: O contrato público de Identidade MUST expor, com dados próprios do contrato:
  o identificador tipado do usuário, o tipo de conta, as permissões e a matriz de
  permissões por perfil, a consulta dos dados do titular e a consulta de usuário pelo
  documento.
- **FR-012**: Os casos de uso de transferência (realizar e consultar destinatário), cartão
  (solicitar), cobrança (emitir e pagar) e os endpoints e políticas de autorização da API
  MUST usar só o contrato público de Identidade.
- **FR-013**: A consulta de destinatário MUST combinar os dados do usuário (de Identidade) com
  a carteira (de Contas, pelo identificador do usuário) e devolver o mesmo resultado de hoje.
- **FR-014**: Nenhum código fora do módulo MUST usar entidades, repositórios, contexto de
  dados ou mapeamento de Identidade. A verificação de arquitetura MUST passar com a lista de
  exceções conhecidas vazia.
- **FR-015**: O módulo Identidade MUST NOT depender do núcleo antigo nem dos hosts.

**Dados (US4)**

- **FR-016**: As tabelas de usuários, sessões e credenciais de renovação MUST ficar no schema
  `identidade`, com mapeamento, migrations e histórico de migrations próprios do módulo.
- **FR-017**: A migração MUST funcionar num banco novo e num banco já populado, preservando
  todas as linhas, índices e restrições internas do módulo. A primeira migration do módulo
  MUST registrar as tabelas existentes sem recriá-las.
- **FR-018**: As chaves estrangeiras de carteiras, cartões, cobranças (lojista e pagador),
  autorizações de cartão, recebíveis e notificações de auditoria para usuários MUST ser
  removidas; a coluna do
  identificador e um índice sobre ela MUST permanecer. A chave estrangeira de sessões para
  usuários MUST permanecer, dentro do schema `identidade`.
- **FR-019**: Nenhuma consulta, inclusive SQL puro, MUST juntar tabelas de schemas
  diferentes; o SQL de Identidade fica no módulo e só toca o schema `identidade`.
- **FR-020**: O PR MUST comentar na issue #67 a migração feita por este módulo: schema,
  tabelas movidas, linha de base, chaves estrangeiras removidas e o que sobrou no contexto de
  dados do núcleo antigo.

**Sem mudança de comportamento**

- **FR-021**: Os contratos e a serialização dos eventos de mensageria MUST permanecer
  idênticos.
- **FR-022**: Os testes existentes de unidade, integração, arquitetura e e2e MUST continuar
  passando; mudanças neles se limitam a referências (namespaces, projetos, acesso interno
  para testes e o schema `identidade` no SQL de preparação), sem alterar asserções de
  comportamento. Exceção: nos testes unitários de unidades divididas pela extração, os
  dublês mudam e cada asserção vai para o teste da unidade que ficou com o comportamento.

### Key Entities *(include if feature involves data)*

- **Usuário**: titular PF ou PJ (nome, e-mail, documento, tipo de conta, hash da senha, data
  de criação). Deixa de conhecer a carteira.
- **Sessão e credencial de renovação**: sessão de login e as credenciais que a renovam (spec
  016). Pertencem ao usuário, dentro de Identidade.
- **Permissão e matriz por perfil**: operações permitidas para PF e PJ; usadas por todos os
  contextos pelo contrato público.
- **Contrato público de Identidade**: identificador do usuário, tipo de conta, permissões,
  dados do titular, usuário encontrado pelo documento e a porta que fornece a carteira do
  titular para o token.
- **Unidade de trabalho genérica**: transação única compartilhada pelos contextos de dados
  de um caso de uso.
- **Carteira e lançamento de abertura**: continuam no núcleo antigo (Contas, #63) e guardam só
  o identificador do usuário.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos testes que passavam antes continuam passando, sem alteração de
  asserções de comportamento.
- **SC-002**: O contrato HTTP publicado (documento OpenAPI normalizado: chaves e tags
  ordenadas, research R9), os eventos e as claims do token têm diferença zero
  em relação à `main` anterior à mudança.
- **SC-003**: A verificação de fronteiras passa com zero exceções conhecidas e zero
  referências do núcleo antigo ou dos hosts a tipos internos de Identidade.
- **SC-004**: Em 100% das falhas simuladas no meio do cadastro, nenhum dado parcial
  (usuário sem carteira, carteira sem usuário, lançamento sem carteira) fica no banco.
- **SC-005**: A migração roda sem erro num banco vazio e num banco populado, com 100% das
  linhas preservadas.
- **SC-006**: Zero chaves estrangeiras e zero consultas atravessam o schema `identidade`.
- **SC-007**: A issue #67 tem o registro da migração deste módulo quando o PR é aberto.

## Assumptions

- O formato do módulo, o registro nos hosts e as regras de fronteira são os da spec 017
  (`Modulos/Identidade`, um assembly interno e outro de contratos, `RegistroModulos` em cada
  host).
- Sessões e credenciais de renovação (spec 016) fazem parte de Autenticação e, portanto, de
  Identidade.
- A geração do número da conta e a criação da carteira e do lançamento de abertura continuam
  no núcleo antigo até a extração de Contas (#63).
- A porta que fornece a carteira do titular para o token é implementada pelo núcleo antigo,
  o que o MOD-06 permite (núcleo antigo usando o contrato de um módulo). O formato exato
  fica para o plano.
- O endpoint de cadastro continua no host, já que o caso de uso é orquestrado pelo núcleo
  antigo; login, renovação, saída e `/usuarios/me` vão para o módulo (decidido no plano,
  research R9). O contrato HTTP não muda.
- Usuários não são excluídos pelo sistema, então remover as chaves estrangeiras não abre
  caminho para órfãos nos fluxos atuais.
- Fora de escopo: extrair Contas ou qualquer outro contexto, mudar regras de cadastro,
  login ou permissões, separar as tabelas de eventos (outbox e eventos processados) e
  extrair serviços.
