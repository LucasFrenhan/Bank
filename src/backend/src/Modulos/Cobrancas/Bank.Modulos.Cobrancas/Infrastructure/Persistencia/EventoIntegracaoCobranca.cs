using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia;

/// <summary>
/// Conversão do evento de domínio <see cref="CobrancaPaga"/> para a mensagem <c>cobranca.paga</c> v1 e para o
/// <see cref="EventoDeIntegracao"/> gravado pela saída de eventos (specs/022-modulo-cobrancas, FR-012, FR-013; research
/// R5). O payload é o mesmo de antes, byte a byte.
/// </summary>
internal static class EventoIntegracaoCobranca
{
    public static CobrancaPagaV1 Mensagem(CobrancaPaga evento)
    {
        ArgumentNullException.ThrowIfNull(evento);

        return new CobrancaPagaV1(
            evento.EventoId.Valor,
            evento.CobrancaId.Valor,
            evento.LojistaUsuarioId.Valor,
            evento.PagadorUsuarioId.Valor,
            evento.Valor,
            evento.UltimosDigitosCartao,
            evento.OcorridoEm,
            evento.LojistaNome);
    }

    public static EventoDeIntegracao De(CobrancaPaga evento) =>
        new(evento.EventoId, CobrancaPagaV1.Tipo, CobrancaPagaV1.VersaoAtual, Mensagem(evento).Serializar(), evento.OcorridoEm);

    /// <summary><c>cobranca.emitida</c> v1 (specs/028-notificacoes-clientes, contracts/eventos.md §1).</summary>
    public static CobrancaEmitidaV1 Mensagem(CobrancaEmitida evento)
    {
        ArgumentNullException.ThrowIfNull(evento);

        return new CobrancaEmitidaV1(
            evento.EventoId.Valor,
            evento.CobrancaId.Valor,
            evento.LojistaUsuarioId.Valor,
            evento.LojistaNome,
            evento.DestinatarioUsuarioId?.Valor,
            evento.Valor,
            evento.OcorridoEm);
    }

    public static EventoDeIntegracao De(CobrancaEmitida evento) =>
        new(evento.EventoId, CobrancaEmitidaV1.Tipo, CobrancaEmitidaV1.VersaoAtual, Mensagem(evento).Serializar(), evento.OcorridoEm);

    /// <summary><c>cobranca.recusada</c> v1 (specs/030-cobrancas-recebidas, contracts/eventos.md §1).</summary>
    public static CobrancaRecusadaV1 Mensagem(CobrancaRecusada evento)
    {
        ArgumentNullException.ThrowIfNull(evento);

        return new CobrancaRecusadaV1(
            evento.EventoId.Valor,
            evento.CobrancaId.Valor,
            evento.LojistaUsuarioId.Valor,
            evento.DestinatarioUsuarioId.Valor,
            evento.DestinatarioNome,
            evento.Valor,
            evento.OcorridoEm);
    }

    /// <summary><c>cobranca.expirada</c> v1 (specs/030-cobrancas-recebidas, contracts/eventos.md §2).</summary>
    public static CobrancaExpiradaV1 Mensagem(CobrancaExpirada evento)
    {
        ArgumentNullException.ThrowIfNull(evento);

        return new CobrancaExpiradaV1(
            evento.EventoId.Valor,
            evento.CobrancaId.Valor,
            evento.LojistaUsuarioId.Valor,
            evento.DestinatarioUsuarioId.Valor,
            evento.DestinatarioNome,
            evento.Valor,
            evento.ValidaAte,
            evento.OcorridoEm);
    }

    /// <summary><c>cobranca.cancelada</c> v1 (specs/030-cobrancas-recebidas, contracts/eventos.md §3).</summary>
    public static CobrancaCanceladaV1 Mensagem(CobrancaCancelada evento)
    {
        ArgumentNullException.ThrowIfNull(evento);

        return new CobrancaCanceladaV1(
            evento.EventoId.Valor,
            evento.CobrancaId.Valor,
            evento.LojistaUsuarioId.Valor,
            evento.LojistaNome,
            evento.DestinatarioUsuarioId?.Valor,
            evento.Valor,
            evento.OcorridoEm);
    }

    /// <summary>O encerramento sem pagamento, no contrato do tipo dele (specs/030-cobrancas-recebidas, data-model §2).</summary>
    public static EventoDeIntegracao De(EncerramentoCobranca evento) => evento switch
    {
        CobrancaRecusada recusada => new(recusada.EventoId, CobrancaRecusadaV1.Tipo, CobrancaRecusadaV1.VersaoAtual, Mensagem(recusada).Serializar(), recusada.OcorridoEm),
        CobrancaExpirada expirada => new(expirada.EventoId, CobrancaExpiradaV1.Tipo, CobrancaExpiradaV1.VersaoAtual, Mensagem(expirada).Serializar(), expirada.OcorridoEm),
        CobrancaCancelada cancelada => new(cancelada.EventoId, CobrancaCanceladaV1.Tipo, CobrancaCanceladaV1.VersaoAtual, Mensagem(cancelada).Serializar(), cancelada.OcorridoEm),
        _ => throw new ArgumentException("Encerramento sem contrato de mensageria.", nameof(evento)),
    };
}
