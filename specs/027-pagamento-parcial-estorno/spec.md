# Feature Specification: Pagamento parcial de fatura e estorno de compra no cartão

**Feature Branch**: `027-pagamento-parcial-estorno`

**Created**: 2026-12-11

**Status**: Draft

**Input**: Issue #92, "Cartão: pagamento parcial de fatura e estorno de compra", com o rascunho
retirado da spec 026 na clarificação de 2026-12-09 (comentário da issue). Depende da #69
(spec 026, já entregue): faturas múltiplas por competência e parcelas lançadas na aprovação.

## Contexto

Hoje uma fatura liberada só pode ser paga pelo total (com juros de atraso, se vencida). Quem não
tem o valor inteiro fica inadimplente e a bandeira passa a recusar compras. E uma compra no
cartão, inclusive em até 24 parcelas, não tem como ser desfeita.

Esta spec permite pagar só parte de uma fatura liberada, levando o restante com juros para uma
fatura seguinte, e estornar uma compra a pedido do cobrador ou por iniciativa da bandeira. É a
primeira vez que a bandeira avisa o banco: até aqui só o banco chamava a bandeira.

Termos usados aqui:

- **Valor a pagar**: total da fatura mais os juros de atraso do dia, se vencida.
- **Juros**: juros de atraso e juros do saldo anterior. Não consomem limite. Os juros do
  parcelamento (13x a 24x) fazem parte do valor das parcelas, consomem limite e não entram aqui.
- **Recebível**: o direito do cobrador sobre a cobrança paga com cartão (spec 014). É pago no 30º
  dia útil ou, antes disso, antecipado com taxa de 2%. O **valor recebido** é o que entrou na
  carteira dele: nada enquanto o recebível está pendente, o valor da cobrança se foi liquidado, ou
  o valor menos a taxa se foi antecipado.
- **Principal**: tudo na fatura que não é juros (compras, parcelas e saldo anterior, menos os
  estornos). Pode ser quitado por pagamento ou por crédito.

## Clarifications

### Session 2026-12-02 (trazida da spec 026)

- Q: O pagamento parcial vale também para fatura vencida? → A: sim; o mínimo e o restante contam
  os juros de atraso do dia, e pagar ao menos o mínimo tira a fatura da inadimplência.
- Q: O estorno pode ser de parte do valor da compra? → A: não, só da compra inteira.
- Q: O que acontece com o valor que o cobrador recebeu? → A: é debitado da carteira do cobrador
  no pedido do estorno; sem saldo, o pedido é rejeitado; se a bandeira recusar ou o prazo
  expirar, o valor volta para a carteira dele.

### Session 2026-12-11

- Q: No estorno de parcelas já pagas, o limite disponível pode passar do limite total? → A: não;
  o abatimento em fatura não fechada libera limite na aplicação, e a parte que vira crédito só
  libera quando o crédito é usado (substitui a RN-09 nesse ponto).
- Q: No estorno iniciado pela bandeira com o cobrador sem saldo, o que acontece com o valor
  devido? (substitui a RN-11) → A: vira dívida do cobrador, debitada automaticamente quando
  entrar saldo na carteira dele.
- Q: Como a bandeira simulada decide um pedido de estorno? → A: aprova sozinha depois de um prazo
  configurável; antes disso, um operador da bandeira pode aprovar ou recusar pela API dela.
- Q: Até quando o cobrador pode pedir o estorno? → A: até 30 dias depois da compra (configurável);
  o estorno iniciado pela bandeira não tem prazo.

### Session 2026-12-11 (plano)

- Constatação: o cobrador só recebe no 30º dia útil, salvo se antecipar. Decorre das regras já
  decididas ("debitar o valor que ele recebeu"): se ele ainda não recebeu, não há débito nem
  exigência de saldo; o recebível fica suspenso até a decisão e é cancelado se aprovado.
- Constatação: o aviso da bandeira é buscado pelo banco no canal autenticado que já existe, em vez
  de a bandeira chamar o banco (research R6); o FR-021 e o cenário 4 da US3 foram ajustados.
