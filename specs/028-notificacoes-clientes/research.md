# Research: Notificações para clientes PF e PJ (backend)

**Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-12

Decisões técnicas da spec 028. Cada item diz o que foi escolhido, por quê e o que foi descartado.

## R1. Notificação ao cliente como entidade própria de Notificações

**Decision**: nova entidade `NotificacaoCliente` no Domain de Notificações, tabela
`notificacoes.notificacoes_cliente`, id tipado `NotificacaoClienteId` (UUIDv7). Título e mensagem
são montados na criação, por fábricas por tipo (`TransferenciaRecebida`, `PagamentoCobrancaAprovado`,
`NovaCobranca`, `FaturaFechada`, `FaturaAVencer`), com o mesmo formato de reais da
`NotificacaoAuditoria` (sem depender da cultura do processo). Só `LidaEm` muda depois de criada
(`MarcarLida(agora)`, que preserva a primeira data).

**Rationale**: a notificação de auditoria é um registro interno, sem leitura, e a spec exige que
ela continue igual (FR-014). Misturar as duas obrigaria a mudar a tabela e o consumidor da spec
011. Montar o texto na criação congela o conteúdo (FR-003, FR-004) e dispensa consultar outros
módulos na leitura.

**Alternatives considered**: estender `notificacoes_auditoria` com título, leitura e recurso
(descartada: muda um contrato interno estável e mistura registro de envio com caixa de entrada);
guardar só tipo e parâmetros e montar o texto na leitura (descartada: a leitura passaria a
depender de formatos e dados que mudam).

## R2. Idempotência em três camadas

**Decision**:

1. `eventos_processados` do consumidor, como hoje (mesma transação da gravação).
2. Antes de gravar, `ExisteParaEventoAsync(eventoId, usuarioId, tipo)` e, se existir, nada a fazer.
3. Índice único `ux_notificacoes_cliente_evento` em `(evento_id, usuario_id, tipo)`: um conflito
   desfaz a transação, o evento volta para nova tentativa e a 2ª camada encontra a notificação.

**Rationale**: atende FR-006 mesmo com reentrega ou com outro consumidor do mesmo evento, sem
`ON CONFLICT` escrito à mão.

**Alternatives considered**: só `eventos_processados` (descartada: não protege contra um segundo
consumidor do mesmo evento, que a spec cita).

## R3. Consumidores: os existentes reagem também com a notificação ao cliente; três novos

**Decision**:

- `notificacoes-transferencias` e `notificacoes-cobrancas` passam a gravar, na mesma transação,
  as notificações de auditoria de hoje **e** a notificação ao cliente. A 2ª camada de
  idempotência passa a ser por tipo de registro: auditoria existente não impede gravar a do
  cliente, e vice-versa.
- Três consumidores novos, com filas de espera e DLQ como os atuais:

  | Consumidor | Fila | Routing key |
  | --- | --- | --- |
  | `notificacoes-cobrancas-emitidas` | `notificacoes.cobrancas-emitidas.fila` | `cobranca.emitida` |
  | `notificacoes-faturas-liberadas` | `notificacoes.faturas-liberadas.fila` | `cartoes.fatura-liberada` |
  | `notificacoes-lembretes-vencimento` | `notificacoes.lembretes-vencimento.fila` | `cartoes.lembrete-vencimento-gerado` |

**Rationale**: `AssinaturaDeEventos` liga uma fila a uma routing key e a um manipulador. Para os
dois eventos que já têm consumidor, uma segunda fila só duplicaria o consumo e o registro em
`eventos_processados`. A regra fica uniforme: **cada evento tem um consumidor em Notificações, que
grava tudo o que o módulo deriva dele numa transação**. Os textos de auditoria não mudam (FR-014),
e testes de regressão do consumidor provam isso.

**Alternatives considered**: consumidores separados para a notificação ao cliente dos eventos
existentes (descartada: mais duas filas e duas DLQs para o mesmo evento, sem ganho real de
isolamento, já que as duas gravações verificam os mesmos destinatários em Identidade); um único
consumidor para todos os eventos (descartada: a assinatura atual aceita uma routing key por
fila).

