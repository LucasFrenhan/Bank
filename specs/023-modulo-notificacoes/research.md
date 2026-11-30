# Research: Módulo Notificações

**Feature**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md) · **Data**: 2026-11-29

Cada decisão segue o formato Decisão / Motivo / Alternativas. Os padrões de módulo, unidade de
trabalho compartilhada, migração de schema e registro nos hosts são os das specs 017 a 022. Aqui só
se registra o que é próprio de Notificações ou onde houve escolha. A novidade desta spec é a entrada
de eventos no Shared Kernel (R3 a R6): até aqui, nenhum módulo consumia mensagens.

## R1. Ordem do trabalho

**Decisão**: cinco etapas, cada uma um commit.

1. **Entrada de eventos**: `IManipuladorDeEventos`, `MensagemDeEvento` e `LeituraDeEvento` no
   Shared Kernel. A base de consumo do núcleo antigo passa a abrir a transação pela
   `IUnidadeDeTrabalho` e a entregar a mensagem ao manipulador registrado para a fila. Os dois
   manipuladores ainda ficam no núcleo antigo, chamando os casos de uso de hoje (R3 a R6).
2. **Extração**: projetos `Bank.Modulos.Notificacoes` e `.Contratos`; domínio, casos de uso,
   abstrações, métricas, leitores, manipuladores e persistência vão para o módulo, com
   `NotificacoesDbContext` ainda em `public`, a migration do núcleo `RemoverNotificacoesDoNucleo`
   (editada) e a `LinhaDeBase` vazia do módulo (R7 a R11).
3. **Hosts e testes pelo módulo**: `RegistroModulos` da API e do Worker, `Program` do Worker sem
   `AddNotificacoes`, telemetria e testes com as referências novas. Primeiro ponto verde depois da
   etapa 2, porque a etapa 2 torna internos os tipos que o Worker e os testes usam (como nas specs
   021 e 022).
4. **Schema `notificacoes`**: `MoverParaSchemaNotificacoes`, SQL de preparação de testes no schema
   novo, `MigracaoNotificacoesTests` (R12, R13).
5. **Documentação e prova final**: `docs/desenvolvimento.md`, quickstart, comentário na #67,
   checkboxes da #61.

**Motivo**: a etapa 1 é a única mudança de mecanismo (a transação do consumo passa a abranger mais de
um contexto de dados). Isolada, ela é provada pelos testes de idempotência, nova tentativa e DLQ com o
código de Notificações ainda no lugar. Depois dela, mover o código não muda comportamento.

**Alternativas**: mover tudo num commit só (difícil de revisar e de bissecar) e começar pela extração
(o módulo gravaria num `DbContext` próprio sem participar da transação do evento processado, e a
etapa intermediária quebraria a atomicidade).

## R2. O que já está resolvido

**Decisão**: não mexer no que as specs anteriores já deixaram pelo contrato.

- `TransferenciaConcluidaV1`/`TransferenciaId` (spec 020) e `CobrancaPagaV1`/`CobrancaId` (spec 022)
  já estão nos contratos dos módulos donos, e os leitores já usam só esses tipos.
- Os eventos já trazem valor e nomes opcionais; nada vem de tabelas de outros contextos (RN-02).
- `notificacoes_auditoria` não tem FK para `usuarios` desde a spec 018. A existência dos
  destinatários é verificada por `IConsultasIdentidade.ObterTitularesAsync`
  (`DestinatariosNotificacao`, spec 018, R7) e continua assim (FR-009).
- A tabela não tem trigger nem SQL de produção: só o mapeamento do EF Core (checks, índice único por
  evento e tipo e índice por destinatário).

**Motivo**: RN-01, RN-02 e a ausência de FK já estão atendidas. O que falta é mover o código, a
entrada das mensagens e os dados.

## R3. Entrada de eventos no Shared Kernel

**Decisão**: `Bank.SharedKernel/Aplicacao/EntradaDeEventos.cs`, par de `SaidaDeEventos.cs`, com:

- `MensagemDeEvento(string? Tipo, string? IdDaMensagem, int? VersaoNoCabecalho,
  ReadOnlyMemory<byte> Corpo)`: o que o leitor precisa de uma entrega, sem tipo do broker;
