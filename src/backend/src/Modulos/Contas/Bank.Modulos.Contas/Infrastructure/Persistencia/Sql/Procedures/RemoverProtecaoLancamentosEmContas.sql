-- Origem: specs/019-modulo-contas (research R13). Usado pelo Down da migration MoverParaSchemaContas para desfazer
-- ProtegerLancamentosEmContas.sql, ainda com lancamentos no schema contas: o trigger volta a usar a função de public.

DROP TRIGGER IF EXISTS tg_lancamentos_imutavel ON contas.lancamentos;

CREATE TRIGGER tg_lancamentos_imutavel
    BEFORE UPDATE OR DELETE ON contas.lancamentos
    FOR EACH ROW EXECUTE FUNCTION public.impedir_alteracao_de_registro_imutavel();

DROP FUNCTION IF EXISTS contas.impedir_alteracao_de_lancamento();
