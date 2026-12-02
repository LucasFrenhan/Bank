---

description: "Lista de tarefas da feature 025-bandeira-externa"
---

# Tasks: API externa de bandeira

**Input**: Design documents from `specs/025-bandeira-externa/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII). Comportamento novo tem o teste escrito antes,
falhando primeiro. Testes existentes só mudam onde a origem do limite muda (agora é a bandeira); as
asserções de comportamento continuam.

**Organization**: uma fase por história, na ordem de prioridade da spec, que coincide com a ordem de
implementação do plano. Cada fase termina num commit verde nos dois serviços.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `ban/` | `src/bandeira/` |
| `bapi/` | `src/bandeira/src/Bandeira.Api/` |
| `btst/` | `src/bandeira/tests/Bandeira.Tests/` |
| `back/` | `src/backend/` |
| `sk/` | `back/src/SharedKernel/Bank.SharedKernel/` |
| `skw/` | `back/src/SharedKernel/Bank.SharedKernel.Web/` |
| `skm/` | `back/src/SharedKernel/Bank.SharedKernel.Mensageria/` |
| `mca/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes/` |
| `mcac/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes.Contratos/` |
| `mco/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas/` |
| `api/` | `back/src/Bank.Api/` |
| `wrk/` | `back/src/Bank.Worker/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `fe/` | `src/frontend/` |
| `ex/` | `specs/025-bandeira-externa/contracts/exemplos/` |

**Convenção para migrations**:

- Bank: `dotnet ef migrations add <Nome> --project <projeto do módulo> --startup-project back/src/Bank.Api --context <Contexto> --output-dir Infrastructure/Persistencia/Migrations`,
  classe gerada `internal`;
- bandeira: `dotnet ef migrations add <Nome> --project ban/src/Bandeira.Api --output-dir Infrastructure/Persistencia/Migrations`;
- SQL puro fica num `.sql` com cabeçalho citando a spec (constituição, Restrições): o executado
  por migration em `Persistencia/Sql/Procedures/`, as consultas de execução em
  `Persistencia/Sql/Consultas/` (recurso embutido), nos dois serviços;
- conferir com `dotnet ef migrations has-pending-model-changes`.

**Regra da bandeira (RN-01)**: nenhum arquivo de `ban/` referencia projeto, namespace ou pacote de
`back/`, e vice-versa. O único material comum são os exemplos em `ex/`.

---

## Phase 1: Setup

**Purpose**: emenda na branch, solução da bandeira vazia, certificados e a dependência nova.

