using System.Collections.ObjectModel;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using ClickManager.Mobile.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClickManager.Mobile.ViewModels;

// ───────────────────────────────────────────────────────────── Portfólio
/// <summary>Vitrine pública: as fotos que o cliente em potencial vê antes de contratar.</summary>
public partial class PortfolioViewModel : ViewModelBase
{
    private readonly IPortfolioService _portfolio;
    private readonly IConectividade _conectividade;

    public ObservableCollection<PortfolioImagemResponse> Imagens { get; } = new();

    [ObservableProperty] private bool _vazio;
    [ObservableProperty] private string? _mensagemSucesso;

    public PortfolioViewModel(IPortfolioService portfolio, IConectividade conectividade)
    {
        _portfolio = portfolio;
        _conectividade = conectividade;
        Titulo = "Portfólio";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        Carregando = true;
        LimparErro();

        try
        {
            var resultado = await _portfolio.ListarAsync();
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

            Vazio = Imagens.Count == 0;
        }
        finally
        {
            Carregando = false;
        }
    }

    [RelayCommand]
    private async Task EnviarAsync()
    {
        LimparErro();
        MensagemSucesso = null;

        if (!_conectividade.TemConexao)
        {
            ModoOffline = true;
            MensagemErro = "O envio de imagens exige conexão com a internet.";
            return;
        }

        var imagens = (await FilePicker.Default.PickMultipleAsync(new PickOptions
        {
            PickerTitle = "Selecione as imagens do portfólio",
            FileTypes = FilePickerFileType.Images
        }))?.Where(i => i is not null).ToList();

        if (imagens is null || imagens.Count == 0) return;

        Carregando = true;
        var enviadas = 0;
        try
        {
            foreach (var imagem in imagens)
            {
                var resultado = await _portfolio.EnviarAsync(imagem!);
                if (!resultado.Sucesso)
                {
                    MensagemErro = $"{enviadas} de {imagens.Count} enviadas. {resultado.Erro}";
                    break;
                }

                enviadas++;
            }
        }
        finally
        {
            Carregando = false;
        }

        if (enviadas > 0)
        {
            MensagemSucesso = enviadas == 1 ? "Imagem publicada." : $"{enviadas} imagens publicadas.";
            await CarregarAsync();
        }
    }

    [RelayCommand]
    private async Task RemoverAsync(PortfolioImagemResponse? imagem)
    {
        if (imagem is null) return;

        var confirmado = await Shell.Current.DisplayAlertAsync(
            "Remover do portfólio",
            "A imagem deixará de aparecer na sua página pública. Deseja continuar?",
            "Remover", "Voltar");

        if (!confirmado) return;

        var resultado = await _portfolio.RemoverAsync(imagem.Id);
        if (resultado.Sucesso)
        {
            Imagens.Remove(imagem);
            Vazio = Imagens.Count == 0;
        }
        else
        {
            MensagemErro = resultado.Erro;
        }
    }
}

// ──────────────────────────────────────────────────────── Disponibilidade
/// <summary>Um dia da semana em edição: ativo ou não, com início e fim do atendimento.</summary>
public partial class DiaEditavel(DayOfWeek dia, string nome) : ObservableObject
{
    public DayOfWeek Dia { get; } = dia;
    public string Nome { get; } = nome;

    [ObservableProperty] private bool _ativo;
    [ObservableProperty] private TimeSpan _inicio = new(9, 0, 0);
    [ObservableProperty] private TimeSpan _fim = new(18, 0, 0);
}

/// <summary>
/// Dias e horários de trabalho, os mesmos que o painel web chama de
/// disponibilidade e que definem os horários oferecidos ao cliente.
/// </summary>
/// <remarks>
/// A tela edita uma faixa por dia, o caso de uso comum. Faixas adicionais de
/// um mesmo dia, criadas no painel, são preservadas sem alteração na gravação.
/// </remarks>
public partial class DisponibilidadeViewModel : ViewModelBase
{
    private readonly IDisponibilidadeService _disponibilidade;
    private List<FaixaDisponibilidade> _extras = new();

