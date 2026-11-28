# Research: Módulo Identidade

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md) · **Data**: 2026-11-28

Cada decisão traz o que foi escolhido, o porquê e o que foi descartado. Os nomes de tipos e
arquivos são os do plano; o contrato completo está em [contracts/](contracts/).

## R1 — Unidade de trabalho genérica no Shared Kernel

**Decisão**: `Bank.SharedKernel` ganha, no namespace `Bank.SharedKernel.Aplicacao`:

- `IUnidadeDeTrabalho` com `IniciarAsync`, `ConfirmarAsync` e `DesfazerAsync`;
- `Confirmacao`, o resultado de `ConfirmarAsync`: sucesso ou duplicidade, com o **nome da
  restrição única violada** (`Confirmacao.Ok` / `Confirmacao.Duplicidade(restricao)`).

O kernel não sabe o que cada restrição significa. Quem interpreta é o contexto dono da
restrição: o núcleo antigo (R3) ou Identidade (R6).

**Racional**: a spec 017 (research R2) adiou a unidade genérica porque `ResultadoGravacao`
enumera duplicidades de cartão e cobrança. Devolver o nome da restrição remove a regra de
contexto do kernel (FR-002) sem perder a distinção: os nomes já são constantes estáveis nas
configurações do EF (`CartaoConfiguracao.IndiceUsuario` etc.). A constituição cita
"unidade de trabalho" entre as abstrações técnicas do Shared Kernel (Princípio VIII).

**Alternativas rejeitadas**:
- `Duplicidade(codigo)` com classificadores registrados por contexto: mais uma abstração para
  um mapeamento de poucas linhas.
- Enum genérico (`Duplicidade`, `Concorrencia`...): perde qual restrição falhou, e os casos de
  uso precisam saber (FR-002).

## R2 — Conexão compartilhada e contextos participantes

**Decisão**: `Bank.SharedKernel.Infrastructure` implementa a unidade genérica:

- `AddBancoCompartilhado(configuracao)` registra uma vez (`TryAdd`) um `NpgsqlDataSource`
  singleton (connection string `ConnectionStrings:Bank`), uma `NpgsqlConnection` por escopo e a
  `UnidadeDeTrabalhoCompartilhada` (scoped).
- `AddContextoDeDados<TContexto>(configurar)` registra o `DbContext` com `UseNpgsql(conexao do
  escopo)` e o inscreve como participante da unidade.
- `IniciarAsync` abre a conexão, inicia uma transação `ReadCommitted` e chama
  `Database.UseTransaction` em cada participante. `ConfirmarAsync` executa `SaveChangesAsync` em
  cada participante, na ordem de registro, e faz o commit. Numa violação de unicidade
  (`PostgresException` `23505`), desfaz tudo, limpa os `ChangeTracker` e devolve
  `Duplicidade(ConstraintName)`. `DesfazerAsync` desfaz e limpa. As regras de estado de hoje
  continuam (transação dupla e confirmação sem transação lançam `InvalidOperationException`).

O núcleo antigo (`BankDbContext`) e Identidade (`IdentidadeDbContext`) passam a usar
`AddContextoDeDados`. A `UnidadeDeTransferencia` continua abrindo a própria transação no
`BankDbContext`; como a conexão é a do escopo, nada muda para ela.

**Racional**: uma transação só abrange dois `DbContext` se eles compartilharem a mesma conexão
física (`UseTransaction` exige isso). Uma conexão por escopo de DI é o equivalente à conexão
única que o EF já abria por requisição. Com o `NpgsqlDataSource`, o pool continua o mesmo.

**Alternativas rejeitadas**:
- `TransactionScope` ou transação distribuída: o Npgsql promove para 2PC, o que não se justifica
  num único banco.
- Um único `DbContext` com os mapeamentos dos dois contextos: viola o MOD-02 e o MOD-03, e o
  Princípio VIII (dados do módulo com mapeamento próprio).

## R3 — A unidade de trabalho do núcleo antigo vira adaptador

**Decisão**: a interface do núcleo antigo passa a se chamar `IUnidadeDeTrabalhoNucleo` (em
`Bank.Application.Abstracoes`), com o mesmo `ResultadoGravacao`. A implementação `UnidadeDeTrabalho`
da Infrastructure deixa de abrir transação: ela delega para a `IUnidadeDeTrabalho` genérica e
traduz `Duplicidade(restricao)` para `ResultadoGravacao` com as mesmas constantes de hoje. Uma
restrição desconhecida continua terminando em 500 (detalhe abaixo).

