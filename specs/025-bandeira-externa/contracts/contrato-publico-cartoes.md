# Contrato público do módulo Cartões: mudanças da spec 025

**Base**: `specs/021-modulo-cartoes/contracts/contrato-publico-cartoes.md` (1.0.0) → **1.1.0**
**Research**: R4, R9

Contrato interno do processo (constituição, Princípio V): muda sem versão nova, com os consumidores
(Cobranças) ajustados no mesmo PR.

## MotivoRecusa

```csharp
public enum MotivoRecusa
{
    CartaoNaoAutorizado = 1,
    FaturaVencida = 2,                 // agora vem da inadimplência informada pela bandeira
    LimiteInsuficiente = 3,
    CartaoPendenteRegistro = 4,        // novo
    ServicoPagamentoIndisponivel = 5,  // novo
    CartaoBloqueado = 6,               // novo
    RecusadaPelaBandeira = 7,          // novo: código desconhecido da bandeira
}
```

## ErrosCartoes

```csharp
public static readonly Erro PendenteRegistro;              // cartao-pendente-registro, RegraDeNegocio
public static readonly Erro ServicoPagamentoIndisponivel;  // servico-pagamento-indisponivel, Indisponivel (503)
public static readonly Erro Bloqueado;                     // cartao-bloqueado, RegraDeNegocio
public static readonly Erro RecusadaPelaBandeira;          // recusada-pela-bandeira, RegraDeNegocio
```

`Titulos` e `De(MotivoRecusa)` cobrem os sete motivos.

## IPagamentosCartoes.AutorizarAsync

Assinatura igual. Comportamento novo:

- recusa local `CartaoPendenteRegistro` antes de chamar a bandeira;
- consulta a bandeira com o cartão bloqueado e pode esperar até o orçamento do cliente HTTP
  (4,5 s por padrão; zero com o circuito aberto);
- `DecisaoBandeira.CodigoAutorizacao` vem da bandeira;
- na aprovação, grava também o evento `cartoes.compra-registrada` na unidade de trabalho de quem
  chama;
- nunca lança exceção por falha da bandeira: devolve `Recusada` com `ServicoPagamentoIndisponivel`.

## Consumidor afetado

Cobranças (`PagarCobranca`): sem mudança de código além de aceitar os motivos novos na recusa
gravada (check constraint, R9) e mapear o erro 503. O endpoint já traduz `Erro` em `ProblemDetails`.

## Shared Kernel

`TipoErro.Indisponivel` (novo) → 503 em `ResultadoHttp`, com `Retry-After` (R9).
`AssinaturaDeEventos.IntervalosNovaTentativaMs` (novo, opcional) (R7).
