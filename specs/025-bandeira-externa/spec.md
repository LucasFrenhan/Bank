# Feature Specification: API externa de bandeira

**Feature Branch**: `025-bandeira-externa`

**Created**: 2026-11-30

**Status**: Draft

**Input**: Issue #68, "Cartão: API externa de bandeira (Visa e Mastercard)". O objetivo é tirar
do Bank a decisão de autorizar compras no cartão e passá-la para um serviço de bandeira
separado, que o banco chama por HTTP. A mesma bandeira atende Visa e Mastercard e passa a ser a
dona do limite dos cartões.

## Contexto

Hoje a "bandeira" é uma função interna do módulo Cartões (`AutorizadorBandeira`). Ela é chamada
dentro do pagamento de cobrança com cartão e decide nesta ordem: os dados informados são do
cartão do pagador, o cartão não tem fatura vencida e o limite disponível cobre o valor. O limite
(total e utilizado) fica no próprio banco. Nada é registrado fora do Bank quando o cartão é
emitido, o limite é sempre o padrão configurado (R$ 5.000,00) e o pagamento da fatura só libera o
limite localmente.

Depois do monólito modular (specs 017 a 024), o código de cartões vive todo no módulo Cartões.
As mudanças do lado do banco ficam dentro desse módulo e do contrato público dele; o pagamento
de cobrança (módulo Cobranças) continua chamando o mesmo contrato de autorização.

Esta é a primeira vez que o Bank fala com um serviço fora do próprio processo. Por isso a spec
também cobre o que a constituição chama de caminho para microsserviços: contrato HTTP explícito,
resiliência, rastreamento ponta a ponta e consistência por mensagens, não por transação
compartilhada.

## Clarifications

### Session 2026-11-30

- Q: RN-02: se a bandeira estiver fora do ar quando o cliente solicitar o cartão, o que
  acontece? → A: o cartão é criado como "pendente de registro", não pode ser usado, e o banco
  tenta registrar de novo em segundo plano até a bandeira confirmar.
- Q: RN-08: o que o banco guarda do limite? → A: uma cópia só para exibição, atualizada com o
  que a bandeira informa (no registro, em cada autorização e na liberação). O banco nunca decide
  com essa cópia.
- Q: Como a inadimplência chega à bandeira, que não conhece faturas? → A: o banco avisa a
  bandeira quando uma fatura vence sem pagamento (cartão inadimplente) e o aviso de pagamento da
  fatura tira a inadimplência. A bandeira recusa com o motivo "inadimplência".
- Q: Os dados do cartão devem trafegar cifrados entre banco e bandeira? → A: nesta spec, TLS
  obrigatório com validação do certificado, e CVV e nome não saem do banco. A cifragem na camada
  de aplicação com chaves rotativas fica para a issue #87.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Compra autorizada pela bandeira (Priority: P1)

O cliente paga uma cobrança com o cartão. O banco confere que os dados informados são do cartão
do cliente e pergunta à bandeira se a compra pode ser feita. A bandeira aprova ou recusa com um
motivo, e o banco só registra o resultado: a compra aprovada entra na fatura, a recusa aparece
para o cliente com uma mensagem clara.

**Why this priority**: é o centro da issue. Sem a bandeira decidindo as compras, as outras
histórias não têm efeito.

**Independent Test**: com um cartão já registrado na bandeira, pagar cobranças com valores
dentro e fora do limite e verificar que a decisão vem da bandeira (aprovada com código de
autorização ou recusada por limite insuficiente) e que o limite exibido acompanha a bandeira.

**Acceptance Scenarios**:

1. **Given** um cartão registrado com R$ 1.000,00 disponíveis na bandeira, **When** o cliente
   paga uma cobrança de R$ 300,00 com os dados corretos, **Then** a bandeira aprova, a compra
   entra na fatura do ciclo com o código de autorização da bandeira e o limite disponível exibido
   passa a R$ 700,00.
2. **Given** um cartão com R$ 200,00 disponíveis na bandeira, **When** o cliente paga uma
   cobrança de R$ 300,00, **Then** a bandeira recusa por limite insuficiente, a cobrança fica
   pendente com a recusa registrada e o cliente vê a mensagem de limite insuficiente.
