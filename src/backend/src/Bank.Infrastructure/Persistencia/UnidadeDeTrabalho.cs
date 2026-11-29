using Bank.Application.Abstracoes;
using Bank.Infrastructure.Persistencia.Configuracoes;
using Bank.Modulos.Cartoes.Contratos;
using Generica = Bank.SharedKernel.Aplicacao.IUnidadeDeTrabalho;

namespace Bank.Infrastructure.Persistencia;

/// <summary>
/// Adaptador da unidade de trabalho genérica para os casos de uso de cartão, cobrança, fatura, recebível e
/// processamento diário (specs/018-modulo-identidade, research R3; contracts/unidade-de-trabalho.md): a transação é a
/// compartilhada (<c>ReadCommitted</c>, specs/014-cartao-credito-cobrancas, research R9) e as duplicidades esperadas
/// voltam como <see cref="ResultadoGravacao"/>, pelos nomes das restrições do núcleo antigo.
/// </summary>
internal sealed class UnidadeDeTrabalho(Generica generica) : IUnidadeDeTrabalhoNucleo
{
    public Task IniciarAsync(CancellationToken cancellationToken) => generica.IniciarAsync(cancellationToken);

    public async Task<ResultadoGravacao> ConfirmarAsync(CancellationToken cancellationToken)
    {
        var confirmacao = await generica.ConfirmarAsync(cancellationToken);
        return confirmacao.Sucesso ? ResultadoGravacao.Ok : Traduzir(confirmacao.Restricao!);
    }

    public Task DesfazerAsync(CancellationToken cancellationToken) => generica.DesfazerAsync(cancellationToken);

    /// <summary>Restrição desconhecida: falha inesperada (500), como antes da unidade genérica.</summary>
    private static ResultadoGravacao Traduzir(string restricao) => restricao switch
    {
        _ when RestricoesCartoes.EhPagamentoDuplicado(restricao) => ResultadoGravacao.ChaveDuplicada, // specs/021-modulo-cartoes, FR-019
        FaturaConfiguracao.IndiceChave or RecebivelConfiguracao.IndiceChave => ResultadoGravacao.ChaveDuplicada,
        CartaoConfiguracao.IndiceUsuario => ResultadoGravacao.CartaoDoUsuarioDuplicado,
        CartaoConfiguracao.IndiceImpressaoDigital => ResultadoGravacao.NumeroDeCartaoDuplicado,
        CobrancaConfiguracao.IndiceCodigo => ResultadoGravacao.CodigoDeCobrancaDuplicado,
        _ => throw new InvalidOperationException($"Violação de unicidade inesperada: {restricao}."),
    };
}
