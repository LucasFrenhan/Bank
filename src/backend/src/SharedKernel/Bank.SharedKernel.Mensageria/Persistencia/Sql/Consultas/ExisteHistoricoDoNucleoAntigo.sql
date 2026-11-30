-- Origem: specs/024-remover-nucleo-antigo (FR-012, FR-014; research R7; contracts/migracoes-na-inicializacao.md).
-- Se o histórico de migrations do núcleo antigo ainda existe no public (banco na main anterior à spec 024).
-- Um dos três SQL do bloco de mensageria que citam public: ele herda o que o núcleo antigo deixou lá.

SELECT to_regclass('public."__EFMigrationsHistory"') IS NOT NULL AS "Value"
