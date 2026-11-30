-- Origem: specs/024-remover-nucleo-antigo (research R6). Executado no fim do Down da migration Inicial de
-- Transferências, depois de apagada a tabela (o trigger sai com ela): função criada por SQL na Inicial.

DROP FUNCTION transferencias.impedir_alteracao_de_transferencia();
