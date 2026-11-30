-- Origem: specs/024-remover-nucleo-antigo (research R6). Executado no fim do Down da migration Inicial de Contas,
-- depois de apagadas as tabelas (o trigger dos lançamentos sai com a tabela): funções criadas por SQL na Inicial.

DROP FUNCTION contas.impedir_alteracao_de_lancamento();
DROP FUNCTION contas.calcular_digito_conta(text, text);
