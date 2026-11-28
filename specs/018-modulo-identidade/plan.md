# Implementation Plan: Módulo Identidade

**Branch**: `018-modulo-identidade` | **Date**: 2026-11-28 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/018-modulo-identidade/spec.md` (issue #62, parte da #58)

## Summary

Usuários, autenticação com sessões e permissões saem do núcleo antigo para o primeiro módulo
real, `Modulos/Identidade`, no formato da spec 017. São dois projetos: `Bank.Modulos.Identidade`
(interno) e `.Contratos` (público). Para isso, o PR entrega primeiro uma
**unidade de trabalho genérica** no Shared Kernel (R1, R2): um `IUnidadeDeTrabalho` que devolve
`Confirmacao` com o nome da restrição violada. Ela é implementada sobre uma conexão Npgsql por
escopo, compartilhada pelos `DbContext` participantes. A unidade do núcleo antigo vira
adaptador dela (R3), e o cadastro passa a gravar usuário (Identidade), carteira e lançamento de
abertura (núcleo antigo) num único commit, orquestrado pelo núcleo antigo (R6).

O contrato público (R4) expõe:

- `UsuarioId`, `TipoConta` e as permissões com a matriz;
- os nomes de políticas e claims;
- consultas de titular e de usuário por documento, com normalização e máscara de documento;
- o cadastro em duas fases;
- a porta `ICarteiraDoTitular`, que o núcleo antigo implementa para que a claim `carteira_id`
  continue igual (R5).

Login, renovação, saída e `/usuarios/me` viram endpoints do módulo. O cadastro fica no host (R9).
A tradução `Resultado` → ProblemDetails vai para um novo `Bank.SharedKernel.Web`, com os títulos
publicados por cada contexto (R10). O formato de módulo ganha `AddModulo<Nome>Api`, porque o JWT
é só da API (R8).

Os dados vão para o schema `identidade`, com histórico de migrations próprio:
- uma migration do núcleo antigo remove as 7 FKs para `usuarios` (os índices ficam);
- a linha de base vazia do módulo registra as tabelas existentes;
- uma migration do módulo as move com `ALTER TABLE ... SET SCHEMA` (R11). Contrato HTTP, claims, eventos e métricas não mudam.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: as das specs 002 a 017. **Nenhum pacote novo** (R16). Pacotes que mudam
de projeto:

- `Npgsql.EntityFrameworkCore.PostgreSQL` passa a ser usado também em
  `Bank.SharedKernel.Infrastructure`;
- `FrameworkReference Microsoft.AspNetCore.App` entra em `Bank.SharedKernel.Web`;
- os pacotes de JWT, Identity.Core e EF vão também para o módulo.

**Storage**: PostgreSQL 18. Schema novo `identidade` com 3 tabelas movidas e histórico de
migrations próprio. São 3 migrations:
- 1 do núcleo antigo (`RemoverDependenciasDeIdentidade`, remove 7 FKs);
- 2 do módulo (`LinhaDeBase` vazia e `MoverParaSchemaIdentidade`).

**Testing**: xUnit v3, ArchUnitNET 0.13.5, Testcontainers, `WebApplicationFactory`, Vitest e
Playwright (suítes existentes). Testes novos listados no R14.

**Target Platform**: contêineres Linux (Compose) e SDK local.

**Project Type**: web-service + worker (backend). Frontend sem mudança de código.

**Performance Goals**: nenhuma meta nova.

- O login e a renovação trocam um `JOIN` por duas leituras indexadas (usuário e carteira pela
  porta).
- A transferência por documento faz o mesmo (usuário e carteira).
- O impacto é desprezível diante do hash de senha e dos bloqueios.

**Constraints**:
- Contrato HTTP, claims, eventos e meter idênticos (FR-007, FR-008, FR-021, SC-002). O OpenAPI é
  comparado normalizado (R9).
- Lista de exceções vazia, sem emenda na constituição (FR-014, Princípio VII).
- Nenhuma FK, join ou SQL atravessando `identidade` (FR-018, FR-019).
- O cadastro continua atômico (FR-004, Princípio IV).
- Os testes só mudam referências, exceto os dublês das unidades divididas (FR-022 ajustado, R14).

**Scale/Scope**:
- 3 projetos novos de produção: `Bank.SharedKernel.Web`, `Bank.Modulos.Identidade` e
  `.Contratos`.
- Cerca de 30 arquivos movidos para o módulo (Domain `Usuarios`, `Sessoes` e `Permissoes`;
  Application `Autenticacao` e `Usuarios/ObterTitular`; Infrastructure de usuários, sessões,
  segurança JWT e hasher; os endpoints de autenticação e de usuários; os 3 mapeamentos).
- Cerca de 75 arquivos de produção e 60 de teste com o `using` ajustado (`UsuarioId` e `TipoConta`).
- 10 casos de uso (e os `cref`) com o tipo da unidade renomeado.
- 2 regras de fronteira estendidas (MOD-05, MOD-07).
- 4 histórias.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 3 clarificações; issue #62; branch = pasta. Os ajustes que o plano fez na spec estão listados no R15 e entram no mesmo PR | ✅ |
| II. Camadas e testes de arquitetura | Módulo com Domain, Application, Infrastructure e Endpoints (MOD-04). Os endpoints do módulo só transportam e chamam a Application do módulo. Os hosts só registram (MOD-06). `LayerDependencyTests` continua no núcleo antigo | ✅ |
| III. ProblemDetails | `type`, status, `detail`, títulos e `errors` iguais; a tradução vai para `Bank.SharedKernel.Web` sem mudar a saída (R10); handler global e `traceId` intactos | ✅ |
| IV. Integridade financeira | Cadastro (usuário + carteira + lançamento de abertura) numa transação, pela unidade genérica (R1, R2, R6). Ordem de bloqueios e `ReadCommitted` mantidos (R3). Sem saga nem evento | ✅ |
| V. Contratos | OpenAPI semanticamente idêntico (R9); claims e eventos iguais; contrato interno do módulo em `contracts/contrato-publico-identidade.md`; formato de módulo 1.1.0 e regras de fronteira 1.1.0 atualizados nas specs 017 | ✅ |
| VI. Observabilidade | Meter `Bank.Usuarios`, instrumentos, tags, mensagens e EventIds iguais. A categoria do logger acompanha o namespace (R13). Nenhum dado sensível novo em log | ✅ |
| VII. Testes; regras do VIII no ArchUnitNET; lista que só diminui | Testes novos da unidade genérica, do adaptador, da porta, do cadastro, da migração e das claims (R14). Prova de detecção das regras estendidas. `ExcecoesConhecidas` continua vazia | ✅ |
| VIII. Módulo com Domain, Application, Infrastructure e contrato; o resto `internal` | Dois projetos; `ModuloIdentidade` é o único tipo público fora do contrato (`PontoDeRegistroTests`) | ✅ |
| VIII. Só o contrato público de outro módulo | O núcleo antigo e os hosts usam só `Bank.Modulos.Identidade.Contratos` e `ModuloIdentidade` (MOD-06); a porta é implementada pelo núcleo antigo | ✅ |
| VIII. Dados próprios, sem FK, join nem navegação | Schema `identidade` e `IdentidadeDbContext`; FKs removidas; `Usuario.Carteira` removida; SQL de aberturas sem join (R11, R12) | ✅ |
| VIII. Comunicação síncrona na mesma transação quando o IV exige | Cadastro síncrono pelo contrato, numa transação compartilhada (R6) | ✅ |
| VIII. Shared Kernel mínimo e justificado | Justificativa item a item abaixo; nenhuma regra de contexto | ✅ |
| Restrições: estrutura `Modulos/<Nome>` e `SharedKernel/` | `Modulos/Identidade/` e `SharedKernel/Bank.SharedKernel.Web/` | ✅ |
| Restrições: período de transição | Código de Identidade só no módulo; o núcleo antigo usa o contrato e implementa a porta (MOD-06) | ✅ |
| Restrições: SQL em `.sql` no módulo dono | `BloquearSessao.sql` no módulo, com o schema qualificado. As aberturas foram reescritas sem join e continuam no núcleo antigo (R12) | ✅ |
| Restrições: identificadores tipados | `UsuarioId` no contrato e `SessaoId` no domínio do módulo; `IdentificadoresTipadosTests` passa a carregar os módulos (R14). Porta e claims usam `Guid` na fronteira | ✅ |
| Restrições: dependência nova justificada | Nenhum pacote novo; as mudanças de projeto estão justificadas no R16 | ✅ |
| Restrições: segredos | Sem mudança: `Jwt:ChaveAssinatura` continua obrigatória na API e ausente no Worker (R8) | ✅ |
| Fluxo: branch e commits | Branch `018-modulo-identidade`; Conventional Commits; um commit por etapa da ordem abaixo | ✅ |

**Shared Kernel: o que entra e por quê**:

| Item | Projeto | Justificativa |
| --- | --- | --- |
| `IUnidadeDeTrabalho`, `Confirmacao` | `Bank.SharedKernel` | Abstração técnica citada no Princípio VIII. A restrição viaja por nome, sem enumerar contextos (R1) |
| `TitulosProblema` | `Bank.SharedKernel` | Dicionário de código para título, sem conteúdo. Cada contexto publica os seus (R10) |
| `BancoCompartilhado`, `UnidadeDeTrabalhoCompartilhada` | `Bank.SharedKernel.Infrastructure` | Uma transação entre contextos exige uma conexão compartilhada, que todo módulo usa (R2) |
| `LeitorSqlEmbutido` | `Bank.SharedKernel.Infrastructure` | Leitura de recursos `.sql` por assembly; cada módulo tem o seu SQL (R12) |
| `ResultadoHttp.ParaProblema` | `Bank.SharedKernel.Web` (novo) | Tradução única para HTTP, sem códigos de contexto (R10) |

**Gate do Princípio VIII (template)**:
- **Módulo dono**: Identidade.
- **Código novo**: no módulo. O núcleo antigo só recebe as adaptações exigidas pela extração:
  usings, orquestração do cadastro, porta, adaptador da unidade e FKs.
- **Contrato usado pelo núcleo antigo e pelos hosts**: `UsuarioId`, `TipoConta`, `Permissao`,
  `PermissoesPorPerfil`, `PoliticasIdentidade`, `ClaimsIdentidade`, `IConsultasIdentidade`,
  `ICadastroIdentidade`, `ICarteiraDoTitular` (implementado), `ErrosIdentidade` e
  `TelemetriaIdentidade`.
- **Dados**: em `identidade`, sem FK, join ou navegação com o núcleo antigo.
- **Comunicação**: cadastro síncrono numa transação; nenhum evento novo.
- **Shared Kernel**: justificado item a item.
- **Exceções**: nenhuma nova, a lista continua vazia.

**Resultado pré-pesquisa**: aprovado. A transação entre contextos dependia da unidade genérica,
que entra nesta spec por clarificação. **Re-check pós-design**: aprovado, com um item em
Complexity Tracking (o projeto novo do kernel).

## Project Structure

### Documentation (this feature)

```text
specs/018-modulo-identidade/
├── plan.md
├── research.md                          # R1–R16
├── data-model.md                        # entidades, DTOs do contrato, banco depois da migração
├── quickstart.md                        # roteiro de validação (suíte, migração, OpenAPI, token, e2e, #67)
├── contracts/
│   ├── contrato-publico-identidade.md   # Bank.Modulos.Identidade.Contratos e ModuloIdentidade
│   └── unidade-de-trabalho.md           # IUnidadeDeTrabalho, Confirmacao, BancoCompartilhado, adaptador
├── checklists/requirements.md
└── tasks.md                             # /speckit-tasks
```

As specs 017 também são atualizadas (documentação viva):

- `contracts/formato-modulo.md` passa para a 1.1.0, com `AddModulo<Nome>Api` (R8);
- `contracts/regras-fronteira.md` passa para a 1.1.0, com `Bank.SharedKernel.Web` no MOD-05 e no
  MOD-07 (R10).

### Source Code (repository root)

```text
docs/desenvolvimento.md                                  # seção de módulos: Identidade, AddModulo<Nome>Api, kernel web
src/backend/
├── Bank.slnx                                            # + SharedKernel.Web, Modulos/Identidade (2)
├── Dockerfile                                           # COPY dos 3 .csproj novos antes do restore
├── src/
│   ├── SharedKernel/
│   │   ├── Bank.SharedKernel/Aplicacao/
│   │   │   ├── UnidadeDeTrabalho.cs                     # IUnidadeDeTrabalho, Confirmacao (R1)
│   │   │   └── TitulosProblema.cs                       # (R10)
│   │   ├── Bank.SharedKernel.Infrastructure/Persistencia/
│   │   │   ├── BancoCompartilhado.cs                    # AddBancoCompartilhado, AddContextoDeDados (R2)
│   │   │   ├── UnidadeDeTrabalhoCompartilhada.cs
│   │   │   └── LeitorSqlEmbutido.cs                     # (R12)
│   │   └── Bank.SharedKernel.Web/                       # novo (R10)
│   │       └── ResultadoHttp.cs                         # ParaProblema(Resultado, TitulosProblema)
│   ├── Modulos/Identidade/
│   │   ├── Bank.Modulos.Identidade.Contratos/           # UsuarioId, TipoConta, Permissao, PermissoesPorPerfil,
│   │   │                                                # PoliticasIdentidade, ClaimsIdentidade, IConsultasIdentidade,
│   │   │                                                # ICadastroIdentidade, ICarteiraDoTitular, ErrosIdentidade,
│   │   │                                                # TelemetriaIdentidade, DTOs
│   │   └── Bank.Modulos.Identidade/
│   │       ├── ModuloIdentidade.cs                      # Add…, Add…Api, Add…Worker, Map…
│   │       ├── Domain/Usuarios/                         # Usuario (sem carteira), Email, Documento, Cpf, Cnpj, PoliticaSenha, ErrosUsuario, TiposConta
│   │       ├── Domain/Sessoes/                          # Sessao, CredencialRenovacao, SessaoId, LimitesSessao, ErrosSessao…
│   │       ├── Application/Autenticacao/                # Autenticar, RenovarSessao, EncerrarSessao, LimparSessoes, SessaoEmitida, SessaoOptions
│   │       ├── Application/Usuarios/                    # ObterTitular, CadastroIdentidade (ICadastroIdentidade)
│   │       ├── Application/Abstracoes/                  # IUsuarioRepositorio, ISessaoRepositorio, IEmissorToken, IHasherSenha, IGeradorCredencial, ILimpezaSessoes
│   │       ├── Application/Observabilidade/MetricasUsuarios.cs
│   │       ├── Infrastructure/Persistencia/             # IdentidadeDbContext, Configuracoes/, repositórios, ConsultasIdentidade,
│   │       │                                            # Sql/Consultas/BloquearSessao.sql, Migrations/ (LinhaDeBase, MoverParaSchemaIdentidade),
│   │       │                                            # MigracoesIdentidadeNaInicializacao
│   │       ├── Infrastructure/Seguranca/                # EmissorTokenJwt, JwtOptions, HasherSenhaIdentity, GeradorCredencialAleatoria,
│   │       │                                            # AutenticacaoJwt (Bearer e políticas)
│   │       ├── Infrastructure/Sessoes/                  # LimpezaSessoesHospedado, LimpezaSessoesOptions
│   │       └── Endpoints/                               # AutenticacaoEndpoints (login/renovar/sair), UsuariosEndpoints, CookieRenovacao,
│   │                                                    # Seguranca/PermissaoRequirementHandler
│   ├── Bank.Domain/                                     # − Usuarios/, Sessoes/, Permissoes/; + ref Contratos; usings
│   ├── Bank.Application/
│   │   ├── Abstracoes/IUnidadeDeTrabalho.cs             # → IUnidadeDeTrabalhoNucleo (R3)
│   │   ├── Usuarios/RegistrarUsuario.cs                 # orquestra o cadastro (R6)
│   │   ├── Transferencias/                              # ConsultarDestinatario, RealizarTransferencia, ConsultarTransferencia, ObterExtrato (R7)
│   │   └── …                                            # − Autenticacao/, IUsuario*, ISessao*, IEmissorToken, IHasherSenha; usings
│   ├── Bank.Infrastructure/
│   │   ├── Persistencia/BankDbContext.cs                # − Usuarios, Sessoes, CredenciaisRenovacao
│   │   ├── Persistencia/UnidadeDeTrabalho.cs            # adaptador da genérica (R3)
│   │   ├── Persistencia/CarteiraDoTitular.cs            # ICarteiraDoTitular (R5)
│   │   ├── Persistencia/Configuracoes/                  # − HasOne<Usuario>() em 6 configurações
│   │   ├── Persistencia/Sql/Consultas/                  # CriarLancamentosDeAbertura.sql → CarteirasSemAbertura.sql + InserirLancamentoDeAbertura.sql
│   │   ├── Persistencia/Migrations/                     # + RemoverDependenciasDeIdentidade (editada, R11)
│   │   └── DependencyInjection.cs                       # AddBancoCompartilhado + AddContextoDeDados<BankDbContext>; − JWT, hasher, sessões
│   ├── Bank.Api/
│   │   ├── Endpoints/AutenticacaoEndpoints.cs           # só /registrar
│   │   ├── Endpoints/UsuariosEndpoints.cs               # removido (vai para o módulo)
│   │   ├── ErrorHandling/ResultadoHttpExtensions.cs     # títulos do núcleo + ErrosIdentidade.Titulos → SharedKernel.Web
│   │   ├── Seguranca/                                   # removidos AutenticacaoExtensions, PermissaoRequirementHandler, PoliticasAutorizacao,
│   │   │                                                # ClaimsPrincipalExtensions, CookieRenovacao (vão para o módulo/contrato)
│   │   ├── Modulos/RegistroModulos.cs                   # AddModuloIdentidade().AddModuloIdentidadeApi(); MapModuloIdentidade()
│   │   ├── Observability/TelemetryExtensions.cs         # AddMeter(TelemetriaIdentidade.NomeMeter)
│   │   └── Program.cs                                   # − AddAutenticacaoJwt, − MapUsuariosEndpoints; MapModulos() após MapAutenticacaoEndpoints()
│   └── Bank.Worker/
│       ├── Modulos/RegistroModulos.cs                   # AddModuloIdentidade().AddModuloIdentidadeWorker()
│       ├── Observability/TelemetriaWorker.cs            # AddMeter(TelemetriaIdentidade.NomeMeter)
│       └── Program.cs                                   # − AddLimpezaSessoesAplicacao, − AddLimpezaSessoes
└── tests/
    ├── Bank.ArchitectureTests/
    │   ├── Modulos/RegrasFronteira.cs                   # MOD-05 e MOD-07 com Bank.SharedKernel.Web (R10)
    │   ├── Modulos/DeteccaoRegrasTests.cs               # casos novos
    │   ├── IdentificadoresTipadosTests.cs               # + assemblies de módulo
    │   └── SqlEmbutidoTests.cs                          # + assembly do módulo
    ├── Bank.ArchitectureTests.Exemplos/                 # + violações de Bank.SharedKernel.Web
    ├── Bank.UnitTests/                                  # usings; dublês das unidades divididas; testes do adaptador e do cadastro
    └── Bank.IntegrationTests/                           # usings; schema identidade no SQL de teste;
                                                         # UnidadeDeTrabalhoCompartilhadaTests, MigracaoIdentidadeTests, ClaimsTokenTests
