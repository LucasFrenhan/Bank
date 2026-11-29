-- Origem: specs/006-transferencias (FR-016; research R5) e spec 003 (saldo de demonstração); sem join com usuarios
-- desde specs/018-modulo-identidade (research R12, FR-019): a data de cadastro vem do contrato de Identidade.
-- Carteiras cujo saldo não está coberto por lançamentos (criadas antes do razão) e ainda sem abertura, com o valor a
-- cobrir. Executado só fora de Production.

SELECT c.id AS "CarteiraId",
       c.usuario_id AS "UsuarioId",
       c.saldo - COALESCE(s.soma, 0) AS "Valor"
FROM carteiras c
LEFT JOIN (
    SELECT carteira_id, SUM(CASE direcao WHEN 'Entrada' THEN valor ELSE -valor END) AS soma
    FROM lancamentos
    GROUP BY carteira_id
) s ON s.carteira_id = c.id
WHERE c.saldo - COALESCE(s.soma, 0) > 0
  AND NOT EXISTS (
      SELECT 1 FROM lancamentos a WHERE a.carteira_id = c.id AND a.tipo = 'Abertura'
  )
ORDER BY c.id
