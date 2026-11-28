using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Identidade.Domain.Usuarios;

/// <summary>
/// Titular de uma conta PF ou PJ (raiz de agregado). O tipo de conta é imutável (RN-01). A carteira é de Contas e
/// guarda só o identificador do usuário; o cadastro cria os dois na mesma transação (specs/018-modulo-identidade,
/// research R6).
/// </summary>
internal sealed class Usuario
{
    public const string CampoNome = "nomeCompleto";
    public const int TamanhoMaximoNome = TitularIdentidade.TamanhoMaximoNome;

    private Usuario()
    {
    }

    public UsuarioId Id { get; private set; }

    public string NomeCompleto { get; private set; } = string.Empty;

    /// <summary>E-mail normalizado (ver <see cref="Usuarios.Email"/>).</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>Documento normalizado (ver <see cref="Usuarios.Documento"/>).</summary>
    public string Documento { get; private set; } = string.Empty;

    public TipoConta TipoConta { get; private init; }

    public string SenhaHash { get; private set; } = string.Empty;

    public DateTimeOffset CriadoEm { get; private set; }

    /// <summary>Nome completo ou razão social: 1–150 caracteres após remover espaços nas extremidades.</summary>
    public static Resultado<string> ValidarNome(string? nome)
    {
        var normalizado = (nome ?? string.Empty).Trim();

        if (normalizado.Length == 0)
        {
            return Resultado.Falha<string>(Erro.Validacao(CampoNome, "O nome completo é obrigatório."));
        }

        return normalizado.Length > TamanhoMaximoNome
            ? Resultado.Falha<string>(Erro.Validacao(CampoNome, $"O nome completo deve ter no máximo {TamanhoMaximoNome} caracteres."))
            : Resultado.Ok(normalizado);
    }

    /// <summary>
    /// Cria o usuário. O tipo de conta vem do documento, garantindo CPF para PF e CNPJ para PJ. A carteira é criada
    /// por Contas com o mesmo instante, na mesma transação (specs/018-modulo-identidade, research R6).
    /// </summary>
    public static Usuario Criar(
        string nomeCompleto,
        Email email,
        Documento documento,
        string senhaHash,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(documento);
        ArgumentException.ThrowIfNullOrWhiteSpace(senhaHash);

        var nome = ValidarNome(nomeCompleto);
        if (!nome.Sucesso)
        {
            throw new ArgumentException(nome.Erros[0].Mensagem, nameof(nomeCompleto));
        }

        return new Usuario
        {
            Id = UsuarioId.Novo(agora),
            NomeCompleto = nome.Valor,
            Email = email.Valor,
            Documento = documento.Valor,
            TipoConta = documento.TipoConta,
            SenhaHash = senhaHash,
            CriadoEm = agora,
        };
    }

    /// <summary>Substitui o hash após rehash (algoritmo/parâmetros atualizados).</summary>
    public void AtualizarSenhaHash(string novoHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novoHash);
        SenhaHash = novoHash;
    }
}
