using System.Diagnostics.Metrics;
using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Application.Autorizacoes;
using Bandeira.Api.Application.Avisos;
using Bandeira.Api.Application.Cartoes;
using Bandeira.Api.Application.Observabilidade;
using Bandeira.Api.Domain;
using Bandeira.Tests.Apoio;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bandeira.Tests.Aplicacao;

/// <summary>Estado em memória e a ordem das chamadas, para os testes dos casos de uso (Princípio VII).</summary>
internal sealed class BancoEmMemoria
{
    public List<CartaoBandeira> Cartoes { get; } = [];

    public List<AutorizacaoBandeira> Autorizacoes { get; } = [];

    public List<PagamentoFatura> Pagamentos { get; } = [];

    public List<string> Chamadas { get; } = [];

    public RelogioAjustavel Relogio { get; } = new() { Agora = new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero) };

    public MetricasBandeira Metricas { get; } = new(new MedidoresFalsos());

    public CartoesFalsos RepositorioCartoes => new(this);

    public AutorizacoesFalsas RepositorioAutorizacoes => new(this);

    public AvisosFalsos RepositorioAvisos => new(this);

    public UnidadeFalsa Unidade => new(this);

    public RegistrarCartao RegistrarCartao() =>
        new(RepositorioCartoes, Unidade, new ImpressaoFalsa(), Relogio, NullLogger<RegistrarCartao>.Instance);

    public ConsultarCartao ConsultarCartao() => new(RepositorioCartoes);

    public AutorizarCompra AutorizarCompra() =>
        new(RepositorioCartoes, RepositorioAutorizacoes, Unidade, new ImpressaoFalsa(), Metricas, Relogio, NullLogger<AutorizarCompra>.Instance);

    public ConfirmarAutorizacao ConfirmarAutorizacao() => new(RepositorioCartoes, RepositorioAutorizacoes, Unidade, Metricas, Relogio);

    public ExpirarReservas ExpirarReservas() => new(RepositorioCartoes, RepositorioAutorizacoes, Unidade, Metricas, Relogio);

    public RegistrarPagamentoFatura RegistrarPagamentoFatura() => new(RepositorioCartoes, RepositorioAvisos, Unidade, Metricas, Relogio);

    public RegistrarInadimplencia RegistrarInadimplencia() => new(RepositorioCartoes, RepositorioAvisos, Unidade, Metricas, Relogio);

    /// <summary>Um cartão já registrado do emissor <c>bank</c>, com o número informado.</summary>
    public CartaoBandeira Cartao(string numero = "4000123412341234", decimal total = 1000.00m, decimal utilizado = 0.00m, string emissor = "bank")
    {
        var cartao = CartaoBandeira.Registrar(
            CartaoBandeiraId.Novo(Relogio.GetUtcNow()), emissor, Guid.NewGuid(), "hash", new ImpressaoFalsa().Calcular(numero), numero[^4..],
            Rede.Visa, "11/31", total, utilizado, [], Relogio.GetUtcNow());
        Cartoes.Add(cartao);
        return cartao;
    }
}

internal sealed class ImpressaoFalsa : IImpressaoNumero
{
    public string Calcular(string numero) => "impressao-" + numero;
}

internal sealed class CartoesFalsos(BancoEmMemoria banco) : ICartaoBandeiraRepositorio
{
    public Task<CartaoBandeira?> ObterAsync(CartaoBandeiraId id, string emissor, CancellationToken cancellationToken) =>
        Task.FromResult(banco.Cartoes.SingleOrDefault(c => c.Id == id && c.Emissor == emissor));

    public Task<CartaoBandeira?> ObterPorChaveRegistroAsync(string emissor, Guid chave, CancellationToken cancellationToken) =>
        Task.FromResult(banco.Cartoes.SingleOrDefault(c => c.Emissor == emissor && c.ChaveRegistro == chave));

    public Task<bool> ExisteImpressaoAsync(string impressaoNumero, CancellationToken cancellationToken) =>
        Task.FromResult(banco.Cartoes.Any(c => c.ImpressaoNumero == impressaoNumero));