Os 10 casos de uso que a injetam (e os `cref` que a citam) só trocam o nome do tipo. Os casos de uso de sessão vão para
Identidade e usam a genérica diretamente.

**Racional**: FR-003 pede o mesmo comportamento e a mesma ordem de bloqueios. Mantendo o switch
de cada caso de uso, a única mudança é a origem da transação. As constantes de restrição
continuam na Infrastructure, onde já estão. O nome novo evita ambiguidade de compilação com a
genérica nos arquivos que importam `Bank.SharedKernel.Aplicacao` (paginação e entradas).

**Alternativas rejeitadas**:
- Cada caso de uso chamar a genérica e comparar nomes de restrição: põe nomes de índice do banco
  na Application e mexe na lógica de 11 casos de uso.
- Manter o nome `IUnidadeDeTrabalho` no núcleo: ambiguidade com a genérica.

**Detalhe da exceção desconhecida**: hoje a `DbUpdateException` com restrição desconhecida
escapa do `ConfirmarAsync` sem rollback explícito (o `Dispose` desfaz). A genérica faz o mesmo:
só trata `23505`; o resto escapa, e o `DisposeAsync` da unidade descarta a transação. Para
`23505` com restrição que o contexto não reconhece, o adaptador do núcleo lança
`InvalidOperationException` com o nome da restrição na mensagem. Os casos de uso de sessão de
Identidade, que hoje ignoram o retorno de `ConfirmarAsync` (nenhuma duplicidade deles é
esperada), passam a lançar a mesma exceção quando `Confirmacao.Sucesso` for falso. Sem isso,
uma duplicidade que hoje escapa como exceção viraria um sucesso silencioso. O resultado HTTP
(500 pelo handler global) é o mesmo.

## R4 — Contrato público de Identidade

**Decisão**: projeto `Bank.Modulos.Identidade.Contratos`, namespace
`Bank.Modulos.Identidade.Contratos`, só BCL e `Bank.SharedKernel`:

| Tipo | Origem hoje | Para quê |
| --- | --- | --- |
| `UsuarioId` | `Bank.Domain.Usuarios` | referência por identificador em todo o núcleo antigo |
| `TipoConta` (enum) | `Bank.Domain.Usuarios` | carteira, métricas, destinatário |
| `Permissao`, `PermissoesPorPerfil` | `Bank.Domain.Permissoes` | matriz por perfil (FR-011) |
| `PoliticasIdentidade` | `AutenticacaoExtensions`, `PoliticasAutorizacao` (Api) | nomes das políticas usados nos endpoints dos hosts |
| `ClaimsIdentidade`, `ClaimsPrincipalExtensions.TentarObterUsuarioId` | `ClaimsToken` (Infrastructure), Api | leitura do titular nos endpoints dos hosts |
| `IConsultasIdentidade` + `TitularIdentidade`, `UsuarioEncontrado` | `IUsuarioConsultas`, `DadosTitular`, `Destinatario` | titular, usuário por documento, normalizar e ocultar documento |
| `ICadastroIdentidade` + `NovoUsuario`, `UsuarioPreparado` | `RegistrarUsuario`, `IUsuarioRepositorio` | cadastro orquestrado pelo núcleo antigo (R6) |
| `ICarteiraDoTitular` (porta) | `Usuario.Carteira` | identificador da carteira para o token (R5) |
| `ErrosIdentidade` | `ErrosUsuario.NaoEncontrado` e títulos da Api | `UsuarioNaoEncontrado` e os títulos dos códigos de Identidade (R10) |
| `TelemetriaIdentidade.NomeMeter` | `MetricasUsuarios.NomeMeter` | `AddMeter` nos hosts |

`TiposConta.Converter`, `Documento`, `Email`, `Cpf`, `Cnpj`, `PoliticaSenha`, `Usuario`, `Sessao`
e tudo o mais ficam internos ao módulo.

**Racional**:
- FR-011 lista o que o contrato expõe.
- O núcleo antigo usa `Documento.CriarSemTipo` (consultar destinatário e realizar
  transferência) e `Documento.Ocultar` (comprovante e extrato). Por isso, normalizar e ocultar
  entram como métodos de `IConsultasIdentidade`, e o value object continua interno.
- `UsuarioId` e `TipoConta` estão em cerca de 75 arquivos do núcleo antigo e dos hosts: mudam
  só o `using`.
- `ClaimsPrincipal` e `System.Security.Claims` são BCL, então podem ficar no contrato (regra de
  `.Contratos` do MOD-04).

**Alternativas rejeitadas**:
- Expor `Documento` no contrato: o contrato carregaria regra de validação de CPF e CNPJ, que é
  domínio de Identidade.
