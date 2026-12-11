using System.Text.Json;
using Bank.SharedKernel.Mensageria.Transporte;
using Bank.SharedKernel.Mensageria.Persistencia;
using Bank.Modulos.Cartoes.Infrastructure.Persistencia;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.Modulos.Transferencias.Contratos;
using Bank.Modulos.Transferencias.Domain;
using Bank.Modulos.Transferencias.Infrastructure.Persistencia;
using Bank.SharedKernel;

namespace Bank.UnitTests.Mensageria;

/// <summary>
/// Conformidade dos contratos de mensageria (constituição, Princípio VII; specs/010-mensageria-rabbitmq,
/// FR-011, FR-025; contracts/evento-transferencia-concluida.md).
/// </summary>
public class ContratoEventosTests
{
    private static readonly DateTimeOffset OcorridoEm = new(2026, 11, 17, 15, 0, 0, TimeSpan.Zero);

    internal static TransferenciaConcluida Evento(string? descricao = "Pagamento almoço") => new(
        EventoId.De(Guid.CreateVersion7()),
        TransferenciaId.De(Guid.CreateVersion7()),
        UsuarioId.De(Guid.CreateVersion7()),
        UsuarioId.De(Guid.CreateVersion7()),
        150.50m,
        OcorridoEm,
        "Lucas Silva",
        "Cafeteria Grão Especial LTDA",
        descricao);

    [Fact]
    public void TransferenciaConcluida_SegueOContratoV1Revisado()
    {
        var evento = Evento();

        var outbox = EventoOutbox.De(EventoIntegracaoTransferencia.De(evento));

        Assert.Equal(("transferencia.concluida", 1, evento.EventoId, evento.OcorridoEm), (outbox.Tipo, outbox.Versao, outbox.Id, outbox.OcorridoEm));
        Assert.Null(outbox.PublicadoEm);

        using var payload = JsonDocument.Parse(outbox.Payload);
        var raiz = payload.RootElement;
        Assert.Equal(
            ["eventoId", "tipoEvento", "versao", "transferenciaId", "pagadorUsuarioId", "pagadorNome", "recebedorUsuarioId", "recebedorNome", "valor", "descricao", "ocorridoEm"],
            raiz.EnumerateObject().Select(p => p.Name));
        Assert.Equal(evento.EventoId.Valor, raiz.GetProperty("eventoId").GetGuid());
        Assert.Equal("TransferenciaConcluida", raiz.GetProperty("tipoEvento").GetString());
        Assert.Equal(1, raiz.GetProperty("versao").GetInt32());
        Assert.Equal(evento.TransferenciaId.Valor, raiz.GetProperty("transferenciaId").GetGuid());
        Assert.Equal(evento.PagadorUsuarioId.Valor, raiz.GetProperty("pagadorUsuarioId").GetGuid());
        Assert.Equal("Lucas Silva", raiz.GetProperty("pagadorNome").GetString());
        Assert.Equal(evento.RecebedorUsuarioId.Valor, raiz.GetProperty("recebedorUsuarioId").GetGuid());
        Assert.Equal("Cafeteria Grão Especial LTDA", raiz.GetProperty("recebedorNome").GetString());
        Assert.Equal("150.50", raiz.GetProperty("valor").GetRawText());
        Assert.Equal("Pagamento almoço", raiz.GetProperty("descricao").GetString());
        Assert.Equal(OcorridoEm, raiz.GetProperty("ocorridoEm").GetDateTimeOffset());
        Assert.Equal(TimeSpan.Zero, raiz.GetProperty("ocorridoEm").GetDateTimeOffset().Offset);
    }

    [Fact]
    public void TransferenciaConcluida_SemDescricao_SerializaNull()
    {
        using var payload = JsonDocument.Parse(EventoOutbox.De(EventoIntegracaoTransferencia.De(Evento(descricao: null))).Payload);

        Assert.Equal(JsonValueKind.Null, payload.RootElement.GetProperty("descricao").ValueKind);
    }

