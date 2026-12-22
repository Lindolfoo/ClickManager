using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

public interface IPortfolioService
{
    Task<IReadOnlyList<ImagemPortfolio>> ListarAsync(long fotografoId, CancellationToken ct);
    Task<ImagemPortfolio> AdicionarAsync(long fotografoId, Stream conteudo, string extensao, CancellationToken ct);
    Task RemoverAsync(long fotografoId, long imagemId, CancellationToken ct);
    Task ReordenarAsync(long fotografoId, IReadOnlyList<long> ids, CancellationToken ct);
}

public sealed class PortfolioService(AppDbContext contexto, IArmazenamento armazenamento) : IPortfolioService
{
    public async Task<IReadOnlyList<ImagemPortfolio>> ListarAsync(long fotografoId, CancellationToken ct) =>
        await contexto.ImagensPortfolio.AsNoTracking()
            .Where(i => i.FotografoId == fotografoId)
            .OrderBy(i => i.Ordem).ThenBy(i => i.Id)
            .ToListAsync(ct);

    public async Task<ImagemPortfolio> AdicionarAsync(
        long fotografoId, Stream conteudo, string extensao, CancellationToken ct)
    {
        var (nome, tamanho) = await armazenamento.GravarAsync(
            Armazenamento.Portfolio, fotografoId, conteudo, extensao, ct);

        var ordem = (await contexto.ImagensPortfolio
            .Where(i => i.FotografoId == fotografoId)
            .MaxAsync(i => (int?)i.Ordem, ct) ?? -1) + 1;

        var imagem = new ImagemPortfolio(fotografoId, nome,
            IArmazenamento.Url(Armazenamento.Portfolio, fotografoId, nome), ordem, tamanho);

        contexto.ImagensPortfolio.Add(imagem);
        await contexto.SaveChangesAsync(ct);
        return imagem;
    }

    public async Task RemoverAsync(long fotografoId, long imagemId, CancellationToken ct)
    {
        var imagem = await contexto.ImagensPortfolio
            .FirstOrDefaultAsync(i => i.Id == imagemId && i.FotografoId == fotografoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Imagem");

        contexto.ImagensPortfolio.Remove(imagem);
        await contexto.SaveChangesAsync(ct);

        armazenamento.Remover(Armazenamento.Portfolio, fotografoId, imagem.NomeArquivo);
    }

    /// <summary>
    /// Recebe a lista completa na ordem desejada. Lista parcial é recusada: ela
    /// indica que o portfólio mudou em outra aba ou aparelho.
    /// </summary>
    public async Task ReordenarAsync(long fotografoId, IReadOnlyList<long> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var imagens = await contexto.ImagensPortfolio
            .Where(i => i.FotografoId == fotografoId)
            .ToDictionaryAsync(i => i.Id, ct);

        if (ids.Count != imagens.Count || !imagens.Keys.ToHashSet().SetEquals(ids))
            throw RegraNegocioException.Conflito("O portfólio mudou. Atualize a página e tente de novo.");

        for (var posicao = 0; posicao < ids.Count; posicao++)
            imagens[ids[posicao]].DefinirOrdem(posicao);

        await contexto.SaveChangesAsync(ct);
    }
}
