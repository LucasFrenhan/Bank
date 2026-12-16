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

/// <summary>
/// <c>cartoes.estorno-solicitado</c> e <c>cartoes.limite-liberado</c> v1 (specs/027-pagamento-parcial-estorno,
/// contracts/bandeira-api.md; T063): campos do contrato, leitura pelo consumidor do próprio módulo e valores inválidos.
/// </summary>
public class ContratoEventosEstornoTests
{
    private static readonly DateTimeOffset Agora = Application.Cartoes.CartoesDeTeste.Agora;

    private static Bank.SharedKernel.Aplicacao.MensagemDeEvento Mensagem(string tipo, string corpo) =>
        new(tipo, Guid.NewGuid().ToString(), 1, System.Text.Encoding.UTF8.GetBytes(corpo));

    [Fact]
    public void EstornoSolicitado_CamposDoContrato_SerializaELe()
    {
        var cartao = Application.Cartoes.CartoesDeTeste.Cartao();
        var compra = Application.Cartoes.CartoesDeTeste.Pagar(Application.Cartoes.CartoesDeTeste.Cobranca(100m), cartao, Application.Cartoes.CartoesDeTeste.Fatura(cartao)).Compra;
        var estorno = Bank.Modulos.Cartoes.Domain.Estorno.PeloCobrador(compra, Guid.NewGuid(), Agora);
        var autorizacao = Bank.Modulos.Cartoes.Domain.AutorizacaoBandeiraId.De(Guid.NewGuid());

        var evento = Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos.EstornoSolicitadoV1.Criar(estorno, autorizacao, Agora);
        var corpo = JsonDocument.Parse(evento.Payload).RootElement;
        var leitura = new Bank.Modulos.Cartoes.Infrastructure.Mensageria.ManipuladorEstornoSolicitado(null!).Ler(
            new Bank.SharedKernel.Aplicacao.MensagemDeEvento(evento.Tipo, evento.Id.Valor.ToString(), evento.Versao, System.Text.Encoding.UTF8.GetBytes(evento.Payload)));

        Assert.Equal(("cartoes.estorno-solicitado", 1), (evento.Tipo, evento.Versao));
        Assert.Equal(["eventoId", "estornoId", "autorizacaoBandeiraId", "ocorridoEm"], corpo.EnumerateObject().Select(p => p.Name));
        Assert.True(leitura.Valida, leitura.Erro);
        Assert.Equal(
            new Bank.Modulos.Cartoes.Application.BandeiraExterna.EstornoSolicitadoNoBank(estorno.Id, autorizacao),
            leitura.Conteudo);
    }

    [Fact]
    public void EstornoSolicitado_SemAutorizacao_Invalido()
    {
        var corpo = $$"""{"eventoId":"{{Guid.NewGuid()}}","estornoId":"{{Guid.NewGuid()}}","autorizacaoBandeiraId":"{{Guid.Empty}}","ocorridoEm":"2026-12-11T10:00:00Z"}""";

        Assert.False(new Bank.Modulos.Cartoes.Infrastructure.Mensageria.ManipuladorEstornoSolicitado(null!).Ler(Mensagem("cartoes.estorno-solicitado", corpo)).Valida);
    }

