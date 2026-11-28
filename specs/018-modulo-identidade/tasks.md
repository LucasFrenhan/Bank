---

description: "Lista de tarefas da feature 018-modulo-identidade"
---

# Tasks: Módulo Identidade

**Input**: Design documents from `specs/018-modulo-identidade/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII).
- Comportamento novo (unidade genérica, adaptador, porta, cadastro em duas fases, migração,
  regras estendidas): o teste é escrito antes e falha primeiro.
- Código movido: a prova é a suíte existente com as mudanças permitidas pelo FR-022 (research R14).

**Organization**:
- A fundação cria os projetos e move os tipos de valor para o contrato, porque todo o resto
  depende deles.
- US1: unidade de trabalho genérica.
- US2: move Identidade para o módulo.
- US3: troca os consumidores pelo contrato e fecha a verificação de fronteira.
- US4: leva os dados para o schema `identidade`.
- US2 e US3 rodam em sequência e formam um único bloco de compilação: a primeira verificação completa da extração é a T064, no fim da US3.
- As migrations que removem as FKs e registram a linha de base entram na US2, junto com a mudança de modelo.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `sk/` | `back/src/SharedKernel/Bank.SharedKernel/` |
| `ski/` | `back/src/SharedKernel/Bank.SharedKernel.Infrastructure/` |
| `skw/` | `back/src/SharedKernel/Bank.SharedKernel.Web/` |
| `mi/` | `back/src/Modulos/Identidade/Bank.Modulos.Identidade/` |
| `mic/` | `back/src/Modulos/Identidade/Bank.Modulos.Identidade.Contratos/` |
| `dom/` | `back/src/Bank.Domain/` |
| `app/` | `back/src/Bank.Application/` |
| `infra/` | `back/src/Bank.Infrastructure/` |
| `api/` | `back/src/Bank.Api/` |
| `wrk/` | `back/src/Bank.Worker/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `ex/` | `back/tests/Bank.ArchitectureTests.Exemplos/` |
| `s17/` | `specs/017-modulos-fundacao/` |

Convenção para mover código: `git mv`, trocar o namespace para `Bank.Modulos.Identidade.<Camada>.<Pasta>`, trocar `public` por `internal` e manter nomes, membros, comentários e mensagens.

---

## Phase 1: Setup

**Purpose**: linha de base para provar "sem mudança" e os projetos novos.

- [X] T001 Registrar a linha de base na `main` (worktree `../bank-main`, quickstart passo 0):
  - contagem de testes por projeto com `dotnet test --solution src/backend/Bank.slnx -c Release`;
  - OpenAPI normalizado (`jq -S '.tags |= sort_by(.name)'`), salvo como `openapi-main.json` no scratchpad;
  - payload decodificado de um token de login (chaves e valores de `sub`, `email`, `tipo_conta`, `carteira_id`);
  - anotar tudo no rascunho do PR (SC-001, SC-002).
- [X] T002 [P] Criar `mic/Bank.Modulos.Identidade.Contratos.csproj` (herda `back/Directory.Build.props`):
  - só `ProjectReference` para `sk/Bank.SharedKernel.csproj`;
  - nenhum `PackageReference` (MOD-04, regra de `.Contratos`).
- [X] T003 [P] Criar `mi/Bank.Modulos.Identidade.csproj`:
  - `FrameworkReference Microsoft.AspNetCore.App`;
  - `ProjectReference` para `mic/`, `sk/`, `ski/` e `skw/`;
  - `PackageReference` (versões centrais) `Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.EntityFrameworkCore.Relational`, `Microsoft.EntityFrameworkCore.Design` (`PrivateAssets="all"`), `Microsoft.Extensions.Identity.Core` e `Microsoft.AspNetCore.Authentication.JwtBearer`;
  - `EmbeddedResource` para `Infrastructure/Persistencia/Sql/**/*.sql`;
  - `InternalsVisibleTo` para `Bank.UnitTests`, `Bank.IntegrationTests`, `Bank.ArchitectureTests` e `DynamicProxyGenAssembly2` (research R16; formato 017).
- [X] T004 [P] Criar `skw/Bank.SharedKernel.Web.csproj`:
  - `FrameworkReference Microsoft.AspNetCore.App` e `ProjectReference` só para `sk/`;
  - `InternalsVisibleTo Bank.UnitTests` (research R10).
- [X] T005 Incluir os 3 projetos em `back/Bank.slnx`:
  - `/src/SharedKernel/` e uma nova pasta `/src/Modulos/Identidade/`;
  - copiar os 3 `.csproj` em `back/Dockerfile` antes do `dotnet restore`;
  - `ProjectReference` para `mi/` em `api/Bank.Api.csproj` e em `wrk/Bank.Worker.csproj`;
  - `ProjectReference` para `mic/` em `dom/Bank.Domain.csproj`;
  - `ProjectReference` para `mi/` e `skw/` nos 3 projetos de teste.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: os tipos de valor de Identidade passam para o contrato e o ponto de registro existe. Todas as histórias dependem disso.

- [X] T006 Mover para `mic/` com namespace `Bank.Modulos.Identidade.Contratos`, mantendo membros, valores numéricos e comentários (contracts/contrato-publico-identidade.md, "Tipos de valor"):
  - `git mv` de `dom/Usuarios/UsuarioId.cs` (`UsuarioId : IIdentificador<UsuarioId>` com `De`, `Novo`, `ToString`);
  - `git mv` de `dom/Permissoes/Permissao.cs`;
  - `git mv` de `dom/Permissoes/PermissoesPorPerfil.cs`.
- [X] T007 Separar `dom/Usuarios/TipoConta.cs`:
  - o enum `TipoConta` (`PessoaFisica = 1`, `PessoaJuridica = 2`) vai para `mic/TipoConta.cs`;
  - `TiposConta` (`Campo`, `Converter`) fica em `dom/Usuarios/TiposConta.cs` por enquanto (vai para o módulo na T031).
- [X] T008 Trocar `using Bank.Domain.Usuarios` / `Bank.Domain.Permissoes` por `using Bank.Modulos.Identidade.Contratos` onde só `UsuarioId`, `TipoConta`, `Permissao` ou `PermissoesPorPerfil` são usados:
  - em `back/src/**/*.cs`, incluindo `cref` XML;
  - em `back/tests/**/*.cs`, só `using` (FR-022).
  - Build verde.
- [X] T009 Criar `mi/ModuloIdentidade.cs`, `public static class ModuloIdentidade` em `Bank.Modulos.Identidade` (contracts/contrato-publico-identidade.md, "Ponto de registro"):
  - `AddModuloIdentidade`, `AddModuloIdentidadeApi` e `AddModuloIdentidadeWorker`, todos com `(IServiceCollection, IConfiguration)`;
  - `MapModuloIdentidade(IEndpointRouteBuilder)`;
  - por enquanto, só `ArgumentNullException.ThrowIfNull`.
- [X] T010 Registrar o módulo nos hosts:
  - `api/Modulos/RegistroModulos.cs`: `servicos.AddModuloIdentidade(configuracao).AddModuloIdentidadeApi(configuracao)` e `rotas.MapModuloIdentidade()`;
  - `wrk/Modulos/RegistroModulos.cs`: `servicos.AddModuloIdentidade(configuracao).AddModuloIdentidadeWorker(configuracao)`;
  - atualizar os comentários `<code>` dos dois arquivos com o método `Api` (research R8).
- [X] T011 Rodar `dotnet test --solution back/Bank.slnx`:
  - a contagem deve ser a da T001;
  - `PontoDeRegistroTests` e `FronteirasTests` verdes com `ExcecoesConhecidas.Todas` vazia (o núcleo antigo só usa `.Contratos` e `ModuloIdentidade`, MOD-06).

