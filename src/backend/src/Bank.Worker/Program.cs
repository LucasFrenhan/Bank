using Bank.Application;
using Bank.Infrastructure;
using Bank.SharedKernel.Calendario;
using Bank.Worker.Modulos;
using Bank.Worker.Observability;
using Bank.Worker.Saude;

namespace Bank.Worker;

/// <summary>
/// Raiz de composição do Worker de mensageria (specs/010-mensageria-rabbitmq, research R1):
/// despachante do outbox e consumidores; as rotinas diárias são registradas pelos módulos (limpeza das sessões em Identidade, specs/018-modulo-identidade; cartões em Cartões, specs/021-modulo-cartoes; recebíveis em Cobranças, specs/022-modulo-cobrancas). Classe explícita (sem top-level statements) para não
/// gerar um segundo <c>Program</c> público, que conflitaria com o da API nos testes.
/// </summary>
public static class ProgramaWorker
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        builder.AddTelemetriaWorker();

        builder.Services
            .AddNotificacoes()
            .AddPersistencia(builder.Configuration)
            .AddMensageria()
            .AddModulos(builder.Configuration);

        var app = builder.Build();

        // Falha na partida se o fuso de Brasília não existir (specs/014-cartao-credito-cobrancas, R7).
        _ = app.Services.GetRequiredService<CalendarioBrasilia>();

        app.MapSaude();

        await app.RunAsync();
    }
}