- Um contrato único (`IIdentidadeModulo`) com tudo: mistura consulta, comando e porta; três
  interfaces pequenas deixam claro quem implementa cada uma (a porta é implementada fora).

## R5 — Porta da carteira para o token

**Decisão**: `ICarteiraDoTitular.ObterCarteiraIdAsync(UsuarioId, CancellationToken) → Task<Guid?>`,
declarada no contrato de Identidade e implementada pelo núcleo antigo
(`Bank.Infrastructure.Persistencia.CarteiraDoTitular`, consulta `carteiras.usuario_id`, sem
rastreamento). Ela é registrada em `AddInfrastructure`, só na API. `Autenticar` e `RenovarSessao`
chamam a porta depois de validar o usuário e passam o `Guid` ao emissor do token. Se a porta
devolver `null`, lançam `InvalidOperationException` (500), sem emitir token.

**Racional**:
- FR-007 pede que Identidade não conheça a carteira e que a claim `carteira_id` continue igual.
- O MOD-06 permite que o núcleo antigo implemente um contrato de módulo.
- `Guid` em vez de `CarteiraId`: o tipo da carteira é do núcleo antigo, e Identidade não pode
  depender dele (MOD-03). Na fronteira, o identificador viaja como `Guid` (constituição,
  identificadores tipados).
- Hoje, uma carteira ausente gera `NullReferenceException` no emissor. Lançar uma exceção
  explícita mantém o 500, como pede o caso de borda da spec.

**Alternativas rejeitadas**:
- Tirar `carteira_id` do token: muda as claims (FR-007, SC-002).
- O host montar as claims: o host não emite token, e a emissão é de Identidade.

## R6 — Cadastro orquestrado pelo núcleo antigo

**Decisão**: `RegistrarUsuario` continua em `Bank.Application.Usuarios` e passa a orquestrar,
nesta ordem:

1. `ICadastroIdentidade.PrepararAsync(NovoUsuario)`: valida todos os campos, acumulando os erros
   como hoje; verifica e-mail e depois documento; gera o hash da senha; cria o `Usuario` e o
   adiciona ao `IdentidadeDbContext` sem gravar. Devolve `UsuarioPreparado` (id, nome, e-mail,
   documento, tipo de conta, `CriadoEm`) ou a falha.
2. Saldo inicial pelo tipo de conta (`SaldoInicialOptions`, no núcleo antigo).
3. `IUnidadeDeTrabalho.IniciarAsync` (genérica).
4. Número da conta, `Carteira.Criar(preparado.UsuarioId, conta, saldo, preparado.CriadoEm)` e
   o lançamento de abertura (se o saldo for maior que zero), adicionados pelo novo
   `ICarteiraRepositorio.AdicionarNova`.
5. `ConfirmarAsync`. Se houver `Duplicidade`, `ICadastroIdentidade.ErroDeDuplicidade(restricao)`
   devolve `EmailJaCadastrado`/`DocumentoJaCadastrado`, ou `null` se a restrição não for de
   Identidade, caso em que se lança `InvalidOperationException`, como hoje.
6. `ICadastroIdentidade.RegistrarConcluido(preparado)`: métrica `bank.usuarios.cadastros` e o log
   "Usuário {UsuarioId} cadastrado com conta {TipoConta}".

O `Usuario` perde `Carteira`, `LancamentoDeAbertura` e os parâmetros `conta` e `saldoInicial` de
`Criar`. `UsuarioRegistrado` (resposta) continua igual: a carteira vem do passo 4.

**Racional**:
- Clarificação 3 da spec (núcleo antigo orquestra, síncrono, mesma transação) e FR-010
  (validações, depois duplicidade, depois número da conta).
- O usuário e a carteira nascem com o mesmo instante, como hoje (`agora` único).
- A métrica e o log continuam no meter e no texto de Identidade, porque o contador é de
  Identidade.

**Alternativas rejeitadas**:
- Evento `usuario.registrado`: rejeitado na clarificação, pois quebra a atomicidade (Princípio IV).
- Identidade orquestrar com uma porta "criar carteira": inverte a decisão registrada na #58.

## R7 — Destinatário de transferência

**Decisão**: `ConsultarDestinatario` e `RealizarTransferencia` passam a:

- normalizar o documento com `IConsultasIdentidade.NormalizarDocumento(documento, campo)`, que
  devolve o mesmo `Resultado<string>` de `Documento.CriarSemTipo`;
- buscar o usuário com `ObterPorDocumentoAsync` (`UsuarioEncontrado`: id, nome, documento, tipo
  de conta);