- Ajustes da análise: a introdução da US2 e o cenário 7 passam a seguir o FR-010a; a dívida do
  FR-020 vale também para a aprovação tardia; antes de pedir, o cobrador vê quanto será debitado
  (zero se ainda não recebeu).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Pagar só parte da fatura (Priority: P1)

Com a fatura liberada para pagamento, o cliente pode pagar qualquer valor entre o mínimo (30% do
valor a pagar) e o total. O que faltar vai para a próxima fatura como saldo anterior, acrescido
de juros de 15% ao mês.

**Why this priority**: dá ao cliente uma saída além de pagar tudo ou ficar inadimplente, e não
depende do estorno.

**Independent Test**: com uma fatura liberada de R$ 1.000,00, pagar R$ 300,00 e verificar o débito
de R$ 300,00, a liberação de R$ 300,00 na bandeira e, na próxima fatura, o saldo anterior de
R$ 700,00 e os juros de R$ 105,00.

**Acceptance Scenarios**:

1. **Given** uma fatura liberada de R$ 1.000,00, **When** o cliente consulta o pagamento,
   **Then** vê o total (R$ 1.000,00) e o mínimo (R$ 300,00).
2. **Given** a mesma fatura, **When** o cliente paga R$ 300,00, **Then** R$ 300,00 são debitados
   da carteira, a fatura fica paga parcialmente, a bandeira libera R$ 300,00 e a próxima fatura
   recebe "saldo anterior" de R$ 700,00 e "juros do saldo anterior" de R$ 105,00.
3. **Given** a mesma fatura, **When** o cliente tenta pagar R$ 299,99, **Then** o pagamento é
   rejeitado com erro de validação no valor (abaixo do mínimo), sem débito.
4. **Given** a mesma fatura, **When** o cliente tenta pagar R$ 1.000,01, **Then** o pagamento é
   rejeitado com erro de validação no valor, sem débito.
5. **Given** uma fatura paga parcialmente dentro do prazo, **When** chega o dia seguinte ao
   vencimento, **Then** ela não é tratada como vencida nem gera aviso de inadimplência.
6. **Given** a taxa de juros do saldo anterior configurada em 10%, **When** o cliente paga
   parcialmente, **Then** os juros lançados na próxima fatura usam 10%.
7. **Given** a próxima fatura só com o saldo anterior de R$ 700,00 e os juros de R$ 105,00 (total
   de R$ 805,00), **When** o cliente consulta o pagamento, **Then** vê o mínimo de R$ 241,50.
8. **Given** a fatura do item anterior, **When** o cliente paga R$ 300,00, **Then** R$ 105,00
   quitam os juros, só R$ 195,00 são liberados na bandeira, e a fatura seguinte recebe saldo
   anterior de R$ 505,00 e juros de R$ 75,75.
9. **Given** a fatura de R$ 805,00 do item 7, **When** o cliente paga o total, **Then** a bandeira
   libera R$ 700,00, e todo o limite da fatura original de R$ 1.000,00 foi devolvido.
10. **Given** uma fatura de R$ 1.000,00 vencida com R$ 20,00 de juros de atraso no dia, **When** o
    cliente consulta o pagamento, **Then** vê R$ 1.020,00 a pagar e o mínimo de R$ 306,00.
11. **Given** a fatura vencida do item anterior, **When** o cliente paga R$ 306,00, **Then** os
    juros de atraso são quitados primeiro, a fatura sai da inadimplência, a bandeira é avisada e
    libera R$ 286,00, e a próxima fatura recebe saldo anterior de R$ 714,00 e juros de R$ 107,10.
12. **Given** um pagamento parcial já concluído, **When** a mesma requisição é repetida com a mesma
    chave de idempotência, **Then** o resultado original é devolvido, sem novo débito nem novos
    lançamentos.
13. **Given** um pagamento sem valor informado, **When** ele é processado, **Then** a fatura é paga
    pelo total, como antes desta spec.

---

### User Story 2 - Estorno de compra pelo cobrador (Priority: P1)

