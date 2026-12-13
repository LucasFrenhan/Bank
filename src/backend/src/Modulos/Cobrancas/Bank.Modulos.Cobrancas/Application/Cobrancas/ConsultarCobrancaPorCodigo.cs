using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

/// <summary>Código como chega da rota (texto).</summary>
internal sealed record ConsultarCobrancaPorCodigoConsulta(UsuarioId UsuarioId, string? Codigo);

/// <summary>
/// Consulta pelo código curto, com a visibilidade da consulta por identificador
/// (specs/015-frontend-cartao-credito, FR-009b; research R3). Malformado ou inexistente: não encontrada.
/// </summary>
internal sealed class ConsultarCobrancaPorCodigo(ICobrancaConsultas consultas, IConsultasCartoes catalogo, InformacoesEstorno informacoes)
{
    public async Task<Resultado<DetalheCobranca>> ExecutarAsync(ConsultarCobrancaPorCodigoConsulta consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var dados = CodigoCobranca.Criar(consulta.Codigo) is { } codigo
            ? await consultas.ObterPorCodigoAsync(codigo, cancellationToken)
            : null;
        // Direcionada vista por um terceiro: a mesma resposta de uma inexistente (specs/028-notificacoes-clientes, FR-030; R6).
        return dados is null || !dados.PodeSerVistaPor(consulta.UsuarioId)
            ? Resultado.Falha<DetalheCobranca>(ErrosCobranca.NaoEncontrada)
            : Resultado.Ok(await informacoes.CompletarAsync(consulta.UsuarioId, DetalheCobranca.Para(consulta.UsuarioId, dados, catalogo), cancellationToken));
    }
}
