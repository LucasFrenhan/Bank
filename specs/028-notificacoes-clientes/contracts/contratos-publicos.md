# Contratos públicos entre módulos: spec 028

**Spec**: [../spec.md](../spec.md) | **Research**: [../research.md](../research.md) (R5, R7, R8)

Só acréscimos (Princípio V). Cada tipo novo é público no projeto `*.Contratos` do módulo dono, e
o resto continua `internal`.

## Cartões: contrato 1.2.0 → 1.3.0

### `IConsultasCartoes`

```csharp
/// <summary>
/// Verdadeiro se o usuário tem cartão registrado na bandeira (estado Ativo) e dentro da validade no dia de Brasília.
/// Leitura sem rastreamento, sem transação.
/// </summary>
Task<bool> PossuiCartaoAtivoAsync(UsuarioId usuarioId, CancellationToken cancellationToken);
```

### `IPagamentosCartoes`

```csharp
/// <summary>Pedido de autorização com o cartão do próprio titular, sem dados digitados.</summary>
public sealed record PedidoAutorizacaoTitular(
    UsuarioId PagadorUsuarioId,
    ReferenciaCobranca Cobranca,
    decimal Valor,
    string Descricao,
    string Estabelecimento,
    Guid ChaveIdempotencia,
    int Parcelas = 1);

/// <summary>
/// Pagamento aprovado do titular com a chave, se houver; DadosConferem é sempre verdadeiro.
/// Leitura sem rastreamento, sem transação.
/// </summary>
Task<PagamentoAprovadoCartao?> ObterAprovadoDoTitularPorChaveAsync(
    UsuarioId pagador, Guid chaveIdempotencia, CancellationToken cancellationToken);

/// <summary>
/// Como AutorizarAsync, mas com o cartão do próprio titular: sem cartão → recusa local SemCartao; pendente de registro
/// → PendenteRegistro; vencido → CartaoVencido. Recupera número e validade no módulo e segue o mesmo caminho de
/// AutorizarAsync (bloqueio do cartão, bandeira, compra, parcelas, cartoes.compra-registrada). Exige unidade de trabalho
/// iniciada por quem chama.
/// </summary>
Task<DecisaoBandeira> AutorizarComCartaoDoTitularAsync(PedidoAutorizacaoTitular pedido, CancellationToken cancellationToken);
```

### `MotivoRecusa` e `ErrosCartoes`

- `MotivoRecusa.SemCartao = 8` e `MotivoRecusa.CartaoVencido = 9`: recusas locais, sem consulta à
  bandeira. Ficam no fim do enum, que é gravado como texto em `cobrancas.ultima_recusa_motivo`
  (`varchar(30)`, onde os dois nomes cabem; sem migration para isso).
- `ErrosCartoes.SemCartao` (`sem-cartao-credito`) e `ErrosCartoes.CartaoVencido`
  (`cartao-vencido`), ambos `RegraDeNegocio` (422), com título em `ErrosCartoes.Titulos`, e o
  mapeamento em `ErrosCartoes.De(motivo)`.

### Eventos

`FaturaLiberadaV1` e `FaturaAVencerV1`, com `Tipo`, `VersaoAtual`, `TipoEventoValor`, `Json` e
`Serializar()`, no molde de `CobrancaPagaV1`. Ver [eventos.md](eventos.md).

## Cobranças

- `CobrancaEmitidaV1` (evento), no molde de `CobrancaPagaV1`. Ver [eventos.md](eventos.md).
- Nenhuma interface nova: ninguém chama Cobranças de forma síncrona por causa desta spec.

## Notificações

O contrato (`Bank.Modulos.Notificacoes.Contratos`) continua vazio: nenhum módulo chama
Notificações. A spec 023 previa isso "até a #71", e a #71 não precisa de nada nele. A API HTTP é
do próprio módulo ([bank-api.md](bank-api.md)).

## Identidade, Transferências, Contas

Sem mudança. Notificações e Cobranças usam `IConsultasIdentidade` (`ObterTitularAsync`,
`ObterTitularesAsync`, `ObterPorDocumentoAsync`, `NormalizarDocumento`, `OcultarDocumento`) como já
existe.

## Dependências entre módulos (depois da spec)

```text
Cobranças    ──► Identidade, Contas, Cartões (contratos)
Notificações ──► Identidade (contrato); Transferências, Cobranças, Cartões (só os tipos dos eventos)
Cartões      ──► Identidade, Contas (contratos)        # sem mudança
```

Nenhum ciclo novo: Cartões não conhece Cobranças nem Notificações.
