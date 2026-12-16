# Data Model: Cobranças recebidas pela PF

**Feature**: [spec.md](spec.md) | **Research**: [research.md](research.md)

## 1. Cobrança (`cobrancas.cobrancas`, alterada)

| Campo | Coluna | Tipo | Regra |
| --- | --- | --- | --- |
| `ValidaAte` | `valida_ate` | `date`, nulo | último dia em que vale, em Brasília; só na direcionada; definido na emissão e imutável (R1) |
| `RecusadaEm` | `recusada_em` | `timestamptz`, nulo | preenchido só em `Recusada` |
| `ExpiradaEm` | `expirada_em` | `timestamptz`, nulo | quando a rotina processou; só em `Expirada`; não sai na API (R10) |

`RecusadaEm` é a recusa pela PF. `UltimaRecusaEm` e `UltimaRecusaMotivo` continuam sendo a recusa da bandeira, que
mantém a cobrança pendente.

### Situações

`StatusCobranca` ganha `Recusada = 4` e `Expirada = 5`.

```mermaid
stateDiagram-v2
    [*] --> Pendente: emitir
    Pendente --> Pendente: bandeira recusa
    Pendente --> Paga: pagar (link) ou aprovar (direcionada)
    Pendente --> Cancelada: lojista cancela
    Pendente --> Recusada: destinatária recusa (só direcionada)
    Pendente --> Expirada: prazo encerrado (só direcionada)
    Paga --> [*]
    Cancelada --> [*]
    Recusada --> [*]
    Expirada --> [*]
```

### Situação efetiva (R2)

`StatusEm(hoje)` = `Expirada` se `Status == Pendente` e `ValidaAte < hoje`; senão, `Status`. `hoje` é o dia de
Brasília.

### Comportamento

| Operação | Regra |
| --- | --- |
| `Emitir(..., hoje, prazoDias)` | direcionada: `ValidaAte = hoje + prazo`; por link: `ValidaAte` nulo |
| `Recusar(agora, hoje)` | exige direcionada e situação efetiva pendente; grava `Recusada` e gera `CobrancaRecusada` |
| `Cancelar(agora, hoje)` | exige situação efetiva pendente; gera `CobrancaCancelada` |
| `Expirar(agora, hoje)` | só se `StatusEm(hoje) == Expirada` e `Status == Pendente`; senão, não faz nada e devolve falso |
| `RegistrarRecusa`, `MarcarPaga` | sem mudança; a execução comum confere antes a situação efetiva no dia do pedido (R3) |

### Validações da emissão

| Campo | Regra | Mensagem |
| --- | --- | --- |
| `prazoDias` | inteiro de 1 a 30; ausente = 7 | Informe um prazo de 1 a 30 dias. |
| `prazoDias` sem `destinatarioDocumento` | rejeitado | O prazo só vale para cobrança enviada a uma pessoa. |

### Restrições e índices

| Nome | Definição |
| --- | --- |
| `ck_cobrancas_status` | passa a aceitar `Recusada` e `Expirada` |
| `ck_cobrancas_recusada_coerente` | `(status = 'Recusada') = (recusada_em IS NOT NULL)` |
| `ck_cobrancas_expirada_coerente` | `(status = 'Expirada') = (expirada_em IS NOT NULL)` |
| `ck_cobrancas_validade` | por link: `valida_ate` nulo; direcionada `Pendente`, `Recusada` ou `Expirada`: preenchido |
| `ix_cobrancas_a_expirar` | `(valida_ate)` com `status = 'Pendente' AND valida_ate IS NOT NULL`, para a rotina |
| `ix_cobrancas_destinatario` | existente (spec 028), usado pela lista de recebidas |

### Migration `CobrancasRecebidas`

1. Acrescenta as três colunas.
2. Executa `Sql/Procedures/PreencherValidadeCobrancas.sql`: direcionadas pendentes recebem hoje (Brasília) + 7 (R9).
3. Troca `ck_cobrancas_status` e cria as outras restrições e o índice, nesta ordem, para os dados antigos passarem.

`Down`: com `Sql/Procedures/ReverterCobrancasRecebidas.sql`, converte `Recusada` e `Expirada` em `Cancelada`,
preservando a data, remove o que foi criado e restaura a
restrição. Perde a distinção entre as situações; serve só para ambiente de desenvolvimento.

`BloquearCobranca.sql` passa a devolver as três colunas novas.

## 2. Eventos de domínio (Cobranças)

`CobrancaRecusada`, `CobrancaExpirada` e `CobrancaCancelada`, gerados pelas operações acima e convertidos por
`EventoIntegracaoCobranca`. Formatos em [contracts/eventos.md](contracts/eventos.md). O nome da contraparte vem de
`IConsultasIdentidade`.

## 3. Notificação ao cliente (Notificações, alterada)

Sem migration: `tipo` é texto de até 30 caracteres, sem restrição de valores.

| Tipo | Destinatário | Título | Mensagem |
| --- | --- | --- | --- |
| `CobrancaRecusada = 6` | lojista | Cobrança recusada | {pessoa} recusou a sua cobrança de R$ {valor}. |
| `CobrancaExpirada = 7` | lojista | Cobrança expirada | A sua cobrança de R$ {valor} para {pessoa} expirou sem resposta. |
| `CobrancaCancelada = 8` | destinatária | Cobrança cancelada | {loja} cancelou a cobrança de R$ {valor}. |

Sem nome utilizável: "A sua cobrança de R$ {valor} foi recusada.", "A sua cobrança de R$ {valor} expirou sem
resposta." e "A cobrança de R$ {valor} foi cancelada."

Recurso: `cobranca`, com o id. Idempotência existente: índice único por evento, destinatário e tipo, além de
`eventos_processados`.

## 4. Frontend

Só em memória e na URL:

| Dado | Origem |
| --- | --- |
| Filtro e página das recebidas | `?situacao=` e `?pagina=` (`useFiltroPagina`) |
| Volta com filtro | `state.voltarPara` do link da lista |
| Pendentes do Início | `totalItens` de `recebidas?status=Pendente&tamanhoPagina=1` |
| Modo da nova cobrança | estado do formulário: `link` (inicial) ou `pessoa` |
| Data final na emissão | `hojeBrasilia()` + prazo, só para exibir; vale a da API |
