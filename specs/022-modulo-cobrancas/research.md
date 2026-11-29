# Research: Módulo Cobranças

**Feature**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md) · **Data**: 2026-11-29

Cada decisão segue o formato Decisão / Motivo / Alternativas. Os padrões de módulo, unidade de
trabalho compartilhada, saída de eventos, migração de schema e rotina diária são os das specs 017 a
021. Aqui só se registra o que é próprio de Cobranças ou onde houve escolha.

## R1. Ordem do trabalho

**Decisão**: cinco etapas, cada uma um commit.

1. **Contrato e evento**: projetos `Bank.Modulos.Cobrancas` e `.Contratos`, `ModuloCobrancas` vazio
   registrado nos hosts, `CobrancaId` e `CobrancaPagaV1` no contrato. O pagamento passa a gravar o
   evento pela `ISaidaDeEventos`, e o leitor e o consumidor de notificações passam a usar o contrato.
   Tudo ainda com o código de Cobranças no núcleo antigo (R3 a R5).
2. **Extração**: domínio, casos de uso, abstrações, persistência, SQL de bloqueio, métricas, rotina de
   liquidação e endpoints vão para o módulo, com `CobrancasDbContext` ainda em `public`, a migration
   do núcleo `RemoverCobrancasDoNucleo` (editada) e a `LinhaDeBase` vazia do módulo (R6 a R12).
3. **Hosts e testes pelo módulo**: `Program`, `DependencyInjection`, telemetria e testes com as
   referências novas. Primeiro ponto verde depois da etapa 2, porque a etapa 2 torna internos os tipos
   que os hosts e os testes usam (como na spec 021).
4. **Schema `cobrancas`**: `MoverParaSchemaCobrancas`, SQL de bloqueio e SQL de preparação de testes
   no schema novo, `MigracaoCobrancasTests` (R13, R14).
5. **Documentação e prova final**: `docs/desenvolvimento.md`, quickstart, comentário na #67,
   checkboxes da #65.

**Motivo**: a etapa 1 tira a única dependência do núcleo antigo sobre um tipo de Cobranças que
sobrevive à extração (o identificador da cobrança no consumidor de notificações). Depois dela, mover
o código não exige mudar comportamento.

**Alternativas**: mover tudo num commit só (difícil de revisar e de bissecar) e começar pelo schema
(o `BankDbContext` ainda mapearia as tabelas, e duas migrations concorreriam pelo mesmo objeto).

## R2. O que já está resolvido

**Decisão**: não mexer no que as specs anteriores já deixaram pelo contrato.

- `PagarCobranca` usa `IPagamentosCartoes` (validação, autorização e compra, pagamento aprovado por
  chave) e `IConsultasIdentidade` (nome do lojista). `DetalheCobranca` e `CobrancasEndpoints` usam
  `IConsultasCartoes` e `BandeiraResposta` (spec 021).
- `AnteciparRecebivel` e `ProcessarDia` creditam por `IMovimentacaoContas` (spec 019).
- `EmitirCobranca` obtém a carteira por `IConsultasContas` (spec 019).
- `CobrancaConsultas` obtém nome e documento do lojista por `IConsultasIdentidade`, sem join (spec 018).
- Não há FK de `cobrancas`/`recebiveis` para outros schemas. Só sobra a interna
  `fk_recebiveis_cobrancas` (specs 018, 019 e 021).
- `ReferenciaCobranca` continua no contrato de Cartões (FR-021). Cartões não passa a depender de
  Cobranças, que já depende de Cartões; um contrato não pode citar o outro sem criar ciclo.

**Motivo**: RN-01, RN-02 e as FKs da RN-04 já estão atendidas. O critério "`PagarCobranca` e
`AnteciparRecebivel` sem acesso direto a repositórios de outros módulos" passa a ser verificado pela
arquitetura assim que eles estiverem no módulo (FR-020).

## R3. Contrato público

**Decisão**: `Bank.Modulos.Cobrancas.Contratos` tem só:

