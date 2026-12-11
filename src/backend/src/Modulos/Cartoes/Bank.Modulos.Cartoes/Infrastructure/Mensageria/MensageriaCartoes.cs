using System.Globalization;
using System.Text.Json;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cartoes.Infrastructure.Mensageria;

/// <summary>Consumidores de Cartões (<c>eventos_processados.nome_consumidor</c>, chave dos manipuladores keyed).</summary>
internal static class NomesConsumidores
{
    public const string CompraRegistrada = "cartoes.bandeira.compra-registrada";
    public const string FaturaPaga = "cartoes.bandeira.fatura-paga";
    public const string FaturaVencida = "cartoes.bandeira.fatura-vencida";
    public const string EstornoSolicitado = "cartoes.bandeira.estorno-solicitado";
    public const string LimiteLiberado = "cartoes.bandeira.limite-liberado";
}

/// <summary>
/// Filas que Cartões consome para avisar a bandeira (specs/025-bandeira-externa, R7; contracts/eventos-cartoes-bandeira.md),
/// com a nova tentativa longa de <c>Cartoes:Bandeira:IntervalosNovaTentativaMs</c>.
/// </summary>
internal static class AssinaturasCartoes
{
    public static IReadOnlyList<AssinaturaDeEventos> Todas(IReadOnlyList<int> intervalosMs) =>
    [
        CompraRegistrada(intervalosMs),
        FaturaPaga(intervalosMs),
        FaturaVencida(intervalosMs),
        EstornoSolicitado(intervalosMs),
        LimiteLiberado(intervalosMs),
    ];

    public static AssinaturaDeEventos CompraRegistrada(IReadOnlyList<int> intervalosMs) => new(
        NomesConsumidores.CompraRegistrada, "cartoes.bandeira.compra-registrada.fila", CompraRegistradaV1.Tipo, ComFilasEspera: true)
    { IntervalosNovaTentativaMs = intervalosMs };

    public static AssinaturaDeEventos FaturaPaga(IReadOnlyList<int> intervalosMs) => new(
        NomesConsumidores.FaturaPaga, "cartoes.bandeira.fatura-paga.fila", FaturaPagaV1.Tipo, ComFilasEspera: true)
    { IntervalosNovaTentativaMs = intervalosMs };

    public static AssinaturaDeEventos FaturaVencida(IReadOnlyList<int> intervalosMs) => new(
        NomesConsumidores.FaturaVencida, "cartoes.bandeira.fatura-vencida.fila", FaturaVencidaV1.Tipo, ComFilasEspera: true)
    { IntervalosNovaTentativaMs = intervalosMs };

    /// <summary>Envio do estorno à bandeira (specs/027-pagamento-parcial-estorno, R7).</summary>
    public static AssinaturaDeEventos EstornoSolicitado(IReadOnlyList<int> intervalosMs) => new(
        NomesConsumidores.EstornoSolicitado, "cartoes.bandeira.estorno-solicitado.fila", EstornoSolicitadoV1.Tipo, ComFilasEspera: true)
    { IntervalosNovaTentativaMs = intervalosMs };

    /// <summary>Liberação de limite por abatimento ou crédito usado (R4).</summary>
    public static AssinaturaDeEventos LimiteLiberado(IReadOnlyList<int> intervalosMs) => new(
        NomesConsumidores.LimiteLiberado, "cartoes.bandeira.limite-liberado.fila", LimiteLiberadoV1.Tipo, ComFilasEspera: true)
    { IntervalosNovaTentativaMs = intervalosMs };
}

/// <summary>
/// Leitura dos eventos de Cartões para a bandeira: tipo e versão conferidos, campos obrigatórios presentes. Leitura
/// inválida vai para a DLQ sem nova tentativa (comportamento da mensageria). O motivo nunca repete o corpo.
/// </summary>
internal static class LeitorEventosCartoes
{
    public static LeituraDeEvento Ler<TLido>(MensagemDeEvento mensagem, string tipo, int versaoAtual, Func<TLido, (Guid? EventoId, int? Versao)> cabecalho, Func<TLido, object?> converter)
        where TLido : class
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        Guid? idDaMensagem = Guid.TryParse(mensagem.IdDaMensagem, out var id) ? id : null;
        if (!string.Equals(mensagem.Tipo, tipo, StringComparison.Ordinal))
        {
            return LeituraDeEvento.Invalida($"Tipo de evento desconhecido: '{mensagem.Tipo}'.", idDaMensagem);
        }