```

**Structure Decision**: segue o "Option 0" do template, com o primeiro `Modulos/<Nome>` real.
Os testes do módulo ficam nos três projetos de teste existentes, com `InternalsVisibleTo`
(formato 017). Um projeto de teste por módulo só se justifica quando houver mais de um módulo.

## Ordem de implementação

Cada etapa vira um commit. Build e suíte ficam verdes ao fim das etapas 1, 2, 3, 6, 7 e 8; as
etapas 4 e 5 são intermediárias (ver a etapa 6).

1. **Unidade de trabalho genérica** (US1):
   - abstração e implementação no kernel;
   - `BankDbContext` registrado por `AddContextoDeDados`;
   - adaptador `IUnidadeDeTrabalhoNucleo` e renomeação nos 10 casos de uso;
   - testes da unidade com dois contextos de teste e do adaptador.
2. **Kernel web** (US2, pré-requisito dos endpoints):
   - `Bank.SharedKernel.Web` e `TitulosProblema`;
   - o host passa a delegar `ParaProblema`;
   - regras MOD-05 e MOD-07 estendidas, com exemplos;
   - formato e regras 017 em 1.1.0.
3. **Esqueleto do módulo e contrato** (US2, US3):
   - os 2 projetos, `ModuloIdentidade` e o registro nos hosts;
   - `UsuarioId`, `TipoConta`, `Permissao` e `PermissoesPorPerfil` movidos para o contrato, com
     os usings do núcleo antigo, dos hosts e dos testes.
4. **Domínio e aplicação no módulo** (US2):
   - `git mv` de Usuarios, Sessoes, Autenticacao e ObterTitular;
   - `Usuario` sem carteira;
   - porta `ICarteiraDoTitular` e `CarteiraDoTitular`;
   - `ICadastroIdentidade` e `RegistrarUsuario` orquestrando;
   - `IConsultasIdentidade` com destinatário, documento e máscara nos casos de uso do núcleo antigo.
5. **Infraestrutura e endpoints no módulo** (US2):
   - `IdentidadeDbContext` ainda no schema `public`;
   - repositórios, JWT, hasher e limpeza de sessões;
   - endpoints e autenticação JWT;
   - o host perde `AddAutenticacaoJwt`;
   - migration do núcleo que remove as FKs e linha de base vazia do módulo (modelo e migrations
     andam juntos, R11);
   - testes de claims e OpenAPI.
6. **Consumidores pelo contrato** (US3): transferência, destinatário, cartão e cobrança. **Primeiro
   ponto com build e suíte verdes desde a etapa 4**, porque a etapa 4 torna internos os tipos que
   esses casos de uso ainda usam.
7. **Schema** (US4):
   - `HasDefaultSchema("identidade")` e a migration `MoverParaSchemaIdentidade`;
   - SQL de sessão e de aberturas;
   - teste de migração (banco vazio e populado);
   - `has-pending-model-changes` nos dois contextos.
8. **Documentação e prova final**:
   - `docs/desenvolvimento.md`;
   - roteiro do [quickstart.md](quickstart.md) (OpenAPI normalizado, `schema.d.ts`, token, e2e);
   - comentário na #67;
   - checkboxes da #62.

## Complexity Tracking

| Violação ou complexidade | Por que é necessária | Alternativa mais simples rejeitada porque |
| --- | --- | --- |
| Terceiro projeto de Shared Kernel (`Bank.SharedKernel.Web`) e extensão das regras MOD-05 e MOD-07 | Os endpoints de todo módulo precisam traduzir `Resultado` para ProblemDetails de forma idêntica à do host (Princípio III) | Copiar a tradução em cada módulo diverge com o tempo; `Bank.SharedKernel.Infrastructure` é proibido para endpoints (MOD-07) e mistura EF com HTTP |
