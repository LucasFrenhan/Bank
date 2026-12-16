using System.Text.RegularExpressions;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Notificacoes.Domain;
using Bank.SharedKernel;

namespace Bank.UnitTests.Domain.Notificacoes;

/// <summary>
/// Fábricas, textos e leitura da notificação ao cliente (specs/028-notificacoes-clientes, FR-001–FR-004, FR-018;
/// data-model §1; research R1).
/// </summary>
public partial class NotificacaoClienteTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
    private static readonly EventoId Evento = EventoId.De(Guid.CreateVersion7());
    private static readonly UsuarioId Usuario = UsuarioId.De(Guid.CreateVersion7());
    private static readonly Guid Recurso = Guid.CreateVersion7();

    [Fact]
    public void TransferenciaRecebida_ComNome()
    {
        var n = NotificacaoCliente.TransferenciaRecebida(Evento, Usuario, Recurso, 150m, "Ana Souza", Agora);

        Assert.Equal(TipoNotificacaoCliente.TransferenciaRecebida, n.Tipo);
        Assert.Equal("Transferência recebida", n.Titulo);
        Assert.Equal("Você recebeu R$ 150,00 de Ana Souza.", n.Mensagem);
        Assert.Equal(NotificacaoCliente.RecursoTransferencia, n.RecursoTipo);
        Assert.Equal(Recurso, n.RecursoId.Valor);
        Assert.Equal(Usuario, n.UsuarioId);
        Assert.Equal(Evento, n.EventoId);
        Assert.Equal(Agora, n.CriadoEm);
        Assert.Null(n.LidaEm);
        Assert.Equal(7, n.Id.Valor.Version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TransferenciaRecebida_SemNome_OmiteAOutraParte(string? nome)
    {
        var n = NotificacaoCliente.TransferenciaRecebida(Evento, Usuario, Recurso, 150m, nome, Agora);

        Assert.Equal("Você recebeu R$ 150,00.", n.Mensagem);
    }

    [Fact]
    public void PagamentoCobrancaAprovado()
    {
        var n = NotificacaoCliente.PagamentoCobrancaAprovado(Evento, Usuario, Recurso, 89.9m, Agora);

        Assert.Equal(TipoNotificacaoCliente.PagamentoCobrancaAprovado, n.Tipo);
        Assert.Equal("Pagamento de cobrança aprovado", n.Titulo);
        Assert.Equal("A sua cobrança de R$ 89,90 foi paga.", n.Mensagem);
        Assert.Equal(NotificacaoCliente.RecursoCobranca, n.RecursoTipo);
        Assert.Equal(Recurso, n.RecursoId.Valor);
    }

    [Fact]
    public void NovaCobranca_ComNomeDaLoja()
    {
        var n = NotificacaoCliente.NovaCobranca(Evento, Usuario, Recurso, 250m, "Loja Exemplo", Agora);

        Assert.Equal(TipoNotificacaoCliente.NovaCobranca, n.Tipo);
        Assert.Equal("Nova cobrança", n.Titulo);
        Assert.Equal("Loja Exemplo enviou uma cobrança de R$ 250,00 para você aprovar.", n.Mensagem);
        Assert.Equal(NotificacaoCliente.RecursoCobranca, n.RecursoTipo);
    }

    [Fact]
    public void NovaCobranca_SemNome_TextoSemALoja()
    {
        var n = NotificacaoCliente.NovaCobranca(Evento, Usuario, Recurso, 250m, null, Agora);

        Assert.Equal("Você recebeu uma cobrança de R$ 250,00 para aprovar.", n.Mensagem);
    }

    [Theory]
    [InlineData("Ana Souza", "Ana Souza recusou a sua cobrança de R$ 250,00.")]
    [InlineData(null, "A sua cobrança de R$ 250,00 foi recusada.")]
    public void CobrancaRecusada_ParaOLojista(string? nome, string mensagem)
    {
        var n = NotificacaoCliente.CobrancaRecusada(Evento, Usuario, Recurso, 250m, nome, Agora);

        Assert.Equal((TipoNotificacaoCliente.CobrancaRecusada, "Cobrança recusada", mensagem), (n.Tipo, n.Titulo, n.Mensagem));
        Assert.Equal((NotificacaoCliente.RecursoCobranca, Recurso), (n.RecursoTipo, n.RecursoId.Valor));
    }

    [Theory]
    [InlineData("Loja Exemplo", "Loja Exemplo cancelou a cobrança de R$ 250,00.")]
    [InlineData(null, "A cobrança de R$ 250,00 foi cancelada.")]
    public void CobrancaCancelada_ParaADestinataria(string? nome, string mensagem)
    {
        var n = NotificacaoCliente.CobrancaCancelada(Evento, Usuario, Recurso, 250m, nome, Agora);

        Assert.Equal((TipoNotificacaoCliente.CobrancaCancelada, "Cobrança cancelada", mensagem), (n.Tipo, n.Titulo, n.Mensagem));
        Assert.Equal((NotificacaoCliente.RecursoCobranca, Recurso), (n.RecursoTipo, n.RecursoId.Valor));
    }

    [Theory]
    [InlineData("Ana Souza", "A sua cobrança de R$ 250,00 para Ana Souza expirou sem resposta.")]
    [InlineData(null, "A sua cobrança de R$ 250,00 expirou sem resposta.")]
    public void CobrancaExpirada_ParaOLojista(string? nome, string mensagem)
    {
        var n = NotificacaoCliente.CobrancaExpirada(Evento, Usuario, Recurso, 250m, nome, Agora);

        Assert.Equal((TipoNotificacaoCliente.CobrancaExpirada, "Cobrança expirada", mensagem), (n.Tipo, n.Titulo, n.Mensagem));
        Assert.Equal((NotificacaoCliente.RecursoCobranca, Recurso), (n.RecursoTipo, n.RecursoId.Valor));
    }

    [Fact]
    public void FaturaFechada()
    {
        var n = NotificacaoCliente.FaturaFechada(Evento, Usuario, Recurso, "1234", new DateOnly(2026, 12, 1), 1234.56m, new DateOnly(2027, 1, 10), Agora);

        Assert.Equal(TipoNotificacaoCliente.FaturaFechada, n.Tipo);
        Assert.Equal("Fatura fechada", n.Titulo);
        Assert.Equal("A fatura de dezembro do cartão final 1234 fechou em R$ 1.234,56, com vencimento em 10/01/2027.", n.Mensagem);
        Assert.Equal(NotificacaoCliente.RecursoFatura, n.RecursoTipo);
    }

    [Fact]
    public void FaturaAVencer()
    {
        var n = NotificacaoCliente.FaturaAVencer(Evento, Usuario, Recurso, "1234", 1234.56m, new DateOnly(2027, 1, 10), Agora);

        Assert.Equal(TipoNotificacaoCliente.FaturaAVencer, n.Tipo);
        Assert.Equal("Fatura perto do vencimento", n.Titulo);
        Assert.Equal("A fatura do cartão final 1234, de R$ 1.234,56, vence em 10/01/2027.", n.Mensagem);
        Assert.Equal(NotificacaoCliente.RecursoFatura, n.RecursoTipo);
    }

    [Theory]
    [InlineData(1, "janeiro")]
    [InlineData(2, "fevereiro")]
    [InlineData(3, "março")]
    [InlineData(4, "abril")]
    [InlineData(5, "maio")]
    [InlineData(6, "junho")]
    [InlineData(7, "julho")]
    [InlineData(8, "agosto")]
    [InlineData(9, "setembro")]
    [InlineData(10, "outubro")]
    [InlineData(11, "novembro")]
    [InlineData(12, "dezembro")]
    public void FaturaFechada_MesPorExtenso(int mes, string esperado)
    {
        var n = NotificacaoCliente.FaturaFechada(Evento, Usuario, Recurso, "1234", new DateOnly(2026, mes, 1), 10m, new DateOnly(2026, 12, 10), Agora);

        Assert.StartsWith($"A fatura de {esperado} do cartão", n.Mensagem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0.01", "0,01")]
    [InlineData("1234.5", "1.234,50")]
    [InlineData("1234567.89", "1.234.567,89")]
    public void Valor_NoFormatoBrasileiro(string valor, string esperado)
    {
        var n = NotificacaoCliente.PagamentoCobrancaAprovado(Evento, Usuario, Recurso, decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture), Agora);

        Assert.Equal($"A sua cobrança de R$ {esperado} foi paga.", n.Mensagem);
    }

    [Fact]
    public void NomeLongo_CortadoSemEstourarOsLimites()
    {
        var nome = new string('A', TitularIdentidade.TamanhoMaximoNome + 50);

        var transferencia = NotificacaoCliente.TransferenciaRecebida(Evento, Usuario, Recurso, 999_999_999.99m, nome, Agora);
        var cobranca = NotificacaoCliente.NovaCobranca(Evento, Usuario, Recurso, 999_999_999.99m, nome, Agora);

        foreach (var n in new[] { transferencia, cobranca })
        {
            Assert.Contains(new string('A', TitularIdentidade.TamanhoMaximoNome), n.Mensagem, StringComparison.Ordinal);
            Assert.DoesNotContain(new string('A', TitularIdentidade.TamanhoMaximoNome + 1), n.Mensagem, StringComparison.Ordinal);
            Assert.InRange(n.Mensagem.Length, 1, NotificacaoCliente.TamanhoMaximoMensagem);
            Assert.InRange(n.Titulo.Length, 1, NotificacaoCliente.TamanhoMaximoTitulo);
        }
    }

    [Fact]
    public void Textos_SemDocumentoNemNumeroDeCartao()
    {
        var todas = new[]
        {
            NotificacaoCliente.TransferenciaRecebida(Evento, Usuario, Recurso, 1m, "Ana", Agora),
            NotificacaoCliente.PagamentoCobrancaAprovado(Evento, Usuario, Recurso, 1m, Agora),
            NotificacaoCliente.NovaCobranca(Evento, Usuario, Recurso, 1m, "Loja", Agora),
            NotificacaoCliente.FaturaFechada(Evento, Usuario, Recurso, "1234", new DateOnly(2026, 12, 1), 1m, new DateOnly(2027, 1, 10), Agora),
            NotificacaoCliente.FaturaAVencer(Evento, Usuario, Recurso, "1234", 1m, new DateOnly(2027, 1, 10), Agora),
            NotificacaoCliente.CobrancaRecusada(Evento, Usuario, Recurso, 1m, "Ana", Agora),
            NotificacaoCliente.CobrancaExpirada(Evento, Usuario, Recurso, 1m, "Ana", Agora),
            NotificacaoCliente.CobrancaCancelada(Evento, Usuario, Recurso, 1m, "Loja", Agora),
        };

        Assert.Equal(Enum.GetValues<TipoNotificacaoCliente>().Length, todas.Select(n => n.Tipo).Distinct().Count());
        Assert.All(todas, n =>
        {
            Assert.DoesNotMatch(Cpf(), n.Mensagem);
            Assert.DoesNotMatch(Cnpj(), n.Mensagem);
            Assert.DoesNotMatch(DezesseisDigitos(), n.Mensagem.Replace(" ", string.Empty, StringComparison.Ordinal));
            Assert.InRange(n.Titulo.Length, 1, NotificacaoCliente.TamanhoMaximoTitulo);
            Assert.InRange(n.Mensagem.Length, 1, NotificacaoCliente.TamanhoMaximoMensagem);
        });
    }

    [Theory]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12a4")]
    public void Fatura_UltimosDigitosInvalidos_Rejeita(string digitos)
    {
        Assert.Throws<ArgumentException>(() =>
            NotificacaoCliente.FaturaAVencer(Evento, Usuario, Recurso, digitos, 1m, new DateOnly(2027, 1, 10), Agora));
    }

    [Fact]
    public void MarcarLida_PreservaAPrimeiraData()
    {
        var n = NotificacaoCliente.PagamentoCobrancaAprovado(Evento, Usuario, Recurso, 1m, Agora);

        n.MarcarLida(Agora.AddMinutes(1));
        n.MarcarLida(Agora.AddMinutes(5));

        Assert.Equal(Agora.AddMinutes(1), n.LidaEm);
    }

    [GeneratedRegex(@"\d{3}\.?\d{3}\.?\d{3}-?\d{2}")]
    private static partial Regex Cpf();

    [GeneratedRegex(@"\d{2}\.?\d{3}\.?\d{3}/?\d{4}-?\d{2}")]
    private static partial Regex Cnpj();

    [GeneratedRegex(@"\d{16}")]
    private static partial Regex DezesseisDigitos();
}
