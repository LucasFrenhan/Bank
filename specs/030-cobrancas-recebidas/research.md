# Research: Cobranças recebidas pela PF

**Feature**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Date**: 2026-12-15

Decisões tomadas sobre o código atual (specs 014, 022 e 025 a 029). Nenhuma dúvida ficou em aberto.

## R1. O prazo é um dia, não um instante

**Decisão**: a cobrança direcionada guarda `valida_ate` (`date`), o último dia em que vale, no calendário de
Brasília. Na emissão, `valida_ate = hoje em Brasília + prazo`. Ela está vencida quando
`valida_ate < hoje em Brasília`.

**Motivo**: a regra da spec é por dia (FR-002). `CalendarioBrasilia.Hoje` já dá o dia certo, inclusive se o
horário de verão voltar, e o Shared Kernel não muda. É o mesmo formato do vencimento da fatura.

**Alternativas**: `expira_em` (`timestamptz`) exigiria converter um dia futuro em instante, com um método novo no
kernel, e reconverter para mostrar o dia. Guardar o prazo em dias obrigaria a recalcular em toda consulta.

## R2. Situação efetiva na leitura, situação gravada pela rotina

**Decisão**: a situação que o sistema mostra e usa é a efetiva: uma pendente vencida é `Expirada`, mesmo antes da
rotina.

- No Domain, `Cobranca.StatusEm(DateOnly hoje)` é a única definição da regra.
- Em `CobrancaConsultas`, a projeção usa essa regra e os filtros a traduzem: `Pendente` exclui as vencidas, e
  `Expirada` inclui as gravadas e as pendentes vencidas.
- Aprovar, recusar e cancelar conferem a situação efetiva com a cobrança bloqueada. Eles não gravam a expiração:
  só a rotina grava e publica o evento.

**Motivo**: cumpre FR-003 e SC-003 com a rotina parada e mantém um único ponto que publica `cobranca.expirada`.

**Alternativas**: depender só da rotina deixaria aprovar uma cobrança vencida se o Worker parasse. Gravar a
expiração em qualquer leitura colocaria escrita em `GET`.

## R3. O momento que vale na aprovação é o do pedido

**Decisão**: `AprovarCobranca` e `RecusarCobranca` leem o relógio no início do caso de uso, antes de esperar o
bloqueio e a bandeira. `PassosPagamentoCobranca` leva esse dia para a execução comum, que troca
`Status != Pendente` pela situação efetiva naquele dia.

**Motivo**: a spec define que vale o momento em que a PF confirmou. A chamada à bandeira pode levar 4,5 s.

**Consequência**: se a rotina expirar a cobrança antes de a aprovação obter o bloqueio, a aprovação perde, e nada
foi pedido à bandeira. A spec registra essa exceção nos casos de borda. O reenvio de uma aprovação já feita continua devolvendo o comprovante, mesmo com o prazo
encerrado, porque a chave é conferida antes da situação.

## R4. Concorrência: o bloqueio da cobrança decide

**Decisão**: aprovar, recusar, cancelar e expirar usam `BloquearCobranca.sql` (`FOR UPDATE`) antes de conferir a
situação. Ordem dos bloqueios inalterada: cobrança → cartão.

**Motivo**: é o mecanismo que já protege pagar e cancelar. A bandeira só é chamada com a cobrança bloqueada e
pendente, então quem perde não deixa compra nem limite comprometido (FR-008, SC-004).

**Cuidado**: a consulta devolve todas as colunas mapeadas; as três colunas novas entram nela.

## R5. Recusa: `POST /cobrancas/{id}/recusar`, sem corpo e sem chave de idempotência

**Decisão**: permissão `PagarCobrancaCartao`, que só a PF tem. Assim, a PJ, inclusive a lojista, recebe 403. Para
outra PF e para a cobrança por link, 404, como em `/aprovar`. Fora de pendente, 409 `cobranca-nao-pendente`.

**Motivo**: a recusa não movimenta dinheiro, e a transição única já impede efeito duplicado. Se a resposta se
perder, o reenvio recebe 409, a tela recarrega e mostra "Recusada".

**Alternativas**: exigir `Idempotency-Key` guardaria uma chave sem ganho. Devolver 200 na repetição esconderia a
diferença entre "recusei agora" e "já estava recusada".

## R6. Lista de recebidas: rota própria, mesma resposta

**Decisão**: `GET /cobrancas/recebidas`, com `status`, `pagina` e `tamanhoPagina`, devolvendo
`PaginaCobrancasResposta`. A quantidade de pendentes do Início vem dela: `status=Pendente&tamanhoPagina=1` e
`totalItens`.

**Motivo**: mesmo formato de `/minhas`. O índice `ix_cobrancas_destinatario` foi criado na spec 028 para esta
lista. Uma rota só de contagem duplicaria a regra da situação efetiva.

**Alternativas**: ampliar `/minhas` para a PF misturaria duas permissões e dois significados.

## R7. Três eventos e três consumidores