3. **Given** dados de cartão que não são do cartão do pagador, **When** o cliente tenta pagar,
   **Then** o banco recusa como cartão não autorizado sem consultar a bandeira (como hoje).
4. **Given** o mesmo pagamento enviado duas vezes com a mesma chave de idempotência, **When** a
   segunda requisição chega, **Then** o cliente recebe o resultado original e a bandeira não
   consome o limite duas vezes.
5. **Given** um cartão pendente de registro, **When** o cliente tenta pagar com ele, **Then** o
   pagamento é recusado com o motivo "cartão pendente de registro", sem consultar a bandeira.

---

### User Story 2 - Bandeira fora do ar não aprova compras nem derruba o banco (Priority: P1)

Quando a bandeira está lenta, fora do ar ou respondendo com erro, o banco não aprova a compra
por conta própria. O cliente recebe a recusa "serviço de pagamento indisponível" em pouco tempo, e o resto
do banco (transferências, consultas, faturas) continua funcionando.

**Why this priority**: é um critério de aceite da issue e a condição para colocar uma
dependência remota no caminho do dinheiro. Uma falha aqui aprovaria compras sem limite.

**Independent Test**: parar o serviço de bandeira (ou fazê-lo demorar além do tempo limite),
tentar pagar uma cobrança e verificar a recusa "serviço de pagamento indisponível"; em seguida usar outras
funções do banco normalmente; religar a bandeira e verificar que os pagamentos voltam a ser
aprovados sem reiniciar o banco.

**Acceptance Scenarios**:

1. **Given** a bandeira fora do ar, **When** o cliente paga uma cobrança, **Then** o pagamento é
   recusado com o motivo "serviço de pagamento indisponível", nenhuma compra entra na fatura e a cobrança
   continua pendente.
2. **Given** a bandeira demorando mais que o tempo limite, **When** o cliente paga, **Then** a
   recusa "serviço de pagamento indisponível" chega em até 5 segundos.
3. **Given** uma sequência de falhas seguidas da bandeira, **When** novos pagamentos chegam,
   **Then** o banco passa a recusá-los na hora, sem esperar o tempo limite de cada um, e volta a
   consultar a bandeira depois de um intervalo para testar se ela voltou.
4. **Given** a bandeira fora do ar, **When** o cliente faz transferências, consulta o extrato,
   vê o cartão ou as faturas, **Then** tudo funciona normalmente (o limite mostrado é a última
   cópia conhecida).
5. **Given** a bandeira aprovou uma compra mas o banco não conseguiu registrá-la (por exemplo,
   falha ao gravar), **When** o cliente não repete o pagamento, **Then** o limite reservado na
   bandeira é devolvido sozinho, sem intervenção manual.

---

### User Story 3 - Cartão registrado na bandeira com o limite escolhido (Priority: P2)

Ao solicitar o cartão, o cliente escolhe o limite dentro da faixa permitida. O banco registra o
cartão na bandeira com esse limite, e o cartão só fica ativo depois que a bandeira confirma. Se
a bandeira estiver fora do ar, o cartão fica "pendente de registro" e o banco tenta de novo
sozinho até conseguir.

**Why this priority**: sem registro a bandeira não conhece o cartão; mas os cartões existentes
podem ser registrados pela mesma rotina, então a US1 pode ser demonstrada antes da tela de
escolha de limite.

**Independent Test**: solicitar um cartão escolhendo R$ 2.000,00 e verificar que ele fica ativo
com R$ 2.000,00 disponíveis na bandeira; repetir com a bandeira fora do ar e verificar o estado
pendente e a ativação automática quando ela volta.

**Acceptance Scenarios**:

1. **Given** um cliente sem cartão e a bandeira no ar, **When** ele solicita um cartão Visa com
   limite de R$ 2.000,00, **Then** o cartão é registrado na bandeira com esse limite e aparece
   ativo, com R$ 2.000,00 disponíveis.
2. **Given** a bandeira fora do ar, **When** o cliente solicita o cartão, **Then** o cartão é
   criado como "pendente de registro", a tela informa que ele ainda não pode ser usado e o
   pedido não falha.
3. **Given** um cartão pendente de registro, **When** a bandeira volta, **Then** o banco
   registra o cartão sem ação do cliente e ele passa a ativo em até 5 minutos.
