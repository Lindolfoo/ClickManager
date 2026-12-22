namespace ClickManager.Contracts.Enums;

/// <summary>Estados possíveis de um ensaio fotográfico.</summary>
/// <remarks>
/// Espelha o tipo enumerado status_ensaio do PostgreSQL. Manter os dois lados
/// sincronizados é a razão de esta biblioteca existir: a API e o aplicativo
/// móvel referenciam o mesmo arquivo, eliminando divergência de domínio.
/// </remarks>
public enum StatusEnsaio
{
    Agendado,
    Confirmado,
    Realizado,
    Entregue,
    Cancelado
}

public enum StatusContrato
{
    Pendente,
    Assinado,
    Cancelado
}

public enum StatusPagamento
{
    Pendente,
    Parcial,
    Pago,
    Estornado
}

public enum MetodoPagamento
{
    Pix,
    CartaoCredito,
    CartaoDebito,
    Dinheiro,
    Transferencia,
    Boleto
}

public enum StatusCliente
{
    Ativo,
    Inativo,
    Arquivado
}

public enum PlanoAssinatura
{
    Essencial,
    Profissional,
    Estudio
}
