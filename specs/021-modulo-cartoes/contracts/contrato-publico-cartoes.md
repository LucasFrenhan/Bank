# Contrato: público do módulo Cartões

**Versão**: 1.0.0 · **Spec**: [../spec.md](../spec.md) · **Research**: R2 a R8, R11, R14

Contrato interno do processo (constituição, Princípio V). Pode mudar sem versão nova, desde que
todos os consumidores sejam ajustados no mesmo PR.

- **Projeto**: `src/backend/src/Modulos/Cartoes/Bank.Modulos.Cartoes.Contratos`.
- **Namespace**: `Bank.Modulos.Cartoes.Contratos`.
- **Depende de**: BCL, `Bank.SharedKernel` e `Bank.Modulos.Identidade.Contratos` (`UsuarioId`).
- **`InternalsVisibleTo`**: `Bank.Modulos.Cartoes` (construtor de `DadosCartaoInformados` e
  `RestricoesCartoes.IndicePagamentoAprovado`) e os três projetos de teste. `Bank.Infrastructure` entra
  só enquanto o mapeamento de autorizações estiver no núcleo antigo (tasks T022 a T043).

O contrato HTTP de `/api/v1/cartoes` e `/api/v1/faturas` não muda. Ele continua descrito em
`specs/014-cartao-credito-cobrancas` e `specs/015-frontend-cartao-credito`.

**Consumidor nesta spec**: o núcleo antigo (pagamento e detalhe de cobrança, endpoints de cobranças e
a unidade de trabalho). Nenhum outro módulo usa Cartões.

## Identificador

```csharp
/// Cobrança à qual uma autorização ou compra se refere, guardada sem chave estrangeira (FR-008).
public readonly record struct ReferenciaCobranca(Guid Valor) : IIdentificador<ReferenciaCobranca>;  // De, Novo(agora), ToString
```

## Tipos de apoio

```csharp
public enum MotivoRecusa
{
    CartaoNaoAutorizado = 1,
    FaturaVencida = 2,
    LimiteInsuficiente = 3,
}

public enum ResultadoDecisao
{
    Aprovada = 1,
    Recusada = 2,
}

/// Número, validade (MM/AA) e CVV já validados. Só o módulo cria (construtor interno).
/// ToString mascara o conteúdo (spec 014, research R2).
public sealed class DadosCartaoInformados { /* sem membros públicos além de ToString */ }

/// Código e nome da bandeira; também o formato HTTP usado pelas rotas de Cartões e de Cobranças (R14).
public sealed record BandeiraResposta(string Codigo, string Nome);
```

## Erros e restrições

```csharp
public static class ErrosCartoes
{
    public static readonly Erro NaoAutorizado;               // cartao-nao-autorizado, RegraDeNegocio
    public static readonly Erro BloqueadoPorFaturaVencida;   // cartao-bloqueado-fatura-vencida, RegraDeNegocio
    public static readonly Erro LimiteInsuficiente;          // limite-cartao-insuficiente, RegraDeNegocio

    public static Erro De(MotivoRecusa motivo);

    /// Títulos de ProblemDetails dos três códigos acima, com os textos de hoje.
    public static readonly TitulosProblema Titulos;
}

public static class RestricoesCartoes
{
    /// Nome do índice (interno: visível só ao módulo e, durante a transição, ao núcleo antigo).
    internal const string IndicePagamentoAprovado = "ux_autorizacoes_cartao_chave";

    /// Verdadeiro quando a restrição violada na confirmação é a chave de pagamento aprovado
    /// (pagador + chave de idempotência). O nome da restrição fica no módulo (FR-019).
    public static bool EhPagamentoDuplicado(string restricao);
}
```

Códigos, mensagens, tipos e títulos são os de antes da extração.

## Pagamento com o cartão

