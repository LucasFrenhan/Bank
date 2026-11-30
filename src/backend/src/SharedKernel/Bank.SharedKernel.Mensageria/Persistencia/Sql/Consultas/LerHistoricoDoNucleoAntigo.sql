-- Origem: specs/024-remover-nucleo-antigo (FR-012, FR-014; research R7; contracts/migracoes-na-inicializacao.md).
-- Ids do histórico de migrations do núcleo antigo no public, para classificar o banco. Só executado quando
-- ExisteHistoricoDoNucleoAntigo.sql devolve verdadeiro.

SELECT "MigrationId" AS "Value" FROM public."__EFMigrationsHistory" ORDER BY "MigrationId"