    [Fact]
    public void LimiteLiberado_CamposDoContrato_SerializaELe()
    {
        var cartao = Application.Cartoes.CartoesDeTeste.Cartao();
        var liberacao = Guid.NewGuid();

        var evento = Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos.LimiteLiberadoV1.Criar(cartao, liberacao, 196.00m, Agora);
        var corpo = JsonDocument.Parse(evento.Payload).RootElement;
        var leitura = new Bank.Modulos.Cartoes.Infrastructure.Mensageria.ManipuladorLimiteLiberado(null!).Ler(
            new Bank.SharedKernel.Aplicacao.MensagemDeEvento(evento.Tipo, evento.Id.Valor.ToString(), evento.Versao, System.Text.Encoding.UTF8.GetBytes(evento.Payload)));

        Assert.Equal(("cartoes.limite-liberado", 1), (evento.Tipo, evento.Versao));
        Assert.Equal(["eventoId", "cartaoId", "cartaoBandeiraId", "liberacaoId", "valor", "moeda", "ocorridoEm"], corpo.EnumerateObject().Select(p => p.Name));
        Assert.Equal(("196.00", "BRL"), (corpo.GetProperty("valor").GetRawText(), corpo.GetProperty("moeda").GetString()));
        Assert.True(leitura.Valida, leitura.Erro);
        Assert.Equal(
            new Bank.Modulos.Cartoes.Application.BandeiraExterna.LimiteLiberadoNoBank(cartao.Id, cartao.CartaoBandeiraId!.Value, liberacao, 196.00m),
            leitura.Conteudo);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1.00")]
    public void LimiteLiberado_ValorNaoPositivo_Invalido(string valor)
    {
        var corpo = $$"""{"eventoId":"{{Guid.NewGuid()}}","cartaoId":"{{Guid.NewGuid()}}","cartaoBandeiraId":"{{Guid.NewGuid()}}","liberacaoId":"{{Guid.NewGuid()}}","valor":{{valor}},"moeda":"BRL","ocorridoEm":"2026-12-11T10:00:00Z"}""";

        Assert.False(new Bank.Modulos.Cartoes.Infrastructure.Mensageria.ManipuladorLimiteLiberado(null!).Ler(Mensagem("cartoes.limite-liberado", corpo)).Valida);
    }

    [Fact]
    public void LimiteLiberado_ValorZero_NaoCriaOEvento()
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos.LimiteLiberadoV1.Criar(Application.Cartoes.CartoesDeTeste.Cartao(), Guid.NewGuid(), 0m, Agora));
    }
}

/// <summary>
/// Eventos públicos de fatura para o titular (specs/028-notificacoes-clientes, contracts/eventos.md §2 e §3; T030): campos
/// e ordem do contrato, competência, moeda e vencimento no formato combinado e só os 4 últimos dígitos.
/// </summary>
public class ContratoEventosFaturaTests
{
    private const string Referencia =
        """{"eventoId":"0193a7c2-7b00-7000-8000-0000000000a2","tipoEvento":"{TIPO}","versao":1,"faturaId":"0193a7c2-7b00-7000-8000-0000000000f1","cartaoId":"0193a7c2-7b00-7000-8000-0000000000e1","titularUsuarioId":"0193a7c2-7b00-7000-8000-0000000000a9","ultimosDigitosCartao":"1234","competencia":"2026-12","valor":1234.56,"moeda":"BRL","vencimento":"2027-01-10","ocorridoEm":"2026-12-12T09:00:00+00:00"}""";

    private static readonly DateTimeOffset OcorridoEm = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    private static string Serializar(string tipo, string digitos = "1234") => tipo switch
    {
        "FaturaLiberada" => new Bank.Modulos.Cartoes.Contratos.FaturaLiberadaV1(
            Guid.Parse("0193a7c2-7b00-7000-8000-0000000000a2"), Guid.Parse("0193a7c2-7b00-7000-8000-0000000000f1"),
            Guid.Parse("0193a7c2-7b00-7000-8000-0000000000e1"), Guid.Parse("0193a7c2-7b00-7000-8000-0000000000a9"), digitos,
            new DateOnly(2026, 12, 1), 1234.56m, new DateOnly(2027, 1, 10), OcorridoEm).Serializar(),
        _ => new Bank.Modulos.Cartoes.Contratos.LembreteVencimentoGeradoV1(
            Guid.Parse("0193a7c2-7b00-7000-8000-0000000000a2"), Guid.Parse("0193a7c2-7b00-7000-8000-0000000000f1"),
            Guid.Parse("0193a7c2-7b00-7000-8000-0000000000e1"), Guid.Parse("0193a7c2-7b00-7000-8000-0000000000a9"), digitos,
            new DateOnly(2026, 12, 1), 1234.56m, new DateOnly(2027, 1, 10), OcorridoEm).Serializar(),
    };

