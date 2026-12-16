using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cobrancas.Domain;

/// <summary>Erros de cobrança (specs/014-cartao-credito-cobrancas, FR-036).</summary>
internal static class ErrosCobranca
{
    /// <summary>Inexistente ou, no cancelamento, de outra PJ: mesma resposta.</summary>
    public static readonly Erro NaoEncontrada =
        new("cobranca-nao-encontrada", "Cobrança não encontrada.", TipoErro.NaoEncontrado);

    /// <summary>Paga, cancelada, recusada ou expirada: o mesmo código para todas (specs/030-cobrancas-recebidas, R11).</summary>
    public static readonly Erro NaoPendente =
        new("cobranca-nao-pendente", "Esta cobrança não está mais pendente.", TipoErro.Conflito);

    /// <summary>A destinatária tentou pagar pelo link uma cobrança direcionada (specs/028-notificacoes-clientes, R6).</summary>
    public static readonly Erro Direcionada =
        new("cobranca-direcionada", "Esta cobrança deve ser aprovada com o seu cartão, pela aprovação da compra.", TipoErro.Conflito);

    /// <summary>Títulos de ProblemDetails dos erros de cobrança (specs/022-modulo-cobrancas, research R9).</summary>
    public static readonly TitulosProblema Titulos = new(new Dictionary<string, string>
    {
        ["cobranca-nao-encontrada"] = "Cobrança não encontrada",
        ["cobranca-nao-pendente"] = "Cobrança não está mais pendente",
        ["cobranca-direcionada"] = "Cobrança direcionada",
    });
}
