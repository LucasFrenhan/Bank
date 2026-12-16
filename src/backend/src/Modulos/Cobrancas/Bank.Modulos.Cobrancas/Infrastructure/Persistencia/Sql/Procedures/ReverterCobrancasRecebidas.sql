-- Origem: specs/030-cobrancas-recebidas (data-model §1). Executado no Down da migration CobrancasRecebidas, sem as
-- restrições dela e antes de remover as colunas. As recusadas e expiradas viram canceladas, com a data preservada: a
-- distinção entre as situações se perde. Só para ambiente de desenvolvimento.

UPDATE cobrancas.cobrancas
SET status = 'Cancelada',
    cancelada_em = coalesce(recusada_em, expirada_em)
WHERE status IN ('Recusada', 'Expirada');
