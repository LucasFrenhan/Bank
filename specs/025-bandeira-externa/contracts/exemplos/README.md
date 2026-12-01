# Exemplos do contrato da bandeira

Pares de requisição e resposta lidos pelos testes de contrato do Bank e da bandeira
(research R13). Um arquivo JSON por caso:

```json
{
  "operacao": "autorizar",
  "requisicao": { "metodo": "POST", "rota": "/v1/autorizacoes", "cabecalhos": { "Idempotency-Key": "$uuid" }, "corpo": { } },
  "resposta": { "status": 200, "corpo": { } }
}
```

Valores começados por `$` (`$uuid`, `$instante`, `$codigo`) são variáveis: os testes conferem só
o tipo e o formato.

Casos previstos (criados na implementação): registrar (novo, repetido, divergente), consultar,
autorizar (aprovada, cada motivo de recusa, idempotência divergente), confirmar (normal, repetida,
tardia), pagamento de fatura (novo, repetido, acima do utilizado), inadimplência (marcada, repetida,
ignorada) e 401.
