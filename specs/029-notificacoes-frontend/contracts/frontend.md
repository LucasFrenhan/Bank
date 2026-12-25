# Contrato do Frontend — v1.5.0

**Feature**: [../spec.md](../spec.md) | **Base**: [specs/015 — frontend.md v1.4.0](../../015-frontend-cartao-credito/contracts/frontend.md) | **API consumida**: [bank-api.md](bank-api.md) e [spec 028 — bank-api.md](../../028-notificacoes-clientes/contracts/bank-api.md) | **Visual**: [protótipo](../../../docs/design/prototipo.md#notificações-spec-029)

Lista só o que muda em relação à v1.4.0.

## Rotas

| Rota | Perfil | Tela | Título |
| --- | --- | --- | --- |
| `/notificacoes?situacao=&pagina=` | todos | Histórico de notificações | Notificações |
| `/cobrancas/id/:cobrancaId` | todos | Sem tela própria: troca por `/c/:codigo` (`replace`) | Cobrança |

`situacao`: `nao-lidas`; ausente = todas. Em `/cobrancas/id/:cobrancaId`, enquanto consulta:
"Carregando a cobrança…"; 404: o "Cobrança não encontrada" de `/c/:codigo`; outro erro: `AvisoErro` com
"Tentar de novo".

## Layout

| Largura | Sino |
| --- | --- |
| desktop (≥ 1024 px) | topo do menu lateral, à direita da marca; o painel abre à direita, sobre o conteúdo |
| celular | barra superior nova (`header`, 64 px): marca à esquerda, sino à direita; o painel ocupa a largura, abaixo da barra |

A barra inferior não muda (4 itens). `LayoutEtapas` não tem sino. Nenhum item de menu fica ativo em
`/notificacoes`.

## Sino

| Elemento | Contrato |
| --- | --- |
| Botão | `aria-expanded`, `aria-controls` do painel; nome "Notificações, N não lidas" · "Notificações, 1 não lida" · "Notificações, nenhuma não lida" · "Notificações" (contagem desconhecida) |
| Número | sobre o sino, `aria-hidden`; 1 a 99 ou "99+"; ausente com 0 ou contagem desconhecida |
| Anúncio | `role="status"` educado: "N notificações não lidas" / "1 notificação não lida" / "Nenhuma notificação não lida", só quando a contagem muda depois do primeiro valor |
| Consulta | ao montar; a cada 30 s com a aba visível; ao voltar à aba; depois de marcar uma ou todas. Nunca renova a sessão: com o token vencido (401), mantém o último número (spec 016, FR-016a) |

## Painel

| Elemento | Contrato |
| --- | --- |
| Região | `section` "Notificações recentes", título "Notificações" e resumo "N não lidas" / "Tudo lido" |
| Itens | as 5 mais recentes (`pagina=1&tamanhoPagina=5`), consultadas a cada abertura |
| Rodapé | link "Ver todas" → `/notificacoes` |
| Foco | ao abrir, o título do painel; Tab percorre itens e "Ver todas"; ao fechar sem navegar, volta ao sino |
| Fechar | Esc, clique fora, clique no sino, "Ver todas", abrir uma notificação |
| Carregando | "Carregando notificações…" |
| Vazio | "Nenhuma notificação por aqui" · "Avisos de transferências, cobranças e faturas aparecem aqui." |
| Erro | "Não foi possível carregar as notificações" · "Tentar de novo" (só no painel) |

## Item de notificação (painel e página)

| Elemento | Contrato |
| --- | --- |
| Elemento | um único `<a>` para o destino; recurso desconhecido: `<button>` que só marca como lida |
| Conteúdo | ícone por recurso (decorativo), título, mensagem, `<time dateTime>` com o texto relativo e `title` com a data completa |
| Não lida | fundo `--cor-primaria-suave`, ponto azul e título em 600; texto "Não lida" (no painel, só para leitor de tela; na página, selo visível) |
| Abrir | não lida: `POST /notificacoes/{id}/lida` sem esperar; navega na hora; contagem atualizada ao terminar |

Destinos: `transferencia` → `/transferencias/{id}`; `cobranca` → `/cobrancas/id/{id}`; `fatura` →
`/cartao/faturas/{competencia}` (+ `?sequencia={n}` se n > 1), ou `/cartao/faturas` sem competência.

> **Substituído pela spec 031** para `fatura`: a notificação leva à lista com a fatura em destaque,
> `/cartao/faturas?destaque={competencia}` (+ `&sequencia={n}` se n > 1), ou `/cartao/faturas` sem competência. Veja
> [031-navegacao-faturas/contracts/frontend.md](../../031-navegacao-faturas/contracts/frontend.md), "Atalhos".
> Transferência e cobrança não mudaram.

Texto relativo: "agora" · "há N min" · "há N h" · "ontem" · "10 dez" · "10 dez 2025".

## Página `/notificacoes`

| Elemento | Contrato |
| --- | --- |
| Título | "Notificações" |
| Filtros | `Filtros` "Mostrar": "Todas", "Não lidas" (com o número entre parênteses quando > 0) |
| Marcar todas | "Marcar todas como lidas" (botão secundário); desktop: na linha dos filtros, à direita; celular: ao lado do título; só com não lidas |
| Confirmação | `role="status"`: "N notificações marcadas como lidas." / "1 notificação marcada como lida." |
| Lista | `ListaPaginada`, 20 por página; desktop Anterior/Próxima, celular "Carregar mais" |
| Carregando | "Carregando notificações…" |
| Vazio (todas) | "Ainda não há notificações" · "Quando você receber uma transferência, uma cobrança ou o aviso de uma fatura, ele aparece aqui. Guardamos os últimos 90 dias." |
| Vazio (não lidas) | "Nenhuma notificação não lida" · "Você já viu tudo o que chegou." · botão "Ver todas" |
| Erro | `AvisoErro` com "Tentar de novo" |

O protótipo mostra Anterior/Próxima no celular; vale o padrão de `ListaPaginada` (FR-010).

## Cobrança direcionada (PF destinatária, pendente)

Em `/c/:codigo`, no lugar do pagamento: título "Cobrança", selo "Pendente", "{lojista} cobra de você",
valor, lojista, descrição, enviada em e o aviso (`role="note"`): "A aprovação desta cobrança ainda não
está disponível por aqui" · "Esta cobrança foi enviada para você e será aprovada com o seu cartão de
crédito. Quando a aprovação chegar à interface, ela aparece nesta tela." Sem ação de pagar. Moldura:
`LayoutEtapas` da PF, como hoje.

## Telemetria

`padraoDaRota`: `/cobrancas/id/{uuid}` → `/cobrancas/id/:id`. A instrumentação de `fetch` ignora
`GET /api/v1/notificacoes/nao-lidas/contagem`. Título, mensagem e ids de notificação não entram em
atributos de telemetria.
