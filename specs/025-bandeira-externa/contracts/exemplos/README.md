# Exemplos de contrato da bandeira (R13, FR-034)

Pares de requisição e resposta do [contrato HTTP v1](../bandeira-api.md), lidos pelos testes de
contrato **dos dois lados**:

- a bandeira (`src/bandeira/tests/Bandeira.Tests/Contrato/`) executa cada exemplo contra a API real
  e compara a resposta;
- o Bank (`src/backend/tests/Bank.UnitTests/Infrastructure/Cartoes/`) confere que o
  `ClienteBandeira` serializa as requisições como no exemplo e lê as respostas sem perder campo.

Este é o único material comum entre Bank e bandeira (RN-01). Os projetos de teste referenciam os
arquivos daqui (`<None Include=... LinkBase="Exemplos" />`); ninguém os copia.

## Formato

Um arquivo por caso: `<operacao>.<caso>.json`, por exemplo `autorizar.aprovada.json`. A
`<operacao>` é o que vem antes do primeiro ponto; os testes habilitam as operações por história.

```json
{
  "descricao": "texto livre",
  "preparacao": [
    { "metodo": "POST", "rota": "/v1/cartoes", "cabecalhos": { "Idempotency-Key": "..." }, "corpo": { } }
  ],
  "requisicao": {
    "metodo": "POST",
    "rota": "/v1/autorizacoes",
    "cabecalhos": { "X-Api-Key": "$chave", "Idempotency-Key": "8a0d..." },
    "corpo": { }
  },
  "resposta": { "status": 200, "corpo": { } }
}
```

- `preparacao` (opcional): requisições executadas antes, na ordem, para montar o estado. Usam a
  chave do emissor de teste, como a requisição. Um passo `{ "acao": "expirar-reservas-vencidas" }`
  avança o relógio da bandeira de teste em 15 min e roda a expiração (só o lado da bandeira o
  executa; o Bank ignora a preparação).
- `requisicao`: `metodo`, `rota`, `cabecalhos` e `corpo` (ausente quando não há corpo).
- `resposta`: `status` e `corpo` (ausente quando o corpo não importa).
- `"$chave"` em `X-Api-Key` é a chave do emissor de teste; `"$chave-operador"`, a do operador
  (rotas `/operacao/v1`, specs/027-pagamento-parcial-estorno); sem o cabeçalho, a requisição vai sem
  chave.
- Rotas podem usar `{cartaoId}`, `{autorizacaoId}` e `{estornoId}`: o valor vem da última resposta
  da preparação que tiver esse campo.

## Valores variáveis

Valores que mudam a cada execução são marcados pelo formato; qualquer outro valor é comparado
exatamente (números pelo valor, não pela grafia):

| Marcador | Aceita |
| --- | --- |
| `"$uuid"` | UUID em texto |
| `"$data-hora"` | data e hora ISO 8601 com fuso |
| `"$codigo-autorizacao"` | 6 caracteres alfanuméricos maiúsculos |
| `"$inteiro"` | número inteiro |
| `"$ausente"` | o campo não pode existir na resposta |

Campos ausentes no exemplo não são verificados na resposta; campos presentes são obrigatórios.