**Checkpoint**: o contrato existe com os tipos de valor e o módulo está registrado (vazio) nos dois hosts.

---

## Phase 3: User Story 1 - Transação compartilhada entre módulos (Priority: P1) 🎯 MVP

**Goal**: uma unidade de trabalho genérica no Shared Kernel confirma ou desfaz juntas as gravações de vários contextos de dados. Os casos de uso atuais passam a usá-la sem mudar comportamento.

**Independent Test**: um caso de uso de teste grava em dois `DbContext` na mesma unidade:
- o sucesso confirma os dois num único commit;
- uma violação de unicidade no segundo desfaz o primeiro;
- as suítes de cartão, cobrança, fatura, recebível e processamento diário passam sem mudança.

### Testes da US1 (escritos antes, falham primeiro)

- [X] T012 [P] [US1] `it/UnidadeDeTrabalhoCompartilhadaTests.cs` (contracts/unidade-de-trabalho.md, "Garantias"):
  - dois `DbContext` de teste (`ContextoAlfa` e `ContextoBeta`, tabelas `alfa_itens` e `beta_itens` com índice único nomeado, criadas por `EnsureCreated` num banco de teste próprio), registrados por `AddBancoCompartilhado` e `AddContextoDeDados`;
  - casos:
    1. sucesso grava as duas tabelas;
    2. duplicidade no segundo contexto devolve `Confirmacao.Duplicidade("<nome do índice>")` e nenhuma linha do primeiro fica no banco;
    3. `DesfazerAsync` descarta tudo e limpa os `ChangeTracker`;
    4. `IniciarAsync` duas vezes lança `InvalidOperationException`;
    5. `ConfirmarAsync` sem transação lança `InvalidOperationException`;
    6. sem `IniciarAsync`, `SaveChanges` de um contexto funciona como hoje.
- [X] T013 [P] [US1] `ut/SharedKernel/ConfirmacaoTests.cs`:
  - `Confirmacao.Ok.Sucesso` é verdadeiro com `Restricao` nula;
  - `Duplicidade("x")` não é sucesso e tem `Restricao == "x"`;
  - `Duplicidade` com nome vazio ou nulo lança `ArgumentException`.
- [X] T014 [P] [US1] `ut/Infrastructure/UnidadeDeTrabalhoNucleoTests.cs`, com dublê da genérica (contracts/unidade-de-trabalho.md, tabela de tradução):
  - `AutorizacaoCartaoConfiguracao.IndiceChave`, `FaturaConfiguracao.IndiceChave` e `RecebivelConfiguracao.IndiceChave` → `ChaveDuplicada`;
  - `CartaoConfiguracao.IndiceUsuario` → `CartaoDoUsuarioDuplicado`;
  - `CartaoConfiguracao.IndiceImpressaoDigital` → `NumeroDeCartaoDuplicado`;
  - `CobrancaConfiguracao.IndiceCodigo` → `CodigoDeCobrancaDuplicado`;
  - `Ok` → `Ok`;
  - restrição desconhecida → `InvalidOperationException` com o nome da restrição na mensagem;
  - `IniciarAsync` e `DesfazerAsync` são repassados.

### Implementação da US1

- [X] T015 [P] [US1] Criar `sk/Aplicacao/UnidadeDeTrabalho.cs` (namespace `Bank.SharedKernel.Aplicacao`), com os comentários XML do contrato (research R1):
  - `IUnidadeDeTrabalho` (`IniciarAsync`, `ConfirmarAsync → Task<Confirmacao>`, `DesfazerAsync`);
  - `readonly record struct Confirmacao` (`Restricao`, `Sucesso`, `Ok`, `Duplicidade(string)`).
- [X] T016 [US1] Adicionar `PackageReference Npgsql.EntityFrameworkCore.PostgreSQL` (versão central) em `ski/Bank.SharedKernel.Infrastructure.csproj` (research R16).
- [X] T017 [US1] Criar `ski/Persistencia/BancoCompartilhado.cs` (research R2):
  - `AddBancoCompartilhado(IServiceCollection, IConfiguration)`, idempotente com `TryAdd`:
    - `NpgsqlDataSource` singleton de `ConnectionStrings:Bank`;
    - `NpgsqlConnection` scoped por `dataSource.CreateConnection()`;
    - `IUnidadeDeTrabalho` → `UnidadeDeTrabalhoCompartilhada` scoped;
    - `TimeProvider.System`.
  - `AddContextoDeDados<TContexto>(IServiceCollection, Action<NpgsqlDbContextOptionsBuilder>? npgsql = null)`:
    - `AddDbContext<TContexto>((sp, o) => o.UseNpgsql(sp.GetRequiredService<NpgsqlConnection>(), npgsql))`;
    - inscreve o contexto como participante (`IParticipanteUnidadeDeTrabalho` interno, que expõe o `DbContext`).
- [X] T018 [US1] Criar `ski/Persistencia/UnidadeDeTrabalhoCompartilhada.cs` (`internal sealed`, `IAsyncDisposable`), com o comportamento da tabela "Garantias" de contracts/unidade-de-trabalho.md:
  - `IniciarAsync`: abre a conexão se estiver fechada, `BeginTransactionAsync(IsolationLevel.ReadCommitted)` e `Database.UseTransaction` em cada participante.
  - `ConfirmarAsync`: `SaveChangesAsync` em cada participante, na ordem de registro, e depois `CommitAsync`.
  - Sucesso: `ChangeTracker.Clear()` em todos e `Confirmacao.Ok`.
  - `DbUpdateException` com `PostgresException { SqlState: 23505 }`: rollback, `ChangeTracker.Clear()` e `Duplicidade(ConstraintName)`.
  - `DesfazerAsync`: rollback se houver transação e `Clear()` sempre.
  - Estados inválidos: `InvalidOperationException` com as mensagens de hoje.
  - Ao encerrar, `UseTransaction(null)` em cada participante.
- [X] T019 [US1] Trocar o registro do `BankDbContext` em `infra/DependencyInjection.cs` (`AddPersistencia`): `services.AddBancoCompartilhado(configuration).AddContextoDeDados<BankDbContext>()` no lugar de `AddDbContext` com a connection string. Conferir que `MigracoesNaInicializacao`, `LancamentosDeAberturaNaInicializacao` e o `BankWorkerFactory` continuam funcionando.
- [X] T020 [US1] Renomear `app/Abstracoes/IUnidadeDeTrabalho.cs` para `IUnidadeDeTrabalhoNucleo.cs` (interface `IUnidadeDeTrabalhoNucleo`):
  - `ResultadoGravacao` intacto;
  - o comentário cita a research R3;
  - trocar o tipo injetado em `app/Cartoes/SolicitarCartao.cs`, `app/Cobrancas/{CancelarCobranca,EmitirCobranca,PagarCobranca}.cs`, `app/Faturas/PagarFatura.cs`, `app/Processamento/ProcessarDia.cs`, `app/Recebiveis/AnteciparRecebivel.cs`, `app/Autenticacao/{Autenticar,EncerrarSessao,RenovarSessao}.cs`, nos `cref` de `app/Abstracoes/{ICarteiraRepositorio,ISessaoRepositorio}.cs` e nos dublês de `ut/Application/*.cs` (só a referência).
- [X] T021 [US1] Reescrever `infra/Persistencia/UnidadeDeTrabalho.cs` como adaptador, `internal sealed class UnidadeDeTrabalho(IUnidadeDeTrabalho generica) : IUnidadeDeTrabalhoNucleo` (alias de namespace para a genérica):
  - delega `IniciarAsync` e `DesfazerAsync`;
  - traduz `ConfirmarAsync` pela tabela da T014;
  - registro: `services.AddScoped<IUnidadeDeTrabalhoNucleo, UnidadeDeTrabalho>()` em `infra/DependencyInjection.cs`.
