# Implementation Plan: Navegação das faturas sempre pelo mesmo caminho

**Branch**: `031-navegacao-faturas` | **Date**: 2026-12-25 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/031-navegacao-faturas/spec.md` (issue #73)

## Summary

Só frontend: nenhuma rota da API, regra, migration, evento ou rotina muda.

1. **Fatura atual correta e única** (R1): `faturaAtual(itens)` escolhe `periodo = 'atual'` com a maior sequência.
   `useFaturaAtual()` serve ao cartão e à lista, e corrige o bloco que mostrava a futura mais distante.
2. **Cartão** (R6): o bloco "Fatura atual" mantém o resumo e passa a ter o único link "Ver faturas", em todos os
   estados. "Abrir fatura" e o link do cabeçalho saem.
3. **Lista com destaque** (R2, R3, R7): `?destaque=AAAA-MM[&sequencia=N]` indica a fatura, lida por `obterFatura`
   para aparecer no topo em qualquer página, sem repetir na lista. Sem indicação válida, o destaque é a atual.
4. **Atalhos** (R6): o aviso do início ("Ver faturas") e a notificação de fatura levam à lista com o destaque, pela
   função nova `enderecoLista`. Isso substitui a regra da spec 029 para faturas.
5. **Voltar e trilha** (R4, R5): os itens da lista levam a origem em `location.state.lista`. A fatura volta para a
   mesma página e o mesmo destaque. O componente novo `Trilha` mostra "Cartão › Faturas › mês" na lista e na fatura,
   inclusive no carregamento e no erro.
6. **Testes, capturas e documentação** (R9, R10).

## Technical Context

**Language/Version**: TypeScript 5.9.3, React 19.3.1, react-router 8.5.1, Node 26

**Primary Dependencies**: as existentes; **nenhuma nova** (R5)

**Storage**: N/A (nada é gravado; só `location.state` do histórico do navegador)

**Testing**: Vitest 5.1, Testing Library e MSW; Playwright com axe (`@axe-core/playwright`)

**Target Platform**: navegadores do projeto, desktop e celular (larguras de 320 a 1920 px)

**Project Type**: aplicação web. Esta spec altera só `src/frontend/`

**Performance Goals**: a lista faz 2 chamadas em paralelo (a página e a fatura atual). Com destaque pedido pelo
endereço, faz 3: também o detalhe. A atual continua necessária nesse caso, como reserva no 404 e para decidir o título
da região (R3). A fatura atual custa 1 chamada no caso comum (R1)

**Constraints**:

- O contrato HTTP não muda (Princípio V);
- os endereços das telas continuam os mesmos (FR-004);
- sem rolagem horizontal e com alvos de toque de 44 px (FR-015);
- os prazos do e2e no CI (`JWT_EXPIRACAO_SEGUNDOS=10`, `SESSAO_INATIVIDADE_SEGUNDOS=25`) continuam valendo.

**Scale/Scope**: 3 telas alteradas (cartão, lista e fatura), 2 atalhos (aviso do início e notificação), 1 componente
novo (`Trilha`)

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Avaliação | Situação |
|-----------|-----------|----------|
| I. Specification-First | Spec vinculada à #73, clarificada em 2026-12-16; plano antes do código; a spec 029 recebe a nota da regra substituída no mesmo PR (FR-017) | ✅ |
| II. Isolamento da Aplicação | Backend não muda | ✅ N/A |
| III. ProblemDetails | Nenhum erro novo. A lista trata `fatura-nao-encontrada` e `validacao` pelo `type`, já traduzido em `api/erros.ts`, e não pelo texto | ✅ |
| IV. Integridade Financeira | Nenhuma movimentação. Pagamento e adiantamento continuam na tela da fatura, sem mudança (FR-016) | ✅ N/A |
| V. Contratos | API usada como está (R1 rejeita o filtro novo). Contrato de telas em `contracts/frontend.md` | ✅ |
| VI. Observabilidade | Sem caso de uso novo no backend. As chamadas do frontend já geram spans de `fetch` pela telemetria existente; nenhuma métrica nova se justifica para navegação | ✅ |
| VII. Qualidade Verificável | Vitest para funções, hook, componente e telas; Playwright para todos os pontos de entrada, teclado, larguras e axe (R9, SC-006) | ✅ |
| VIII. Módulos | Nenhum módulo, contrato entre módulos, schema ou exceção de arquitetura. **Impacto em `docs/arquitetura.md`: nenhum.** Não mudam containers, módulos, contratos entre módulos, rotas HTTP da API, eventos, filas nem rotinas; as rotas do frontend continuam as mesmas, só com parâmetros de query novos. Por isso o `tasks.md` não terá tarefa de diagrama, só a confirmação na descrição do PR | ✅ |
| Restrições: frontend responsivo | Desktop e celular especificados em `contracts/frontend.md` e validados em `telasFaturas.spec.ts` | ✅ |
| Restrições: dependências | Nenhuma nova | ✅ |

**Resultado**: passa, sem violações. **Reavaliação pós-design**: passa. Os artefatos da Fase 1 não acrescentam
dependência, rota da API nem dado gravado.

## Project Structure

### Documentation (this feature)

```text
specs/031-navegacao-faturas/
├── spec.md
├── plan.md              # este arquivo
├── research.md          # Fase 0: R1 a R10
├── data-model.md        # Fase 1: entidades derivadas no frontend
├── quickstart.md        # Fase 1: roteiro de validação
├── contracts/
│   └── frontend.md      # Fase 1: rotas, parâmetros, textos, Trilha e atalhos
├── checklists/
│   └── requirements.md
└── tasks.md             # Fase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
src/frontend/
├── src/
│   ├── design/componentes/
│   │   ├── Trilha.tsx                 # novo (R5)
│   │   └── Trilha.module.css          # novo
│   ├── paginas/
│   │   ├── cartao/
│   │   │   ├── Cartao.tsx             # bloco com o único link; useFaturaAtual (R1, R6)
│   │   │   └── Cartao.test.tsx
│   │   ├── faturas/
│   │   │   ├── Faturas.tsx            # destaque, trilha, paginação com destaque, state nos itens (R2, R3, R4, R7)
│   │   │   ├── Faturas.module.css     # estilo do destaque
│   │   │   ├── Faturas.test.tsx
│   │   │   ├── faturaAtual.ts         # novo: faturaAtual, useFaturaAtual, enderecoLista, leitura dos parâmetros
│   │   │   ├── faturaAtual.test.ts    # novo
│   │   │   ├── Fatura.tsx             # trilha, voltar pela origem (R4, R5)
│   │   │   ├── Fatura.test.tsx        # novo: recebe o bloco "Detalhe da fatura" de Faturas.test.tsx
│   │   │   └── AvisoFatura.tsx        # "Ver faturas" → enderecoLista (R6)
│   │   └── Inicio.test.tsx
│   └── notificacoes/
│       ├── destino.ts                 # fatura → enderecoLista (R6)
│       └── destino.test.ts
└── e2e/
    ├── faturas.spec.ts                # caminho, voltar, página 2, aviso
    ├── notificacoes.spec.ts           # destino da notificação de fatura
    ├── parcelamento.spec.ts           # mesma atual com futuras
    ├── teclado.spec.ts                # caminho pelo teclado
    └── telasFaturas.spec.ts           # novo: larguras, axe e capturas

docs/
├── design/telas/*-{11,14,15,16}-*.png # regeneradas; *-29-faturas-destaque.png nova
├── design/prototipo.md                # nota da spec 031
└── desenvolvimento.md                 # seção "Navegação das faturas (spec 031)"

specs/029-notificacoes-frontend/contracts/frontend.md  # destino de fatura substituído
```

**Structure Decision**: só o frontend (`src/frontend/`) e a documentação mudam, no padrão das specs 015 e 029.
`faturaAtual.ts` fica junto das telas de faturas, como `enderecoFatura`, porque é regra de apresentação usada por
cartão, lista, início e notificações. `Trilha` vai para `design/componentes/` porque é genérica, embora esta spec só a
use em faturas (outras áreas estão fora do escopo).

## Complexity Tracking

Sem violações a justificar.
