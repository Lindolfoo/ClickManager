using ClickManager.Contracts.Enums;

namespace ClickManager.Api.Domain;

/// <summary>
/// Entidade central do domínio. A coleção de pagamentos é privada e a situação
/// financeira é derivada: não existe campo que possa divergir da soma real.
/// </summary>
public sealed class Ensaio
{
    private readonly List<Pagamento> _pagamentos = [];

    public long Id { get; private set; }
    public long FotografoId { get; private set; }
    public long ClienteId { get; private set; }
    public string Titulo { get; private set; } = string.Empty;
    public DateTimeOffset DataHora { get; private set; }
    public int DuracaoMinutos { get; private set; }
    public string? Local { get; private set; }
    public decimal Valor { get; private set; }
    public StatusEnsaio Status { get; private set; }
    public string? MotivoCancelamento { get; private set; }
    public string? GaleriaToken { get; private set; }
    public DateTimeOffset? GaleriaTokenExpiraEm { get; private set; }
    public DateTimeOffset AtualizadoEm { get; private set; }

    public IReadOnlyList<Pagamento> Pagamentos => _pagamentos.AsReadOnly();

    /// <summary>
    /// Cliente do ensaio. A navegação existe para que a projeção da agenda
    /// obtenha o nome em uma única consulta, em vez de uma por linha.
    /// </summary>
    public Cliente Cliente { get; private set; } = null!;

    /// <summary>
    /// Contrato do ensaio, em cardinalidade um para um. É anulável porque o
    /// contrato é gerado depois do agendamento, e não junto com ele.
    /// </summary>
    public Contrato? Contrato { get; private set; }

    public decimal TotalPago =>
        _pagamentos.Where(p => p.Status is StatusPagamento.Pago).Sum(p => p.Valor);

    public decimal SaldoDevedor => Valor - TotalPago;

    // Construtor privado exigido pelo mapeamento objeto-relacional.
    private Ensaio() { }

