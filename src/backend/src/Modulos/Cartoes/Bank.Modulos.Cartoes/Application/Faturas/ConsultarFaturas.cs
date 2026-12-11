using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Application.Faturas;

/// <summary>Competência em relação ao ciclo de hoje (specs/026-parcelamento-compras, FR-014).</summary>
internal enum PeriodoFatura
{
    Passada,
    Atual,
    Futura,
}

/// <summary>Fatura no dia da consulta (specs/014-cartao-credito-cobrancas, FR-025, FR-027, FR-028a).</summary>
/// <param name="Sequencia">1 normalmente; maior quando a competência teve fatura adiantada (specs/026-parcelamento-compras, R4).</param>
/// <param name="ValorAPagar">Total com os juros de hoje; nulo se não estiver disponível nem vencida.</param>
/// <param name="Adiantada">Paga antes do fechamento (specs/026-parcelamento-compras, FR-016).</param>
/// <param name="Adiantamento">Se pode ser adiantada agora e, se não, o motivo (FR-016a).</param>
/// <param name="PagamentoMinimo">Mínimo do pagamento parcial; nulo se não estiver disponível nem vencida (specs/027-pagamento-parcial-estorno, FR-002).</param>
/// <param name="PagamentoParcial">Paga com menos que o valor a pagar (specs/027-pagamento-parcial-estorno, R1).</param>
/// <param name="CreditoDisponivel">Crédito de estorno ainda não usado na fatura aberta (specs/027-pagamento-parcial-estorno, R3).</param>
internal sealed record DetalheFatura(
    CompetenciaFatura Competencia,
    short Sequencia,
    PeriodoFatura Periodo,
    DateOnly Inicio,
    DateOnly Fechamento,
    DateOnly Vencimento,
    SituacaoFatura Situacao,
    decimal Total,
    int DiasAtraso,
    decimal Juros,
    decimal? ValorAPagar,
    DateTimeOffset? PagaEm,
    decimal? ValorPago,
    IReadOnlyList<ItemFatura> Lancamentos,
    bool Adiantada,
    AdiantamentoFatura Adiantamento,
    decimal? PagamentoMinimo = null,
    bool PagamentoParcial = false,
    decimal CreditoDisponivel = 0.00m)
{
    public static DetalheFatura De(
        Fatura fatura, DateOnly hoje, decimal taxaJurosMensal, IReadOnlyList<ItemFatura> lancamentos, bool existeVencida, decimal minimoPercentual = 30.00m)
    {
        ArgumentNullException.ThrowIfNull(fatura);

        var situacao = fatura.Situacao(hoje);
        var aPagar = situacao is SituacaoFatura.Disponivel or SituacaoFatura.Vencida ? fatura.CalcularPagamento(hoje, taxaJurosMensal) : null;
        var quitacao = aPagar is null ? null : fatura.Quitacao(hoje, taxaJurosMensal, minimoPercentual);
        var competencia = CompetenciaFatura.DoMes(fatura.Competencia);
        var atual = CompetenciaFatura.De(hoje).PrimeiroDiaDoMes;

        return new DetalheFatura(
            competencia,
            fatura.Sequencia,
            competencia.PrimeiroDiaDoMes < atual ? PeriodoFatura.Passada
                : competencia.PrimeiroDiaDoMes == atual ? PeriodoFatura.Atual : PeriodoFatura.Futura,
            fatura.Inicio,
            fatura.Fechamento,
            fatura.Vencimento,
            situacao,
            fatura.Total,
            fatura.DiasAtraso ?? aPagar?.DiasAtraso ?? 0,
            fatura.Juros ?? aPagar?.Juros ?? 0.00m,
            aPagar?.ValorAPagar,
            fatura.PagaEm,
            fatura.ValorPago,
            lancamentos,
            fatura.Adiantada,
            fatura.PodeAdiantar(hoje, existeVencida),
            quitacao?.Minimo,
            fatura.Parcial,
            situacao == SituacaoFatura.Aberta ? ApuracaoCreditos.Sobra(fatura) : 0.00m);
    }
}

/// <summary>Parâmetros como chegam da query string.</summary>
internal sealed record ListarFaturasConsulta(UsuarioId UsuarioId, string? Pagina, string? TamanhoPagina);

