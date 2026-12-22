using System.ComponentModel.DataAnnotations;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;

namespace ClickManager.Contracts.Requests;

public sealed record AtualizarClienteRequest
{
    [Required(ErrorMessage = "Informe o campo {0}."), MinLength(2, ErrorMessage = "{0} deve ter ao menos {1} caracteres."), MaxLength(150, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public required string Nome { get; init; }

    [EmailAddress(ErrorMessage = "E-mail em formato inválido."), MaxLength(254, ErrorMessage = "O e-mail deve ter no máximo 254 caracteres.")]
    public string? Email { get; init; }

    [MaxLength(20, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public string? Telefone { get; init; }

    [MaxLength(40, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public string? TipoEnsaio { get; init; }

    public StatusCliente Status { get; init; } = StatusCliente.Ativo;

    [MaxLength(1000, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public string? Observacoes { get; init; }
}

/// <summary>Geração do contrato de um ensaio já agendado.</summary>
public sealed record GerarContratoRequest
{
    [Required(ErrorMessage = "Informe o campo {0}.")] public required long EnsaioId { get; init; }

    /// <summary>Texto do contrato; pode ser ajustado até a assinatura.</summary>
    public string? Conteudo { get; init; }
}

public sealed record AtualizarPerfilRequest
{
    [Required(ErrorMessage = "Informe o campo {0}."), MinLength(2, ErrorMessage = "{0} deve ter ao menos {1} caracteres."), MaxLength(150, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public required string Nome { get; init; }

    [MaxLength(60, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public string? Instagram { get; init; }

    [MaxLength(500, ErrorMessage = "{0} deve ter no máximo {1} caracteres.")]
    public string? Bio { get; init; }
}

public sealed record AlterarSenhaRequest
{
    [Required(ErrorMessage = "Informe o campo {0}.")] public required string SenhaAtual { get; init; }

    [Required(ErrorMessage = "Informe o campo {0}."), MinLength(8, ErrorMessage = "A nova senha deve ter ao menos 8 caracteres.")]
    public required string NovaSenha { get; init; }
}

public sealed record AtualizarDisponibilidadeRequest
{
    [Required(ErrorMessage = "Informe o campo {0}.")]
    public required IReadOnlyList<FaixaDisponibilidade> Faixas { get; init; }
}

public sealed record AlterarStatusEnsaioRequest
{
    /// <summary>Confirmado, Realizado ou Entregue. O cancelamento tem rota própria.</summary>
    [Required(ErrorMessage = "Informe o campo {0}.")]
    public required StatusEnsaio Status { get; init; }
}

/// <summary>Identificadores de todas as imagens do portfólio, na ordem desejada.</summary>
public sealed record ReordenarPortfolioRequest
{
    [Required(ErrorMessage = "Informe o campo {0}.")]
    public required IReadOnlyList<long> Ids { get; init; }
}
