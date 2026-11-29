using Bank.Modulos.Cartoes.Contratos;
using Bank.SharedKernel;

namespace Bank.Domain.Cartoes;

/// <summary>Erros de cartão (specs/014-cartao-credito-cobrancas, FR-036; contracts/cartoes-cobrancas-api.md).</summary>
public static class ErrosCartao
{
    public static readonly Erro JaExistente =
        new("cartao-ja-existente", "Você já tem um cartão de crédito. Cada CPF pode ter no máximo um.", TipoErro.Conflito);

    public static readonly Erro NaoEncontrado =
        new("cartao-nao-encontrado", "Você ainda não tem um cartão de crédito.", TipoErro.NaoEncontrado);

    /// <summary>Recusas da bandeira, no contrato de Cartões (specs/021-modulo-cartoes, research R14).</summary>
    public static readonly Erro NaoAutorizado = ErrosCartoes.NaoAutorizado;

    public static readonly Erro BloqueadoPorFaturaVencida = ErrosCartoes.BloqueadoPorFaturaVencida;

    public static readonly Erro LimiteInsuficiente = ErrosCartoes.LimiteInsuficiente;
}
