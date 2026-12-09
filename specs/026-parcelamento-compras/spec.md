# Feature Specification: Parcelamento de compras e adiantamento de fatura no cartão

**Feature Branch**: `026-parcelamento-compras`

**Created**: 2026-12-02

**Status**: Draft

**Input**: Issue #69, "Cartão: parcelamento de compras (parcela mínima de R$ 30,00)", com o
complemento do usuário que substitui a RN-03 (juros acima de 12x, teto de 24x) e detalha a RN-04
(todas as parcelas lançadas na aprovação, adiantamento de fatura). O segundo complemento
(pagamento parcial de fatura e estorno de compra) foi separado na clarificação de 2026-12-09
para a spec 027. Depende da #68 (bandeira externa, spec 025, já entregue).

## Contexto

Hoje toda compra no cartão entra à vista na fatura do ciclo: a compra aprovada fica ligada à
fatura da competência da data da compra (fechamento dia 07, vencimento dia 10 ou próximo dia
útil) e vira lançamento no processamento diário. Existe uma única fatura por cartão e
competência, e ela só pode ser paga depois de liberada (após o fechamento), pelo valor total,
com juros de atraso se vencida.

Desde a spec 025 a bandeira é a dona do limite: ela autoriza a compra informando a quantidade de
parcelas (hoje sempre 1, FR-023 da 025), reserva o valor no limite e libera o limite quando o
banco avisa o pagamento da fatura. O banco guarda faturas, compras e juros.

Esta spec coloca o parcelamento no pagamento de cobrança com cartão (o "checkout" do Bank), com
juros a partir de 13x, lança todas as parcelas nas faturas já na aprovação e permite pagar uma
fatura antes do fechamento para liberar limite. O parcelamento e a fatura ficam no módulo
Cartões e no contrato dele; o módulo Cobranças passa a informar a quantidade de parcelas
escolhida. O pagamento parcial de fatura e o estorno de compra ficam para a spec 027.

## Clarifications

### Session 2026-12-02

- Q: O adiantamento vale só para a fatura do ciclo atual ou também para as faturas futuras que
  só têm parcelas? → A: qualquer fatura não fechada, inclusive as futuras (antecipa as parcelas
  lançadas nela, sem desconto).
- (As respostas sobre pagamento parcial e estorno desta sessão foram levadas para a spec 027.)

### Session 2026-12-09

- Q: A spec 026 cobre tudo ou o pagamento parcial e o estorno saem para outra spec? → A: saem;
  a 026 fica com parcelamento, opções de parcelamento, parcelas na fatura e adiantamento, e o
  pagamento parcial e o estorno vão para a spec 027, com issue própria.
- Q: As opções de parcelamento levam em conta o limite disponível? → A: todas as opções válidas
  pelas regras de valor aparecem; as que têm total acima da cópia do limite disponível vêm
  marcadas como "acima do limite disponível", mas podem ser escolhidas, e a bandeira decide.
- Q: Pode adiantar uma fatura não fechada com uma fatura vencida sem pagamento? → A: não; o
  adiantamento é rejeitado com erro de negócio e a tela desabilita a opção de adiantar, indicando
  que a fatura vencida deve ser paga primeiro.
- Q: O "quanto falta" de uma compra parcelada conta todas as parcelas seguintes ou só as não
  pagas? → A: só as seguintes ainda não pagas; parcelas adiantadas aparecem como pagas e não
  entram no "falta".
- Q: Juros do parcelamento com meio centavo exato arredondam para cima ou para o par? → A: para
  o par mais próximo (arredondamento bancário): R$ 2,005 → R$ 2,00; R$ 2,015 → R$ 2,02.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Pagar uma cobrança parcelada (Priority: P1)

Ao pagar uma cobrança com o cartão, o cliente vê as opções de parcelamento válidas para aquele
valor (quantidade de parcelas, valor de cada parcela, juros e total) e escolhe uma. O banco pede a
autorização à bandeira com a quantidade escolhida e o valor total (com juros, se houver). Aprovada
a compra, todas as parcelas já aparecem nas faturas dos meses seguintes, cada uma como "parcela N
de X".