- [X] T022 [US1] Rodar a suíte: T012 a T014 verdes e todos os testes existentes verdes, sem mudança de asserção. Destaque para `RestricoesCartoesTests`, `CobrancasTests`, `PagamentoCobrancaTests`, `ConcorrenciaPagamentoTests`, `RecebiveisTests`, `PagamentoFaturaTests`, `ProcessamentoDiarioTests`, `SessaoTests` e `RenovacaoConcorrenteTests` (FR-003).

**Checkpoint**: transação compartilhada pronta e provada. O sistema se comporta como antes.

---

## Phase 4: User Story 2 - Identidade como módulo, sem mudança de comportamento (Priority: P1)

**Goal**: usuários, autenticação, sessões e permissões vivem no módulo. Login, renovação, saída e `/usuarios/me` são endpoints do módulo, e o cadastro grava usuário e carteira na unidade genérica.

**Independent Test** (executado na T064, ao fim da US3, porque US2 e US3 formam um único bloco de compilação, análise F1):
- a suíte existente passa (FR-022);
- o OpenAPI normalizado é igual ao da T001 e o recorte versionado da T056 confere;
- as claims do token têm os mesmos nomes e valores (T055);
- o Worker sobe e executa a limpeza de sessões.

O bloco do kernel web (T023–T030) compila e é testado sozinho, antes do bloco de domínio.

### Tradução de erros: `Bank.SharedKernel.Web` (research R10)

- [X] T023 [P] [US2] Teste `ut/SharedKernel/TitulosProblemaTests.cs`:
  - `Obter` devolve o título ou `null`;
  - `Combinar` une dois conjuntos;
  - `Combinar` com código repetido lança `ArgumentException`.
- [X] T024 [P] [US2] Teste `ut/ErrorHandling/ResultadoHttpTests.cs` (cópia dos casos de `ut/ErrorHandling/ResultadoHttpExtensionsTests.cs`, chamando `ResultadoHttp.ParaProblema(resultado, titulos)`):
  - `ValidationProblemDetails` com o título "Dados inválidos" e `type` `urn:bank:problema:validacao`;
  - status por `TipoErro`;
  - título vindo do dicionário, com o código como fallback;
  - `extensions` de `Erro.Detalhes`;
  - exceção ao converter um sucesso.
- [X] T025 [P] [US2] Criar `sk/Aplicacao/TitulosProblema.cs`: `sealed class TitulosProblema` imutável com construtor `(IReadOnlyDictionary<string, string>)`, `Obter(string)` e `Combinar(TitulosProblema)` (contracts/unidade-de-trabalho.md).
- [X] T026 [US2] Criar `skw/ResultadoHttp.cs` (namespace `Bank.SharedKernel.Web`): `public static class ResultadoHttp` com `PrefixoTipo`, `Tipo(codigo)`, `TituloValidacao = "Dados inválidos"` e `ParaProblema(this Resultado, TitulosProblema)`. A lógica de `api/ErrorHandling/ResultadoHttpExtensions.cs` é movida sem mudança de saída.
- [X] T027 [US2] Reduzir `api/ErrorHandling/ResultadoHttpExtensions.cs`:
  - mantém `PrefixoTipo`, `Tipo` e `ParaProblema(this Resultado)` sem argumento, delegando a `ResultadoHttp.ParaProblema(resultado, Titulos)`;
  - `Titulos = TitulosNucleo.Combinar(ErrosIdentidade.Titulos)`;
  - `TitulosNucleo` com os códigos do núcleo antigo de hoje (`carteira-nao-encontrada`, `destinatario-nao-encontrado`, `autotransferencia`, `saldo-insuficiente`, `idempotencia-divergente`, `limite-excedido`, os de cartão, cobrança, fatura e recebível);
  - sem os 5 códigos de Identidade;
  - `ResultadoHttpExtensionsTests` continua verde sem mudança.
- [X] T028 [US2] Estender `arq/Modulos/RegrasFronteira.cs` (research R10):
  - novo `KernelWeb` (`^Bank\.SharedKernel\.Web(\.|$)`) e `KernelPuro` exclui `KernelWeb`;
  - MOD-05 para `KernelWeb`: proíbe módulos, núcleo antigo, hosts, `KernelInfra`, EF Core, Npgsql, RabbitMQ e OpenTelemetry;
  - MOD-07: Domain e Application (núcleo e módulos) e Contratos também não podem usar `KernelWeb`;
  - texto da descrição do MOD-07 atualizado para "Domínio, aplicação, endpoint ou contrato usa a infraestrutura comum, ou domínio, aplicação ou contrato usa a web comum".
- [X] T029 [US2] Prova de detecção:
  - em `ex/Violacoes/`, uma `Application` do `Gama` que usa `ResultadoHttp` (MOD-07) e uma isca em `ex/Violacoes/Iscas.cs`, se necessário para o MOD-05 do kernel web;
  - referência do `ex/` a `skw/`;
  - acrescentar as violações esperadas em `arq/Modulos/DeteccaoRegrasTests.cs` (escrever primeiro, ver falhar, depois implementar a T028);
  - `arq/Modulos/CarregadorArquitetura.cs` já carrega `Bank.SharedKernel*.dll`, conferir.
- [X] T030 [US2] Atualizar `s17/contracts/regras-fronteira.md` para a versão 1.1.0 (tabela com `Bank.SharedKernel.Web` no MOD-05 e no MOD-07) e `s17/contracts/formato-modulo.md` para a 1.1.0:
  - `AddModulo<Nome>Api` opcional na seção "Ponto de registro";
  - linha da API em "Registro nos hosts";
  - referência a `Bank.SharedKernel.Web` para os endpoints (research R8, R10).

### Domínio e aplicação no módulo

- [X] T031 [US2] Mover o domínio para o módulo, com a convenção de mover:
  - `dom/Usuarios/{Usuario,Email,Documento,Cpf,Cnpj,PoliticaSenha,ErrosUsuario,TiposConta}.cs` → `mi/Domain/Usuarios/`;
  - `dom/Sessoes/*.cs` → `mi/Domain/Sessoes/`;
  - remover as pastas vazias `dom/Usuarios/`, `dom/Sessoes/` e `dom/Permissoes/`.
- [X] T032 [US2] Ajustar `mi/Domain/Usuarios/Usuario.cs` (data-model, "Usuario"):
  - remover as propriedades `Carteira` e `LancamentoDeAbertura` e os `using` de carteira, bancos e transferências;
  - `Criar(string nomeCompleto, Email email, Documento documento, string senhaHash, DateTimeOffset agora)`, com o restante das regras igual ("1 a 150 caracteres após o trim", `TipoConta` vindo do documento, id `UsuarioId.Novo(agora)`);
  - atualizar o resumo XML (sem "nasce com a carteira").
- [X] T033 [US2] Criar `mic/ErrosIdentidade.cs`:
  - `UsuarioNaoEncontrado = Erro.NaoEncontrado("usuario-nao-encontrado", <mensagem atual de ErrosUsuario.NaoEncontrado>)`;
  - `Titulos` com os 5 códigos e títulos da tabela de contracts/contrato-publico-identidade.md;
  - `mi/Domain/Usuarios/ErrosUsuario.cs` passa a reutilizar `ErrosIdentidade.UsuarioNaoEncontrado` em `NaoEncontrado`.
  - Criar também `mic/TelemetriaIdentidade.cs` (`NomeMeter = "Bank.Usuarios"`).
