namespace Bank.Modulos.Cartoes.Domain;

/// <summary>Estado do cartão no Bank (specs/025-bandeira-externa, R6; data-model §1). Não há volta de Ativo.</summary>
internal enum EstadoCartao
{
    /// <summary>Emitido, ainda sem registro na bandeira: não pode ser usado (FR-017).</summary>
    PendenteRegistro = 1,

    Ativo = 2,
}

/// <summary>Quem decidiu a autorização (data-model §1, "Autorizações antigas").</summary>
internal enum OrigemDecisao
{
    /// <summary>Decidida pelo autorizador interno, antes da spec 025.</summary>
    Banco = 1,

    /// <summary>Decidida pela bandeira externa.</summary>
    Bandeira = 2,
}

/// <summary>Cópia do limite informada pela bandeira: total, disponível e versão (R8).</summary>
internal sealed record LimiteInformado(decimal Total, decimal Disponivel, long Versao);