**Why this priority**: é o objetivo da issue. Sem a compra parcelada nenhuma outra história tem
efeito.

**Independent Test**: pagar uma cobrança de R$ 300,00 em 3x e verificar a autorização na bandeira
com 3 parcelas e R$ 300,00, três parcelas de R$ 100,00 nas faturas da competência da compra e das
duas seguintes, e o limite disponível reduzido em R$ 300,00.

**Acceptance Scenarios**:

1. **Given** um cartão ativo com limite disponível suficiente, **When** o cliente paga uma
   cobrança de R$ 300,00 em 3x, **Then** a bandeira recebe 3 parcelas e R$ 300,00, aprova, e as
   faturas da competência da compra e das duas competências seguintes recebem uma parcela de
   R$ 100,00 cada, indicadas como "parcela 1 de 3", "2 de 3" e "3 de 3".
2. **Given** uma cobrança de R$ 100,00, **When** o cliente paga em 3x, **Then** as parcelas são
   R$ 33,34, R$ 33,33 e R$ 33,33 (a diferença de centavos fica na primeira) e somam R$ 100,00.
3. **Given** uma cobrança de R$ 1.000,00, **When** o cliente paga em 14x, **Then** o total da
   compra é R$ 1.040,00 (juros de 4%), a bandeira recebe 14 parcelas e R$ 1.040,00, e as 14
   parcelas somam R$ 1.040,00.
4. **Given** uma cobrança de R$ 50,00, **When** o cliente pede 2x, **Then** o pagamento é
   rejeitado com erro de validação na quantidade de parcelas (abaixo de R$ 60,00 só à vista), sem
   consultar a bandeira.
5. **Given** a bandeira recusa a compra parcelada (limite insuficiente para o total, por exemplo),
   **When** o pagamento termina, **Then** nenhuma parcela é lançada em fatura nenhuma e a recusa
   aparece como hoje.
6. **Given** o mesmo pagamento parcelado enviado duas vezes com a mesma chave de idempotência,
   **When** a segunda requisição chega, **Then** o cliente recebe o resultado original e as
   parcelas não são lançadas de novo.
7. **Given** um pagamento sem quantidade de parcelas informada, **When** ele é processado,
   **Then** a compra é à vista (1 parcela), como antes desta spec.
8. **Given** uma cobrança de R$ 450,25, **When** o cliente paga em 13x, **Then** os juros de 2%
   (R$ 9,005) são arredondados para R$ 9,00 (centavo par) e o total da compra é R$ 459,25.

---

### User Story 2 - Ver as opções de parcelamento antes de pagar (Priority: P1)

Antes de confirmar o pagamento, o cliente vê só as opções que ele pode escolher para aquele
valor: de 1x até o máximo permitido, cada uma com o valor da parcela, se tem juros e o total.

**Why this priority**: o cliente só escolhe bem se vê o custo de cada opção; e a tela não pode
oferecer uma opção que o banco vai rejeitar.

**Independent Test**: consultar as opções para R$ 59,99, R$ 360,00, R$ 1.000,00 e R$ 10.000,00 e
conferir quantidade máxima, valores das parcelas, juros e totais com as regras.

**Acceptance Scenarios**:

1. **Given** uma cobrança de R$ 59,99, **When** o cliente abre o pagamento com cartão, **Then** só
   aparece a opção à vista.
2. **Given** uma cobrança de R$ 360,00, **When** o cliente abre as opções, **Then** aparecem de 1x
   a 12x sem juros (12x de R$ 30,00) e nenhuma opção acima, porque a parcela com juros ficaria
   abaixo de R$ 30,00.
3. **Given** uma cobrança de R$ 10.000,00, **When** o cliente abre as opções, **Then** aparecem de
   1x a 24x; de 13x a 24x cada opção mostra os juros (2% a 24%) e o total com juros.
4. **Given** qualquer opção mostrada, **When** o cliente a escolhe e paga, **Then** os valores
   lançados nas faturas são exatamente os mostrados.
