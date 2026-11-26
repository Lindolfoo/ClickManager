using ClickManager.Contracts.Enums;

namespace ClickManager.Api.Domain;

/// <summary>
/// Assinante da plataforma e raiz do isolamento de dados.
/// </summary>
/// <remarks>
/// Toda consulta do sistema filtra por esta entidade. O identificador do
/// fotógrafo nunca é lido da requisição: ele vem da declaração contida no
/// token, conforme descrito na seção de segurança. O resumo da senha fica
/// isolado nesta classe e não tem correspondente em nenhum objeto de resposta.
/// </remarks>
public sealed class Fotografo
{
    private readonly List<Cliente> _clientes = [];
    private readonly List<Ensaio> _ensaios = [];

    public long Id { get; private set; }
    public string Nome { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string SenhaHash { get; private set; } = string.Empty;
    public string? Telefone { get; private set; }
    public string? Instagram { get; private set; }
    public string? Bio { get; private set; }
    public PlanoAssinatura PlanoAtivo { get; private set; }
    public int ExpiracaoGaleriaDias { get; private set; }
    public string? FotoUrl { get; private set; }
    public string BannerPreset { get; private set; } = "flores";
    public string? BannerUrl { get; private set; }
    public string? TokenResetHash { get; private set; }
    public DateTimeOffset? TokenResetExpiraEm { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }
    public DateTimeOffset AtualizadoEm { get; private set; }

    public IReadOnlyList<Cliente> Clientes => _clientes.AsReadOnly();
    public IReadOnlyList<Ensaio> Ensaios => _ensaios.AsReadOnly();

    private Fotografo() { }

    public Fotografo(string nome, string email, string senhaHash,
                     PlanoAssinatura plano = PlanoAssinatura.Essencial,
                     int expiracaoGaleriaDias = 30, string? telefone = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(senhaHash);
        ArgumentOutOfRangeException.ThrowIfLessThan(expiracaoGaleriaDias, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(expiracaoGaleriaDias, 365);

        Nome = nome;
        Email = email;
        SenhaHash = senhaHash;
        Telefone = telefone;
        PlanoAtivo = plano;
        ExpiracaoGaleriaDias = expiracaoGaleriaDias;
        CriadoEm = DateTimeOffset.UtcNow;
        AtualizadoEm = CriadoEm;
    }

    public void AtualizarPerfil(string nome, string? instagram, string? bio)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);

        if (nome.Trim().Length < 3)
            throw new ArgumentException("O nome exige ao menos três caracteres.", nameof(nome));

        Nome = nome.Trim();
        Instagram = string.IsNullOrWhiteSpace(instagram) ? null : instagram.Trim();
        Bio = string.IsNullOrWhiteSpace(bio) ? null : bio.Trim();
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    /// <summary>Recebe o resumo já calculado: o domínio nunca vê a senha em texto claro.</summary>
    public void TrocarSenha(string novoResumo)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novoResumo);
        SenhaHash = novoResumo;

