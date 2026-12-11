-- Origem: specs/027-pagamento-parcial-estorno (research R11; data-model §1). Executado pela migration
-- PagamentoParcialEstorno de Cartões, depois de criar as colunas debitos (nula) e valor_liberado e antes de tornar
-- debitos obrigatória e trocar o check de pagamento.
-- Até aqui a fatura só tinha compras: os débitos são o próprio total, sem créditos nem juros lançados, e o pagamento
-- (sempre pelo total) liberou o total inteiro. Só faturas é tocada; lancamentos_fatura (imutável) recebe as colunas
-- novas pelo DEFAULT, sem UPDATE.

UPDATE cartoes.faturas SET debitos = total WHERE debitos IS NULL;
UPDATE cartoes.faturas SET valor_liberado = total WHERE paga_em IS NOT NULL AND valor_liberado IS NULL;
