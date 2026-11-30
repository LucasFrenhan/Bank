-- Origem: specs/019-modulo-contas (FR-015, FR-016, FR-018; research R2, fase 1). Executado pela migration
-- AdicionarOrigemAosLancamentos, com as colunas tipo_origem e origem_id já criadas e ainda nulas. Copia a origem das
-- colunas antigas: transferencia_id, fatura_id ou recebivel_id, conforme o tipo; a abertura fica sem origem. O
-- identificador é copiado como está, sem consultar a outra tabela.
-- Os lançamentos são imutáveis (tg_lancamentos_imutavel): o trigger é desligado só durante o preenchimento, dentro da
-- transação da migration. Se algo falhar, o rollback o restaura.

ALTER TABLE lancamentos DISABLE TRIGGER tg_lancamentos_imutavel;

UPDATE lancamentos
SET tipo_origem = CASE
        WHEN tipo = 'Transferencia' THEN 'Transferencia'
        WHEN tipo = 'PagamentoFatura' THEN 'Fatura'
        ELSE 'Recebivel'
    END,
    origem_id = COALESCE(transferencia_id, fatura_id, recebivel_id)
WHERE tipo <> 'Abertura';

ALTER TABLE lancamentos ENABLE TRIGGER tg_lancamentos_imutavel;
