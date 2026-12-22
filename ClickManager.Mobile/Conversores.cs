using System.Globalization;
using ClickManager.Contracts.Enums;

namespace ClickManager.Mobile;

/// <summary>Inverte um valor lógico (senha oculta quando "mostrar" está desligado).</summary>
public sealed class InverterBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;
}

/// <summary>
/// Cor do selo de situação, nas mesmas famílias do painel web: concluído em
/// verde, em andamento em âmbar, encerrado sem sucesso em vermelho e estado
/// inicial em roxo. A situação é sempre escrita no selo; a cor só reforça.
/// </summary>
/// <remarks>O parâmetro escolhe a parte do selo: "fundo" ou "texto".</remarks>
public sealed class SeloCorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var familia = value switch
        {
            StatusPagamento.Pago or StatusEnsaio.Confirmado or StatusEnsaio.Entregue
                or StatusContrato.Assinado or StatusCliente.Ativo => "Sucesso",
            StatusPagamento.Parcial or StatusPagamento.Pendente
                or StatusContrato.Pendente => "Aviso",
            StatusPagamento.Estornado or StatusEnsaio.Cancelado
                or StatusContrato.Cancelado or StatusCliente.Arquivado => "Perigo",
            _ => "Neutro"
        };

        var chave = familia + (parameter as string == "fundo" ? "Fundo" : string.Empty);
        if (Application.Current?.RequestedTheme == AppTheme.Dark)
            chave += "Escuro";

        return Application.Current?.Resources.TryGetValue(chave, out var cor) == true
            ? cor
            : Colors.Transparent;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Rótulo legível de enumerações cujo nome técnico não serve à tela.</summary>
public sealed class RotuloConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value switch
        {
            MetodoPagamento.Pix => "Pix",
            MetodoPagamento.CartaoCredito => "Cartão de crédito",
            MetodoPagamento.CartaoDebito => "Cartão de débito",
            MetodoPagamento.Dinheiro => "Dinheiro",
            MetodoPagamento.Transferencia => "Transferência",
            MetodoPagamento.Boleto => "Boleto",
            PlanoAssinatura.Estudio => "Estúdio",
            null => string.Empty,
            _ => value.ToString()
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