    public Task<CartaoBandeiraId?> ObterIdPorImpressaoAsync(string impressaoNumero, string emissor, CancellationToken cancellationToken) =>
        Task.FromResult(banco.Cartoes.Where(c => c.ImpressaoNumero == impressaoNumero && c.Emissor == emissor).Select(c => (CartaoBandeiraId?)c.Id).SingleOrDefault());

    public Task<CartaoBandeira?> BloquearAsync(CartaoBandeiraId id, CancellationToken cancellationToken)
    {
        banco.Chamadas.Add("bloquear-cartao");
        return Task.FromResult(banco.Cartoes.SingleOrDefault(c => c.Id == id));
    }

    public void Adicionar(CartaoBandeira cartao)
    {
        banco.Chamadas.Add("adicionar-cartao");
        banco.Cartoes.Add(cartao);
    }
}

internal sealed class AutorizacoesFalsas(BancoEmMemoria banco) : IAutorizacaoBandeiraRepositorio
{
    public Task<AutorizacaoBandeira?> ObterPorChaveAsync(string emissor, Guid chave, CancellationToken cancellationToken)
    {
        banco.Chamadas.Add("ler-chave");
        return Task.FromResult(banco.Autorizacoes.SingleOrDefault(a => a.Emissor == emissor && a.ChaveIdempotencia == chave));
    }

    public Task<AutorizacaoBandeira?> ObterAsync(AutorizacaoBandeiraId id, string? emissor, CancellationToken cancellationToken) =>
        Task.FromResult(banco.Autorizacoes.SingleOrDefault(a => a.Id == id && (emissor is null || a.Emissor == emissor)));

    public Task<AutorizacaoBandeira?> ObterParaAlterarAsync(AutorizacaoBandeiraId id, CancellationToken cancellationToken)
    {
        banco.Chamadas.Add("ler-autorizacao-para-alterar");
        return Task.FromResult(banco.Autorizacoes.SingleOrDefault(a => a.Id == id));
    }

    public Task<IReadOnlyList<AutorizacaoBandeiraId>> ListarReservasVencidasAsync(DateTimeOffset agora, int lote, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AutorizacaoBandeiraId>>(banco.Autorizacoes
            .Where(a => a.Estado == EstadoReserva.Reservada && a.ReservadaAte < agora)
            .OrderBy(a => a.ReservadaAte).Take(lote).Select(a => a.Id).ToList());

    public void Adicionar(AutorizacaoBandeira autorizacao)
    {
        banco.Chamadas.Add("adicionar-autorizacao");
        banco.Autorizacoes.Add(autorizacao);
    }
}

internal sealed class AvisosFalsos(BancoEmMemoria banco) : IAvisosRepositorio
{
    public Task<PagamentoFatura?> ObterPagamentoAsync(CartaoBandeiraId cartaoId, FaturaEmissorId faturaId, CancellationToken cancellationToken) =>
        Task.FromResult(banco.Pagamentos.SingleOrDefault(p => p.CartaoId == cartaoId && p.FaturaId == faturaId));

    public void Adicionar(PagamentoFatura pagamento)
    {
        banco.Chamadas.Add("adicionar-pagamento");
        banco.Pagamentos.Add(pagamento);
    }
}

internal sealed class UnidadeFalsa(BancoEmMemoria banco) : IUnidadeDeTrabalho
{
    public async Task<T> EmTransacaoAsync<T>(Func<CancellationToken, Task<T>> operacao, CancellationToken cancellationToken)
    {
        banco.Chamadas.Add("inicio-transacao");
        var resultado = await operacao(cancellationToken);
        banco.Chamadas.Add("commit");
        return resultado;
    }
}

internal sealed class MedidoresFalsos : IMeterFactory
{
    private readonly List<Meter> _medidores = [];

    public Meter Create(MeterOptions options)
    {
        var medidor = new Meter(options);
        _medidores.Add(medidor);
        return medidor;
    }

    public void Dispose() => _medidores.ForEach(m => m.Dispose());
}
