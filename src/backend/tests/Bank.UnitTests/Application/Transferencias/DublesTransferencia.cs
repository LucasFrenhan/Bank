using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Usuarios;
using Bank.Modulos.Transferencias.Application.Abstracoes;
using Bank.Modulos.Transferencias.Contratos;
using Bank.Modulos.Transferencias.Domain;
using Bank.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bank.UnitTests.Application.Transferencias;

/// <summary>Banco em memória para os casos de uso de transferência.</summary>
internal sealed class BancoFalso : IConsultasContas, IMovimentacaoContas, IConsultasIdentidade, ITransferenciaRepositorio, IUnidadeDeTransferencia
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 17, 18, 0, 0, TimeSpan.Zero);

    public List<UsuarioComCarteira> Usuarios { get; } = [];

    public List<ExecucaoTransferencia> Gravadas { get; } = [];

    private ExecucaoTransferencia? _pendente;

    /// <summary>Simula outra requisição gravando a mesma chave enquanto esta espera o bloqueio.</summary>
    public Action? AntesDeBloquear { get; set; }

    /// <summary>Simula outra requisição gravando a mesma chave durante a confirmação.</summary>
    public Action? AntesDeConfirmar { get; set; }

    public bool ForcarChaveDuplicada { get; set; }

    public bool OmitirCarteirasNoBloqueio { get; set; }

    public int Desfeitas { get; private set; }

    public UsuarioComCarteira Criar(string nome, string documento, TipoConta tipo, decimal saldo)
    {
        var usuario = UsuarioComCarteira.Criar(nome, Email.Criar($"{Guid.NewGuid():N}@exemplo.com.br").Valor, Documento.Criar(documento, tipo).Valor, "hash", ContasDeTeste.Corrente(Usuarios.Count + 1), saldo, Agora);
        Usuarios.Add(usuario);
        return usuario;
    }

    public Task<CarteiraDoUsuario?> ObterCarteiraDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken)
    {
        var u = Usuarios.Find(x => x.Id == usuarioId);
        return Task.FromResult(u is null ? null : new CarteiraDoUsuario(u.Carteira.Id, u.Id, u.Carteira.Saldo, u.Carteira.Moeda, u.Carteira.AtualizadoEm, new DadosContaBancaria(u.Carteira.CodigoBanco, "One Bank", u.Carteira.Agencia, u.Carteira.NumeroConta, u.Carteira.DigitoConta, u.Carteira.TipoContaBancaria)));
    }

    public Task<IReadOnlyDictionary<CarteiraId, UsuarioId>> ObterUsuariosDasCarteirasAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<CarteiraId, UsuarioId>>(
            Usuarios.Where(u => carteiras.Contains(u.Carteira.Id)).ToDictionary(u => u.Carteira.Id, u => u.Id));

    public Task<PaginaRazao> ObterRazaoAsync(CarteiraId carteiraId, DirecaoLancamento? direcao, int deslocamento, int quantidade, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    /// <summary>Débitos e créditos pedidos a Contas (specs/019-modulo-contas, research R5).</summary>
    public List<(DirecaoLancamento Direcao, Movimentacao Movimentacao)> Movimentacoes { get; } = [];

    public Task<Resultado> DebitarAsync(Movimentacao movimentacao, CancellationToken cancellationToken)
    {
        var debito = CarteiraDe(movimentacao.CarteiraId).Debitar(movimentacao.Valor, movimentacao.Em);
        if (debito.Sucesso)
        {
            Movimentacoes.Add((DirecaoLancamento.Saida, movimentacao));
        }

        return Task.FromResult(debito);
    }

    public Task CreditarAsync(Movimentacao movimentacao, CancellationToken cancellationToken)
    {
        CarteiraDe(movimentacao.CarteiraId).Creditar(movimentacao.Valor, movimentacao.Em);
        Movimentacoes.Add((DirecaoLancamento.Entrada, movimentacao));
        return Task.CompletedTask;
    }

    public Task<ResultadoDebito> DebitarOuEndividarAsync(Movimentacao movimentacao, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Transferências não endividam a carteira.");

    /// <summary>A carteira como o bloqueio de Contas a devolve.</summary>
    public static CarteiraBloqueada Bloqueada(UsuarioComCarteira u) => new(u.Carteira.Id, u.Id, u.Carteira.Saldo);

    private Carteira CarteiraDe(CarteiraId carteiraId) => Usuarios.Single(u => u.Carteira.Id == carteiraId).Carteira;

    private static TitularIdentidade Titular(UsuarioComCarteira u) => new(u.Id, u.NomeCompleto, u.Email, u.Documento, u.TipoConta, Agora);

    public Task<TitularIdentidade?> ObterTitularAsync(UsuarioId usuarioId, CancellationToken cancellationToken)
    {
        var u = Usuarios.Find(x => x.Id == usuarioId);
        return Task.FromResult(u is null ? null : Titular(u));
    }

    public Task<UsuarioEncontrado?> ObterPorDocumentoAsync(string documento, CancellationToken cancellationToken)
    {
        var u = Usuarios.Find(x => x.Documento == documento);
        return Task.FromResult(u is null ? null : new UsuarioEncontrado(u.Id, u.NomeCompleto, u.Documento, u.TipoConta));
    }

    public Task<IReadOnlyDictionary<UsuarioId, TitularIdentidade>> ObterTitularesAsync(IReadOnlyCollection<UsuarioId> usuarios, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<UsuarioId, TitularIdentidade>>(
            Usuarios.Where(u => usuarios.Contains(u.Id)).ToDictionary(u => u.Id, Titular));

    public Resultado<string> NormalizarDocumento(string? documento, string campo) =>
        Documento.CriarSemTipo(documento, campo) is var d && d.Sucesso ? Resultado.Ok(d.Valor.Valor) : Resultado.Falha<string>(d.Erros);

    public string OcultarDocumento(string documento) => Documento.Ocultar(documento);

    public Task<Comprovante?> ObterComprovantePorChaveAsync(CarteiraId carteiraOrigemId, Guid chaveIdempotencia, CancellationToken cancellationToken) =>
        Comprovante(Gravadas.Find(x => x.Transferencia.CarteiraOrigemId == carteiraOrigemId && x.Transferencia.ChaveIdempotencia == chaveIdempotencia));

    /// <summary>Quantas vezes a leitura por identificador foi chamada (spec 008).</summary>
    public int LeiturasPorId { get; private set; }

    public Task<Comprovante?> ObterComprovantePorIdAsync(TransferenciaId transferenciaId, CancellationToken cancellationToken)
    {
        LeiturasPorId++;
        return Comprovante(Gravadas.Find(x => x.Transferencia.Id == transferenciaId));
    }

    /// <summary>Como o repositório real: documentos sem máscara.</summary>
    private Task<Comprovante?> Comprovante(ExecucaoTransferencia? e)
    {
        if (e is null)
        {
            return Task.FromResult<Comprovante?>(null);
        }

        var pagador = Usuarios.Single(u => u.Carteira.Id == e.Transferencia.CarteiraOrigemId);
        var recebedor = Usuarios.Single(u => u.Carteira.Id == e.Transferencia.CarteiraDestinoId);
        return Task.FromResult<Comprovante?>(new Comprovante(
            e.Transferencia.Id, e.Transferencia.ChaveIdempotencia,
            new PagadorComprovante(pagador.Id, pagador.NomeCompleto, pagador.Documento),
            new RecebedorComprovante(recebedor.Id, recebedor.NomeCompleto, recebedor.Documento, recebedor.TipoConta),
            e.Transferencia.Valor, e.Transferencia.Descricao, e.Transferencia.Status, e.Transferencia.CriadoEm));
    }

    /// <summary>Ordem das chamadas relevantes (bloqueio e soma do dia — spec 009, FR-009).</summary>
    public List<string> Chamadas { get; } = [];

    /// <summary>Já transferido hoje fora das gravadas (soma do dia — spec 009).</summary>
    public decimal TransferidoAntes { get; set; }

    /// <summary>Intervalo da última soma do dia pedida.</summary>
    public (DateTimeOffset Inicio, DateTimeOffset Fim)? UltimoIntervalo { get; private set; }

    public Task<decimal> SomarEnviadasAsync(CarteiraId carteiraOrigemId, DateTimeOffset inicioUtc, DateTimeOffset fimUtc, CancellationToken cancellationToken)
    {
        Chamadas.Add("Somar");
        UltimoIntervalo = (inicioUtc, fimUtc);
        return Task.FromResult(TransferidoAntes + Gravadas
            .Where(g => g.Transferencia.CarteiraOrigemId == carteiraOrigemId && g.Transferencia.CriadoEm >= inicioUtc && g.Transferencia.CriadoEm < fimUtc)
            .Sum(g => g.Transferencia.Valor));
    }

    /// <summary>Transações iniciadas (o limite por operação recusa antes do bloqueio — spec 009).</summary>
    public int TransacoesIniciadas { get; private set; }

    public Task IniciarAsync(CancellationToken cancellationToken)
    {
        TransacoesIniciadas++;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<CarteiraBloqueada>> BloquearAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken)
    {
        Chamadas.Add("Bloquear");
        AntesDeBloquear?.Invoke();
        return Task.FromResult<IReadOnlyList<CarteiraBloqueada>>(OmitirCarteirasNoBloqueio
            ? []
            : [.. Usuarios.Where(u => carteiras.Contains(u.Carteira.Id)).OrderBy(u => u.Carteira.Id.Valor).Select(Bloqueada)]);
    }

    public void Adicionar(ExecucaoTransferencia execucao) => _pendente = execucao;

    public Task<ResultadoConfirmacao> ConfirmarAsync(CancellationToken cancellationToken)
    {
        AntesDeConfirmar?.Invoke();
        if (ForcarChaveDuplicada)
        {
            _pendente = null;
            return Task.FromResult(ResultadoConfirmacao.ChaveDuplicada);
        }

        Gravadas.Add(_pendente!);
        _pendente = null;
        return Task.FromResult(ResultadoConfirmacao.Ok);
    }

    public Task DesfazerAsync(CancellationToken cancellationToken)
    {
        Desfeitas++;
        _pendente = null;
        return Task.CompletedTask;
    }
}

/// <summary><see cref="IOptionsMonitor{TOptions}"/> fixo; o teste pode alterar a instância.</summary>
internal sealed class MonitorDeOpcoes<T>(T valor) : IOptionsMonitor<T>
{
    public T CurrentValue => valor;

    public T Get(string? name) => valor;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

/// <summary>Logger que guarda nível, mensagem e propriedades (auditoria da spec 009, FR-016).</summary>
internal sealed class LoggerCapturado<T> : ILogger<T>
{
    public List<(LogLevel Nivel, string Mensagem, IReadOnlyDictionary<string, object?> Propriedades)> Registros { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        var propriedades = state is IEnumerable<KeyValuePair<string, object?>> pares
            ? pares.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal)
            : new Dictionary<string, object?>(StringComparer.Ordinal);
        Registros.Add((logLevel, formatter(state, exception), propriedades));
    }
}
