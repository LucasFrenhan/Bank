using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Bandeira.Api.Endpoints.Autenticacao;

/// <summary>Um emissor e as chaves de API dele; mais de uma chave permite trocar sem parar (R11).</summary>
internal sealed class EmissorOptions
{
    public string Codigo { get; set; } = string.Empty;

    public IList<string> Chaves { get; } = [];
}

/// <summary>Chaves do operador da bandeira (specs/027-pagamento-parcial-estorno, research R7), só para <c>/operacao/v1</c>.</summary>
internal sealed class OperadorOptions
{
    public IList<string> Chaves { get; } = [];
}

/// <summary>Seção <c>Autenticacao</c>: os emissores aceitos (R11) e o operador. As chaves ficam fora do repositório (FR-032).</summary>
internal sealed class EmissoresOptions
{
    public const string Secao = "Autenticacao";
    public const int TamanhoMinimoChave = 16;

    public IList<EmissorOptions> Emissores { get; } = [];

    public OperadorOptions Operador { get; } = new();
}

internal sealed class ValidarEmissores : IValidateOptions<EmissoresOptions>
{
    public ValidateOptionsResult Validate(string? name, EmissoresOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var falhas = new List<string>();
        if (options.Emissores.Count == 0)
        {
            falhas.Add("Configure pelo menos um emissor em Autenticacao:Emissores.");
        }

        foreach (var emissor in options.Emissores)
        {
            if (string.IsNullOrWhiteSpace(emissor.Codigo) || emissor.Codigo.Length > 30)
            {
                falhas.Add("Todo emissor precisa de um Codigo com até 30 caracteres.");
            }

            if (emissor.Chaves.Count == 0 || emissor.Chaves.Any(c => c is null || c.Length < EmissoresOptions.TamanhoMinimoChave))
            {
                falhas.Add($"O emissor '{emissor.Codigo}' precisa de chaves com pelo menos {EmissoresOptions.TamanhoMinimoChave} caracteres.");
            }
        }

        if (options.Emissores.GroupBy(e => e.Codigo, StringComparer.Ordinal).Any(g => g.Count() > 1))
        {
            falhas.Add("Códigos de emissor repetidos.");
        }

        if (options.Emissores.SelectMany(e => e.Chaves).GroupBy(c => c, StringComparer.Ordinal).Any(g => g.Count() > 1))
        {
            falhas.Add("A mesma chave não pode pertencer a dois emissores.");
        }

        // Operador (specs/027-pagamento-parcial-estorno): obrigatório e com chaves só dele.
        if (options.Operador.Chaves.Count == 0 || options.Operador.Chaves.Any(c => c is null || c.Length < EmissoresOptions.TamanhoMinimoChave))
        {
            falhas.Add($"Configure em Autenticacao:Operador:Chaves chaves com pelo menos {EmissoresOptions.TamanhoMinimoChave} caracteres.");
        }

        if (options.Operador.Chaves.Intersect(options.Emissores.SelectMany(e => e.Chaves), StringComparer.Ordinal).Any())
        {
            falhas.Add("A chave do operador não pode ser de um emissor.");
        }

        return falhas.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(falhas);
    }
}

/// <summary>O emissor reconhecido pela chave, no escopo da requisição.</summary>
internal sealed class EmissorAtual
{
    private string? _codigo;

    public string Codigo => _codigo ?? throw new InvalidOperationException("Requisição sem emissor autenticado.");

    public void Definir(string codigo) => _codigo = codigo;
}

/// <summary>
/// Autenticação por <c>X-Api-Key</c> em todas as rotas <c>/v1</c> (FR-011, R11): sem chave ou com
/// chave errada → <c>401</c> antes de ler o corpo. Compara em tempo constante contra todas as chaves.
/// </summary>
internal sealed class AutenticacaoPorChave(RequestDelegate proximo, IOptions<EmissoresOptions> opcoes)
{
    public const string Cabecalho = "X-Api-Key";

    private readonly (string Codigo, byte[] Chave)[] _chaves = opcoes.Value.Emissores
        .SelectMany(e => e.Chaves.Select(c => (e.Codigo, Encoding.UTF8.GetBytes(c))))
        .ToArray();

    public async Task InvokeAsync(HttpContext contexto, EmissorAtual emissor)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(emissor);
        if (Reconhecer(contexto.Request.Headers[Cabecalho].ToString()) is { } codigo)
        {
            emissor.Definir(codigo);
            await proximo(contexto);
            return;
        }

        await Problemas.NaoAutenticado().ExecuteAsync(contexto);
    }

    private string? Reconhecer(string informada)
    {
        if (string.IsNullOrEmpty(informada))
        {
            return null;
        }

        var bytes = Encoding.UTF8.GetBytes(informada);
        string? reconhecido = null;
        foreach (var (codigo, chave) in _chaves)
        {
            // Sem saída antecipada: o tempo não depende de qual chave bateu.
            if (CryptographicOperations.FixedTimeEquals(bytes, chave))
            {
                reconhecido = codigo;
            }
        }

        return reconhecido;
    }
}

/// <summary>
/// Autenticação do operador em <c>/operacao/v1</c> (specs/027-pagamento-parcial-estorno, research R7): só as chaves de
/// <c>Autenticacao:Operador:Chaves</c>; a de um emissor dá <c>401</c>, como a do operador em <c>/v1</c>.
/// </summary>
internal sealed class AutenticacaoOperador(RequestDelegate proximo, IOptions<EmissoresOptions> opcoes)
{
    private readonly byte[][] _chaves = opcoes.Value.Operador.Chaves.Select(c => Encoding.UTF8.GetBytes(c)).ToArray();

    public async Task InvokeAsync(HttpContext contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        var informada = contexto.Request.Headers[AutenticacaoPorChave.Cabecalho].ToString();
        var reconhecida = false;
        if (!string.IsNullOrEmpty(informada))
        {
            var bytes = Encoding.UTF8.GetBytes(informada);
            foreach (var chave in _chaves)
            {
                // Sem saída antecipada: o tempo não depende de qual chave bateu.
                reconhecida |= CryptographicOperations.FixedTimeEquals(bytes, chave);
            }
        }

        if (reconhecida)
        {
            await proximo(contexto);
            return;
        }

        await Problemas.NaoAutenticado().ExecuteAsync(contexto);
    }
}
