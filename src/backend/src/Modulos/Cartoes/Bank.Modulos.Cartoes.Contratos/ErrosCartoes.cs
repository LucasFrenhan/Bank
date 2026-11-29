using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Erros de recusa da bandeira usados pelo pagamento de cobrança e os títulos de ProblemDetails deles
/// (specs/014-cartao-credito-cobrancas, FR-016, FR-036; specs/021-modulo-cartoes, research R14). Códigos, mensagens,
/// tipos e títulos são os de antes da extração.
/// </summary>
public static class ErrosCartoes
{
    /// <summary>Único para qualquer dado que não corresponda ao cartão do pagador (FR-016).</summary>
    public static readonly Erro NaoAutorizado =
        new("cartao-nao-autorizado", "O cartão não foi autorizado pela bandeira.", TipoErro.RegraDeNegocio);

    public static readonly Erro BloqueadoPorFaturaVencida =
        new("cartao-bloqueado-fatura-vencida", "O cartão está bloqueado por fatura vencida. Pague a fatura para voltar a usá-lo.", TipoErro.RegraDeNegocio);

    public static readonly Erro LimiteInsuficiente =
        new("limite-cartao-insuficiente", "O limite disponível do cartão não cobre o valor.", TipoErro.RegraDeNegocio);

    public static readonly TitulosProblema Titulos = new(new Dictionary<string, string>
    {
        ["cartao-nao-autorizado"] = "Cartão não autorizado",
        ["cartao-bloqueado-fatura-vencida"] = "Cartão bloqueado por fatura vencida",
        ["limite-cartao-insuficiente"] = "Limite do cartão insuficiente",
    });

    /// <summary>O erro de cada motivo de recusa.</summary>
    public static Erro De(MotivoRecusa motivo) => motivo switch
    {
        MotivoRecusa.CartaoNaoAutorizado => NaoAutorizado,
        MotivoRecusa.FaturaVencida => BloqueadoPorFaturaVencida,
        MotivoRecusa.LimiteInsuficiente => LimiteInsuficiente,
        _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, "Motivo de recusa desconhecido."),
    };
}