- buscar a carteira do destinatário com `ICarteiraConsultas.ObterDoUsuarioAsync` (já existe e já é
  usado para o pagador).

`Destinatario` sai de `IUsuarioConsultas`. Quando precisar de nome e carteira juntos,
`RealizarTransferencia` monta o par localmente. A ordem das verificações (idempotência,
destinatário inexistente, autotransferência, limite) não muda.

`ConsultarTransferencia`, `ObterExtrato` e `RealizarTransferencia` trocam `Documento.Ocultar` por
`IConsultasIdentidade.OcultarDocumento`.

**Racional**: FR-013. Sem join entre schemas (FR-019), o par usuário + carteira passa a ser
montado em duas leituras.

**Detalhe**: destinatário com usuário e sem carteira não acontece pelos fluxos de hoje (cadastro
atômico). Se acontecer, é tratado como "destinatário não encontrado", que é o que o join interno
de hoje faria.

**Achado na implementação**: o destinatário não era o único join com `usuarios`. Outras quatro
consultas do núcleo antigo também juntavam a tabela:

- `CarteiraConsultas`: nome e tipo do titular;
- `CobrancaConsultas`: nome e documento do lojista;
- `ExtratoConsultas`: contrapartes;
- `TransferenciaRepositorio`: pagador e recebedor do comprovante.

Mudanças:

- O contrato ganhou `IConsultasIdentidade.ObterTitularesAsync(ids)`: uma leitura para vários
  usuários, sem N+1 no extrato e nas listas de cobrança.
- As quatro consultas leem os próprios dados e completam com o contrato, mantendo a semântica do
  join interno: sem titular, sem linha.
- `TitularIdentidade.TamanhoMaximoNome` (150) passa para o contrato. Os mapeamentos de cartão
  (`nome_impresso`, `estabelecimento`) usavam `Usuario.TamanhoMaximoNome`.

**Notificações**: a chave estrangeira `notificacoes_auditoria → usuarios` garantia que o
destinatário existisse. Um evento com destinatário inexistente falhava, era reprocessado e ia para
a DLQ. Sem a chave, `NotificarTransferenciaConcluida` e `NotificarCobrancaPaga` conferem os
destinatários por `ObterTitularesAsync` e lançam a mesma exceção, com o mesmo efeito: nova tentativa
e DLQ. Por isso o Worker também usa `IConsultasIdentidade`, que fica no registro comum do módulo.

## R8 — Registro do módulo: `AddModuloIdentidadeApi`

**Decisão**: o formato de módulo (spec 017, `contracts/formato-modulo.md`) passa para a versão
1.1.0, com um método opcional simétrico ao do Worker:

```csharp
public static IServiceCollection AddModulo<Nome>Api(this IServiceCollection servicos, IConfiguration configuracao);
```

Cada host chama:

- API: `servicos.AddModuloIdentidade(configuracao).AddModuloIdentidadeApi(configuracao)`.
- Worker: `servicos.AddModuloIdentidade(configuracao).AddModuloIdentidadeWorker(configuracao)`.

Divisão dos registros:

| Método | Registra |
| --- | --- |
| `AddModuloIdentidade` | banco compartilhado e `IdentidadeDbContext`, `SessaoOptions`, `MetricasUsuarios`, `IConsultasIdentidade`, `TimeProvider` |
| `AddModuloIdentidadeApi` | `JwtOptions` (`ValidateOnStart`), hasher, gerador de credencial, emissor JWT, `HashSenhaFicticio`, casos de uso de autenticação e titular, `ICadastroIdentidade`, autenticação JWT Bearer e políticas (`UsuarioAutenticado`, `Permissao:*`) e o serviço que aplica as migrations do módulo |
| `AddModuloIdentidadeWorker` | `LimparSessoes`, `LimpezaSessoesOptions` e `LimpezaSessoesHospedado` |

A configuração do JWT Bearer e das políticas usa `JwtOptions`, então fica em
`Infrastructure/Seguranca/AutenticacaoJwt.cs` do módulo, chamada por `ModuloIdentidade`. Em
`Endpoints/Seguranca/` fica só o `PermissaoRequirementHandler`, que lê claims e a matriz
(MOD-04: Endpoints não depende da Infrastructure do módulo).

O host da API deixa de chamar `AddAutenticacaoJwt()` (a pasta `Seguranca` fica só com o cookie
do cadastro, se ainda for preciso). O Worker deixa de chamar `AddLimpezaSessoesAplicacao()` e
`AddLimpezaSessoes()`.

