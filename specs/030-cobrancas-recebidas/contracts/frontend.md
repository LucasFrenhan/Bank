# Contrato do Frontend: v1.6.0

**Feature**: [../spec.md](../spec.md) | **Base**: [v1.5.0](../../029-notificacoes-frontend/contracts/frontend.md) |
**API**: [bank-api.md](bank-api.md)

Lista só o que muda em relação à v1.5.0.

## Rotas e navegação

| Rota | Perfil | Tela | Título |
| --- | --- | --- | --- |
| `/cobrancas/recebidas?situacao=&pagina=` | PF | Cobranças recebidas | Cobranças recebidas |

`situacao`: `pendentes`, `pagas`, `recusadas`, `canceladas`, `expiradas`; ausente = todas. PJ vê o aviso de área de
Pessoa Física (`SomentePerfil`): "As cobranças recebidas são para contas Pessoa Física."

Menu da PF: "Cobranças" depois de "Cartão", só no desktop, ativo em `/cobrancas/recebidas`, com o ícone de recibo das
notificações (o do menu da PJ é quase igual ao do cartão). A barra do celular continua com Início, Extrato, Cartão e
Perfil.

## Início da PF: bloco "Cobranças"

Região "Cobranças", depois dos avisos e antes do saldo, sempre visível, com o link "Ver cobranças" →
`/cobrancas/recebidas`.

| Estado | Texto |
| --- | --- |
| carregando | Consultando as cobranças… |
| pendentes | "1 cobrança aguardando a sua resposta" / "N cobranças aguardando a sua resposta" |
| nenhuma | Nenhuma cobrança pendente |
| erro | Não foi possível consultar as pendentes. |

Com pendentes, o link leva a `?situacao=pendentes`.

## Lista de recebidas

`ListaPaginada`, 20 por página. Linha: lojista, descrição, situação, valor e prazo, que é "vale até 22 dez" se pendente
e "expirou em 22 dez" se expirada. Vazio (todas): "Nenhuma cobrança recebida" · "Quando uma loja enviar uma cobrança
para você, ela aparece aqui." Vazio com filtro: "Nenhuma cobrança nesta situação".

## `/c/:codigo` para a destinatária

"Voltar às cobranças" leva à lista com o filtro de onde a pessoa veio; sem origem, à lista inteira. A cobrança por
link continua com "Voltar ao cartão".

### Pendente

| Elemento | Contrato |
| --- | --- |
| Título | `h1` "Cobrança", selo "Pendente", "{lojista} cobra de você" |
| Dados | valor, lojista e CNPJ, descrição, enviada em, "Vale até 22 dez 2026" |
| Cartão | "{bandeira} final {4 dígitos}" |
| Parcelas | seleção com os mesmos rótulos do pagamento por link |
| Aprovar | botão principal "Aprovar {valor}"; enquanto envia, "Recusar" fica desabilitado |
| Recusar | botão secundário "Recusar cobrança" → confirmação "Recusar esta cobrança?" · "A loja será avisada e não dá para desfazer." · "Recusar" / "Voltar" |

| Situação | Tela |
| --- | --- |
| sem cartão | aviso "Você precisa de um cartão ativo para aprovar" · "Peça o seu para aprovar esta cobrança.", link "Ir para o cartão" → `/cartao`; sem "Aprovar", com "Recusar" |
| cartão pendente de registro | aviso "O seu cartão ainda está sendo registrado"; sem "Aprovar", com "Recusar" |
| falha ao consultar o cartão | `AvisoErro` com "Tentar de novo"; "Recusar" disponível |
| 422 da bandeira, `sem-cartao-credito` ou `cartao-vencido` | motivo no aviso; pode tentar de novo ou recusar |
| 503 | aviso com "Tentar de novo", mesma chave de idempotência |
| 409 `cobranca-nao-pendente` | recarrega e mostra a situação atual |

### Encerrada

Paga: o comprovante, como hoje. As outras: selo, dados e uma linha, sem ações e com o foco no título depois da recusa.

| Situação | Texto |
| --- | --- |
| Recusada | Você recusou esta cobrança em {data e hora}. |
| Expirada | O prazo para responder terminou em {dia}. |
| Cancelada | A loja cancelou esta cobrança em {data e hora}. |