- [X] T034 [US2] Criar no contrato, com as assinaturas de contracts/contrato-publico-identidade.md:
  - `mic/PoliticasIdentidade.cs`, `mic/ClaimsIdentidade.cs` (literais `sub`, `email`, `tipo_conta`, `carteira_id`, `sid`) e `mic/ClaimsPrincipalExtensions.cs` (`TentarObterUsuarioId`, lógica igual à de `api/Seguranca/ClaimsPrincipalExtensions.cs`);
  - `mic/IConsultasIdentidade.cs` (+ `TitularIdentidade`, `UsuarioEncontrado`);
  - `mic/ICadastroIdentidade.cs` (+ `NovoUsuario`, `UsuarioPreparado`);
  - `mic/ICarteiraDoTitular.cs`.
- [X] T035 [US2] Mover a Application de Identidade para o módulo:
  - `app/Autenticacao/*.cs` → `mi/Application/Autenticacao/`;
  - `app/Usuarios/ObterTitular.cs` → `mi/Application/Usuarios/`;
  - `app/Observabilidade/MetricasUsuarios.cs` → `mi/Application/Observabilidade/`, com `NomeMeter => TelemetriaIdentidade.NomeMeter` e instrumentos e tags iguais;
  - `app/Abstracoes/{IUsuarioRepositorio,ISessaoRepositorio,IEmissorToken,IHasherSenha}.cs` → `mi/Application/Abstracoes/`. `ISessaoRepositorio.cs` contém `IGeradorCredencial`, `CredencialGerada` e `ILimpezaSessoes`.
  - `IUsuarioRepositorio` perde `AdicionarAsync`, `ResultadoPersistencia` e o `Include` da carteira no comentário de `ObterPorIdAsync`; ganha `void Adicionar(Usuario usuario)`.
- [X] T036 [US2] Casos de uso de sessão no módulo usam a unidade genérica (research R3, R5):
  - `mi/Application/Autenticacao/{Autenticar,RenovarSessao,EncerrarSessao}.cs` injetam `Bank.SharedKernel.Aplicacao.IUnidadeDeTrabalho` no lugar de `IUnidadeDeTrabalhoNucleo`;
  - depois de cada `ConfirmarAsync`, se `!Sucesso`, lançam `InvalidOperationException($"Violação de unicidade inesperada: {restricao}")`;
  - `Autenticar` e `RenovarSessao` injetam `ICarteiraDoTitular` e, depois de obter o usuário, chamam `ObterCarteiraIdAsync`. Se vier `null`, lançam `InvalidOperationException` sem emitir token. Em `RenovarSessao`, isso acontece antes de `ConfirmarAsync`, com `DesfazerAsync` antes do throw.
  - `IEmissorToken.Emitir(Usuario usuario, Guid carteiraId, SessaoId sessaoId)` e `EmissaoSessao.Emitir` passam o `Guid`.
- [X] T037 [US2] Criar `mi/Application/Usuarios/CadastroIdentidade.cs` (`internal sealed`, implementa `ICadastroIdentidade`, research R6):
  - `PrepararAsync`: move de `app/Usuarios/RegistrarUsuario.cs` a validação acumulada (`Validar`), as verificações `ExisteEmailAsync` → `EmailJaCadastrado` e `ExisteDocumentoAsync` → `DocumentoJaCadastrado`, o `GerarHash`, o `Usuario.Criar(..., relogio.GetUtcNow())` e o `repositorio.Adicionar(usuario)`. Devolve `UsuarioPreparado`.
  - `ErroDeDuplicidade(restricao)`: `ux_usuarios_email` → `EmailJaCadastrado`, `ux_usuarios_documento` → `DocumentoJaCadastrado`, outro → `null`.
  - `RegistrarConcluido`: `metricas.RegistrarCadastro(tipo)` e o `LoggerMessage` "Usuário {UsuarioId} cadastrado com conta {TipoConta}" (Information, igual).
- [X] T038 [US2] Reescrever `app/Usuarios/RegistrarUsuario.cs` como orquestrador (contracts/contrato-publico-identidade.md, "Sequência de uso"):
  - injeta `ICadastroIdentidade`, `IUnidadeDeTrabalho` (genérica), `IGeradorNumeroConta`, `ICarteiraRepositorio`, `IOptions<SaldoInicialOptions>`;
  - fluxo: `PrepararAsync` (falha → devolve) → saldo por `TipoConta` → `IniciarAsync` → `ProximoAsync` → `ContaBancaria.Nova(Banco.OneBank, ContaBancaria.AgenciaPadrao, numero, TipoContaBancaria.ContaCorrente)` → `Carteira.Criar(preparado.UsuarioId, conta, saldo, preparado.CriadoEm)` → lançamento `Lancamento.Abertura(carteira.Id, carteira.Saldo, preparado.CriadoEm)` se o saldo for maior que zero → `carteiras.AdicionarNova(carteira, abertura)` → `ConfirmarAsync`;
  - duplicidade: `ErroDeDuplicidade(r) ?? throw new InvalidOperationException(...)`, depois de `DesfazerAsync` se necessário;
  - sucesso: `RegistrarConcluido` e `UsuarioRegistrado` com os mesmos campos;
  - `RegistrarUsuarioComando` e `UsuarioRegistrado` continuam no núcleo antigo, com `TipoConta` do contrato.
- [X] T039 [US2] Em `app/Abstracoes/ICarteiraRepositorio.cs` e `infra/Persistencia/CarteiraRepositorio.cs`, acrescentar `void AdicionarNova(Carteira carteira, Lancamento? abertura)`: adiciona a carteira e, se houver, o lançamento ao `BankDbContext`, sem gravar.
- [X] T040 [US2] Atualizar os testes unitários das unidades divididas, trocando dublês e preservando cada asserção (FR-022 ajustado, research R14):
  - `ut/Domain/UsuarioTests.cs`: as asserções de carteira e saldo inicial vão para `ut/Application/RegistrarUsuarioTests.cs`; as de nome, documento e tipo continuam.
  - `ut/Domain/LancamentoAberturaTests.cs`: a abertura gerada no cadastro passa a ser verificada no orquestrador.
  - `ut/Application/RegistrarUsuarioTests.cs`: dublês de `ICadastroIdentidade` e da unidade genérica; casos de validação, duplicidade prévia, duplicidade na confirmação (e-mail e documento), número gerado só depois das validações, saldo PF/PJ e restrição desconhecida → exceção.
  - Novo `ut/Application/CadastroIdentidadeTests.cs` com a validação acumulada (os casos que hoje estão em `RegistrarUsuarioTests`) e `ErroDeDuplicidade`.
  - `ut/Application/{AutenticarTests,RenovarSessaoTests,EncerrarSessaoTests}.cs` e `ut/Application/{Dubles,DublesSessao}.cs`: dublês da unidade genérica e de `ICarteiraDoTitular`; novos casos "porta devolve null → InvalidOperationException e nenhum token" e "Confirmacao sem sucesso → InvalidOperationException".
  - `ut/Infrastructure/EmissorTokenJwtTests.cs`: `carteira_id` vem do `Guid` recebido.

### Infraestrutura no módulo

- [X] T041 [US2] Criar `mi/Infrastructure/Persistencia/IdentidadeDbContext.cs` (`internal sealed`):
  - `DbSet` de `Usuario`, `Sessao` e `CredencialRenovacao`;
  - `ConfigureConventions` com `IdentificadorConverter` para `UsuarioId`, `SessaoId` e `CredencialRenovacaoId`;
  - `ApplyConfigurationsFromAssembly` restrito ao namespace do módulo;
  - **ainda sem** `HasDefaultSchema` (vem na US4);
  - registro (na T048): `AddContextoDeDados<IdentidadeDbContext>(npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "identidade"))`.
