-- Origem: specs/020-modulo-transferencias (research R11). Usado pelo Down da migration MoverParaSchemaTransferencias para
-- desfazer ProtegerTransferencias.sql, ainda com transferencias no schema transferencias: o trigger volta a usar a função
-- de public, que não é apagada.

DROP TRIGGER IF EXISTS tg_transferencias_imutavel ON transferencias.transferencias;

CREATE TRIGGER tg_transferencias_imutavel
    BEFORE UPDATE OR DELETE ON transferencias.transferencias
    FOR EACH ROW EXECUTE FUNCTION public.impedir_alteracao_de_registro_imutavel();

DROP FUNCTION IF EXISTS transferencias.impedir_alteracao_de_transferencia();
