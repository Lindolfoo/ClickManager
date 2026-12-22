using System.Collections.ObjectModel;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

/// <summary>
/// Galeria do ensaio: envio, consulta, remoção e compartilhamento com o
/// cliente. É a tela que não opera sem conexão (Quadro 21).
/// </summary>
/// <remarks>
/// Aberta a partir de um ensaio, já sabe qual galeria exibir; aberta pelo menu,
/// oferece a escolha do ensaio, como o seletor do painel web.
/// </remarks>
[QueryProperty(nameof(EnsaioId), "EnsaioId")]
public partial class GaleriaViewModel : ViewModelBase
{
    private readonly IGaleriaService _galeria;
    private readonly IEnsaioService _ensaios;
    private readonly IConectividade _conectividade;

    private List<EnsaioResponse> _opcoes = new();

    public ObservableCollection<ImagemGaleriaResponse> Imagens { get; } = new();
    public ObservableCollection<string> NomesEnsaios { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemEnsaio))]
    private long _ensaioId;

    [ObservableProperty] private int _indiceEnsaio = -1;
    [ObservableProperty] private int _enviadas;
    [ObservableProperty] private int _total;
    [ObservableProperty] private string? _mensagemSucesso;
    [ObservableProperty] private bool _galeriaVazia;

    public bool TemEnsaio => EnsaioId > 0;

    public GaleriaViewModel(IGaleriaService galeria, IEnsaioService ensaios,
                            IConectividade conectividade)
    {
        _galeria = galeria;
        _ensaios = ensaios;
        _conectividade = conectividade;
        Titulo = "Galeria do Ensaio";
    }

    partial void OnEnsaioIdChanged(long value) => _ = CarregarImagensAsync();

    partial void OnIndiceEnsaioChanged(int value)
    {
        if (value >= 0 && value < _opcoes.Count)
            EnsaioId = _opcoes[value].Id;
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        _opcoes = (await _ensaios.ObterAgendaAsync())
            .Where(e => e.Status is not StatusEnsaio.Cancelado)
            .OrderByDescending(e => e.DataHora)
            .ToList();

        NomesEnsaios.Clear();
        foreach (var e in _opcoes)
            NomesEnsaios.Add($"{e.DataHora:dd/MM} · {e.Titulo} · {e.ClienteNome}");

        var atual = _opcoes.FindIndex(e => e.Id == EnsaioId);
        if (atual >= 0) IndiceEnsaio = atual;

        await CarregarImagensAsync();
    }

    private async Task CarregarImagensAsync()
    {
        if (EnsaioId <= 0) return;

        LimparErro();
        var resultado = await _galeria.ListarAsync(EnsaioId);
        ModoOffline = resultado.SemConexao;

        Imagens.Clear();
        if (resultado is { Sucesso: true, Dados: not null })
        {
            foreach (var i in resultado.Dados.OrderBy(i => i.Ordem))
                Imagens.Add(i);
        }
        else if (!resultado.SemConexao)
        {
            MensagemErro = resultado.Erro;
        }

        GaleriaVazia = Imagens.Count == 0;
    }

    [RelayCommand]
    private async Task SelecionarEEnviarAsync()
    {
        LimparErro();
        MensagemSucesso = null;

        if (EnsaioId <= 0)
        {
            MensagemErro = "Escolha primeiro o ensaio da galeria.";
            return;
        }

        // Verificação antes da seleção: o fotógrafo não escolhe vinte imagens
        // para só então descobrir que nada pode ser enviado.
        if (!_conectividade.TemConexao)
        {
            ModoOffline = true;
            MensagemErro = "O envio de imagens exige conexão com a internet.";
            return;
        }

        ModoOffline = false;
        var imagens = (await FilePicker.Default.PickMultipleAsync(new PickOptions
        {
            PickerTitle = "Selecione as imagens do ensaio",
            FileTypes = FilePickerFileType.Images
        }))?.Where(i => i is not null).ToList();

        if (imagens is null || imagens.Count == 0)
            return;

        Total = imagens.Count;
        Enviadas = 0;
        Carregando = true;

        try
        {
            // Uma imagem por vez: o envio paralelo competiria pela mesma banda
            // e, sob rede móvel fraca, terminaria com todas pela metade.
            foreach (var imagem in imagens)
            {
                var resultado = await _galeria.EnviarAsync(EnsaioId, imagem!);

                if (!resultado.Sucesso)
                {
                    ModoOffline = resultado.SemConexao;
                    MensagemErro = $"{Enviadas} de {Total} enviadas. {resultado.Erro}";
                    return;
                }

                Enviadas++;
            }

            MensagemSucesso = Total == 1
                ? "Imagem enviada. O processamento continua no servidor."
                : $"{Total} imagens enviadas. O processamento continua no servidor.";
        }
        finally
        {
            Carregando = false;
        }

        // As miniaturas aparecem conforme o servidor conclui o processamento.
        await CarregarImagensAsync();
    }

    [RelayCommand]
    private async Task RemoverAsync(ImagemGaleriaResponse? imagem)
    {
        if (imagem is null) return;

        var confirmado = await Shell.Current.DisplayAlertAsync(
            "Remover imagem",
            "A imagem deixará de aparecer na galeria do cliente. Deseja continuar?",
            "Remover", "Voltar");

        if (!confirmado) return;

        var resultado = await _galeria.RemoverAsync(imagem.Id);
        if (resultado.Sucesso)
        {
            Imagens.Remove(imagem);
            GaleriaVazia = Imagens.Count == 0;
        }
        else
        {
            MensagemErro = resultado.Erro;
        }
    }

    /// <summary>
    /// Entrega ao cliente: o endereço assinado vai para a folha de
    /// compartilhamento do sistema, de onde o fotógrafo escolhe WhatsApp,
    /// e-mail ou qualquer outro aplicativo instalado.
    /// </summary>
    [RelayCommand]
    private async Task CompartilharAsync()
    {
        LimparErro();
        if (EnsaioId <= 0) return;

        var resultado = await _galeria.ObterLinkAsync(EnsaioId);
        if (resultado is not { Sucesso: true, Dados: not null })
        {
            MensagemErro = resultado.Erro;
            return;
        }

        var ensaio = _opcoes.FirstOrDefault(e => e.Id == EnsaioId);
        await Share.Default.RequestAsync(new ShareTextRequest
        {
            Title = "Compartilhar galeria",
            Text = ensaio is null
                ? $"Sua galeria está pronta. Disponível até {resultado.Dados.ExpiraEm:dd/MM/yyyy}."
                : $"{ensaio.ClienteNome}, as fotos de {ensaio.Titulo} estão prontas. " +
                  $"Disponível até {resultado.Dados.ExpiraEm:dd/MM/yyyy}.",
            Uri = resultado.Dados.Url
        });
    }
}