- [X] T042 [US2] Mover `infra/Persistencia/Configuracoes/{UsuarioConfiguracao,SessaoConfiguracao}.cs` para `mi/Infrastructure/Persistencia/Configuracoes/`. Em `UsuarioConfiguracao`:
  - remover o bloco `HasOne(u => u.Carteira)...fk_carteiras_usuarios`, `Navigation(u => u.Carteira)` e `Ignore(u => u.LancamentoDeAbertura)`;
  - manter nomes de tabela, colunas, `ux_usuarios_email`, `ux_usuarios_documento`, `ck_usuarios_tipo_conta`, `fk_sessoes_usuarios` e `fk_credenciais_renovacao_sessoes`.
- [X] T043 [US2] Remover do núcleo antigo, nas configurações em `infra/Persistencia/Configuracoes/`, só o `HasOne<Usuario>()...` de `CartaoConfiguracao`, `CobrancaConfiguracao` (lojista e pagador), `AutorizacaoCartaoConfiguracao`, `RecebivelConfiguracao` e `NotificacaoAuditoriaConfiguracao`, e em `CarteiraConfiguracao` a FK que vinha de `UsuarioConfiguracao`.
  - Tirar de `infra/Persistencia/BankDbContext.cs` os `DbSet` `Usuarios`, `Sessoes` e `CredenciaisRenovacao`, os conversores de `SessaoId` e `CredencialRenovacaoId` e os `using` de Identidade.
  - As migrations vêm nas T052 e T053.
- [X] T044 [US2] Mover para o módulo, cada um usando o `IdentidadeDbContext`:
  - `infra/Persistencia/UsuarioRepositorio.cs` → `mi/Infrastructure/Persistencia/`, sem `Include(u => u.Carteira)`, sem `AdicionarAsync`, com `Adicionar(usuario) => contexto.Usuarios.Add(usuario)`;
  - `infra/Persistencia/SessaoRepositorio.cs` → `mi/Infrastructure/Persistencia/`;
  - `infra/Seguranca/{EmissorTokenJwt,JwtOptions,HasherSenhaIdentity,GeradorCredencialAleatoria}.cs` → `mi/Infrastructure/Seguranca/`. `ClaimsToken` é removido e o emissor passa a usar `ClaimsIdentidade`. O `Jti` continua com `JwtRegisteredClaimNames.Jti`.
  - `infra/Sessoes/LimpezaSessoesHospedado.cs` e as options e o validador da limpeza → `mi/Infrastructure/Sessoes/`.
- [X] T045 [US2] SQL de sessão no módulo (research R12):
  - `git mv` de `infra/Persistencia/Sql/Consultas/BloquearSessao.sql` → `mi/Infrastructure/Persistencia/Sql/Consultas/BloquearSessao.sql`, com o cabeçalho de origem mantido e a linha "Movido para o módulo Identidade (specs/018-modulo-identidade, R12)";
  - criar `ski/Persistencia/LeitorSqlEmbutido.cs` (`public sealed class LeitorSqlEmbutido(Assembly assembly, string prefixo)` com `Ler` e `Disponiveis`, lógica de `infra/Persistencia/SqlEmbutido.cs`);
  - `infra/Persistencia/SqlEmbutido.cs` delega para ele com o prefixo atual;
  - criar `mi/Infrastructure/Persistencia/SqlIdentidade.cs` com o prefixo `Bank.Modulos.Identidade.Infrastructure.Persistencia.Sql.`;
  - `SessaoRepositorio` lê por `SqlIdentidade`.
- [X] T046 [US2] Criar `mi/Infrastructure/Persistencia/ConsultasIdentidade.cs` (`internal sealed`, implementa `IConsultasIdentidade`), com leituras `AsNoTracking`:
  - `ObterTitularAsync`: projeção de `UsuarioConsultas.ObterTitularAsync`;
  - `ObterPorDocumentoAsync`: `Where(u => u.Documento == documento)`, projeção `UsuarioEncontrado(u.Id, u.NomeCompleto, u.Documento, u.TipoConta)`;
  - `NormalizarDocumento(documento, campo)`: mesmo resultado de `Documento.CriarSemTipo(documento, campo)`, devolvendo o valor normalizado (mesmos erros);
  - `OcultarDocumento`: `Documento.Ocultar`.
  - Remover `infra/Persistencia/UsuarioConsultas.cs` e `app/Abstracoes/IUsuarioConsultas.cs`.
- [X] T047 [US2] Criar a porta no núcleo antigo:
  - `infra/Persistencia/CarteiraDoTitular.cs` (`internal sealed`, implementa `ICarteiraDoTitular`): `contexto.Carteiras.AsNoTracking().Where(c => c.UsuarioId == usuarioId).Select(c => (Guid?)c.Id.Valor).SingleOrDefaultAsync(ct)`;
  - registrar em `AddInfrastructure` (só API);
  - teste `it/CarteiraDoTitularTests.cs`: usuário cadastrado → id da carteira; id inexistente → `null`.
- [X] T048 [US2] Preencher `mi/ModuloIdentidade.cs` com a divisão da research R8:
  - **`AddModuloIdentidade`**: `AddBancoCompartilhado`, `AddContextoDeDados<IdentidadeDbContext>(...)` (T041), `SessaoOptions` (bind, validador, `ValidateOnStart`), `TryAddSingleton<MetricasUsuarios>`, `AddMetrics`, `IConsultasIdentidade`, `IUsuarioRepositorio`, `SessaoRepositorio` (+ `ISessaoRepositorio` e `ILimpezaSessoes`).
  - **`AddModuloIdentidadeApi`**:
    - `JwtOptions` (bind `Jwt`, `ValidadorJwtOptions`, `ValidateOnStart`), `IHasherSenha`, `IEmissorToken`, `IGeradorCredencial`, `HashSenhaFicticio`, `Autenticar`, `RenovarSessao`, `EncerrarSessao`, `ObterTitular`, `ICadastroIdentidade`;
    - `AutenticacaoJwt.Adicionar(servicos)` em `mi/Infrastructure/Seguranca/AutenticacaoJwt.cs`: a lógica de `api/Seguranca/AutenticacaoExtensions.cs` (Bearer com `MapInboundClaims = false`, política `PoliticasIdentidade.UsuarioAutenticado` exigindo `ClaimsIdentidade.Sub`, `TipoConta` e `CarteiraId`) e de `api/Seguranca/PoliticasAutorizacao.cs` (`Permissao:*`). Fica na Infrastructure porque usa `JwtOptions` (MOD-04, research R8).
    - `PermissaoRequirementHandler` (e `PermissaoRequirement`) movido de `api/Seguranca/` para `mi/Endpoints/Seguranca/`, com `TiposConta.Converter` interno e sem depender da Infrastructure do módulo.
  - **`AddModuloIdentidadeWorker`**: `LimparSessoes` e a limpeza hospedada, com as options da limpeza.
- [X] T049 [US2] Ajustar os hosts e o núcleo antigo:
  - `api/Program.cs`: remover `.AddAutenticacaoJwt()` e `app.MapUsuariosEndpoints()`; mover `app.MapModulos()` para logo depois de `app.MapAutenticacaoEndpoints()` (research R9).
  - `wrk/Program.cs`: remover `.AddLimpezaSessoesAplicacao()` e `.AddLimpezaSessoes()`.
  - `app/DependencyInjection.cs`: remover os registros de autenticação, sessão, titular, `MetricasUsuarios`, `HashSenhaFicticio` e `AddLimpezaSessoesAplicacao`.
  - `infra/DependencyInjection.cs`: remover JWT, hasher, emissor, gerador de credencial, repositórios de usuário e sessão, `IUsuarioConsultas` e `AddLimpezaSessoes`.
  - `api/Observability/TelemetryExtensions.cs` e `wrk/Observability/TelemetriaWorker.cs`: `AddMeter(TelemetriaIdentidade.NomeMeter)`.
