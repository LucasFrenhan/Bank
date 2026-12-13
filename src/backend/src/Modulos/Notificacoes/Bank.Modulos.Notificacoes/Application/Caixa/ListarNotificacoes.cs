using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Domain;
using Bank.Modulos.Notificacoes.Application.Retencao;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Notificacoes.Application.Caixa;

/// <summary>Parâmetros como chegam da query string.</summary>
internal sealed record ListarNotificacoesConsulta(UsuarioId UsuarioId, string? Pagina, string? TamanhoPagina, string? SomenteNaoLidas);

/// <summary>
/// Notificações do usuário, das mais novas para as mais antigas, dentro da retenção (specs/028-notificacoes-clientes,
/// FR-016, FR-022), com a localização das faturas da página (specs/029-notificacoes-frontend, R2).
/// </summary>
internal sealed class ListarNotificacoes(ICaixaNotificacoes caixa, LocalizacaoRecursos localizacao, IOptions<NotificacoesOptions> opcoes, TimeProvider relogio)
{
    public const string CampoSomenteNaoLidas = "somenteNaoLidas";

    public async Task<Resultado<PaginaDe<NotificacaoLocalizada>>> ExecutarAsync(ListarNotificacoesConsulta consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var paginacao = Paginacao.Ler(consulta.Pagina, consulta.TamanhoPagina);
        var somenteNaoLidas = LerSomenteNaoLidas(consulta.SomenteNaoLidas);
        if (!paginacao.Sucesso || !somenteNaoLidas.Sucesso)
        {
            return Resultado.Falha<PaginaDe<NotificacaoLocalizada>>([.. paginacao.Erros, .. somenteNaoLidas.Erros]);
        }

        var pagina = paginacao.Valor;
        var corte = opcoes.Value.Corte(relogio.GetUtcNow());
        var resultado = await caixa.ListarAsync(consulta.UsuarioId, somenteNaoLidas.Valor, corte, pagina.Deslocamento, pagina.Tamanho, cancellationToken);
        var itens = await localizacao.LocalizarAsync(consulta.UsuarioId, resultado.Itens, cancellationToken);
        return Resultado.Ok(new PaginaDe<NotificacaoLocalizada>(itens, pagina.Numero, pagina.Tamanho, resultado.TotalItens));
    }

    private static Resultado<bool> LerSomenteNaoLidas(string? texto) => texto switch
    {
        null => Resultado.Ok(false),
        _ when bool.TryParse(texto, out var valor) => Resultado.Ok(valor),
        _ => Resultado.Falha<bool>(Erro.Validacao(CampoSomenteNaoLidas, "Use true ou false.")),
    };
}
