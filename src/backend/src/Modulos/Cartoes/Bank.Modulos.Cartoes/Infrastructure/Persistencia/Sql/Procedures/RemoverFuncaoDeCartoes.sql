-- Origem: specs/024-remover-nucleo-antigo (research R6). Executado no fim do Down da migration Inicial de Cartões,
-- depois de apagadas as tabelas (os triggers saem com elas): função criada por SQL na Inicial.

DROP FUNCTION cartoes.impedir_alteracao_de_registro_de_cartao();
