namespace Bank.Modulos.Identidade.Application.Abstracoes;

internal enum ResultadoVerificacaoSenha
{
    Falha,
    Sucesso,

    /// <summary>Senha correta, mas o hash usa parâmetros antigos e deve ser regravado.</summary>
    SucessoRehashNecessario,
}

/// <summary>Hash seguro de senha com sal (FR-010; research R3).</summary>
internal interface IHasherSenha
{
    string GerarHash(string senha);

    ResultadoVerificacaoSenha Verificar(string hash, string senha);
}
