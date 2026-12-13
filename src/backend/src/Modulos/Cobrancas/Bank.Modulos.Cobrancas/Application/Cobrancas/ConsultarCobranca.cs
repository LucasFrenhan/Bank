using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Estornos;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Application.Cobrancas;

/// <summary>Identificador como chega da rota (texto); inválido vira erro no campo.</summary>
internal sealed record ConsultarCobrancaConsulta(UsuarioId UsuarioId, string? CobrancaId);

/// <summary>Consulta de uma cobrança por qualquer usuário autenticado (specs/014-cartao-credito-cobrancas, FR-011).</summary>
internal sealed class ConsultarCobranca(ICobrancaConsultas consultas, IConsultasCartoes catalogo, InformacoesEstorno informacoes)
{
    public const string CampoIdentificador = "cobrancaId";

    public async Task<Resultado<DetalheCobranca>> ExecutarAsync(ConsultarCobrancaConsulta consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var id = Entradas.LerIdentificador(consulta.CobrancaId, CampoIdentificador);
        if (!id.Sucesso)
        {
            return Resultado.Falha<DetalheCobranca>(id.Erros);
        }

        var dados = await consultas.ObterAsync(CobrancaId.De(id.Valor), cancellationToken);
        // Direcionada vista por um terceiro: a mesma resposta de uma inexistente (specs/028-notificacoes-clientes, FR-030; R6).
        return dados is null || !dados.PodeSerVistaPor(consulta.UsuarioId)
            ? Resultado.Falha<DetalheCobranca>(ErrosCobranca.NaoEncontrada)
            : Resultado.Ok(await informacoes.CompletarAsync(consulta.UsuarioId, DetalheCobranca.Para(consulta.UsuarioId, dados, catalogo), cancellationToken));
    }
}

/// <summary>Parâmetros como chegam da query string.</summary>
internal sealed record ListarMinhasCobrancasConsulta(UsuarioId LojistaUsuarioId, string? Status, string? Pagina, string? TamanhoPagina);

/// <summary>Cobranças emitidas pelo lojista (specs/014-cartao-credito-cobrancas, FR-012).</summary>
internal sealed class ListarMinhasCobrancas(ICobrancaConsultas consultas, IConsultasCartoes catalogo, InformacoesEstorno informacoes)
{
    public const string CampoStatus = "status";

    public async Task<Resultado<PaginaDe<DetalheCobranca>>> ExecutarAsync(ListarMinhasCobrancasConsulta consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var status = Entradas.LerFiltro<StatusCobranca>(consulta.Status, CampoStatus);
        var paginacao = Paginacao.Ler(consulta.Pagina, consulta.TamanhoPagina);
        if (!status.Sucesso || !paginacao.Sucesso)
        {
            return Resultado.Falha<PaginaDe<DetalheCobranca>>([.. status.Erros, .. paginacao.Erros]);
        }

        var pagina = paginacao.Valor;
        var resultado = await consultas.ListarDoLojistaAsync(consulta.LojistaUsuarioId, status.Valor, pagina.Deslocamento, pagina.Tamanho, cancellationToken);
        var detalhes = await informacoes.CompletarAsync(
            consulta.LojistaUsuarioId, [.. resultado.Itens.Select(d => DetalheCobranca.Para(consulta.LojistaUsuarioId, d, catalogo))], cancellationToken);
        return Resultado.Ok(new PaginaDe<DetalheCobranca>([.. detalhes], pagina.Numero, pagina.Tamanho, resultado.TotalItens));
    }
}