O cobrador que recebeu uma cobrança paga com cartão pede o estorno da compra. O que ele já
recebeu sai da carteira dele no pedido; se ainda não recebeu, o recebível fica suspenso. A bandeira
tem até 48 horas para decidir. Aprovado, o estorno é
aplicado nas faturas do cliente: o que está em fatura ainda não fechada é abatido nela; o que está
em fatura já fechada ou paga vira crédito na próxima fatura.

**Why this priority**: sem estorno, uma compra lançada não tem como ser desfeita. É independente
do pagamento parcial.

**Independent Test**: fazer uma compra de R$ 300,00 em 3x, pedir o estorno como cobrador, aprovar
na bandeira e verificar o abatimento nas faturas não fechadas, o crédito pela parcela de fatura
fechada e o limite liberado.

**Acceptance Scenarios**:

1. **Given** uma compra à vista de R$ 200,00 numa fatura aberta e o cobrador, que antecipou o
   recebível (recebeu R$ 196,00), com saldo, **When**
   ele pede o estorno, **Then** R$ 196,00 são debitados da carteira dele, o estorno fica
   "aguardando a bandeira", a fatura não muda e o cobrador e o cliente veem o pedido em andamento.
2. **Given** o estorno do item anterior aprovado antes do fechamento, **When** ele é aplicado,
   **Then** a fatura recebe o lançamento "estorno" de −R$ 200,00, o total diminui R$ 200,00 e a
   bandeira libera R$ 200,00.
3. **Given** uma compra de R$ 200,00 numa fatura já fechada, **When** o estorno é aprovado,
   **Then** a fatura fechada não muda, a próxima fatura não fechada recebe um crédito de R$ 200,00
   e nenhum limite é liberado ainda.
4. **Given** uma compra de R$ 300,00 em 3x com a parcela 1 numa fatura fechada e as parcelas 2 e 3
   em faturas futuras, **When** o estorno é aprovado, **Then** as faturas das parcelas 2 e 3
   recebem o abatimento de R$ 100,00 cada e a próxima fatura não fechada recebe também o crédito de
   R$ 100,00 pela parcela 1; a bandeira libera R$ 200,00 agora e os outros R$ 100,00 quando o
   crédito for usado.
5. **Given** um estorno pedido, **When** a bandeira o recusa, **Then** ele fica recusado, nada
   muda nas faturas, o valor volta para a carteira do cobrador e ele vê o motivo.
6. **Given** um estorno enviado à bandeira, **When** passam 48 horas sem resposta, **Then** ele
   fica expirado, nada muda nas faturas e o valor volta para a carteira do cobrador.
7. **Given** um estorno expirado, **When** a aprovação da bandeira chega depois, **Then** o
   estorno é aplicado nas faturas; o cobrador que já tinha recebido é debitado de novo, e o recebível
   ainda pendente é cancelado.
8. **Given** um aviso de aprovação entregue mais de uma vez, **When** o banco o recebe de novo,
   **Then** o estorno não é aplicado duas vezes.
9. **Given** uma compra já estornada ou com estorno em andamento, **When** alguém pede outro
   estorno dela, **Then** o pedido é rejeitado.
10. **Given** o cobrador que já recebeu e não tem saldo suficiente, **When** ele pede o estorno, **Then** o pedido é
    rejeitado, sem débito e sem envio à bandeira.
11. **Given** uma compra de R$ 1.000,00 em 14x (total de R$ 1.040,00) com todas as parcelas em
    faturas não fechadas, **When** o estorno é aprovado, **Then** o cliente recebe R$ 1.040,00 em abatimentos, a bandeira
    libera R$ 1.040,00 e o cobrador, que recebeu o valor da cobrança, é debitado só em R$ 1.000,00.
12. **Given** uma cobrança paga com cartão, **When** um usuário que não é o cobrador pede o
    estorno, **Then** recebe a mesma resposta de cobrança não encontrada.
13. **Given** uma compra feita há 30 dias, **When** o cobrador pede o estorno, **Then** o pedido é
    aceito; no 31º dia, é rejeitado por prazo encerrado, sem débito.