- `LeituraDeEvento`: válida (`EventoId` e conteúdo opaco) ou inválida (motivo e, se houver,
  `EventoId`), com `Ok` e `Invalida`;
- `IManipuladorDeEventos`: `TipoEvento` (dimensão das métricas de consumo), `Ler(MensagemDeEvento)`
  e `ProcessarAsync(LeituraDeEvento, CancellationToken)`.

O manipulador é registrado como serviço **keyed scoped** com a chave igual ao nome do consumidor
(`notificacoes-transferencias`, `notificacoes-cobrancas`), o mesmo valor de
`eventos_processados.nome_consumidor`. Sem pacote novo: `AddKeyedScoped` é de
`Microsoft.Extensions.DependencyInjection.Abstractions`, que o Shared Kernel não precisa referenciar
(quem registra é o módulo).

Justificativa para o Shared Kernel (Princípio VIII): é a abstração técnica de entrada de eventos
pedida na clarificação de 2026-11-29, sem regra de contexto. Não conhece fila, broker, tipo de evento
nem formato de payload; só define o que um módulo entrega à mensageria técnica para consumir uma
mensagem dentro da unidade de trabalho.

**Motivo**: FR-007. Os leitores e o efeito ficam no módulo, e o núcleo antigo não conhece nenhum tipo
de Notificações.

**Alternativas**:

- manipulador genérico `IManipuladorDeEventos<T>`: o núcleo teria de descobrir o `T` por reflexão
  para resolver o serviço; o tipo concreto fica só dentro do módulo (R6);
- o módulo referenciar `RabbitMQ.Client` e receber `IReadOnlyBasicProperties`: amarra o módulo ao
  broker e duplica a leitura de cabeçalhos;
- deixar os leitores no núcleo antigo e só o efeito no módulo: rejeitado na clarificação (o núcleo
  continuaria conhecendo o formato dos eventos de Notificações).

## R4. Base de consumo no núcleo antigo

**Decisão**: `ConsumidorEventos` deixa de ser genérico em `TMensagem` e passa a:

1. montar a `MensagemDeEvento` a partir da entrega (`Type`, `MessageId`, cabeçalho `versao` lido por
   `CabecalhosMensagem.LerInteiro`, corpo) por um adaptador interno `MensagemRabbitMq.De`;
2. abrir um escopo por entrega e resolver o manipulador keyed pelo `Fila.NomeConsumidor`;
3. `Ler`; se inválida, o mesmo caminho de hoje (DLQ sem nova tentativa, mesmo motivo);
4. se válida, `IUnidadeDeTrabalho.IniciarAsync`, `RegistrarEventoProcessado.sql` no `BankDbContext`
   (já inscrito na transação), `ProcessarAsync` do manipulador e `ConfirmarAsync`, nessa ordem e antes
   do ACK;
5. `TipoEvento` das métricas vem do manipulador.

`ConsumidorNotificacoesTransferencia` e `ConsumidorNotificacoesCobranca` continuam no núcleo como
subclasses finas, só com o `DescritorFila` da topologia. Ficam pelos nomes: mantêm a categoria do
logger dos logs 5003 a 5007 e o registro dos serviços hospedados, com diferença zero (SC-002).
`TopologiaMensageria`, `PoliticaNovaTentativa`, `PublicadorConfirmado`, `CabecalhosMensagem`,
`TelemetriaMensageria`, `EstadoMensageria` e `RegistrarEventoProcessado.sql` não mudam.

Na partida, cada consumidor confere que existe manipulador para o seu nome e falha com
`InvalidOperationException` se não houver: um Worker sem o módulo registrado não sobe consumindo
mensagens para o vazio.

**Motivo**: FR-005 a FR-007. A ordem registro → efeito → commit → ACK é a de hoje.

**Alternativas**: um consumidor genérico por fila, sem subclasses (muda a categoria do logger dos
logs técnicos de consumo, que não são de Notificações).

## R5. Transação do consumo

**Decisão**: o consumo passa da transação aberta direto no `BankDbContext` para a
`IUnidadeDeTrabalho` compartilhada (spec 018), porque o `NotificacoesDbContext` só participa da
mesma transação se estiver inscrito nela (`UseTransactionAsync`). Detalhes:

- isolamento `ReadCommitted`, igual ao de hoje;
- o repositório de notificações continua chamando `SaveChangesAsync` dentro da transação, como hoje.
  Assim, a violação de `ux_notificacoes_auditoria_evento_tipo` continua saindo como
  `DbUpdateException` do efeito (nova tentativa e DLQ), e o `ConfirmarAsync` só faz o commit;
- se o `ConfirmarAsync` devolver duplicidade (não acontece, porque nada fica pendente), o consumidor
  lança `InvalidOperationException` com o nome da restrição, e a mensagem segue o caminho de falha;
- uma exceção no efeito descarta o escopo sem commit; a unidade desfaz a transação ao ser descartada.
  Nada parcial fica gravado (SC-005).

**Motivo**: FR-006 e o edge case "falha entre a gravação das notificações e o registro do evento
processado". Com contextos separados sem a unidade, o EF Core tentaria abrir uma segunda transação na
mesma conexão.

**Alternativas**: o módulo gravar pelo `BankDbContext` (proibido por MOD-03) e duas transações com
compensação (Princípio IV: sem saga enquanto o banco é compartilhado).

## R6. Leitores e manipuladores no módulo

**Decisão**: em `Infrastructure/Mensageria` do módulo, tudo `internal`:

- `LeituraMensagem<T>`, `LeitorTransferenciaConcluida` e `LeitorCobrancaPaga` movidos com as mesmas
  regras e mensagens de invalidade. A única mudança de assinatura é a entrada: `Ler(MensagemDeEvento)`
  no lugar de `(ReadOnlyMemory<byte>, IReadOnlyBasicProperties)`. A versão vem de
  `VersaoNoCabecalho ?? corpo.versao`, como hoje;
- `ManipuladorDeEvento<T>` (base interna do módulo) converte entre `LeituraMensagem<T>` e
  `LeituraDeEvento` e faz o cast do conteúdo num só lugar;
- `ManipuladorTransferenciaConcluida` (chave `notificacoes-transferencias`, `TipoEvento =
  TransferenciaConcluidaV1.Tipo`) e `ManipuladorCobrancaPaga` (chave `notificacoes-cobrancas`,
  `TipoEvento = CobrancaPagaV1.Tipo`) chamam `INotificadorTransferencia` e `INotificadorCobranca`,
  resolvidos do escopo. Os testes continuam trocando esses notificadores por dublês.

Os nomes dos consumidores ficam em constantes do módulo e na topologia do núcleo. Um teste compara as
duas listas (R13).

**Motivo**: FR-007 e FR-008. Os testes dos leitores mudam só o auxiliar que monta a entrada: passam a
chamar `MensagemRabbitMq.De(corpo, propriedades)` do núcleo (acesso interno para testes), e as
asserções, inclusive as de versão no cabeçalho, ficam iguais (FR-019).

## R7. Contrato público vazio

**Decisão**: `Bank.Modulos.Notificacoes.Contratos` existe com só um marcador do assembly
(`ContratosNotificacoesAssemblyMarker`, classe estática vazia), sem pacotes, referenciando só o Shared
Kernel puro (MOD-04). Nenhum tipo de negócio. `ModuloNotificacoes` é o único tipo público do
assembly interno.

**Motivo**: FR-010 e clarificação de 2026-11-29. Nenhum contexto usa tipos de Notificações; o projeto
existe para a #71 acrescentar o que tiver consumidor, sem mudar o formato.

**Alternativas**: não criar o projeto (quebraria o formato da spec 017 e a regra de arquitetura que
espera o par) e expor `NotificacaoAuditoriaId` sem consumidor.

## R8. Domínio, casos de uso e métricas no módulo

**Decisão**: `git mv`, com namespace `Bank.Modulos.Notificacoes.*`, tudo `internal`:

- Domain: `NotificacaoAuditoria`, `NotificacaoAuditoriaId`, `TipoNotificacao`, `CanalNotificacao`;
- Application:
  - `Notificacoes/`: `NotificarTransferenciaConcluida`, `NotificarCobrancaPaga`,
    `DestinatariosNotificacao`;
  - `Abstracoes/`: `INotificadorTransferencia` (com `NotificacaoTransferencia`),
    `INotificadorCobranca` (com `NotificacaoCobranca`), `INotificacoesAuditoria`;
  - `Observabilidade/`: `MetricasNotificacoes`.