- [X] T050 [US2] Endpoints no módulo, com o mesmo `Grupo`, `WithTags("Autenticação")` / `WithTags("Usuários")`, `WithName`, `WithSummary`, `WithDescription`, `Produces*`, política e os mesmos nomes de tipos de requisição e resposta (ids de esquema do OpenAPI, research R9):
  - `mi/Endpoints/AutenticacaoEndpoints.cs` (`internal`): login, renovar e sair, movidos de `api/Endpoints/AutenticacaoEndpoints.cs` com `LoginRequisicao` e `LoginResposta`;
  - `mi/Endpoints/UsuariosEndpoints.cs` (`internal`): `GET /me` movido de `api/Endpoints/UsuariosEndpoints.cs` com `TitularResposta`;
  - `mi/Endpoints/CookieRenovacao.cs` (`internal`, movido de `api/Seguranca/`);
  - o erro é traduzido por `ResultadoHttp.ParaProblema(resultado, ErrosIdentidade.Titulos)`;
  - `MapModuloIdentidade` chama os dois.
  - `api/Endpoints/AutenticacaoEndpoints.cs` fica só com `/registrar` (`RegistrarRequisicao`, `UsuarioRegistradoResposta`); `api/Endpoints/UsuariosEndpoints.cs` é removido.
- [X] T051 [US2] Remover de `api/Seguranca/` os arquivos movidos (`AutenticacaoExtensions`, `PoliticasAutorizacao`, `PermissaoRequirementHandler`, `ClaimsPrincipalExtensions`, `CookieRenovacao`).
  - Trocar nos endpoints dos hosts `AutenticacaoExtensions.PoliticaUsuarioAutenticado` → `PoliticasIdentidade.UsuarioAutenticado` e `PoliticasAutorizacao.Nome(p)` → `PoliticasIdentidade.Permissao(p)`; o `using` de `TentarObterUsuarioId` vai para o contrato.
  - Ajustar só referências em `ut/Api/PermissaoRequirementHandlerTests.cs` e nos testes de integração que usam `CookieRenovacao`, `ClaimsToken` ou políticas.

### Migrations da extração (o modelo e as migrations andam juntos, research R11)

- [X] T052 [US2] Gerar e editar a migration do núcleo antigo:
  - `dotnet ef migrations add RemoverDependenciasDeIdentidade --project back/src/Bank.Infrastructure --startup-project back/src/Bank.Api --context BankDbContext`;
  - no `Up`, manter só os `DropForeignKey` das 7 FKs (`fk_carteiras_usuarios`, `fk_cartoes_usuarios`, `fk_cobrancas_usuarios_lojista`, `fk_cobrancas_usuarios_pagador`, `fk_autorizacoes_cartao_usuarios`, `fk_recebiveis_usuarios`, `fk_notificacoes_auditoria_usuarios_usuario_destino_id`);
  - **remover** os `DropTable` de `usuarios`, `sessoes` e `credenciais_renovacao` (as tabelas passam a ser do módulo);
  - remover qualquer `DropIndex` de índice que cubra coluna de usuário e, para cada um, acrescentar `HasIndex(...).HasDatabaseName(<nome atual>)` explícito na configuração correspondente;
  - o `Down` recria as 7 FKs com os nomes e `OnDelete` atuais;
  - comentário de cabeçalho com a origem (spec 018, R11).
- [X] T053 [US2] Gerar a linha de base do módulo:
  - `dotnet ef migrations add LinhaDeBase --project back/src/Modulos/Identidade/Bank.Modulos.Identidade --startup-project back/src/Bank.Api --context IdentidadeDbContext --output-dir Infrastructure/Persistencia/Migrations`;
  - esvaziar `Up` e `Down`, com um comentário explicando que as tabelas já existem, criadas pelas migrations do núcleo (R11);
  - manter o `.Designer.cs` e o snapshot.
- [X] T054 [US2] Criar `mi/Infrastructure/Persistencia/MigracoesIdentidadeNaInicializacao.cs` (`IHostedService`):
  - aplica `IdentidadeDbContext.Database.MigrateAsync` quando `Persistencia:AplicarMigracoesNaInicializacao` é verdadeiro, lido por `PersistenciaIdentidadeOptions` próprias;
  - registrar em `AddModuloIdentidadeApi` (roda depois do serviço de migrations do núcleo, porque `AddInfrastructure` é registrado antes de `AddModulos`);
  - garantir que as fábricas de teste de `it/` que aplicam migrations migrem os dois contextos, nessa ordem;
  - rodar `has-pending-model-changes` nos dois contextos, sem nenhuma mudança pendente.

### Testes de integração da US2

- [X] T055 [P] [US2] Teste `it/ClaimsTokenTests.cs`: login e renovação produzem um token com exatamente as chaves `aud`, `carteira_id`, `email`, `exp`, `iat`, `iss`, `jti`, `nbf`, `sid`, `sub` e `tipo_conta`; `carteira_id` é igual ao `carteiraId` do cadastro, `sub` ao `usuarioId`, `tipo_conta` ao tipo cadastrado (FR-007, SC-002).
- [X] T056 [P] [US2] Snapshot versionado do contrato HTTP (FR-008, SC-002), implementado em `it/ContratoHttpIdentidadeTests.cs`:
  - salvar em `it/Contratos/openapi-identidade.main.json` o recorte, extraído do OpenAPI da `main` na T001, dos paths `/api/v1/autenticacao/{registrar,login,renovar,sair}` e `/api/v1/usuarios/me` e dos esquemas `RegistrarRequisicao`, `UsuarioRegistradoResposta`, `LoginRequisicao`, `LoginResposta` e `TitularResposta`;
  - novo caso em `it/OpenApiTests.cs` que extrai o mesmo recorte do documento atual e compara com o arquivo por igualdade semântica de JSON (chaves ordenadas);
  - o arquivo é copiado para a saída do teste (`CopyToOutputDirectory`).
- [X] T057 [US2] Ajustar só referências nos testes de integração. Se algum `IntegrationTest` precisar ler usuários ou sessões, resolve `IdentidadeDbContext` pelo `InternalsVisibleTo`.
  - `it/{LoginTests,RenovacaoTests,RenovacaoConcorrenteTests,SairTests,SessaoTests,LimpezaSessoesTests,UsuariosMeTests,RegistrarTests,AtomicidadeCadastroTests,DadosSensiveisSessaoTests,DadosSensiveisTelemetriaTests}.cs` e `it/{UsuariosDeTeste,SessaoDeTeste,BankApiFactory,BankWorkerFactory}.cs`: `using`, `IdentidadeDbContext` no lugar de `BankDbContext.Usuarios/Sessoes`, interceptor registrado nos dois contextos em `AtomicidadeCadastroTests`.

**Checkpoint (intermediário)**: o módulo está completo, mas o núcleo antigo ainda referencia `Documento`, `ErrosUsuario` e `IUsuarioConsultas`, que viraram internos ou deixaram de existir. A solução **só compila ao fim da US3**. Por isso, a primeira verificação completa é a T064 (análise F1).

---

## Phase 5: User Story 3 - Outros contextos usam só o contrato de Identidade (Priority: P1)

**Goal**: transferência, destinatário, cartão e cobrança usam só `IConsultasIdentidade`. A verificação de fronteira passa com a lista vazia e barra tipos internos.

**Independent Test**:
- build e suíte completa verdes (primeira verificação desde a T031);
- `FronteirasTests` verde com `ExcecoesConhecidas.Todas` vazia;
- `DeteccaoRegrasTests` prova a detecção do MOD-06;
- `DestinatarioTests` e `IdempotenciaTransferenciaTests` verdes.

