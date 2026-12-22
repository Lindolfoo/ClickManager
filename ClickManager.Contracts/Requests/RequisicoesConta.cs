using System.ComponentModel.DataAnnotations;
using ClickManager.Contracts.Enums;

namespace ClickManager.Contracts.Requests;

/// <summary>Criação de conta pelo próprio fotógrafo (página de cadastro).</summary>
public sealed record RegistrarFotografoRequest
{
    [Required(ErrorMessage = "Informe o nome."), MinLength(3, ErrorMessage = "O nome deve ter ao menos 3 caracteres."),
     MaxLength(150, ErrorMessage = "O nome deve ter no máximo 150 caracteres.")]
    public required string Nome { get; init; }

    [Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail em formato inválido."), MaxLength(254, ErrorMessage = "O e-mail deve ter no máximo 254 caracteres.")]
    public required string Email { get; init; }

    [Required(ErrorMessage = "Informe a senha.")]
    [MinLength(8, ErrorMessage = "A senha deve ter ao menos 8 caracteres.")]
    public required string Senha { get; init; }

    [MaxLength(20, ErrorMessage = "O telefone deve ter no máximo 20 caracteres.")]
    public string? Telefone { get; init; }

    public PlanoAssinatura PlanoAtivo { get; init; } = PlanoAssinatura.Essencial;
}

public sealed record EsqueciSenhaRequest
{
    [Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail em formato inválido."), MaxLength(254, ErrorMessage = "O e-mail deve ter no máximo 254 caracteres.")]
    public required string Email { get; init; }
}

public sealed record RedefinirSenhaRequest
{
    [Required(ErrorMessage = "Link de redefinição inválido.")]
    public required string Token { get; init; }

    [Required(ErrorMessage = "Informe a nova senha.")]
    [MinLength(8, ErrorMessage = "A nova senha deve ter ao menos 8 caracteres.")]
    public required string NovaSenha { get; init; }
}

/// <summary>Exclusão definitiva da conta (LGPD, direito à eliminação).</summary>
public sealed record ExcluirContaRequest
{
    [Required(ErrorMessage = "Digite sua senha para confirmar.")]
    public required string Senha { get; init; }
}

public sealed record AlterarBannerRequest
{
    [Required(ErrorMessage = "Escolha um banner.")]
    public required string Preset { get; init; }
}

/// <summary>Interessado vindo do formulário da página pública (tabela leads).</summary>
public sealed record ContatoRequest
{
    [Required(ErrorMessage = "Informe o nome."), MinLength(3, ErrorMessage = "O nome deve ter ao menos 3 caracteres."),
     MaxLength(150, ErrorMessage = "O nome deve ter no máximo 150 caracteres.")]
    public required string Nome { get; init; }

    [Required(ErrorMessage = "Informe o e-mail.")]
    [EmailAddress(ErrorMessage = "E-mail em formato inválido."), MaxLength(254, ErrorMessage = "O e-mail deve ter no máximo 254 caracteres.")]
    public required string Email { get; init; }

    [MaxLength(20, ErrorMessage = "O telefone deve ter no máximo 20 caracteres.")]
    public string? Telefone { get; init; }

    public PlanoAssinatura? Plano { get; init; }

    [MaxLength(2000, ErrorMessage = "A mensagem deve ter no máximo 2000 caracteres.")]
    public string? Mensagem { get; init; }
}