    [Theory]
    [InlineData("FaturaLiberada")]
    [InlineData("LembreteVencimentoGerado")]
    public void PayloadIgualAoDoContrato(string tipo) =>
        Assert.Equal(Referencia.Replace("{TIPO}", tipo, StringComparison.Ordinal), Serializar(tipo));

    [Fact]
    public void TiposEVersoes()
    {
        Assert.Equal(("cartoes.fatura-liberada", 1), (Bank.Modulos.Cartoes.Contratos.FaturaLiberadaV1.Tipo, Bank.Modulos.Cartoes.Contratos.FaturaLiberadaV1.VersaoAtual));
        Assert.Equal(("cartoes.lembrete-vencimento-gerado", 1),
            (Bank.Modulos.Cartoes.Contratos.LembreteVencimentoGeradoV1.Tipo, Bank.Modulos.Cartoes.Contratos.LembreteVencimentoGeradoV1.VersaoAtual));
    }

    [Theory]
    [InlineData("FaturaLiberada", "123")]
    [InlineData("FaturaLiberada", "12345")]
    [InlineData("FaturaLiberada", "1234567812345678")]
    [InlineData("LembreteVencimentoGerado", "12a4")]
    [InlineData("LembreteVencimentoGerado", "")]
    public void SoAceitaOsQuatroUltimosDigitos(string tipo, string digitos) =>
        Assert.Throws<ArgumentException>(() => Serializar(tipo, digitos));
}

/// <summary><c>cobranca.emitida</c> v1 (specs/028-notificacoes-clientes, contracts/eventos.md §1; T049).</summary>
public class ContratoCobrancaEmitidaTests
{
    private static string Serializar(Guid? destinatario) => new CobrancaEmitidaV1(
        Guid.Parse("0193a7c2-7b00-7000-8000-0000000000a1"), Guid.Parse("0193a7c2-7b00-7000-8000-0000000000c1"),
        Guid.Parse("0193a7c2-7b00-7000-8000-0000000000b1"), "Loja Exemplo Ltda", destinatario, 250.00m,
        new DateTimeOffset(2026, 12, 12, 15, 0, 0, TimeSpan.Zero)).Serializar();

    [Fact]
    public void Direcionada_CamposEOrdemDoContrato()
    {
        Assert.Equal(
            """{"eventoId":"0193a7c2-7b00-7000-8000-0000000000a1","tipoEvento":"CobrancaEmitida","versao":1,"cobrancaId":"0193a7c2-7b00-7000-8000-0000000000c1","lojistaUsuarioId":"0193a7c2-7b00-7000-8000-0000000000b1","lojistaNome":"Loja Exemplo Ltda","destinatarioUsuarioId":"0193a7c2-7b00-7000-8000-0000000000d1","valor":250.00,"moeda":"BRL","ocorridoEm":"2026-12-12T15:00:00+00:00"}""",
            Serializar(Guid.Parse("0193a7c2-7b00-7000-8000-0000000000d1")));
        Assert.Equal(("cobranca.emitida", 1), (CobrancaEmitidaV1.Tipo, CobrancaEmitidaV1.VersaoAtual));
    }

    [Fact]
    public void PorLink_OmiteODestinatario()
    {
        using var payload = JsonDocument.Parse(Serializar(null));

        Assert.Equal(
            ["eventoId", "tipoEvento", "versao", "cobrancaId", "lojistaUsuarioId", "lojistaNome", "valor", "moeda", "ocorridoEm"],
            payload.RootElement.EnumerateObject().Select(p => p.Name));
    }
}