/// <summary>
/// Faturas do cartão, da mais nova para a mais antiga (competência e sequência decrescentes), com a do ciclo atual mesmo
/// sem compras (FR-027) e as futuras que já têm parcelas (specs/026-parcelamento-compras, FR-014).
/// </summary>
internal sealed class ListarFaturas(
    ICartaoRepositorio cartoes,
    IFaturaConsultas faturas,
    IOptionsMonitor<CartoesOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio)
{
    public async Task<Resultado<PaginaDe<DetalheFatura>>> ExecutarAsync(ListarFaturasConsulta consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var paginacao = Paginacao.Ler(consulta.Pagina, consulta.TamanhoPagina);
        if (!paginacao.Sucesso)
        {
            return Resultado.Falha<PaginaDe<DetalheFatura>>(paginacao.Erros);
        }

        var cartao = await cartoes.ObterDoUsuarioAsync(consulta.UsuarioId, cancellationToken);
        if (cartao is null)
        {
            return Resultado.Falha<PaginaDe<DetalheFatura>>(ErrosCartao.NaoEncontrado);
        }

        var agora = relogio.AgoraEmMicrossegundos();
        var hoje = calendario.Hoje(agora).Data;
        var atual = CompetenciaFatura.De(hoje);
        var todas = (await faturas.ListarAsync(cartao.Id, cancellationToken)).ToList();
        if (!todas.Exists(f => f.Competencia == atual.PrimeiroDiaDoMes))
        {
            todas.Add(Fatura.Abrir(cartao.Id, atual, 1, agora)); // só para exibição: nada é gravado
        }

        var pagina = paginacao.Valor;
        var taxa = opcoes.CurrentValue.JurosAtrasoMensalPercentual;
        var minimo = opcoes.CurrentValue.PagamentoMinimoPercentual;
        var existeVencida = todas.Exists(f => f.Situacao(hoje) == SituacaoFatura.Vencida);
        return Resultado.Ok(new PaginaDe<DetalheFatura>(
            [.. todas.OrderByDescending(f => f.Competencia).ThenByDescending(f => f.Sequencia).Skip(pagina.Deslocamento).Take(pagina.Tamanho).Select(f => DetalheFatura.De(f, hoje, taxa, [], existeVencida, minimo))],
            pagina.Numero,
            pagina.Tamanho,
            todas.Count));
    }
}

/// <param name="Sequencia">Opcional; sem ela, a de sequência 1 (specs/026-parcelamento-compras).</param>
internal sealed record ObterFaturaConsulta(UsuarioId UsuarioId, string? Competencia, string? Sequencia = null);

/// <summary>Detalhe de uma fatura do próprio cartão (FR-027), por competência e sequência.</summary>
internal sealed class ObterFatura(
    ICartaoRepositorio cartoes,
    IFaturaConsultas faturas,
    IOptionsMonitor<CartoesOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio)
{
    public async Task<Resultado<DetalheFatura>> ExecutarAsync(ObterFaturaConsulta consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var competencia = CompetenciaFatura.Criar(consulta.Competencia);
        var sequencia = LerSequencia(consulta.Sequencia);
        var erros = competencia.Erros.Concat(sequencia.Erros).ToList();
        if (erros.Count > 0)
        {
            return Resultado.Falha<DetalheFatura>(erros);
        }

        var cartao = await cartoes.ObterDoUsuarioAsync(consulta.UsuarioId, cancellationToken);
        return cartao is null
            ? Resultado.Falha<DetalheFatura>(ErrosCartao.NaoEncontrado)
            : await DetalharAsync(cartao.Id, competencia.Valor, cancellationToken, sequencia.Valor);
    }

    /// <summary>Sequência da query string: ausente vale 1; senão inteiro de 1 a 32767.</summary>
    internal static Resultado<short> LerSequencia(string? texto) =>
        texto is null ? Resultado.Ok<short>(1)
        : short.TryParse(texto, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var sequencia) && sequencia >= 1
            ? Resultado.Ok(sequencia)
            : Resultado.Falha<short>(Erro.Validacao("sequencia", "Informe a sequência como um número inteiro a partir de 1."));

    internal async Task<Resultado<DetalheFatura>> DetalharAsync(
        CartaoId cartaoId, CompetenciaFatura competencia, CancellationToken cancellationToken, short sequencia = 1)
    {
        var agora = relogio.AgoraEmMicrossegundos();
        var hoje = calendario.Hoje(agora).Data;
        var taxa = opcoes.CurrentValue.JurosAtrasoMensalPercentual;
        var minimo = opcoes.CurrentValue.PagamentoMinimoPercentual;

        var fatura = await faturas.ObterAsync(cartaoId, competencia, sequencia, cancellationToken);
        if (fatura is not null)
        {
            // A vencida só importa para o adiantamento de fatura aberta com valor (FR-016a).
            var existeVencida = fatura.Situacao(hoje) == SituacaoFatura.Aberta && fatura.Total > 0
                && await faturas.ExisteVencidaAsync(cartaoId, hoje, cancellationToken);
            return Resultado.Ok(DetalheFatura.De(fatura, hoje, taxa, await faturas.ListarLancamentosAsync(fatura.Id, cancellationToken), existeVencida, minimo));
        }

        return sequencia == 1 && competencia == CompetenciaFatura.De(hoje)
            ? Resultado.Ok(DetalheFatura.De(Fatura.Abrir(cartaoId, competencia, 1, agora), hoje, taxa, [], existeVencida: false))
            : Resultado.Falha<DetalheFatura>(ErrosFatura.NaoEncontrada);
    }
}
