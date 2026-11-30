using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Bank.Modulos.Notificacoes.Application.Abstracoes;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Contas.Application.Abstracoes;
using Bank.Modulos.Identidade.Application.Abstracoes;
using Bank.Modulos.Identidade.Application.Observabilidade;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Identidade.Domain.Sessoes;
using Bank.Modulos.Identidade.Domain.Usuarios;

namespace Bank.UnitTests.Application;

/// <summary>
/// Repositório em memória para os testes dos casos de uso. O usuário novo fica pendente até a unidade de trabalho
/// confirmar (specs/018-modulo-identidade, research R6).
/// </summary>
internal sealed class RepositorioFalso : IUsuarioRepositorio
{
    public List<Usuario> Usuarios { get; } = [];

    public List<Usuario> Pendentes { get; } = [];

    public int Atualizacoes { get; private set; }

    public void Confirmar()
    {
        Usuarios.AddRange(Pendentes);
        Pendentes.Clear();
    }

    public void Desfazer() => Pendentes.Clear();

    public Task<bool> ExisteEmailAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(Usuarios.Exists(u => u.Email == email));

    public Task<bool> ExisteDocumentoAsync(string documento, CancellationToken cancellationToken) =>
        Task.FromResult(Usuarios.Exists(u => u.Documento == documento));

    public Task<Usuario?> ObterPorEmailAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(Usuarios.Find(u => u.Email == email));

    public Task<Usuario?> ObterPorIdAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        Task.FromResult(Usuarios.Find(u => u.Id == usuarioId));

    public void Adicionar(Usuario usuario) => Pendentes.Add(usuario);

    public Task AtualizarAsync(Usuario usuario, CancellationToken cancellationToken)
    {
        Atualizacoes++;
        return Task.CompletedTask;
    }
}

/// <summary>Hasher reversível e observável: o hash é <c>hash:{senha}</c>.</summary>
internal sealed class HasherFalso : IHasherSenha
{
    public List<string> HashesVerificados { get; } = [];

    public ResultadoVerificacaoSenha? ResultadoForcado { get; set; }

    public string GerarHash(string senha) => "hash:" + senha;

    public ResultadoVerificacaoSenha Verificar(string hash, string senha)
    {
        HashesVerificados.Add(hash);
        return ResultadoForcado ?? (hash == "hash:" + senha ? ResultadoVerificacaoSenha.Sucesso : ResultadoVerificacaoSenha.Falha);
    }
}

internal sealed class EmissorFalso : IEmissorToken
{
    public Guid? UltimaCarteira { get; private set; }

    public TokenEmitido Emitir(Usuario usuario, Guid carteiraId, SessaoId sessaoId)
    {
        UltimaCarteira = carteiraId;
        return new("token-de:" + usuario.Id + ":" + sessaoId, 300);
    }
}

/// <summary>Porta da carteira do titular (specs/018-modulo-identidade, research R5): uma carteira por usuário, ou nenhuma.</summary>
internal sealed class CarteiraDoTitularFalsa : ICarteiraDoTitular
{
    public Dictionary<UsuarioId, Guid> Carteiras { get; } = [];

    /// <summary>Quando verdadeiro, nenhum usuário tem carteira.</summary>
    public bool SemCarteira { get; set; }

    public Task<Guid?> ObterCarteiraIdAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(SemCarteira ? null : Carteiras.TryGetValue(usuarioId, out var id) ? id : Guid.CreateVersion7());
}

/// <summary>
/// Unidade de trabalho genérica em memória (specs/018-modulo-identidade, research R1): confirma ou desfaz os
/// participantes juntos e pode simular uma duplicidade na confirmação.
/// </summary>
internal sealed class UnidadeGenericaFalsa : Bank.SharedKernel.Aplicacao.IUnidadeDeTrabalho
{
    public List<(Action Confirmar, Action Desfazer)> Participantes { get; } = [];

    /// <summary>Restrição única violada na próxima confirmação.</summary>
    public string? DuplicidadeForcada { get; set; }

    public int Inicios { get; private set; }

    public int Confirmacoes { get; private set; }

    public int Desfeitas { get; private set; }

    public Task IniciarAsync(CancellationToken cancellationToken)
    {
        Inicios++;
        return Task.CompletedTask;
    }