## R4. Eventos de fatura em Cartões

**Decision**: dois eventos públicos novos, no contrato de Cartões (`Bank.Modulos.Cartoes.Contratos`),
publicados pelo outbox (`ISaidaDeEventos`) na transação da rotina diária, com o cartão bloqueado:

- **`cartoes.fatura-liberada` v1**: em `ProcessarCartoesDoDia.LancarELiberarAsync`, logo depois de
  `fatura.Liberar(...)`. Fatura encerrada sem valor (`Encerrar`) não publica nada. Fatura paga
  antecipadamente não chega a ser liberada (a seleção de não liberadas já a exclui) e também não
  publica.
- **`cartoes.lembrete-vencimento-gerado` v1**: numa etapa nova, `AvisarVencimentoProximoAsync`, depois da
  liberação e no mesmo molde da etapa de inadimplência: seleciona faturas `Disponivel` (liberadas
  e não pagas), com `Vencimento - hoje <= AntecedenciaLembreteDias` e `Vencimento >= hoje`, e
  `lembrete_vencimento_em IS NULL`. Para cada uma, faz `fatura.MarcarLembreteVencimento(agora)`
  e grava o evento.
- `CartoesOptions.AntecedenciaLembreteDias`, com padrão 3 e validado no arranque (de 1 a 10).
- A verificação inicial de "nada a fazer hoje" também passa a considerar as faturas com lembrete
  pendente.

**Rationale**: o marcador na fatura torna o lembrete único mesmo com a rotina repetida, atrasada
ou rodando em várias instâncias (FR-010, US4 cenário 5), como `InadimplenciaAvisadaEm` já faz para
a bandeira. Rodar a etapa depois da liberação cobre a fatura liberada já dentro da antecedência
(edge case). A rotina só roda em dia útil; com 3 dias corridos de antecedência há pelo menos um
dia útil na janela, exceto em feriados prolongados. Nesse caso o lembrete sai no primeiro dia útil
antes do vencimento ou não sai, e SC-006 já limita a promessa a "desde que a rotina rode em algum
dia da janela".

O payload leva tudo o que o texto precisa (FR-011): titular, fatura, cartão (só os 4 últimos
dígitos), competência, valor, moeda (`BRL`, Princípio IV) e vencimento. O lembrete se chama
`cartoes.lembrete-vencimento-gerado` porque o Princípio V exige o nome no passado: o fato é "o
lembrete foi gerado", não "a fatura vai vencer". Os eventos são públicos porque saem do módulo, ao
contrário dos eventos de Cartões para a bandeira (`EventosCartoesBandeira`), que são internos.

**Alternatives considered**: o Worker de Notificações varrer as faturas (descartada: leria dados
de Cartões, o que viola o Princípio VIII); publicar o lembrete na liberação, com data futura
(descartada: o outbox não agenda entregas, e a fatura pode ser paga antes).

## R5. Cobrança direcionada: modelo e validação na emissão

**Decision**:

- `Cobranca` ganha `DestinatarioUsuarioId` (`UsuarioId?`, imutável, definido em `Emitir`). O tipo
  é derivado: com destinatário é direcionada; sem destinatário é por link. Coluna
  `destinatario_usuario_id uuid NULL`, com índice parcial para a futura lista da #70. O código
  curto continua sendo gerado (a coluna é obrigatória e única), mas não abre a cobrança para
  terceiros (R6).
- `EmitirCobrancaRequisicao` ganha `DestinatarioDocumento` (opcional). Na validação, que acumula
  os erros de todos os campos:
  1. `IConsultasIdentidade.NormalizarDocumento` (campo `destinatarioDocumento`);
  2. `ObterPorDocumentoAsync`: inexistente → "Nenhum cliente encontrado com este CPF."; PJ → "A
     cobrança direcionada só pode ser emitida para pessoa física.";
  3. `IConsultasCartoes.PossuiCartaoAtivoAsync(usuarioId)` (novo) → "Este cliente não tem cartão
     de crédito ativo."