**Racional**: o Worker não tem `Jwt:ChaveAssinatura` (veja `docker-compose.yml`), e hoje
`JwtOptions` falha na partida se faltar a chave (`ValidateOnStart`). Por isso, o JWT não pode
estar no registro comum. Um método opcional por host mantém o "uma linha por host" e não muda
nada para módulos que não precisam dele.

**Alternativas rejeitadas**:
- Validar `JwtOptions` só quando for resolvido: a API deixaria de falhar na partida sem a chave
  (comportamento documentado em `docs/desenvolvimento.md`).
- O Worker chamar só `AddModulo<Nome>Worker`: quebra a regra do formato de que o registro comum
  vale para os dois hosts.

## R9 — Endpoints: o que vai para o módulo e o que fica no host

**Decisão**:

- `MapModuloIdentidade` mapeia `POST /api/v1/autenticacao/login`, `/renovar` e `/sair` e
  `GET /api/v1/usuarios/me`, com os mesmos nomes, resumos, descrições, tags, metadados `Produces*`,
  política e os mesmos tipos de requisição e resposta (`LoginRequisicao`, `LoginResposta`,
  `TitularResposta`). O cookie `bank_renovacao` (`CookieRenovacao`) vai junto.
- `POST /api/v1/autenticacao/registrar` fica no host (`Bank.Api/Endpoints/AutenticacaoEndpoints.cs`,
  só com o cadastro), porque o caso de uso é do núcleo antigo (R6).
- No `Program.cs`, `MapModulos()` passa a ser chamado logo depois de `MapAutenticacaoEndpoints()`.

**Comparação do OpenAPI (SC-002)**: compara o documento normalizado, com as chaves ordenadas e o
array `tags` da raiz ordenado por nome, contra o da `main` (ver [quickstart.md](quickstart.md)).
A única diferença aceita no `schema.d.ts` regenerado é a posição do bloco `/api/v1/usuarios/me`,
que passa a vir antes de `/api/v1/carteiras/minha`. O conteúdo do bloco não muda.

**Racional**:
- Os ids de esquema do OpenAPI do .NET vêm do nome curto do tipo, por isso os registros de
  resposta mantêm os nomes.
- O formato só tem um `MapModulo`. Manter a ordem exata exigiria dividir o mapeamento do módulo
  ou o do host sem ganho no contrato.

**Alternativas rejeitadas**:
- Levar o cadastro para o módulo: exigiria uma porta "criar carteira", o contrário da clarificação.
- Manter os endpoints de Identidade no host: o host chamaria casos de uso internos do módulo (MOD-06).

## R10 — Tradução de `Resultado` em ProblemDetails: `Bank.SharedKernel.Web`

**Decisão**: novo projeto `src/SharedKernel/Bank.SharedKernel.Web` (namespace
`Bank.SharedKernel.Web`, `FrameworkReference Microsoft.AspNetCore.App`), que recebe a lógica de
`ResultadoHttpExtensions.ParaProblema`:

- prefixo `urn:bank:problema:`;
- validação com `ValidationProblemDetails` e o título "Dados inválidos";
- mapeamento de `TipoErro` para status;
- `detail`, `extensions` e o título pelo dicionário recebido.

A assinatura passa a ser `ParaProblema(this Resultado, TitulosProblema titulos)`.
`TitulosProblema` (dicionário imutável de código para título, com `Combinar`) fica em
`Bank.SharedKernel`, o kernel puro, para que os contratos possam publicá-lo sem depender de
ASP.NET Core. Os títulos ficam com quem é dono do código:

- `ErrosIdentidade.Titulos` (contrato): `email-ja-cadastrado`, `documento-ja-cadastrado`,
  `credenciais-invalidas`, `nao-autenticado` e `usuario-nao-encontrado`;
- o host junta os títulos do núcleo antigo com os de Identidade (`TitulosProblema.Combinar`) e
  mantém um `ParaProblema()` sem argumento, para não mexer nos endpoints atuais;
- os endpoints do módulo usam `ErrosIdentidade.Titulos`.

As regras de fronteira (spec 017, `contracts/regras-fronteira.md`) passam para a versão 1.1.0:

- **MOD-05**: `Bank.SharedKernel.Web` pode depender de BCL, `Bank.SharedKernel`,
  `Microsoft.AspNetCore*` e `Microsoft.Extensions*`. Não pode depender de módulos, núcleo
  antigo, hosts, `Bank.SharedKernel.Infrastructure`, EF Core, Npgsql, RabbitMQ nem
  OpenTelemetry. O padrão do "kernel puro" deixa de casar com `.Web`.