    public ObservableCollection<DiaEditavel> Dias { get; } =
    [
        new(DayOfWeek.Monday, "Segunda-feira"),
        new(DayOfWeek.Tuesday, "Terça-feira"),
        new(DayOfWeek.Wednesday, "Quarta-feira"),
        new(DayOfWeek.Thursday, "Quinta-feira"),
        new(DayOfWeek.Friday, "Sexta-feira"),
        new(DayOfWeek.Saturday, "Sábado"),
        new(DayOfWeek.Sunday, "Domingo")
    ];

    [ObservableProperty] private string? _mensagemSucesso;

    public DisponibilidadeViewModel(IDisponibilidadeService disponibilidade)
    {
        _disponibilidade = disponibilidade;
        Titulo = "Disponibilidade";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        Carregando = true;
        LimparErro();
        MensagemSucesso = null;

        try
        {
            var resultado = await _disponibilidade.ObterAsync();
            ModoOffline = resultado.SemConexao;

            if (resultado is not { Sucesso: true, Dados: not null })
            {
                MensagemErro = resultado.SemConexao
                    ? "Sem conexão. A disponibilidade é consultada no servidor."
                    : resultado.Erro;
                return;
            }

            Aplicar(resultado.Dados.Faixas);
        }
        finally
        {
            Carregando = false;
        }
    }

    private void Aplicar(IReadOnlyList<FaixaDisponibilidade> faixas)
    {
        _extras = new();

        foreach (var dia in Dias)
        {
            var doDia = faixas.Where(f => f.Dia == dia.Dia).OrderBy(f => f.Inicio).ToList();

            if (doDia.Count == 0)
            {
                // Sem configuração: dias úteis ativos, fim de semana fora da agenda.
                dia.Ativo = dia.Dia is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
                continue;
            }

            dia.Ativo = doDia[0].Ativo;
            dia.Inicio = doDia[0].Inicio.ToTimeSpan();
            dia.Fim = doDia[0].Fim.ToTimeSpan();
            _extras.AddRange(doDia.Skip(1));
        }
    }

    [RelayCommand]
    private async Task SalvarAsync()
    {
        LimparErro();
        MensagemSucesso = null;

        var invalido = Dias.FirstOrDefault(d => d.Ativo && d.Fim <= d.Inicio);
        if (invalido is not null)
        {
            MensagemErro = $"{invalido.Nome}: o fim do atendimento precisa ser depois do início.";
            return;
        }

        var faixas = Dias.Select(d => new FaixaDisponibilidade
        {
            Dia = d.Dia,
            Inicio = TimeOnly.FromTimeSpan(d.Inicio),
            Fim = TimeOnly.FromTimeSpan(d.Fim),
            Ativo = d.Ativo
        }).Concat(_extras).ToList();

        Carregando = true;
        try
        {
            var resultado = await _disponibilidade.SalvarAsync(faixas);
            if (resultado.Sucesso)
                MensagemSucesso = "Disponibilidade salva. Os novos horários já valem para o cliente.";
            else
                MensagemErro = resultado.SemConexao
                    ? "Salvar a disponibilidade exige conexão com a internet."
                    : resultado.Erro;
        }
        finally
        {
            Carregando = false;
        }
    }
}

// ───────────────────────────────────────────────────────────────── Perfil
/// <summary>Dados do fotógrafo e troca de senha, como em Configurações no painel.</summary>
public partial class PerfilViewModel : ViewModelBase
{
    private readonly IPerfilService _perfil;

    [ObservableProperty] private string _nome = string.Empty;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string? _instagram;
    [ObservableProperty] private string? _bio;
    [ObservableProperty] private string _plano = string.Empty;
    [ObservableProperty] private string _senhaAtual = string.Empty;
    [ObservableProperty] private string _novaSenha = string.Empty;
    [ObservableProperty] private string _confirmacao = string.Empty;
    [ObservableProperty] private string? _mensagemSucesso;

    public PerfilViewModel(IPerfilService perfil)
    {
        _perfil = perfil;
        Titulo = "Meu perfil";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        Carregando = true;
        LimparErro();

        try
        {
            var resultado = await _perfil.ObterAsync();
            ModoOffline = resultado.SemConexao;

            if (resultado is { Sucesso: true, Dados: not null })
            {
                Nome = resultado.Dados.Nome;
                Email = resultado.Dados.Email;
                Instagram = resultado.Dados.Instagram;
                Bio = resultado.Dados.Bio;
                Plano = resultado.Dados.PlanoAtivo is Contracts.Enums.PlanoAssinatura.Estudio
                    ? "Estúdio"
                    : resultado.Dados.PlanoAtivo.ToString();
            }
            else
            {
                MensagemErro = resultado.SemConexao
                    ? "Sem conexão. O perfil é consultado no servidor."
                    : resultado.Erro;
            }
        }
        finally
        {
            Carregando = false;
        }
    }

