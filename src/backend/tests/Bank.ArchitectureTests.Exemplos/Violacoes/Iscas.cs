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