        // Senha trocada invalida qualquer pedido de redefinição em aberto.
        TokenResetHash = null;
        TokenResetExpiraEm = null;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    /// <summary>Guarda só o resumo do token enviado por e-mail, com validade.</summary>
    public void RegistrarPedidoRedefinicao(string resumoToken, DateTimeOffset expiraEm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resumoToken);
        TokenResetHash = resumoToken;
        TokenResetExpiraEm = expiraEm;
    }

    public void DefinirFoto(string? url)
    {
        FotoUrl = url;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    public static readonly IReadOnlySet<string> PresetsBanner =
        new HashSet<string>(StringComparer.Ordinal) { "flores", "ceu", "vintage", "estrelas" };

    public void EscolherBannerPreset(string preset)
    {
        if (!PresetsBanner.Contains(preset))
            throw new ArgumentException("Banner inválido.", nameof(preset));

        BannerPreset = preset;
        BannerUrl = null;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    public void DefinirBannerImagem(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        BannerPreset = "custom";
        BannerUrl = url;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// Cliente atendido por um fotógrafo.
/// </summary>
/// <remarks>
/// A unicidade do endereço eletrônico é por fotógrafo, e não global: o mesmo
/// cliente pode ser atendido por profissionais diferentes, e a restrição do
/// banco reflete exatamente essa regra.
/// </remarks>
public sealed class Cliente
{
    public long Id { get; private set; }
    public long FotografoId { get; private set; }
    public string Nome { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? Telefone { get; private set; }
    public string? TipoEnsaio { get; private set; }
    public StatusCliente Status { get; private set; }
    public string? Observacoes { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }
    public DateTimeOffset AtualizadoEm { get; private set; }

    private Cliente() { }

    public Cliente(long fotografoId, string nome, string? email = null,
                   string? telefone = null, string? tipoEnsaio = null,
                   string? observacoes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fotografoId);

        if (nome.Trim().Length < 2)
            throw new ArgumentException("O nome do cliente exige ao menos dois caracteres.",
                                        nameof(nome));

        FotografoId = fotografoId;
        Nome = nome;
        Email = email;
        Telefone = telefone;
        TipoEnsaio = tipoEnsaio;
        Observacoes = observacoes;
        Status = StatusCliente.Ativo;
        CriadoEm = DateTimeOffset.UtcNow;
        AtualizadoEm = CriadoEm;
    }

    public void Atualizar(string nome, string? email, string? telefone,
                          string? tipoEnsaio, StatusCliente status, string? observacoes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);

        if (nome.Trim().Length < 2)
            throw new ArgumentException("O nome do cliente exige ao menos dois caracteres.",
                                        nameof(nome));

        Nome = nome.Trim();
        Email = email;
        Telefone = telefone;
        TipoEnsaio = tipoEnsaio;
        Status = status;
        Observacoes = observacoes;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    public void Arquivar()
    {
        Status = StatusCliente.Arquivado;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// Contrato gerado para um ensaio, em cardinalidade um para um.
/// </summary>
/// <remarks>
/// A data de assinatura e a situação não podem divergir: um contrato assinado
/// sem data, ou com data sem estar assinado, é estado inválido. A regra está
/// declarada tanto aqui quanto como restrição de verificação no banco, de modo
/// que escritas feitas por fora da aplicação também sejam recusadas.
/// </remarks>
public sealed class Contrato
{
    public long Id { get; private set; }
    public long EnsaioId { get; private set; }
    public string Numero { get; private set; } = string.Empty;
    public string? Conteudo { get; private set; }
    public StatusContrato Status { get; private set; }
    public DateTimeOffset? DataAssinatura { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }

    private Contrato() { }

    public Contrato(long ensaioId, string numero, string? conteudo = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(numero);

        EnsaioId = ensaioId;
        Numero = numero;
        Conteudo = conteudo;
        Status = StatusContrato.Pendente;
        CriadoEm = DateTimeOffset.UtcNow;
    }

    public void Assinar()
    {
        if (Status is not StatusContrato.Pendente)
            throw new InvalidOperationException(
                $"Contrato em {Status} não pode ser assinado.");

        Status = StatusContrato.Assinado;
        DataAssinatura = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Conteúdo de contrato assinado é imutável: alterá-lo descaracterizaria o
    /// documento que as partes aceitaram.
    /// </summary>
    /// <summary>Contrato pendente acompanha o cancelamento do ensaio; assinado é preservado.</summary>
    public void CancelarSePendente()
    {
        if (Status is StatusContrato.Pendente)
            Status = StatusContrato.Cancelado;
    }

    public void AlterarConteudo(string? conteudo)
    {
        if (Status is StatusContrato.Assinado)
            throw new InvalidOperationException(
                "Não é permitido alterar o conteúdo de contrato já assinado.");

        Conteudo = conteudo;
    }
}

/// <summary>
/// Imagem entregue na galeria de um ensaio.
/// </summary>
/// <remarks>
/// O texto alternativo é propriedade da entidade, e não enfeite de interface:
/// é o que permite que a galeria seja percorrida por leitor de tela, requisito
/// de acessibilidade assumido no capítulo de responsabilidade social.
/// </remarks>
public sealed class ImagemGaleria
{
    public long Id { get; private set; }
    public long EnsaioId { get; private set; }
    public string NomeArquivo { get; private set; } = string.Empty;
    public string Url { get; private set; } = string.Empty;
    public int Ordem { get; private set; }
    public long? TamanhoBytes { get; private set; }
    public string? TextoAlt { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }

    private ImagemGaleria() { }

    public ImagemGaleria(long ensaioId, string nomeArquivo, string url,
                         int ordem = 0, long? tamanhoBytes = null,
                         string? textoAlt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nomeArquivo);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentOutOfRangeException.ThrowIfNegative(ordem);

        if (tamanhoBytes is <= 0)
            throw new ArgumentOutOfRangeException(nameof(tamanhoBytes),
                "O tamanho informado deve ser positivo.");

        EnsaioId = ensaioId;
        NomeArquivo = nomeArquivo;
        Url = url;
        Ordem = ordem;
        TamanhoBytes = tamanhoBytes;
        TextoAlt = textoAlt;
        CriadoEm = DateTimeOffset.UtcNow;
    }
}

/// <summary>Interessado registrado pelo formulário da página pública.</summary>
public sealed class Lead
{
    public long Id { get; private set; }
    public string Nome { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string? Telefone { get; private set; }
    public PlanoAssinatura? Plano { get; private set; }
    public string? Mensagem { get; private set; }
    public bool Convertido { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }

    private Lead() { }

    public Lead(string nome, string email, string? telefone, PlanoAssinatura? plano, string? mensagem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        Nome = nome.Trim();
        Email = email.Trim();
        Telefone = telefone;
        Plano = plano;
        Mensagem = mensagem;
        CriadoEm = DateTimeOffset.UtcNow;
    }
}
