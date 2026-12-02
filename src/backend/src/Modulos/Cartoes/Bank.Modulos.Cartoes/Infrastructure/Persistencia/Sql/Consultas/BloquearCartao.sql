-- Origem: specs/014-cartao-credito-cobrancas (FR-020, FR-023; research R4, R6, R8). No schema cartoes desde
-- specs/021-modulo-cartoes (research R16, R17).
-- specs/025-bandeira-externa (data-model §1): sai limite_utilizado; entram o estado do registro e a cópia do limite.
-- Bloqueia o cartão (e, por convenção, as suas faturas) para autorizar, lançar, liberar ou pagar fatura.
-- Devolve todas as colunas mapeadas da entidade Cartao.
-- Parâmetro: @id (uuid). Executado dentro de uma transação explícita.

SELECT id, usuario_id, codigo_bandeira, nome_impresso, ultimos_digitos, validade_ano, validade_mes,
       variacao, impressao_digital, limite_total, estado, limite_disponivel_informado, versao_limite, registrado_em,
       cartao_bandeira_id, criado_em
FROM cartoes.cartoes
WHERE id = @id
FOR UPDATE