**Decisão**: `cobranca.recusada`, `cobranca.expirada` e `cobranca.cancelada`, v1, pelo outbox, na transação da
mudança de situação. Cada um tem fila própria em Notificações. O cancelamento publica para toda cobrança; sem
destinatária, o consumidor só registra o evento, como em `cobranca.emitida`.

Os três payloads têm a mesma forma, então um leitor comum valida os três (`LeitorEventoCobranca`, no molde de
`LeitorEventoFatura`).

**Motivo**: a assinatura de eventos tem uma routing key por fila. Com filas separadas, a falha de um tipo não segura
os outros. O evento leva o nome da contraparte para Notificações não consultar Cobranças.

**Alternativas**: um único `cobranca.encerrada` com o motivo economizaria filas, mas o nome não diria o fato
(Princípio V), e a issue cita `cobranca.recusada`.

## R8. Rotina de expiração separada da de recebíveis

**Decisão**: `ExpirarCobrancas` (Application) e `ExpiracaoCobrancasHospedada`, que herda de
`RotinaDiariaHospedada`: roda na partida, à 00:00 de Brasília e a cada 60 s. Seleciona as pendentes vencidas e
processa cada uma na própria transação, com bloqueio. Uma falha é registrada e tentada de novo na rodada seguinte.

**Motivo**: a rotina de recebíveis só trabalha em dia útil, e a expiração acontece todo dia. Com 60 s de
intervalo, SC-002 (15 minutos) tem folga. Selecionar por estado e conferir de novo com o bloqueio torna a rotina
segura para repetir, atrasar ou rodar em mais de uma instância (FR-004).

**Alternativas**: filas com TTL no RabbitMQ perderiam o prazo junto com o broker e dificultariam FR-005.

## R9. Cobranças direcionadas que já existem

**Decisão**: a migration preenche `valida_ate` com hoje + 7 dias (Brasília) só nas direcionadas pendentes, por
arquivo em `Sql/Procedures/`, como nas migrations de Cartões. As já encerradas ficam sem prazo, e as telas omitem a
linha.

**Motivo**: FR-005. Inventar um prazo para uma cobrança paga ou cancelada mostraria um dado que nunca existiu.

## R10. Prazo no contrato de emissão

**Decisão**: campo opcional `prazoDias`, inteiro de 1 a 30. Ausente na direcionada, 7. Presente na cobrança por link,
erro 400 no campo `prazoDias`. Os erros somam-se aos dos outros campos. A resposta ganha `validaAte` e `recusadaEm`.

A data da expiração é o próprio `validaAte`. `expirada_em` é só o registro de quando a rotina processou: exibi-lo
mostraria uma data diferente conforme o atraso do Worker.

## R11. `cobranca-nao-pendente` continua com o mesmo `type`

**Decisão**: o código 409 não muda. Título e detalhe deixam de dizer "paga ou cancelada" e passam a "Esta cobrança
não está mais pendente."

**Motivo**: consumidores dependem de `type`, nunca do texto (Princípio III). Um código por situação obrigaria o
cliente a tratar quatro erros com a mesma reação: recarregar.

## R12. Tela da PF: aprovação sem digitar o cartão

**Decisão**: `AprovarCobranca.tsx` substitui `CobrancaAguardandoAprovacao.tsx` em `/c/:codigo`. Mostra o cartão de
`GET /cartoes/meu`, as parcelas de `GET /cartoes/meu/opcoes-parcelamento` (com `rotuloOpcao`, que já existe) e envia
por `useOperacao`, que cuida da chave e do clique duplo.

- **Sem cartão ou pendente de registro**: aviso no lugar de "Aprovar"; "Recusar" continua.
- **Cartão vencido**: quem decide é a API, na confirmação (422 `cartao-vencido`). Calcular a validade no navegador
  duplicaria a regra.
- **409**: recarrega e mostra a situação atual.

## R13. Navegação

**Decisão**: a lista fica em `/cobrancas/recebidas`. `/cobrancas` continua sendo a da PJ. No menu da PF entra
"Cobranças", com `somenteDesktop` (como "Transferir"); no celular, o acesso é pelo bloco do Início.

Para o filtro sobreviver à volta (FR-015), a lista passa a própria query no `state` do link, e o "Voltar às
cobranças" da tela da cobrança a usa. Quem chega pela notificação volta para a lista sem filtro.

**Alternativas**: usar `/cobrancas` para os dois perfis misturaria duas telas diferentes numa rota.

## R14. Bloco "Cobranças" no Início

**Decisão**: componente próprio, com consulta própria. Carregando ou com erro, o título e o link continuam
visíveis; só o texto da quantidade muda. Não há atualização periódica: o sino já avisa de cobrança nova.

**Motivo**: FR-017 exige que a falha não impeça o resto do Início nem o acesso à lista.

## R15. Testes da expiração sem esperar dias

**Decisão**: testes unitários e de integração com relógio falso. No e2e, um apoio antedata `valida_ate` no
PostgreSQL do Compose, como `prepararFatura` já faz com a fatura.

## R16. Sem dependência nova

Nenhum pacote NuGet ou npm novo, nenhuma configuração nova: a rotina usa a seção `ProcessamentoDiario`.
