using System.Globalization;

namespace ClickManager.Api.Infra;

/// <summary>Grava e remove arquivos enviados, sempre dentro da pasta de armazenamento.</summary>
public interface IArmazenamento
{
    string Raiz { get; }

    /// <summary>Grava o conteúdo com nome gerado pelo servidor e devolve nome e tamanho.</summary>
    Task<(string NomeArquivo, long Tamanho)> GravarAsync(
        string area, long dono, Stream conteudo, string extensao, CancellationToken ct);

    void Remover(string area, long dono, string nomeArquivo);

    /// <summary>Remove a pasta inteira de um dono (exclusão de conta ou de ensaio).</summary>
    void RemoverPasta(string area, long dono);

    /// <summary>Endereço relativo pelo qual o arquivo é servido.</summary>
    static string Url(string area, long dono, string nomeArquivo) =>
        string.Create(CultureInfo.InvariantCulture, $"/{area}/{dono}/{nomeArquivo}");
}

public sealed class Armazenamento(IWebHostEnvironment ambiente) : IArmazenamento
{
    public const string Galerias = "galerias";
    public const string Portfolio = "portfolio";
    public const string Perfil = "perfil";

    public static readonly string[] Areas = [Galerias, Portfolio, Perfil];

    public static readonly string[] ExtensoesImagem = [".jpg", ".jpeg", ".png", ".heic", ".webp"];

    public string Raiz { get; } = Path.Combine(ambiente.ContentRootPath, "armazenamento");

    public async Task<(string NomeArquivo, long Tamanho)> GravarAsync(
        string area, long dono, Stream conteudo, string extensao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(conteudo);

        // O nome enviado pelo cliente nunca compõe o caminho: impede que um
        // nome como "../../x" escreva fora da pasta de armazenamento.
        var nome = $"{Guid.NewGuid():N}{extensao}";
        var pasta = Pasta(area, dono);
        Directory.CreateDirectory(pasta);

        var caminho = Path.Combine(pasta, nome);
        await using var destino = File.Create(caminho);
        await conteudo.CopyToAsync(destino, ct);

        return (nome, destino.Length);
    }

    public void Remover(string area, long dono, string nomeArquivo)
    {
        // Path.GetFileName descarta qualquer componente de diretório.
        var caminho = Path.Combine(Pasta(area, dono), Path.GetFileName(nomeArquivo));
        if (File.Exists(caminho))
            File.Delete(caminho);
    }

    public void RemoverPasta(string area, long dono)
    {
        var pasta = Pasta(area, dono);
        if (Directory.Exists(pasta))
            Directory.Delete(pasta, recursive: true);
    }

    private string Pasta(string area, long dono)
    {
        if (area is not (Galerias or Portfolio or Perfil))
            throw new ArgumentException("Área de armazenamento desconhecida.", nameof(area));

        return Path.Combine(Raiz, area, dono.ToString(CultureInfo.InvariantCulture));
    }
}