5. **Given** uma cobrança de R$ 1.000,00 e limite disponível de R$ 1.100,00, **When** o cliente
   abre as opções, **Then** de 1x a 17x (total até R$ 1.100,00) aparecem normais e de 18x a 24x
   aparecem marcadas como "acima do limite disponível", mas continuam selecionáveis; se escolhida,
   a bandeira decide e a recusa aparece como hoje.

---

### User Story 3 - Ver as parcelas na fatura e quanto falta (Priority: P2)

Na fatura, cada parcela aparece com a descrição da compra, "parcela N de X" e quanto falta pagar
daquela compra depois dessa parcela. As faturas futuras já mostram as parcelas lançadas e o total
previsto.

**Why this priority**: é como o cliente acompanha o compromisso assumido; depende da US1 para ter
o que mostrar.

**Independent Test**: depois de uma compra de R$ 300,00 em 3x, abrir as três faturas e verificar
"parcela N de X", o valor e o quanto falta em cada uma.

**Acceptance Scenarios**:

1. **Given** uma compra de R$ 300,00 em 3x, **When** o cliente abre a fatura da competência da
   compra, **Then** vê "parcela 1 de 3", R$ 100,00 e "faltam R$ 200,00 (2 parcelas)".
2. **Given** a mesma compra, **When** o cliente abre a fatura da última parcela, **Then** vê
   "parcela 3 de 3" e que não falta nada.
3. **Given** compras parceladas em andamento, **When** o cliente lista as faturas do cartão,
   **Then** as faturas futuras aparecem com o total já lançado, separadas das faturas do ciclo
   atual e das passadas.
4. **Given** uma compra à vista, **When** o cliente abre a fatura, **Then** ela aparece como
   hoje, sem indicação de parcela.
5. **Given** uma compra de R$ 300,00 em 3x com a fatura da parcela 3 já adiantada, **When** o
   cliente abre a fatura da parcela 1, **Then** vê "faltam R$ 100,00 (1 parcela)" e a parcela 3
   indicada como paga.

---

### User Story 4 - Adiantar o pagamento da fatura para liberar limite (Priority: P2)

O cliente pode pagar uma fatura antes do fechamento para liberar limite. Ele paga o total
lançado até aquele momento, e só esse valor é liberado na bandeira. Compras feitas depois do
pagamento e antes do fechamento entram numa nova fatura da mesma competência, que segue o ciclo
normal.

**Why this priority**: com as parcelas lançadas de uma vez, o limite fica comprometido por meses;
o adiantamento é o jeito de o cliente recuperar limite. Mas o parcelamento funciona sem ele.

**Independent Test**: com uma fatura aberta de R$ 500,00, pagar antes do fechamento e verificar o
débito na carteira, o limite liberado de R$ 500,00 na bandeira e, após uma nova compra antes do
fechamento, uma segunda fatura da mesma competência com essa compra.

**Acceptance Scenarios**:

1. **Given** uma fatura aberta (antes do fechamento) com R$ 500,00 lançados e saldo suficiente
   na carteira, **When** o cliente paga a fatura, **Then** R$ 500,00 são debitados da carteira,
   sem juros, a fatura fica paga e a bandeira é avisada para liberar R$ 500,00.
2. **Given** a fatura do item anterior paga, **When** o cliente faz uma compra antes do
   fechamento da mesma competência, **Then** a compra entra numa nova fatura da mesma
   competência, com o mesmo fechamento e vencimento, e a fatura paga não muda.
3. **Given** a fatura adiantada e nenhuma compra depois do pagamento, **When** chega o
   fechamento, **Then** não é criada outra fatura para aquela competência.
4. **Given** uma fatura aberta com total zero, **When** o cliente tenta pagá-la, **Then** o
   pagamento é rejeitado (nada a pagar).
5. **Given** o pagamento adiantado enviado duas vezes com a mesma chave de idempotência, **When**
   a segunda requisição chega, **Then** o resultado original é devolvido, sem novo débito nem
   nova liberação.
6. **Given** a bandeira fora do ar no momento do adiantamento, **When** o cliente paga, **Then** o
   pagamento é concluído e a liberação chega à bandeira quando ela voltar (como o pagamento de
   fatura da spec 025).
