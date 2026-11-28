using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Identidade.Contratos;

/// <summary>
/// Erros de Identidade usados por outros contextos e os títulos de ProblemDetails de todos os códigos que podem sair
/// de Identidade (specs/018-modulo-identidade, research R10; contracts/contrato-publico-identidade.md).
/// </summary>
public static class ErrosIdentidade
{
    /// <summary>O titular do token não existe (specs/005-usuarios-me).</summary>
    public static readonly Erro UsuarioNaoEncontrado =
        new("usuario-nao-encontrado", "Usuário não encontrado para o token informado.", TipoErro.NaoEncontrado);

    public static readonly TitulosProblema Titulos = new(new Dictionary<string, string>
    {
        ["email-ja-cadastrado"] = "E-mail já cadastrado",
        ["documento-ja-cadastrado"] = "Documento já cadastrado",
        ["credenciais-invalidas"] = "Credenciais inválidas",
        ["nao-autenticado"] = "Não autenticado", // renovação recusada (specs/016-sessao-refresh-token, FR-010)
        ["usuario-nao-encontrado"] = "Usuário não encontrado",
    });
}
