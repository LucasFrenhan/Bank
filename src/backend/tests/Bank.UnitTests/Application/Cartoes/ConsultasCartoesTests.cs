using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.UnitTests.Application.Cartoes;

/// <summary>Cartão ativo para a cobrança direcionada (specs/028-notificacoes-clientes, contrato 1.3.0; R5; T050).</summary>
public sealed class ConsultasCartoesTests : IDisposable
{
    private readonly BancoCartoes _banco = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Ativo_DentroDaValidade_Verdadeiro()
    {
        var (pf, _, _) = _banco.CriarPfComCartao();

        Assert.True(await _banco.Bandeiras.PossuiCartaoAtivoAsync(pf.Id, Ct));
    }

    [Fact]
    public async Task SemCartao_OuPendenteDeRegistro_Falso()
    {
        var semCartao = _banco.CriarPf();
        var (pendente, _, _) = _banco.CriarPfComCartao(ativo: false, documento: "39053344705");

        Assert.False(await _banco.Bandeiras.PossuiCartaoAtivoAsync(semCartao.Id, Ct));
        Assert.False(await _banco.Bandeiras.PossuiCartaoAtivoAsync(pendente.Id, Ct));
        Assert.False(await _banco.Bandeiras.PossuiCartaoAtivoAsync(UsuarioId.Novo(CartoesDeTeste.Agora), Ct));
    }

    [Fact]
    public async Task Vencido_NoDiaDeBrasilia_Falso()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        var validade = cartao.Validade;

        // Último instante do mês da validade em Brasília: ainda válido; no dia seguinte, vencido.
        var primeiroDoMesSeguinte = new DateTimeOffset(validade.Ano, validade.Mes, 1, 3, 0, 0, TimeSpan.Zero).AddMonths(1);
        _banco.Relogio.Agora = primeiroDoMesSeguinte.AddSeconds(-1);
        Assert.True(await _banco.Bandeiras.PossuiCartaoAtivoAsync(pf.Id, Ct));

        _banco.Relogio.Agora = primeiroDoMesSeguinte;
        Assert.False(await _banco.Bandeiras.PossuiCartaoAtivoAsync(pf.Id, Ct));
    }

    // Localização das faturas para as notificações (specs/029-notificacoes-frontend, contrato 1.4.0; research R2; T004).

    [Fact]
    public async Task Localizar_ColecaoVazia_DevolveVazioSemConsultar()
    {
        var (pf, _, _) = _banco.CriarPfComCartao();

        var localizadas = await _banco.Bandeiras.LocalizarFaturasAsync(pf.Id, [], Ct);

        Assert.Empty(localizadas);
        Assert.Equal(0, _banco.LocalizacoesDeFaturas);
    }

    [Fact]
    public async Task Localizar_FaturasDoTitular_CompetenciaESequencia()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        var competencia = CompetenciaFatura.De(new DateOnly(2026, 12, 3));
        var primeira = Fatura.Abrir(cartao.Id, competencia, 1, CartoesDeTeste.Agora);
        var adiantada = Fatura.Abrir(cartao.Id, competencia, 2, CartoesDeTeste.Agora);
        var outroMes = Fatura.Abrir(cartao.Id, competencia.Somar(1), 1, CartoesDeTeste.Agora);
        _banco.Faturas.AddRange([primeira, adiantada, outroMes]);

        var localizadas = await _banco.Bandeiras.LocalizarFaturasAsync(pf.Id, [Ref(primeira), Ref(adiantada), Ref(outroMes)], Ct);

        Assert.Equal(new LocalizacaoFatura(Ref(primeira), "2026-12", 1), localizadas[Ref(primeira)]);
        Assert.Equal(new LocalizacaoFatura(Ref(adiantada), "2026-12", 2), localizadas[Ref(adiantada)]);
        Assert.Equal(new LocalizacaoFatura(Ref(outroMes), "2027-01", 1), localizadas[Ref(outroMes)]);
        Assert.Equal(1, _banco.LocalizacoesDeFaturas);
    }

    [Fact]
    public async Task Localizar_DeOutroTitularOuInexistente_FicaFora()
    {
        var (pf, cartao, _) = _banco.CriarPfComCartao();
        var (outra, cartaoDaOutra, _) = _banco.CriarPfComCartao(documento: "39053344705");
        var minha = Fatura.Abrir(cartao.Id, CompetenciaFatura.De(CartoesDeTeste.Hoje), 1, CartoesDeTeste.Agora);
        var daOutra = Fatura.Abrir(cartaoDaOutra.Id, CompetenciaFatura.De(CartoesDeTeste.Hoje), 1, CartoesDeTeste.Agora);
        _banco.Faturas.AddRange([minha, daOutra]);
        var inexistente = new ReferenciaFatura(Guid.CreateVersion7());

        var localizadas = await _banco.Bandeiras.LocalizarFaturasAsync(pf.Id, [Ref(minha), Ref(daOutra), inexistente], Ct);

        Assert.Equal([Ref(minha)], localizadas.Keys);
        Assert.NotEqual(pf.Id, outra.Id);
    }

    private static ReferenciaFatura Ref(Fatura fatura) => new(fatura.Id.Valor);
}