- **MOD-07**: Domain e Application (do núcleo antigo e dos módulos) e Contratos também não
  podem usar `Bank.SharedKernel.Web`. Endpoints e hosts podem.
- Os exemplos de detecção ganham um caso de cada.

**Racional**:
- Todo módulo com endpoints precisa da mesma tradução, e uma cópia por módulo divergiria.
- Os títulos por código são de cada contexto, então não ficam no kernel (Princípio VIII).
- Não dá para usar `Bank.SharedKernel.Infrastructure`, porque o MOD-07 proíbe que endpoints a
  usem, e com razão: ali ficam os conversores do EF.

**Alternativas rejeitadas**:
- Copiar `ParaProblema` no módulo: duplicação em todo módulo futuro.
- Pôr `Titulo` em `Erro`: mexe em todos os erros do sistema sem necessidade.
- Um `IResult` marcador traduzido pelo host: esconde a tradução e complica os testes.

## R11 — Persistência de Identidade

**Decisão**:

- **Mapeamento**: `IdentidadeDbContext`, com `HasDefaultSchema("identidade")` e histórico em
  `identidade.__EFMigrationsHistory` (`MigrationsHistoryTable`). As configurações
  `UsuarioConfiguracao`, `SessaoConfiguracao` e `CredencialRenovacaoConfiguracao` são movidas
  sem a navegação para `Carteira`, com os mesmos nomes de tabela, colunas, índices e check
  constraints. `fk_sessoes_usuarios` e `fk_credenciais_renovacao_sessoes` continuam.
- **Migration do núcleo antigo** `RemoverDependenciasDeIdentidade`, gerada pelo EF ao tirar as
  entidades do `BankDbContext` e **editada à mão**:
  - remove as chaves estrangeiras para `usuarios`: `fk_carteiras_usuarios`, `fk_cartoes_usuarios`,
    `fk_cobrancas_usuarios_lojista`, `fk_cobrancas_usuarios_pagador`,
    `fk_autorizacoes_cartao_usuarios`, `fk_recebiveis_usuarios` e
    `fk_notificacoes_auditoria_usuarios_usuario_destino_id`;
  - os `DropTable` gerados para `usuarios`, `sessoes` e `credenciais_renovacao` saem: as tabelas
    continuam no banco e passam a ser do módulo;
  - o `Down` recria as 7 FKs.
- **Migrations do módulo**, com histórico em `identidade.__EFMigrationsHistory`:
  - `LinhaDeBase`: o `Up` e o `Down` ficam vazios. Ela só registra o modelo, com as tabelas ainda
    em `public`, onde já existem.
  - `MoverParaSchemaIdentidade`: gerada pelo EF quando o contexto passa a usar
    `HasDefaultSchema("identidade")`. Faz `EnsureSchema("identidade")` e
    `RenameTable(..., newSchema: "identidade")` (`ALTER TABLE ... SET SCHEMA`) para as 3 tabelas.
    O `Down` devolve as tabelas para `public`. É preciso conferir que o EF não gerou nenhum
    `DropTable`/`CreateTable`.
  - O módulo é dono da movimentação dos próprios dados, e a migration do núcleo só quebra as
    dependências dele.
- **Índices**: os índices que hoje cobrem as colunas continuam (`ux_carteiras_usuario_id`,
  `ux_cartoes_usuario_id`, `ix_cobrancas_lojista`, `ix_cobrancas_pagador_usuario_id`, os índices
  compostos de autorizações e recebíveis e `ix_notificacoes_auditoria_usuario_destino_id`). Se o
  diff da migration mostrar a remoção de um índice criado por convenção para a FK, ele vira um
  `HasIndex` explícito com o mesmo nome, e a migration não o remove.
- **Ordem**: o núcleo antigo migra primeiro e Identidade depois. O serviço de migrations do
  módulo é registrado em `AddModuloIdentidadeApi`, depois de `AddInfrastructure`, e os
  `IHostedService` iniciam em sequência, na ordem de registro.
  - Num banco vazio, as migrations antigas criam as tabelas em `public` e removem as FKs; depois,
    a linha de base não faz nada e `MoverParaSchemaIdentidade` move as tabelas.
  - Num banco populado, rodam só a remoção das FKs e a movimentação.
  - Nos dois casos, nada é recriado.
- **Etapas da implementação**: a remoção das FKs e a linha de base entram junto com a extração
  (US2). Desde o EF 9, `MigrateAsync` falha com mudanças de modelo pendentes
  (`PendingModelChangesWarning`), então o modelo e as migrations precisam andar juntos. A
  movimentação de schema entra na US4.