- [X] T058 [US3] `app/Transferencias/ConsultarDestinatario.cs` (research R7):
  - injeta `IConsultasIdentidade` e `ICarteiraConsultas`;
  - `NormalizarDocumento(documento, Campo)` no lugar de `Documento.CriarSemTipo`;
  - `ObterPorDocumentoAsync`; sem usuário → `nao-encontrado`;
  - autotransferência por `UsuarioId == pagador`;
  - `DestinatarioConsultado(destino.Nome, destino.TipoConta)`;
  - métricas iguais.
- [X] T059 [US3] `app/Transferencias/RealizarTransferencia.cs`, sem mudar a ordem das verificações (idempotência → destinatário → autotransferência → limite):
  - `NormalizarDocumento(comando.DocumentoDestino, CampoDocumento)`;
  - `ObterPorDocumentoAsync` + `carteiras.ObterDoUsuarioAsync(destino.UsuarioId)`; usuário sem carteira → `DestinatarioNaoEncontrado`;
  - autotransferência comparando as carteiras;
  - `ObterTitularAsync` do contrato e `OcultarDocumento` nos 2 pontos;
  - `ErrosUsuario.NaoEncontrado` → `ErrosIdentidade.UsuarioNaoEncontrado`.
- [X] T060 [P] [US3] `app/Transferencias/ConsultarTransferencia.cs` e `app/Transferencias/ObterExtrato.cs`: injetar `IConsultasIdentidade` e usar `OcultarDocumento` no lugar de `Documento.Ocultar`; em `ObterExtrato`, também `ErrosUsuario.NaoEncontrado` → `ErrosIdentidade.UsuarioNaoEncontrado`.
- [X] T061 [P] [US3] `app/Cartoes/SolicitarCartao.cs` e `app/Cobrancas/PagarCobranca.cs`: `IUsuarioConsultas` → `IConsultasIdentidade` (`ObterTitularAsync`, `TitularIdentidade`); em `SolicitarCartao`, também `ErrosUsuario.NaoEncontrado` → `ErrosIdentidade.UsuarioNaoEncontrado`.
- [X] T062 [P] [US3] `app/Cobrancas/EmitirCobranca.cs`, `app/Faturas/PagarFatura.cs` e `app/Transferencias/ConsultarLimites.cs`: `ErrosUsuario.NaoEncontrado` → `ErrosIdentidade.UsuarioNaoEncontrado`.
- [X] T063 [US3] Ajustar os dublês e testes dos casos de uso acima, trocando o dublê de `IUsuarioConsultas` por um de `IConsultasIdentidade` (que delega a normalização e a máscara para a implementação real via `InternalsVisibleTo`) e mantendo as asserções:
  - `ut/Application/{ConsultarDestinatarioTests,RealizarTransferenciaTests,ConsultarTransferenciaTests,ObterExtratoTests,SolicitarCartaoTests,PagarCobrancaTests,CobrancasTests,PagarFaturaTests,ConsultarLimitesTests}.cs`;
  - `ut/Application/{DublesTransferencia,DublesCartoes}.cs`.
- [X] T064 [US3] **Primeira verificação completa da extração** (US2 + US3):
  - `dotnet build back/Bank.slnx -warnaserror` e `dotnet test --solution back/Bank.slnx`;
  - contagem ≥ T001, sem asserção alterada fora da T040 e da T063;
  - os testes de serialização de eventos existentes verdes provam o FR-021 (`UsuarioId` só mudou de namespace);
  - subir a API e conferir o OpenAPI normalizado contra `openapi-main.json` (quickstart passo 3), o diff deve ser vazio;
  - subir o Worker e ver o log da limpeza de sessões.
- [X] T065 [US3] Fronteiras:
  - `FronteirasTests` verde com a lista vazia;
  - `rg "Bank\.Modulos\.Identidade\.(Domain|Application|Infrastructure|Endpoints)" back/src` sem resultado fora de `mi/`;
  - a detecção do MOD-06 é provada por `DeteccaoRegrasTests` (exemplos da 017); registrar no PR a saída desses testes.
- [X] T066 [US3] `arq/IdentificadoresTipadosTests.cs`: incluir os assemblies `Bank.Modulos.*` (`CarregadorArquitetura.AssembliesDeModulos()`) na busca de identificadores e de entidades, para que `UsuarioId`, `SessaoId` e `CredencialRenovacaoId` sejam verificados (research R14). `arq/SqlEmbutidoTests.cs` passa a verificar também os `.sql` do assembly do módulo.

**Checkpoint**: nenhum contexto usa interno de Identidade, fronteiras verificadas sem exceção, build e suíte verdes.

---

## Phase 6: User Story 4 - Dados de Identidade num schema próprio (Priority: P2)

**Goal**: usuários, sessões e credenciais no schema `identidade`, com histórico próprio. As FKs vindas do núcleo antigo foram removidas (T052) e nenhum SQL atravessa schemas.

**Independent Test**: as migrations rodam num banco vazio e num banco populado na versão da `main`. Todas as linhas continuam lá, as tabelas estão em `identidade` e nenhuma FK atravessa schemas.

### Testes da US4 (escritos antes, falham primeiro)

- [X] T067 [P] [US4] `it/MigracaoIdentidadeTests.cs`, no padrão de `it/DadosBancariosMigracaoTests.cs`:
  - **Banco populado**: migrar o `BankDbContext` até `20261127150739_AdicionarSessoes`, inserir usuários PF/PJ, carteiras, sessão com credencial, cartão, cobrança paga (lojista e pagador), autorização, recebível e notificação de auditoria por SQL de teste; depois migrar os dois contextos até o fim (núcleo e Identidade, nessa ordem).
    Conferir:
    - as contagens são iguais antes e depois;
    - `usuarios`, `sessoes` e `credenciais_renovacao` estão em `identidade` (`information_schema.tables`);
    - nenhuma FK atravessa schemas (consulta do quickstart);
    - os 7 índices das colunas de usuário continuam;
    - `fk_sessoes_usuarios` existe em `identidade`;
    - `identidade."__EFMigrationsHistory"` tem `LinhaDeBase` e `MoverParaSchemaIdentidade`.
  - **Banco vazio**: migrar os dois contextos e conferir as mesmas estruturas.
  - **`Down`**: voltar Identidade até `LinhaDeBase` (tabelas de volta em `public`) e o núcleo até `AdicionarSessoes` (FKs de volta).
- [X] T068 [P] [US4] `it/AberturaNaInicializacaoTests.cs`: só referências. Conferir que a abertura criada para uma carteira legada usa `criado_em` igual ao `criado_em` do usuário (asserção existente, se houver; senão, acrescentar).

### Implementação da US4

- [X] T069 [US4] `mi/Infrastructure/Persistencia/IdentidadeDbContext.cs`: `modelBuilder.HasDefaultSchema("identidade")`.
- [X] T070 [US4] Gerar a migration de movimentação:
  - `dotnet ef migrations add MoverParaSchemaIdentidade --project back/src/Modulos/Identidade/Bank.Modulos.Identidade --startup-project back/src/Bank.Api --context IdentidadeDbContext --output-dir Infrastructure/Persistencia/Migrations`;
  - conferir que o EF gerou só `EnsureSchema("identidade")` e `RenameTable(..., newSchema: "identidade")` para as 3 tabelas, e nenhum `DropTable`, `CreateTable` ou recriação de índice ou FK;
  - o `Down` devolve as tabelas para `public`;
  - comentário de cabeçalho com a origem (spec 018, R11).
