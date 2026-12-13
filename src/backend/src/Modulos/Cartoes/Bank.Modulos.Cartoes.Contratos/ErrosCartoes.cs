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

    /// <summary>Aprovação da cobrança direcionada por quem não tem cartão (specs/028-notificacoes-clientes, R7).</summary>
    public static readonly Erro SemCartao =
        new("sem-cartao-credito", "Você não tem cartão de crédito.", TipoErro.RegraDeNegocio);

    /// <summary>Aprovação da cobrança direcionada com o cartão vencido (specs/028-notificacoes-clientes, R7).</summary>
    public static readonly Erro CartaoVencido =
        new("cartao-vencido", "O seu cartão está vencido.", TipoErro.RegraDeNegocio);

    /// <summary>Já há estorno aprovado ou em andamento da compra (specs/027-pagamento-parcial-estorno, FR-014).</summary>
    public static readonly Erro EstornoJaExistente =
        new("estorno-ja-existente", "Esta cobrança já tem um estorno aprovado ou em andamento.", TipoErro.Conflito);

    /// <summary>Mais de 30 dias corridos desde a compra (FR-009).</summary>
    public static readonly Erro PrazoEstornoEncerrado =
        new("prazo-estorno-encerrado", "O prazo para estornar esta cobrança terminou.", TipoErro.RegraDeNegocio);

    /// <summary>A cobrança não foi paga com o cartão One Bank.</summary>
    public static readonly Erro CobrancaNaoEstornavel =
        new("cobranca-nao-estornavel", "Esta cobrança não foi paga com cartão e não pode ser estornada.", TipoErro.Conflito);

    public static readonly TitulosProblema Titulos = new(new Dictionary<string, string>
    {
        ["cartao-nao-autorizado"] = "Cartão não autorizado",
        ["cartao-bloqueado-fatura-vencida"] = "Cartão bloqueado por fatura vencida",
        ["limite-cartao-insuficiente"] = "Limite do cartão insuficiente",
        ["cartao-pendente-registro"] = "Cartão pendente de registro",
        ["servico-pagamento-indisponivel"] = "Serviço de pagamento indisponível",
        ["cartao-bloqueado"] = "Cartão bloqueado",
        ["recusada-pela-bandeira"] = "Compra recusada pela bandeira",
        ["estorno-ja-existente"] = "Estorno já existente",
        ["prazo-estorno-encerrado"] = "Prazo de estorno encerrado",
        ["cobranca-nao-estornavel"] = "Cobrança não estornável",
        ["sem-cartao-credito"] = "Sem cartão de crédito",
        ["cartao-vencido"] = "Cartão vencido",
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
        MotivoRecusa.SemCartao => SemCartao,
        MotivoRecusa.CartaoVencido => CartaoVencido,
        _ => throw new ArgumentOutOfRangeException(nameof(motivo), motivo, "Motivo de recusa desconhecido."),
    };
}
