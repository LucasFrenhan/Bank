# Contrato: público do módulo Contas

**Versão**: 1.0.0 · **Spec**: [../spec.md](../spec.md) · **Research**: R3, R4, R7 a R12

Contrato interno do processo (constituição, Princípio V). Pode mudar sem versão nova, desde que
todos os consumidores sejam ajustados no mesmo PR.

- **Projeto**: `src/backend/src/Modulos/Contas/Bank.Modulos.Contas.Contratos`.
- **Namespace**: `Bank.Modulos.Contas.Contratos`.
- **Depende de**: BCL, `Bank.SharedKernel` e `Bank.Modulos.Identidade.Contratos`, por causa de
  `UsuarioId` e `TipoConta`.

O contrato HTTP de `/api/v1/carteiras/minha` e de `/api/v1/transferencias/extrato` não muda. Ele
continua descrito em `specs/003-usuarios-carteiras`, `specs/006-transferencias` e
`specs/012-dados-bancarios-carteira`.

## Tipos de valor

```csharp
public readonly record struct CarteiraId(Guid Valor) : IIdentificador<CarteiraId>;     // De, Novo, ToString
public readonly record struct LancamentoId(Guid Valor) : IIdentificador<LancamentoId>;
public readonly record struct OrigemId(Guid Valor) : IIdentificador<OrigemId>;      // id da operação de origem, sem FK

public enum TipoLancamento
{
    Abertura = 1, Transferencia = 2, PagamentoFatura = 3, LiquidacaoRecebivel = 4, AntecipacaoRecebivel = 5,
}

public enum DirecaoLancamento { Entrada = 1, Saida = 2 }

/// Derivado do tipo do lançamento; gravado em tipo_origem.
public enum TipoOrigem { Transferencia = 1, Fatura = 2, Recebivel = 3 }

public sealed record OrigemLancamento(TipoOrigem Tipo, OrigemId Id);

public enum TipoContaBancaria { ContaCorrente = 1, ContaPoupanca = 2 }   // valores de hoje
```

Os nomes e os valores numéricos são os de hoje. Nas colunas e nas respostas HTTP, os enums são
gravados e expostos como texto.

## Consultas

```csharp
public sealed record DadosContaBancaria(
    string CodigoBanco, string NomeBanco, string Agencia, string Numero, string Digito, TipoContaBancaria Tipo);

public sealed record CarteiraDoUsuario(
    CarteiraId CarteiraId, UsuarioId UsuarioId, decimal Saldo, string Moeda, DateTimeOffset AtualizadoEm,
    DadosContaBancaria ContaBancaria);

public sealed record ItemRazao(
    LancamentoId LancamentoId, TipoLancamento Tipo, DirecaoLancamento Direcao, OrigemLancamento? Origem,
    decimal Valor, string? Descricao, DateTimeOffset CriadoEm);

public sealed record PaginaRazao(IReadOnlyList<ItemRazao> Itens, int TotalItens);

public interface IConsultasContas
{
    Task<CarteiraDoUsuario?> ObterCarteiraDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken);

    /// Usuário de cada carteira (comprovante e contraparte do extrato); ids inexistentes ficam de fora.
    Task<IReadOnlyDictionary<CarteiraId, UsuarioId>> ObterUsuariosDasCarteirasAsync(
        IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken);

    /// Mais recente primeiro (criado_em desc, id desc); o total respeita o filtro de direção.
    Task<PaginaRazao> ObterRazaoAsync(
        CarteiraId carteiraId, DirecaoLancamento? direcao, int deslocamento, int quantidade, CancellationToken cancellationToken);
}
```

São leituras sem rastreamento que só tocam o schema `contas`. Nenhuma delas devolve o nome do
titular, que vem de Identidade.

## Movimentação

```csharp
public sealed record Movimentacao(
    CarteiraId CarteiraId, decimal Valor, TipoLancamento Tipo, OrigemId OrigemId, string? Descricao, DateTimeOffset Em)
{
    public const int TamanhoMaximoDescricao = 200;
}

public sealed record CarteiraBloqueada(CarteiraId CarteiraId, UsuarioId UsuarioId, decimal Saldo);

public interface IMovimentacaoContas
{
    /// FOR UPDATE em ordem de identificador; devolve só as que existem. Exige unidade de trabalho iniciada.
    Task<IReadOnlyList<CarteiraBloqueada>> BloquearAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken);

    /// Bloqueia, se preciso; falha com ErrosContas.SaldoInsuficiente sem alterar nada; senão debita e acrescenta
    /// o lançamento de saída. Nada é gravado antes de IUnidadeDeTrabalho.ConfirmarAsync.
    Task<Resultado> DebitarAsync(Movimentacao movimentacao, CancellationToken cancellationToken);

    /// Bloqueia, se preciso; credita e acrescenta o lançamento de entrada.
    Task CreditarAsync(Movimentacao movimentacao, CancellationToken cancellationToken);
}
```

