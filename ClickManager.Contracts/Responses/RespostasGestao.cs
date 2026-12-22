using ClickManager.Contracts.Enums;

namespace ClickManager.Contracts.Responses;

/// <summary>Lançamento financeiro de um ensaio, como aparece no histórico.</summary>
public sealed record PagamentoResponse
{
    public required long Id { get; init; }
    public required long EnsaioId { get; init; }
    public required string EnsaioTitulo { get; init; }
    public required string ClienteNome { get; init; }
    public decimal Valor { get; init; }
    public MetodoPagamento Metodo { get; init; }
    public StatusPagamento Status { get; init; }
    public DateOnly? DataPagamento { get; init; }
}

/// <summary>Contrato de um ensaio, com os dados necessários à listagem.</summary>
public sealed record ContratoResponse
{
    public required long Id { get; init; }
    public required long EnsaioId { get; init; }
    public required string Numero { get; init; }
    public StatusContrato Status { get; init; }
    public DateTimeOffset? DataAssinatura { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
    public required string EnsaioTitulo { get; init; }
    public required string ClienteNome { get; init; }
    public decimal Valor { get; init; }

    /// <summary>Somente contrato pendente pode receber o registro de assinatura.</summary>
    public bool PodeAssinar => Status is StatusContrato.Pendente;
}

/// <summary>Imagem já processada da galeria de um ensaio.</summary>
public sealed record ImagemGaleriaResponse
{
    public required long Id { get; init; }
    public required long EnsaioId { get; init; }
    public required string Url { get; init; }
    public string? MiniaturaUrl { get; init; }
    public string? TextoAlt { get; init; }
    public int Ordem { get; init; }
    public long? TamanhoBytes { get; init; }

    /// <summary>Miniatura quando já gerada pelo processamento; senão, a original.</summary>
    public string UrlExibicao => MiniaturaUrl ?? Url;
}

/// <summary>Endereço público da galeria, entregue ao cliente final.</summary>
/// <remarks>
/// O endereço é assinado pelo servidor e vale pelo prazo de expiração da galeria
/// configurado pelo fotógrafo; não há coluna própria no banco, porque a validade
/// está contida na própria assinatura.
/// </remarks>
public sealed record LinkGaleriaResponse
{
    /// <summary>Falso quando não há link vigente (nunca gerado, revogado ou vencido).</summary>
    public bool Ativo { get; init; } = true;
    public string? Url { get; init; }
    public DateTimeOffset? ExpiraEm { get; init; }
}

/// <summary>Galeria aberta pelo cliente final a partir do link público.</summary>
public sealed record GaleriaPublicaResponse
{
    public required string Titulo { get; init; }
    public DateTimeOffset DataHora { get; init; }
    public string? Local { get; init; }
    public required FotografoPublicoResponse Fotografo { get; init; }
    public required IReadOnlyList<ImagemPublicaResponse> Imagens { get; init; }
}

public sealed record FotografoPublicoResponse
{
    public required string Nome { get; init; }
    public string? Instagram { get; init; }
}

public sealed record ImagemPublicaResponse
{
    public required string Url { get; init; }
}

/// <summary>Resposta de operações sem dado de retorno, com mensagem para exibir.</summary>
public sealed record MensagemResponse
{
    public bool Success { get; init; } = true;
    public required string Message { get; init; }
}

/// <summary>Imagem da vitrine pública do fotógrafo.</summary>
public sealed record PortfolioImagemResponse
{
    public required long Id { get; init; }
    public required string Url { get; init; }
    public string? MiniaturaUrl { get; init; }
    public int Ordem { get; init; }

    public string UrlExibicao => MiniaturaUrl ?? Url;
}

/// <summary>Faixa de atendimento de um dia da semana.</summary>
/// <remarks>
/// Corresponde a uma linha da tabela de disponibilidades: dia, hora de início,
/// hora de fim e indicador de ativo. O mesmo tipo serve à leitura e à gravação,
/// de modo que o aplicativo devolve ao servidor a estrutura que recebeu.
/// </remarks>
public sealed record FaixaDisponibilidade
{
    public required DayOfWeek Dia { get; init; }
    public required TimeOnly Inicio { get; init; }
    public required TimeOnly Fim { get; init; }
    public bool Ativo { get; init; } = true;
}

public sealed record DisponibilidadeResponse
{
    public required IReadOnlyList<FaixaDisponibilidade> Faixas { get; init; }
}