14. **Given** um cartão sem dívida e com o limite todo disponível, e uma compra de R$ 200,00 já
    paga, **When** o estorno é aprovado, **Then** o cliente recebe um crédito de R$ 200,00 e o
    limite disponível continua igual ao total.
15. **Given** o crédito do item anterior e uma nova compra de R$ 500,00 na mesma fatura, **When**
    ela fecha, **Then** o total é R$ 300,00 e a bandeira libera R$ 200,00; pago o total, libera os
    R$ 300,00 restantes.
16. **Given** um cobrador que ainda não recebeu, **When** ele pede o estorno, **Then** nada é
    debitado, mesmo sem saldo, e o recebível fica suspenso (não é pago nem antecipado); aprovado o
    estorno, o recebível é cancelado; recusado ou expirado, ele volta a valer.

---

### User Story 3 - Estorno iniciado pela bandeira (Priority: P2)

A bandeira pode iniciar o estorno de uma compra que autorizou, por exemplo numa contestação. O
banco recebe o aviso e aplica o estorno pelas mesmas regras, sem pedido do cobrador.

**Why this priority**: usa a aplicação de estorno da US2 e acrescenta outra origem.

**Independent Test**: com uma compra de R$ 200,00 em fatura aberta, iniciar o estorno na bandeira
e verificar o abatimento na fatura e o débito na carteira do cobrador, sem pedido no banco.

**Acceptance Scenarios**:

1. **Given** uma compra aprovada e o cobrador, que já recebeu, com saldo, **When** a bandeira inicia o estorno,
   **Then** ele é aplicado nas faturas e o valor recebido é debitado da carteira do cobrador.
2. **Given** o mesmo aviso entregue de novo, **When** o banco o recebe, **Then** nada muda.
3. **Given** um pedido do cobrador em andamento para a mesma compra, **When** chega o estorno
   iniciado pela bandeira, **Then** há um só estorno da compra, que fica aprovado, e o cobrador
   não é debitado de novo.
4. **Given** uma chamada aos avisos de estorno da bandeira sem a credencial do banco, ou um pedido
   para iniciar estorno sem a credencial do operador, **When** ela chega, **Then** é rejeitada como
   não autenticada e nada muda.
5. **Given** o cobrador com R$ 50,00 na carteira e um valor recebido de R$ 200,00, **When** a
   bandeira inicia o estorno, **Then** o estorno é aplicado ao cliente por inteiro, R$ 50,00 são
   debitados do cobrador e fica uma dívida de R$ 150,00, que ele vê.
6. **Given** a dívida de R$ 150,00 do item anterior, **When** o cobrador recebe R$ 100,00, **Then**
   os R$ 100,00 são debitados para a dívida, que cai para R$ 50,00, e o saldo fica em zero.
7. **Given** a dívida de R$ 50,00 restante, **When** ele recebe R$ 80,00, **Then** a dívida é
   quitada e o saldo fica em R$ 30,00.

---

### User Story 4 - Telas de pagamento parcial e estorno (Priority: P3)

O cliente escolhe quanto pagar da fatura e vê saldo anterior, juros, estornos e créditos. O
cobrador pede o estorno na cobrança recebida e acompanha o resultado. Tudo em desktop e celular.

**Why this priority**: o backend já entrega as regras; a tela é a última camada.

**Independent Test**: percorrer no navegador, em largura de desktop e de celular, o pagamento
parcial, a fatura seguinte, o pedido de estorno e cada estado dele.

**Acceptance Scenarios**:

1. **Given** uma fatura liberada, **When** o cliente abre o pagamento, **Then** vê o total, o
   mínimo e pode informar outro valor; ao informar menos que o total, vê antes de confirmar
   quanto irá para a próxima fatura e os juros.
2. **Given** um valor fora da faixa, **When** o cliente o informa, **Then** vê o erro no campo e
   não consegue confirmar.
3. **Given** uma fatura com saldo anterior, juros, estorno ou crédito, **When** o cliente a abre,
   **Then** cada um aparece identificado, e o estorno e o crédito mostram a compra de origem.
