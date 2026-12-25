# Contrato do frontend: navegação das faturas

**Spec**: [spec.md](../spec.md) · **Data model**: [data-model.md](../data-model.md)

A API HTTP não muda: são usados `GET /api/v1/faturas` e `GET /api/v1/faturas/{competencia}`, como documentados nas
specs 014, 026 e 027. Este contrato cobre só as rotas, os parâmetros, os textos e a acessibilidade das telas.

## Rotas

| Rota | Muda? | Observação |
|------|-------|------------|
| `/cartao` | conteúdo | Um único link para as faturas, no bloco "Fatura atual" |
| `/cartao/faturas` | parâmetros novos | `?pagina=N&destaque=AAAA-MM&sequencia=N` (data-model) |
| `/cartao/faturas/:competencia` | topo | `?sequencia=N` como hoje; lê `location.state.lista` |

## Funções compartilhadas (`paginas/faturas/`)

| Função | Retorno |
|--------|---------|
| `enderecoFatura(f)` | Já existe: `/cartao/faturas/AAAA-MM[?sequencia=N]`. **Só a lista** a usa em links |
| `enderecoLista(f?)` | Nova: `/cartao/faturas[?destaque=AAAA-MM[&sequencia=N]]` |
| `faturaAtual(itens)` | Nova: a de `periodo = 'atual'` com maior sequência, ou `null` |
| `useFaturaAtual()` | Novo hook: consulta com a busca de R1 |

## Tela do cartão

- Bloco "Fatura atual" (`Quadro rotulo="Fatura atual"`):
  - com fatura: "Fatura de {mês}", selo da situação, valor, "Fecha em {dd/mmm} · Vence em {dd/mmm}";
  - carregando: "Carregando a fatura…";
  - erro: `AvisoErro` com "Tentar de novo";
  - sem fatura: nada além do título e do link.
- Em todos os estados, o bloco termina com o link **"Ver faturas"** → `/cartao/faturas`.
- O cabeçalho da tela não tem mais "Ver faturas", e "Abrir fatura" deixa de existir.

## Lista de faturas

Ordem no topo: link "Voltar ao cartão" → trilha → `h1` "Faturas" → destaque → seções.

- **Trilha**: `Cartão › Faturas`.
- **Destaque**:
  - região `section` com `aria-label="Fatura em destaque"`, sempre. Esse nome não se confunde com a seção "Fatura
    atual" da lista, que continua existindo quando o destaque é outra fatura. O título visível é um `h2`: "Fatura
    atual" quando o destaque é a atual, senão "Fatura em destaque";
  - a região é uma só nos estados carregando, erro e pronta, e só o conteúdo muda;
  - conteúdo: `Link` (o mesmo formato de linha da lista), com `tituloFatura`, o detalhe ("Vence em…", "Venceu em… · N
    dias de atraso", "Paga em…" etc.), `SeloSituacao` e valor;
  - diferença visual: borda e fundo de destaque, além do título da região e do texto do selo, para não depender só
    de cor (FR-007);
  - carregando: "Carregando a fatura em destaque…"; erro (exceto 404/400): `AvisoErro` com "Tentar de novo".
- **Seções**: "Próximas faturas", "Fatura atual" e "Faturas anteriores", como hoje, sem o item em destaque. Uma seção
  vazia não aparece.
- **Itens**: `<Link to={enderecoFatura(f)} state={{ lista: <endereço atual da lista> }}>`.
- **Paginação**: preserva `destaque` e `sequencia`.
- **Vazio**: "Nenhuma fatura ainda", sem destaque. Se a página só tiver a fatura em destaque, a lista mostra
  "Nenhuma outra fatura.".
- **Falha ao ler a atual** (sem destaque indicado): não há destaque, e o erro aparece só uma vez, na lista.

## Fatura

Ordem no topo: link "Voltar às faturas" → trilha → título e o resto como hoje.

- **Trilha**: `Cartão › Faturas › {tituloFatura}`. Por exemplo `Cartão › Faturas › Dezembro de 2026` ou
  `Cartão › Faturas › Maio de 2027 · 2ª fatura`.
- **Destino de "Voltar às faturas" e de "Faturas"**: `location.state.lista`, se começar com `/cartao/faturas`; senão,
  `/cartao/faturas`.
- **Carregando e erro**: mostram o link e a trilha (FR-014).

## Componente `Trilha` (`design/componentes/Trilha.tsx`)

```tsx
<Trilha niveis={[{ rotulo: 'Cartão', para: '/cartao' }, { rotulo: 'Faturas' }]} />
```

- Marcação: `<nav aria-label="Caminho"><ol>`, um `li` por nível. Os níveis com `para` são `Link`; o último é um `span`
  com `aria-current="page"`. O separador "›" fica em `aria-hidden="true"`.
- Os alvos de toque têm altura mínima de 44 px; o texto quebra linha sem rolagem horizontal de 320 a 1920 px.
- O foco é visível, com o mesmo estilo dos links do design.

## Atalhos

| Origem | Texto | Destino |
|--------|-------|---------|
| Início: aviso de fatura a pagar ou vencida | "Ver faturas" | `enderecoLista(faturaDoAviso)` |
| Notificação de fatura com competência | (o item da notificação) | `enderecoLista({ competencia, sequencia })` |
| Notificação de fatura sem competência | (o item da notificação) | `/cartao/faturas` |
| Comprovante da compra | "Ver faturas" | `/cartao/faturas` (sem mudança) |

A regra de destino `fatura` da spec 029 (`contracts/frontend.md`, "Destinos") é substituída por esta tabela.
Transferência e cobrança não mudam.

## Layout por tela

A largura de corte é a de `ListaPaginada.module.css` (`max-width: 479px`). As grades do cartão e da fatura seguem as
regras que já existem em `Cartao.module.css` e `Faturas.module.css`.

| Tela | Desktop (≥ 480 px) | Celular (< 480 px) |
|------|--------------------|--------------------|
| Cartão: bloco "Fatura atual" | Na grade, ao lado de "Pagar uma cobrança" quando a largura permite. "Ver faturas" fica no fim do bloco, alinhado à esquerda, com altura de 44 px | Uma coluna. O bloco vem depois de "Limite", com o link no fim, na largura do texto e não esticado |
| Lista: topo | "Voltar ao cartão", a trilha e o `h1` empilhados, nessa ordem, com o espaçamento de `.pagina` | Igual. A trilha quebra linha entre os níveis, nunca no meio de um rótulo |
| Lista: destaque | Quadro com borda e fundo de destaque. Dentro dele, o `h2` da região e uma linha no formato de `.linha` (título e detalhe à esquerda, selo e valor à direita) | O `h2` em cima. A linha quebra como as demais: título e detalhe numa linha, selo e valor na seguinte, com o valor à direita (`margin-left: auto`) |
| Lista: seções | Como hoje | Como hoje |
| Fatura: topo | "Voltar às faturas", a trilha e depois o cabeçalho (título e selo), empilhados | Igual. O último nível da trilha ("Maio de 2027 · 2ª fatura") quebra linha se precisar |

Em todas as telas, de 320 a 1920 px: sem rolagem horizontal, alvos de toque de pelo menos 44 × 44 px (os links dentro
de `p` ficam de fora, como no `telasCartao.spec.ts`) e o foco sempre visível.
