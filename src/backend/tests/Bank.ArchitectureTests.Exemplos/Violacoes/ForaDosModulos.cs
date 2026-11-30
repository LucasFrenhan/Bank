// Violações com origem fora dos módulos: Shared Kernel e host (contracts/regras-fronteira.md).

using Bank.Modulos.Alfa.Contratos;

namespace Bank.SharedKernel.Exemplo
{
    /// <summary>MOD-05: a parte pura do Shared Kernel depende de um módulo.</summary>
    internal static class KernelUsaModulo
    {
        public static string Nome(AlfaResumo resumo) => resumo.Nome;
    }
}

namespace Bank.SharedKernel.Infrastructure.Exemplo
{
    /// <summary>MOD-05: a infraestrutura comum do Shared Kernel depende de um módulo.</summary>
    internal static class InfraComumUsaModulo
    {
        public static string Nome(AlfaResumo resumo) => resumo.Nome;
    }
}

namespace Bank.Api.Exemplo
{
    /// <summary>MOD-06: um host usa o interno de um módulo.</summary>
    internal static class HostUsaInterno
    {
        public static string Nome(Modulos.Alfa.Domain.Alfa alfa) => alfa.Nome;
    }
}

namespace Bank.SharedKernel.Web.Exemplo
{
    /// <summary>MOD-05: a web comum depende de um módulo (specs/018-modulo-identidade, R10).</summary>
    internal static class WebComumUsaModulo
    {
        public static string Nome(AlfaResumo resumo) => resumo.Nome;
    }
}

namespace Bank.Domain.Exemplo
{
    /// <summary>MOD-06: o núcleo antigo usa o interno do módulo Cartões em vez do contrato (specs/021-modulo-cartoes, US4).</summary>
    internal static class NucleoUsaCartaoInterno
    {
        public static string Digitos(Modulos.Cartoes.Domain.Cartao cartao) => cartao.UltimosDigitos;
    }
}

namespace Bank.Application.Exemplo
{
    /// <summary>MOD-06: o núcleo antigo usa o interno do módulo Cobranças em vez do contrato (specs/022-modulo-cobrancas, US5).</summary>
    internal static class NucleoUsaCobrancaInterna
    {
        public static decimal Valor(Modulos.Cobrancas.Domain.Cobranca cobranca) => cobranca.Valor;
    }
}

namespace Bank.Infrastructure.Exemplo
{
    /// <summary>
    /// MOD-06: o núcleo antigo usa o interno do módulo Notificações, que não tem contrato de negócio
    /// (specs/023-modulo-notificacoes, US3).
    /// </summary>
    internal static class NucleoUsaNotificacaoInterna
    {
        public static string Mensagem(Modulos.Notificacoes.Domain.NotificacaoAuditoria notificacao) => notificacao.Mensagem;
    }
}