4. **Given** uma cobrança recebida no cartão, **When** o cobrador pede o estorno, **Then** vê o
   valor que sairá da carteira, confirma e passa a ver o estado do pedido.
5. **Given** uma cobrança com o prazo de estorno encerrado, **When** o cobrador a abre, **Then** a
   opção aparece desabilitada, com o motivo.
6. **Given** um estorno recusado ou expirado, **When** o cobrador abre a cobrança, **Then** vê o
   motivo e que o valor foi devolvido.
7. **Given** um cobrador com dívida de estorno, **When** ele abre a carteira, **Then** vê o valor
   restante e que os próximos recebimentos vão quitá-la.

---

### Edge Cases

**Pagamento parcial**

- Valor com mais de duas casas decimais, zero ou negativo: erro de validação no valor.
- Fatura vencida paga parcialmente depois que a fatura da competência seguinte já fechou: o
  restante vai para a primeira fatura posterior ainda não fechada, com juros de um único mês.
- A fatura da competência seguinte já foi adiantada (paga): o saldo anterior e os juros vão para
  uma nova fatura dessa competência (FR-018 da spec 026).
- Juros maiores que o valor pago (vencida há muito tempo): todo o valor quita juros, nada é
  liberado, e os juros não pagos vão dentro do saldo anterior, sem nunca liberar limite. A
  bandeira é avisada mesmo assim, para retirar a inadimplência.
- Fatura vencida quitada parcialmente com outra fatura vencida no cartão: o cartão continua
  inadimplente pela outra.
- Adiantamento de fatura com saldo anterior e juros: paga o total, e só o principal libera limite.
- Compra com parcela numa fatura paga parcialmente: a parcela conta como paga no "quanto falta",
  porque o restante passou a ser saldo anterior.
- Dois pagamentos simultâneos da mesma fatura com chaves diferentes: só um é aceito.

**Estorno**

- Compra numa fatura adiantada: a fatura paga não muda; o valor vira crédito.
- Compra numa fatura vencida: a fatura não muda e continua vencida; o valor vira crédito na
  próxima não fechada.
- Compra numa fatura paga parcialmente: o valor vira crédito; os juros do saldo anterior já
  lançados não são desfeitos.
- Crédito maior que o total da fatura: o que sobra segue para a fatura seguinte, inclusive se
  ela precisar ser criada.
- Estorno aprovado enquanto o cliente paga a fatura: ou o abatimento entra antes (e o valor a
  pagar diminui), ou depois (e vira crédito); nunca altera uma fatura paga.
- Fatura zerada por estorno ou crédito: não há o que pagar; não vence nem gera inadimplência.
- Estorno de uma compra que o banco não conhece: guardado para diagnóstico, sem alterar faturas.
- Pedido repetido com a mesma chave de idempotência: resultado original, sem novo débito.
- Pedido novo depois de um expirado, e a aprovação do primeiro chega: a aprovação conclui o pedido
  em andamento; o estorno é aplicado uma vez e o cobrador é debitado uma vez.
- Cobrador com mais de uma dívida: a mais antiga é quitada primeiro.
- Dois créditos simultâneos na carteira de um cobrador com dívida: o total debitado nunca passa da
  dívida, e o saldo nunca fica negativo.
- Cobrador com dívida recebe de volta o valor de um estorno recusado ou expirado: a devolução
  também é um crédito e quita a dívida primeiro.
- Crédito que cobre juros do saldo anterior: a parte usada nos juros não libera limite.
- Crédito ainda não usado: não aumenta o limite disponível; o cliente o vê na fatura.
- Cobrança não paga com cartão (por exemplo, com saldo): não aceita estorno.
- Bandeira fora do ar no pedido: aceito e enviado quando ela voltar; as 48 horas contam do envio.

## Requirements *(mandatory)*

### Functional Requirements

**Pagamento parcial de fatura**

- **FR-001** (RN-01): Para uma fatura liberada e não paga (disponível ou vencida), o banco MUST
  mostrar o valor a pagar no dia e o pagamento mínimo: 30% desse valor, arredondado ao centavo
  para cima. O percentual MUST ser configurável.
