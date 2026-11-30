-- Origem: specs/019-modulo-contas (FR-018, FR-019; research R13); regra da specs/006-transferencias (FR-008, research R2;
-- constituição, Princípio IV). Executado no fim da migration Inicial de Contas (specs/024-remover-nucleo-antigo,
-- research R6). Lançamentos são imutáveis: correções são novos lançamentos compensatórios.

CREATE OR REPLACE FUNCTION contas.impedir_alteracao_de_lancamento()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    RAISE EXCEPTION 'Registro imutável: % em % não é permitido.', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END;
$$;

DROP TRIGGER IF EXISTS tg_lancamentos_imutavel ON contas.lancamentos;

CREATE TRIGGER tg_lancamentos_imutavel
    BEFORE UPDATE OR DELETE ON contas.lancamentos
    FOR EACH ROW EXECUTE FUNCTION contas.impedir_alteracao_de_lancamento();