        TLido? lido;
        try
        {
            lido = JsonSerializer.Deserialize<TLido>(mensagem.Corpo.Span, EventosCartoesBandeira.Json);
        }
        catch (JsonException)
        {
            return LeituraDeEvento.Invalida("Corpo inválido.", idDaMensagem);
        }

        if (lido is null)
        {
            return LeituraDeEvento.Invalida("Corpo vazio.", idDaMensagem);
        }

        var (eventoId, versaoNoCorpo) = cabecalho(lido);
        var versao = mensagem.VersaoNoCabecalho ?? versaoNoCorpo ?? versaoAtual;
        if (versao != versaoAtual)
        {
            return LeituraDeEvento.Invalida($"Versão de schema não suportada: {versao.ToString(CultureInfo.InvariantCulture)}.", eventoId ?? idDaMensagem);
        }

        var conteudo = eventoId is { } e && e != Guid.Empty ? converter(lido) : null;
        return conteudo is null
            ? LeituraDeEvento.Invalida("Campos obrigatórios ausentes.", eventoId ?? idDaMensagem)
            : LeituraDeEvento.Ok(eventoId!.Value, conteudo);
    }

    public static bool Presente(Guid? valor) => valor is { } v && v != Guid.Empty;
}

internal sealed record CompraRegistradaLida(Guid? EventoId, int? Versao, Guid? CartaoId, Guid? CartaoBandeiraId, Guid? AutorizacaoBandeiraId, decimal? Valor);

internal sealed record FaturaPagaLida(Guid? EventoId, int? Versao, Guid? CartaoId, Guid? CartaoBandeiraId, Guid? FaturaId, decimal? ValorLiberado);

internal sealed record FaturaVencidaLida(Guid? EventoId, int? Versao, Guid? CartaoId, Guid? CartaoBandeiraId, Guid? FaturaId);

internal sealed record EstornoSolicitadoLido(Guid? EventoId, int? Versao, Guid? EstornoId, Guid? AutorizacaoBandeiraId);

internal sealed record LimiteLiberadoLido(Guid? EventoId, int? Versao, Guid? CartaoId, Guid? CartaoBandeiraId, Guid? LiberacaoId, decimal? Valor);

/// <summary>Consumidor <c>cartoes.bandeira.compra-registrada</c>: confirma a reserva na bandeira (FR-020).</summary>
internal sealed class ManipuladorCompraRegistrada(AvisosBandeira avisos) : IManipuladorDeEventos
{
    public string TipoEvento => CompraRegistradaV1.Tipo;

    public LeituraDeEvento Ler(MensagemDeEvento mensagem) =>
        LeitorEventosCartoes.Ler<CompraRegistradaLida>(mensagem, CompraRegistradaV1.Tipo, CompraRegistradaV1.VersaoAtual, l => (l.EventoId, l.Versao), l =>
            LeitorEventosCartoes.Presente(l.CartaoId) && LeitorEventosCartoes.Presente(l.AutorizacaoBandeiraId)
                ? new CompraRegistrada(CartaoId.De(l.CartaoId!.Value), AutorizacaoBandeiraId.De(l.AutorizacaoBandeiraId!.Value))
                : null);

    public Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        return avisos.ConfirmarCompraAsync((CompraRegistrada)leitura.Conteudo!, cancellationToken);
    }
}

/// <summary>Consumidor <c>cartoes.bandeira.fatura-paga</c>: libera o limite na bandeira (FR-008, FR-024).</summary>
internal sealed class ManipuladorFaturaPaga(AvisosBandeira avisos) : IManipuladorDeEventos
{
    public string TipoEvento => FaturaPagaV1.Tipo;

    public LeituraDeEvento Ler(MensagemDeEvento mensagem) =>
        LeitorEventosCartoes.Ler<FaturaPagaLida>(mensagem, FaturaPagaV1.Tipo, FaturaPagaV1.VersaoAtual, l => (l.EventoId, l.Versao), l =>
            LeitorEventosCartoes.Presente(l.CartaoId) && LeitorEventosCartoes.Presente(l.CartaoBandeiraId) && LeitorEventosCartoes.Presente(l.FaturaId)
                && l.ValorLiberado is >= 0 // 0: só quitou juros (specs/027-pagamento-parcial-estorno, FR-007)
                ? new FaturaPagaNoBank(CartaoId.De(l.CartaoId!.Value), CartaoBandeiraId.De(l.CartaoBandeiraId!.Value), FaturaId.De(l.FaturaId!.Value), l.ValorLiberado.Value)
                : null);