- `CobrancaId`: `readonly record struct` com `IIdentificador<CobrancaId>`, `De` e `Novo` (UUIDv7), o
  mesmo tipo que hoje está em `Bank.Domain/Cobrancas/CobrancaId.cs`, só com namespace novo;
- `CobrancaPagaV1`: o formato V1 de `cobranca.paga`, hoje
  `Bank.Infrastructure/Mensageria/Contratos/CobrancaPagaV1.cs`, agora público, com as constantes
  `Tipo`, `VersaoAtual` e `TipoEventoValor`, a validação dos 4 dígitos, `LojistaNome` omitido quando
  nulo, as opções JSON (`Json`, `JsonSerializerDefaults.Web`, iguais a `JsonEventos.Opcoes`) e
  `Serializar()`.

Sem pacotes: só a BCL e `Bank.SharedKernel` (MOD-04). O `De(CobrancaPaga)` sai do contrato e vira o
conversor interno do módulo (R5).

**Motivo**: é o que tem consumidor real (notificações). Mesmo formato do contrato de Transferências
(clarificação de 2026-11-29). `RecebivelId`, erros e consultas ficam internos (FR-018).

**Alternativas**: só `Guid` no consumidor (perde a tipagem do identificador, issue #43) e expor
`RecebivelId` sem consumidor.

## R4. Leitor e consumidor de notificações

**Decisão**: continuam no núcleo antigo (até a #61) e passam a usar o contrato:

- `LeitorCobrancaPaga` usa `CobrancaPagaV1.Tipo`, `.VersaoAtual` e `.Json`;
- `NotificacaoCobranca` e `NotificarCobrancaPaga` usam `CobrancaId` do contrato;
- `ConsumidorNotificacoesCobranca` usa `CobrancaPagaV1.Tipo`;
- `TopologiaMensageria.Cobrancas` (fila `notificacoes.cobrancas.fila`) e o publicador do outbox não mudam.

O núcleo antigo deixa de referenciar `Bank.Domain.Cobrancas`. `JsonEventos` continua para os
consumidores que o usam; o de cobrança passa a usar as opções do contrato (mesmos valores).

**Motivo**: FR-014. O consumidor é de Notificações, não de Cobranças. Mover agora anteciparia a #61.

## R5. Evento pela saída de eventos

**Decisão**: o pagamento grava o evento pela `ISaidaDeEventos` do Shared Kernel (spec 020), dentro da
unidade de trabalho:

- `EventoIntegracaoCobranca` (interno do módulo, `Infrastructure/Persistencia`): converte o evento de
  domínio `CobrancaPaga` em `CobrancaPagaV1` e em `EventoDeIntegracao(EventoId, Tipo, VersaoAtual,
  payload, OcorridoEm)`;
- a unidade de Cobranças adiciona a cobrança paga, o recebível e o evento no mesmo commit (R7);
- `EventoOutbox.De(CobrancaPaga)` e `Mensageria/Contratos/CobrancaPagaV1.cs` saem do núcleo antigo.
  `SaidaDeEventosOutbox` (núcleo) continua gravando em `outbox_eventos`.

**Motivo**: FR-013. O payload é o mesmo byte a byte: mesmas propriedades na mesma ordem, mesmas opções
JSON e mesmo `EventoId`. `ContratoEventosTests` e `EventoOutboxTests` provam isso.

**Alternativas**: o módulo gravar direto em `outbox_eventos` (dependeria do `BankDbContext`, MOD-03).

## R6. Unidade de trabalho do módulo

**Decisão**: `IUnidadeDeCobrancas` (Application/Abstracoes) e `UnidadeDeCobrancas` (Infrastructure)
substituem `IUnidadeDeTrabalhoNucleo` e `UnidadeDeTrabalho` do núcleo antigo, que saem: só Cobranças
os usa. Ela:

- delega a `IUnidadeDeTrabalho` genérica (transação compartilhada, `ReadCommitted`, spec 018);
- traduz `CobrancaConfiguracao.IndiceCodigo` em código duplicado, `RecebivelConfiguracao.IndiceChave`
  em chave duplicada e `RestricoesCartoes.EhPagamentoDuplicado` em chave duplicada. Qualquer outra
  restrição é falha inesperada (500), como hoje;
- mantém `ResultadoGravacao` (`Ok`, `ChaveDuplicada`, `CodigoDeCobrancaDuplicado`) como tipo interno do
  módulo.

`UnidadeDeTrabalhoNucleoTests` vira `UnidadeDeCobrancasTests`, com as mesmas asserções.

**Motivo**: FR-010. O núcleo antigo deixa de conhecer nomes de restrição de `cobrancas`.

## R7. Persistência no módulo

**Decisão**:

- `CobrancasDbContext` com `Cobrancas` e `Recebiveis`, conversores de `UsuarioId`, `CarteiraId`,
  `CobrancaId` e `RecebivelId`, schema `cobrancas` a partir da etapa 4 (`Schema = "cobrancas"`) e
  histórico `cobrancas.__EFMigrationsHistory`;
- `CobrancaConfiguracao` e `RecebivelConfiguracao` movidas sem mudar nomes de coluna, índice, check ou
  da FK interna `fk_recebiveis_cobrancas`;
- `CobrancaRepositorio`, `CobrancaConsultas`, `RecebivelRepositorio` e `RecebivelConsultas` movidos.
  O join de `RecebivelConsultas` e a leitura da descrição em `RecebivelRepositorio.BloquearAsync`
  ficam, porque as duas tabelas são do mesmo módulo e do mesmo schema;
- `CobrancaRepositorio.Adicionar(ExecucaoPagamento)` deixa de adicionar `EventoOutbox`: a cobrança paga
  e o recebível vão ao contexto e o evento à `ISaidaDeEventos` (R5);
- SQL embutido: `Consultas/BloquearCobranca.sql` e `Consultas/BloquearRecebivel.sql` vão para o
  módulo, lidos por `SqlCobrancas` (como `SqlCartoes`); `SqlEmbutidoTests` lista os arquivos do módulo.

**Motivo**: FR-022 a FR-025 e MOD-03.

## R8. Casos de uso, domínio e endpoints

**Decisão**: `git mv`, com namespace `Bank.Modulos.Cobrancas.*`, tudo `internal`:

- Domain: `Cobranca`, `CodigoCobranca`, `DescricaoCobranca`, `ErrosCobranca`, `PagamentoCobranca`
  (com `CobrancaPaga` e `ExecucaoPagamento`), `Recebivel`, `RecebivelId`, `ErrosRecebivel`.
  `CobrancaId` vai para o contrato (R3);
- Application: `EmitirCobranca`, `ConsultarCobranca`, `ConsultarCobrancaPorCodigo`,
  `ListarMinhasCobrancas`, `CancelarCobranca`, `PagarCobranca`, `DetalheCobranca`,
  `ListarRecebiveis`, `ObterRecebivel`, `AnteciparRecebivel`, as abstrações `ICobrancaRepositorio`,
  `ICobrancaConsultas`, `IRecebivelRepositorio`, `IRecebivelConsultas`, `IUnidadeDeCobrancas`;
- Endpoints: `CobrancasEndpoints` e `RecebiveisEndpoints`, com `ProblemasCobrancas` (R9);
- `ModuloCobrancas`: `AddModuloCobrancas`, `AddModuloCobrancasApi`, `AddModuloCobrancasWorker`,
  `MapModuloCobrancas` e os nomes de medidor e fonte (R10).

Nomes de classe dos casos de uso, das mensagens de log e dos `EventId` não mudam. A categoria do logger
acompanha o namespace, como nas specs 018 a 021.

**Motivo**: FR-001 a FR-005.

## R9. Erros e títulos HTTP

**Decisão**: `ErrosCobranca.Titulos` e `ErrosRecebivel.Titulos` no domínio do módulo, com os mesmos
textos de hoje (`cobranca-nao-encontrada`, `cobranca-nao-pendente`, `recebivel-nao-encontrado`,
`recebivel-nao-antecipavel`). `ProblemasCobrancas` combina esses títulos com `ErrosCartoes.Titulos`,
`ErrosIdempotencia.Titulos`, `ErrosIdentidade.Titulos` e `ErrosContas.Titulos`, como
`ProblemasCartoes`. No núcleo antigo, `ResultadoHttpExtensions` perde as entradas de cobrança e
recebível e também as de cartão e fatura que sobraram da spec 021 (não são mais usadas pelo núcleo;
os títulos de Cartões já estão em `ProblemasCartoes`).

**Motivo**: Princípio III; `type`, status, `detail` e título iguais (FR-003).

## R10. Métricas, rastreamento e registro nos hosts

**Decisão**:

- `MetricasCobrancas` vai para o módulo com o medidor `Bank.Cartoes` e os mesmos três instrumentos;
- `MetricasProcessamento` vira `MetricasProcessamentoRecebiveis` no módulo, com o medidor
  `Bank.Processamento`, a etapa `liquidacao` e os mesmos instrumentos;
- `ModuloCobrancas` expõe `NomeMedidor = "Bank.Cartoes"`, `NomeMedidorProcessamento =
  "Bank.Processamento"` e `NomeFonteProcessamento = "Bank.Processamento"`;
- API e Worker passam a chamar `AddMeter`/`AddSource` também com os nomes de `ModuloCobrancas`. O
  OpenTelemetry ignora nomes repetidos, e cada host deixa de depender de Cartões para exportar as
  métricas de Cobranças.

**Motivo**: FR-005 e FR-017. Os nomes externos ficam iguais. O medidor `Bank.Cartoes` para métricas de
cobranças é herança da spec 014; renomeá-lo mudaria dashboards (RN-05).

**Alternativas**: renomear o medidor para `Bank.Cobrancas` (quebra o contrato de observabilidade) e
depender só dos nomes de Cartões nos hosts (acoplamento implícito entre módulos).

## R11. Rotina de liquidação

**Decisão**: `ProcessarDia` vira `ProcessarRecebiveisDoDia` e `ProcessamentoDiarioHospedado` vira
`ProcessamentoRecebiveisHospedado`, os dois no módulo. A rotina herda `RotinaDiariaHospedada` com a
mesma seção `ProcessamentoDiario` e é registrada por `AddModuloCobrancasWorker`. Mantidos:
`ResumoProcessamento`, fonte e span (`Bank.Processamento`, `processamento diario`), mensagens de log,
uma transação por recebível com `BloquearRecebivel.sql` e seleção por situação e data.
`CartoesApiFactory.ProcessarDiaAsync` chama a rotina pelo nome novo (`InternalsVisibleTo`).

**Motivo**: FR-015 a FR-017. O nome alinha com `ProcessarCartoesDoDia`. Só a categoria do logger muda,
como nas outras extrações.

## R12. Registro e migrations na inicialização

**Decisão**: `AddModuloCobrancas` registra `CobrancasDbContext` no banco compartilhado, repositórios,
consultas e unidade. `AddModuloCobrancasApi` registra calendário, métricas, casos de uso e
`MigracoesCobrancasNaInicializacao`, que lê `Persistencia:AplicarMigracoesNaInicializacao`.
`RegistroModulos` da API e do Worker ganham a linha de Cobranças depois de Cartões. As migrations do
núcleo antigo rodam antes, porque os serviços hospedados iniciam em sequência e o núcleo é registrado
primeiro.

**Motivo**: ordem já usada nas specs 018 a 021; a `RemoverCobrancasDoNucleo` precisa rodar antes da
`MoverParaSchemaCobrancas`.

## R13. Migração para o schema `cobrancas`

**Decisão**:

1. Migration do núcleo antigo `RemoverCobrancasDoNucleo`: tira `Cobranca` e `Recebivel` do modelo do
   `BankDbContext`. A migration gerada é **editada** para ficar vazia (sem `DropTable`): as tabelas
   passam a ser do módulo, e não há FK entre contextos a remover. `Down` também vazio.
2. Migration `LinhaDeBase` do módulo, **vazia**: registra as tabelas existentes no histórico de
   Cobranças.
3. Migration `MoverParaSchemaCobrancas`: `EnsureSchema("cobrancas")` e `RenameTable` de `cobrancas` e
   `recebiveis` (linhas, índices, checks e a FK interna vão junto). Sem trigger: cobranças e
   recebíveis não são imutáveis. `Down` explícito com `newSchema: "public"`.
4. As migrations antigas do núcleo que citam `cobrancas` (inclusive `PreencherCodigosDasCobrancas.sql`)
   continuam onde estão: rodam antes, com as tabelas em `public`.

**Motivo**: FR-022 e FR-023, sem cópia de dados.

**Alternativas**: copiar as tabelas (lento, risco de perder linhas) e deixar a remoção do modelo para
a #67 (o módulo ficaria preso ao `BankDbContext`).

## R14. SQL fora do módulo

**Decisão**:

- Produção: o único SQL sobre tabelas de Cobranças são os dois arquivos de bloqueio, que vão para o
  módulo com `cobrancas.<tabela>`.
- Testes de integração que tocam `cobrancas`/`recebiveis` por SQL depois da migração completa
  (`RestricoesCartoesTests`, `RecebiveisTests`, `VolumeProcessamentoTests`) passam a usar
  `cobrancas.<tabela>`. Os que leem ou escrevem pelo `BankDbContext` passam ao `CobrancasDbContext`.
- Testes de migração antigos (`CodigoCobrancaMigracaoTests`, `MigracaoOrigemLancamentoTests`,
  `MigracaoCartoesTests` antes da migração de Cartões) rodam numa versão anterior, com as tabelas em
  `public`, e não mudam.
- e2e: nenhum SQL sobre `cobrancas` ou `recebiveis` (`apoioCartao.ts` usa a API).
- `scripts/sql/` não cita as tabelas.

**Motivo**: FR-025.

## R15. Testes

**Decisão**:

- Movidos só nas referências: `CobrancaTests`, `CodigoCobrancaTests`, `RecebivelTests`,
  `CobrancasTests`, `PagarCobrancaTests`, `RecebiveisTests`, `ProcessarDiaTests` (renomeado para
  `ProcessarRecebiveisDoDiaTests`, como a classe testada), `NotificarCobrancaPagaTests`, `LeitorCobrancaPagaTests`, `ContratoEventosTests`,
  `EventoOutboxTests` (cobrança pelo conversor do módulo) e os testes de integração de cobrança,
  pagamento, recebíveis, processamento, notificações e concorrência.
- Novos: `MigracaoCobrancasTests` (banco vazio e populado, linhas, índices, checks, FK interna,
  nenhuma FK para outro schema, idempotência de pagamento e antecipação depois da migração),
  `ContratoHttpCobrancasTests` (OpenAPI de `/api/v1/cobrancas` e `/api/v1/recebiveis` igual ao da
  `main`, como `ContratoHttpCartoesTests`), `UnidadeDeCobrancasTests` e `MetricasCobrancasTests`
  (medidores, instrumentos e tags de cobranças, recebíveis e liquidação iguais aos da `main`).
- Arquitetura: `ModuloCobrancas` no `PontoDeRegistro`, `IdentificadoresTipados` com `CobrancaId` do
  contrato, `SqlEmbutidoTests` com os arquivos do módulo, `ExcecoesConhecidas` vazia.
- Nenhuma asserção de comportamento muda (FR-027).

## R16. Pacotes e build

**Decisão**: nenhum pacote novo. Os dois projetos entram em `Bank.slnx` e no `Dockerfile` (`COPY` dos
`.csproj`), com `InternalsVisibleTo` para os três projetos de teste. `Bank.Modulos.Cobrancas`
referencia os contratos de Identidade, Contas e Cartões, o Shared Kernel e os kernels de
infraestrutura e web.

## R17. Ajustes na spec

Nenhum ajuste de requisito. O plano só detalha nomes internos: `ProcessarRecebiveisDoDia`,
`UnidadeDeCobrancas`, `EventoIntegracaoCobranca`, `ProblemasCobrancas`.