- O lojista não pode ser o destinatário (já é garantido: o destinatário é PF e o emissor é PJ).

**Rationale**: o nome e o documento do destinatário vêm de Identidade, que é dono deles; Cobranças
guarda só o id (FR-024). As mensagens distintas seguem o que Transferências já revela ao procurar
um destinatário pelo documento, e ajudam o lojista a corrigir o CPF.

**Alternatives considered**: coluna `tipo` explícita (descartada: redundante com o destinatário e
sujeita a ficar inconsistente); mensagem única para todos os casos (descartada: não protege nada
além do que a busca de Transferências já mostra).

## R6. Acesso à cobrança direcionada

**Decision**: a regra fica num só ponto do Domain, `Cobranca.PodeSerVistaPor(usuarioId)`:
verdadeiro se a cobrança é por link, se o usuário é o lojista ou se é o destinatário. É usada em:

- `GET /api/cobrancas/{id}` e `GET /api/cobrancas/codigo/{codigo}`: quem não pode ver recebe
  `404 cobranca-nao-encontrada`, a mesma resposta de uma cobrança inexistente (FR-030).
- `POST /api/cobrancas/{id}/pagar` (pagamento por link): numa cobrança direcionada, terceiros
  recebem 404 e a destinatária recebe `409 cobranca-direcionada` ("Aprove esta cobrança pela
  aprovação da compra.").
- A resposta da cobrança ganha `tipo` (`link` ou `direcionada`) e `destinatario`
  (`{ nome, documento }`, com o documento mascarado por `OcultarDocumento`), mostrado ao lojista e
  à própria destinatária (FR-029).

**Rationale**: o 404 não revela que a cobrança existe (FR-020, FR-030). O 409 para a destinatária
evita que ela pague com dados digitados uma compra que deve ser aprovada com o próprio cartão
(FR-032), com uma mensagem que diz o que fazer.

**Alternatives considered**: deixar a destinatária usar também o pagamento por link (descartada:
contradiz a resposta da clarificação, de aprovar sem digitar os dados).

## R7. Aprovação com o cartão da própria PF

**Decision**:

- Rota nova `POST /api/cobrancas/{cobrancaId}/aprovar`, com as mesmas políticas de `/pagar`
  (`politicasPagador`: usuário autenticado e permissão `PagarCobrancaCartao`; PJ recebe 403),
  `Idempotency-Key` obrigatório e corpo
  `{ "parcelas": 3 }` (opcional, à vista quando ausente). A resposta é a mesma do pagamento
  (`PagamentoResposta`).
- Caso de uso `AprovarCobranca` em Cobranças, no mesmo molde de `PagarCobranca` (validação →
  idempotência → bloqueio da cobrança → autorização → gravação), extraindo o trecho comum para não
  duplicar a gravação, a recusa e o evento `cobranca.paga`.
- Contrato de Cartões **1.3.0**, só com acréscimos em `IPagamentosCartoes`:
  - `Task<DecisaoBandeira> AutorizarComCartaoDoTitularAsync(PedidoAutorizacaoTitular pedido, ct)`:
    carrega o cartão do titular, recusa sem cartão (`sem-cartao-credito`), pendente de registro
    (`cartao-pendente-registro`, que já existe) ou vencido (`cartao-vencido`, novo); recupera
    número e validade com `IDadosCartao.Recuperar` e segue o mesmo caminho interno de
    `AutorizarAsync` (bloqueio do cartão, bandeira, compra, parcelas, `cartoes.compra-registrada`).
  - `Task<PagamentoAprovadoCartao?> ObterAprovadoDoTitularPorChaveAsync(UsuarioId pagador, Guid chave, ct)`:
    a idempotência sem dados digitados (`DadosConferem` é sempre verdadeiro).
  - `PedidoAutorizacaoTitular` é igual a `PedidoAutorizacao`, mas sem `DadosCartaoInformados`.
- A destinatária não escolhe o cartão: cada PF tem no máximo um cartão (índice único em
  `cartoes.usuario_id`). Se isso mudar, um `cartaoId` opcional entra como acréscimo.

**Rationale**: o CVV não sai do Bank nem hoje (a bandeira recebe número e validade). Recuperar o
número no servidor evita expor dados do cartão ao cliente. Um caminho interno único para as duas
autorizações garante as mesmas regras de limite, parcelas e recusa (FR-032).

**Alternatives considered**: o frontend buscar e reenviar os dados do cartão (descartada: expõe o
número e o CVV); um campo `cartaoId` obrigatório (descartada: hoje só há um cartão por PF, e o
campo seria só uma confirmação vazia).

## R8. Evento `cobranca.emitida` v1

**Decision**: contrato público `CobrancaEmitidaV1` em `Bank.Modulos.Cobrancas.Contratos`, publicado
pelo outbox na transação da emissão, para **toda** cobrança (por link ou direcionada), como
evento de domínio `CobrancaEmitida` convertido em `EventoIntegracaoCobranca`. Campos: `eventoId`,
`tipoEvento` (`CobrancaEmitida`), `versao`, `cobrancaId`, `lojistaUsuarioId`, `lojistaNome`,
`destinatarioUsuarioId` (omitido quando nulo), `valor`, `moeda` (`BRL`) e `ocorridoEm`. Sem descrição: é texto
livre do lojista e não entra na notificação.

O nome do lojista vem de `IConsultasIdentidade.ObterTitularAsync` na emissão.

**Rationale**: o evento é um fato da emissão, útil para a #70 e para auditoria. Notificações
ignora o evento sem destinatário (registra só `eventos_processados`). O nome no payload evita que
Notificações consulte Cobranças (FR-027).

**Alternatives considered**: publicar só nas direcionadas (descartada: o fato "cobrança emitida"
existiria pela metade, e a #70 teria que mudar o contrato).

## R9. API de notificações no módulo Notificações

**Decision**: o módulo ganha rotas pela primeira vez (`MapModuloNotificacoes`, incluído em
`RegistroModulos.MapModulos`), todas com `PoliticasIdentidade.UsuarioAutenticado`:

| Método e rota | Uso |
| --- | --- |
| `GET /api/notificacoes?pagina=&tamanhoPagina=&somenteNaoLidas=` | lista paginada (FR-016) |
| `GET /api/notificacoes/nao-lidas/contagem` | contagem do sino (FR-017) |
| `POST /api/notificacoes/{notificacaoId}/lida` | marcar uma como lida (FR-018) |
| `POST /api/notificacoes/lidas` | marcar todas como lidas (FR-019) |

A paginação usa `Entradas`/`Paginacao` do Shared Kernel (padrão 20, máximo 100, erros no campo
`tamanhoPagina`). `somenteNaoLidas` aceita `true`/`false` e, inválido, gera erro no campo. Toda
consulta filtra por `usuario_id` do token e por `criado_em >= agora - 90 dias`. Marcar todas é um
`UPDATE ... SET lida_em = @agora WHERE usuario_id = @u AND lida_em IS NULL AND criado_em >= @corte`
(`ExecuteUpdateAsync`), sem carregar entidades.

**Rationale**: as rotas pertencem ao dono dos dados (Princípio VIII). `POST` em sub-recursos segue
o padrão de `cancelar` e `estorno` em Cobranças. Filtrar pela retenção na leitura garante FR-022
mesmo antes da limpeza rodar.

**Alternatives considered**: `PATCH /api/notificacoes/{id}` com `{ "lida": true }` (descartada:
desmarcar não é pedido, e a ação explícita é mais simples de testar e documentar).

## R10. Índices e desempenho (SC-004)

**Decision**:

- `ix_notificacoes_cliente_usuario_criado` em `(usuario_id, criado_em DESC, id DESC)`: lista e
  total por usuário.
- `ix_notificacoes_cliente_nao_lidas` em `(usuario_id)` com `WHERE lida_em IS NULL`: contagem e
  "marcar todas".
- `ux_notificacoes_cliente_evento` (R2).
- `ix_notificacoes_cliente_criado` em `(criado_em)`: limpeza da retenção.

Teste de integração com 10.000 notificações para um usuário mede a contagem e a primeira página
abaixo de 1 s, com folga (alvo interno de 200 ms no banco do Testcontainers).

**Rationale**: as duas leituras do sino são consultas por índice; o total paginado usa o mesmo
índice da lista.

**Alternatives considered**: guardar o contador de não lidas por usuário (descartada:
desnecessário nesse volume, e criaria uma segunda fonte de verdade).

## R11. Retenção de 90 dias

**Decision**: `LimpezaNotificacoesHospedada` no Worker de Notificações, no molde de
`LimpezaSessoesHospedado` de Identidade: a cada hora (configurável), apaga em lotes de 1.000
por LINQ (`Where(n => n.CriadoEm < corte).OrderBy(n => n.Id).Take(1000).ExecuteDeleteAsync()`, que
o Npgsql traduz para um `DELETE` com subconsulta) até não sobrar nada vencido. Sem SQL em string
no C# (constituição, SQL puro). `NotificacoesOptions.RetencaoDias` = 90 e `IntervaloLimpeza` = 1 h, validados no
arranque. Várias instâncias podem rodar ao mesmo tempo: o `DELETE` é idempotente.

**Rationale**: lotes evitam transação longa. O filtro na leitura (R9) já esconde o que venceu, então
a limpeza pode atrasar sem violar FR-022.

**Alternatives considered**: particionar por mês (descartada: volume baixo); rodar a limpeza na
rotina diária de Cartões (descartada: é de outro módulo).

## R12. Observabilidade

**Decision**: no medidor `Bank.Notificacoes` existente:

- `bank.notificacoes.cliente.criadas` (counter, tag `tipo`);
- `bank.notificacoes.cliente.ignoradas` (counter, tag `motivo`: `reentrega` ou `sem-destinatario`);
- `bank.notificacoes.cliente.removidas` (counter, pela retenção).

Em Cartões, `bank.cartoes.lembretes-vencimento` (counter) no medidor do processamento, e a tag
`origem` (`link` ou `aprovacao`) em `bank.cobrancas.autorizacoes`, para distinguir a aprovação da
cobrança direcionada do pagamento por link (constituição, Princípio VI: caso de uso novo com
métrica). Logs com
`EventId` próprios (faixa 5120–5139 em Notificações), com ids e tipo, nunca com nome, documento ou
texto da notificação.

`bank.notificacoes.enviadas` (auditoria) continua igual.

**Rationale**: atende FR-023 sem dados sensíveis (Princípio VI).

## R13. Testes

**Decision**:

- **Unidade**: fábricas e textos de `NotificacaoCliente` (formato de reais, sem dados sensíveis,
  truncamento do nome); `MarcarLida` idempotente; `Cobranca.PodeSerVistaPor`; leitores dos três
  eventos novos (campos ausentes, versão, tipo); seleção do lembrete (limites de 3 dias, já paga,
  já avisada).
- **Integração (Testcontainers)**: os cinco gatilhos ponta a ponta pelo Worker, com reentrega
  (SC-001); isolamento entre usuários nas quatro rotas (SC-002); emissão direcionada e suas
  rejeições; acesso de terceiros (404) e pagamento por link na direcionada (409); aprovação
  aprovada, recusada pela bandeira, pendente de registro e vencida; idempotência da aprovação;
  rotina diária com liberação e lembrete, rodando duas vezes; retenção (lista, contagem e limpeza);
  desempenho com 10.000 notificações (SC-004); consumo parado sem afetar operações (SC-005);
  regressão dos textos de auditoria.
- **Contrato**: exemplos JSON dos três eventos novos e das respostas novas, no padrão dos exemplos
  compartilhados.
- **Arquitetura**: as regras MOD continuam valendo (Notificações só usa contratos de Identidade,
  Transferências, Cobranças e Cartões); ids tipados (`NotificacaoClienteId`).

Sem frontend nem e2e: as telas são da #72 (e da #70).