4. **Given** um limite fora da faixa permitida ou com mais de duas casas decimais, **When** o
   cliente solicita o cartão, **Then** a solicitação é rejeitada com erro de validação no campo
   do limite.
5. **Given** um registro repetido do mesmo cartão (nova tentativa depois de uma resposta
   perdida), **When** a bandeira o recebe, **Then** ela confirma o registro original sem criar
   outro cartão nem mudar o limite.
6. **Given** cartões emitidos antes desta mudança, **When** a mudança entra no ar, **Then** eles
   são registrados na bandeira com o limite total e o limite utilizado que tinham, e com a
   inadimplência, se houver fatura vencida.

---

### User Story 4 - Pagamento de fatura e inadimplência avisados à bandeira (Priority: P2)

Quando o cliente paga uma fatura, o banco avisa a bandeira para liberar o limite. Quando uma
fatura vence sem pagamento, o banco avisa a bandeira que o cartão está inadimplente, e a
bandeira passa a recusar compras com esse motivo até o pagamento. Os avisos saem mesmo que a
bandeira esteja fora do ar na hora, e um aviso repetido não libera o limite duas vezes.

**Why this priority**: sem os avisos o limite só diminui e o cartão acaba recusando tudo; mas a
liberação pode ser demonstrada depois da autorização.

**Independent Test**: fazer compras, pagar a fatura e verificar o limite liberado na bandeira;
reentregar o mesmo aviso e verificar que o limite não muda; deixar uma fatura vencer e verificar
a recusa por inadimplência até o pagamento.

**Acceptance Scenarios**:

1. **Given** um cartão com R$ 800,00 utilizados e uma fatura de R$ 800,00, **When** o cliente
   paga a fatura, **Then** a bandeira libera R$ 800,00 e o limite exibido volta ao total.
2. **Given** um aviso de pagamento de fatura já tratado pela bandeira, **When** ele é entregue
   de novo, **Then** a bandeira não libera o limite outra vez.
3. **Given** a bandeira fora do ar no momento do pagamento da fatura, **When** o cliente paga,
   **Then** o pagamento da fatura é concluído normalmente e o aviso chega à bandeira quando ela
   voltar.
4. **Given** uma fatura que venceu sem pagamento, **When** o processamento diário a identifica,
   **Then** a bandeira é avisada e passa a recusar compras desse cartão com o motivo
   "inadimplência".
5. **Given** um cartão inadimplente, **When** o cliente paga todas as faturas vencidas, **Then**
   a bandeira tira a inadimplência e volta a autorizar compras dentro do limite.

---

### User Story 5 - Diagnóstico da integração com a bandeira (Priority: P3)

O time de operação consegue seguir um pagamento do banco até a bandeira num único trace e
acompanhar a latência da bandeira e as recusas por motivo, sem que número completo ou CVV
apareçam em logs ou telemetria. Só o banco consegue chamar a bandeira.

**Why this priority**: não muda o que o cliente vê, mas é o que torna a dependência remota
operável e segura.

**Independent Test**: pagar uma cobrança e localizar no visualizador de traces um único trace
com o trecho do banco e o da bandeira; conferir as métricas de latência e de recusas; chamar a
bandeira sem credencial e verificar a rejeição; apontar o banco para a bandeira sem TLS e
verificar que nada é enviado; procurar o número completo e o CVV nos logs e na
telemetria dos dois serviços e não encontrar.

**Acceptance Scenarios**:

1. **Given** um pagamento com cartão, **When** o trace é consultado, **Then** o mesmo trace
   contém a operação do banco e a operação da bandeira.
2. **Given** pagamentos aprovados e recusados, **When** as métricas são consultadas, **Then**
   há a latência das chamadas à bandeira e a contagem de recusas por motivo (incluindo
   "serviço de pagamento indisponível").
3. **Given** uma chamada à bandeira sem credencial ou com credencial inválida, **When** ela
   chega, **Then** a bandeira a rejeita como não autenticada, sem processá-la.
4. **Given** qualquer fluxo desta spec, **When** os logs e a telemetria são inspecionados,
   **Then** número completo e CVV não aparecem (só bandeira e 4 últimos dígitos).