- [X] T071 [US4] Atualizar `mi/Infrastructure/Persistencia/Sql/Consultas/BloquearSessao.sql`: `identidade.sessoes` e `identidade.credenciais_renovacao` (FR-019).
- [X] T072 [US4] Lançamentos de abertura sem join (research R12):
  - substituir `infra/Persistencia/Sql/Consultas/CriarLancamentosDeAbertura.sql` por `CarteirasSemAbertura.sql` (devolve `carteira_id`, `usuario_id` e `valor` = saldo − soma dos lançamentos, só quando `> 0` e sem abertura) e `InserirLancamentoDeAbertura.sql` (`INSERT ... VALUES (uuidv7(), @carteira_id, 'Abertura', 'Entrada', @valor, NULL, 'Saldo inicial de demonstração', @criado_em) ON CONFLICT DO NOTHING`), com os cabeçalhos de origem;
  - `infra/Persistencia/LancamentosDeAberturaNaInicializacao.cs` resolve `IConsultasIdentidade` no escopo e, para cada carteira, usa `ObterTitularAsync(usuario).CriadoEm`;
  - carteira sem titular é ignorada com log `Warning` (sem dados sensíveis).
- [X] T073 [US4] Rodar `has-pending-model-changes` para `BankDbContext` e `IdentidadeDbContext` (quickstart passo 2), sem nenhuma mudança pendente. Ajustar `it/{CodigoCobrancaMigracaoTests,DadosBancariosMigracaoTests,ScriptsDadosBancariosTests,ConsumoIdempotenteTests}.cs` só no que for referência ao schema (`identidade.usuarios` depois da migration final).
- [X] T074 [US4] Verificar FR-019:
  - `rg -i "usuarios|sessoes|credenciais_renovacao" back/src --glob "*.sql"` só em `mi/`;
  - nenhum `.sql` do núcleo antigo cita `identidade.`.
- [X] T075 [US4] Rodar a suíte completa: T067 e T068 verdes e contagem final anotada.

**Checkpoint**: Identidade é dona dos próprios dados.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T076 [P] `docs/desenvolvimento.md`, seção "Módulos e fronteiras":
  - Identidade como primeiro módulo;
  - `AddModulo<Nome>Api`;
  - `Bank.SharedKernel.Web` e títulos por contexto;
  - unidade de trabalho genérica e `AddContextoDeDados`;
  - como gerar migrations do módulo (comando da T053);
  - a ordem das migrations.
  - Manter a alteração pendente das chaves no Windows, que já está no working tree.
- [X] T077 [P] Atualizar a seção Status de `specs/018-modulo-identidade/spec.md` para `Implemented` e conferir que `plan.md`, `research.md` e `contracts/` refletem o que foi feito (constituição I, documentação viva).
- [ ] T078 Roteiro do [quickstart.md](quickstart.md) com o Compose:
  - banco populado da `main`, depois a branch sobre o mesmo volume, com as consultas SQL;
  - `npm --prefix src/frontend run api:tipos` com diff só na posição de `/api/v1/usuarios/me`;
  - token comparado com a T001;
  - `npm --prefix src/frontend run e2e` verde;
  - registrar os resultados no PR.
- [X] T079 Comentar na issue #67 a migração deste módulo (FR-020, SC-007): schema `identidade`; tabelas movidas (`usuarios`, `sessoes`, `credenciais_renovacao`); linha de base vazia e a migration de movimentação do módulo; as 7 FKs removidas pela migration do núcleo; o que ficou no `BankDbContext`.
- [X] T080 Ao abrir o PR, marcar `[x]` na issue #62 só os itens efetivamente feitos (tarefas e critérios de aceite).

---

## Dependencies & Execution Order

### Phase Dependencies

```text
Setup (T001–T005)
  └─► Foundational (T006–T011)                    verde
        └─► US1 (T012–T022)                        verde — transação genérica
              └─► US2 (T023–T057)                  intermediária: não compila sozinha
                    └─► US3 (T058–T066)            verde — primeira verificação da extração (T064)
                          └─► US4 (T067–T075)      verde — schema identidade
                                └─► Polish (T076–T080)
```

- As 4 histórias entram no mesmo PR (spec, US4). A ordem é sequencial porque cada uma muda arquivos e o modelo que a próxima usa.
- US2 e US3 formam um único bloco de compilação (análise F1): a US2 torna internos `Documento` e `ErrosUsuario` e remove `IUsuarioConsultas`, que o núcleo antigo só deixa de usar na US3.
- As migrations que removem as FKs e registram a linha de base entram na US2, junto com a mudança de modelo (análise F2). Desde o EF 9, `MigrateAsync` falha com modelo pendente.
- Dentro da US2, o bloco do kernel web (T023–T030) é independente do bloco de domínio (T031–T040) até a T050.

### Within Each User Story

- Os testes marcados como "escritos antes" falham antes da implementação.
- Mover → ajustar → registrar → endpoints → testes de integração.
- Um commit por bloco coerente (Conventional Commits). Sugestão:
  1. `feat(kernel): unidade de trabalho compartilhada`
  2. `feat(kernel): tradução de resultado para ProblemDetails`
  3. `refactor(identidade): contrato e registro do módulo`
  4. `refactor(identidade): módulo Identidade e consumidores pelo contrato` (US2 + US3 num commit, ou em vários commits com o build verde só no último)
  5. `feat(identidade): schema próprio`
  6. `docs(modulos): ...`

### Parallel Opportunities

- Setup: T002, T003 e T004.
- US1: T012, T013 e T014 (testes) e T015 em paralelo; depois T016 → T017 → T018 → T019; T020 e T021 em sequência.
- US2: T023, T024 e T025 em paralelo; o bloco do kernel web (T026–T030) pode correr junto do bloco de domínio (T031–T034); T055 e T056 em paralelo.
- US3: T060, T061 e T062 em paralelo depois de T058 e T059 (arquivos distintos).
- US4: T067 e T068 em paralelo.
- Polish: T076 e T077.

---

## Parallel Example: User Story 1

```text
Task: "T012 it/UnidadeDeTrabalhoCompartilhadaTests.cs — dois contextos, commit conjunto e rollback"
Task: "T013 ut/SharedKernel/ConfirmacaoTests.cs"
Task: "T014 ut/Infrastructure/UnidadeDeTrabalhoNucleoTests.cs — tradução das restrições"
Task: "T015 sk/Aplicacao/UnidadeDeTrabalho.cs — IUnidadeDeTrabalho e Confirmacao"
```

## Parallel Example: User Story 2

```text
Task: "T023 ut/SharedKernel/TitulosProblemaTests.cs"
Task: "T024 ut/ErrorHandling/ResultadoHttpTests.cs"
Task: "T025 sk/Aplicacao/TitulosProblema.cs"
# no fim da US2, em paralelo:
Task: "T055 it/ClaimsTokenTests.cs"
Task: "T056 it/OpenApiTests.cs + it/Contratos/openapi-identidade.main.json"
```

---

## Implementation Strategy

### MVP First (User Story 1)

1. Setup e fundação (T001–T011): contrato com os tipos de valor e o módulo registrado.
2. US1 (T012–T022): a unidade genérica substitui a transação do núcleo antigo, com a suíte verde.
3. **Parar e validar**: os casos de uso do núcleo antigo se comportam igual sobre a transação compartilhada. Este é o incremento de menor risco e o pré-requisito de todos os outros.

### Incremental Delivery

1. US2 + US3: Identidade no módulo e consumidores pelo contrato. Verificação na T064: OpenAPI, claims e fronteiras.
2. US4: schema próprio, migrations testadas em banco vazio e populado.
3. Polish: documentação, quickstart com o Compose, #67 e #62.

Os checkpoints verdes (fundação, US1, US3, US4) são os pontos seguros para retomar o trabalho.

---

## Notes

- A lista `ExcecoesConhecidas` nunca recebe entradas. Se uma regra falhar no meio do caminho, o código é corrigido.
- A categoria do logger muda junto com o namespace (research R13). Métricas, mensagens e EventIds não.
- Nenhum `.sql` como string em C#. O SQL do módulo só toca `identidade`.
- O frontend não muda. A regeneração de `schema.d.ts` só confirma o contrato.
