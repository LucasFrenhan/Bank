using System.Diagnostics.Metrics;

namespace Bank.Modulos.Notificacoes.Application.Observabilidade;

/// <summary>
/// Métricas das notificações (specs/010-mensageria-rabbitmq, research R10; specs/028-notificacoes-clientes, research R12).
/// As tags nunca carregam dados pessoais nem identificadores.
/// </summary>
internal sealed class MetricasNotificacoes
{
    public const string NomeMeter = ModuloNotificacoes.NomeMedidor;
    public const string NomeEnviadas = "bank.notificacoes.enviadas";
    public const string NomeClienteCriadas = "bank.notificacoes.cliente.criadas";
    public const string NomeClienteIgnoradas = "bank.notificacoes.cliente.ignoradas";
    public const string NomeClienteRemovidas = "bank.notificacoes.cliente.removidas";

    public const string MotivoReentrega = "reentrega";
    public const string MotivoSemDestinatario = "sem-destinatario";

    private readonly Counter<long> _enviadas;
    private readonly Counter<long> _clienteCriadas;
    private readonly Counter<long> _clienteIgnoradas;
    private readonly Counter<long> _clienteRemovidas;

    public MetricasNotificacoes(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(NomeMeter);
        _enviadas = meter.CreateCounter<long>(NomeEnviadas, "{notificacao}", "Notificações de transferência enviadas, por papel do destinatário.");
        _clienteCriadas = meter.CreateCounter<long>(NomeClienteCriadas, "{notificacao}", "Notificações ao cliente criadas, por tipo.");
        _clienteIgnoradas = meter.CreateCounter<long>(NomeClienteIgnoradas, "{notificacao}", "Notificações ao cliente não criadas, por motivo.");
        _clienteRemovidas = meter.CreateCounter<long>(NomeClienteRemovidas, "{notificacao}", "Notificações ao cliente apagadas pela retenção.");
    }

    public void RegistrarEnviada(string papel) => _enviadas.Add(1, new KeyValuePair<string, object?>("papel", papel));

    public void RegistrarClienteCriada(string tipo) => _clienteCriadas.Add(1, new KeyValuePair<string, object?>("tipo", tipo));

    public void RegistrarClienteIgnorada(string motivo) => _clienteIgnoradas.Add(1, new KeyValuePair<string, object?>("motivo", motivo));

    public void RegistrarClienteRemovidas(long quantidade)
    {
        if (quantidade > 0)
        {
            _clienteRemovidas.Add(quantidade);
        }
    }
}
