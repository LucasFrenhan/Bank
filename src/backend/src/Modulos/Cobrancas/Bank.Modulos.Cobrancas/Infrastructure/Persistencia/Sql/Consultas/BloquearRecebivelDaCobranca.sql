-- Origem: specs/027-pagamento-parcial-estorno (research R5, R8).
-- Bloqueia o recebível de uma cobrança para o estorno, depois da cobrança e antes do cartão. Devolve todas as colunas
-- mapeadas da entidade Recebivel. Parâmetro: @cobranca_id (uuid). Executado dentro de uma transação explícita.

SELECT id, cobranca_id, lojista_usuario_id, carteira_id, valor_bruto, taxa, valor_liquido, data_prevista,
       situacao, criado_em, recebido_em, chave_idempotencia, suspenso_em
FROM cobrancas.recebiveis
WHERE cobranca_id = @cobranca_id
FOR UPDATE
