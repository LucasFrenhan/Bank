using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>
/// Erros de recusa da bandeira usados pelo pagamento de cobrança e os títulos de ProblemDetails deles
/// (specs/014-cartao-credito-cobrancas, FR-016, FR-036; specs/021-modulo-cartoes, research R14; specs/025-bandeira-externa, R9). Códigos, mensagens,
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

    public static readonly Erro PendenteRegistro =
        new("cartao-pendente-registro", "O cartão ainda está sendo registrado na bandeira e não pode ser usado.", TipoErro.RegraDeNegocio);

    /// <summary>A bandeira não respondeu; repetir com a mesma chave consulta de novo (specs/025-bandeira-externa, FR-021).</summary>
    public static readonly Erro ServicoPagamentoIndisponivel =
        Erro.Indisponivel("servico-pagamento-indisponivel", "O serviço de pagamento está indisponível. Tente de novo em instantes.");

    public static readonly Erro Bloqueado =
        new("cartao-bloqueado", "O cartão está bloqueado pela bandeira.", TipoErro.RegraDeNegocio);

    public static readonly Erro RecusadaPelaBandeira =
        new("recusada-pela-bandeira", "A bandeira recusou a compra.", TipoErro.RegraDeNegocio);

    public static readonly TitulosProblema Titulos = new(new Dictionary<string, string>
    {
        ["cartao-nao-autorizado"] = "Cartão não autorizado",
        ["cartao-bloqueado-fatura-vencida"] = "Cartão bloqueado por fatura vencida",
        ["limite-cartao-insuficiente"] = "Limite do cartão insuficiente",
        ["cartao-pendente-registro"] = "Cartão pendente de registro",
        ["servico-pagamento-indisponivel"] = "Serviço de pagamento indisponível",
        ["cartao-bloqueado"] = "Cartão bloqueado",
        ["recusada-pela-bandeira"] = "Compra recusada pela bandeira",
    });

    /// <summary>O erro de cada motivo de recusa.</summary>
    public static Erro De(MotivoRecusa motivo) => motivo switch
    {
        MotivoRecusa.CartaoNaoAutorizado => NaoAutorizado,
        MotivoRecusa.FaturaVencida => BloqueadoPorFaturaVencida,
        MotivoRecusa.LimiteInsuficiente => LimiteInsuficiente,
        MotivoRecusa.CartaoPendenteRegistro => PendenteRegistro,
        MotivoRecusa.ServicoPagamentoIndisponivel => ServicoPagamentoIndisponivel,
        MotivoRecusa.CartaoBloqueado => Bloqueado,
        MotivoRecusa.RecusadaPelaBandeira => RecusadaPelaBandeira,
        _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, "Motivo de recusa desconhecido."),
    };
}
