using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Hubs;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Processing;

/// <summary>
/// Persistência de uma imagem processada e aviso ao cliente conectado.
/// </summary>
/// <remarks>
/// <para>
/// O consumidor da fila cria um escopo próprio por item antes de resolver
/// este serviço, de modo que cada imagem recebe a sua instância do contexto
/// de dados. Compartilhar uma única instância entre itens processados em
/// paralelo produziria corrupção de estado, porque o contexto mantém
/// rastreamento de mudanças e não é seguro para uso concorrente.
/// </para>
/// <para>
/// A ordem entre gravar e notificar não é indiferente. A publicação do evento
/// ocorre depois da confirmação da escrita: avisar antes produziria uma
/// interface que exibe uma imagem cuja gravação ainda pode falhar.
/// </para>
/// </remarks>
public sealed class ProcessamentoImagem(
    AppDbContext contexto,
    INotificadorEnsaios notificador,
    ILogger<ProcessamentoImagem> log) : IProcessamentoImagem
{
    public async Task ProcessarAsync(ProcessarImagemJob job, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(job);

        // Titularidade verificada no servidor: o identificador do fotógrafo
        // vem do token, e o ensaio precisa pertencer a ele. Sem esta
        // verificação, bastaria informar o identificador de outro assinante
        // para gravar na galeria alheia.
        var pertence = await contexto.Ensaios
            .AsNoTracking()
            .AnyAsync(e => e.Id == job.EnsaioId && e.FotografoId == job.FotografoId, ct);

        if (!pertence)
        {
            log.LogWarning(
                "Imagem {JobId} descartada: ensaio {EnsaioId} não pertence ao fotógrafo {FotografoId}.",
                job.Id, job.EnsaioId, job.FotografoId);
            return;
        }

        // A chave de idempotência da imagem é o nome do arquivo dentro do
        // ensaio: o reenvio de um item já gravado não produz duplicata.
        var jaGravada = await contexto.ImagensGaleria
            .AsNoTracking()
            .AnyAsync(i => i.EnsaioId == job.EnsaioId
                        && i.NomeArquivo == job.NomeArquivo, ct);

        if (jaGravada)
        {
            log.LogInformation("Imagem {NomeArquivo} já constava do ensaio {EnsaioId}.",
                               job.NomeArquivo, job.EnsaioId);
            return;
        }

        var ordem = await contexto.ImagensGaleria
            .Where(i => i.EnsaioId == job.EnsaioId)
            .CountAsync(ct);

        contexto.ImagensGaleria.Add(new ImagemGaleria(
            ensaioId: job.EnsaioId,
            nomeArquivo: job.NomeArquivo,
            url: $"/galerias/{job.EnsaioId}/{job.NomeArquivo}",
            ordem: ordem,
            tamanhoBytes: job.TamanhoBytes > 0 ? job.TamanhoBytes : null,
            textoAlt: null));

        await contexto.SaveChangesAsync(ct);

        var total = ordem + 1;

        await notificador.NotificarImagemAsync(
            job.FotografoId,
            new ImagemProcessadaEvento(job.EnsaioId, total, total, DateTimeOffset.UtcNow));
    }
}
