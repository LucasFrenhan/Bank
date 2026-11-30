-- Origem: specs/024-remover-nucleo-antigo (FR-012, FR-014; research R7; contracts/migracoes-na-inicializacao.md).
-- Banco na main anterior à spec 024: move o outbox e os eventos processados para o schema mensageria, sem cópia
-- (linhas, índices e chaves acompanham as tabelas), e apaga o que o núcleo antigo deixou no public. Roda na
-- transação única da conversão, antes do histórico da mensageria ser criado.

CREATE SCHEMA IF NOT EXISTS mensageria;
ALTER TABLE public.outbox_eventos SET SCHEMA mensageria;
ALTER TABLE public.eventos_processados SET SCHEMA mensageria;
DROP FUNCTION public.impedir_alteracao_de_registro_imutavel();
DROP TABLE public."__EFMigrationsHistory";
