using ClickManager.Contracts.Enums;
using System.Text.Json.Serialization;

namespace ClickManager.Contracts.Responses;

public sealed record LoginResponse
{
    public required string Token { get; init; }
    public required DateTimeOffset ExpiraEm { get; init; }
    public required FotografoResponse Fotografo { get; init; }
}

public sealed record FotografoResponse
{
    public required long Id { get; init; }
    public required string Nome { get; init; }
    public required string Email { get; init; }
    public string? Instagram { get; init; }
    public string? Bio { get; init; }
    public PlanoAssinatura PlanoAtivo { get; init; }
    public string? Telefone { get; init; }
    public string? FotoUrl { get; init; }
    public string BannerPreset { get; init; } = "flores";
    public string? BannerUrl { get; init; }
    // O resumo criptográfico da senha jamais aparece em um objeto de resposta.
}

public sealed record ClienteResponse
{
    public required long Id { get; init; }
    public required string Nome { get; init; }
    public string? Email { get; init; }
    public string? Telefone { get; init; }
    public string? TipoEnsaio { get; init; }
    public StatusCliente Status { get; init; }
    public string? Observacoes { get; init; }
    public DateTimeOffset? UltimoEnsaio { get; init; }
    public DateTimeOffset AtualizadoEm { get; init; }
}

public sealed record EnsaioResponse
{
    public required long Id { get; init; }
    public required string Titulo { get; init; }
    public required DateTimeOffset DataHora { get; init; }
    public int DuracaoMinutos { get; init; }
    public string? Local { get; init; }
    public decimal Valor { get; init; }
    public StatusEnsaio Status { get; init; }
    public long ClienteId { get; init; }
    public required string ClienteNome { get; init; }
    public string? ContratoNumero { get; init; }
    public StatusContrato? ContratoStatus { get; init; }
    public decimal TotalPago { get; init; }
    public DateTimeOffset AtualizadoEm { get; init; }

    public decimal SaldoDevedor => Valor - TotalPago;

    /// <summary>
    /// Situação financeira derivada, e não armazenada.
    /// </summary>
    /// <remarks>
    /// A classificação acompanha a regra da entidade de domínio. Mantê-la como
    /// propriedade de inicialização exigiria que cada projeção se lembrasse de
    /// preenchê-la — e uma projeção que esquecesse devolveria "pendente" para
    /// um ensaio quitado, sem que nada no código indicasse o erro.
    /// </remarks>
    public StatusPagamento SituacaoFinanceira =>
        TotalPago <= 0 ? StatusPagamento.Pendente
        : TotalPago < Valor ? StatusPagamento.Parcial
        : StatusPagamento.Pago;
}

public sealed record IndicadoresResponse
{
    public int ProximosEnsaios { get; init; }
    public int ClientesAtivos { get; init; }
    public decimal TotalRecebido { get; init; }
    public decimal TotalPendente { get; init; }
    public int ContratosPendentes { get; init; }
}

/// <summary>Formato padronizado de erro devolvido pela API.</summary>
/// <remarks>
/// Corresponde ao corpo de ProblemDetails (RFC 9457) que a API emite. Os nomes
/// em português do domínio são mapeados aos nomes da especificação; sem isso,
/// o aplicativo lia todos os campos como nulos e exibia "erro inesperado".
/// </remarks>
public sealed record ErroResponse
{
    [JsonPropertyName("type")] public string? Tipo { get; init; }
    [JsonPropertyName("title")] public string? Titulo { get; init; }
    [JsonPropertyName("status")] public int? Status { get; init; }
    [JsonPropertyName("detail")] public string? Detalhe { get; init; }
    [JsonPropertyName("errors")] public Dictionary<string, string[]>? Erros { get; init; }
}