Regras:

- `Tipo` não pode ser `Abertura`. `Valor` tem que ser maior que zero e ter até 2 casas. `Descricao`
  tem no máximo 200 caracteres. Uma violação é erro de programação e lança `ArgumentException`.
- O tipo de origem é derivado do tipo do lançamento:
  - `Transferencia` → `Transferencia`;
  - `PagamentoFatura` → `Fatura`;
  - `LiquidacaoRecebivel` e `AntecipacaoRecebivel` → `Recebivel`.
- Sem unidade de trabalho iniciada, os métodos lançam `InvalidOperationException`.
- Uma movimentação repetida (mesma origem e direção) aparece na confirmação como
  `Confirmacao.Duplicidade(RestricoesContas.OrigemDuplicada)`. O chamador trata ou falha
  (clarificação de 2026-11-28).

```csharp
public static class RestricoesContas
{
    public const string OrigemDuplicada = "ux_lancamentos_origem";
}
```

Uso pela transferência (research R5):

```text
IniciarAsync ─► BloquearAsync([origem, destino]) ─► Transferencia.Executar ─► DebitarAsync(origem) ──falha──► Desfazer, 422 saldo-insuficiente
                                                                                  │ ok
                                                  CreditarAsync(destino) ─► Adicionar(transferência, evento) ─► ConfirmarAsync
```

## Abertura de conta

```csharp
public sealed record NovaConta(UsuarioId UsuarioId, TipoConta TipoConta, DateTimeOffset CriadoEm);

public sealed record ContaAberta(CarteiraId CarteiraId, decimal Saldo, string Moeda);

public interface IAberturaContas
{
    /// Próximo número da sequência, conta corrente 001/0001, carteira com o saldo de demonstração do perfil e
    /// lançamento de abertura (se saldo > 0), acrescentados à unidade de trabalho sem gravar. Exige unidade iniciada.
    Task<ContaAberta> AbrirAsync(NovaConta novaConta, CancellationToken cancellationToken);
}
```

Uso pelo cadastro (`RegistrarUsuario`, no núcleo antigo):

```text
ICadastroIdentidade.PrepararAsync ──falha──► 400/409, nada gravado
     │ ok
IniciarAsync ─► IAberturaContas.AbrirAsync ─► ConfirmarAsync ─► Duplicidade(r) ─► ErroDeDuplicidade(r) ?? throw
                                                    │ Ok
                                                    └─► RegistrarConcluido ─► 201
```

## Porta de Identidade implementada por Contas

O módulo implementa `Bank.Modulos.Identidade.Contratos.ICarteiraDoTitular`, que fornece a claim
`carteira_id`, e a registra em `AddModuloContasApi` (research R9). O núcleo antigo deixa de
implementá-la.

## Erros

```csharp
public static class ErrosContas
{
    public static readonly Erro SaldoInsuficiente;       // RegraDeNegocio, "saldo-insuficiente"
    public static readonly Erro CarteiraNaoEncontrada;   // NaoEncontrado, "carteira-nao-encontrada"
    public static readonly TitulosProblema Titulos;
}
```

| Código | Título | `detail` |
| --- | --- | --- |
| `saldo-insuficiente` | Saldo insuficiente | O saldo disponível não cobre o valor da transferência. |
| `carteira-nao-encontrada` | Carteira não encontrada | Carteira não encontrada para o usuário autenticado. |

`ErrosFatura.SaldoInsuficiente` (Cartões, no núcleo antigo) continua com o próprio `detail` e passa a
usar `ErrosContas.SaldoInsuficiente.Codigo`.

## Ponto de registro

```csharp
namespace Bank.Modulos.Contas;

public static class ModuloContas
{
    public static IServiceCollection AddModuloContas(this IServiceCollection servicos, IConfiguration configuracao);
    public static IServiceCollection AddModuloContasApi(this IServiceCollection servicos, IConfiguration configuracao);
    public static IServiceCollection AddModuloContasWorker(this IServiceCollection servicos, IConfiguration configuracao);
    public static IEndpointRouteBuilder MapModuloContas(this IEndpointRouteBuilder rotas);
}
```

A divisão dos registros está na research R12. Nos `RegistroModulos`, Identidade é registrada antes
de Contas.
