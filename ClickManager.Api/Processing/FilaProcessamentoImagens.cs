using System.Threading.Channels;

namespace ClickManager.Api.Processing;

/// <summary>Tarefa de processamento de uma imagem enviada à galeria.</summary>
public sealed record ProcessarImagemJob(
    Guid Id,
    long EnsaioId,
    long FotografoId,
    string NomeArquivo,
    long TamanhoBytes);

/// <summary>Resultado de uma tentativa de enfileiramento.</summary>
public enum ResultadoEnfileiramento
{
    Aceito,
    Rejeitado
}

public interface IFilaImagens
{
    ResultadoEnfileiramento TentarEnfileirar(ProcessarImagemJob job);
    IAsyncEnumerable<ProcessarImagemJob> LerTudoAsync(CancellationToken ct);
    void Concluir();
    MetricasFila Metricas { get; }
}

public sealed record MetricasFila(
    long Aceitos,
    long Rejeitados,
    long Processados,
    long Falhos,
    int ProfundidadeAtual);

/// <summary>
/// Fila limitada de processamento de imagens.
/// </summary>
/// <remarks>
/// A capacidade é limitada de propósito. Uma fila ilimitada apenas desloca o
/// problema: sob carga, a memória cresce até o processo ser encerrado pelo
/// sistema operacional, e o usuário descobre a falha tarde demais. Com limite,
/// a rejeição é imediata, explícita e visível nas métricas.
/// </remarks>
public sealed class FilaImagens : IFilaImagens
{
    private readonly Channel<ProcessarImagemJob> _canal;
    private long _aceitos;
    private long _rejeitados;
    private long _processados;
    private long _falhos;

    public FilaImagens(int capacidade = 500)
    {
        // DropWrite recusaria em silêncio; a escolha por Wait com TryWrite
        // torna a rejeição explícita e devolve resposta HTTP definida.
        _canal = Channel.CreateBounded<ProcessarImagemJob>(
            new BoundedChannelOptions(capacidade)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = false,
                SingleWriter = false
            });
    }

    public MetricasFila Metricas => new(
        Interlocked.Read(ref _aceitos),
        Interlocked.Read(ref _rejeitados),
        Interlocked.Read(ref _processados),
        Interlocked.Read(ref _falhos),
        _canal.Reader.Count);

    /// <summary>
    /// Escrita não bloqueante. Se a fila está cheia, a requisição recebe
    /// resposta imediata em vez de ficar pendurada consumindo uma conexão.
    /// </summary>
    public ResultadoEnfileiramento TentarEnfileirar(ProcessarImagemJob job)
    {
        if (_canal.Writer.TryWrite(job))
        {
            Interlocked.Increment(ref _aceitos);
            return ResultadoEnfileiramento.Aceito;
        }

        Interlocked.Increment(ref _rejeitados);
        return ResultadoEnfileiramento.Rejeitado;
    }

    public IAsyncEnumerable<ProcessarImagemJob> LerTudoAsync(CancellationToken ct) =>
        _canal.Reader.ReadAllAsync(ct);

    public void Concluir() => _canal.Writer.TryComplete();

    internal void RegistrarProcessado() => Interlocked.Increment(ref _processados);
    internal void RegistrarFalha() => Interlocked.Increment(ref _falhos);
}

/// <summary>
/// Consumidor da fila de imagens, executado como serviço em segundo plano.
/// </summary>
public sealed class ProcessadorImagens(
    IFilaImagens fila,
    IServiceScopeFactory escopos,
    ILogger<ProcessadorImagens> log) : BackgroundService
{
    /// <summary>
    /// Teto de concorrência na persistência. O valor acompanha o conjunto de
    /// conexões do banco: elevar o paralelismo além dele não aumenta a vazão,
    /// apenas transfere a espera da aplicação para o banco, onde ela custa
    /// mais caro e é menos visível.
    /// </summary>
    private readonly SemaphoreSlim _limitePersistencia = new(8, 8);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in fila.LerTudoAsync(stoppingToken))
        {
            await _limitePersistencia.WaitAsync(stoppingToken);

            try
            {
                // Escopo próprio por item: o contexto de dados é registrado
                // como scoped e não pode ser compartilhado entre itens
                // processados em paralelo.
                using var escopo = escopos.CreateScope();

                var servico = escopo.ServiceProvider
                                    .GetRequiredService<IProcessamentoImagem>();

                await servico.ProcessarAsync(job, stoppingToken);

                (fila as FilaImagens)?.RegistrarProcessado();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Encerramento solicitado: sai do laço sem registrar falha.
                break;
            }
            catch (Exception ex)
            {
                (fila as FilaImagens)?.RegistrarFalha();

                // A falha de um item não derruba o consumidor; o identificador
                // é preservado para que o caso seja investigável.
                log.LogError(ex, "Falha ao processar imagem {JobId} do ensaio {EnsaioId}",
                             job.Id, job.EnsaioId);
            }
            finally
            {
                // Liberação em finally: uma exceção não pode consumir um slot
                // permanentemente, sob pena de a concorrência cair a zero.
                _limitePersistencia.Release();
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // Encerramento coordenado: deixa de aceitar novos itens e drena o que
        // já foi aceito, para não perder trabalho confirmado ao usuário.
        fila.Concluir();
        await base.StopAsync(cancellationToken);
    }
}

public interface IProcessamentoImagem
{
    Task ProcessarAsync(ProcessarImagemJob job, CancellationToken ct);
}
