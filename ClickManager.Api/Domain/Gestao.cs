namespace ClickManager.Api.Domain;

/// <summary>
/// Faixa semanal em que o fotógrafo aceita ensaios. A sobreposição de faixas
/// no mesmo dia é recusada aqui e, de novo, pelo gatilho do banco.
/// </summary>
public sealed class Disponibilidade
{
    public long Id { get; private set; }
    public long FotografoId { get; private set; }
    public DayOfWeek DiaSemana { get; private set; }
    public TimeOnly HoraInicio { get; private set; }
    public TimeOnly HoraFim { get; private set; }
    public bool Ativo { get; private set; }

    private Disponibilidade() { }

    public Disponibilidade(long fotografoId, DayOfWeek diaSemana,
                           TimeOnly horaInicio, TimeOnly horaFim, bool ativo = true)
    {
        if (horaFim <= horaInicio)
            throw new ArgumentException("O fim da faixa deve ser posterior ao início.", nameof(horaFim));

        FotografoId = fotografoId;
        DiaSemana = diaSemana;
        HoraInicio = horaInicio;
        HoraFim = horaFim;
        Ativo = ativo;
    }
}

/// <summary>Imagem pública do portfólio do fotógrafo.</summary>
public sealed class ImagemPortfolio
{
    public long Id { get; private set; }
    public long FotografoId { get; private set; }
    public string NomeArquivo { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public int Ordem { get; private set; }
    public long? TamanhoBytes { get; private set; }
    public string? TextoAlt { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }

    private ImagemPortfolio() { }

    public ImagemPortfolio(long fotografoId, string nomeArquivo, string url,
                           int ordem, long? tamanhoBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nomeArquivo);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentOutOfRangeException.ThrowIfNegative(ordem);

        FotografoId = fotografoId;
        NomeArquivo = nomeArquivo;
        Url = url;
        Ordem = ordem;
        TamanhoBytes = tamanhoBytes is > 0 ? tamanhoBytes : null;
        CriadoEm = DateTimeOffset.UtcNow;
    }

    public void DefinirOrdem(int ordem)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ordem);
        Ordem = ordem;
    }
}
