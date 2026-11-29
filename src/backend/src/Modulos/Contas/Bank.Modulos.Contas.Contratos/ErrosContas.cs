using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Contas.Contratos;

/// <summary>
/// Erros de Contas usados por outros contextos e os títulos de ProblemDetails dos códigos que podem sair de Contas
/// (specs/019-modulo-contas, research R11; contracts/contrato-publico-contas.md). Códigos, textos e tipos são os de
/// antes da extração.
/// </summary>
public static class ErrosContas
{
    /// <summary>O débito não cabe no saldo (antes em Transferências; specs/006-transferencias, RN-05 da #8).</summary>
    public static readonly Erro SaldoInsuficiente =
        new("saldo-insuficiente", "O saldo disponível não cobre o valor da transferência.", TipoErro.RegraDeNegocio);

    /// <summary>O usuário autenticado não tem carteira (specs/003-usuarios-carteiras, FR-022).</summary>
    public static readonly Erro CarteiraNaoEncontrada =
        new("carteira-nao-encontrada", "Carteira não encontrada para o usuário autenticado.", TipoErro.NaoEncontrado);

    public static readonly TitulosProblema Titulos = new(new Dictionary<string, string>
    {
        ["saldo-insuficiente"] = "Saldo insuficiente",
        ["carteira-nao-encontrada"] = "Carteira não encontrada",
    });
}
