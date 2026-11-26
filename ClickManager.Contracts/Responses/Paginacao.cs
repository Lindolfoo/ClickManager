namespace ClickManager.Contracts.Responses;

/// <summary>Envelope de página adotado a partir da versão 2 da API.</summary>
public sealed record PaginaResponse<T>
{
    public required IReadOnlyList<T> Itens { get; init; }
    public required PaginacaoResponse Paginacao { get; init; }

    /// <summary>
    /// Instante da leitura no servidor. O aplicativo móvel usa este valor
    /// como referência da sincronização, em vez do relógio do aparelho, que
    /// pode estar adiantado ou atrasado.
    /// </summary>
    public required DateTimeOffset SincronizadoEm { get; init; }
}

public sealed record PaginacaoResponse
{
    public required int Pagina { get; init; }
    public required int Tamanho { get; init; }
    public required int Total { get; init; }
    public required int TotalPaginas { get; init; }

    public bool TemProxima => Pagina < TotalPaginas;
    public bool TemAnterior => Pagina > 1;
}