- **Opção de inicialização**: o módulo lê a mesma chave
  `Persistencia:AplicarMigracoesNaInicializacao`, com options próprias.

**Racional**:
- `ALTER TABLE ... SET SCHEMA` move linhas, índices, check constraints, sequências próprias e as
  FKs internas sem copiar dados (FR-017, SC-005).
- A linha de base vazia evita recriar tabelas e o conflito de nomes num banco já populado.
- Gerar a movimentação no módulo deixa o EF produzir o `RenameTable` sozinho, a partir da
  mudança de schema do modelo, sem SQL à mão.
- A ordem fixa elimina o caso "Identidade antes do núcleo" num banco vazio, em que as
  migrations antigas recriariam `public.usuarios` (ajuste da spec, R15).

**Alternativas rejeitadas**:
- Uma linha de base com `CREATE TABLE IF NOT EXISTS`: duplica o DDL em SQL puro e ainda exige a
  ordem para o banco vazio.
- Copiar os dados para tabelas novas: mais lento, arriscado e desnecessário no mesmo banco.

## R12 — SQL puro

**Decisão**:

- `BloquearSessao.sql` vai para
  `Modulos/Identidade/Bank.Modulos.Identidade/Infrastructure/Persistencia/Sql/Consultas/`, com as
  tabelas qualificadas (`identidade.sessoes`, `identidade.credenciais_renovacao`), embutido no
  assembly do módulo.
- A leitura de recursos `.sql` vira um leitor genérico em `Bank.SharedKernel.Infrastructure`
  (`LeitorSqlEmbutido(Assembly, prefixo)`). O `SqlEmbutido` do núcleo antigo e o do módulo usam
  esse leitor. `SqlEmbutidoTests` passa a cobrir também o assembly do módulo.
- `CriarLancamentosDeAbertura.sql` deixa de juntar `usuarios`. A consulta passa a ser
  `CarteirasSemAbertura.sql` (carteira, usuário e valor a cobrir) e a inserção vai para
  `InserirLancamentoDeAbertura.sql`, com a data de cadastro obtida por
  `IConsultasIdentidade.ObterTitularAsync` para cada carteira encontrada. As carteiras anteriores
  ao razão são raras e só existem em Development/Testing, então N consultas pequenas não pesam.
  O índice `ux_lancamentos_abertura_por_carteira` e o `ON CONFLICT DO NOTHING` continuam
  garantindo a idempotência.

**Racional**:
- Constituição: o SQL de um módulo fica no módulo e só toca o schema dele, sem join entre
  schemas (FR-019).
- A conexão usa o `search_path` padrão (`public`), por isso o SQL do módulo qualifica o schema.

**Alternativas rejeitadas**:
- `uuid_extract_timestamp(c.id)` como data de abertura: muda o valor gravado (precisão de
  milissegundos) e não serve para ids anteriores ao UUIDv7.
- Remover o serviço de aberturas: fora de escopo.

## R13 — Telemetria

**Decisão**:

- O meter continua `Bank.Usuarios`, com os mesmos instrumentos e tags. `MetricasUsuarios` vai para
  o módulo (interno) e o nome do meter fica em `TelemetriaIdentidade.NomeMeter` (contrato), usado
  pelos hosts no `AddMeter`.
- As mensagens de log, os níveis e os EventIds continuam os mesmos.
- A **categoria do logger** acompanha o namespace novo do tipo (por exemplo,
  `Bank.Modulos.Identidade.Application.Autenticacao.Autenticar`).

**Racional**: nenhum teste, painel ou configuração do repositório filtra por categoria (verificado
por busca). A categoria é o nome do tipo, não um contrato. Fixá-la com uma string antiga
espalharia nomes do núcleo antigo pelo módulo. O caso de borda da spec foi ajustado para
"métricas e mensagens" (R15).

## R14 — Testes

**Decisão**:

- Os testes do módulo ficam nos projetos existentes (`Bank.UnitTests`, `Bank.IntegrationTests` e
  `Bank.ArchitectureTests`), com `InternalsVisibleTo` (formato 017).
- Os testes de integração, e2e e arquitetura só mudam referências: `using`, projeto e o schema
  `identidade.` no SQL de preparação dos testes (por exemplo, o interceptor de
  `AtomicidadeCadastroTests`, que procura `INSERT INTO usuarios`).
