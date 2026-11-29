using Bank.SharedKernel.Aplicacao;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Bank.SharedKernel.Web;

/// <summary>
/// Cabeçalho <c>Idempotency-Key</c> dos comandos idempotentes, comum aos endpoints dos módulos e do host
/// (specs/020-modulo-transferencias, research R7).
/// </summary>
public static class EndpointsIdempotentes
{
    public const string CabecalhoIdempotencia = Entradas.CampoChave;

    /// <summary>Marca o <c>Idempotency-Key</c> como obrigatório no OpenAPI.</summary>
    public static RouteHandlerBuilder ComChaveIdempotencia(this RouteHandlerBuilder rota, string descricao) =>
        rota.AddOpenApiOperationTransformer((OpenApiOperation operacao, OpenApiOperationTransformerContext _, CancellationToken _) =>
        {
            foreach (var parametro in operacao.Parameters ?? [])
            {
                if (parametro is OpenApiParameter cabecalho && cabecalho.Name == CabecalhoIdempotencia)
                {
                    cabecalho.Required = true;
                    cabecalho.Description = descricao;
                }
            }

            return Task.CompletedTask;
        });
}
