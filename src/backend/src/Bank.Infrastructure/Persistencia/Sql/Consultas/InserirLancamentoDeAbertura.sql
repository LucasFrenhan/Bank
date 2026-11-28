-- Origem: specs/006-transferencias (FR-016; research R5); separado da consulta em specs/018-modulo-identidade
-- (research R12). Lançamento de abertura de uma carteira anterior ao razão, com a data de cadastro do titular.
-- Idempotente: no máximo uma abertura por carteira (ux_lancamentos_abertura_por_carteira).
-- Parâmetros: @carteira_id (uuid), @valor (numeric), @criado_em (timestamptz).

INSERT INTO lancamentos (id, carteira_id, tipo, direcao, valor, transferencia_id, descricao, criado_em)
VALUES (uuidv7(), @carteira_id, 'Abertura', 'Entrada', @valor, NULL, 'Saldo inicial de demonstração', @criado_em)
ON CONFLICT DO NOTHING
