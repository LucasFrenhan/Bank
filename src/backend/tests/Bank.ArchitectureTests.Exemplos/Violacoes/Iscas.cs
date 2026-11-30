// Tipos-isca com nomes do núcleo antigo, do Shared Kernel e dos hosts, só para provar as regras de fronteira
// (specs/017-modulos-fundacao, research R5). Nunca fazem parte da arquitetura real.

namespace Bank.Domain.Exemplo
{
    internal static class TipoDoNucleoAntigo
    {
        public static string Valor() => "núcleo antigo";
    }
}

namespace Bank.SharedKernel.Infrastructure.Exemplo
{
    internal static class ConversorDeExemplo
    {
        public static string Converter() => "conversor";
    }
}

namespace Bank.SharedKernel.Web.Exemplo
{
    /// <summary>Web comum (specs/018-modulo-identidade, R10): pode usar ASP.NET Core sem violar o MOD-05.</summary>
    internal static class TradutorWebDeExemplo
    {
        public static Microsoft.AspNetCore.Http.IResult Traduzir() => Microsoft.AspNetCore.Http.Results.NoContent();
    }
}

namespace Bank.Modulos.Cartoes.Domain
{
    /// <summary>Isca com o nome do cartão interno do módulo Cartões (specs/021-modulo-cartoes, US4).</summary>
    internal sealed class Cartao
    {
        public string UltimosDigitos { get; } = "7899";
    }
}

namespace Bank.Modulos.Cobrancas.Domain
{
    /// <summary>Isca com o nome da cobrança interna do módulo Cobranças (specs/022-modulo-cobrancas, US5).</summary>
    internal sealed class Cobranca
    {
        public decimal Valor { get; } = 299.90m;
    }
}

namespace Bank.Modulos.Notificacoes.Domain
{
    /// <summary>Isca com o nome da notificação interna do módulo Notificações (specs/023-modulo-notificacoes, US3).</summary>
    internal sealed class NotificacaoAuditoria
    {
        public string Mensagem { get; } = "Você recebeu R$ 1,00.";
    }
}
