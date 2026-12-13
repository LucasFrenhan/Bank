# Research: Área de notificações para PF e PJ (frontend)

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

Cada item registra a decisão, o motivo e as alternativas avaliadas. O visual segue o
[protótipo aprovado](../../docs/design/prototipo.md#notificações-spec-029).

## R1. Lugar do sino no layout

**Decisão**: o `Layout` ganha o sino em dois lugares, um por largura: no desktop (≥ 1024 px), no topo
do menu lateral, à direita da marca; no celular, numa barra superior nova (`header`), com a marca à
esquerda e o sino à direita. É o mesmo componente; só o painel muda de posição. A barra inferior
continua com 4 itens. `LayoutEtapas` (transferir, pagar cobrança, nova cobrança) não ganha o sino.

**Motivo**: o app não tem cabeçalho, e o protótipo aprovado define estes dois lugares. A barra
inferior já tem o limite de 4 itens (spec 015, FR-001).

**Alternativas**: cabeçalho no topo do conteúdo também no desktop (muda o layout de todas as telas,
rejeitado no protótipo); 5º item na barra inferior (fere o limite de 4).

## R2. Abrir a fatura exata (FR-019)

**Decisão**: a resposta da notificação ganha, só no recurso `fatura`, os campos `competencia`
(`AAAA-MM`) e `sequencia` (inteiro ≥ 1). Notificações os obtém na leitura, por uma consulta nova do
contrato público de Cartões, `LocalizarFaturasAsync`, uma chamada por página (só com os ids de fatura
da página) e uma na marcação como lida. Nada é gravado em Notificações; o frontend abre
`/cartao/faturas/{competencia}?sequencia={n}` (sem `?sequencia` quando for 1).

**Motivo**: vale para as notificações já gravadas sem migration nem leitura do schema de Cartões
(Princípio VIII): quem sabe a competência e a sequência de uma fatura é Cartões. A sequência não
existe nos eventos `cartoes.fatura-liberada` e `cartoes.lembrete-vencimento-gerado`, e a chamada
síncrona ao contrato público é a via prevista para leitura entre módulos. O custo é uma consulta por
chave primária, em lote, por página.

**Alternativas**:

- gravar competência e sequência na notificação a partir de eventos v2: exige nova versão dos dois
  eventos e um preenchimento das notificações antigas, que não pode ler o schema de Cartões;
- rota nova de Cartões que busca a fatura pelo id (`GET /faturas/id/{faturaId}`) e uma rota do
  frontend que redireciona: mais uma ida à API em cada clique, e a notificação continuaria sem
  informar a fatura exata, como pede a FR-019.

Se a fatura não for encontrada (não deve acontecer; a fatura não é apagada), os dois campos vêm
nulos e o frontend abre a lista de faturas.

## R3. Abrir a cobrança pelo id (FR-020)

**Decisão**: rota nova `/cobrancas/id/:cobrancaId`, para PF e PJ. Ela consulta
`GET /api/v1/cobrancas/{cobrancaId}` (já existe) e troca o endereço por `/c/{codigo}` com
`replace`, sem guardar a rota intermediária no histórico. 404 mostra o "Cobrança não encontrada" da
página de cobrança; outros erros, o `AvisoErro` com "Tentar de novo".

**Motivo**: a notificação continua sendo um link de verdade (abre em nova aba, funciona com
teclado e leitor de tela), e a página da cobrança continua com um endereço só (spec 015, R4). A
regra de quem vê a cobrança direcionada já está na API (spec 028).

**Alternativas**: buscar o código no clique e então navegar (o item deixa de ser um link simples e
atrasa a navegação); a API de notificações devolver o código da cobrança (mais uma dependência de
Notificações sobre Cobranças para um dado que já tem rota).

## R4. Estado da contagem

**Decisão**: um provedor `ProvedorNotificacoes`, montado em `App` acima das rotas, guarda a última
contagem e expõe `atualizarContagem()` e `abrir(notificacao)`. O `Sino` consulta ao montar e depois
usa `useAtualizacaoAutomatica`, que passa a aceitar o intervalo (padrão 5 s, das cobranças; 30 s no
sino). O hook já não consulta com a aba oculta e consulta ao voltar (FR-003, SC-004). Marcar uma ou
todas chama `atualizarContagem()` ao terminar (FR-004). Falha na contagem deixa o valor como
"desconhecido": o sino fica sem número e sem mensagem (FR-007). A contagem nunca renova a sessão:
com o token vencido, o 401 não dispara a renovação nem encerra a sessão, e o sino mantém o último número
até a próxima ação da pessoa renovar o token.

**Motivo**: o provedor acima das rotas mantém a contagem entre páginas, e a página `/notificacoes`
atualiza o sino sem acoplar componentes. O hook já resolve aba oculta e chamadas sobrepostas. A
consulta por temporizador não pode renovar: renovação conta como atividade e o app só renova sob
demanda, "nunca por temporizador" (spec 016, FR-016a); renovando, a sessão nunca terminaria por
inatividade com a aba aberta (encontrado pelo e2e de sessão com os prazos curtos do CI). O sino fica
parado entre o vencimento do token (5 min) e a próxima ação ou o fim da sessão.

**Alternativas**: `BroadcastChannel` entre abas (a spec aceita esperar a próxima consulta); estado
dentro do `Layout` (a página e o painel precisariam passar callbacks).

## R5. Abrir uma notificação (FR-014 a FR-018)

**Decisão**: cada notificação é um único `<Link>` para o destino. No clique, `abrir` dispara
`POST /notificacoes/{id}/lida` sem esperar a resposta (só nas não lidas), fecha o painel e deixa a
navegação seguir. Ao terminar, atualiza a contagem; falha ou 404 não fazem nada além disso (FR-015;
a lista se atualiza ao abrir de novo). Destinos:

| `recurso.tipo` | Destino |
| --- | --- |
| `transferencia` | `/transferencias/{id}` |
| `cobranca` | `/cobrancas/id/{id}` (R3) |
| `fatura` | `/cartao/faturas/{competencia}?sequencia={n}`; sem competência, `/cartao/faturas` (R2) |
| outro | sem destino: o item é um `<button>` que só marca como lida e atualiza o item |

O nome acessível de cada item é o texto visível: título, "Não lida" (oculto no painel, visível na
página), mensagem e data.

**Motivo**: a navegação não depende da API de notificações. Na SPA a requisição continua depois da
troca de rota. Cliques repetidos repetem uma operação idempotente.

**Alternativas**: esperar a marcação antes de navegar (atrasa o destino e o prende a uma falha que a
spec manda ignorar).

## R6. Painel (FR-025 a FR-028)

**Decisão**: padrão de divulgação (*disclosure*), não modal: o botão do sino tem `aria-expanded` e
`aria-controls`; o painel é uma `section` rotulada "Notificações recentes", com uma lista. Ao abrir,
o foco vai para o título do painel (`tabIndex=-1`), e Tab percorre as notificações e "Ver todas".
Fecha com Esc (no próprio painel), clique fora (`pointerdown` no documento), novo clique no sino,
"Ver todas" ou abertura de uma notificação; ao fechar sem navegar, o foco volta ao sino. Cada
abertura consulta `GET /notificacoes?pagina=1&tamanhoPagina=5`. No celular, o painel fica abaixo da
barra superior, na largura da tela, com altura máxima e rolagem própria.

**Motivo**: o conteúdo são links, não comandos; `role="menu"` exigiria setas e mudaria a leitura.
Um diálogo modal prenderia o foco sem necessidade.

**Alternativas**: `role="menu"`; diálogo modal no celular.

## R7. Anúncio da contagem (FR-005)

**Decisão**: o botão tem o nome "Notificações, N não lidas" (ou "nenhuma não lida"). O número
visível é decorativo (`aria-hidden`), com "99+" acima de 99. Uma região `role="status"`
(`aria-live="polite"`) recebe "N notificações não lidas", "1 notificação não lida" ou "Nenhuma
notificação não lida" só quando a contagem muda depois do primeiro valor da página, uma vez por
mudança (textos em [contracts/frontend.md](contracts/frontend.md#sino)).

**Motivo**: anunciar na carga de cada página seria repetitivo; mudar só o nome do botão não é
anunciado por leitores de tela.

## R8. Página `/notificacoes` (FR-008 a FR-013)

**Decisão**: reaproveita `ListaPaginada` (Anterior / Próxima no desktop, "Carregar mais" no celular,
20 por página) e `useFiltroPagina` com o filtro no endereço: `?situacao=nao-lidas&pagina=N`. Filtros
com o componente `Filtros`: "Todas" e "Não lidas". "Marcar todas como lidas" fica na linha dos
filtros no desktop e ao lado do título no celular. Aparece com contagem > 0 ou, com a contagem
desconhecida, quando a página mostra alguma não lida ([data-model](data-model.md#página-notificacoes)). Ao concluir, mostra
"N notificações marcadas como lidas." (`role="status"`), recarrega a lista e atualiza o sino.

**Motivo**: é o padrão de listas paginadas do sistema (FR-010). O protótipo mostra Anterior/Próxima
também no celular; vale o padrão do sistema, registrado em [contracts/frontend.md](contracts/frontend.md).

## R9. Data das notificações

**Decisão**: função nova `formatarTempoRelativo(iso, agora)` em `formatacao/data.ts`: "agora"
(< 1 min), "há N min", "há N h" (mesmo dia), "ontem", e depois `10 dez` (com o ano quando diferente
do atual). O texto vai num `<time dateTime>` com `title` em `formatarDataHora` (data completa).
O texto relativo é calculado a cada consulta, sem relógio próprio.

**Motivo**: segue o fuso e os formatos já usados (`formatarDataCurta`, `formatarDataHora`).

## R10. Cobrança direcionada para a PF (FR-021)

**Decisão**: `visao()` em `paginas/cobrancas/Cobranca.tsx` ganha um caso antes do pagamento: cobrança
`direcionada`, `Pendente`, com `destinatario.usuarioId` igual ao do usuário → componente
`CobrancaAguardandoAprovacao`: lojista, valor, descrição, enviada em e o aviso "A aprovação desta
cobrança ainda não está disponível por aqui", sem ação de pagar. Os outros casos não mudam
(direcionada paga ou cancelada cai nos casos que já existem). A página continua com o
`LayoutEtapas` da PF, como hoje.

**Motivo**: o protótipo mostra a tela com o menu, mas a página de cobrança da PF já usa o layout de
etapas, e a spec diz que essas páginas não ganham o sino; mudar a moldura afetaria o pagamento por
link. A aprovação fica para a #70.

## R11. Telemetria

**Decisão**: `padraoDaRota` troca `/cobrancas/id/{uuid}` por `/cobrancas/id/:id`. A instrumentação de
`fetch` do frontend passa a ignorar `GET /api/v1/notificacoes/nao-lidas/contagem`: o backend continua
rastreando a rota; o navegador não gera um span a cada 30 s por aba. Nenhuma métrica nova: as
operações já têm os sinais da spec 028; a consulta a Cartões entra no trace da requisição.

**Motivo**: identificador fora dos atributos de navegação (contrato de telemetria da spec 007) e
menos ruído sem perder a visão do servidor.

**Alternativas**: manter os spans da contagem no navegador (volume alto, pouco valor).

## R12. Tipos, mocks e testes

**Decisão**: `npm run api:tipos` regenera `src/api/schema.d.ts` com a API atual (inclui as rotas da
spec 028, `tipo` e `destinatario` da cobrança e o acréscimo de R2). `src/testes/handlers.ts` ganha
handlers das quatro rotas de notificações e da cobrança por id, com dados dos cinco tipos e de um
tipo desconhecido. e2e com Playwright + axe contra o Compose: a PF recebe uma transferência e a abre
pelo painel; a PJ recebe o pagamento de uma cobrança por link e o abre pelo painel; em ambos o sino
diminui. Fatura e cobrança direcionada ficam nos testes de componente e de integração (gerar uma
fatura fechada no e2e exige rodar a rotina diária).