- Mesmos nomes de classe, `EventId` (5100, 5101, 5110, 5111), mensagens e campos de log. A categoria
  do logger dos casos de uso acompanha o namespace, como nas specs 018 a 022.
- `MetricasNotificacoes` mantém medidor `Bank.Notificacoes`, instrumento `bank.notificacoes.enviadas`,
  unidade, descrição ("Notificações de transferência enviadas, por papel do destinatário.") e a
  dimensão `papel`.

`Bank.Domain` fica só com `DomainAssemblyMarker`. `Bank.Application` fica só com o cadastro de
usuário. Os dois saem na #67.

**Motivo**: FR-001, FR-003, FR-004.

## R9. Persistência no módulo

**Decisão**:

- `NotificacoesDbContext` com `NotificacoesAuditoria`, conversores de `NotificacaoAuditoriaId`,
  `EventoId` e `UsuarioId`, schema `notificacoes` a partir da etapa 4 (`Schema = "notificacoes"`) e
  histórico `notificacoes.__EFMigrationsHistory`;
- `NotificacaoAuditoriaConfiguracao` movida sem mudar nomes de tabela, coluna, check
  (`ck_notificacoes_auditoria_tipo`, `ck_notificacoes_auditoria_canal`), índice único
  (`ux_notificacoes_auditoria_evento_tipo`), índice por destinatário
  (`ix_notificacoes_auditoria_usuario_destino_id`) ou PK (`pk_notificacoes_auditoria`);
- `NotificacoesAuditoriaRepositorio` movido, sobre o `NotificacoesDbContext`, ainda chamando
  `SaveChangesAsync` (R5);
- `BankDbContext` perde o `DbSet` e o conversor de `NotificacaoAuditoriaId`, e também o de
  `UsuarioId` se não sobrar uso (outbox e eventos processados só usam `EventoId`);
- `Bank.Infrastructure/DependencyInjection` perde o registro de `INotificacoesAuditoria`.

**Motivo**: FR-013 a FR-017 e MOD-03.

## R10. Registro nos hosts e migrations na inicialização

**Decisão**:

- `AddModuloNotificacoes`: `AddBancoCompartilhado` e `AddContextoDeDados<NotificacoesDbContext>`
  (histórico no schema do módulo) e o repositório;
- `AddModuloNotificacoesApi`: só `MigracoesNotificacoesNaInicializacao`, que lê
  `Persistencia:AplicarMigracoesNaInicializacao`. Sem endpoint, sem `MapModuloNotificacoes`
  (FR-002);
- `AddModuloNotificacoesWorker`: `TimeProvider`, métricas, os dois casos de uso e os dois
  manipuladores keyed;
- `RegistroModulos` da API e do Worker ganham a linha de Notificações depois de Cobranças. O
  `Program` do Worker deixa de chamar `AddNotificacoes`, e `Bank.Application.DependencyInjection`
  perde o método;
- `ModuloNotificacoes.NomeMedidor = "Bank.Notificacoes"`. `TelemetriaWorker.MeterNotificacoes` passa a
  apontar para ele (mesmo valor).

As migrations do núcleo antigo rodam antes das do módulo, porque os serviços hospedados iniciam em
sequência e o núcleo é registrado primeiro: a `RemoverNotificacoesDoNucleo` roda antes da
`MoverParaSchemaNotificacoes`.

**Motivo**: FR-002 e a ordem das specs 018 a 022.

## R11. Ordem dos participantes da unidade

**Decisão**: nada a mudar. No Worker, `AddPersistencia` registra o `BankDbContext` antes dos módulos,
e `ConfirmarAsync` grava os participantes na ordem de registro. Como o evento processado é gravado
por SQL direto e as notificações pelo `SaveChangesAsync` do repositório, nenhum participante tem
mudança pendente no commit.

**Motivo**: evitar dependência de ordem que não existe hoje.

## R12. Migração para o schema `notificacoes`

**Decisão**:

1. Migration do núcleo antigo `RemoverNotificacoesDoNucleo`: tira `NotificacaoAuditoria` do modelo
   do `BankDbContext`. A migration gerada é **editada** para ficar vazia (sem `DropTable`), com `Down`
   também vazio.
