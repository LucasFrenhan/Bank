# Data Model: Módulo Cartões

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md) · **Research**: R3, R7, R12, R15, R16

As regras de cartão, fatura, autorização, compra e lançamento **não mudam**. Este documento registra
o que muda de lugar, de tipo ou de restrição. As regras de negócio continuam descritas em
`specs/014-cartao-credito-cobrancas/data-model.md`.

## Entidades do módulo (internas, `Bank.Modulos.Cartoes.Domain`)

| Entidade | Tabela (depois da migração) | Muda |
| --- | --- | --- |
| `Bandeira` | `cartoes.bandeiras` | só o lugar; `HasData` de Visa (001) e Mastercard (002) no módulo |
| `Cartao` | `cartoes.cartoes` | só o lugar |
| `AutorizacaoCartao` | `cartoes.autorizacoes_cartao` | `CobrancaId` vira `ReferenciaCobranca`; `Aprovar` e `Recusar` recebem referência e valor em vez da `Cobranca`; `Motivo` usa o `MotivoRecusa` do contrato |
| `CompraCartao` | `cartoes.compras_cartao` | `CobrancaId` vira `ReferenciaCobranca`; `De` recebe referência, valor e descrição em vez da `Cobranca` |
| `Fatura` | `cartoes.faturas` | só o lugar |
| `LancamentoFatura` | `cartoes.lancamentos_fatura` | só o lugar |

Value objects e regras que vão junto: `CompetenciaFatura`, `JurosAtraso`, `NumeroCartao`,
`ValidadeCartao`, `Cvv`, `CodigoAutorizacao`, `AutorizadorBandeira`, `ErrosCartao` (sem os três erros
de recusa) e `ErrosFatura`.

Colunas, tipos, conversões (inclusive enums gravados como texto), índices e checks são os de hoje.
`cobranca_id` continua `uuid`, com os índices `ux_autorizacoes_cartao_cobranca_aprovada` e
`ux_compras_cartao_cobranca_id`.

## Restrições

**Saem** (FR-022), em migrations do núcleo antigo:

| FK | De → para | Migration |
| --- | --- | --- |
| `fk_autorizacoes_cartao_cobrancas_cobranca_id` | `autorizacoes_cartao.cobranca_id` → `public.cobrancas.id` | `RemoverFksDeCartoesParaCobrancas` |
| `fk_compras_cartao_cobrancas_cobranca_id` | `compras_cartao.cobranca_id` → `public.cobrancas.id` | `RemoverFksDeCartoesParaCobrancas` |
| `fk_cobrancas_bandeiras_codigo_bandeira` | `public.cobrancas.codigo_bandeira` → `bandeiras.codigo` | `RemoverCartoesDoNucleo` |

Os nomes exatos vêm do snapshot do `BankDbContext` e são conferidos ao gerar a migration.

**Ficam** (internas a `cartoes`): cartões → bandeiras, autorizações → cartões e bandeiras, compras →
cartões, autorizações e faturas, faturas → cartões, lançamentos → faturas e compras.

**Índices que reconhecem duplicidade** (traduzidos pelo dono):

| Índice | Traduzido por | Em |
| --- | --- | --- |
| `ux_autorizacoes_cartao_chave` | `RestricoesCartoes.EhPagamentoDuplicado` (contrato) e `UnidadeDeCartoes` | chave duplicada |
| `ux_faturas_chave` | `UnidadeDeCartoes` | chave duplicada |
| `ux_cartoes_usuario_id` | `UnidadeDeCartoes` | cartão do usuário duplicado |
| `ux_cartoes_impressao_digital` | `UnidadeDeCartoes` | número de cartão duplicado |

## Imutabilidade

| Trigger | Tabela | Função depois da migração |
| --- | --- | --- |
| `tg_autorizacoes_cartao_imutavel` | `cartoes.autorizacoes_cartao` | `cartoes.impedir_alteracao_de_registro_de_cartao()` |
| `tg_compras_cartao_imutavel` | `cartoes.compras_cartao` | idem |
| `tg_lancamentos_fatura_imutavel` | `cartoes.lancamentos_fatura` | idem |

A mensagem e o código de erro da função nova são os da função de `public` (`Registro imutável: % em %
não é permitido.`, `restrict_violation`). `public.impedir_alteracao_de_registro_imutavel()` fica sem
trigger (R16).

## Núcleo antigo (Cobranças)

| Tipo | Muda |
| --- | --- |
| `Cobranca` | `UltimaRecusaMotivo` usa `MotivoRecusa` do contrato (mesma coluna e mesmos textos); `RegistrarRecusa(MotivoRecusa, DateTimeOffset)`; `MarcarPaga(UsuarioId, DecisaoBandeira)`; sem FK para bandeiras |
| `PagamentoCobranca` | `Executar(cobranca, pagador, decisao, lojistaNome)`: marca paga, cria recebível e evento; não toca limite, autorização nem compra |
| `ExecucaoPagamento` | só `Recebivel` e `CobrancaPaga` |
| `PagamentoAprovado` | montado a partir de `PagamentoAprovadoCartao` (`CobrancaId.De(referencia.Valor)`) |
| `PagamentoDaCobranca` (detalhe) | `BandeiraResposta` do contrato no lugar de `Bandeira` |
| `ResultadoGravacao` | perde `CartaoDoUsuarioDuplicado` e `NumeroDeCartaoDuplicado` (vão para o módulo) |

`Recebivel` e `CobrancaPaga` não mudam.

## Processamento diário

| Resumo | Campos |
| --- | --- |
| `ResumoProcessamentoCartoes` (módulo) | `ComprasLancadas`, `FaturasLiberadas`, `Falhas` |
| `ResumoProcessamento` (núcleo antigo) | `RecebiveisLiquidados`, `Falhas` |

Seleção, bloqueio e transação por item são os de hoje: cartões a processar por
`ListarCartoesAProcessarAsync(hoje)` e recebíveis por `ListarDevidosAsync(hoje)`.

## Banco depois da migração

| Schema | Tabelas de interesse | Histórico de migrations |
| --- | --- | --- |
| `public` | `cobrancas`, `recebiveis`, `notificacoes_auditoria`, `outbox_eventos`, `eventos_processados` | `public.__EFMigrationsHistory` (+ `RemoverFksDeCartoesParaCobrancas`, `RemoverCartoesDoNucleo`) |
| `cartoes` | `bandeiras`, `cartoes`, `autorizacoes_cartao`, `compras_cartao`, `faturas`, `lancamentos_fatura` | `cartoes.__EFMigrationsHistory` (`LinhaDeBase`, `MoverParaSchemaCartoes`) |
| `identidade`, `contas`, `transferencias` | sem mudança | sem mudança |

Nenhuma FK, join ou SQL de produção atravessa `cartoes`.