- [X] T001 Trazer a `main` para a branch (`git merge origin/main`), que já tem a emenda 1.5.0 da
  constituição (issue #88, PR #89). Conferir em `.specify/memory/constitution.md`: **Version 1.5.0**
  e `src/bandeira/` na estrutura obrigatória. Sem isso a implementação não começa (plano, gate).
- [X] T002 Criar a solução da bandeira, sem nenhuma referência a `back/`:
  - `ban/Bandeira.slnx` com `src/Bandeira.Api` e `tests/Bandeira.Tests`;
  - `ban/Directory.Build.props` com as mesmas regras de `back/Directory.Build.props` (target
    framework, `Nullable`, `ImplicitUsings`, warnings como erro, analisadores);
  - `ban/Directory.Packages.props` com gestão central e as **mesmas versões** de
    `back/Directory.Packages.props` para os pacotes usados (EF Core + Npgsql, `Microsoft.EntityFrameworkCore.Design`,
    OpenAPI, Scalar, OpenTelemetry hosting/OTLP/ASP.NET Core, xUnit v3, `Microsoft.AspNetCore.Mvc.Testing`,
    `Testcontainers.PostgreSql` e ArchUnitNET). Nenhum pacote novo: o relógio dos testes é próprio
    (T008);
  - `bapi/Bandeira.Api.csproj` (`Microsoft.NET.Sdk.Web`, `RootNamespace` `Bandeira.Api`) com um
    `Program.cs` mínimo e `public partial class Program;`;
  - `btst/Bandeira.Tests.csproj` referenciando só `Bandeira.Api`;
  - `dotnet build ban/Bandeira.slnx` verde.
- [X] T003 [P] `ban/Dockerfile` (multi-stage SDK → aspnet, como `back/Dockerfile`, usuário não root,
  porta 8443) e `ban/.dockerignore` (`bin/`, `obj/`, `tests/`).
- [X] T004 [P] Scripts `scripts/gerar-certificados-bandeira.ps1` e `scripts/gerar-certificados-bandeira.sh`
  (R10):
  - `openssl` rodando numa imagem de contêiner (sem instalação local);
  - geram em `docker/certs/bandeira/`: `ac.crt`, `ac.key`, `bandeira.crt` e `bandeira.key`;
  - certificado do servidor com SAN `DNS:bandeira` e `DNS:localhost`, validade de 1 ano, assinado
    pela AC;
  - não sobrescrevem arquivos existentes sem `-Force` / `--force`;
  - permissões de leitura para o usuário do contêiner;
  - `.gitignore` com `docker/certs/`.
- [X] T005 [P] Dependência nova (R5): `Microsoft.Extensions.Http.Resilience` em
  `back/Directory.Packages.props` (versão da família do .NET 10) e `PackageReference` **só** em
  `mca/Bank.Modulos.Cartoes.csproj`, com comentário citando spec 025, R5.
- [X] T006 [P] `ex/README.md` com o formato dos exemplos de contrato (R13):
  - um arquivo por caso, `<operacao>.<caso>.json`;
  - `preparacao` (lista opcional de requisições anteriores, para montar o estado);
  - `requisicao`: `metodo`, `rota`, `cabecalhos`, `corpo`;
  - `resposta`: `status`, `corpo`;
  - valores variáveis marcados por formato: `"$uuid"`, `"$data-hora"`, `"$codigo-autorizacao"`,
    `"$inteiro"`; qualquer outro valor é comparado exatamente;
  - os dois lados leem os mesmos arquivos e ninguém mais os copia.

**Checkpoint**: constituição 1.5.0 na branch; `Bandeira.slnx` compila; Bank inalterado.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: a bandeira no ar com registro e consulta; o Shared Kernel com `Indisponivel` e
intervalos por assinatura; os motivos novos; o cliente HTTP do Bank com resiliência, TLS e chave; a
bandeira simulada dos testes; Compose e CI. Nenhum fluxo do Bank usa o cliente ainda.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase.

### Bandeira: testes primeiro

- [X] T007 [P] Testes de arquitetura em `btst/Arquitetura/CamadasTests.cs` (ArchUnitNET, por
  namespace, R2):
  - `Bandeira.Api.Domain` não depende de `Application`, `Infrastructure`, `Endpoints`, EF Core nem
    ASP.NET Core;
  - `Application` não depende de `Infrastructure` nem `Endpoints`;
  - `Endpoints` não usa `DbContext`, `DbSet` nem tipos de `Infrastructure.Persistencia`
    (constituição, Princípio II);
  - nenhum tipo referencia assembly `Bank.*`;
  - identificadores tipados: entidades e referências entre agregados do `Domain` usam tipos que
    implementam `Bandeira.Api.Domain.Comum.IIdentificador<TSelf>`, nunca `Guid` cru (constituição,
    Restrições).
- [X] T008 Fixture `btst/Integracao/BandeiraFactory.cs`:
  - `WebApplicationFactory<Program>` com PostgreSQL 18 do Testcontainers (um contêiner por
    coleção);
  - emissores de teste `bank` e `outro`, cada um com uma chave;
  - `Bandeira:ChaveImpressao` de teste e um relógio ajustável próprio exposto
    (`btst/Apoio/RelogioAjustavel.cs`, um `TimeProvider` como o `RelogioAjustavel` dos testes do
    Bank);
  - clientes prontos: `ClienteBank`, `ClienteOutro` e `ClienteSemChave`.
- [X] T009 [P] `btst/Integracao/AutenticacaoTests.cs` (FR-011): sem `X-Api-Key` → `401`
  `application/problem+json`; chave errada → `401`; nenhuma linha gravada depois de um `401` com
  corpo válido; `/health` sem chave → `200`.
- [X] T010 [P] `btst/Integracao/RegistroCartaoTests.cs` (FR-003, FR-010):
  - `201` com `Location: /v1/cartoes/{cartaoId}` e o corpo `CartaoBandeira` do contrato;
  - mesma chave e mesmo corpo → `200` com o mesmo `cartaoId`, sem alterar nada;
  - mesma chave e corpo diferente → `422` `idempotencia-divergente`;
  - mesmo número com outra chave → `409` `numero-ja-registrado`;
  - `400` com `errors`: `rede` que não bate com o primeiro dígito (4 visa, 5 mastercard),
    `limiteTotal <= 0` ou com mais de 2 casas, `moeda` diferente de `BRL`, `validade` fora de
    `MM/AA`, sem `Idempotency-Key`;
  - cartão antigo (`limiteUtilizado` > 0 e `faturasEmAtraso` com 1 UUID) → `limite.disponivel`
    descontado e `inadimplente: true`;
  - `GET /v1/cartoes/{id}` → `200`; id desconhecido ou de outro emissor → `404`
    `cartao-nao-encontrado`.
- [X] T011 [P] `btst/Aplicacao/RegistrarCartaoTests.cs` e `ConsultarCartaoTests.cs` (Princípio VII),
  com dublês em `btst/Aplicacao/Dubles.cs`:
  - registro novo; repetição com o mesmo hash devolve o registro original;
  - hash divergente → erro `idempotencia-divergente`;
  - número de outro registro → `numero-ja-registrado`;
  - consulta de cartão de outro emissor → `cartao-nao-encontrado`.
- [X] T012 [P] `btst/Dominio/CartaoBandeiraTests.cs`: rede derivada do primeiro dígito;
  `limite_total > 0`; disponível = total − utilizado; `versao_limite` começa em 1 e só aumenta;
  registro com faturas em atraso deixa o cartão inadimplente.

### Bandeira: implementação

- [X] T013 Domínio em `bapi/Domain/` (data-model §2), com os campos de todas as tabelas para a
  migration única:
  - `Domain/Comum/IIdentificador.cs` (abstração própria para `readonly record struct` com `De` e,
    quando o id nasce aqui, `Novo(DateTimeOffset)` em UUIDv7; sem referência ao Shared Kernel do
    Bank);
  - `CartaoBandeiraId` e `AutorizacaoBandeiraId` (UUIDv7) e `FaturaEmissorId` (id da fatura no
    emissor, só `De`), com conversor do EF na Infrastructure;
  - `Rede`: `visa` | `mastercard`, gravada em `varchar(12)`;
  - `EstadoCartaoBandeira`: `Ativo` | `Bloqueado`, em `varchar(12)`;
  - `CartaoBandeira`:
    - `emissor` `varchar(30)`, `chave_registro` `uuid`, `hash_requisicao_registro` `varchar(64)`;
    - `impressao_numero` `varchar(64)` único, `ultimos_digitos` `char(4)`, `validade` `char(5)`
      (`MM/AA`);
    - `limite_total` `numeric(18,2)` `> 0`, e `limite_utilizado` `numeric(18,2)`, que "pode passar
      do total só por confirmação tardia";
    - `versao_limite` `bigint`, "+1 a cada mudança de `limite_utilizado`", e `criado_em`;
  - `AutorizacaoBandeira`:
    - identificação: `cartao_id` nulo "quando o número não é de cartão registrado", `emissor`,
      `chave_idempotencia`, `hash_requisicao` `varchar(64)`;
    - compra: `valor` `> 0`, `moeda` `char(3)` "só `BRL`", `estabelecimento` `varchar(120)`,
      `parcelas` `smallint` `>= 1`;
    - decisão: `resultado` `Aprovada`|`Recusada`, `motivo` `varchar(30)` "só na recusa",
      `codigo_autorizacao` `char(6)` "só na aprovação";
    - reserva: `estado` `Reservada`|`Confirmada`|`Desfeita` "só na aprovação", `reservada_ate`,
      `confirmada_em`, `criada_em`;
  - `FaturaEmAtraso` (`cartao_id`, `fatura_id`, `avisada_em`);
  - `PagamentoFatura` (`cartao_id`, `fatura_id`, `valor_liberado` `> 0`, `recebido_em`).

  O comportamento de autorização e de avisos entra nas fases das histórias.
- [X] T014 Persistência em `bapi/Infrastructure/Persistencia/`:
  - `BandeiraDbContext` com schema `bandeira` e uma configuração por tabela (`cartoes`,
    `autorizacoes`, `faturas_em_atraso`, `pagamentos_fatura`), com os tipos, checks e índices da
    T013;
  - únicos: (`emissor`, `chave_registro`), `impressao_numero` e (`emissor`, `chave_idempotencia`);
  - PKs compostas (`cartao_id`, `fatura_id`) nas duas tabelas de avisos;
  - migration `Inicial`;
  - aplicação na partida controlada por `Persistencia:AplicarMigracoesNaInicializacao`;
  - repositórios e unidade de trabalho que implementam as abstrações de
    `bapi/Application/Abstracoes/` (T019);
  - `Sql/Consultas/BloquearCartaoBandeira.sql` (`SELECT ... FOR UPDATE` por id, com cabeçalho
    citando a spec 025), carregado como recurso embutido: é o único controle de concorrência do
    limite (data-model §2, Princípio IV).
- [X] T015 [P] `bapi/Infrastructure/Seguranca/ImpressaoNumero.cs`: HMAC-SHA256 do número com
  `Bandeira:ChaveImpressao` (obrigatória, ≥ 32 bytes, validada na partida) e os 4 últimos dígitos.
  Testes em `btst/Infraestrutura/ImpressaoNumeroTests.cs`: determinística, muda com a chave e nunca
  contém o número.
- [X] T016 Autenticação em `bapi/Endpoints/Autenticacao/` (R11):
  - `EmissoresOptions` (`Autenticacao:Emissores`: lista de `{ Codigo, Chaves[] }`, validada na
    partida);
  - filtro em todas as rotas `/v1`: lê `X-Api-Key` e compara com `CryptographicOperations.FixedTimeEquals`
    sobre os bytes, contra todas as chaves;
  - o emissor reconhecido fica num `EmissorAtual` com escopo da requisição;
  - sem chave ou chave errada → `401` `ProblemDetails` antes de ler o corpo.
- [X] T017 Idempotência em `bapi/Application/Idempotencia/HashRequisicao.cs` (SHA-256 do corpo
  normalizado) e `bapi/Endpoints/CabecalhoIdempotencia.cs` (`Idempotency-Key` UUID obrigatório onde
  o contrato pede; ausente ou inválido → `400`).
- [X] T018 `bapi/Program.cs`:
  - Kestrel só HTTPS na porta 8443, com `Kestrel:Certificates:Default:Path` / `KeyPath`;
  - `ProblemDetails` com `type` `urn:bandeira:problema:<codigo>`, `title`, `status`, `detail` e
    `traceId` (RFC 9457), e validação `400` com `errors`;
  - JSON `camelCase`; `/openapi/v1.json` e `/scalar/v1` fora de `Production`;
  - `GET /health` sem autenticação, checando o banco;
  - OpenTelemetry com traces ASP.NET Core, medidor `Bandeira` e logs, exportação OTLP por
    `OTEL_EXPORTER_OTLP_ENDPOINT`;
  - `appsettings.json` sem segredos e `appsettings.Development.json` com padrões de desenvolvimento.
- [X] T019 Registro e consulta (FR-003, FR-010):
  - abstrações em `bapi/Application/Abstracoes/` (`ICartaoBandeiraRepositorio`,
    `IAutorizacaoBandeiraRepositorio`, `IAvisosRepositorio` e `IUnidadeDeTrabalho`), usadas pelos
    testes unitários dos casos de uso;
  - `bapi/Application/Cartoes/RegistrarCartao.cs` e `ConsultarCartao.cs`;
  - `bapi/Endpoints/CartoesEndpoints.cs` com `POST /v1/cartoes` e `GET /v1/cartoes/{cartaoId}`;
  - resposta `CartaoBandeira` com o bloco `limite` (`total`, `disponivel`, `moeda`, `versao`);
  - log só com `cartaoId`, rede e 4 últimos dígitos.

  Faz T009 a T012 passarem.
- [X] T020 [P] Exemplos de contrato em `ex/`, fiéis a [bandeira-api.md](contracts/bandeira-api.md):
  - registro e consulta: `registrar.criado`, `registrar.repetido`, `registrar.cartao-antigo`,
    `consultar.ok`, `consultar.nao-encontrado`;
  - autorização: `autorizar.aprovada`, `autorizar.recusada-limite`,
    `autorizar.recusada-nao-registrado`, `autorizar.recusada-inadimplencia`;
  - confirmação: `confirmar.ok`, `confirmar.tardia`;
  - avisos: `pagamento-fatura.aplicado`, `pagamento-fatura.repetido`,
    `pagamento-fatura.acima-do-utilizado`, `inadimplencia.marcada`,
    `inadimplencia.ignorada-fatura-paga`;
  - autenticação: `sem-chave.401`.
- [X] T021 Teste de contrato da bandeira em `btst/Contrato/ExemplosContratoTests.cs` (FR-034):
  - os `ex/*.json` entram no projeto como `<None Include="../../../../specs/025-bandeira-externa/contracts/exemplos/*.json" LinkBase="Exemplos" CopyToOutputDirectory="PreserveNewest" />`;
  - para cada exemplo: executa a `preparacao`, envia a `requisicao` e compara status, campos, tipos
    e valores fixos (variáveis só pelo formato);
  - lista `OperacoesHabilitadas` = `registrar`, `consultar`, `sem-chave`; as histórias acrescentam
    as suas.

### Bank: Shared Kernel

- [X] T022 [P] Testes de `TipoErro.Indisponivel` junto aos testes existentes de `ResultadoHttp` (em
  `ut/`): mapeia para `503`, `ProblemDetails` com `type`, `title` e `traceId`, e cabeçalho
  `Retry-After: 5`.
- [X] T023 `sk/Erro.cs`: `TipoErro.Indisponivel` e a fábrica correspondente. `skw/ResultadoHttp.cs`
  (e `api/ErrorHandling/ResultadoHttpExtensions.cs`, se o mapeamento passar por ele) devolve `503`
  com `Retry-After: 5` (R9). Faz T022 passar.
- [X] T024 [P] Testes de intervalos por assinatura (R7):
  - `ut/SharedKernel/AssinaturaDeEventosTests.cs`: `IntervalosNovaTentativaMs` opcional; quando
    presente, positivos e crescentes, senão `ArgumentException`;
  - `ut/Mensageria/TopologiaMensageriaTests.cs`: uma fila de espera por intervalo distinto da
    assinatura; sem intervalos próprios, as de hoje;
  - `ut/Mensageria/PoliticaNovaTentativaTests.cs`: usa os intervalos da assinatura e vai para a DLQ
    depois do último.
- [X] T025 `sk/Aplicacao/EntradaDeEventos.cs`: `AssinaturaDeEventos` ganha `IntervalosNovaTentativaMs`
  (`IReadOnlyList<int>?`, `init`, validado). `skm/Transporte/TopologiaMensageria.cs`,
  `ConsumidorEventos.cs`, `DespachanteOutbox.cs`, `TopologiaNaInicializacao.cs` e
  `PoliticaNovaTentativa.cs` usam `assinatura.IntervalosNovaTentativaMs ?? MensageriaOptions.IntervalosNovaTentativaMs`.
  Faz T024 passar; `it/TopologiaTests.cs` e `it/NovaTentativaEDlqTests.cs` seguem verdes.

### Bank: motivos novos

- [X] T026 [P] `ut/Application/Cartoes/ErrosCartoesTests.cs` (novo): os valores de `MotivoRecusa`
  são 1 a 7 com os nomes do R9; `ErrosCartoes.De(motivo)` devolve o `type` e o `TipoErro` da tabela
  do R9 (`ServicoPagamentoIndisponivel` → `Indisponivel`, os outros → `RegraDeNegocio`); `Titulos`
  cobre os sete.
- [X] T027 `mcac/MotivoRecusa.cs` (valores 4 a 7) e `mcac/ErrosCartoes.cs` (`PendenteRegistro`,
  `ServicoPagamentoIndisponivel`, `Bloqueado`, `RecusadaPelaBandeira`, títulos de
  [cartoes-api.md](contracts/cartoes-api.md)). Documentação de `IPagamentosCartoes.AutorizarAsync`
  conforme [contrato-publico-cartoes.md](contracts/contrato-publico-cartoes.md) (1.1.0). Faz T026
  passar.
- [X] T028 Cobranças aceita os motivos novos:
  - `ck_cobrancas_recusa_motivo` com os 7 nomes em
    `mco/Infrastructure/Persistencia/Configuracoes/CobrancaConfiguracao.cs`;
  - migration `MotivosBandeiraExterna`;
  - teste em `it/RestricoesCartoesTests.cs` (ou no teste de restrições de Cobranças) gravando cada
    motivo novo em `ultima_recusa_motivo` (`varchar(30)`: `ServicoPagamentoIndisponivel` tem 28
    caracteres).

### Bank: cliente da bandeira

- [X] T029 Abstração `mca/Application/Abstracoes/IBandeira.cs` e value object
  `mca/Domain/LimiteInformado.cs` (`Total`, `Disponivel`, `Versao`):
  - operações `RegistrarAsync`, `AutorizarAsync`, `ConfirmarAsync`,
    `InformarPagamentoFaturaAsync` e `InformarInadimplenciaAsync`;
  - resultados como uniões fechadas: `Aprovada`, `Recusada` (código bruto da bandeira,
    `cartaoBandeiraId` e `LimiteInformado` opcionais) e `Indisponivel` (causa), sem exceção para
    falha de rede;
  - pedidos com `ToString()` mascarado e sem CVV nem nome.
- [X] T030 [P] `ut/Infrastructure/Cartoes/BandeiraOptionsTests.cs` (R5, R10, FR-031a):
  - `Url` obrigatória, e `http://` rejeitado na validação;
  - `ChaveApi` obrigatória;
  - padrões: total 4,5 s, tentativa 2 s, 1 nova tentativa de 200 ms, circuito 50% / 30 s /
    mínimo 5 / pausa 15 s;
  - `CertificadoAc` opcional, mas, se informado, precisa ser um certificado legível;
  - `IntervalosNovaTentativaMs` padrão: 5 s, 30 s, 2 min, 10 min, 30 min e 1 h ×19.
- [X] T031 [P] `ut/Infrastructure/Cartoes/ClienteBandeiraTests.cs`, com `HttpMessageHandler` falso:
  - cada operação monta a rota, o `X-Api-Key`, o `Idempotency-Key` (quando o contrato pede) e o
    corpo `camelCase` com valores de 2 casas e `BRL`;
  - o número nunca vai na URL nem em cabeçalho;
  - `200 aprovada` e `200 recusada` são lidos (um motivo desconhecido é preservado);
  - `401`, `404`, `409`, `422`, `5xx`, JSON inválido e `HttpRequestException` viram
    `Indisponivel`, com a causa;
  - histograma `bank.cartoes.bandeira.duracao` com `operacao` e `resultado`.
- [X] T032 [P] Teste de contrato do Bank em `ut/Infrastructure/Cartoes/ExemplosContratoBandeiraTests.cs`
  (FR-034):
  - `ex/*.json` linkados no `ut/Bank.UnitTests.csproj` como na T021;
  - os pedidos serializados pelo `ClienteBandeira` batem com cada `requisicao` (rota, cabecalhos
    exigidos, corpo);
  - toda `resposta` é desserializada sem perda de campo.
- [X] T033 `mca/Infrastructure/Bandeira/BandeiraOptions.cs` (seção `Cartoes:Bandeira`), com
  validador, e os campos da T030, mais `IntervaloRegistroPendentes` (30 s) e
  `LoteRegistroPendentes` (50).
- [X] T034 `mca/Infrastructure/Bandeira/ContratoBandeira.cs` (records do contrato v1) e
  `mca/Infrastructure/Bandeira/ClienteBandeira.cs`, que implementa `IBandeira`. Métricas no
  `mca/Application/Observabilidade/MetricasCartoes.cs` (histograma `bank.cartoes.bandeira.duracao`,
  em segundos). Faz T031 e T032 passarem.
- [X] T035 `mca/Infrastructure/Bandeira/ValidacaoCertificadoBandeira.cs` (R10):
  - com `CertificadoAc`: `X509ChainPolicy` com `CustomTrustStore` e
    `TrustMode = X509ChainTrustMode.CustomRootTrust`, mais a verificação do nome do host;
  - sem AC: o repositório do sistema;
  - nunca aceita qualquer certificado;
  - um erro de TLS é registrado em log com o motivo (`SslPolicyErrors` e status da cadeia).
- [X] T036 Registro do cliente em `mca/ModuloCartoes.cs`, num método comum à API e ao Worker:
  - opções com `ValidateOnStart`;
  - `AddHttpClient<IBandeira, ClienteBandeira>` com `SocketsHttpHandler` e a validação da T035;
  - `AddResilienceHandler` (R5) com tempo total, nova tentativa (só falha transitória: rede, 408,
    429, 5xx e tempo esgotado; jitter), circuit breaker e tempo por tentativa;
  - registrado em `AddModuloCartoesApi` agora; o Worker entra na US1 (T057).
- [X] T037 Bandeira simulada dos testes do Bank:
  - `it/Bandeira/BandeiraSimulada.cs` é um `HttpMessageHandler` com estado, que segue o contrato:
    registra com idempotência, autoriza com reserva dentro do limite, confirma, aplica pagamento de
    fatura e inadimplência;
  - modos programáveis: fora do ar (`HttpRequestException`), atraso, status forçado, JSON inválido,
    motivo forçado e aprovação depois do tempo limite;
  - segura para chamadas concorrentes, com a decisão serializada por cartão (os testes de
    concorrência de pagamento dependem disso);
  - guarda as requisições recebidas, com cabeçalhos;
  - ligada como handler primário do `ClienteBandeira` em `it/BankApiFactory.cs`,
    `it/CartoesApiFactory.cs` e `it/BankWorkerFactory.cs`, com
    `Cartoes:Bandeira:Url=https://bandeira.teste` e uma chave de teste;
  - em `ut/Application/Cartoes/DublesCartoes.cs`, `BandeiraFalsa : IBandeira` programável.

### Entrega: Compose e CI

- [X] T038 `docker-compose.yml` (FR-033):
  - serviço `bandeira-postgres` (postgres:18, volume `bandeira-postgres-data`, healthcheck);
  - serviço `bandeira`:
    - build de `src/bandeira`, porta `8443:8443`, `depends_on: bandeira-postgres` saudável;
    - certificados montados só leitura de `${BANDEIRA_CERTS:-./docker/certs/bandeira}`;
    - `Autenticacao__Emissores__0__Codigo=bank` e a chave de desenvolvimento;
    - `Bandeira__ChaveImpressao` de desenvolvimento e OTLP para o `aspire-dashboard`;
    - healthcheck por HTTPS em `/health`;
  - `api` e `worker`:
    - `Cartoes__Bandeira__Url=https://bandeira:8443`, `Cartoes__Bandeira__ChaveApi` e
      `Cartoes__Bandeira__CertificadoAc` (AC montada só leitura);
    - **sem** `depends_on` da bandeira; o healthcheck da API e do Worker não consulta a bandeira
      (FR-033).
- [X] T039 `.github/workflows/ci.yml` (FR-034):
  - job `bandeira`: setup-dotnet por `global.json`, restore, build Release e
    `dotnet test --solution src/bandeira/Bandeira.slnx`;
  - no `frontend-e2e`, passo `./scripts/gerar-certificados-bandeira.sh` antes do
    `docker compose up`.

**Checkpoint**: `dotnet test` verde nas duas soluções; a bandeira sobe no Compose com HTTPS e
responde `401` sem chave; os fluxos do Bank continuam iguais.

---

## Phase 3: User Story 1 - Compra autorizada pela bandeira (Priority: P1) 🎯 MVP

**Goal**: a bandeira decide a compra (registrado → não bloqueado → sem inadimplência → limite), com
reserva e confirmação. O Bank confere os dados, registra o resultado e guarda só a cópia do limite.
O `AutorizadorBandeira` sai (FR-004 a FR-006, FR-016 a FR-018, FR-020, FR-022, FR-023, FR-026).

**Independent Test**: com um cartão ativo na bandeira simulada, `it/AutorizacaoBandeiraTests.cs`
cobre os cenários 1 a 5 da US1. Na bandeira, `AutorizacaoTests` e `ConcorrenciaAutorizacaoTests`
passam.

### Bandeira: testes da US1

- [X] T040 [P] [US1] `btst/Dominio/DecisaoAutorizacaoTests.cs`:
  - ordem da decisão: não registrado → bloqueado → inadimplência → limite;
  - `valor == disponivel` aprova;
  - a aprovação reserva (`limite_utilizado += valor`, `versao_limite + 1`, `reservada_ate` =
    criada + 14 min); a recusa não muda o limite;
  - a confirmação vai de `Reservada` para `Confirmada`, e repetir não tem efeito;
  - confirmar uma recusada é erro.
- [X] T041 [P] [US1] `btst/Integracao/AutorizacaoTests.cs` (FR-004, FR-005, FR-023):
  - aprovação com `codigoAutorizacao` de 6 alfanuméricos, `reservadaAte`, `cartaoId` e `limite`;
  - cada motivo do contrato; `cartao-nao-registrado` sem `cartaoId` e sem `limite`; validade
    diferente → `cartao-nao-registrado`; cartão de outro emissor → `cartao-nao-registrado`;
  - mesma chave → mesma resposta e limite consumido uma vez; corpo diferente → `422`;
  - `400` para `valor <= 0`, 3 casas, moeda ≠ `BRL`, `parcelas < 1` e número fora do formato;
  - confirmação: `200`, `404` `autorizacao-nao-encontrada`, `422` `autorizacao-recusada`.
- [X] T042 [P] [US1] `btst/Integracao/ConcorrenciaAutorizacaoTests.cs` (FR-006): 10 autorizações
  paralelas no mesmo cartão, com soma acima do disponível. A soma das aprovadas fica ≤ disponível e
  `limite_utilizado` = soma das aprovadas.

- [X] T043 [P] [US1] `btst/Aplicacao/AutorizarCompraTests.cs` e `ConfirmarAutorizacaoTests.cs`
  (Princípio VII), com os dublês de `btst/Aplicacao/Dubles.cs`:
  - o cartão é bloqueado antes da decisão;
  - mesma chave e mesmo hash → a decisão gravada, sem nova reserva; hash divergente → erro;
  - número não registrado → recusa `cartao-nao-registrado` sem cartão;
  - confirmação de id desconhecido → `autorizacao-nao-encontrada`; de recusada →
    `autorizacao-recusada`.

### Bandeira: implementação da US1

- [X] T044 [US1] Domínio em `bapi/Domain/`:
  - `MotivoRecusaBandeira`, com os códigos estáveis `cartao-nao-registrado`, `cartao-bloqueado`,
    `inadimplencia` e `limite-insuficiente`;
  - `CodigoAutorizacao` com geração aleatória de 6 alfanuméricos;
  - `CartaoBandeira.Decidir(valor)` e `Reservar`, e `AutorizacaoBandeira.Aprovar`, `Recusar` e
    `Confirmar`.

  Faz T040 passar.
- [X] T045 [US1] `bapi/Application/Autorizacoes/AutorizarCompra.cs`:
  - busca o cartão pela impressão do número e pelo emissor e o bloqueia com
    `BloquearCartaoBandeira.sql` (`FOR UPDATE`);
  - idempotência por (`emissor`, `chave_idempotencia`) com o hash do corpo;
  - grava a decisão.

  `ConfirmarAutorizacao.cs` faz a confirmação idempotente pelo id. Rotas em
  `bapi/Endpoints/AutorizacoesEndpoints.cs`: `POST /v1/autorizacoes` e
  `POST /v1/autorizacoes/{autorizacaoId}/confirmacao`. Métrica `bandeira.autorizacoes`
  (`resultado`, `motivo`). Faz T041, T042 e T043 passarem.
- [X] T046 [US1] Acrescentar `autorizar` e `confirmar` às `OperacoesHabilitadas` da T021, exceto
  `confirmar.tardia`, que entra na US2.

### Bank: testes da US1

- [X] T047 [P] [US1] `ut/Domain/Cartoes/CartaoTests.cs` (e `FaturaTests.cs`):
  - `Emitir` cria `PendenteRegistro` com a cópia igual ao total e `VersaoLimite = 0`;
  - `Ativar` só a partir de pendente, gravando `CartaoBandeiraId`, a cópia e `RegistradoEm`;
  - `AtualizarLimite` só aplica versão maior, e a cópia pode ficar negativa;
  - `AutorizacaoCartao.Aprovar` exige `AutorizacaoBandeiraId` e o código da bandeira;
    `CodigoRecusaBandeira` só existe com `RecusadaPelaBandeira`; toda autorização nova tem
    `OrigemDecisao = Bandeira`;
  - `Fatura.MarcarInadimplenciaAvisada` é idempotente;
  - saem os testes de `ConsumirLimite` e `LiberarLimite`.
- [X] T048 [P] [US1] `ut/Application/Cartoes/PagamentosCartoesTests.cs`, com a `BandeiraFalsa`:
  - dados que não conferem → `CartaoNaoAutorizado`, sem chamar a bandeira;
  - cartão pendente → `CartaoPendenteRegistro`, sem chamar a bandeira;
  - aprovação → compra na fatura com o código da bandeira, `AutorizacaoBandeiraId`, cópia
    atualizada e um `cartoes.compra-registrada` na saída de eventos;
  - recusas: `limite-insuficiente` → `LimiteInsuficiente`, `inadimplencia` → `FaturaVencida`,
    `cartao-bloqueado` → `CartaoBloqueado`, `cartao-nao-registrado` → `CartaoNaoAutorizado`;
  - código desconhecido → `RecusadaPelaBandeira`, com o código guardado;
  - a recusa com `limite` atualiza a cópia;
  - o pedido leva `parcelas = 1`, o estabelecimento e nenhum CVV ou nome;
  - `Idempotency-Key` = UUIDv5 de (`pagador`, `chave`): estável, e diferente entre pagadores.
- [X] T049 [P] [US1] `it/AutorizacaoBandeiraTests.cs` (novo; cenários da US1 pela API, com a
  `BandeiraSimulada`):
  - (1) R$ 1.000 disponíveis, cobrança de R$ 300 → aprovada com o código da simulada e
    `GET /api/v1/cartoes/meu` com `limiteDisponivel` 700;
  - (2) R$ 200 disponíveis, cobrança de R$ 300 → `422` `limite-cartao-insuficiente`, cobrança
    pendente com a recusa;
  - (3) dados de outro cartão → `422` `cartao-nao-autorizado`, e a simulada não recebe nada;
  - (4) mesma `Idempotency-Key` duas vezes → mesmo comprovante, e uma só reserva na simulada;
  - (5) cartão pendente → `422` `cartao-pendente-registro`, e a simulada não recebe nada.
- [X] T050 [P] [US1] Migração dos dados em `it/Migracao/BandeiraExternaMigracaoTests.cs`:
  - parte do schema de Cartões na `Inicial`, com um cartão com `limite_utilizado = 300` e
    `limite_total = 5000`, e aplica a `BandeiraExterna`;
  - o cartão fica `PendenteRegistro`, com `limite_disponivel_informado = 4700` e
    `versao_limite = 0`;
  - `registro_inicial_bandeira` fica com 300, e a coluna `limite_utilizado` some;
  - uma autorização **aprovada** gravada antes da migration (sem `autorizacao_bandeira_id`) continua
    lá, com `origem_decisao = 'Banco'`, e a migration não falha nos checks nem no trigger de
    imutabilidade;
  - uma autorização aprovada nova sem `autorizacao_bandeira_id` é rejeitada pelo check.
- [X] T051 [P] [US1] Contrato do evento `cartoes.compra-registrada` v1 em
  `ut/Mensageria/ContratoEventosTests.cs`: tipo, versão, campos e formato de
  [eventos-cartoes-bandeira.md](contracts/eventos-cartoes-bandeira.md); nenhum dado sensível.
- [X] T052 [P] [US1] Teste do consumo em `ut/Application/Cartoes/ConfirmarCompraNaBandeiraTests.cs`:
  - chama `ConfirmarAsync` com `autorizacaoBandeiraId`;
  - atualiza a cópia só com versão maior;
  - com `Indisponivel` lança exceção, para a nova tentativa da mensageria.

### Bank: implementação da US1

- [X] T053 [US1] Domínio de Cartões (data-model §1):
  - `mca/Domain/Cartao.cs`: `Estado`, `LimiteDisponivelInformado`, `VersaoLimite`,
    `RegistradoEm` e `CartaoBandeiraId`, mais `Emitir` (pendente), `Ativar` e `AtualizarLimite`;
    saem `LimiteUtilizado`, `ConsumirLimite` e `LiberarLimite`;
  - `mca/Domain/EstadoCartao.cs` (`PendenteRegistro`, `Ativo`) e `mca/Domain/CartaoBandeiraId.cs`
    (só `De`, sem `Novo`);
  - `mca/Domain/AutorizacaoCartao.cs`: `AutorizacaoBandeiraId`, código recebido,
    `CodigoRecusaBandeira` ("varchar(40) null", só com `RecusadaPelaBandeira`) e `OrigemDecisao`
    (`mca/Domain/OrigemDecisao.cs`: `Banco` para o histórico, `Bandeira` para as novas);
  - `mca/Domain/CodigoAutorizacao.cs` perde o `Novo()` (o arquivo sai se ficar sem uso);
  - `AutorizadorBandeira` sai de `mca/Domain/Bandeira.cs`;
  - `mca/Domain/Fatura.cs`: `InadimplenciaAvisadaEm` e `MarcarInadimplenciaAvisada(agora)`;
  - `mca/Domain/RegistroInicialBandeira.cs` (`CartaoId`, `LimiteUtilizado` "`>= 0`", e `Abater`,
    que lança exceção se ficar negativo).

  Faz T047 passar.
- [X] T054 [US1] Persistência de Cartões:
  - `CartaoConfiguracao.cs`:
    - `estado` `varchar(20)` com check `PendenteRegistro`|`Ativo`;
    - `limite_disponivel_informado` `numeric(18,2)` e `versao_limite` `bigint`;
    - `registrado_em` `timestamptz null` e `cartao_bandeira_id` `uuid null` único;
    - checks `(estado = 'Ativo') = (registrado_em IS NOT NULL)` e
      `(estado = 'Ativo') = (cartao_bandeira_id IS NOT NULL)`;
  - `AutorizacaoCartaoConfiguracao.cs`:
    - check de `motivo` com os 7 nomes;
    - `autorizacao_bandeira_id` `uuid null` e `codigo_recusa_bandeira` `varchar(40) null`;
    - `origem_decisao` `varchar(10)` com check `Banco`|`Bandeira`;
    - checks `autorizacao_bandeira_id IS NULL OR resultado = 'Aprovada'` e
      `resultado <> 'Aprovada' OR origem_decisao = 'Banco' OR autorizacao_bandeira_id IS NOT NULL`
      (data-model §1, "Autorizações antigas");
  - `FaturaConfiguracao.cs`: `inadimplencia_avisada_em` `timestamptz null` e o índice parcial
    `(vencimento) WHERE paga_em IS NULL AND inadimplencia_avisada_em IS NULL AND liberada_em IS NOT NULL`;
  - `RegistroInicialBandeiraConfiguracao.cs` (nova: PK `cartao_id`, check `limite_utilizado >= 0`);
  - `mca/Infrastructure/Persistencia/Sql/Consultas/BloquearCartao.sql`: sai `limite_utilizado`;
    entram `estado`, `limite_disponivel_informado`, `versao_limite`, `registrado_em` e
    `cartao_bandeira_id` (todas as colunas mapeadas de `Cartao`);
  - `CartoesDbContext`, `CartaoRepositorio`, `ICartaoRepositorio` e `SqlCartoes` ajustados.
- [X] T055 [US1] Migration `BandeiraExterna` em Cartões, gerada e depois reordenada:
  - adiciona as colunas com padrão e cria `registro_inicial_bandeira`;
  - `origem_decisao` entra com padrão `'Banco'` (`ADD COLUMN ... DEFAULT` não dispara o trigger de
    imutabilidade) e o padrão passa a `'Bandeira'` em seguida;
  - `mca/Infrastructure/Persistencia/Sql/Procedures/MigrarCartoesParaBandeira.sql` (lido pela
    migration, como `ProtegerRegistrosDeCartao.sql`, com cabeçalho citando a spec 025) preenche os
    dados: cópia = total − utilizado, `versao_limite = 0`, `estado = 'PendenteRegistro'` e
    `INSERT INTO registro_inicial_bandeira` para todos os cartões existentes;
  - só então remove `limite_utilizado` e cria os checks de coerência.

  `has-pending-model-changes` limpo. Faz T050 passar.
- [X] T056 [US1] `mca/Application/Cartoes/PagamentosCartoes.cs`: `AutorizarAsync` reescrito no
  fluxo do R4:
  1. confere os dados;
  2. recusa local para cartão pendente;
  3. bloqueia o cartão;
  4. chama `IBandeira.AutorizarAsync` com UUIDv5 de (`pagador`, `chave`), num namespace fixo
     documentado no código;
  5. recusa → `AutorizacaoCartao.Recusar` com o motivo traduzido por
     `mca/Application/Bandeira/TraducaoMotivos.cs`, e cópia atualizada se vier `limite`;
  6. aprovação → `AutorizacaoCartao.Aprovar`, compra na fatura, `cartao.AtualizarLimite` e
     `CompraRegistradaV1` gravado pela `ISaidaDeEventos` na unidade de quem chama (como
     `cobranca.paga` em Cobranças).

  O tipo do evento fica em `mca/Application/Bandeira/Eventos/CompraRegistradaV1.cs`
  (`cartoes.compra-registrada`, v1). `mca/Application/Faturas/PagarFatura.cs` deixa de chamar
  `LiberarLimite`: a liberação volta pelo aviso na US4. Faz T048, T049 e T051 passarem.
- [X] T057 [US1] Confirmação pelo Worker (FR-020, R7):
  - caso de uso `mca/Application/Bandeira/ConfirmarCompraNaBandeira.cs`;
  - leitura e manipulador em `mca/Infrastructure/Mensageria/LeitorCompraRegistrada.cs` e
    `ManipuladorCompraRegistrada.cs`;
  - `mca/Infrastructure/Mensageria/NomesConsumidores.cs` e
    `mca/Infrastructure/Mensageria/AssinaturasCartoes.cs`: consumidor
    `cartoes.bandeira.compra-registrada`, fila `cartoes.bandeira.compra-registrada.fila`, routing
    key `cartoes.compra-registrada`, intervalos de `Cartoes:Bandeira:IntervalosNovaTentativaMs`;
  - `AddModuloCartoesWorker` registra o cliente da bandeira (T036) e `AddEntradaDeEventos`;
  - `wrk/Modulos/RegistroModulos.cs` ajustado se for preciso.

  Faz T052 passar.
- [X] T058 [P] [US1] `it/AvisosBandeiraTests.cs` (novo; Worker + RabbitMQ + simulada):
  - uma compra aprovada leva à confirmação na simulada, com a cópia atualizada;
  - reentregar a mesma mensagem não gera nova confirmação efetiva;
  - a assinatura cria uma fila de espera por intervalo distinto.
- [X] T059 [US1] Leitura do cartão:
  - `mca/Application/Cartoes/ObterMeuCartao.cs` e `mca/Endpoints/CartoesEndpoints.cs` devolvem
    `limiteDisponivel` da cópia e `estado` (`"pendente-registro"` | `"ativo"`), compatíveis com
    [cartoes-api.md](contracts/cartoes-api.md);
  - `MetricasCartoes` sem o limite utilizado.
- [X] T060 [US1] Ajustar os testes existentes que montam cartões ou dependem do limite local:
  - unitários: `ut/Application/Cartoes/CartoesDeTeste.cs`, `DublesCartoes.cs`,
    `PagarFaturaTests.cs` e `ut/Application/Cobrancas/PagarCobrancaTests.cs`;
  - domínio: `ut/Domain/Cartoes/DadosDeCartaoTests.cs`;
  - integração: `it/PagamentoCobrancaTests.cs`, `it/ConcorrenciaPagamentoTests.cs`,
    `it/RestricoesCartoesTests.cs`, `it/CartoesTests.cs`, `it/FaturasTests.cs`,
    `it/PagamentoFaturaTests.cs` e `it/ApiCartoes.cs`.

  Os ajudantes criam o cartão já ativo, registrado na simulada. As asserções de comportamento ficam.
- [X] T061 [US1] Arquitetura do Bank: `arq/` verde com a lista de exceções vazia (o
  `ClienteBandeira` fica na Infrastructure e o `IBandeira` na Application).

**Checkpoint**: compras decididas pela bandeira (simulada nos testes); suítes verdes. O e2e do
Compose depende do registro da US3 para ter cartões ativos (ver Dependencies).

---

## Phase 4: User Story 2 - Bandeira fora do ar não aprova compras nem derruba o banco (Priority: P1)

**Goal**: toda falha vira `ServicoPagamentoIndisponivel` (`503`, `Retry-After: 5`) dentro do
orçamento, o circuito corta a espera e a bandeira desfaz sozinha as reservas não confirmadas
(FR-007, FR-019, FR-021, FR-027, FR-028).

**Independent Test**: `it/BandeiraIndisponivelTests.cs` e `it/BandeiraForaDoArIsolamentoTests.cs`
no Bank e `btst/Integracao/ExpiracaoReservaTests.cs` na bandeira.

### Testes da US2

- [X] T062 [P] [US2] `btst/Integracao/ExpiracaoReservaTests.cs`, com o `RelogioAjustavel`:
  - uma reserva não confirmada é desfeita pela rotina depois dos 14 min (limite de volta em até
    15 min, SC-006): limite devolvido,
    `versao_limite + 1` e métrica `bandeira.reservas.expiradas`;
  - uma confirmada não é desfeita;
  - uma confirmação depois de desfeita → `200` com `tardia: true`, consumindo de novo mesmo com o
    disponível negativo, e métrica `bandeira.confirmacoes.tardias`.
- [X] T063 [P] [US2] `btst/Aplicacao/ExpirarReservasTests.cs` (Princípio VII): só as reservas com
  `reservada_ate < agora`, em lotes do tamanho configurado, cada uma com o cartão bloqueado;
  confirmada ou já desfeita não muda.
- [X] T064 [P] [US2] `ut/Application/Cartoes/PagamentosCartoesTests.cs`:
  - `Indisponivel` → `Recusada` `ServicoPagamentoIndisponivel`, sem compra, sem evento e com a cópia
    intacta;
  - `cartaoId` da resposta diferente do `CartaoBandeiraId` guardado → idem, com log de erro;
  - nenhum caminho lança exceção por falha da bandeira.
- [X] T065 [P] [US2] `it/BandeiraIndisponivelTests.cs` (simulada; no teste, pausa do circuito de
  1 s):
  - (1) fora do ar → `503` `servico-pagamento-indisponivel` com `Retry-After: 5`, cobrança
    pendente com a recusa registrada e nenhuma compra na fatura;
  - (2) atraso acima do tempo limite → resposta em ≤ 5 s, medida com `Stopwatch`;
  - (3) depois de 5 falhas o circuito abre: a resposta vem em < 1 s sem requisição na simulada, e
    depois da pausa volta a consultar e aprova sem reiniciar;
  - `500`, `401` e JSON inválido → `503`, nunca aprovação;
  - mesma `Idempotency-Key` depois de um `503`, com a simulada de volta → aprovada (FR-021);
  - aprovação depois do tempo limite → recusa no Bank e nenhum `cartoes.compra-registrada`, então
    a reserva fica para a expiração.
- [X] T066 [P] [US2] `it/BandeiraForaDoArIsolamentoTests.cs` (FR-028, SC-003): com a simulada fora
  do ar, transferência, extrato, `GET /api/v1/cartoes/meu` (cópia), lista de faturas e pagamento de
  fatura dão o mesmo resultado de antes.

### Implementação da US2

- [X] T067 [US2] Bandeira:
  - `AutorizacaoBandeira.Desfazer` e `ConfirmarTardia` no domínio;
  - `bapi/Application/Autorizacoes/ExpirarReservas.cs`, que desfaz em lotes as reservas com
    `reservada_ate < agora`, cada uma com o cartão bloqueado por `BloquearCartaoBandeira.sql`;
  - `bapi/Infrastructure/Expiracao/ExpiracaoReservasHospedada.cs` (`BackgroundService`,
    `Bandeira:Expiracao:Intervalo` 60 s, `Bandeira:Expiracao:Lote` 100);
  - métricas `bandeira.reservas.expiradas` e `bandeira.confirmacoes.tardias`;
  - `confirmar.tardia` passa a fazer parte das `OperacoesHabilitadas`.

  Faz T062 e T063 passarem.
- [X] T068 [US2] Bank:
  - `PagamentosCartoes` trata `Indisponivel` e o `cartaoId` divergente (T064);
  - `mco/Application/Cobrancas/PagarCobranca.cs` grava a recusa `ServicoPagamentoIndisponivel` e
    devolve o `Erro` `Indisponivel` (`503` pelo `ResultadoHttp`), sem marcar a chave como
    resultado final (R9);
  - `mca/Endpoints/ProblemasCartoes.cs` e o OpenAPI de Cobranças documentam o `503`.

  Faz T064 a T066 passarem.

**Checkpoint**: com a bandeira fora, nenhuma compra é aprovada e o resto do banco funciona.

---

## Phase 5: User Story 3 - Cartão registrado na bandeira com o limite escolhido (Priority: P2)

**Goal**: o cliente escolhe o limite; o cartão nasce pendente, é registrado na hora ou pela rotina
do Worker, e os cartões antigos são registrados com o consumo e a inadimplência que tinham (FR-012
a FR-015).

**Independent Test**: `it/RegistroBandeiraTests.cs` (cenários 1 a 6 da US3) e o e2e do Compose com
cartões ativos.

### Testes da US3

- [X] T069 [P] [US3] `ut/Application/Cartoes/CartoesOptionsTests.cs`: `LimiteMinimo` (100,00),
  `LimiteMaximo` (5.000,00) e `LimitePadrao` (5.000,00), com mínimo ≤ padrão ≤ máximo, todos > 0
  e no máximo 2 casas.
- [X] T070 [P] [US3] `ut/Application/Cartoes/SolicitarCartaoTests.cs`:
  - `limite` fora da faixa ou com 3 casas → erro de validação no campo `limite`; sem `limite` → o
    padrão;
  - o cartão é gravado pendente antes da chamada;
  - a bandeira confirma → ativo, com o id e a cópia;
  - a bandeira falha → resultado de sucesso com o cartão pendente;
  - o pedido leva `Idempotency-Key = CartaoId`, número derivado, rede, validade, `limiteUtilizado = 0`
    e `faturasEmAtraso = []`, sem CVV nem nome.
- [X] T071 [P] [US3] `ut/Application/Cartoes/RegistrarCartoesPendentesTests.cs`:
  - registra até 50 por rodada, um por vez, com o cartão bloqueado;
  - cartão antigo: o pedido leva o `limite_utilizado` de `registro_inicial_bandeira` e as faturas
    vencidas não pagas; na mesma transação da ativação, a linha de registro inicial é apagada e as
    faturas recebem `inadimplencia_avisada_em`;
  - `Indisponivel` encerra a rodada sem exceção;
  - `409`/`422` gera log de erro e a rodada segue com o próximo;
  - cartão já ativo (corrida com a API) é ignorado.
- [X] T072 [P] [US3] `it/RegistroBandeiraTests.cs` (simulada):
  - (1) `POST /api/v1/cartoes` `{ "bandeira": "001", "limite": 2000.00 }` → `201` ativo, com
    `limiteDisponivel` 2000 e o mesmo limite na simulada;
  - (2) simulada fora do ar → `201` com `estado = "pendente-registro"`;
  - (3) a simulada volta e a rotina do Worker (intervalo de 1 s no teste) ativa o cartão em até
    3 intervalos, com o tempo medido no teste (SC-005: até 5 min com o intervalo padrão de 30 s);
  - (4) limite 50,00, 10.000,00 ou 100,001 → `400` no campo `limite`;
  - (5) resposta perdida (a simulada registra e falha a resposta) → a nova tentativa recebe o mesmo
    id;
  - Mastercard: solicitação com o código de bandeira Mastercard do Bank, registrada com
    `rede = "mastercard"` (FR-002);
  - (6) cartão antigo preparado por SQL (pendente, com `registro_inicial_bandeira` e uma fatura
    vencida) → registrado com `limiteUtilizado` e `faturasEmAtraso`;
  - `GET /api/v1/cartoes/limites` → faixa e padrão; `401` sem token; `403` sem a policy PF.
- [X] T073 [P] [US3] `it/ContratoHttpCartoesTests.cs` e `it/OpenApiTests.cs`: as mudanças são
  compatíveis com `it/Contratos/openapi-cartoes.main.json` (`limite` opcional, `estado` novo, rota
  `/limites` nova) (FR-036).

### Implementação da US3

- [X] T074 [US3] `mca/Application/Cartoes/CartoesOptions.cs` e o validador: `LimiteMinimo`,
  `LimiteMaximo` e `LimitePadrao`. Faz T069 passar.
- [X] T075 [US3] `mca/Application/Cartoes/SolicitarCartao.cs` (R6):
  - valida o `limite` e grava o cartão pendente (commit);
  - chama `IBandeira.RegistrarAsync` fora da transação;
  - com sucesso, ativa numa segunda transação curta, com o cartão bloqueado (ignora se já estiver
    ativo).

  Faz T070 passar.
- [X] T076 [US3] Rotina de pendentes:
  - `mca/Application/Bandeira/RegistrarCartoesPendentes.cs`;
  - `ICartaoRepositorio.ListarPendentesAsync(lote)` e a leitura de `registro_inicial_bandeira`;
  - `IFaturaRepositorio.ListarVencidasNaoPagasAsync(cartaoId, hoje)`;
  - SQL puro, se preciso, em `mca/Infrastructure/Persistencia/Sql/Consultas/`, com cabeçalho;
  - `mca/Infrastructure/Bandeira/RegistroPendentesHospedado.cs` (`BackgroundService` com
    `IntervaloRegistroPendentes`, um escopo por rodada e span na fonte de processamento).

  Faz T071 passar.
- [X] T077 [US3] Worker:
  - `AddModuloCartoesWorker` registra `ChaveCartoesOptions`, `IDadosCartao` (`DadosCartaoHmac`) e
    a rotina de pendentes;
  - `docker-compose.yml` passa a chave de derivação de cartões ao `worker` (R6);
  - a configuração de desenvolvimento do Worker é ajustada.
- [X] T078 [US3] `mca/Endpoints/CartoesEndpoints.cs`: `limite` opcional na requisição de
  `POST /api/v1/cartoes` e `GET /api/v1/cartoes/limites` (sessão + policy PF, resposta
  `{ minimo, maximo, padrao, moeda }`), documentados no OpenAPI. Faz T072 e T073 passarem.
- [X] T079 [US3] e2e com a bandeira real: `fe/e2e/apoioCartao.ts` solicita o cartão e espera o
  estado `ativo` antes de seguir. `cartao.spec.ts`, `pagamento.spec.ts`, `cobrancas.spec.ts`,
  `faturas.spec.ts` e `comprovante.spec.ts` verdes com `docker compose up`.

**Checkpoint**: registro na hora ou pela rotina; o ambiente completo funciona de ponta a ponta.

---

## Phase 6: User Story 4 - Pagamento de fatura e inadimplência avisados à bandeira (Priority: P2)

**Goal**: o pagamento de fatura libera o limite e o vencimento marca a inadimplência, pelo outbox,
uma vez por fatura e com a bandeira fora do ar no momento (FR-008, FR-009, FR-024, FR-025).

**Independent Test**: os cenários 1 a 5 da US4 em `it/AvisosBandeiraTests.cs` e os da bandeira em
`btst/Integracao/AvisosTests.cs`.

### Testes da US4

- [X] T080 [P] [US4] `btst/Integracao/AvisosTests.cs`:
  - pagamento de fatura libera o valor; repetido N vezes → `repetido: true`, liberado uma vez só
    (SC-004);
  - valor acima do utilizado → `422` `liberacao-acima-do-utilizado`, sem gravar nada;
  - inadimplência → `efeito: "marcada"`, e as autorizações são recusadas com `inadimplencia`;
    repetida → `"repetida"`;
  - inadimplência de fatura já paga → `"ignorada-fatura-paga"`, com o cartão adimplente (ordem
    trocada);
  - o pagamento da fatura em atraso tira a inadimplência e volta a autorizar dentro do limite;
  - cartão desconhecido ou de outro emissor → `404`.
- [X] T081 [P] [US4] `btst/Aplicacao/RegistrarAvisosTests.cs` (Princípio VII), com dublês:
  - `RegistrarPagamentoFatura` e `RegistrarInadimplencia` bloqueiam o cartão antes de mudar o
    limite;
  - repetição pela (`cartao_id`, `fatura_id`) sem novo efeito;
  - valor acima do utilizado → erro sem gravar;
  - inadimplência de fatura já paga é ignorada.
- [X] T082 [P] [US4] `ut/Application/Cartoes/PagarFaturaTests.cs`:
  - cartão ativo → `cartoes.fatura-paga` com `valorLiberado` = total das compras, sem juros;
  - cartão antigo pendente → abate `registro_inicial_bandeira` na mesma transação, sem evento;
  - nunca chama a bandeira.
- [X] T083 [P] [US4] `ut/Application/Cartoes/ProcessarCartoesDoDiaTests.cs`: uma fatura vencida não
  paga de cartão ativo gera um `cartoes.fatura-vencida` e preenche `inadimplencia_avisada_em`; a
  segunda rodada não repete; cartão pendente não gera.
- [X] T084 [P] [US4] `ut/Application/Cartoes/AvisosBandeiraTests.cs`:
  - `InformarPagamentoFatura` e `InformarInadimplencia` chamam a bandeira com
    `Idempotency-Key = faturaId` e atualizam a cópia por versão;
  - `Indisponivel` → exceção, para a nova tentativa;
  - `422` `liberacao-acima-do-utilizado` → exceção, com log de erro e métrica.
- [X] T085 [P] [US4] Contrato dos eventos `cartoes.fatura-paga` v1 e `cartoes.fatura-vencida` v1 em
  `ut/Mensageria/ContratoEventosTests.cs`.
- [X] T086 [P] [US4] `it/AvisosBandeiraTests.cs` (cenários da US4; intervalos curtos no teste):
  - (1) pagar a fatura de R$ 800 → limite liberado na simulada e em `GET /api/v1/cartoes/meu`;
  - (2) reentregar a mesma mensagem → limite inalterado;
  - (3) simulada fora do ar no pagamento → pagamento concluído; o aviso chega quando ela volta;
  - (4) fatura vencida pela rotina diária → inadimplência na simulada; pagamento de cobrança →
    `422` `cartao-bloqueado-fatura-vencida`;
  - (5) pagar as faturas vencidas → volta a aprovar.

### Implementação da US4

- [X] T087 [US4] Bandeira:
  - `bapi/Application/Avisos/RegistrarPagamentoFatura.cs`: grava em `pagamentos_fatura`, apaga a
    fatura de `faturas_em_atraso` e faz `limite_utilizado -= valor`, com o cartão bloqueado;
  - `bapi/Application/Avisos/RegistrarInadimplencia.cs`: ignora fatura já paga;
  - `bapi/Endpoints/AvisosEndpoints.cs`: `POST /v1/cartoes/{cartaoId}/pagamentos-fatura` e
    `/inadimplencias`;
  - métrica `bandeira.avisos` (`tipo`, `repetido`);
  - `pagamento-fatura` e `inadimplencia` passam a fazer parte das `OperacoesHabilitadas`.

  Faz T080 e T081 passarem.
- [X] T088 [US4] Eventos `mca/Application/Bandeira/Eventos/FaturaPagaV1.cs` e `FaturaVencidaV1.cs`:
  - `mca/Application/Faturas/PagarFatura.cs`: cartão ativo grava `cartoes.fatura-paga`; cartão
    antigo pendente abate `registro_inicial_bandeira`;
  - `mca/Application/Processamento/ProcessarCartoesDoDia.cs`: gera `cartoes.fatura-vencida` só para
    cartões ativos, pelo índice parcial, e chama `MarcarInadimplenciaAvisada`.

  Faz T082, T083 e T085 passarem.
- [X] T089 [US4] Consumo:
  - casos de uso `mca/Application/Bandeira/InformarPagamentoFatura.cs` e `InformarInadimplencia.cs`;
  - leitores e manipuladores em `mca/Infrastructure/Mensageria/`;
  - assinaturas `cartoes.bandeira.fatura-paga` e `cartoes.bandeira.fatura-vencida` em
    `AssinaturasCartoes.cs`, registradas no Worker.

  Faz T084 e T086 passarem.

**Checkpoint**: o limite volta com o pagamento e a inadimplência bloqueia compras, com a bandeira
fora do ar ou não.

---

## Phase 7: User Story 5 - Diagnóstico da integração com a bandeira (Priority: P3)

**Goal**: um trace do Bank até a bandeira, as métricas de latência, recusas e circuito, nenhum
número completo ou CVV em telemetria, só HTTPS confiável e só o Bank chamando (FR-011, FR-029 a
FR-032).

**Independent Test**: os testes abaixo e o roteiro 7 do [quickstart](quickstart.md).

### Testes da US5

- [X] T090 [P] [US5] `it/RastreamentoBandeiraTests.cs`: a requisição recebida pela simulada num
  pagamento com cartão tem `traceparent` com o trace id da requisição do pagamento. Num aviso, a
  chamada do Worker continua o trace que veio pelo outbox. Na bandeira, `btst/Integracao/RastreamentoTests.cs`:
  o span do servidor é filho do `traceparent` recebido.
- [X] T091 [P] [US5] `it/MetricasBandeiraTests.cs` (como `it/MetricasCobrancasTests.cs`):
  - `bank.cartoes.bandeira.duracao` com `operacao` e `resultado`;
  - `bank.cobrancas.autorizacoes` com o código `servico-pagamento-indisponivel`;
  - eventos do circuit breaker no medidor `Polly`.

  Na bandeira, `btst/Integracao/MetricasTests.cs`: `bandeira.autorizacoes`,
  `bandeira.reservas.expiradas`, `bandeira.confirmacoes.tardias` e `bandeira.avisos`.
- [X] T092 [P] [US5] `it/DadosSensiveisBandeiraTests.cs` (como `it/DadosSensiveisTelemetriaTests.cs`,
  SC-008):
  - fluxo de solicitar, pagar aprovado, recusado e indisponível, mais um aviso;
  - captura logs, spans e métricas da API e do Worker;
  - nem o número completo nem o CVV aparecem, e `X-Api-Key` também não.

  Na bandeira, `btst/Integracao/DadosSensiveisTests.cs`: o número completo não aparece em logs e
  spans.
- [X] T093 [P] [US5] `it/TlsBandeiraTests.cs` (R13, FR-031a):
  - gera uma AC e um certificado de servidor com `CertificateRequest` e sobe um Kestrel mínimo do
    teste em HTTPS, que registra se recebeu corpo (o Bank não referencia a bandeira);
  - AC configurada → sucesso;
  - outra AC → `Indisponivel` e nenhum corpo recebido;
  - certificado vencido assinado pela AC configurada → `Indisponivel`, nenhum corpo recebido e o
    motivo do erro de TLS no log;
  - URL `http://` → a validação das opções falha na partida.
- [X] T094 [P] [US5] `btst/Integracao/AutenticacaoTests.cs`: uma chave válida de outro emissor não
  enxerga os cartões do `bank` (`404`) e não colide nas chaves de idempotência.

### Implementação da US5

- [X] T095 [US5] Telemetria do Bank:
  - `api/Observability/TelemetryExtensions.cs` com `.AddMeter("Polly")`;
  - `wrk/Observability/TelemetriaWorker.cs` com `AddHttpClientInstrumentation()` (traces e
    métricas), `.AddMeter(ModuloCartoes.NomeMedidor)` e `.AddMeter("Polly")`;
  - o log do `HttpClient` não registra cabeçalhos (`X-Api-Key` redigido) nem corpo;
  - `401` da bandeira gera log de erro "credencial rejeitada pela bandeira" e o resultado
    `indisponivel` na métrica.

  Faz T090 a T092 passarem.
- [X] T096 [US5] Bandeira:
  - logs estruturados só com `cartaoId`, rede e 4 últimos dígitos;
  - DTO de autorização e de registro com `ToString()` mascarado;
  - nada de corpo HTTP em log;
  - spans com atributos sem o número.

  Faz a parte da bandeira da T090 a T092 passar.

**Checkpoint**: operação e segurança verificadas por teste nos dois serviços.

---

## Phase 8: User Story 6 - Telas do cartão com os novos estados e motivos (Priority: P3)

**Goal**: escolher o limite, ver o cartão pendente e entender cada recusa nova, no desktop e no
celular (FR-035, R14).

**Independent Test**: `npm test` e `npm run e2e` (desktop e mobile), mais o roteiro 8 do
[quickstart](quickstart.md).

### Testes da US6

- [X] T097 [US6] Regenerar `fe/src/api/schema.d.ts` com `npm run api:tipos`, com a API local
  atualizada.
- [X] T098 [P] [US6] `fe/src/api/errosCartao.test.ts`, com mensagem e próxima ação para:
  - `cartao-pendente-registro` (422);
  - `cartao-bloqueado` (422);
  - `recusada-pela-bandeira` (422);
  - `servico-pagamento-indisponivel` (503), com a ação "Tentar de novo".
- [X] T099 [P] [US6] `fe/src/paginas/cartao/SolicitarCartao.test.tsx` (novo):
  - a faixa vem de `GET /api/v1/cartoes/limites` e o padrão vem preenchido;
  - validação local de mínimo, máximo e centavos;
  - o erro do servidor aparece no campo `limite`;
  - o `limite` vai no corpo.
- [X] T100 [P] [US6] `fe/src/paginas/cartao/Cartao.test.tsx`: `estado = "pendente-registro"` mostra o
  aviso de que o cartão está sendo registrado e não pode ser usado; o limite disponível negativo
  aparece formatado.
- [X] T101 [P] [US6] `fe/src/paginas/cobrancas/PagarCobranca.test.tsx`: cada motivo novo mostra a
  sua mensagem; no `503`, "Tentar de novo" reenvia com a mesma `Idempotency-Key`.

### Implementação da US6

- [X] T102 [US6] `fe/src/api/erros.ts`: mensagens e próximas ações dos quatro `type` novos. Faz T098
  passar.
- [X] T103 [US6] `fe/src/paginas/cartao/SolicitarCartao.tsx`: campo de limite em reais, com a faixa
  e a validação local; o servidor continua sendo a fonte da regra. Faz T099 passar.
- [X] T104 [US6] `fe/src/paginas/cartao/Cartao.tsx` (e `Cartao.module.css`): aviso de cartão
  pendente; limite da cópia. Faz T100 passar.
- [X] T105 [US6] `fe/src/paginas/cobrancas/PagarCobranca.tsx` e `ComprovanteCartao.tsx`: mensagens
  dos motivos novos e "Tentar de novo" no `503`, com a mesma chave. Faz T101 passar.
- [X] T106 [US6] e2e:
  - `fe/e2e/telasCartao.spec.ts` e `fe/e2e/responsividade.spec.ts`: solicitação com escolha de
    limite e erro de validação no campo, em desktop e 390 px;
  - o pendente e o `503` ficam nos testes de componente e na validação manual, porque exigiriam
    parar a bandeira no e2e.

**Checkpoint**: telas novas validadas nas duas larguras.

---

## Phase 9: Polish & Cross-Cutting Concerns

- [X] T107 [P] `docs/desenvolvimento.md`:
  - gerar os certificados e subir a bandeira;
  - variáveis `Cartoes__Bandeira__*`, `Autenticacao__Emissores__*` e `Bandeira__ChaveImpressao`;
  - user-secrets fora do Compose;
  - rodar `dotnet test --solution src/bandeira/Bandeira.slnx`;
  - o Scalar da bandeira.
- [X] T108 [P] `docs/integracao-servicos-externos.md` (novo), com link em `docs/extracao-de-modulo.md`:
  - contrato HTTP versionado com exemplos compartilhados;
  - resiliência (tempo limite, nova tentativa só idempotente, circuito);
  - reserva com confirmação pelo outbox e intervalos longos por assinatura;
  - TLS com AC própria e chave de API por emissor;
  - trace ponta a ponta;
  - o que muda ao extrair um módulo para serviço.
- [X] T109 [P] Conferir `contracts/` contra a implementação: o que divergiu é corrigido no código, ou
  no contrato com justificativa no commit. `ex/` continua sendo a única fonte comum.
- [ ] T110 Verificação final:
  - `dotnet test --solution src/backend/Bank.slnx` e `dotnet test --solution src/bandeira/Bandeira.slnx`;
  - `cd src/frontend; npm run lint; npm run typecheck; npm test; npm run e2e`;
  - `has-pending-model-changes` limpo em Cartões, Cobranças e bandeira;
  - arquitetura com a lista de exceções vazia;
  - CI verde nos jobs `build-test`, `bandeira`, `frontend` e `frontend-e2e`.
- [X] T111 Validação manual pelo [quickstart](quickstart.md), roteiros 1 a 8, registrada como na
  spec 024 (commit `docs(spec): validação manual da spec 025`). Executada em 2026-12-02.
- [X] T112 Ao abrir o PR (`--assignee @me`), marcar `[x]` na issue #68 só os itens efetivamente
  feitos.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: T001 primeiro; T002 a T006 depois, com T003 a T006 em paralelo.
- **Foundational (Phase 2)**: depende da Phase 1. Bloqueia todas as histórias.
  - A trilha da bandeira (T007 a T021) e a do Bank (T022 a T037) são independentes entre si.
  - T038 e T039 dependem de T003 e T004.
- **US1 (Phase 3)**: depende da Phase 2. É o centro: as outras histórias do Bank usam o modelo e a
  migration dela (T053 a T055).
- **US2 (Phase 4)**: depende da US1 (`PagamentosCartoes` reescrito). A parte da bandeira (T062,
  T063, T067) só depende da T045.
- **US3 (Phase 5)**: depende da US1 (estado do cartão e migration). Pode ser feita em paralelo à
  US2.
- **US4 (Phase 6)**: depende da US1 (eventos, assinaturas e registro inicial) e, para os cartões
  antigos, da US3 (rotina de pendentes). A parte da bandeira (T080, T081, T087) só depende da T045.
- **US5 (Phase 7)**: depende das US1 a US4 para cobrir todos os fluxos; T093 e T094 podem começar
  depois da Phase 2.
- **US6 (Phase 8)**: depende dos contratos HTTP finais do Bank (US1, US2 e US3).
- **Polish (Phase 9)**: T107 a T109 a qualquer momento depois da US4; T110 a T112 no fim.

**Ambiente completo**: depois da US1, o Compose só tem cartões ativos com o registro da US3. O e2e
do CI fica verde de novo na T079, então US1, US2 e US3 vão juntas para a `main` (o PR é um só).

### Within Each User Story

- Testes antes da implementação: falham primeiro.
- Na bandeira: domínio → aplicação → endpoints → exemplos habilitados.
- No Bank: domínio → persistência/migration → aplicação → mensageria/hosts → endpoints → testes
  existentes ajustados.

### Parallel Opportunities

- Phase 1: T003, T004, T005 e T006.
- Phase 2: as trilhas da bandeira e do Bank inteiras; dentro delas, T009/T010/T011/T012, T015, T020,
  T022/T024/T026 e T030/T031/T032.
- US1: T040/T041/T042/T043 (bandeira) com T047 a T052 (Bank).
- US2 e US3 em paralelo depois da US1, e a parte da bandeira da US4 (T080, T081, T087) também.
- US5: T090 a T094.
- US6: T098 a T101.

## Parallel Example: Phase 2

```text
Trilha bandeira: T007 → T008 → (T009, T010, T011, T012) → T013 → T014 → (T015, T016, T017) → T018 → T019 → T020 → T021
Trilha Bank:     (T022, T024, T026) → (T023, T025, T027) → T028 → T029 → (T030, T031, T032) → T033 → T034 → T035 → T036 → T037
```

## Parallel Example: User Story 1 (testes)

```text
T040 DecisaoAutorizacaoTests (bandeira)
T041 AutorizacaoTests (bandeira)
T042 ConcorrenciaAutorizacaoTests (bandeira)
T043 AutorizarCompraTests / ConfirmarAutorizacaoTests (bandeira)
T047 CartaoTests / FaturaTests (Bank)
T048 PagamentosCartoesTests (Bank)
T049 AutorizacaoBandeiraTests (Bank)
T050 BandeiraExternaMigracaoTests (Bank)
```

## Parallel Example: User Story 4

```text
Bandeira: (T080 AvisosTests, T081 RegistrarAvisosTests) → T087 rotas de avisos
Bank:     T082, T083, T084, T085, T086 → T088 eventos → T089 consumo
```

## Implementation Strategy

### MVP First

O MVP é a **US1** sobre a fundação: compras decididas pela bandeira, provadas com a bandeira
simulada e com a bandeira real nos testes dela. Para o ambiente completo (Compose e e2e), o primeiro
incremento entregável é **US1 + US2 + US3**: as duas histórias P1 e o registro que ativa os cartões.

### Incremental Delivery

1. Phase 1 e Phase 2: bandeira registrando; cliente pronto; Compose e CI.
2. US1: autorização pela bandeira (verde nos testes).
3. US2: falhas viram `503` e o circuito protege (verde).
4. US3: registro e cartões antigos; e2e verde de novo.
5. US4: avisos de fatura paga e vencida.
6. US5: trace, métricas, dados sensíveis e TLS.
7. US6: telas.
8. Phase 9: documentação, validação manual e issue.

## Notes

- Commits em Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- O PR só é aberto quando pedido, com `--assignee @me`.
- `ban/` e `back/` nunca se referenciam (RN-01); o único material comum é `ex/`.
- Segredos (chave de API, chave de impressão, certificados) nunca entram no repositório; os padrões
  de desenvolvimento ficam no `docker-compose.yml`, como a chave JWT.
- Fora de escopo: cifragem na camada de aplicação (#87), parcelamento (#69), novo fluxo de cobrança
  (#70), bloqueio de cartão pelo Bank e mTLS.
