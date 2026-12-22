using System.ComponentModel.DataAnnotations;
using ClickManager.Contracts.Enums;

namespace ClickManager.Contracts.Requests;

public sealed record LoginRequest
{
    [Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail em formato inválido."), MaxLength(254, ErrorMessage = "O e-mail deve ter no máximo 254 caracteres.")]
    public required string Email { get; init; }

    [Required(ErrorMessage = "Informe a senha.")]
    [MinLength(8, ErrorMessage = "A senha deve ter ao menos 8 caracteres.")]
    public required string Senha { get; init; }
}

public sealed record CriarClienteRequest
{
    [Required(ErrorMessage = "Informe o campo {0}."), MinLength(2, ErrorMessage = "{0} deve ter ao menos {1} caracteres."), MaxLength(150, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public required string Nome { get; init; }

    [EmailAddress(ErrorMessage = "E-mail em formato inválido."), MaxLength(254, ErrorMessage = "O e-mail deve ter no máximo 254 caracteres.")]
    public string? Email { get; init; }

    [MaxLength(20, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public string? Telefone { get; init; }

    [MaxLength(40, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public string? TipoEnsaio { get; init; }

    [MaxLength(1000, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public string? Observacoes { get; init; }
}

public sealed record AgendarEnsaioRequest
{
    [Required(ErrorMessage = "Informe o campo {0}.")] public required long ClienteId { get; init; }
    [Required(ErrorMessage = "Informe o campo {0}."), MaxLength(150, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")] public required string Titulo { get; init; }
    [Required(ErrorMessage = "Informe o campo {0}.")] public required DateTimeOffset DataHora { get; init; }
    [Range(15, 1440, ErrorMessage = "{0} deve estar entre {1} e {2}.")] public int DuracaoMinutos { get; init; } = 120;
    [MaxLength(200, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")] public string? Local { get; init; }
    [Range(0, 999999, ErrorMessage = "{0} deve estar entre {1} e {2}.")] public decimal Valor { get; init; }
}

/// <summary>Registro de pagamento vindo do aplicativo móvel.</summary>
/// <remarks>
/// A chave de idempotência é gerada no dispositivo no instante em que o
/// fotógrafo confirma a ação, e não no momento do envio. Isso garante que o
/// reprocessamento da fila após uma queda de conexão não duplique o lançamento.
/// </remarks>
public sealed record RegistrarPagamentoRequest
{
    [Required(ErrorMessage = "Informe o campo {0}.")] public required long EnsaioId { get; init; }
    [Range(0.01, 999999, ErrorMessage = "{0} deve estar entre {1} e {2}.")] public required decimal Valor { get; init; }
    [Required(ErrorMessage = "Informe o campo {0}.")] public required MetodoPagamento Metodo { get; init; }
    [Required(ErrorMessage = "Informe o campo {0}.")] public required Guid ChaveIdempotencia { get; init; }

    /// <summary>
    /// Pago (padrão) ou Pendente. O pendente é um valor combinado ainda não
    /// recebido; não conta como pago até ser confirmado.
    /// </summary>
    public StatusPagamento Status { get; init; } = StatusPagamento.Pago;

    /// <summary>Data do recebimento; se ausente, o dia do registro.</summary>
    public DateOnly? DataPagamento { get; init; }
}

public sealed record CancelarEnsaioRequest
{
    [Required(ErrorMessage = "Informe o campo {0}.")] public required long EnsaioId { get; init; }
    [MaxLength(500, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")] public string? Motivo { get; init; }
}
