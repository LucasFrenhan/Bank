-- Origem: specs/021-modulo-cartoes (FR-020, FR-023; research R16); regra da specs/014-cartao-credito-cobrancas (FR-017,
-- FR-026; research R5; constituição, Princípio IV). Executado pela migration MoverParaSchemaCartoes, com as tabelas já
-- no schema cartoes. Autorizações, compras e lançamentos de fatura são imutáveis. A função passa a ser de Cartões; a de
-- public (impedir_alteracao_de_registro_imutavel) fica sem trigger, porque os Down das migrations antigas dependem dela.

CREATE OR REPLACE FUNCTION cartoes.impedir_alteracao_de_registro_de_cartao()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    RAISE EXCEPTION 'Registro imutável: % em % não é permitido.', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END;
$$;

DROP TRIGGER IF EXISTS tg_autorizacoes_cartao_imutavel ON cartoes.autorizacoes_cartao;
DROP TRIGGER IF EXISTS tg_compras_cartao_imutavel ON cartoes.compras_cartao;
DROP TRIGGER IF EXISTS tg_lancamentos_fatura_imutavel ON cartoes.lancamentos_fatura;

CREATE TRIGGER tg_autorizacoes_cartao_imutavel
    BEFORE UPDATE OR DELETE ON cartoes.autorizacoes_cartao
    FOR EACH ROW EXECUTE FUNCTION cartoes.impedir_alteracao_de_registro_de_cartao();

CREATE TRIGGER tg_compras_cartao_imutavel
    BEFORE UPDATE OR DELETE ON cartoes.compras_cartao
    FOR EACH ROW EXECUTE FUNCTION cartoes.impedir_alteracao_de_registro_de_cartao();

CREATE TRIGGER tg_lancamentos_fatura_imutavel
    BEFORE UPDATE OR DELETE ON cartoes.lancamentos_fatura
    FOR EACH ROW EXECUTE FUNCTION cartoes.impedir_alteracao_de_registro_de_cartao();
