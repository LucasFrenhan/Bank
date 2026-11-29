-- Origem: specs/019-modulo-contas (research R13). Usado pelo Down da migration MoverParaSchemaContas para desfazer
-- MoverFuncaoDigitoParaContas.sql, depois de os checks de dígito voltarem a citar a função sem schema.

ALTER FUNCTION contas.calcular_digito_conta(text, text) SET SCHEMA public;
