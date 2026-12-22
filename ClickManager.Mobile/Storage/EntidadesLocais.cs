using SQLite;

namespace ClickManager.Mobile.Storage;

/// <summary>Cópia local de um ensaio, usada quando não há conexão.</summary>
[Table("ensaios_cache")]
public sealed class EnsaioLocal
{
    [PrimaryKey] public long Id { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public DateTime DataHora { get; set; }
    public string? Local { get; set; }
    public decimal Valor { get; set; }
    public decimal TotalPago { get; set; }
    public string Status { get; set; } = string.Empty;
    public long ClienteId { get; set; }
    public string ClienteNome { get; set; } = string.Empty;
    public string? ContratoNumero { get; set; }

    /// <summary>Carimbo vindo do servidor; base da resolução de conflito.</summary>
    public DateTime AtualizadoEm { get; set; }
}

[Table("clientes_cache")]
public sealed class ClienteLocal
{
    [PrimaryKey] public long Id { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Telefone { get; set; }
    public string? TipoEnsaio { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime AtualizadoEm { get; set; }
}

/// <summary>Operação aguardando envio ao servidor.</summary>
[Table("fila_operacoes")]
public sealed class OperacaoPendente
{
    [PrimaryKey, AutoIncrement] public int Id { get; set; }

    /// <summary>Caminho relativo do recurso, por exemplo "api/pagamentos".</summary>
    public string Recurso { get; set; } = string.Empty;

    public string Metodo { get; set; } = "POST";

    /// <summary>Corpo serializado da requisição.</summary>
    public string CorpoJson { get; set; } = string.Empty;

    /// <summary>Gerada no momento da ação do usuário, não no envio.</summary>
    public string ChaveIdempotencia { get; set; } = string.Empty;

    public DateTime CriadaEm { get; set; }
    public int Tentativas { get; set; }
    public string? UltimoErro { get; set; }
}
