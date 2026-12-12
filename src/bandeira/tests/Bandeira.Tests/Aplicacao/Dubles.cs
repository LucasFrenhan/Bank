using System.Diagnostics.Metrics;
using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Application.Autorizacoes;
using Bandeira.Api.Application.Avisos;
using Bandeira.Api.Application.Cartoes;
using Bandeira.Api.Application.Estornos;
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

    public List<LiberacaoLimite> Liberacoes { get; } = [];

    public List<EstornoBandeira> Estornos { get; } = [];

    public List<AvisoEstorno> AvisosEstorno { get; } = [];

    public List<string> Chamadas { get; } = [];

    public RelogioAjustavel Relogio { get; } = new() { Agora = new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero) };

    public MetricasBandeira Metricas { get; } = new(new MedidoresFalsos());

    public CartoesFalsos RepositorioCartoes => new(this);

    public AutorizacoesFalsas RepositorioAutorizacoes => new(this);

    public AvisosFalsos RepositorioAvisos => new(this);

    public UnidadeFalsa Unidade => new(this);

    public EstornosFalsos RepositorioEstornos => new(this);

    public RegistrarCartao RegistrarCartao() =>
        new(RepositorioCartoes, Unidade, new ImpressaoFalsa(), Relogio, NullLogger<RegistrarCartao>.Instance);

    public ConsultarCartao ConsultarCartao() => new(RepositorioCartoes);

    public AutorizarCompra AutorizarCompra() =>
        new(RepositorioCartoes, RepositorioAutorizacoes, Unidade, new ImpressaoFalsa(), Metricas, Relogio, NullLogger<AutorizarCompra>.Instance);

    public ConfirmarAutorizacao ConfirmarAutorizacao() => new(RepositorioCartoes, RepositorioAutorizacoes, Unidade, Metricas, Relogio);

    public ExpirarReservas ExpirarReservas() => new(RepositorioCartoes, RepositorioAutorizacoes, Unidade, Metricas, Relogio);

    public RegistrarPagamentoFatura RegistrarPagamentoFatura() => new(RepositorioCartoes, RepositorioAvisos, Unidade, Metricas, Relogio);

    public RegistrarInadimplencia RegistrarInadimplencia() => new(RepositorioCartoes, RepositorioAvisos, Unidade, Metricas, Relogio);

    public LiberarLimite LiberarLimite() => new(RepositorioCartoes, RepositorioAvisos, Unidade, Relogio);

    public SolicitarEstorno SolicitarEstorno() => new(RepositorioCartoes, RepositorioAutorizacoes, RepositorioEstornos, Unidade, Metricas, Relogio);

    public DecidirEstorno DecidirEstorno() => new(RepositorioCartoes, RepositorioEstornos, Unidade, Metricas, Relogio);

    public IniciarEstornoOperador IniciarEstornoOperador() => new(RepositorioCartoes, RepositorioAutorizacoes, RepositorioEstornos, Unidade, Metricas, Relogio);

    public ListarAvisosEstorno ListarAvisosEstorno() => new(RepositorioEstornos);

    public ConfirmarRecebimentoAviso ConfirmarRecebimentoAviso() => new(RepositorioEstornos, Unidade, Relogio);

    /// <summary>Uma compra aprovada no cartão; confirmada, a menos que se peça o contrário.</summary>
    public AutorizacaoBandeira Compra(CartaoBandeira cartao, decimal valor = 300.00m, bool confirmar = true)
    {
        var autorizacao = AutorizacaoBandeira.Aprovar(
            AutorizacaoBandeiraId.Novo(Relogio.GetUtcNow()), cartao, cartao.Emissor, Guid.NewGuid(), "hash", valor, "Loja Exemplo", 1, Relogio.GetUtcNow());
        if (confirmar)
        {
            autorizacao.Confirmar(cartao, Relogio.GetUtcNow());
        }

        Autorizacoes.Add(autorizacao);
        return autorizacao;
    }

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

    public Task<LiberacaoLimite?> ObterLiberacaoAsync(CartaoBandeiraId cartaoId, LiberacaoEmissorId liberacaoId, CancellationToken cancellationToken) =>
        Task.FromResult(banco.Liberacoes.SingleOrDefault(l => l.CartaoId == cartaoId && l.LiberacaoId == liberacaoId));

    public void Adicionar(LiberacaoLimite liberacao)
    {
        banco.Chamadas.Add("adicionar-liberacao");
        banco.Liberacoes.Add(liberacao);
    }
}

internal sealed class EstornosFalsos(BancoEmMemoria banco) : IEstornoRepositorio
{
    public Task<EstornoBandeira?> ObterAsync(EstornoBandeiraId id, CancellationToken cancellationToken) =>
        Task.FromResult(banco.Estornos.SingleOrDefault(e => e.Id == id));

    public Task<EstornoBandeira?> ObterParaAlterarAsync(EstornoBandeiraId id, CancellationToken cancellationToken)
    {
        banco.Chamadas.Add("ler-estorno-para-alterar");
        return Task.FromResult(banco.Estornos.SingleOrDefault(e => e.Id == id));
    }

    public Task<EstornoBandeira?> ObterPorChaveAsync(string emissor, Guid chave, CancellationToken cancellationToken) =>
        Task.FromResult(banco.Estornos.SingleOrDefault(e => e.Emissor == emissor && e.ChaveIdempotencia == chave));

    public Task<EstornoBandeira?> ObterAtivoAsync(AutorizacaoBandeiraId autorizacaoId, CancellationToken cancellationToken)
    {
        banco.Chamadas.Add("ler-estorno-ativo");
        return Task.FromResult(banco.Estornos.SingleOrDefault(e => e.AutorizacaoId == autorizacaoId && e.Ativo));
    }

    public Task<IReadOnlyList<EstornoBandeira>> ListarAsync(SituacaoEstornoBandeira? situacao, int limite, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EstornoBandeira>>([.. banco.Estornos.Where(e => situacao is null || e.Situacao == situacao).OrderBy(e => e.CriadoEm).Take(limite)]);

    public Task<IReadOnlyList<EstornoBandeiraId>> ListarPendentesAsync(DateTimeOffset criadoAntesDe, int lote, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EstornoBandeiraId>>([.. banco.Estornos
            .Where(e => e.Situacao == SituacaoEstornoBandeira.Pendente && e.CriadoEm < criadoAntesDe).OrderBy(e => e.CriadoEm).Take(lote).Select(e => e.Id)]);

    public Task<IReadOnlyList<AvisoEstornoLido>> ListarAvisosAsync(string emissor, int limite, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AvisoEstornoLido>>([.. banco.AvisosEstorno
            .Where(a => a.RecebidoEm is null)
            .Select(a => new AvisoEstornoLido(a, banco.Estornos.Single(e => e.Id == a.EstornoId)))
            .Where(l => l.Estorno.Emissor == emissor)
            .OrderBy(l => l.Aviso.CriadoEm)
            .Take(limite)]);

    public Task<AvisoEstorno?> ObterAvisoAsync(AvisoEstornoId id, string emissor, CancellationToken cancellationToken) =>
        Task.FromResult(banco.AvisosEstorno.SingleOrDefault(a => a.Id == id && banco.Estornos.Any(e => e.Id == a.EstornoId && e.Emissor == emissor)));

    public void Adicionar(EstornoBandeira estorno)
    {
        banco.Chamadas.Add("adicionar-estorno");
        banco.Estornos.Add(estorno);
    }

    public void Adicionar(AvisoEstorno aviso)
    {
        banco.Chamadas.Add("adicionar-aviso-estorno");
        banco.AvisosEstorno.Add(aviso);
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