- **FR-002** (RN-01): O cliente MUST poder pagar qualquer valor entre o mínimo e o total, com no
  máximo duas casas decimais, debitado da carteira na mesma transação e com chave de
  idempotência. Fora dessa faixa, erro de validação no valor, sem débito. Sem valor informado, o
  pagamento é pelo total, como hoje.
- **FR-003** (RN-04, RN-05): Uma fatura paga parcialmente MUST ficar quitada: não vence, não gera
  juros de atraso nem inadimplência e não aceita outro pagamento. Se estava vencida, sai da
  inadimplência.
- **FR-004** (RN-02): O restante (valor a pagar − valor pago) MUST ser lançado como "saldo
  anterior", com os "juros do saldo anterior", na primeira fatura não fechada e não paga a partir
  da competência seguinte, criada se não existir.
- **FR-005** (RN-02): Os juros do saldo anterior MUST ser o restante × taxa mensal configurável
  (padrão de 15%), arredondados ao centavo pelo par mais próximo, como na spec 026. A taxa usada
  MUST ficar registrada no lançamento.
- **FR-006** (RN-03): O valor pago MUST quitar primeiro os juros e depois o principal; só o
  principal quitado libera limite na bandeira. Juros não pagos levados no saldo anterior MUST
  continuar contando como juros.
- **FR-007** (RN-04): O pagamento parcial MUST avisar a bandeira como o pagamento total (entrega
  confiável, uma liberação por fatura), mesmo quando o valor a liberar for zero.
- **FR-008**: O adiantamento de fatura não fechada continua sendo só pelo total (spec 026).

**Pedido e decisão do estorno**

- **FR-009** (RN-06): O cobrador de uma cobrança paga com cartão MUST poder pedir o estorno da
  compra inteira. Outro usuário MUST receber a resposta de cobrança não encontrada. Estorno de
  parte do valor não existe.
- **FR-009a**: O pedido do cobrador MUST ser aceito só até 30 dias corridos depois da data da compra
  (prazo configurável, 30º dia incluído). Depois disso, MUST ser rejeitado com erro de negócio, sem
  débito. A consulta da cobrança MUST informar se o estorno está disponível e, se não, o motivo. O
  estorno iniciado pela bandeira não tem prazo.
- **FR-010** (RN-10): No pedido, o banco MUST debitar da carteira do cobrador o valor que ele
  recebeu, na mesma transação e com chave de idempotência. Sem saldo, o pedido MUST ser
  rejeitado, sem débito.
- **FR-010a**: Se o cobrador ainda não recebeu, o pedido MUST NOT debitar nem exigir saldo: o
  recebível fica suspenso (não é liquidado nem antecipado) até a decisão. Na aprovação ele MUST ser
  cancelado; na recusa ou expiração, MUST voltar a valer, sendo pago na próxima liquidação se a data
  já passou. O estorno iniciado pela bandeira cancela o recebível pendente.
- **FR-011**: O banco MUST enviar o pedido à bandeira de forma confiável (pelo menos uma vez,
  mesmo com ela fora do ar). Até a aprovação o estorno fica "aguardando a bandeira" e não altera
  faturas nem limite.
- **FR-012** (RN-07): A bandeira MUST aprovar ou recusar (com motivo) em até 48 horas do
  recebimento e informar o banco. Sem resposta em 48 horas do envio, o banco MUST marcar o estorno
  como expirado. Uma aprovação tardia MUST ser aplicada mesmo assim.
- **FR-012a**: A bandeira simulada MUST aprovar sozinha o pedido sem decisão depois de um prazo
  configurável. Antes disso, um operador dela, autenticado, MUST poder aprovar ou recusar (com
  motivo) pela API. Uma decisão tomada MUST NOT mudar.
- **FR-013** (RN-10): Se o estorno for recusado ou expirar, o banco MUST devolver o valor à
  carteira do cobrador por um lançamento novo. Na aprovação tardia, o banco MUST debitá-lo de
  novo; sem saldo, vale o FR-020.
