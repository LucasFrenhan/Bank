-- Origem: specs/019-modulo-contas (FR-019; research R13). Executado pela migration MoverParaSchemaContas, antes da
-- recriação dos checks de dígito de carteiras e contas_externas, que passam a citar a função com o schema.
-- A função de dígito (specs/012-dados-bancarios-carteira, FR-004) é de Contas e vai para o schema do módulo.

ALTER FUNCTION public.calcular_digito_conta(text, text) SET SCHEMA contas;