7. **Given** uma compra de R$ 300,00 em 3x e a fatura da parcela 3 (futura) com só essa parcela,
   **When** o cliente adianta essa fatura, **Then** paga R$ 100,00, a bandeira libera R$ 100,00 e
   a parcela 3 aparece como paga, sem alterar as parcelas 1 e 2.
8. **Given** a fatura futura do item anterior paga, **When** uma nova compra parcelada tem uma
   parcela naquela competência, **Then** essa parcela vai para uma nova fatura da mesma
   competência.
9. **Given** o cartão com uma fatura vencida sem pagamento, **When** o cliente tenta adiantar
   uma fatura não fechada, **Then** o pagamento é rejeitado com erro de negócio (fatura vencida
   pendente), sem débito e sem aviso à bandeira.

---

### User Story 5 - Telas de parcelamento e adiantamento (Priority: P3)

No pagamento de cobrança com cartão, o cliente escolhe as parcelas numa lista com as opções
válidas. Na fatura, vê as parcelas e quanto falta, a lista inclui as faturas futuras e ele pode
adiantar uma fatura não fechada. Tudo em desktop e celular.

**Why this priority**: o backend já entrega as regras; a tela é a última camada.

**Independent Test**: percorrer no navegador, em largura de desktop e de celular, o pagamento
parcelado, as faturas com parcelas, as faturas futuras e o adiantamento.

**Acceptance Scenarios**:

1. **Given** o pagamento de cobrança com cartão, **When** o cliente abre a escolha de parcelas,
   **Then** vê cada opção como "N x R$ valor", com "sem juros" ou o percentual de juros e o total,
   e as opções acima do limite disponível aparecem marcadas, mas selecionáveis.
2. **Given** uma fatura com parcelas, **When** o cliente a abre, **Then** vê "parcela N de X" e
   quanto falta em cada compra parcelada.
3. **Given** uma fatura aberta com valor lançado, **When** o cliente escolhe adiantar o
   pagamento, **Then** vê o valor a pagar, o aviso de que compras novas irão para outra fatura da
   mesma competência, e confirma.
4. **Given** o cartão com uma fatura vencida sem pagamento, **When** o cliente abre uma fatura não
   fechada, **Then** a opção de adiantar aparece desabilitada, com a indicação de que a fatura
   vencida deve ser paga primeiro.
5. **Given** compras parceladas em andamento, **When** o cliente abre a lista de faturas,
   **Then** vê as faturas futuras com o total já lançado, separadas da atual e das passadas.

---

### Edge Cases

- Compra de exatamente R$ 60,00: permite 1x e 2x (2 parcelas de R$ 30,00).
- Compra cuja divisão dá dízima (R$ 100,00 em 3x): os centavos que sobram vão para a primeira
  parcela; nenhuma parcela fica abaixo de R$ 30,00 por causa disso.
- Quantidade de parcelas pedida acima do máximo permitido para o valor, acima de 24, zero ou
  negativa: erro de validação, sem consultar a bandeira.
- Compra em 13x a 24x de valor tal que a parcela com juros fique abaixo de R$ 30,00: a opção não
  aparece e é rejeitada se pedida.
- Compra feita depois do fechamento do mês (dia 08 em diante): a primeira parcela vai para a
  fatura da competência seguinte, como a compra à vista hoje, e as demais nas seguintes a ela.
- Parcela que cai numa competência cuja fatura ainda não existe: a fatura é criada já com a
  parcela, aberta, com as datas daquela competência.
- Parcela que cai numa competência cuja fatura já foi adiantada (paga antes do fechamento): a
  parcela vai para outra fatura da mesma competência, não para a paga.
- Duas compras simultâneas no mesmo cartão lançando parcelas nas mesmas faturas futuras: os
  totais das faturas ficam corretos (nenhum lançamento se perde).
- Bandeira aprovou a compra parcelada mas o banco não conseguiu registrá-la: nenhuma parcela fica
  lançada e o limite é devolvido pela regra da spec 025 (FR-007 da 025).