```csharp
public sealed record PedidoAutorizacao(
    UsuarioId PagadorUsuarioId,
    DadosCartaoInformados Dados,
    ReferenciaCobranca Cobranca,
    decimal Valor,
    string Descricao,
    string Estabelecimento,          // nome do lojista no momento da compra
    Guid ChaveIdempotencia);

public sealed record DecisaoBandeira(
    ResultadoDecisao Resultado,
    MotivoRecusa? Motivo,            // só na recusa
    string? CodigoBandeira,          // nulo se o número não for de bandeira conhecida
    string UltimosDigitos,
    string? CodigoAutorizacao,       // só na aprovação
    Guid? CartaoId,                  // só na aprovação; usado apenas no log de cobrança paga
    DateOnly DataCompra,             // dia do ciclo da compra (pode ser o 1º dia do ciclo seguinte)
    DateTimeOffset Em);              // instante da decisão, lido com o cartão bloqueado

public sealed record PagamentoAprovadoCartao(
    ReferenciaCobranca Cobranca,
    decimal Valor,
    string CodigoBandeira,
    string UltimosDigitos,
    string CodigoAutorizacao,
    string Estabelecimento,
    DateTimeOffset Em,
    bool DadosConferem);             // os dados informados são do cartão do pagador

public interface IPagamentosCartoes
{
    /// Titular, número, validade, cartão vencido (dia de Brasília) e CVV, acumulando os erros nessa
    /// ordem, com os campos nomeTitularCartao, numeroCartao, validade e cvv (FR-007).
    Resultado<DadosCartaoInformados> ValidarDados(string? nomeTitular, string? numero, string? validade, string? cvv);

    /// Pagamento aprovado do pagador com a chave, se houver, e se os dados informados conferem.
    /// Leitura sem rastreamento, sem transação (FR-009).
    Task<PagamentoAprovadoCartao?> ObterAprovadoPorChaveAsync(
        UsuarioId pagador, Guid chaveIdempotencia, DadosCartaoInformados dados, CancellationToken cancellationToken);

    /// Confere os dados, bloqueia o cartão (se conferem), decide pela bandeira (dados, fatura vencida, limite)
    /// e acrescenta à unidade de trabalho de quem chama a autorização aprovada com o consumo do limite e a
    /// compra na fatura do ciclo, ou a autorização recusada. Emite bank.cobrancas.autorizacoes. Nada é gravado
    /// antes de IUnidadeDeTrabalho.ConfirmarAsync; um pagamento aprovado repetido aparece na confirmação como
    /// duplicidade reconhecida por RestricoesCartoes.EhPagamentoDuplicado. Sem unidade de trabalho iniciada,
    /// lança InvalidOperationException (FR-006).
    Task<DecisaoBandeira> AutorizarAsync(PedidoAutorizacao pedido, CancellationToken cancellationToken);
}
```

**Ordem de bloqueio esperada de quem chama**: bloquear a própria entidade (a cobrança) antes de
`AutorizarAsync`, que bloqueia o cartão (FR-011).

## Consultas

```csharp
public interface IConsultasCartoes
{
    /// Bandeira do catálogo (Visa, Mastercard), sem acesso ao banco; nula se o código não existir (FR-010).
    BandeiraResposta? ObterBandeira(string codigo);
}
```

## Ponto de registro (fora do contrato, único tipo público do módulo)

```csharp
public static class ModuloCartoes
{
    public const string NomeMedidor = "Bank.Cartoes";
    public const string NomeMedidorProcessamento = "Bank.Processamento";
    public const string NomeFonteProcessamento = "Bank.Processamento";

    public static IServiceCollection AddModuloCartoes(this IServiceCollection servicos, IConfiguration configuracao);
    public static IServiceCollection AddModuloCartoesApi(this IServiceCollection servicos, IConfiguration configuracao);
    public static IServiceCollection AddModuloCartoesWorker(this IServiceCollection servicos, IConfiguration configuracao);
    public static IEndpointRouteBuilder MapModuloCartoes(this IEndpointRouteBuilder rotas);
}
```

## Fora do contrato

Cartão, fatura, compra, lançamento, juros, opções, dados derivados, repositórios, consultas de
fatura, o processamento diário de Cartões e a unidade de Cartões são internos. O processamento diário
não passa pelo contrato (FR-014a).
