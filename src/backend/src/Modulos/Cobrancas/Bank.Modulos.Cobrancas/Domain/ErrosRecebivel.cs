using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cobrancas.Domain;

/// <summary>Erros de recebível (specs/014-cartao-credito-cobrancas, FR-036).</summary>
internal static class ErrosRecebivel
{
    public static readonly Erro NaoEncontrado =
        new("recebivel-nao-encontrado", "Recebível não encontrado.", TipoErro.NaoEncontrado);

    public static readonly Erro NaoAntecipavel =
        new("recebivel-nao-antecipavel", "Este recebível não pode mais ser antecipado.", TipoErro.Conflito);

    /// <summary>Títulos de ProblemDetails dos erros de recebível (specs/022-modulo-cobrancas, research R9).</summary>
    public static readonly TitulosProblema Titulos = new(new Dictionary<string, string>
    {
        ["recebivel-nao-encontrado"] = "Recebível não encontrado",
        ["recebivel-nao-antecipavel"] = "Recebível não pode ser antecipado",
    });
}
