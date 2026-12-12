using Microsoft.Extensions.Options;

namespace Bank.Modulos.Notificacoes.Infrastructure.Retencao;

/// <summary>
/// Retenção das notificações ao cliente (specs/028-notificacoes-clientes, FR-022; research R11): visíveis por
/// <see cref="RetencaoDias"/> e apagadas pela limpeza a cada <see cref="IntervaloLimpeza"/>.
/// </summary>
internal sealed class NotificacoesOptions
{
    public const string Secao = "Notificacoes";

    public int RetencaoDias { get; set; } = 90;

    public TimeSpan IntervaloLimpeza { get; set; } = TimeSpan.FromHours(1);

    public TimeSpan Retencao => TimeSpan.FromDays(RetencaoDias);

    /// <summary>Instante a partir do qual uma notificação ainda é visível.</summary>
    public DateTimeOffset Corte(DateTimeOffset agora) => agora - Retencao;
}

/// <summary>Valida na inicialização: retenção de pelo menos 1 dia e intervalo positivo.</summary>
internal sealed class ValidadorNotificacoesOptions : IValidateOptions<NotificacoesOptions>
{
    public ValidateOptionsResult Validate(string? name, NotificacoesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var falhas = new List<string>();

        if (options.RetencaoDias < 1)
        {
            falhas.Add($"{NotificacoesOptions.Secao}:{nameof(NotificacoesOptions.RetencaoDias)} deve ser de pelo menos 1 dia.");
        }

        if (options.IntervaloLimpeza <= TimeSpan.Zero)
        {
            falhas.Add($"{NotificacoesOptions.Secao}:{nameof(NotificacoesOptions.IntervaloLimpeza)} deve ser maior que zero.");
        }

        return falhas.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(falhas);
    }
}