    /// <summary>
    /// Payload igual, byte a byte, ao serializado pela <c>main</c> antes da extração de Transferências
    /// (specs/020-modulo-transferencias, FR-010, RN-03; research R5).
    /// </summary>
    [Theory]
    [InlineData("Pagamento almoço", """{"eventoId":"019abf00-0000-7000-8000-000000000001","tipoEvento":"TransferenciaConcluida","versao":1,"transferenciaId":"019abf00-0000-7000-8000-000000000002","pagadorUsuarioId":"019abf00-0000-7000-8000-000000000003","pagadorNome":"Lucas Silva","recebedorUsuarioId":"019abf00-0000-7000-8000-000000000004","recebedorNome":"Cafeteria Gr\u00E3o Especial LTDA","valor":150.50,"descricao":"Pagamento almo\u00E7o","ocorridoEm":"2026-11-17T15:00:00+00:00"}""")]
    [InlineData(null, """{"eventoId":"019abf00-0000-7000-8000-000000000001","tipoEvento":"TransferenciaConcluida","versao":1,"transferenciaId":"019abf00-0000-7000-8000-000000000002","pagadorUsuarioId":"019abf00-0000-7000-8000-000000000003","pagadorNome":"Lucas Silva","recebedorUsuarioId":"019abf00-0000-7000-8000-000000000004","recebedorNome":"Cafeteria Gr\u00E3o Especial LTDA","valor":150.50,"descricao":null,"ocorridoEm":"2026-11-17T15:00:00+00:00"}""")]
    public void TransferenciaConcluida_PayloadIgualAoDeReferencia(string? descricao, string esperado)
    {
        var evento = new TransferenciaConcluida(
            EventoId.De(Guid.Parse("019abf00-0000-7000-8000-000000000001")),
            TransferenciaId.De(Guid.Parse("019abf00-0000-7000-8000-000000000002")),
            UsuarioId.De(Guid.Parse("019abf00-0000-7000-8000-000000000003")),
            UsuarioId.De(Guid.Parse("019abf00-0000-7000-8000-000000000004")),
            150.50m,
            OcorridoEm,
            "Lucas Silva",
            "Cafeteria Grão Especial LTDA",
            descricao);

        Assert.Equal(esperado, EventoIntegracaoTransferencia.De(evento).Payload);
    }
}

/// <summary>Contrato <c>cobranca.paga</c> v1, preparação da Fase 4 (specs/010-mensageria-rabbitmq, FR-012).</summary>
public class ContratoCobrancaPagaTests
{
    [Fact]
    public void CobrancaPaga_SegueOContratoV1()
    {
        var evento = new CobrancaPagaV1(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), 299.90m, "4242",
            new DateTimeOffset(2026, 11, 17, 15, 10, 0, TimeSpan.Zero));

        using var payload = JsonDocument.Parse(evento.Serializar());
        var raiz = payload.RootElement;
        Assert.Equal(
            ["eventoId", "tipoEvento", "versao", "cobrancaId", "lojistaUsuarioId", "pagadorUsuarioId", "valor", "ultimosDigitosCartao", "ocorridoEm"],
            raiz.EnumerateObject().Select(p => p.Name));
        Assert.Equal(("CobrancaPaga", 1, "299.90", "4242"),
            (raiz.GetProperty("tipoEvento").GetString(), raiz.GetProperty("versao").GetInt32(), raiz.GetProperty("valor").GetRawText(), raiz.GetProperty("ultimosDigitosCartao").GetString()));
    }

    /// <summary>
    /// Payload igual, byte a byte, ao serializado pela <c>main</c> antes da extração de Cobranças
    /// (specs/022-modulo-cobrancas, FR-012, SC-002; research R5).
    /// </summary>
    [Theory]
    [InlineData("Cafeteria Grão Especial LTDA", """{"eventoId":"019abf00-0000-7000-8000-000000000011","tipoEvento":"CobrancaPaga","versao":1,"cobrancaId":"019abf00-0000-7000-8000-000000000012","lojistaUsuarioId":"019abf00-0000-7000-8000-000000000013","pagadorUsuarioId":"019abf00-0000-7000-8000-000000000014","valor":299.90,"ultimosDigitosCartao":"4242","ocorridoEm":"2026-11-17T15:10:00+00:00","lojistaNome":"Cafeteria Gr\u00E3o Especial LTDA"}""")]
    [InlineData(null, """{"eventoId":"019abf00-0000-7000-8000-000000000011","tipoEvento":"CobrancaPaga","versao":1,"cobrancaId":"019abf00-0000-7000-8000-000000000012","lojistaUsuarioId":"019abf00-0000-7000-8000-000000000013","pagadorUsuarioId":"019abf00-0000-7000-8000-000000000014","valor":299.90,"ultimosDigitosCartao":"4242","ocorridoEm":"2026-11-17T15:10:00+00:00"}""")]
    public void CobrancaPaga_PayloadIgualAoDeReferencia(string? lojistaNome, string esperado)
    {
        var evento = new CobrancaPagaV1(
            Guid.Parse("019abf00-0000-7000-8000-000000000011"), Guid.Parse("019abf00-0000-7000-8000-000000000012"),
            Guid.Parse("019abf00-0000-7000-8000-000000000013"), Guid.Parse("019abf00-0000-7000-8000-000000000014"), 299.90m, "4242",
            new DateTimeOffset(2026, 11, 17, 15, 10, 0, TimeSpan.Zero), lojistaNome);

        Assert.Equal(esperado, evento.Serializar());
    }

    [Theory]
    [InlineData("424")]
    [InlineData("42424")]
    [InlineData("4242424242424242")]
    [InlineData("42a2")]
    public void CobrancaPaga_SoAceitaOsQuatroUltimosDigitos(string digitos)
    {
        Assert.Throws<ArgumentException>(() => new CobrancaPagaV1(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), 1m, digitos, DateTimeOffset.UtcNow));
    }
}