    [RelayCommand]
    private async Task SalvarPerfilAsync()
    {
        LimparErro();
        MensagemSucesso = null;

        if (Nome.Trim().Length < 2)
        {
            MensagemErro = "Informe o seu nome.";
            return;
        }

        var resultado = await _perfil.AtualizarAsync(new AtualizarPerfilRequest
        {
            Nome = Nome.Trim(),
            Instagram = string.IsNullOrWhiteSpace(Instagram) ? null : Instagram.Trim(),
            Bio = string.IsNullOrWhiteSpace(Bio) ? null : Bio.Trim()
        });

        if (resultado.Sucesso)
            MensagemSucesso = "Perfil atualizado.";
        else
            MensagemErro = resultado.Erro;
    }

    [RelayCommand]
    private async Task AlterarSenhaAsync()
    {
        LimparErro();
        MensagemSucesso = null;

        if (NovaSenha.Length < 8)
        {
            MensagemErro = "A nova senha deve ter ao menos 8 caracteres.";
            return;
        }

        if (NovaSenha != Confirmacao)
        {
            MensagemErro = "A confirmação não confere com a nova senha.";
            return;
        }

        var resultado = await _perfil.AlterarSenhaAsync(new AlterarSenhaRequest
        {
            SenhaAtual = SenhaAtual,
            NovaSenha = NovaSenha
        });

        // As senhas são apagadas da memória da tela em qualquer desfecho.
        SenhaAtual = NovaSenha = Confirmacao = string.Empty;

        if (resultado.Sucesso)
            MensagemSucesso = "Senha alterada. Os outros aparelhos foram desconectados.";
        else
            MensagemErro = resultado.Erro;
    }
}

// ─────────────────────────────────────────────────────────────────── Mais
/// <summary>
/// Aba "Mais": reúne as telas do painel que não cabem na barra inferior,
/// a preferência de tema e a saída da conta.
/// </summary>
public partial class MaisViewModel : ViewModelBase
{
    private readonly IAutenticacaoService _autenticacao;
    private readonly ITemaService _tema;
    private bool _carregandoTema;

    [ObservableProperty] private string _nome = "Fotógrafo";
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _iniciais = "CM";
    [ObservableProperty] private int _indiceTema;

    public IReadOnlyList<string> OpcoesTema { get; } = ["Seguir o sistema", "Claro", "Escuro"];

    public MaisViewModel(IAutenticacaoService autenticacao, ITemaService tema)
    {
        _autenticacao = autenticacao;
        _tema = tema;
        Titulo = "Mais";
    }

    [RelayCommand]
    private async Task CarregarAsync()
    {
        var fotografo = await _autenticacao.ObterFotografoAsync();
        Nome = fotografo?.Nome ?? "Fotógrafo";
        Email = fotografo?.Email ?? string.Empty;
        Iniciais = Formatos.Iniciais(fotografo?.Nome);

        _carregandoTema = true;
        IndiceTema = _tema.Atual switch
        {
            AppTheme.Light => 1,
            AppTheme.Dark => 2,
            _ => 0
        };
        _carregandoTema = false;
    }

    partial void OnIndiceTemaChanged(int value)
    {
        if (_carregandoTema) return;

        _tema.Aplicar(value switch
        {
            1 => AppTheme.Light,
            2 => AppTheme.Dark,
            _ => AppTheme.Unspecified
        });
    }

    [RelayCommand]
    private Task AbrirAsync(string? rota) =>
        string.IsNullOrWhiteSpace(rota) ? Task.CompletedTask : Shell.Current.GoToAsync(rota);

    [RelayCommand]
    private async Task SairAsync()
    {
        var confirmado = await Shell.Current.DisplayAlertAsync(
            "Sair da conta",
            "Os dados guardados no aparelho serão apagados. Operações ainda não enviadas serão perdidas.",
            "Sair", "Voltar");

        if (confirmado)
            await _autenticacao.SairAsync();
    }
}
