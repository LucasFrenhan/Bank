-- Origem: specs/021-modulo-cartoes (research R16). Usado pelo Down da migration MoverParaSchemaCartoes para desfazer
-- ProtegerRegistrosDeCartao.sql, ainda com as tabelas no schema cartoes: os triggers voltam a usar a função de public,
-- que não é apagada.

DROP TRIGGER IF EXISTS tg_autorizacoes_cartao_imutavel ON cartoes.autorizacoes_cartao;
DROP TRIGGER IF EXISTS tg_compras_cartao_imutavel ON cartoes.compras_cartao;
DROP TRIGGER IF EXISTS tg_lancamentos_fatura_imutavel ON cartoes.lancamentos_fatura;

CREATE TRIGGER tg_autorizacoes_cartao_imutavel
    BEFORE UPDATE OR DELETE ON cartoes.autorizacoes_cartao
    FOR EACH ROW EXECUTE FUNCTION public.impedir_alteracao_de_registro_imutavel();

CREATE TRIGGER tg_compras_cartao_imutavel
    BEFORE UPDATE OR DELETE ON cartoes.compras_cartao
    FOR EACH ROW EXECUTE FUNCTION public.impedir_alteracao_de_registro_imutavel();

CREATE TRIGGER tg_lancamentos_fatura_imutavel
    BEFORE UPDATE OR DELETE ON cartoes.lancamentos_fatura
    FOR EACH ROW EXECUTE FUNCTION public.impedir_alteracao_de_registro_imutavel();

DROP FUNCTION IF EXISTS cartoes.impedir_alteracao_de_registro_de_cartao();
