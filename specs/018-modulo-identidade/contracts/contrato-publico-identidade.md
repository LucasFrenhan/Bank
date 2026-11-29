# Contrato: público do módulo Identidade

**Versão**: 1.0.0 · **Spec**: [../spec.md](../spec.md) · **Research**: R4 a R10

Contrato interno do processo (constituição, Princípio V): pode mudar sem versão nova, desde que
todos os consumidores sejam ajustados no mesmo PR. Projeto
`src/backend/src/Modulos/Identidade/Bank.Modulos.Identidade.Contratos`, namespace
`Bank.Modulos.Identidade.Contratos`. Depende só da BCL e de `Bank.SharedKernel`.

Os contratos HTTP (`/api/v1/autenticacao/*` e `/api/v1/usuarios/me`) e as claims do token não
mudam. Eles continuam descritos em `specs/003-usuarios-carteiras`, `specs/005-usuarios-me` e
`specs/016-sessao-refresh-token`.

## Tipos de valor

```csharp
public readonly record struct UsuarioId(Guid Valor) : IIdentificador<UsuarioId>;   // De, Novo, ToString

public enum TipoConta { PessoaFisica = 1, PessoaJuridica = 2 }

public enum Permissao
{
    RealizarTransferencia = 1, ReceberTransferencia = 2, PagarCobrancaCartao = 3,
    GerarCobrancaCartao = 4, UsarCartaoCredito = 5, GerenciarRecebiveis = 6,
}

public static class PermissoesPorPerfil
{
    public static bool Possui(TipoConta tipoConta, Permissao permissao);
    public static IReadOnlySet<Permissao> Do(TipoConta tipoConta);
}
```

Os valores numéricos e os nomes são os de hoje. Nas colunas `varchar` e nas claims, eles são
gravados como texto.

## Autorização nos hosts

```csharp
public static class PoliticasIdentidade
{
    public const string UsuarioAutenticado = "UsuarioAutenticado";   // sub + tipo_conta + carteira_id
    public const string PrefixoPermissao = "Permissao:";
    public static string Permissao(Permissao permissao);             // "Permissao:" + nome
}

public static class ClaimsIdentidade
{
    public const string Sub = "sub";
    public const string Email = "email";
    public const string TipoConta = "tipo_conta";
    public const string CarteiraId = "carteira_id";
    public const string Sessao = "sid";
}

public static class ClaimsPrincipalExtensions
{
    /// Lê "sub"; falso se ausente ou inválido.
    public static bool TentarObterUsuarioId(this ClaimsPrincipal usuario, out UsuarioId usuarioId);
}
```

As políticas são registradas pelo módulo em `AddModuloIdentidadeApi`. Os endpoints dos hosts só
usam os nomes.

## Consultas

```csharp
public sealed record TitularIdentidade(
    UsuarioId UsuarioId, string NomeCompleto, string Email, string Documento, TipoConta TipoConta, DateTimeOffset CriadoEm)
{
    public const int TamanhoMaximoNome = 150;   // para quem guarda nomes vindos de Identidade (cartão, compras)
}

public sealed record UsuarioEncontrado(UsuarioId UsuarioId, string Nome, string Documento, TipoConta TipoConta);

public interface IConsultasIdentidade
{
    Task<TitularIdentidade?> ObterTitularAsync(UsuarioId usuarioId, CancellationToken cancellationToken);

    /// Vários titulares numa leitura (extrato, comprovante, cobranças, carteira, notificações); ids inexistentes ficam de fora.
    Task<IReadOnlyDictionary<UsuarioId, TitularIdentidade>> ObterTitularesAsync(IReadOnlyCollection<UsuarioId> usuarios, CancellationToken cancellationToken);

    /// <param name="documento">Já normalizado (ver NormalizarDocumento).</param>
    Task<UsuarioEncontrado?> ObterPorDocumentoAsync(string documento, CancellationToken cancellationToken);

    /// Mesmo resultado de Documento.CriarSemTipo: CPF ou CNPJ normalizado, ou erros de validação no campo informado.
    Resultado<string> NormalizarDocumento(string? documento, string campo);

    /// Mesmo resultado de Documento.Ocultar.
    string OcultarDocumento(string documento);
}
```

