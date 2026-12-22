using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClickManager.Mobile.ViewModels;

/// <summary>Opção de um filtro em pílulas, como os filtros do painel web.</summary>
public partial class OpcaoFiltro(string chave, string nome) : ObservableObject
{
    public string Chave { get; } = chave;
    public string Nome { get; } = nome;

    [ObservableProperty] private bool _selecionada;
}

/// <summary>Leitura e escrita de valores em reais, com vírgula ou ponto decimal.</summary>
/// <remarks>
/// O campo de valor é texto, e não número, porque o teclado numérico de parte
/// dos aparelhos Android não oferece vírgula; aceitar os dois separadores evita
/// que "150,00" e "150.00" produzam resultados diferentes.
/// </remarks>
public static class Formatos
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static bool TentarLerValor(string? texto, out decimal valor)
    {
        valor = 0m;
        if (string.IsNullOrWhiteSpace(texto)) return false;

        var limpo = texto.Replace("R$", string.Empty, StringComparison.Ordinal).Trim();

        // Com apenas um separador, ele é tratado como decimal.
        if (!limpo.Contains(',', StringComparison.Ordinal) &&
            limpo.Count(c => c == '.') == 1)
        {
            limpo = limpo.Replace('.', ',');
        }

        return decimal.TryParse(limpo, NumberStyles.Number, PtBr, out valor) && valor >= 0;
    }

    public static string Valor(decimal valor) => valor.ToString("N2", PtBr);

    public static string Iniciais(string? nome)
    {
        var partes = (nome ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return partes.Length switch
        {
            0 => "CM",
            1 => partes[0][..1].ToUpperInvariant(),
            _ => string.Concat(partes[0][..1], partes[^1][..1]).ToUpperInvariant()
        };
    }

    /// <summary>Somente dígitos, para discagem e para o endereço do WhatsApp.</summary>
    public static string Digitos(string? telefone) =>
        new((telefone ?? string.Empty).Where(char.IsDigit).ToArray());
}