    public Ensaio(long fotografoId, long clienteId, string titulo,
                  DateTimeOffset dataHora, int duracaoMinutos,
                  string? local, decimal valor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(titulo);
        ArgumentOutOfRangeException.ThrowIfNegative(valor);
        ArgumentOutOfRangeException.ThrowIfLessThan(duracaoMinutos, 15);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(duracaoMinutos, 1440);

        FotografoId = fotografoId;
        ClienteId = clienteId;
        Titulo = titulo;
        DataHora = dataHora;
        DuracaoMinutos = duracaoMinutos;
        Local = local;
        Valor = valor;
        Status = StatusEnsaio.Agendado;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Situação financeira classificada por expressão switch com padrões
    /// relacionais. O braço de descarte garante exaustividade: nenhuma entrada
    /// fica sem resposta definida.
    /// </summary>
    public StatusPagamento SituacaoFinanceira => TotalPago switch
    {
        0                            => StatusPagamento.Pendente,
        var pago when pago < Valor   => StatusPagamento.Parcial,
        var pago when pago == Valor  => StatusPagamento.Pago,
        _                            => StatusPagamento.Pago
    };

    /// <summary>
    /// Transição de estado validada por padrão de tupla. Cada par de origem e
    /// destino permitido é declarado explicitamente; o que não estiver na lista
    /// é recusado, em vez de permitido por omissão.
    /// </summary>
    public bool PodeTransitarPara(StatusEnsaio destino) => (Status, destino) switch
    {
        (StatusEnsaio.Agendado,   StatusEnsaio.Confirmado) => true,
        (StatusEnsaio.Agendado,   StatusEnsaio.Cancelado)  => true,
        (StatusEnsaio.Confirmado, StatusEnsaio.Realizado)  => true,
        (StatusEnsaio.Confirmado, StatusEnsaio.Cancelado)  => true,
        (StatusEnsaio.Realizado,  StatusEnsaio.Entregue)   => true,
        _                                                  => false
    };

    public void Confirmar()
    {
        if (!PodeTransitarPara(StatusEnsaio.Confirmado))
            throw new InvalidOperationException(
                $"Ensaio em {Status} não pode ser confirmado.");

        Status = StatusEnsaio.Confirmado;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    public void Cancelar(string? motivo)
    {
        if (!PodeTransitarPara(StatusEnsaio.Cancelado))
            throw new InvalidOperationException(
                $"Ensaio em {Status} não pode ser cancelado.");

        // Padrão de propriedade combinado com condição temporal.
        var prazoCurto = DataHora - DateTimeOffset.UtcNow < TimeSpan.FromHours(24);

        if (prazoCurto && motivo is not { Length: >= 10 })
            throw new InvalidOperationException(
                "Cancelamento com menos de 24 horas exige justificativa de ao menos 10 caracteres.");

        Status = StatusEnsaio.Cancelado;
        MotivoCancelamento = motivo ?? "Cancelado pelo fotógrafo";
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Remarcação ou correção de dados. Só ensaios ainda não realizados podem
    /// ser alterados; o conflito de agenda é verificado pelo serviço, que
    /// enxerga os demais ensaios do fotógrafo.
    /// </summary>
    public void Alterar(long clienteId, string titulo, DateTimeOffset dataHora,
                        int duracaoMinutos, string? local, decimal valor)
    {
        if (Status is not (StatusEnsaio.Agendado or StatusEnsaio.Confirmado))
            throw new InvalidOperationException(
                $"Ensaio em {Status} não pode ser alterado.");

        ArgumentException.ThrowIfNullOrWhiteSpace(titulo);
        ArgumentOutOfRangeException.ThrowIfNegative(valor);
        ArgumentOutOfRangeException.ThrowIfLessThan(duracaoMinutos, 15);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(duracaoMinutos, 1440);

        if (valor < TotalPago)
            throw new InvalidOperationException(
                "O novo valor não pode ser menor do que o total já pago.");

        ClienteId = clienteId;
        Titulo = titulo.Trim();
        DataHora = dataHora;
        DuracaoMinutos = duracaoMinutos;
        Local = local;
        Valor = valor;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Avanço manual do ciclo de vida: Confirmado, Realizado ou Entregue,
    /// sempre pelo grafo de transições. O cancelamento tem regra própria.
    /// </summary>
    public void AvancarPara(StatusEnsaio destino)
    {
        if (destino is StatusEnsaio.Cancelado)
            throw new InvalidOperationException("Use o cancelamento, que exige as regras de prazo.");

        if (!PodeTransitarPara(destino))
            throw new InvalidOperationException(
                $"Ensaio em {Status} não pode passar para {destino}.");

        Status = destino;
        AtualizadoEm = DateTimeOffset.UtcNow;
    }

    /// <summary>Contrato assinado e dinheiro recebido são histórico: cancela-se, não se apaga.</summary>
    public void GarantirQuePodeSerExcluido()
    {
        if (Contrato?.Status is StatusContrato.Assinado)
            throw new InvalidOperationException(
                "Ensaio com contrato assinado não pode ser excluído. Use o cancelamento.");

        if (_pagamentos.Any(p => p.Status is not StatusPagamento.Pendente))
            throw new InvalidOperationException(
                "Ensaio com pagamento registrado não pode ser excluído. Use o cancelamento.");
    }

    /// <summary>Novo link público da galeria; o anterior deixa de valer.</summary>
    public void DefinirLinkGaleria(string token, DateTimeOffset expiraEm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        GaleriaToken = token;
        GaleriaTokenExpiraEm = expiraEm;
    }

    public void RevogarLinkGaleria()
    {
        GaleriaToken = null;
        GaleriaTokenExpiraEm = null;
    }

    /// <summary>Pagamento pendente recebido: passa a contar como pago.</summary>
    public void ConfirmarPagamento(long pagamentoId, DateOnly data)
    {
        var pagamento = _pagamentos.FirstOrDefault(p => p.Id == pagamentoId)
            ?? throw new InvalidOperationException("Pagamento não pertence a este ensaio.");

        if (pagamento.Valor > SaldoDevedor)
            throw new InvalidOperationException("O valor excede o saldo devedor do ensaio.");

        pagamento.Confirmar(data);

        if (SituacaoFinanceira is StatusPagamento.Pago && PodeTransitarPara(StatusEnsaio.Confirmado))
            Confirmar();
    }

    public void RegistrarPagamento(Pagamento pagamento)
    {
        ArgumentNullException.ThrowIfNull(pagamento);

        if (Status is StatusEnsaio.Cancelado)
            throw new InvalidOperationException(
                "Não é permitido registrar pagamento em ensaio cancelado.");

        _pagamentos.Add(pagamento);

        if (SituacaoFinanceira is StatusPagamento.Pago &&
            PodeTransitarPara(StatusEnsaio.Confirmado))
        {
            Confirmar();
        }
    }
}

public sealed class Pagamento
{
    public long Id { get; private set; }
    public long EnsaioId { get; private set; }
    public decimal Valor { get; private set; }
    public MetodoPagamento Metodo { get; private set; }
    public StatusPagamento Status { get; private set; }
    public DateOnly? DataPagamento { get; private set; }
    public Guid ChaveIdempotencia { get; private set; }

    private Pagamento() { }

    public Pagamento(long ensaioId, decimal valor, MetodoPagamento metodo,
                     Guid chaveIdempotencia,
                     StatusPagamento status = StatusPagamento.Pago,
                     DateOnly? dataPagamento = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);

        if (status is not (StatusPagamento.Pago or StatusPagamento.Pendente))
            throw new ArgumentException("Um lançamento nasce pago ou pendente.", nameof(status));

        EnsaioId = ensaioId;
        Valor = valor;
        Metodo = metodo;
        ChaveIdempotencia = chaveIdempotencia;
        Status = status;

        // Mesma regra da restrição ck_pagamentos_data: pago exige data.
        DataPagamento = status is StatusPagamento.Pago
            ? dataPagamento ?? DateOnly.FromDateTime(DateTime.UtcNow)
            : dataPagamento;
    }

    public void Confirmar(DateOnly data)
    {
        if (Status is not StatusPagamento.Pendente)
            throw new InvalidOperationException($"Pagamento em {Status} não pode ser confirmado.");

        Status = StatusPagamento.Pago;
        DataPagamento = data;
    }
}
