using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Infrastructure.Persistencia.Configuracoes;
using Generica = Bank.SharedKernel.Aplicacao.IUnidadeDeTrabalho;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia;

/// <summary>
/// Adaptador da unidade de trabalho genérica para os casos de uso de Cobranças (specs/022-modulo-cobrancas, research R6;
/// contracts/unidade-de-trabalho.md): as duplicidades esperadas voltam como <see cref="ResultadoGravacao"/>, pelos nomes
/// das restrições de Cobranças e do pagamento aprovado de Cartões; qualquer outra é falha inesperada (500).
/// </summary>
internal sealed class UnidadeDeCobrancas(Generica generica) : IUnidadeDeCobrancas
{
    public Task IniciarAsync(CancellationToken cancellationToken) => generica.IniciarAsync(cancellationToken);

    public async Task<ResultadoGravacao> ConfirmarAsync(CancellationToken cancellationToken)
    {
        var confirmacao = await generica.ConfirmarAsync(cancellationToken);
        return confirmacao.Sucesso ? ResultadoGravacao.Ok : Traduzir(confirmacao.Restricao!);
    }

    public Task DesfazerAsync(CancellationToken cancellationToken) => generica.DesfazerAsync(cancellationToken);

    private static ResultadoGravacao Traduzir(string restricao) => restricao switch
    {
        _ when RestricoesCartoes.EhPagamentoDuplicado(restricao) => ResultadoGravacao.ChaveDuplicada, // specs/021-modulo-cartoes, FR-019
        RecebivelConfiguracao.IndiceChave => ResultadoGravacao.ChaveDuplicada,
        CobrancaConfiguracao.IndiceCodigo => ResultadoGravacao.CodigoDeCobrancaDuplicado,
        _ => throw new InvalidOperationException($"Violação de unicidade inesperada: {restricao}."),
    };
}
