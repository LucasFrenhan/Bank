-- Origem: specs/006-transferencias (FR-016; research R5); separado da consulta em specs/018-modulo-identidade
-- Schema contas desde specs/019-modulo-contas (research R14).
-- (research R12). Lançamento de abertura de uma carteira anterior ao razão, com a data de cadastro do titular.
-- Idempotente: no máximo uma abertura por carteira (ux_lancamentos_abertura_por_carteira).
-- Sem origem (abertura); a coluna transferencia_id saiu em specs/019-modulo-contas (research R2, fase 4).
-- Parâmetros: @carteira_id (uuid), @valor (numeric), @criado_em (timestamptz).

INSERT INTO contas.lancamentos (id, carteira_id, tipo, direcao, valor, descricao, criado_em)
VALUES (uuidv7(), @carteira_id, 'Abertura', 'Entrada', @valor, 'Saldo inicial de demonstração', @criado_em)
ON CONFLICT DO NOTHING