5. **Given** a bandeira acessível só sem TLS ou com um certificado em que o banco não confia,
   **When** o banco tenta registrar um cartão ou autorizar uma compra, **Then** nenhum dado é
   enviado e o resultado é o mesmo de bandeira fora do ar (cartão pendente ou recusa "serviço de
   pagamento indisponível").

---

### User Story 6 - Telas do cartão com os novos estados e motivos (Priority: P3)

Na tela de solicitação, o cliente escolhe o limite. Na tela do cartão, um cartão pendente de
registro aparece como tal. No pagamento de cobrança, as recusas novas ("serviço de pagamento indisponível",
"inadimplência", "cartão pendente de registro") aparecem com mensagens próprias, no desktop e no
celular.

**Why this priority**: o backend já devolve os motivos e estados; a tela é a última camada.

**Independent Test**: percorrer no navegador, em largura de desktop e de celular, a solicitação
com escolha de limite, o cartão pendente e cada motivo de recusa novo.

**Acceptance Scenarios**:

1. **Given** a tela de solicitação, **When** o cliente informa o limite, **Then** a tela mostra
   a faixa permitida e os erros de validação do campo.
2. **Given** um cartão pendente de registro, **When** o cliente abre a tela do cartão, **Then**
   vê o aviso de que o cartão ainda está sendo registrado e não pode ser usado.
3. **Given** uma recusa por serviço de pagamento indisponível, inadimplência ou cartão pendente, **When** o
   pagamento de cobrança termina, **Then** a tela mostra a mensagem específica do motivo.

---

### Edge Cases

- A bandeira responde depois do tempo limite: o banco já recusou como "serviço de pagamento indisponível";
  a aprovação tardia não pode consumir o limite em definitivo (é desfeita como na US2, cenário 5).
- O cliente repete o pagamento com a mesma chave depois de uma recusa "serviço de pagamento indisponível":
  a nova tentativa consulta a bandeira de novo (a indisponibilidade não é um resultado final da
  chave).
- O cliente repete o pagamento com a mesma chave depois de uma aprovação que o banco não
  registrou: a bandeira devolve a mesma aprovação (idempotente) e o banco a registra.
- Dois pagamentos simultâneos do mesmo cartão: a bandeira decide os dois sobre o mesmo limite e
  nunca aprova os dois se, somados, passarem do disponível.
- A bandeira devolve um motivo de recusa que o banco não conhece: o banco recusa a compra com um
  motivo genérico e registra o código recebido para diagnóstico.
- A bandeira responde com um formato inválido ou um erro inesperado: tratado como "bandeira
  indisponível", nunca como aprovação.
- Registro do cartão confirmado pela bandeira mas a resposta se perde: a nova tentativa do banco
  recebe a confirmação do registro original.
- Aviso de pagamento de fatura que chega antes do aviso de inadimplência daquela fatura (ordem
  trocada na entrega): a bandeira não deixa o cartão inadimplente por uma fatura já paga.
- Fatura paga com juros de atraso: a bandeira libera só o valor das compras (os juros não
  consumiram limite), como hoje.
- A bandeira libera mais do que o utilizado (aviso inconsistente): a bandeira rejeita a
  liberação, o aviso não é perdido e o caso aparece para diagnóstico.
- Credencial entre banco e bandeira ausente ou errada na configuração: o banco não aprova
  nenhuma compra (recusa "serviço de pagamento indisponível") e o problema aparece em log e métrica.
- Certificado da bandeira expirado ou não confiável: tratado como bandeira fora do ar (nenhum
  dado enviado), com o motivo do erro de TLS em log e métrica.

## Requirements *(mandatory)*

### Functional Requirements

**Serviço de bandeira**

- **FR-001**: O serviço de bandeira MUST ser um processo separado do Bank, com dados próprios e
  sem compartilhar código de domínio nem banco de dados com ele; a única dependência entre os
  dois é o contrato HTTP da bandeira, documentado na spec (RN-01).
- **FR-002**: A bandeira MUST atender cartões Visa e Mastercard com o mesmo contrato.
- **FR-003**: A bandeira MUST permitir registrar um cartão (identificação do cartão, bandeira,
  validade, limite total e, para cartões existentes, limite utilizado e inadimplência). Registrar
  de novo o mesmo cartão MUST devolver o registro original sem alterá-lo.
- **FR-004**: A bandeira MUST autorizar ou recusar uma compra a partir do cartão, do valor, do
  estabelecimento e da quantidade de parcelas, decidindo nesta ordem: cartão registrado e não
  bloqueado, cartão não inadimplente, limite disponível suficiente. A resposta traz o resultado,
  o motivo da recusa (código estável) ou o código de autorização, e o limite disponível depois
  da decisão.
- **FR-005**: A autorização MUST ser idempotente pela chave enviada pelo banco: a mesma chave
  devolve a decisão original, sem consumir o limite de novo.
- **FR-006**: A bandeira MUST tratar autorizações simultâneas do mesmo cartão sem aprovar além do
  limite disponível.
- **FR-007**: Uma compra aprovada só consome o limite em definitivo quando o banco confirma que a
  registrou. Uma aprovação não confirmada MUST ser desfeita pela bandeira, devolvendo o limite,
  em até 15 minutos.
- **FR-008**: A bandeira MUST receber o aviso de pagamento de fatura (cartão, fatura e valor a
  liberar) e liberar o limite uma única vez por fatura, mesmo com o aviso entregue mais de uma
  vez (RN-04).
- **FR-009**: A bandeira MUST receber o aviso de inadimplência (cartão e fatura vencida) e
  recusar compras do cartão com o motivo "inadimplência" enquanto houver fatura vencida não
  paga. O aviso de pagamento da fatura vencida retira essa fatura da inadimplência; avisos
  repetidos ou fora de ordem não mudam o resultado.
- **FR-010**: A bandeira MUST permitir consultar o limite (total e disponível) e o estado de um
  cartão registrado.
- **FR-011**: A bandeira MUST rejeitar como não autenticada qualquer chamada sem a credencial do
  banco (RN-07).

**Banco: registro do cartão**

- **FR-012**: A solicitação de cartão MUST receber o limite escolhido pelo cliente, aceito entre
  um mínimo e um máximo configuráveis (padrão de R$ 100,00 a R$ 5.000,00), com no máximo duas
  casas decimais; fora disso, erro de validação no campo do limite.
- **FR-013**: Ao emitir o cartão, o banco MUST registrá-lo na bandeira com o limite escolhido. O
  cartão só fica ativo depois da confirmação do registro (RN-02).
- **FR-014**: Se a bandeira não confirmar o registro (fora do ar, tempo esgotado ou erro), o
  cartão MUST ficar "pendente de registro" e o banco MUST tentar registrá-lo de novo em segundo
  plano até a confirmação, sem ação do cliente.
- **FR-015**: Cartões emitidos antes desta mudança MUST ser registrados na bandeira pela mesma
  rotina, com o limite total, o limite utilizado e a inadimplência que tinham no banco.

**Banco: autorização de compras**

- **FR-016**: O banco MUST continuar conferindo que os dados informados (número, validade e CVV)
  são do cartão do pagador; se não forem, recusa como "cartão não autorizado" sem consultar a
  bandeira.
- **FR-017**: Um cartão pendente de registro MUST ter o pagamento recusado com o motivo "cartão
  pendente de registro", sem consultar a bandeira.
- **FR-018**: Para um cartão ativo, o banco MUST pedir a autorização à bandeira e registrar o
  resultado: na aprovação, a compra na fatura do ciclo com o código de autorização da bandeira;
  na recusa, a autorização recusada com o motivo da bandeira (RN-03). O banco MUST NOT decidir
  pelo limite nem pela inadimplência.
- **FR-019**: Sem resposta válida da bandeira (fora do ar, tempo esgotado, erro, resposta
  inválida ou proteção contra falhas aberta), o banco MUST recusar o pagamento com o motivo
  "serviço de pagamento indisponível". Uma compra MUST NOT ser aprovada sem aprovação da bandeira (RN-05).
- **FR-020**: Ao registrar uma compra aprovada, o banco MUST confirmar a autorização na bandeira
  de forma confiável (entrega garantida pelo menos uma vez, mesmo com a bandeira fora do ar
  nesse instante), para que o limite não seja devolvido pela regra do FR-007.
- **FR-021**: Uma recusa "serviço de pagamento indisponível" MUST NOT ser tratada como resultado final da
  chave de idempotência: repetir o pagamento com a mesma chave consulta a bandeira de novo. As
  demais regras de idempotência do pagamento de cobrança continuam valendo.
- **FR-022**: Um motivo de recusa desconhecido vindo da bandeira MUST virar uma recusa com
  motivo genérico ("recusada pela bandeira"), guardando o código recebido.
- **FR-023**: A parcela única (à vista) MUST ser enviada à bandeira em toda autorização até que o
  parcelamento (#69) exista.

**Banco: avisos à bandeira**

- **FR-024**: Ao concluir o pagamento de uma fatura, o banco MUST avisar a bandeira para liberar
  o valor das compras da fatura, por um aviso gravado junto com o pagamento e entregue pelo
  menos uma vez (outbox) (RN-04). O pagamento da fatura MUST NOT depender da bandeira estar no
  ar.
- **FR-025**: Quando uma fatura vence sem pagamento, o banco MUST avisar a bandeira da
  inadimplência do cartão, também pelo outbox.
- **FR-026**: O banco MUST guardar uma cópia do limite (total e disponível) só para exibição,
  atualizada com o que a bandeira informa no registro, em cada autorização e após os avisos; a
  tela do cartão mostra essa cópia e funciona com a bandeira fora do ar (RN-08).

**Resiliência, observabilidade e segurança**

- **FR-027**: Toda chamada do banco à bandeira MUST ter tempo limite; só operações idempotentes
  (com chave de idempotência) podem ser repetidas automaticamente; falhas seguidas MUST abrir uma
  proteção que recusa na hora por um intervalo e depois testa a bandeira de novo (RN-05).
- **FR-028**: Uma falha ou lentidão da bandeira MUST NOT afetar as funções do banco que não
  dependem dela (transferências, consultas, faturas, pagamento de fatura).
- **FR-029**: O contexto de rastreamento MUST atravessar as chamadas e os avisos entre banco e
  bandeira, formando um único trace por operação (RN-06).
- **FR-030**: O banco MUST expor métricas de latência das chamadas à bandeira, de recusas por
  motivo (incluindo "serviço de pagamento indisponível") e do estado da proteção contra falhas; a bandeira
  MUST expor métricas das próprias decisões.
- **FR-031**: Número completo e CVV MUST NOT aparecer em logs, traces nem métricas de nenhum dos
  dois serviços; quando o cartão precisa ser identificado, usa-se bandeira e 4 últimos dígitos
  (RN-07). O CVV nunca sai do banco.
- **FR-031a**: Toda comunicação entre banco e bandeira MUST usar TLS, inclusive no ambiente
  local. O banco MUST validar o certificado da bandeira e MUST NOT enviar dados sem TLS ou para
  um certificado em que não confia; nesse caso o resultado é o mesmo de bandeira fora do ar.
- **FR-032**: A credencial entre banco e bandeira e o material de TLS (chaves privadas) MUST vir
  de configuração fora do repositório. Só valores de desenvolvimento, sem uso fora do ambiente
  local e do CI, podem ficar como padrão no `docker-compose.yml`, como a chave JWT; as chaves
  privadas de TLS nunca entram no repositório, nem as de desenvolvimento.

**Entrega**

- **FR-033**: O ambiente local (Compose) MUST subir a bandeira com healthcheck, e o banco MUST
  subir mesmo com a bandeira fora do ar.
- **FR-034**: O CI MUST executar os testes da bandeira e testes de contrato que verificam que o
  cliente do banco e a bandeira seguem o mesmo contrato HTTP.
- **FR-035**: O frontend MUST permitir escolher o limite na solicitação, mostrar o cartão
  pendente de registro e ter mensagens para os motivos "serviço de pagamento indisponível",
  "inadimplência", "cartão pendente de registro" e "recusada pela bandeira", em desktop e
  celular.
- **FR-036**: As mudanças no contrato HTTP do banco (limite na solicitação, estado do cartão e
  novos motivos de recusa) MUST ser compatíveis com os consumidores atuais ou versionadas, e os
  novos tipos de erro MUST ser documentados.

### Key Entities *(include if feature involves data)*

- **Cartão** (Cartões, no banco): ganha o estado (pendente de registro ou ativo) e o limite
  escolhido; o limite passa a ser uma cópia para exibição, não mais usada para decidir.
- **Autorização do cartão** (Cartões, no banco): continua registrando cada tentativa; o código
  de autorização e o motivo da recusa passam a vir da bandeira, e há os motivos novos.
- **Aviso à bandeira** (Cartões, no banco): confirmação de autorização, pagamento de fatura e
  inadimplência, gravados junto com a operação que os gera e entregues pelo menos uma vez.
- **Cartão na bandeira** (serviço de bandeira): identificação, bandeira, validade, limite total,
  limite utilizado, estado (ativo ou bloqueado) e faturas em atraso; sem CVV.
- **Autorização na bandeira** (serviço de bandeira): decisão por chave de idempotência, com
  valor, estabelecimento, parcelas, estado (reservada, confirmada ou desfeita) e prazo da
  reserva.
- **Aviso recebido** (serviço de bandeira): registro dos avisos já tratados, para não aplicar o
  mesmo aviso duas vezes.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das compras aprovadas têm uma aprovação correspondente na bandeira; nenhuma
  compra é aprovada com a bandeira fora do ar (verificado por teste com a bandeira desligada).
- **SC-002**: Com a bandeira fora do ar ou lenta, o cliente recebe a recusa "serviço de
  pagamento indisponível" em até 5 segundos; com a proteção contra falhas aberta, em menos de 1 segundo.
- **SC-003**: Com a bandeira fora do ar, transferências, consultas e pagamento de fatura
  continuam com o mesmo resultado de antes (testes dessas funções passam com a bandeira
  desligada).
- **SC-004**: Reentregar um aviso de pagamento de fatura qualquer número de vezes libera o
  limite exatamente uma vez.
- **SC-005**: Um cartão pendente de registro fica ativo em até 5 minutos depois que a bandeira
  volta, sem ação do cliente.
- **SC-006**: Uma aprovação que o banco não registrou devolve o limite em até 15 minutos.
- **SC-007**: Todo pagamento com cartão pode ser seguido num único trace do banco até a
  bandeira.
- **SC-008**: Nenhuma ocorrência de número completo ou CVV em logs e telemetria dos dois
  serviços durante a suíte de testes e a validação manual.
- **SC-009**: Os testes de contrato entre banco e bandeira e os testes dos dois serviços passam
  no CI.

## Assumptions

- O serviço de bandeira é um simulador de bandeira para estudo, no mesmo repositório (por
  exemplo `src/bandeira`). A emenda 1.5.0 da constituição (issue #88, PR #89) acrescentou
  `src/bandeira/` à estrutura obrigatória do repositório e definiu quais princípios valem para
  ela.
- O banco continua sendo o emissor: deriva número e CVV, confere os dados informados e guarda
  faturas, compras e juros. A bandeira identifica o cartão pelo número registrado (enviado no
  registro e nas autorizações) e nunca recebe o CVV.
- A faixa do limite (R$ 100,00 a R$ 5.000,00) é um padrão configurável; o máximo coincide com o
  limite padrão de hoje. Não há alteração de limite depois da emissão nesta spec.
- "Cartão bloqueado" existe no contrato da bandeira como motivo de recusa, mas o banco ainda não
  tem função de bloquear cartão; o motivo fica pronto para uso futuro e já tem mensagem.
- O motivo "inadimplência" substitui o atual "fatura vencida" na decisão da bandeira; a mensagem
  ao cliente mantém o sentido de hoje.
- O pagamento de cobrança continua no módulo Cobranças chamando o contrato de autorização de
  Cartões; só o que acontece dentro de Cartões muda. A chamada à bandeira acontece enquanto o
  pagamento está em andamento, limitada pelo tempo limite do FR-027.
- A autenticação entre banco e bandeira é por chave de API em cabeçalho, sobre TLS; mTLS fica
  fora do escopo. No ambiente local e no CI, o certificado da bandeira é emitido por uma
  autoridade de desenvolvimento em que só o banco confia, gerada fora do repositório.
- A criptografia dos dados do cartão na camada de aplicação, com chave mestra e chaves de
  trabalho rotativas, fica fora do escopo e tem issue própria (#87). Nesta spec, a proteção em
  trânsito é o TLS e a redução dos dados enviados (CVV e nome não saem do banco).
- O parcelamento (#69) e o novo fluxo de cobrança (#70) estão fora do escopo: a autorização já
  leva a quantidade de parcelas, sempre 1.
- A bandeira usa a mesma stack, observabilidade e regras de qualidade do Bank, onde fizerem
  sentido para um serviço separado; o plano define os detalhes.
