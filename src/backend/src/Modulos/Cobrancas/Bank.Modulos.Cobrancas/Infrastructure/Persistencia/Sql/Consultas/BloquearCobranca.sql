-- Origem: specs/014-cartao-credito-cobrancas (FR-020; research R8), specs/015-frontend-cartao-credito (codigo),
-- specs/028-notificacoes-clientes (destinatario_usuario_id) e specs/030-cobrancas-recebidas (valida_ate, recusada_em,
-- expirada_em).
-- Bloqueia a cobrança para pagar, aprovar, recusar, cancelar ou expirar. Devolve todas as colunas mapeadas da entidade Cobranca.
-- Parâmetro: @id (uuid). Executado dentro de uma transação explícita.

SELECT id, codigo, lojista_usuario_id, carteira_destino_id, valor, descricao, status, pagador_usuario_id,
       codigo_bandeira, ultimos_digitos_cartao, codigo_autorizacao, paga_em,
       ultima_recusa_motivo, ultima_recusa_em, criado_em, cancelada_em, destinatario_usuario_id,
       valida_ate, recusada_em, expirada_em
FROM cobrancas.cobrancas
WHERE id = @id
FOR UPDATE