- **FR-014**: Uma compra MUST ter no máximo um estorno aprovado ou em andamento. Depois de
  recusado ou expirado, um novo pedido é permitido. Avisos repetidos MUST NOT ter efeito duas
  vezes.

**Aplicação do estorno**

- **FR-015** (RN-08): Ao aprovar, o banco MUST aplicar o estorno por compra ou parcela, de uma vez:
  - em fatura não fechada e não paga: lançamento "estorno" com valor negativo na mesma fatura;
  - em fatura fechada ou paga: lançamento "crédito de estorno" na próxima fatura não fechada e não
    paga, criada se não existir.
- **FR-016** (RN-08): Nenhuma fatura MUST ter total negativo. O crédito quita primeiro os
  juros e depois o principal, como o pagamento (FR-006). Enquanto a fatura está aberta, o crédito
  também compensa as compras que entrarem; quando ela fecha ou é adiantada, o que sobrou MUST
  passar para a fatura seguinte.
- **FR-017**: Uma fatura sem valor a pagar por causa de estorno ou crédito MUST NOT vencer, gerar
  juros ou inadimplência.
- **FR-018** (RN-09): O valor estornado ao cliente MUST ser o total da compra com os juros do
  parcelamento.
- **FR-018a** (substitui a RN-09 na liberação): O limite MUST ser liberado uma única vez por valor
  estornado, e o disponível MUST NOT passar do limite total:
  - o abatimento em fatura não fechada libera o valor dele quando é aplicado;
  - o crédito libera só quando é usado, isto é, quando a fatura em que está fecha ou é adiantada,
    pelo valor que quitou do principal.

  O banco MUST avisar a bandeira dessas liberações de forma confiável; a aprovação do estorno, por
  si só, não libera limite.

**Estorno iniciado pela bandeira**

- **FR-019** (RN-06): A bandeira MUST poder iniciar o estorno de uma compra que autorizou. O banco
  MUST aplicá-lo pelas mesmas regras e debitar do cobrador o valor recebido. Se já houver pedido do
  cobrador em andamento, o aviso MUST concluí-lo, sem novo débito.
- **FR-020** (substitui a RN-11): Se o cobrador não tiver saldo suficiente nesse débito, ou no novo
  débito de uma aprovação que chega depois da expiração (US2, cenário 7), o estorno MUST ser
  aplicado ao cliente mesmo assim. O banco MUST debitar o saldo que houver e registrar o
  que faltar como dívida do cobrador, visível para ele, sem deixar a carteira negativa.
- **FR-020a**: Enquanto houver dívida, todo crédito na carteira do cobrador, de qualquer origem,
  MUST quitá-la na mesma transação, até o menor valor entre o saldo e a dívida, da mais antiga para
  a mais nova. Cada débito MUST aparecer no extrato, identificado com o estorno de origem.
- **FR-021**: O banco MUST receber os avisos da bandeira só por canal autenticado e cifrado, com
  entrega pelo menos uma vez, e MUST guardar para
  diagnóstico, sem alterar faturas, o aviso de uma compra que não conhece.

**Consulta, contratos e telas**

- **FR-022**: O cobrador e o cliente MUST ver o estado do estorno (aguardando a bandeira, aprovado,
  recusado com motivo, expirado). O cliente vê o estorno e o crédito na fatura com a compra de
  origem. Nenhum dos dois vê dados da carteira ou do cartão do outro.
- **FR-023**: Pagamento e aplicação de estorno na mesma fatura ao mesmo tempo MUST ser
  serializados; uma fatura paga nunca muda. Todos os lançamentos são imutáveis.
- **FR-024**: As mudanças nas APIs do banco e da bandeira MUST ser aditivas e compatíveis com os
  consumidores atuais, com os novos erros documentados.
- **FR-025**: O frontend MUST permitir o pagamento parcial, mostrar os novos lançamentos da fatura,
  permitir ao cobrador pedir e acompanhar o estorno e mostrar a dívida dele, em desktop e celular.

### Key Entities *(include if feature involves data)*