- Pagamento adiantado com a fatura recebendo uma compra ao mesmo tempo: ou a compra entra na
  fatura antes do pagamento (e é paga junto), ou entra na nova fatura da competência; nunca fica
  numa fatura paga sem ter sido paga.
- Pagamento adiantado sem saldo suficiente na carteira: rejeitado como o pagamento de fatura de
  hoje, sem liberar limite.
- Fatura adiantada: não vence, não gera juros de atraso nem aviso de inadimplência.
- Adiantamento com fatura vencida sem pagamento no cartão: rejeitado com erro de negócio
  (FR-016a); depois de pagar a vencida, o adiantamento volta a ser permitido.
- Liberação de limite na bandeira: o pagamento de uma fatura libera o valor das parcelas e
  compras dela (os juros do parcelamento estão no valor das parcelas e foram reservados no
  limite); juros de atraso não consomem nem liberam limite.

## Requirements *(mandatory)*

### Functional Requirements

**Regras do parcelamento**

- **FR-001**: Uma compra no cartão MUST poder ser feita em 1 a 24 parcelas mensais; 1 parcela é
  a compra à vista.
- **FR-002** (RN-01): Nenhuma parcela MUST ficar abaixo de R$ 30,00. Uma quantidade de parcelas
  só é válida se o valor de cada parcela (já com juros, quando houver) for de pelo menos R$ 30,00.
  Compras abaixo de R$ 60,00 só podem ser à vista.
- **FR-003** (RN-03): De 1x a 12x a compra não tem juros. De 13x a 24x o total da compra MUST ser
  o valor da cobrança acrescido de 2% por parcela acima de 12 (13x: 2%; 14x: 4%; ...; 24x: 24%),
  calculado sobre o valor da cobrança e arredondado ao centavo pelo par mais próximo
  (arredondamento bancário: meio centavo exato vai para o centavo par; R$ 2,005 → R$ 2,00 e
  R$ 2,015 → R$ 2,02).
- **FR-004** (RN-02): As parcelas MUST somar exatamente o total da compra (com juros, quando
  houver). Todas têm o mesmo valor, truncado ao centavo, e a diferença de centavos fica na
  primeira parcela.
- **FR-005**: O banco MUST rejeitar com erro de validação, sem consultar a bandeira, um pagamento
  com quantidade de parcelas inválida para o valor (fora de 1 a 24 ou que viole o FR-002).
- **FR-006**: Um pagamento com cartão sem quantidade de parcelas informada MUST ser tratado como
  à vista, mantendo o comportamento atual para os consumidores existentes.

**Opções de parcelamento**

- **FR-007** (RN-06): O banco MUST oferecer ao cliente autenticado, para um valor de compra, a
  lista das opções válidas: quantidade de parcelas, valor da primeira e das demais parcelas,
  percentual de juros (zero até 12x) e total. A lista MUST usar exatamente as mesmas regras e
  valores aplicados no pagamento.
- **FR-007a**: Cada opção MUST indicar se o total passa do limite disponível da cópia guardada
  pelo banco (FR-026 da spec 025). A indicação é só informativa: a opção continua válida e
  selecionável, e a decisão é da bandeira na autorização.

**Autorização e lançamento**

- **FR-008**: O banco MUST pedir a autorização à bandeira com a quantidade de parcelas escolhida
  e o total da compra (com juros, quando houver). A bandeira reserva esse total no limite.
- **FR-009** (RN-04): Quando a compra é aprovada e registrada, o banco MUST lançar todas as
  parcelas na mesma operação: a parcela 1 na fatura da competência da data da compra e a parcela
  N na fatura da competência N − 1 meses depois. Faturas que ainda não existem MUST ser criadas
  abertas, com as datas da competência.
- **FR-010** (RN-05): Cada parcela lançada MUST identificar a compra de origem, o número da
  parcela e a quantidade total ("parcela N de X"), e somar no total da sua fatura. As parcelas
  ficam visíveis nas faturas logo após a aprovação.
- **FR-011**: Se a bandeira recusar ou não responder, ou se o registro da compra falhar, nenhuma
  parcela MUST ficar lançada. As regras de idempotência, de indisponibilidade da bandeira e de
  devolução de reserva não confirmada da spec 025 continuam valendo para a compra parcelada.
