using System.Globalization;
using ClickManager.Contracts.Responses;

namespace ClickManager.Mobile.Services;

public interface IGaleriaService
{
    Task<Resultado<object>> EnviarAsync(long ensaioId, FileResult imagem, CancellationToken ct = default);
    Task<Resultado<List<ImagemGaleriaResponse>>> ListarAsync(long ensaioId);
    Task<Resultado<object>> RemoverAsync(long imagemId);
    Task<Resultado<LinkGaleriaResponse>> ObterLinkAsync(long ensaioId);
}

/// <summary>Galeria de entrega de um ensaio: envio, consulta, remoção e compartilhamento.</summary>
public sealed class GaleriaService(IApiClient api) : IGaleriaService
{
    public async Task<Resultado<object>> EnviarAsync(
        long ensaioId, FileResult imagem, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(imagem);

        await using var conteudo = await imagem.OpenReadAsync();
        var recurso = string.Create(CultureInfo.InvariantCulture,
                                    $"api/v2/ensaios/{ensaioId}/imagens");

        return await api.EnviarArquivoAsync(recurso, conteudo, imagem.FileName, ct);
    }

    public Task<Resultado<List<ImagemGaleriaResponse>>> ListarAsync(long ensaioId) =>
        api.ObterAsync<List<ImagemGaleriaResponse>>(
            string.Create(CultureInfo.InvariantCulture, $"api/galeria/{ensaioId}"));

    public Task<Resultado<object>> RemoverAsync(long imagemId) =>
        api.ExecutarAsync(HttpMethod.Delete,
            string.Create(CultureInfo.InvariantCulture, $"api/galeria/imagens/{imagemId}"));

    /// <summary>
    /// Endereço público da galeria, assinado pelo servidor. O aplicativo apenas
    /// o repassa à folha de compartilhamento do sistema operacional.
    /// </summary>
    /// <remarks>POST devolve o link vigente ou cria um, se ainda não houver.</remarks>
    public Task<Resultado<LinkGaleriaResponse>> ObterLinkAsync(long ensaioId) =>
        api.EnviarAsync<object, LinkGaleriaResponse>(
            string.Create(CultureInfo.InvariantCulture, $"api/galeria/{ensaioId}/link"), new { });
}