/// <summary>
/// <c>cartoes.fatura-paga</c> v1 com valor liberado zero (specs/027-pagamento-parcial-estorno, FR-007; T022): o contrato
/// não muda, e o consumidor do próprio módulo aceita o zero.
/// </summary>
public class ContratoFaturaPagaTests
{
    private static readonly DateTimeOffset Agora = Application.Cartoes.CartoesDeTeste.Agora;

    [Theory]
    [InlineData("0")]
    [InlineData("300.00")]
    public void FaturaPaga_ValorLiberadoZeroOuPositivo_SerializaELe(string valor)
    {
        var liberado = decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture);
        var cartao = Application.Cartoes.CartoesDeTeste.Cartao();
        var fatura = Application.Cartoes.CartoesDeTeste.Fatura(cartao);

        var evento = Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos.FaturaPagaV1.Criar(cartao, fatura, liberado, Agora);
        var corpo = JsonDocument.Parse(evento.Payload).RootElement;
        var leitura = new Bank.Modulos.Cartoes.Infrastructure.Mensageria.ManipuladorFaturaPaga(null!).Ler(
            new Bank.SharedKernel.Aplicacao.MensagemDeEvento(evento.Tipo, evento.Id.Valor.ToString(), evento.Versao, System.Text.Encoding.UTF8.GetBytes(evento.Payload)));

        Assert.Equal(["eventoId", "cartaoId", "cartaoBandeiraId", "faturaId", "competencia", "valorLiberado", "moeda", "ocorridoEm"], corpo.EnumerateObject().Select(p => p.Name));
        Assert.Equal(liberado, corpo.GetProperty("valorLiberado").GetDecimal());
        Assert.True(leitura.Valida, leitura.Erro);
        Assert.Equal(liberado, ((Bank.Modulos.Cartoes.Application.BandeiraExterna.FaturaPagaNoBank)leitura.Conteudo!).ValorLiberado);
    }

    [Fact]
    public void FaturaPaga_ValorNegativo_Invalido()
    {
        var corpo = $$"""{"eventoId":"{{Guid.NewGuid()}}","cartaoId":"{{Guid.NewGuid()}}","cartaoBandeiraId":"{{Guid.NewGuid()}}","faturaId":"{{Guid.NewGuid()}}","competencia":"2026-12","valorLiberado":-0.01,"moeda":"BRL","ocorridoEm":"2026-12-11T10:00:00Z"}""";

        var leitura = new Bank.Modulos.Cartoes.Infrastructure.Mensageria.ManipuladorFaturaPaga(null!).Ler(
            new Bank.SharedKernel.Aplicacao.MensagemDeEvento("cartoes.fatura-paga", Guid.NewGuid().ToString(), 1, System.Text.Encoding.UTF8.GetBytes(corpo)));

        Assert.False(leitura.Valida);
    }
}