    public Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        return avisos.InformarPagamentoFaturaAsync((FaturaPagaNoBank)leitura.Conteudo!, cancellationToken);
    }
}

/// <summary>Consumidor <c>cartoes.bandeira.fatura-vencida</c>: marca a inadimplência na bandeira (FR-009, FR-025).</summary>
internal sealed class ManipuladorFaturaVencida(AvisosBandeira avisos) : IManipuladorDeEventos
{
    public string TipoEvento => FaturaVencidaV1.Tipo;

    public LeituraDeEvento Ler(MensagemDeEvento mensagem) =>
        LeitorEventosCartoes.Ler<FaturaVencidaLida>(mensagem, FaturaVencidaV1.Tipo, FaturaVencidaV1.VersaoAtual, l => (l.EventoId, l.Versao), l =>
            LeitorEventosCartoes.Presente(l.CartaoId) && LeitorEventosCartoes.Presente(l.CartaoBandeiraId) && LeitorEventosCartoes.Presente(l.FaturaId)
                ? new FaturaVencidaNoBank(CartaoId.De(l.CartaoId!.Value), CartaoBandeiraId.De(l.CartaoBandeiraId!.Value), FaturaId.De(l.FaturaId!.Value))
                : null);

    public Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        return avisos.InformarInadimplenciaAsync((FaturaVencidaNoBank)leitura.Conteudo!, cancellationToken);
    }
}

/// <summary>Consumidor <c>cartoes.bandeira.estorno-solicitado</c>: envia o estorno à bandeira (specs/027-pagamento-parcial-estorno, R7).</summary>
internal sealed class ManipuladorEstornoSolicitado(AvisosBandeira avisos) : IManipuladorDeEventos
{
    public string TipoEvento => EstornoSolicitadoV1.Tipo;

    public LeituraDeEvento Ler(MensagemDeEvento mensagem) =>
        LeitorEventosCartoes.Ler<EstornoSolicitadoLido>(mensagem, EstornoSolicitadoV1.Tipo, EstornoSolicitadoV1.VersaoAtual, l => (l.EventoId, l.Versao), l =>
            LeitorEventosCartoes.Presente(l.EstornoId) && LeitorEventosCartoes.Presente(l.AutorizacaoBandeiraId)
                ? new EstornoSolicitadoNoBank(EstornoId.De(l.EstornoId!.Value), AutorizacaoBandeiraId.De(l.AutorizacaoBandeiraId!.Value))
                : null);

    public Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        return avisos.SolicitarEstornoAsync((EstornoSolicitadoNoBank)leitura.Conteudo!, cancellationToken);
    }
}

/// <summary>Consumidor <c>cartoes.bandeira.limite-liberado</c>: libera o limite na bandeira (R4).</summary>
internal sealed class ManipuladorLimiteLiberado(AvisosBandeira avisos) : IManipuladorDeEventos
{
    public string TipoEvento => LimiteLiberadoV1.Tipo;

    public LeituraDeEvento Ler(MensagemDeEvento mensagem) =>
        LeitorEventosCartoes.Ler<LimiteLiberadoLido>(mensagem, LimiteLiberadoV1.Tipo, LimiteLiberadoV1.VersaoAtual, l => (l.EventoId, l.Versao), l =>
            LeitorEventosCartoes.Presente(l.CartaoId) && LeitorEventosCartoes.Presente(l.CartaoBandeiraId) && LeitorEventosCartoes.Presente(l.LiberacaoId)
                && l.Valor is > 0
                ? new LimiteLiberadoNoBank(CartaoId.De(l.CartaoId!.Value), CartaoBandeiraId.De(l.CartaoBandeiraId!.Value), l.LiberacaoId!.Value, l.Valor.Value)
                : null);

    public Task ProcessarAsync(LeituraDeEvento leitura, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(leitura);
        return avisos.LiberarLimiteAsync((LimiteLiberadoNoBank)leitura.Conteudo!, cancellationToken);
    }
}