    public Task<Bank.SharedKernel.Aplicacao.Confirmacao> ConfirmarAsync(CancellationToken cancellationToken)
    {
        Confirmacoes++;
        if (DuplicidadeForcada is { } restricao)
        {
            Participantes.ForEach(p => p.Desfazer());
            return Task.FromResult(Bank.SharedKernel.Aplicacao.Confirmacao.Duplicidade(restricao));
        }

        Participantes.ForEach(p => p.Confirmar());
        return Task.FromResult(Bank.SharedKernel.Aplicacao.Confirmacao.Ok);
    }

    public Task DesfazerAsync(CancellationToken cancellationToken)
    {
        Desfeitas++;
        Participantes.ForEach(p => p.Desfazer());
        return Task.CompletedTask;
    }
}

internal sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => agora;
}

/// <summary>Cria <see cref="MetricasUsuarios"/> e captura as medições publicadas.</summary>
internal sealed class MetricasCapturadas : IDisposable
{
    private readonly MeterFactorySimples _factory = new();
    private readonly MeterListener _listener = new();

    public MetricasCapturadas()
    {
        Metricas = new MetricasUsuarios(_factory);
        _listener.InstrumentPublished = (instrumento, listener) =>
        {
            if (_factory.Meters.Contains(instrumento.Meter))
            {
                listener.EnableMeasurementEvents(instrumento);
            }
        };
        _listener.SetMeasurementEventCallback<long>((instrumento, valor, tags, _) =>
            Medicoes.Add((instrumento.Name, valor, tags.ToArray().ToDictionary(t => t.Key, t => t.Value?.ToString()))));
        _listener.Start();
    }

    public MetricasUsuarios Metricas { get; }

    public ConcurrentBag<(string Nome, long Valor, Dictionary<string, string?> Tags)> Medicoes { get; } = [];

    public void Dispose()
    {
        _listener.Dispose();
        _factory.Dispose();
    }

    private sealed class MeterFactorySimples : IMeterFactory
    {
        public List<Meter> Meters { get; } = [];

        public Meter Create(MeterOptions options)
        {
            var meter = new Meter(options);
            Meters.Add(meter);
            return meter;
        }

        public void Dispose()
        {
            foreach (var meter in Meters)
            {
                meter.Dispose();
            }
        }
    }
}

/// <summary>Gerador de número de conta em sequência, a partir de um valor inicial (spec 012).</summary>
internal sealed class GeradorNumeroContaFalso(long proximo = 1) : IGeradorNumeroConta
{
    private long _proximo = proximo;

    public int Chamadas { get; private set; }

    public Task<long> ProximoAsync(CancellationToken cancellationToken)
    {
        Chamadas++;
        return Task.FromResult(_proximo++);
    }
}

/// <summary>
/// Identidade em que todo usuário existe, exceto os marcados como ausentes: para os casos de uso que só conferem
/// destinatários (specs/018-modulo-identidade, research R7).
/// </summary>
internal sealed class IdentidadeQueConheceTodos : IConsultasIdentidade
{
    public HashSet<UsuarioId> Ausentes { get; } = [];

    public Task<TitularIdentidade?> ObterTitularAsync(UsuarioId usuarioId, CancellationToken cancellationToken) =>
        Task.FromResult(Ausentes.Contains(usuarioId) ? null : Titular(usuarioId));

    public Task<IReadOnlyDictionary<UsuarioId, TitularIdentidade>> ObterTitularesAsync(IReadOnlyCollection<UsuarioId> usuarios, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<UsuarioId, TitularIdentidade>>(
            usuarios.Where(u => !Ausentes.Contains(u)).Distinct().ToDictionary(u => u, Titular));

    public Task<UsuarioEncontrado?> ObterPorDocumentoAsync(string documento, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Bank.SharedKernel.Resultado<string> NormalizarDocumento(string? documento, string campo) => throw new NotSupportedException();

    public string OcultarDocumento(string documento) => throw new NotSupportedException();

    private static TitularIdentidade Titular(UsuarioId id) =>
        new(id, "Titular", "titular@exemplo.com.br", "52998224725", TipoConta.PessoaFisica, DateTimeOffset.UnixEpoch);
}