- **FR-012**: Parcelas e compras lançadas são imutáveis (constituição, Princípio IV): nada é
  alterado nem apagado; correções futuras (como o estorno da spec 027) são lançamentos novos.

**Fatura**

- **FR-013** (RN-06): O detalhe da fatura MUST mostrar, para cada parcela, a compra de origem,
  "parcela N de X", o valor e quanto falta pagar daquela compra: valor e quantidade das parcelas
  seguintes que ainda não foram pagas. Parcelas seguintes já pagas por adiantamento MUST aparecer
  como pagas e não entram no "falta". Compras à vista aparecem como hoje.
- **FR-014**: A lista de faturas do cartão MUST incluir as faturas futuras que já têm parcelas,
  com o total lançado até o momento, distinguindo-as da fatura do ciclo atual e das passadas.
- **FR-015**: O pagamento de uma fatura MUST avisar a bandeira para liberar o valor das parcelas
  e compras dela, como na spec 025 (FR-024). Juros de atraso MUST NOT consumir nem liberar
  limite. Ao fim do pagamento de todas as faturas de uma compra, o limite liberado MUST ser igual
  ao total reservado.

**Adiantamento de fatura**

- **FR-016**: O cliente MUST poder pagar qualquer fatura não fechada que tenha valor lançado: a
  do ciclo atual ou uma futura (o que, na prática, antecipa as parcelas lançadas nela, sem
  desconto). O valor pago é o total lançado nela no momento do pagamento, sem juros, debitado da
  carteira na mesma transação, com chave de idempotência, como o pagamento de fatura atual.
- **FR-016a**: O adiantamento MUST ser rejeitado com erro de negócio, sem débito e sem aviso à
  bandeira, enquanto o cartão tiver fatura vencida sem pagamento. A consulta da fatura MUST
  informar se o adiantamento está disponível e, se não, o motivo, para a tela desabilitar a
  opção.
- **FR-017**: O adiantamento MUST liberar na bandeira só o valor pago, pelo mesmo aviso de
  pagamento de fatura da spec 025 (entregue pelo menos uma vez, sem liberar duas vezes).
- **FR-018**: Uma fatura paga MUST NOT receber novos lançamentos. Uma compra ou parcela cuja
  competência tenha só fatura paga MUST ir para uma nova fatura da mesma competência, com o mesmo
  fechamento e vencimento; essa nova fatura segue o ciclo normal (fecha, é liberada, vence, pode
  ter juros de atraso e gerar inadimplência).
- **FR-019**: Pode haver mais de uma fatura por cartão e competência, mas no máximo uma não paga
  por vez. Fechamento, liberação, vencimento, juros e avisos à bandeira MUST funcionar para cada
  fatura da competência de forma independente.
- **FR-020**: Lançamento de compra ou parcela e pagamento da mesma fatura ao mesmo tempo MUST ser
  serializados: o lançamento entra antes do pagamento (e é pago junto) ou depois (na nova
  fatura), nunca numa fatura já paga.

**Contratos e telas**

- **FR-021**: As mudanças na API do banco (quantidade de parcelas no pagamento com cartão,
  consulta de opções, parcelas no detalhe da fatura, faturas futuras, pagamento de fatura não
  fechada) MUST ser aditivas e
  compatíveis com os consumidores atuais; os novos erros de validação MUST ser documentados
  (constituição, Princípio V).
- **FR-022**: O contrato com a bandeira já tem a quantidade de parcelas; a bandeira MUST aceitar
  pelo menos de 1 a 24 parcelas (o teto de 24 é regra do banco, validado antes da autorização) e
  continuar decidindo só pelo total (o FR-023 da spec 025 deixa de valer).
  O aviso de pagamento de fatura continua o mesmo da spec 025 e passa a valer também para a
  fatura adiantada.
- **FR-023**: O frontend MUST permitir escolher as parcelas no pagamento com cartão, mostrar as
  parcelas e quanto falta na fatura, listar as faturas futuras e permitir o adiantamento de
  fatura não fechada, em desktop e celular.