2. Migration `LinhaDeBase` do módulo, **vazia**: registra a tabela existente no histórico de
   Notificações, sem recriá-la (FR-014).
3. Migration `MoverParaSchemaNotificacoes`: `EnsureSchema("notificacoes")` e `RenameTable` de
   `notificacoes_auditoria` com `newSchema: "notificacoes"` (linhas, PK, índices e checks vão junto).
   Sem trigger. `Down` explícito com `newSchema: "public"`.
4. As migrations antigas do núcleo que citam `notificacoes_auditoria` continuam onde estão: rodam
   antes, com a tabela em `public`.

**Motivo**: FR-013 a FR-015, sem cópia de dados.

**Alternativas**: copiar a tabela (lento, risco de perder linhas) e deixar a remoção do modelo para a
#67 (o módulo ficaria preso ao `BankDbContext`).

## R13. Testes

**Decisão**:

- Movidos só nas referências: `NotificacaoAuditoriaTests`, `NotificarTransferenciaConcluidaTests`,
  `NotificarCobrancaPagaTests`, `LeitorTransferenciaConcluidaTests` e `LeitorCobrancaPagaTests` (o
  auxiliar `Ler` monta a entrada por `MensagemRabbitMq.De`, R6).
- Integração com a referência ao contexto novo: `ConsumoIdempotenteTests`,
  `NotificacoesAuditoriaTests` (o dublê `NotificacoesAuditoriaQueFalham` passa a usar o
  `NotificacoesDbContext`), `NotificacoesCobrancaTests`, `NovaTentativaEDlqTests`,
  `EventoPendenteOutboxTests`, `PublicacaoOutboxTests` e `DadosSensiveisMensageriaTests`.
- SQL de preparação: só onde a tabela é tocada depois da migração completa. `MigracaoIdentidadeTests`
  migra só o núcleo e Identidade e continua com `public.notificacoes_auditoria`, sem mudança.
- Novos:
  - `MigracaoNotificacoesTests`: banco vazio e populado, linhas, PK, índices, checks, nenhuma FK
    para outro schema e evento já processado antes da migração sem notificação nova depois dela
    (SC-006);
  - `MensagemRabbitMqTests` (unidade): o adaptador lê tipo, id e versão do cabeçalho como o leitor
    lia antes, inclusive cabeçalho ausente ou em outro tipo numérico;
  - `ManipuladoresDeEventosTests` (unidade): cada nome de consumidor da `TopologiaMensageria` com
    consumidor tem um manipulador keyed registrado pelo `AddModuloNotificacoesWorker`, e vice-versa;
  - partida do consumidor sem manipulador falha com `InvalidOperationException`.
- Arquitetura: `ModuloNotificacoes` no `PontoDeRegistro`, `IdentificadoresTipados` com o contexto
  `Notificacoes`, carregador com os dois assemblies novos, `ExcecoesConhecidas` vazia. Regras que só
  existiam para dependências do núcleo antigo sobre Notificações saem, se houver.
- Nenhuma asserção de comportamento muda (FR-019).

## R14. Pacotes e build

**Decisão**: nenhum pacote novo. Os dois projetos entram em `Bank.slnx` e no `Dockerfile` (`COPY`
dos `.csproj`), com `InternalsVisibleTo` para os três projetos de teste e `DynamicProxyGenAssembly2`.
`Bank.Modulos.Notificacoes` referencia os contratos de Identidade, Transferências e Cobranças, o Shared
Kernel e o kernel de infraestrutura, com `FrameworkReference` para `Microsoft.AspNetCore.App` (serviço
hospedado de migrations, como em Cobranças) e os pacotes EF Core já usados pelos outros módulos.
`Bank.Infrastructure` e `Bank.Application` deixam de referenciar os contratos de Transferências e
Cobranças, se não sobrar uso.

## R15. Ajustes na spec

Nenhum ajuste de requisito. O plano só detalha nomes internos: `IManipuladorDeEventos`,
`MensagemDeEvento`, `LeituraDeEvento`, `MensagemRabbitMq`, `ManipuladorTransferenciaConcluida`,
`ManipuladorCobrancaPaga`, `NotificacoesDbContext` e `MoverParaSchemaNotificacoes`.
