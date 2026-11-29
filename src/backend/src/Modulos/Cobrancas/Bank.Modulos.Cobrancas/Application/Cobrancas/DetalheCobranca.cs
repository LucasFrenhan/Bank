using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

internal sealed record PagamentoDaCobranca(BandeiraResposta Bandeira, string UltimosDigitosCartao, string CodigoAutorizacao);

internal sealed record RecusaDaCobranca(MotivoRecusa Motivo, DateTimeOffset Em);

/// <summary>
/// Cobrança como cada pessoa pode vê-la (specs/014-cartao-credito-cobrancas, FR-011): o pagamento só para o
/// emissor e o pagador; a última recusa só para o emissor; a identidade do pagador nunca.
/// </summary>
internal sealed record DetalheCobranca(DadosCobranca Dados, PagamentoDaCobranca? Pagamento, RecusaDaCobranca? UltimaRecusa)
{
    /// <param name="catalogo">Catálogo de bandeiras do contrato de Cartões (specs/021-modulo-cartoes, research R8).</param>
    public static DetalheCobranca Para(UsuarioId quemConsulta, DadosCobranca dados, IConsultasCartoes catalogo)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(catalogo);

        var ehEmissor = dados.LojistaUsuarioId == quemConsulta;
        var ehPagador = dados.PagadorUsuarioId == quemConsulta;

        return new DetalheCobranca(
            dados,
            (ehEmissor || ehPagador) && dados.CodigoAutorizacao is { } codigo
                ? new PagamentoDaCobranca(catalogo.ObterBandeira(dados.CodigoBandeira!)!, dados.UltimosDigitosCartao!, codigo)
                : null,
            ehEmissor && dados.UltimaRecusaMotivo is { } motivo
                ? new RecusaDaCobranca(motivo, dados.UltimaRecusaEm!.Value)
                : null);
    }
}
