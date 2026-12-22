using Asp.Versioning;
using ClickManager.Api.Processing;
using ClickManager.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using System.Security.Claims;

namespace ClickManager.Api.Controllers.V2;

/// <summary>
/// Envio de imagens à galeria de um ensaio.
/// </summary>
/// <remarks>
/// A requisição apenas grava o arquivo e o entrega à fila limitada descrita na
/// seção 5.9; o processamento ocorre em segundo plano. Por isso a resposta de
/// sucesso é 202, e não 201: o recurso foi aceito, mas ainda não existe.
/// </remarks>
[ApiController]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/ensaios/{ensaioId:long}/imagens")]
[Authorize]
public sealed class GaleriaV2Controller(
    IEnsaioService ensaios,
    IFilaImagens fila,
    IWebHostEnvironment ambiente,
    ILogger<GaleriaV2Controller> log) : ControllerBase
{
    private const long TamanhoMaximo = 20 * 1024 * 1024;
    private static readonly string[] Extensoes = [".jpg", ".jpeg", ".png", ".heic", ".webp"];

    private long FotografoId =>
        long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);

    [HttpPost]
    [RequestSizeLimit(TamanhoMaximo)]
    public async Task<IActionResult> Enviar(long ensaioId, IFormFile arquivo, CancellationToken ct)
    {
        // Titularidade antes de qualquer gravação: um ensaio de outro
        // assinante responde como inexistente, sem revelar que existe.
        if (await ensaios.ObterPorIdAsync(FotografoId, ensaioId, ct) is null)
            return NotFound();

        if (arquivo is null || arquivo.Length == 0)
            return Problem(detail: "Nenhum arquivo foi enviado.",
                           statusCode: StatusCodes.Status400BadRequest);

        var extensao = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (!Extensoes.Contains(extensao))
            return Problem(detail: "Formato de imagem não aceito.",
                           statusCode: StatusCodes.Status400BadRequest);

        // O nome enviado pelo cliente nunca compõe o caminho: impede que um
        // nome como "../../x" escreva fora da pasta da galeria.
        var nomeArquivo = $"{Guid.NewGuid():N}{extensao}";
        var pasta = Path.Combine(ambiente.ContentRootPath, "armazenamento", "galerias",
                                 ensaioId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(pasta);
        var caminho = Path.Combine(pasta, nomeArquivo);

        await using (var origem = arquivo.OpenReadStream())
        await using (var destino = System.IO.File.Create(caminho))
        {
            // Cópia e resumo em blocos sucessivos (seção 5.11).
            await ResumoDeArquivo.CopiarECalcularAsync(origem, destino, ct);
        }

        var job = new ProcessarImagemJob(Guid.NewGuid(), ensaioId, FotografoId,
                                         nomeArquivo, arquivo.Length);

        if (fila.TentarEnfileirar(job) is ResultadoEnfileiramento.Rejeitado)
        {
            // Fila cheia: recusa imediata e explícita, com indicação de quando
            // tentar de novo. O arquivo recusado não fica ocupando disco.
            System.IO.File.Delete(caminho);
            log.LogWarning("Fila de imagens cheia; envio do ensaio {EnsaioId} recusado.", ensaioId);
            Response.Headers.RetryAfter = "30";
            return Problem(detail: "O servidor está processando muitas imagens. Tente novamente em instantes.",
                           statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Accepted(new { job.Id, ensaioId, nomeArquivo });
    }
}
