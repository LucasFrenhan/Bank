# Contrato técnico: migrations na inicialização

**Feature**: [../spec.md](../spec.md) · FR-011 a FR-015 · research R6 a R8

Substitui o `MigracoesNaInicializacao` do núcleo antigo e os seis `Migracoes<Modulo>NaInicializacao`.
O coordenador fica em `src/backend/src/SharedKernel/Bank.SharedKernel.Infrastructure/Persistencia/`
e não tem SQL próprio: todo o SQL de histórico vem do `IHistoryRepository` do EF. O que é específico
do `public` herdado do núcleo antigo fica no bloco de mensageria, em `.sql` fixos.

## Registro

```csharp
namespace Bank.SharedKernel.Infrastructure.Persistencia;

public static class MigracoesRegistro
{
    /// Inscreve TContexto nas migrations da inicialização (só a API chama). Na primeira chamada, registra o
    /// coordenador (serviço hospedado) e as opções da seção "Persistencia".
    /// historicoDaMain: ids de migration que identificam o contexto num banco na versão da main anterior à
    /// spec 024: os do próprio histórico ou, com legado, os do histórico legado.
    /// legado: histórico fora do schema do contexto (só a mensageria).
    public static IServiceCollection AddMigracoesNaInicializacao<TContexto>(
        this IServiceCollection servicos,
        IReadOnlyCollection<string> historicoDaMain,
        ILegadoDeMigracoes<TContexto>? legado = null)
        where TContexto : DbContext;
}

/// Histórico e objetos que um contexto herda de fora do próprio schema (só a mensageria, que herda o public do
/// núcleo antigo). A implementação usa SQL fixo do próprio contexto; o coordenador não monta SQL.
public interface ILegadoDeMigracoes<in TContexto> where TContexto : DbContext
{
    /// Ids do histórico legado, ou null se ele não existe.
    Task<IReadOnlyCollection<string>?> LerHistoricoAsync(TContexto contexto, CancellationToken cancellationToken);

    /// Move para o schema do contexto o que ele herda e apaga o resto do legado, inclusive o histórico legado.
    /// Roda na transação da conversão.
    Task AssumirAsync(TContexto contexto, CancellationToken cancellationToken);
}
```

Ordem de chamada nos hosts (API), que é a ordem de conversão e de `MigrateAsync`:

1. `AddMensageriaApi` (mensageria);
2. `AddModuloIdentidadeApi`, `AddModuloContasApi`, `AddModuloTransferenciasApi`,
   `AddModuloCartoesApi`, `AddModuloCobrancasApi` e `AddModuloNotificacoesApi`.

## Estados de um contexto

Primeiro, o histórico do próprio contexto é lido pelo `IHistoryRepository` (`ExistsAsync` e
`GetAppliedMigrationsAsync`).

| Estado | Condição |
| --- | --- |
| Atual | o histórico próprio existe e todos os ids aplicados estão entre as migrations do assembly (pode haver pendentes de uma spec futura) |
| Na main | sem legado: ids aplicados = `historicoDaMain`. Com legado: o histórico próprio não existe e `LerHistoricoAsync` = `historicoDaMain` |
| Vazio | o histórico próprio não existe e, com legado, `LerHistoricoAsync` devolve null |
| Desatualizado | qualquer outro |

## Comportamento do coordenador

Com `Persistencia:AplicarMigracoesNaInicializacao = false`, não faz nada (como hoje).

1. Abre um escopo e uma transação na conexão compartilhada, e associa a ela cada contexto
   (`Database.UseTransactionAsync`).
2. Classifica todos os contextos.
3. Aceita só os casos abaixo; nos outros, lança `InvalidOperationException` sem mudar nada:
   - todos Vazio (banco novo);
   - nenhum Vazio nem Desatualizado: cada um Atual ou Na main (banco existente).

   A mensagem tem uma linha por contexto, `<Contexto>: <Estado> (aplicadas: …; esperadas: …)`, e
   diz que o banco precisa estar na `main` imediatamente anterior à spec 024.
4. Para cada contexto Na main, na ordem de registro:
   - `legado.AssumirAsync`, se houver;
   - `GetCreateIfNotExistsScript` do histórico próprio;
   - um `GetDeleteScript` por id antigo, se o histórico for próprio;
   - `GetInsertScript` de cada migration do assembly. Hoje é só a `Inicial`, que corresponde ao
     estado da `main`.
5. Commit.
6. `MigrateAsync` de cada contexto, na ordem de registro.

O coordenador não executa nenhum SQL escrito à mão: os scripts vêm do `IHistoryRepository`
(`GetCreateIfNotExistsScript`, `GetDeleteScript` e `GetInsertScript`), executados com
`ExecuteSqlRawAsync`.

## Legado da mensageria (`LegadoDoNucleoAntigo`)

Implementação interna de `ILegadoDeMigracoes<MensageriaDbContext>` em
`Bank.SharedKernel.Mensageria/Persistencia/`. Usa três `.sql` fixos, que citam `public`
literalmente:

- `Sql/Consultas/ExisteHistoricoDoNucleoAntigo.sql`:
  `SELECT to_regclass('public."__EFMigrationsHistory"') IS NOT NULL AS "Value"`
- `Sql/Consultas/LerHistoricoDoNucleoAntigo.sql`:
  `SELECT "MigrationId" AS "Value" FROM public."__EFMigrationsHistory" ORDER BY "MigrationId"`
  (só executada quando a anterior devolve verdadeiro)
- `Sql/Migracoes/AssumirOutboxDoNucleoAntigo.sql`:

```sql
-- Origem: specs/024-remover-nucleo-antigo (FR-012, FR-014; research R7).
CREATE SCHEMA IF NOT EXISTS mensageria;
ALTER TABLE public.outbox_eventos SET SCHEMA mensageria;
ALTER TABLE public.eventos_processados SET SCHEMA mensageria;
DROP FUNCTION public.impedir_alteracao_de_registro_imutavel();
DROP TABLE public."__EFMigrationsHistory";
```

O `historicoDaMain` da mensageria são os 19 ids do núcleo antigo
(`HistoricoDoNucleoAntigo.Ids`). Os índices, a chave primária e as restrições acompanham as
tabelas. Não há sequência própria (os ids são UUID).

## Garantias

- Banco vazio: sete schemas criados, cada um pela própria `Inicial`, sem depender de outro
  contexto (FR-011).
- Banco na `main`: nenhuma linha de módulo é tocada. Só os históricos e as duas tabelas do outbox
  mudam (FR-012).
- Banco desatualizado ou misto: falha antes de qualquer mudança (FR-014).
- Segunda inicialização: nenhuma conversão e nenhuma migration pendente (FR-015).
- Worker: não registra o coordenador (como hoje).
