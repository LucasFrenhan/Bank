# Contrato: unidade de trabalho genérica

**Versão**: 1.0.0 · **Spec**: [../spec.md](../spec.md) · **Research**: R1 a R3

Abstração técnica do Shared Kernel (constituição, Princípio VIII). Não contém regra de nenhum
contexto.

## Abstração (`Bank.SharedKernel`, namespace `Bank.SharedKernel.Aplicacao`)

```csharp
public interface IUnidadeDeTrabalho
{
    /// Abre a transação ReadCommitted compartilhada pelos contextos de dados do escopo.
    /// InvalidOperationException se já houver uma em andamento.
    Task IniciarAsync(CancellationToken cancellationToken);

    /// Grava as mudanças de todos os contextos participantes, na ordem de registro, e confirma.
    /// Numa violação de unicidade, desfaz tudo e devolve Duplicidade com o nome da restrição.
    /// InvalidOperationException se não houver transação.
    Task<Confirmacao> ConfirmarAsync(CancellationToken cancellationToken);

    /// Desfaz a transação em andamento (sem efeito se não houver) e descarta as mudanças rastreadas.
    Task DesfazerAsync(CancellationToken cancellationToken);
}

public readonly record struct Confirmacao
{
    public string? Restricao { get; }
    public bool Sucesso => Restricao is null;
    public static Confirmacao Ok { get; }
    public static Confirmacao Duplicidade(string restricao);
}
```

## Implementação (`Bank.SharedKernel.Infrastructure`)

```csharp
public static class BancoCompartilhado
{
    /// NpgsqlDataSource singleton (ConnectionStrings:Bank), NpgsqlConnection por escopo e a
    /// IUnidadeDeTrabalho. Idempotente: núcleo antigo e módulos podem chamar.
    public static IServiceCollection AddBancoCompartilhado(this IServiceCollection servicos, IConfiguration configuracao);

    /// Registra o DbContext com UseNpgsql(conexão do escopo) e o inscreve na unidade de trabalho.
    public static IServiceCollection AddContextoDeDados<TContexto>(
        this IServiceCollection servicos, Action<NpgsqlDbContextOptionsBuilder>? npgsql = null)
        where TContexto : DbContext;
}
```

Garantias:

| Situação | Resultado |
| --- | --- |
| Dois contextos gravam e `ConfirmarAsync` dá certo | um único commit com as duas gravações |
| A gravação do segundo contexto viola uma restrição única | rollback de tudo, os `ChangeTracker` limpos, `Duplicidade(nome)` |
| Outra falha de banco | a exceção escapa; o `DisposeAsync` do escopo descarta a transação |
| Nenhum `IniciarAsync` | os contextos funcionam como hoje (`SaveChanges` com transação implícita própria) |
| `UnidadeDeTransferencia` | continua abrindo a própria transação no `BankDbContext`, na mesma conexão |

## Uso pelos contextos

| Contexto | Como usa |
| --- | --- |
| Núcleo antigo, casos de uso de cartão, cobrança, fatura, recebível e processamento diário | `IUnidadeDeTrabalhoNucleo` (adaptador), sem mudança no `switch` de `ResultadoGravacao` |
| Núcleo antigo, cadastro | `IUnidadeDeTrabalho` direto + `ICadastroIdentidade.ErroDeDuplicidade` |
| Identidade, login, renovação e saída | `IUnidadeDeTrabalho` direto; `Confirmacao` sem sucesso → `InvalidOperationException` (hoje a exceção do banco escapa; continua 500) |

Tradução feita pelo adaptador do núcleo antigo (as constantes são as de hoje):

| Restrição | `ResultadoGravacao` |
| --- | --- |
| `AutorizacaoCartaoConfiguracao.IndiceChave`, `FaturaConfiguracao.IndiceChave`, `RecebivelConfiguracao.IndiceChave` | `ChaveDuplicada` |
| `CartaoConfiguracao.IndiceUsuario` | `CartaoDoUsuarioDuplicado` |
| `CartaoConfiguracao.IndiceImpressaoDigital` | `NumeroDeCartaoDuplicado` |
| `CobrancaConfiguracao.IndiceCodigo` | `CodigoDeCobrancaDuplicado` |
| outra | `InvalidOperationException` (500, como hoje) |