Leituras sem rastreamento, que tocam só `identidade.usuarios`.

## Cadastro

```csharp
public sealed record NovoUsuario(string? NomeCompleto, string? Email, string? Documento, string? TipoConta, string? Senha);

public sealed record UsuarioPreparado(
    UsuarioId UsuarioId, string NomeCompleto, string Email, string Documento, TipoConta TipoConta, DateTimeOffset CriadoEm);

public interface ICadastroIdentidade
{
    /// Valida todos os campos (erros acumulados), verifica e-mail e depois documento, gera o hash
    /// e adiciona o usuário à unidade de trabalho do escopo, sem gravar.
    Task<Resultado<UsuarioPreparado>> PrepararAsync(NovoUsuario novo, CancellationToken cancellationToken);

    /// Erro de Identidade para a restrição violada (e-mail ou documento já cadastrado), ou null se a restrição não for de Identidade.
    Erro? ErroDeDuplicidade(string restricao);

    /// Depois da confirmação: métrica bank.usuarios.cadastros e log do cadastro.
    void RegistrarConcluido(UsuarioPreparado usuario);
}
```

Sequência de uso (núcleo antigo, `RegistrarUsuario`):

```text
PrepararAsync ──falha──► resposta de erro (400/409), nada gravado
     │ ok
IniciarAsync ─► número da conta ─► carteira + lançamento de abertura ─► ConfirmarAsync
                                                                          │
                     Duplicidade(r) ─► ErroDeDuplicidade(r) ?? throw ◄────┤
                     Ok ─► RegistrarConcluido ─► 201 ◄────────────────────┘
```

## Porta implementada fora do módulo

```csharp
public interface ICarteiraDoTitular
{
    /// Identificador da carteira do usuário para a claim carteira_id; null se não houver carteira.
    Task<Guid?> ObterCarteiraIdAsync(UsuarioId usuarioId, CancellationToken cancellationToken);
}
```

Implementada pelo módulo Contas desde a specs/019-modulo-contas (research R9; antes, pelo núcleo antigo) e registrada
na API por `AddModuloContasApi`. `null` faz o login ou a renovação falhar com 500, sem emitir token.

## Erros e telemetria

```csharp
public static class ErrosIdentidade
{
    public static readonly Erro UsuarioNaoEncontrado;            // NaoEncontrado, "usuario-nao-encontrado"
    public static readonly TitulosProblema Titulos;              // códigos de Identidade → título do ProblemDetails
}

public static class TelemetriaIdentidade
{
    public const string NomeMeter = "Bank.Usuarios";
}
```

`ErrosIdentidade.Titulos` contém:

| Código | Título |
| --- | --- |
| `email-ja-cadastrado` | E-mail já cadastrado |
| `documento-ja-cadastrado` | Documento já cadastrado |
| `credenciais-invalidas` | Credenciais inválidas |
| `nao-autenticado` | Não autenticado |
| `usuario-nao-encontrado` | Usuário não encontrado |

`TitulosProblema` é de `Bank.SharedKernel` (puro, namespace `Bank.SharedKernel.Aplicacao`). A
tradução para HTTP fica em `Bank.SharedKernel.Web` (research R10):

```csharp
/// Títulos de ProblemDetails por código de erro, publicados por cada contexto.
public sealed class TitulosProblema
{
    public TitulosProblema(IReadOnlyDictionary<string, string> titulos);
    public string? Obter(string codigo);
    public TitulosProblema Combinar(TitulosProblema outros);   // código repetido → ArgumentException
}
```

## Ponto de registro

```csharp
namespace Bank.Modulos.Identidade;

public static class ModuloIdentidade
{
    public static IServiceCollection AddModuloIdentidade(this IServiceCollection servicos, IConfiguration configuracao);
    public static IServiceCollection AddModuloIdentidadeApi(this IServiceCollection servicos, IConfiguration configuracao);
    public static IServiceCollection AddModuloIdentidadeWorker(this IServiceCollection servicos, IConfiguration configuracao);
    public static IEndpointRouteBuilder MapModuloIdentidade(this IEndpointRouteBuilder rotas);
}
```

A divisão dos registros está na research R8. A API também precisa de uma implementação de
`ICarteiraDoTitular` (o módulo Contas registra a dele em `AddModuloContasApi`).
