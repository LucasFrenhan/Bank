-- Origem: specs/020-modulo-transferencias (FR-018, FR-021; research R11); regra da specs/006-transferencias (FR-008,
-- research R2; constituição, Princípio IV). Executado no fim da migration Inicial de Transferências
-- (specs/024-remover-nucleo-antigo, research R6). Transferências são imutáveis.

CREATE OR REPLACE FUNCTION transferencias.impedir_alteracao_de_transferencia()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    RAISE EXCEPTION 'Registro imutável: % em % não é permitido.', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END;
$$;

DROP TRIGGER IF EXISTS tg_transferencias_imutavel ON transferencias.transferencias;

CREATE TRIGGER tg_transferencias_imutavel
    BEFORE UPDATE OR DELETE ON transferencias.transferencias
    FOR EACH ROW EXECUTE FUNCTION transferencias.impedir_alteracao_de_transferencia();