- Nos testes unitários das unidades que foram divididas (`RegistrarUsuario`, `Usuario.Criar`,
  `Autenticar`, `RenovarSessao` e o emissor JWT), os dublês passam a ser das novas interfaces. Cada
  asserção existente continua, no teste da unidade que agora tem o comportamento. Por exemplo,
  "o usuário nasce com uma carteira de saldo X" sai de `UsuarioTests` e vai para
  `RegistrarUsuarioTests`.
- Testes novos:
  - unidade genérica: dois contextos, confirmação conjunta, rollback na segunda falha,
    duplicidade com o nome da restrição;
  - adaptador do núcleo antigo (tradução de cada restrição);
  - porta `CarteiraDoTitular`;
  - `ICadastroIdentidade`;
  - migration: banco vazio e banco populado com dados da `main` (padrão de
    `DadosBancariosMigracaoTests`), conferindo o schema, a contagem de linhas e a ausência de FK
    entre schemas;
  - claims do token iguais (nomes e valores);
  - prova de detecção das regras novas de `Bank.SharedKernel.Web`.
- `IdentificadoresTipadosTests` passa a carregar também os assemblies de módulo: `UsuarioId` no
  contrato e `SessaoId` no domínio do módulo.

**Racional**: FR-022 e SC-001. Uma unidade dividida não pode manter os mesmos dublês, mas cada
comportamento continua coberto (ajuste da spec, R15).

**Na implementação**:

- Os dublês que precisam de usuário com carteira usam o auxiliar de teste `UsuarioComCarteira`,
  que cria os dois como o cadastro faz e mantém a forma que os testes já usavam.
- `AtomicidadeCadastroTests` passou a falhar na **segunda** gravação do cadastro, seja ela qual for.
  Usuário e carteira estão em contextos diferentes e o núcleo grava primeiro. Os interceptadores
  entram nos dois contextos, sem trocar a conexão compartilhada. A asserção continua: nada fica no
  banco.
- `NotificacoesAuditoriaIntegridadeTests.UsuarioComNotificacoes_NaoPodeSerExcluido` foi
  **removido**. Ele testava a própria chave estrangeira que o FR-018 remove (spec 011,
  Clarification Q4; ajuste R15). O destinatário inexistente continua coberto por
  `DestinatarioInexistente_VaiParaDlq` e por um teste unitário novo.
- O recorte do contrato HTTP fica em `ContratoHttpIdentidadeTests`, com o snapshot
  `Contratos/openapi-identidade.main.json`.
- O SQL de teste que roda sobre o banco já migrado usa `identidade.`. Os testes de migração de
  versões antigas continuam em `public`.
- O script de demonstração `scripts/sql/dados-bancarios/criar-conta-poupanca.sql` passou a gravar
  o titular em `identidade.usuarios`.

## R15 — Ajustes na spec

Feitos no `spec.md` junto com este plano:

1. **FR-018 e US4, cenário 3**: acrescentada a chave estrangeira de `notificacoes_auditoria`
   (`usuario_destino_id`), que a spec não listava.
2. **Caso de borda das migrations**: a ordem passa a ser fixa (núcleo antigo antes de Identidade,
   R11), em vez de "qualquer ordem".
3. **Caso de borda de nomes de tipos**: métricas e mensagens não mudam. A categoria do logger
   acompanha o namespace (R13).
4. **FR-022**: as mudanças em testes se limitam a referências, exceto nos testes unitários de
   unidades divididas, cujos dublês mudam sem perder asserção (R14).
5. **Assumptions**: o endpoint de cadastro fica no host (R9).
6. **SC-002**: a "diferença zero" do contrato HTTP é medida no documento OpenAPI normalizado
   (chaves ordenadas e `tags` da raiz por nome), porque a ordem dos paths muda (R9).
7. **Spec 011, Clarification Q4** ("usuário com notificações não pode ser excluído", garantido
   pela chave estrangeira): fica superada pelo FR-018. Usuários não são excluídos pelo sistema, e o
   destinatário de uma notificação é conferido pelo contrato (R7).

## R16 — Dependências

**Decisão**: nenhum pacote novo no repositório.

- `Bank.SharedKernel.Infrastructure` passa a referenciar `Npgsql.EntityFrameworkCore.PostgreSQL`,
  que já está na gestão central (R2).
- `Bank.SharedKernel.Web` usa `FrameworkReference Microsoft.AspNetCore.App`, que já está nos
  hosts.
- O módulo usa os pacotes que hoje estão no núcleo antigo: EF Core, Npgsql,
  `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.Extensions.Identity.Core` (hasher)
  e `Microsoft.IdentityModel.JsonWebTokens`.
- `Bank.slnx` e o `Dockerfile` recebem os 3 projetos novos: o kernel web, o módulo e os
  contratos.
