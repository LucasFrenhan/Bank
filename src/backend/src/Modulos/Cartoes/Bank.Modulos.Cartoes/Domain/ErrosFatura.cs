using Bank.Modulos.Contas.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Erros de fatura (specs/014-cartao-credito-cobrancas, FR-036).</summary>
internal static class ErrosFatura
{
    public static readonly Erro NaoEncontrada =
        new("fatura-nao-encontrada", "Fatura não encontrada.", TipoErro.NaoEncontrado);

    public static readonly Erro NaoDisponivel =
        new("fatura-nao-disponivel", "Esta fatura não está disponível para pagamento.", TipoErro.Conflito);

    /// <summary>Adiantamento com fatura vencida sem pagamento no cartão (specs/026-parcelamento-compras, FR-016a).</summary>
    public static readonly Erro VencidaPendente =
        new("fatura-vencida-pendente", "Pague a fatura vencida antes de adiantar outra fatura.", TipoErro.RegraDeNegocio);

    /// <summary>Títulos de ProblemDetails dos erros de fatura (specs/021-modulo-cartoes, research R14).</summary>
    public static readonly TitulosProblema Titulos = new(new Dictionary<string, string>
    {
        ["fatura-nao-encontrada"] = "Fatura não encontrada",
        ["fatura-nao-disponivel"] = "Fatura não disponível para pagamento",
        ["fatura-vencida-pendente"] = "Fatura vencida pendente",
    });

    /// <summary>Mesmo código do saldo insuficiente de Contas, com texto próprio (specs/019-modulo-contas, R11).</summary>
    public static readonly Erro SaldoInsuficiente =
        new(ErrosContas.SaldoInsuficiente.Codigo, "O saldo disponível não cobre o valor da fatura.", TipoErro.RegraDeNegocio);
}