- **Fatura** (Cartões): ganha o valor pago e a indicação de paga parcialmente.
- **Lançamento da fatura** (Cartões): novos tipos: saldo anterior (com a parte que é juros), juros
  do saldo anterior (com a taxa), estorno e crédito de estorno (com a compra de origem).
- **Estorno** (Cartões): um pedido sobre uma compra, com origem (cobrador ou bandeira), estado,
  motivo, valor do cliente, valor do cobrador e datas. Refere-se à cobrança e ao cobrador só por
  identificador.
- **Cobrança** (Cobranças): identifica o cobrador, o valor recebido e a compra; continua "paga" e
  passa a mostrar o estado do estorno. Cobranças consulta Cartões pelo contrato público.
- **Carteira** (Contas): recebe o débito do cobrador e a devolução, pelo contrato público, na mesma
  transação da operação que os originou.
- **Dívida da carteira** (Contas): valor devido pelo dono da carteira, com valor original, valor
  restante e a origem (o estorno, só por identificador). É quitada pelos créditos seguintes.
- **Recebível** (Cobranças): pode ficar suspenso por um estorno em andamento e cancelado por um
  estorno aprovado.
- **Estorno na bandeira** (serviço de bandeira): pedido do banco ou iniciativa própria, com a
  decisão e o prazo, ligado à autorização da compra.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Em todo pagamento parcial, o valor pago está entre o mínimo e o total, e a fatura
  seguinte recebe exatamente o restante e os juros (verificado nos limites: mínimo,
  mínimo − R$ 0,01, total e total + R$ 0,01).
- **SC-002**: Todo estorno aprovado aparece nas faturas exatamente uma vez, com soma igual ao total
  da compra, e nenhuma fatura fica com total negativo.
- **SC-003**: Ao fim dos pagamentos, dos estornos e do uso dos créditos, o limite liberado na
  bandeira é igual ao reservado, e em nenhum momento o disponível passa do limite total.
- **SC-004**: Todo pedido de estorno termina aprovado, recusado ou expirado em até 48 horas do
  envio à bandeira.
- **SC-005**: Em todo estorno recusado ou expirado, a soma dos lançamentos do estorno na
  carteira do cobrador (débito e devolução) é zero.
- **SC-006**: O cliente conclui um pagamento parcial, e o cobrador um pedido de estorno, em até 1
  minuto, em desktop e celular.
- **SC-007**: Em todo estorno aprovado, o valor debitado do cobrador somado à dívida restante é
  igual ao valor que ele recebeu (zero se o recebível foi cancelado), e nenhuma carteira fica
  negativa.
- **SC-008**: Testes de unidade, integração e e2e passam no CI, e os consumidores atuais do
  pagamento de fatura continuam funcionando sem mudança.

## Assumptions

- Os juros do saldo anterior são de um mês cheio, sem cálculo por dia. Se a fatura seguinte também
  for paga parcialmente, incidem sobre todo o novo restante, inclusive juros.
- Quem pagou parcialmente e quer pagar mais adianta a próxima fatura.
- O cobrador não pode cancelar um pedido de estorno já feito.
- Compras anteriores a esta spec também podem ser estornadas, dentro do prazo.
- O cobrador nunca recebe os juros do parcelamento; a diferença no estorno é do banco emissor, que
  deixa de ganhar os juros e, se houve antecipação, a taxa.
- Uma cobrança estornada não volta a ficar pendente nem pode ser paga de novo.
- A bandeira é simulada: a decisão manual e o estorno iniciado por ela são acionados na API dela,
  sem tela. O prazo da aprovação automática e o de expiração (48 horas) são configuráveis; com o
  primeiro maior que o segundo, os testes verificam a expiração.
- A dívida do cobrador não tem juros nem prazo e não bloqueia outras operações; ela só consome os
  créditos que entram.
- O crédito só abate faturas; não é devolvido em dinheiro na carteira do cliente.
- Estão fora do escopo: pedido de estorno pelo cliente, estorno de cobrança paga com saldo, novo
  fluxo de cobrança (#70) e notificações (#71/#72).
