# Research: Módulo Transferências

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md) | **Data**: 2026-11-29

O ponto de partida é a `main` depois da spec 019 (PR #78). `RealizarTransferencia` já bloqueia,
debita e credita pelo contrato de Contas, e titular e destinatário já vêm dos contratos de
Identidade e Contas (RN-01 e RN-02 atendidas). As decisões abaixo cobrem o que ainda liga
Transferências ao núcleo antigo.

## R1. Ordem do trabalho

**Decisão**: primeiro tirar de Transferências o que não é dela e criar a abstração do outbox, ainda
com o código no núcleo antigo. Depois extrair o módulo e, por último, mudar o schema.

1. Calendário de Brasília e valor monetário no Shared Kernel; descrição própria de Cobranças (R2,
   R3).
2. Abstração de saída de eventos no Shared Kernel, implementada pelo núcleo antigo; a transferência
   passa a gravar o evento por ela (R4).
3. Esqueleto do módulo e contrato público (`TransferenciaId` e formato V1 do evento), com os
   consumidores do núcleo antigo já apontando para o contrato (R5, R6).
4. Domínio, aplicação, infraestrutura e endpoints no módulo, com `TransferenciasDbContext` ainda em
   `public` (R7 a R10).
5. Schema `transferencias` (R11, R12).
6. Documentação, prova final e comentário na #67.

**Racional**: os passos 1 e 2 deixam a suíte verde sem mexer em fronteira nenhuma, o que isola as
mudanças de comportamento possíveis (calendário, validação e outbox) das mudanças de lugar. Os
passos 3 e 4 são a extração propriamente dita, como na spec 019.

**Alternativa rejeitada**: mover tudo para o módulo de uma vez e depois corrigir as dependências.
Isso deixaria vários commits sem build.

## R2. Calendário de Brasília

**Decisão**: `CalendarioBrasilia` e `DiaBrasilia` vão para `Bank.SharedKernel.Calendario`, junto de
`CalendarioBancario`. O código não muda: só usa `TimeZoneInfo`, então cabe no kernel puro (MOD-05).
O registro continua como `TryAddSingleton<CalendarioBrasilia>()`, no `AddApplication`, no
`AddProcessamento` (usado pelo Worker) e no `AddModuloTransferenciasApi`. A resolução antecipada nos dois
`Program.cs` (que falha cedo sem `tzdata`) continua.

**Racional**: a constituição põe o calendário no Shared Kernel (Princípio VIII). Cartões, faturas,
cobranças, recebíveis e o processamento do dia usam o calendário, e nenhum deles é Transferências.

**Alternativas rejeitadas**:

- Expor o calendário no contrato de Transferências: Cartões e Cobranças passariam a depender de
  Transferências sem motivo de negócio.
- Uma cópia por contexto: duplicaria a regra do horário de verão.

## R3. Valor monetário e descrição

**Decisão** (clarificação de 2026-11-29):

- `ValorTransferencia` vira `ValorMonetario`, em `Bank.SharedKernel`, ao lado de `Dinheiro`. Mesmas
  regras, constantes (`Campo = "valor"`, mínimo, máximo) e mensagens. Transferências e Cobranças
  passam a usar `ValorMonetario`, inclusive em `Cobranca.Emitir`.
- `DescricaoTransferencia` fica no módulo, interna.
- Cobranças ganha `DescricaoCobranca` em `Bank.Domain/Cobrancas`, com o mesmo campo, o mesmo limite
  de 200 e a mesma mensagem. `Cobranca.CampoDescricao` e `TamanhoMaximoDescricao` passam a apontar
  para ela. A regra própria da cobrança (descrição obrigatória) continua onde está.

**Racional**: o valor é regra de dinheiro, não de transferência. A descrição é regra de cada
operação e pode divergir no futuro.

**Alternativas rejeitadas**: cópia do valor em Cobranças (duplica regra de dinheiro) e as duas
regras no contrato de Transferências (Cobranças dependeria de Transferências).

## R4. Saída de eventos (outbox)

**Decisão** (clarificação de 2026-11-29):

- No kernel puro (`Bank.SharedKernel.Aplicacao`):
  - `EventoDeIntegracao(EventoId Id, string Tipo, int Versao, string Payload, DateTimeOffset OcorridoEm)`;
  - `ISaidaDeEventos.Adicionar(EventoDeIntegracao evento)`: registra o evento para gravação na
    unidade de trabalho em andamento. Não grava nem publica nada sozinha.
- No núcleo antigo (`Bank.Infrastructure/Mensageria`): `SaidaDeEventosOutbox`, interna, que chama
  `contexto.EventosOutbox.Add(EventoOutbox.De(evento))`. O `EventoOutbox.De(EventoDeIntegracao)`
  substitui o `De(TransferenciaConcluida)` e continua capturando o `traceparent` e o `tracestate`
  ativos no momento da gravação. Registrada como scoped no `AddPersistencia` (API e Worker).
- `EventoOutbox.De(CobrancaPaga)` continua; Cobranças só passa a usar a abstração na #65.
- Ordem de gravação: o `BankDbContext` é registrado antes dos módulos, então o outbox grava primeiro.
  Tudo está na mesma transação, e não há FK entre as tabelas. Uma chave de idempotência duplicada
  desfaz o evento junto.

**Justificativa para o Shared Kernel** (Princípio VIII): é uma abstração técnica comum, igual à
`IUnidadeDeTrabalho`, sem regra de nenhum contexto. Sem ela, todo módulo que publica evento
precisaria do contexto de dados do núcleo antigo (MOD-03) ou de um outbox próprio. Cartões e
Cobranças vão usá-la.

**Alternativas rejeitadas**:

- Outbox próprio em `transferencias`, com o despachante lendo duas tabelas: muda a publicação e o
  operacional, e a separação das tabelas de eventos está fora de escopo.
- Mover tabela e despachante para um componente novo agora: escopo de outra issue.
- Barramento em memória com publicação depois do commit: perde a garantia do Princípio IV.

## R5. Formato da mensagem `transferencia.concluida`

**Decisão** (clarificação de 2026-11-29): Transferências é dono do formato.

- No contrato, `TransferenciaConcluidaV1`, público, com as mesmas propriedades e na mesma ordem de
  hoje (`EventoId`, `TipoEvento`, `Versao`, `TransferenciaId`, `PagadorUsuarioId`, `PagadorNome`,
  `RecebedorUsuarioId`, `RecebedorNome`, `Valor`, `Descricao`, `OcorridoEm`), e as constantes:
  - `Tipo = "transferencia.concluida"` e `VersaoAtual = 1` (hoje no evento de domínio; `VersaoAtual`
    porque a propriedade `Versao` ocupa o nome, como em `CobrancaPagaV1`);
  - `TipoEventoValor = "TransferenciaConcluida"`;
  - `Json` (`JsonSerializerDefaults.Web`) e `Serializar()`.
- O evento de domínio `TransferenciaConcluida` fica interno no módulo. A conversão para o V1 e para
  `EventoDeIntegracao` fica na infraestrutura do módulo (`UnidadeDeTransferencia`).
- No núcleo antigo:
  - `LeitorTransferenciaConcluida` usa as constantes do contrato. A validação dos campos
    obrigatórios com o `ConteudoLido` nulável continua igual;
  - `NotificacaoTransferencia` usa o `TransferenciaId` do contrato;
  - `CobrancaPagaV1` deixa de usar `TransferenciaConcluidaV1.Json` e passa a usar
    `JsonEventos.Opcoes`, novo, no núcleo antigo, com os mesmos padrões;
  - `TopologiaMensageria`, `ConsumidorNotificacoesTransferencia`, o despachante e os nomes de filas
    e exchanges não mudam.

**Racional**: quem publica define o formato. O núcleo antigo não precisa conhecer cada evento de cada
módulo, e o padrão serve para Cobranças e Cartões.

**Prova**: `ContratoEventosTests` passa a comparar o payload com o JSON de referência byte a byte.
Uma mensagem gravada antes da mudança é lida pelo leitor novo (R13).

## R6. Contrato público

**Decisão**: `Bank.Modulos.Transferencias.Contratos` tem só:

- `TransferenciaId` (vem de `Bank.Domain/Transferencias`);
- `TransferenciaConcluidaV1` (R5).

Nenhuma interface de consulta: nenhum código fora do módulo lê transferências. Os erros, o
comprovante, os limites e o extrato são internos. Isso fecha o "o que mais o plano mostrar
necessário" do FR-013: nada.

**Racional**: contrato mínimo, como manda o Princípio VIII. Cobranças, Cartões e Notificações não
consultam transferências.

## R7. Endpoints, erros e títulos

**Decisão**:

- `TransferenciasEndpoints` vai para `Modulos/Transferencias/…/Endpoints/`, com o mesmo grupo
  (`/api/v1/transferencias`), a mesma tag, os mesmos nomes de operação, resumos e descrições, as
  mesmas políticas e os mesmos DTOs de resposta (mesmos nomes de tipo, para os ids de schema do
  OpenAPI não mudarem). `MapModuloTransferencias` mapeia as cinco rotas.
- `EndpointsComuns.CabecalhoIdempotencia` e `ComChaveIdempotencia` vão para o
  `Bank.SharedKernel.Web` (`EndpointsIdempotentes`), usados pelo módulo e pelos endpoints de
  Cobranças, Faturas e Recebíveis no host. O `Bank.SharedKernel.Web` passa a referenciar
  `Microsoft.AspNetCore.OpenApi`, que já está no `Directory.Packages.props` (R14).
  `BandeiraResposta` fica em `EndpointsComuns`.
- `ErrosTransferencia` fica interno no módulo, com `Titulos` próprios para `destinatario-nao-encontrado`,
  `autotransferencia` e `limite-excedido`. Esses três saem do `TitulosNucleo` do host, já que nada
  no núcleo antigo os produz.
- O título de `idempotencia-divergente` vai para `ErrosIdempotencia.Titulos`, no Shared Kernel, ao
  lado do código, porque Cobranças também o usa. O host e o módulo combinam esse título.
- O módulo responde com `ErrosTransferencia.Titulos.Combinar(ErrosIdempotencia.Titulos)
  .Combinar(ErrosIdentidade.Titulos).Combinar(ErrosContas.Titulos)`. `usuario-nao-encontrado` e
  `saldo-insuficiente` continuam saindo com o mesmo título de hoje.

**Racional**: as rotas são de Transferências, como `/carteiras/minha` é de Contas (spec 019, R10). Os
textos e os `type` não mudam, então o ProblemDetails e o OpenAPI ficam iguais.

## R8. Observabilidade

**Decisão**:

- `MetricasTransferencias` vai para `Application/Observabilidade` do módulo, interna, com o mesmo
  medidor (`Bank.Transferencias`), os mesmos instrumentos e as mesmas tags.
- `ModuloTransferencias.NomeMedidor` (constante pública, no único tipo público fora do contrato)
  substitui o `MetricasTransferencias.NomeMeter` no `TelemetryExtensions` da API.
- Os logs de conclusão, de recusa por limite e de notificação mantêm mensagem, nível e campos. A
  categoria acompanha o namespace novo, como nas specs 018 e 019.

## R9. Registro e opções de limite

| Ponto | Registra |
| --- | --- |
| `AddModuloTransferencias` (API e Worker) | `AddBancoCompartilhado`, `AddContextoDeDados<TransferenciasDbContext>` com histórico em `transferencias.__EFMigrationsHistory`, `ITransferenciaRepositorio`, `IUnidadeDeTransferencia`, `IExtratoConsultas` |
| `AddModuloTransferenciasApi` | `LimitesTransferenciaOptions` + validador + `ValidateOnStart`, `CalendarioBrasilia`, `MetricasTransferencias`, os cinco casos de uso, `MigracoesTransferenciasNaInicializacao` |
| `AddModuloTransferenciasWorker` | nada (formato 1.1.0) |
| `MapModuloTransferencias` | as cinco rotas de `/transferencias` |

- As opções de limite continuam só na API, como hoje (o Worker não chama `AddApplication`).
- Ordem dos serviços hospedados na API: migrations do núcleo antigo → Identidade → Contas →
  Transferências.
- `ISaidaDeEventos` vem do núcleo antigo (`AddPersistencia`), registrado nos dois hosts.
- O `DependencyInjection` do núcleo antigo perde os registros de Transferências.

## R10. Persistência no módulo

**Decisão**:

- `TransferenciasDbContext`, com `DbSet<Transferencia>`, conversores de `TransferenciaId` e
  `CarteiraId`, e `TransferenciaConfiguracao` movida sem mudança de nomes (tabela, colunas, índices,
  checks). `HasDefaultSchema("transferencias")` entra só no passo 5 (R1).
- `TransferenciaRepositorio` e `ExtratoConsultas` (renomeada `ConsultasExtrato`) passam a usar o
  `TransferenciasDbContext`. As leituras de Contas e Identidade continuam pelos contratos.
- `UnidadeDeTransferencia` vira adaptador da unidade genérica, do `TransferenciasDbContext` e da
  `ISaidaDeEventos`. A duplicidade em `ux_transferencias_origem_chave` continua sendo
  `ResultadoConfirmacao.ChaveDuplicada`.
- `Comprovante`, `ItemExtrato`, `ContraparteExtrato`, `PaginaExtrato`, `ITransferenciaRepositorio`,
  `IUnidadeDeTransferencia` e `IExtratoConsultas` vão para `Application/Abstracoes` do módulo,
  internos.
- `BankDbContext` perde `Transferencias` e o conversor de `TransferenciaId`.

## R11. Migração para o schema `transferencias`

**Decisão**, seguindo as specs 018 e 019:

1. Migration do núcleo antigo `RemoverTransferenciasDoNucleo`: tira `Transferencia` do modelo do
   `BankDbContext`. A migration gerada é **editada** para não ter `DropTable`: a tabela passa a ser
   do módulo. Não há FK a remover: as de carteira saíram na spec 019 e a de usuário, na spec 018.
2. Migration `LinhaDeBase` do módulo, **vazia**: registra a tabela existente no histórico de
   Transferências. Banco novo e banco populado chegam ao mesmo estado.
3. Migration `MoverParaSchemaTransferencias` do módulo:
   - `EnsureSchema("transferencias")` e `RenameTable("transferencias", newSchema: "transferencias")`.
     Linhas, índices, checks e o trigger vão junto;
   - cria `transferencias.impedir_alteracao_de_transferencia()` e recria `tg_transferencias_imutavel`
     apontando para ela, em `Sql/Procedures/ProtegerTransferencias.sql` do módulo. A função
     `public.impedir_alteracao_de_registro_imutavel()` continua, porque os três triggers de Cartões a
     usam (FR-021);
   - `Down` explícito: devolve a tabela a `public` e o trigger à função de `public`
     (`Sql/Procedures/RemoverProtecaoTransferencias.sql`).
4. **Ordem**: o núcleo antigo sempre antes do módulo (R9).

**Alternativas rejeitadas**: copiar a tabela (demora e arrisca a imutabilidade) e manter o trigger na
função de `public` (o módulo dependeria de um objeto fora do próprio schema).

## R12. SQL fora do módulo

**Decisão**:

- O código de produção do núcleo antigo não tem SQL sobre `transferencias` (verificado: só o
  `TransferenciaRepositorio`, o `ExtratoConsultas` e a unidade, que vão para o módulo, via LINQ).
- `RazaoEImutabilidadeTests` e `AtomicidadeMovimentacaoTests` passam a usar
  `transferencias.transferencias`.
- Os testes de migração antigos (`DadosBancariosMigracaoTests`, `MigracaoOrigemLancamentoTests`,
  `MigracaoContasTests`) inserem em `transferencias` numa versão anterior do banco, em que a tabela
  está em `public`, e continuam como estão.
- Os testes e2e só usam HTTP para transferências; nenhum SQL de apoio cita a tabela. O FR-022 é
  atendido sem mudança no frontend.
- `scripts/sql/` não cita `transferencias`.

## R13. Testes

**Novos**:

- `MigracaoTransferenciasTests` (integração): banco vazio e banco populado na versão anterior a
  `RemoverTransferenciasDoNucleo`. Confere a tabela em `transferencias`, as linhas preservadas,
  índices e checks, nenhuma FK cruzando schemas, o trigger ativo com a função nova, os triggers de
  Cartões ainda ativos e um reenvio com a chave de uma transferência antiga devolvendo o
  comprovante original.
- `SaidaDeEventosTests` (integração): o evento entra no outbox só com a confirmação; um
  `DesfazerAsync` não deixa evento; o `traceparent` ativo é gravado.
- `PublicacaoOutboxTests` ganha um caso com evento pendente gravado antes da mudança (payload do
  formato antigo) publicado e consumido depois dela.
- `ContratoEventosTests`: payload V1 igual, byte a byte, ao JSON de referência.
- `ContratoHttpTransferenciasTests`: as cinco rotas comparadas com o OpenAPI normalizado da `main`,
  no padrão do `ContratoHttpContasTests`.
- `ValorMonetarioTests` (unitário): as asserções de `ValorTransferenciaTests`, com o tipo novo.

**Movidos ou adaptados (só referências)**: `RealizarTransferenciaTests`, `ConsultarDestinatarioTests`,
`ConsultarLimitesTests`, `ConsultarTransferenciaTests`, `ObterExtratoTests`, `LimitesTransferenciaTests`,
`LimitesTransferenciaOptionsTests`, `TransferenciaTests`, `CalendarioBrasiliaTests`,
`LeitorTransferenciaConcluidaTests`, `EventoOutboxTests`, `NotificarTransferenciaConcluidaTests` e
os dublês. Os testes de concorrência (`ConcorrenciaTransferenciaTests`, `ConcorrenciaLimiteTests`),
de idempotência (`IdempotenciaTransferenciaTests`) e de atomicidade não mudam asserções.

**Arquitetura**: o `CarregadorArquitetura` já carrega todo `Bank.Modulos.*.dll` da saída.
`IdentificadoresTipadosTests`, `SqlEmbutidoTests` e `PontoDeRegistroTests` passam a incluir
Transferências. `ExcecoesConhecidas` continua vazia.

## R14. Pacotes e build

- Nenhum pacote novo na solução.
- `Bank.SharedKernel.Web` passa a referenciar `Microsoft.AspNetCore.OpenApi` (já usado pela API).
  O kernel web pode usar ASP.NET Core (MOD-05 só proíbe EF, RabbitMQ, OpenTelemetry e Npgsql nele).
- `Bank.slnx` e `Dockerfile` ganham os dois `.csproj` novos.
- Os projetos de teste ganham a referência ao módulo; o módulo ganha `InternalsVisibleTo` dos três.

## R15. Ajustes na spec

Nenhum requisito muda. Três precisões entram na spec no mesmo PR:

- FR-013: o contrato público fica só com `TransferenciaId` e `TransferenciaConcluidaV1` (R6).
- Assumptions: o título de `idempotencia-divergente` vai para o Shared Kernel (R7).
- FR-022 e US5, cenário 5: o e2e não tem SQL sobre a tabela de transferências (R12); a exceção do
  SQL de apoio do e2e deixa de existir.