/// <summary>Contratos do encerramento de cobrança sem pagamento (specs/030-cobrancas-recebidas, contracts/eventos.md).</summary>
public class ContratoEncerramentoCobrancaTests
{
    private static readonly Guid Evento = Guid.Parse("0193c700-0000-7000-8000-0000000000a1");
    private static readonly Guid Cobranca = Guid.Parse("0193c700-0000-7000-8000-0000000000c1");
    private static readonly Guid Lojista = Guid.Parse("0193c700-0000-7000-8000-0000000000b1");
    private static readonly Guid Destinataria = Guid.Parse("0193c700-0000-7000-8000-0000000000d1");
    private static readonly DateTimeOffset Em = new(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Recusada_CamposEOrdemDoContrato()
    {
        Assert.Equal(
            """{"eventoId":"0193c700-0000-7000-8000-0000000000a1","tipoEvento":"CobrancaRecusada","versao":1,"cobrancaId":"0193c700-0000-7000-8000-0000000000c1","lojistaUsuarioId":"0193c700-0000-7000-8000-0000000000b1","destinatarioUsuarioId":"0193c700-0000-7000-8000-0000000000d1","destinatarioNome":"Ana Souza","valor":250.00,"moeda":"BRL","ocorridoEm":"2026-12-16T15:00:00+00:00"}""",
            new CobrancaRecusadaV1(Evento, Cobranca, Lojista, Destinataria, "Ana Souza", 250.00m, Em).Serializar());
        Assert.Equal(("cobranca.recusada", 1), (CobrancaRecusadaV1.Tipo, CobrancaRecusadaV1.VersaoAtual));
    }

    [Fact]
    public void Expirada_CamposEOrdemDoContrato()
    {
        Assert.Equal(
            """{"eventoId":"0193c700-0000-7000-8000-0000000000a1","tipoEvento":"CobrancaExpirada","versao":1,"cobrancaId":"0193c700-0000-7000-8000-0000000000c1","lojistaUsuarioId":"0193c700-0000-7000-8000-0000000000b1","destinatarioUsuarioId":"0193c700-0000-7000-8000-0000000000d1","destinatarioNome":"Ana Souza","valor":250.00,"moeda":"BRL","validaAte":"2026-12-22","ocorridoEm":"2026-12-16T15:00:00+00:00"}""",
            new CobrancaExpiradaV1(Evento, Cobranca, Lojista, Destinataria, "Ana Souza", 250.00m, new DateOnly(2026, 12, 22), Em).Serializar());
        Assert.Equal(("cobranca.expirada", 1), (CobrancaExpiradaV1.Tipo, CobrancaExpiradaV1.VersaoAtual));
    }

    [Fact]
    public void Cancelada_CamposEOrdemDoContrato()
    {
        Assert.Equal(
            """{"eventoId":"0193c700-0000-7000-8000-0000000000a1","tipoEvento":"CobrancaCancelada","versao":1,"cobrancaId":"0193c700-0000-7000-8000-0000000000c1","lojistaUsuarioId":"0193c700-0000-7000-8000-0000000000b1","lojistaNome":"Loja Exemplo Ltda","destinatarioUsuarioId":"0193c700-0000-7000-8000-0000000000d1","valor":250.00,"moeda":"BRL","ocorridoEm":"2026-12-16T15:00:00+00:00"}""",
            new CobrancaCanceladaV1(Evento, Cobranca, Lojista, "Loja Exemplo Ltda", Destinataria, 250.00m, Em).Serializar());
        Assert.Equal(("cobranca.cancelada", 1), (CobrancaCanceladaV1.Tipo, CobrancaCanceladaV1.VersaoAtual));
    }

    [Fact]
    public void Cancelada_PorLink_OmiteADestinataria()
    {
        using var payload = JsonDocument.Parse(new CobrancaCanceladaV1(Evento, Cobranca, Lojista, "Loja Exemplo Ltda", null, 250.00m, Em).Serializar());

        Assert.Equal(
            ["eventoId", "tipoEvento", "versao", "cobrancaId", "lojistaUsuarioId", "lojistaNome", "valor", "moeda", "ocorridoEm"],
            payload.RootElement.EnumerateObject().Select(p => p.Name));
    }
}
