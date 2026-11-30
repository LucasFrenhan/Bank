-- Origem: specs/024-remover-nucleo-antigo (FR-011, FR-013; research R6); regra da specs/012-dados-bancarios-carteira
-- (FR-004; research R1), no schema contas desde a specs/019-modulo-contas (research R13). Executado pela migration
-- Inicial de Contas antes das tabelas, porque os CHECK de dígito de carteiras e contas_externas a citam. Corpo idêntico
-- ao do banco na main anterior à spec 024. Também usada pelos scripts de scripts/sql/dados-bancarios.
-- Dígito verificador por Luhn (módulo 10) sobre agencia || numero: da direita para a esquerda,
-- dobra um dígito sim, outro não (começando pelo mais à direita), subtrai 9 dos resultados
-- acima de 9 e devolve (10 - soma % 10) % 10. Mesma regra de ContaBancaria.CalcularDigito (C#).

CREATE OR REPLACE FUNCTION contas.calcular_digito_conta(agencia text, numero text)
RETURNS char(1)
LANGUAGE sql
IMMUTABLE
STRICT
PARALLEL SAFE
AS $$
    SELECT (((10 - (sum(
               CASE
                   WHEN posicao % 2 = 1 THEN
                       CASE WHEN digito * 2 > 9 THEN digito * 2 - 9 ELSE digito * 2 END
                   ELSE digito
               END) % 10)) % 10))::text::char(1)
    FROM (
        SELECT substr(agencia || numero, length(agencia || numero) - posicao + 1, 1)::int AS digito,
               posicao
        FROM generate_series(1, length(agencia || numero)) AS posicao
    ) AS digitos
$$;