## PJ: nova cobrança

Grupo "Como você quer cobrar?", com "Gerar um link" (marcado) e "Enviar para uma pessoa". A segunda opção mostra:

| Campo | Contrato |
| --- | --- |
| CPF de quem vai pagar | máscara de CPF; erros locais ("Informe o CPF de quem vai pagar", "Confira o CPF") e da API (`destinatarioDocumento`) no campo |
| Prazo (dias) | número inteiro, inicial 7, de 1 a 30; dica "Vale até 22 dez 2026" ou, se inválido, "De 1 a 30 dias."; erros ("Informe um prazo de 1 a 30 dias" e `prazoDias`) no campo |

Trocar de opção preserva valor e descrição. Com "Gerar um link", CPF e prazo não são enviados.

## PJ: lista e detalhe

- Filtros: ganham "Recusadas" e "Expiradas".
- Linha da direcionada: "para {nome}" e o prazo: "vale até {dia}" se pendente, "expirou em {dia}" se expirada.
- Detalhe da direcionada: "Enviada para" (nome e CPF, que a API já devolve mascarado), "Vale até" e, se houver,
  "Recusada em". Sem cartão "Link de pagamento".
- Confirmação do cancelamento da direcionada: "A pessoa será avisada e não dá para desfazer."
- 409 ao cancelar: "Esta cobrança foi recusada" ou "Esta cobrança expirou", com a situação atualizada.

## Layout por tela

Desktop: 1024 px ou mais, como no resto do sistema. Entre 320 e 1023 px vale a coluna "Celular", salvo onde o
componente já muda antes: os filtros ficam numa linha a partir de 560 px. Nenhum visual novo: cartões, botões, filtros
e listas do design system. A escolha do modo usa `GrupoOpcoes`, extraído da escolha de bandeira de "Solicitar cartão".

| Tela | Desktop | Celular |
| --- | --- | --- |
| Início, bloco "Cobranças" | faixa na largura do conteúdo, acima do saldo: título e quantidade à esquerda, link à direita | mesma posição; link abaixo da quantidade |
| Lista de recebidas | menu lateral; filtros numa linha; cada item numa linha, com lojista, descrição e prazo à esquerda, selo no meio e valor à direita; Anterior/Próxima | barras superior e inferior; filtros em duas colunas; selo e valor quebram para baixo do texto; "Carregar mais" |
| Cobrança da PF, pendente | `LayoutEtapas`, uma coluna central: dados, cartão com as parcelas e as ações; "Aprovar" na largura toda e "Recusar" abaixo | a mesma ordem, na largura da tela |
| Confirmação da recusa | no lugar do botão "Recusar cobrança", com os dois botões lado a lado | no mesmo lugar, com os botões empilhados |
| Cobrança da PF, encerrada | `LayoutEtapas`, uma coluna central: título com o selo, texto da situação e dados | a mesma ordem, na largura da tela |
| Nova cobrança (PJ) | `LayoutEtapas`, uma coluna central: escolha do modo com as opções lado a lado; CPF e prazo lado a lado; valor; descrição | opções, CPF e prazo empilhados |
| Lista da PJ | como hoje, com 6 filtros numa linha; "para {nome}" e o prazo sob a descrição | filtros em duas colunas |
| Detalhe da direcionada (PJ) | como hoje, sem o cartão do link: "Detalhes" ocupa a coluna, até 640 px | uma coluna |

## Situações e erros

Selos novos: `Recusada` (tom de erro) e `Expirada` (neutro).

| `type` | Mensagem |
| --- | --- |
| `cobranca-nao-pendente` | "Esta cobrança não está mais disponível" · "Ela já foi paga, recusada, cancelada ou expirou." |
| `sem-cartao-credito` | "Você não tem cartão de crédito" · link para `/cartao` |
| `cartao-vencido` | "O seu cartão está vencido" · "A compra não foi feita." |

## Acessibilidade e larguras

WCAG 2.2 AA, só teclado, de 320 a 1920 px sem rolagem horizontal. A confirmação da recusa usa `Confirmacao`
(foco e Esc), e a mudança de situação é anunciada em `role="status"`.
