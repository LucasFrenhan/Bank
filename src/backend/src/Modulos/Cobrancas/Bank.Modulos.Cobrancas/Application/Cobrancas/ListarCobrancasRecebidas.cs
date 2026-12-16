using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

/// <summary>Parâmetros como chegam da query string.</summary>
internal sealed record ListarCobrancasRecebidasConsulta(UsuarioId DestinatariaUsuarioId, string? Status, string? Pagina, string? TamanhoPagina);

/// <summary>
/// Cobranças direcionadas à PF do token (specs/030-cobrancas-recebidas, US2; FR-012 a FR-014; R6). A por link, mesmo paga
/// por ela, não entra.
/// </summary>
internal sealed class ListarCobrancasRecebidas(ICobrancaConsultas consultas, IConsultasCartoes catalogo, InformacoesEstorno informacoes)
{
    public Task<Resultado<PaginaDe<DetalheCobranca>>> ExecutarAsync(ListarCobrancasRecebidasConsulta consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        return ListagemDeCobrancas.ExecutarAsync(
            consultas.ListarDaDestinatariaAsync, consulta.DestinatariaUsuarioId, consulta.Status, consulta.Pagina, consulta.TamanhoPagina, catalogo, informacoes, cancellationToken);
    }
}
