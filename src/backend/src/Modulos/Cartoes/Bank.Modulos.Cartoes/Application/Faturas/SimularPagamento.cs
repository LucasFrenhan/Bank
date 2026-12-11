using System.Globalization;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Cartoes;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Cartoes.Application.Faturas;

/// <summary>Parâmetros como chegam da query string.</summary>
internal sealed record SimularPagamentoConsulta(UsuarioId UsuarioId, string? Competencia, string? Valor, string? Sequencia = null);

/// <summary>
/// Resultado da simulação (specs/027-pagamento-parcial-estorno, contracts/bank-api.md): com o total, restante e juros 0 e
/// sem competência de destino.
/// </summary>
internal sealed record SimulacaoPagamento(
    decimal Valor, decimal ValorAPagar, decimal Restante, decimal TaxaJurosPercentual, decimal Juros, CompetenciaFatura? CompetenciaDestino);

/// <summary>
/// Simula o pagamento de parte da fatura disponível ou vencida (specs/027-pagamento-parcial-estorno, US4; research R2):
/// usa o mesmo <see cref="QuitacaoFatura"/> do pagamento, para a tela não refazer o arredondamento. Só leitura.
/// </summary>
internal sealed class SimularPagamento(
    ICartaoRepositorio cartoes,
    IFaturaConsultas faturas,
    IOptionsMonitor<CartoesOptions> opcoes,
    CalendarioBrasilia calendario,
    TimeProvider relogio)
{
    public async Task<Resultado<SimulacaoPagamento>> ExecutarAsync(SimularPagamentoConsulta consulta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var competencia = CompetenciaFatura.Criar(consulta.Competencia);
        var sequencia = ObterFatura.LerSequencia(consulta.Sequencia);
        var valor = LerValor(consulta.Valor);
        if (!competencia.Sucesso || !sequencia.Sucesso || !valor.Sucesso)
        {
            return Resultado.Falha<SimulacaoPagamento>([.. competencia.Erros, .. sequencia.Erros, .. valor.Erros]);
        }

        var cartao = await cartoes.ObterDoUsuarioAsync(consulta.UsuarioId, cancellationToken);
        if (cartao is null)
        {
            return Resultado.Falha<SimulacaoPagamento>(ErrosCartao.NaoEncontrado);
        }

        var agora = relogio.AgoraEmMicrossegundos();
        var hoje = calendario.Hoje(agora).Data;
        var fatura = await faturas.ObterAsync(cartao.Id, competencia.Valor, sequencia.Valor, cancellationToken);
        if (fatura is null)
        {
            return Resultado.Falha<SimulacaoPagamento>(
                sequencia.Valor == 1 && competencia.Valor == CompetenciaFatura.De(hoje) ? ErrosFatura.NaoDisponivel : ErrosFatura.NaoEncontrada);
        }

        if (fatura.Situacao(hoje) is not (SituacaoFatura.Disponivel or SituacaoFatura.Vencida))
        {
            return Resultado.Falha<SimulacaoPagamento>(ErrosFatura.NaoDisponivel);
        }

        var configuracao = opcoes.CurrentValue;
        var quitacao = fatura.Quitacao(hoje, configuracao.JurosAtrasoMensalPercentual, configuracao.PagamentoMinimoPercentual);
        var pago = quitacao.Validar(valor.Valor);
        if (!pago.Sucesso)
        {
            return Resultado.Falha<SimulacaoPagamento>(pago.Erros);
        }

        var partilha = quitacao.Partilhar(pago.Valor);
        var taxa = configuracao.JurosSaldoAnteriorMensalPercentual;
        return Resultado.Ok(new SimulacaoPagamento(
            partilha.Pago,
            quitacao.APagar,
            partilha.Restante,
            taxa,
            partilha.Parcial ? QuitacaoFatura.JurosDoRestante(partilha.Restante, taxa) : 0.00m,
            partilha.Parcial ? fatura.CompetenciaDoRestante(hoje) : null));
    }

    private static Resultado<decimal> LerValor(string? texto) =>
        decimal.TryParse(texto, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor)
            ? Resultado.Ok(valor)
            : Resultado.Falha<decimal>(Erro.Validacao(QuitacaoFatura.Campo, "Informe o valor com ponto decimal, por exemplo 300.00."));
}
