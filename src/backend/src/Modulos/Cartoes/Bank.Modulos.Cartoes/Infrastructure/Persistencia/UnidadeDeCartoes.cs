using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia.Configuracoes;
using Generica = Bank.SharedKernel.Aplicacao.IUnidadeDeTrabalho;

namespace Bank.Modulos.Cartoes.Infrastructure.Persistencia;

/// <summary>
/// Adaptador da unidade de trabalho genérica para os casos de uso de Cartões (specs/021-modulo-cartoes, research R12;
/// contracts/unidade-de-trabalho.md): as duplicidades esperadas voltam como <see cref="ResultadoGravacaoCartoes"/>, pelos
/// nomes das restrições de Cartões; qualquer outra é falha inesperada.
/// </summary>
internal sealed class UnidadeDeCartoes(Generica generica) : IUnidadeDeCartoes
{
    public Task IniciarAsync(CancellationToken cancellationToken) => generica.IniciarAsync(cancellationToken);

    public async Task<ResultadoGravacaoCartoes> ConfirmarAsync(CancellationToken cancellationToken)
    {
        var confirmacao = await generica.ConfirmarAsync(cancellationToken);
        return confirmacao.Sucesso ? ResultadoGravacaoCartoes.Ok : Traduzir(confirmacao.Restricao!);
    }

    public Task DesfazerAsync(CancellationToken cancellationToken) => generica.DesfazerAsync(cancellationToken);

    private static ResultadoGravacaoCartoes Traduzir(string restricao) => restricao switch
    {
        RestricoesCartoes.IndicePagamentoAprovado or FaturaConfiguracao.IndiceChave => ResultadoGravacaoCartoes.ChaveDuplicada,
        CartaoConfiguracao.IndiceUsuario => ResultadoGravacaoCartoes.CartaoDoUsuarioDuplicado,
        CartaoConfiguracao.IndiceImpressaoDigital => ResultadoGravacaoCartoes.NumeroDeCartaoDuplicado,
        AvisoEstornoConfiguracao.ChavePrimaria => ResultadoGravacaoCartoes.AvisoDuplicado,
        _ => throw new InvalidOperationException($"Violação de unicidade inesperada: {restricao}."),
    };
}