### Key Entities *(include if feature involves data)*

- **Compra no cartão** (Cartões): ganha a quantidade de parcelas, o valor original da cobrança,
  o percentual de juros e o total com juros. Continua ligada à cobrança por identificador.
- **Parcela** (Cartões): uma por parcela da compra, com número, quantidade total, valor e a
  fatura em que foi lançada. Imutável. Implementada como o próprio lançamento da fatura (plano,
  research R2), sem registro separado.
- **Fatura** (Cartões): passa a existir antes do ciclo (futura, criada pelas parcelas) e pode
  haver mais de uma por competência quando há adiantamento; ganha a indicação de que foi paga
  antes do fechamento.
- **Lançamento da fatura** (Cartões): além da compra à vista, passa a ter a parcela, com a compra
  de origem.
- **Opção de parcelamento** (Cartões): cálculo sem registro (quantidade, valores das parcelas,
  juros, total) usado na tela e no pagamento.
- **Autorização na bandeira** (serviço de bandeira): sem mudança de estrutura; passa a receber
  quantidades de 1 a 24.
- **Cobrança** (Cobranças): o pagamento com cartão repassa a quantidade de parcelas ao contrato
  de Cartões; Cobranças só conhece a compra por identificador.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Nenhuma parcela abaixo de R$ 30,00 é lançada em fatura (verificado por testes que
  percorrem todos os valores de R$ 0,01 a R$ 1.000,00, de centavo em centavo, e todas as
  quantidades de 1 a 24).
- **SC-002**: Em 100% das compras parceladas, a soma das parcelas é igual ao total da compra (com
  juros quando houver) e cada parcela está na fatura da competência certa.
- **SC-003**: Os valores mostrados nas opções de parcelamento são iguais, centavo a centavo, aos
  lançados nas faturas depois do pagamento.
- **SC-004**: Ao fim do pagamento de todas as faturas com parcelas de uma compra, o limite
  liberado na bandeira é igual ao total reservado na autorização.
- **SC-005**: Depois de adiantar uma fatura, o limite disponível exibido aumenta exatamente o
  valor pago assim que a bandeira processa o aviso.
- **SC-006**: Nenhuma compra ou parcela fica lançada numa fatura paga (verificado por teste com
  compras e pagamentos concorrentes).
- **SC-007**: O cliente escolhe as parcelas e conclui um pagamento parcelado em até 1 minuto, em
  desktop e celular.
- **SC-008**: Testes de unidade (cálculo, juros, arredondamento), integração e e2e passam no CI, e
  os consumidores atuais do pagamento com cartão continuam funcionando sem mudança.

## Assumptions

- O "checkout" do Bank é o pagamento de cobrança com cartão; é ali que o cliente escolhe as
  parcelas.
- O recebedor da cobrança continua recebendo o valor da cobrança como hoje, independentemente do
  parcelamento; os juros do parcelamento ficam com o banco emissor.
- A regra da parcela mínima vale sobre o valor da parcela já com juros (é o que o cliente paga
  por mês). Até 12x isso coincide com `floor(valor / 30,00)` da issue.
- O teto é 24 parcelas; 2% por parcela acima de 12 é juro simples sobre o valor da cobrança, não
  composto, como nos exemplos (13x: 2%; 14x: 4%).
- A bandeira reserva o total com juros, porque é o que o cliente deve; a liberação acompanha o
  valor das parcelas pagas em cada fatura.
- O adiantamento paga o total lançado na fatura no momento; fatura liberada continua sendo paga
  pelo total, como hoje.
- Parcelas lançadas em faturas futuras aparecem nessas faturas, mas não mudam o fechamento, a
  liberação nem o vencimento delas, que seguem as datas da competência.
- Pagamento parcial de fatura e estorno de compra (pelo cobrador ou pela bandeira) ficam para
  a spec 027. Cancelamento de compra pelo próprio cliente e antecipação de parcelas com desconto
  estão fora do escopo.
- O novo fluxo de cobrança (#70) e as notificações (#71/#72) estão fora do escopo.
