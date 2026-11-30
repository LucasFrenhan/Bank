-- Origem: specs/019-modulo-contas (FR-016, FR-018; research R2). Inverso de PreencherOrigemDosLancamentos.sql, executado
-- pelo Down das migrations DeixarDeExigirColunasAntigasDeOrigem (fase 3) e RemoverColunasAntigasDeOrigem (fase 4), com
-- as colunas antigas já existentes. Copia origem_id para transferencia_id, fatura_id ou recebivel_id, conforme
-- tipo_origem, nos lançamentos gravados só com a origem.
-- Os lançamentos são imutáveis (tg_lancamentos_imutavel): o trigger é desligado só durante o preenchimento, dentro da
-- transação da migration. Se algo falhar, o rollback o restaura.

ALTER TABLE lancamentos DISABLE TRIGGER tg_lancamentos_imutavel;

UPDATE lancamentos
SET transferencia_id = CASE WHEN tipo_origem = 'Transferencia' THEN origem_id END,
    fatura_id = CASE WHEN tipo_origem = 'Fatura' THEN origem_id END,
    recebivel_id = CASE WHEN tipo_origem = 'Recebivel' THEN origem_id END
WHERE origem_id IS NOT NULL
  AND transferencia_id IS NULL AND fatura_id IS NULL AND recebivel_id IS NULL;

ALTER TABLE lancamentos ENABLE TRIGGER tg_lancamentos_imutavel;
