# Data Model: Navegação das faturas sempre pelo mesmo caminho

**Spec**: [spec.md](spec.md) · **Research**: [research.md](research.md)

Nada é gravado, e nenhuma tabela, migration, evento ou DTO da API muda. As entidades abaixo existem só no frontend e
são derivadas das respostas atuais da API.

## Fatura (existente, Cartões)

Vem de `FaturaResposta` (lista) ou `FaturaDetalhadaResposta` (detalhe). Esta spec usa estes campos:

| Campo | Uso |
|-------|-----|
| `competencia` (`AAAA-MM`) + `sequencia` (≥ 1) | Identidade da fatura: endereço do detalhe, parâmetro de destaque e comparação para não duplicar |
| `periodo` (`futura` \| `atual` \| `passada`) | Identifica a fatura atual (R1) e a seção da lista |
| `situacao`, `valorPago`/`valorAPagar`/`total`, `vencimento`, `fechamento` | Resumo no cartão e no destaque |

## Fatura atual (derivada)

```text
faturaAtual(itens) = item com periodo = 'atual' e maior sequencia, ou nenhum
```

- **Fonte**: `listarFaturas({ tamanhoPagina: 100 })`, lendo as páginas seguintes enquanto não achar e
  `paginaAtual × tamanhoPagina < totalItens` (R1).
- **Consumidores**: o bloco "Fatura atual" do cartão e o destaque padrão da lista, pelo mesmo hook
  `useFaturaAtual()`, o que garante a FR-003.
- **Sem fatura**: com `cartao-nao-encontrado` ou sem nenhum item, fica "nenhuma". O cartão mostra o bloco sem resumo e
  com o link, e a lista não tem destaque.

## Parâmetros da lista (query string de `/cartao/faturas`)

| Parâmetro | Formato | Regra |
|-----------|---------|-------|
| `pagina` | inteiro ≥ 1 | Já existe. Omitido na página 1 |
| `destaque` | `AAAA-MM`, mês 01 a 12 | Opcional. Inválido é ignorado |
| `sequencia` | inteiro ≥ 1 | Só com `destaque` e só quando > 1. Inválido vale 1 |

Trocar de página preserva `destaque` e `sequencia` (R7).

## Fatura em destaque (derivada)

```text
indicada válida → obterFatura(destaque, sequencia)
    200 → essa fatura
    404 fatura-nao-encontrada | 400 validacao → fatura atual
    outra falha → erro só na região do destaque
sem indicação | indicada inválida → fatura atual
nenhuma → sem destaque
```

- O item com a mesma `competencia` e `sequencia` sai da página exibida (FR-006).
- Se o destaque não for a atual, a atual continua na seção "Fatura atual", quando estiver na página (FR-008).

## Origem da lista (estado da navegação)

`location.state` ao abrir um item da lista:

```ts
{ lista: string } // por exemplo '/cartao/faturas?pagina=2&destaque=2026-10'
```

- Gravado por todo `Link` de item da lista, inclusive o destaque.
- Lido pela fatura para o "voltar" e o nível "Faturas" do caminho. Só vale se começar com `/cartao/faturas`; ausente
  ou inválido, o destino é `/cartao/faturas` (FR-012).

## Níveis do caminho

| Tela | Níveis |
|------|--------|
| Lista | `Cartão` (link para `/cartao`) › `Faturas` (atual) |
| Fatura | `Cartão` (link para `/cartao`) › `Faturas` (link para a origem da lista) › `tituloFatura(competencia, sequencia)` (atual) |

O último nível da fatura é montado a partir do endereço, então aparece também no carregamento e no erro (FR-014).
