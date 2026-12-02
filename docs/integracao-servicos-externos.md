# Integração com serviços fora do processo

Como o Bank conversa com um serviço externo, a partir da bandeira de cartão
([`specs/025-bandeira-externa`](../specs/025-bandeira-externa/spec.md)). É o mesmo caminho de um módulo extraído como
serviço ([extração de módulo](extracao-de-modulo.md)): o que hoje é chamada em processo vira chamada HTTP.

## 1. Contrato HTTP versionado, com exemplos compartilhados

- Versão no caminho (`/v1`) e o contrato escrito
  ([bandeira-api.md](../specs/025-bandeira-externa/contracts/bandeira-api.md)). Mudança incompatível = `/v2`.
- Cada serviço gera os próprios identificadores; o Bank guarda o id da bandeira (`cartao_bandeira_id`) e o dele só
  chega lá como `Idempotency-Key`.
- Os dois lados testam o contrato pelos mesmos exemplos de requisição e resposta
  (`contracts/exemplos/`): a bandeira executa cada exemplo contra a API real; o Bank confere que o cliente monta as
  requisições e lê as respostas sem perda. É o único material comum: nenhum projeto referencia o outro.
- Uma recusa de negócio é `200` com `resultado = "recusada"`; erros de protocolo são `ProblemDetails`. Assim
  "decidiu não" nunca se confunde com "falhou".

## 2. Resiliência explícita

`Microsoft.Extensions.Http.Resilience` no `HttpClient` tipado (`ClienteBandeira`):

| Estratégia | Padrão |
| --- | --- |
| Tempo total da operação | 4,5 s |
| Tempo por tentativa | 2 s |
| Nova tentativa | 1, com 200 ms e jitter, só em falha transitória (rede, 408, 429, 5xx, tempo) |
| Circuit breaker | 50% de falhas em 30 s, mínimo de 5 chamadas, aberto por 15 s |

- Só se repete o que é idempotente: toda operação leva `Idempotency-Key` ou é idempotente pelo id.
- Toda falha (inclusive TLS, 401, JSON inválido e circuito aberto) vira um resultado `BandeiraIndisponivel` na
  Application, nunca exceção nem aprovação. Para o cliente HTTP do Bank, é 503 com `Retry-After`.
- O circuito é por processo (API e Worker têm o seu) e corta a espera: com ele aberto, a resposta vem em menos de 1 s.

## 3. Efeitos posteriores pelo outbox

Uma chamada síncrona dentro de uma transação pode ser aprovada e a transação falhar depois. Por isso:

- **Reserva com confirmação**: a bandeira aprova reservando o valor por 14 min; o Bank grava a compra e um evento
  `cartoes.compra-registrada` no mesmo commit; o Worker confirma a reserva. Sem confirmação, a bandeira desfaz a
  reserva sozinha. Uma confirmação tardia é aceita.
- **Avisos** (`cartoes.fatura-paga`, `cartoes.fatura-vencida`) saem pelo outbox e o próprio módulo os consome no
  Worker. A operação do Bank nunca espera a bandeira.
- **Nova tentativa longa por assinatura**: `AssinaturaDeEventos.IntervalosNovaTentativaMs` troca o padrão da mensageria
  só nessa fila (5 s, 30 s, 2 min, 10 min, 30 min e 1 h até completar ~24 h), porque o que se espera é a dependência
  voltar, não um erro de processamento.
- **Cópia versionada**: o Bank guarda só o que a bandeira informa, com uma versão crescente; respostas fora de ordem
  não sobrescrevem as novas.

## 4. TLS com AC própria e chave de API por emissor

- O serviço só fala HTTPS. Em desenvolvimento, uma AC gerada por script (fora do repositório) assina o certificado; o
  Bank valida a cadeia **só contra essa AC** (`X509ChainTrustMode.CustomRootTrust`) e o nome do host. Nunca se aceita
  qualquer certificado.
- `X-Api-Key` identifica o emissor; mais de uma chave por emissor permite trocar sem parar. A comparação é em tempo
  constante, e o 401 vem antes de ler o corpo.
- Nenhum cabeçalho vai para o log do `HttpClient`; o número do cartão só existe no corpo e na memória.

## 5. Um trace ponta a ponta

A instrumentação de `HttpClient` propaga `traceparent` na API e no Worker; o serviço continua o trace com a
instrumentação ASP.NET Core e exporta para o mesmo coletor. Nos avisos, o trace atravessa o outbox e segue na chamada
do Worker. Métricas: `bank.cartoes.bandeira.duracao` (operação e resultado), o medidor `Polly` (circuito) e, na
bandeira, `bandeira.*`.

## 6. O que muda ao extrair um módulo

| Em processo | Fora do processo |
| --- | --- |
| Contrato público C# | Contrato HTTP versionado e exemplos compartilhados |
| Mesma transação | Reserva + confirmação, ou só eventos pelo outbox |
| Falha = exceção | Falha = resultado "indisponível", com resiliência e circuito |
| Confiança implícita | TLS validado e credencial por cliente |
| Trace no mesmo processo | `traceparent` no HTTP e no outbox |
| Testes de integração com tudo junto | Serviço simulado nos testes do Bank; e2e com o serviço real |
