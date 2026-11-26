using System.Text.RegularExpressions;
using Asp.Versioning;
using Asp.Versioning.ApiExplorer;
using Microsoft.AspNetCore.Mvc;

namespace ClickManager.Api.Composition;

/// <summary>
/// Recusa com 400 uma versão de API inexistente informada no caminho.
/// </summary>
/// <remarks>
/// Com versionamento por segmento de URL, a biblioteca de versionamento trata
/// versão desconhecida como rota inexistente (404). Para o cliente, porém, a
/// diferença importa: 404 sugere recurso removido, enquanto 400 informa que a
/// versão pedida não existe e anuncia as que existem.
/// </remarks>
public sealed partial class RecusaVersaoNaoSuportada(
    RequestDelegate proximo, IApiVersionDescriptionProvider versoes)
{
    [GeneratedRegex(@"^/api/v(?<versao>[^/]+)(/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CaminhoVersionado();

    public async Task InvokeAsync(HttpContext contexto)
    {
        var caminho = contexto.Request.Path.Value ?? string.Empty;
        var correspondencia = CaminhoVersionado().Match(caminho);

        if (correspondencia.Success)
        {
            var suportadas = versoes.ApiVersionDescriptions.Select(d => d.ApiVersion).ToList();
            var valida = ApiVersionParser.Default.TryParse(
                correspondencia.Groups["versao"].Value, out var pedida);

            if (!valida || !suportadas.Contains(pedida!))
            {
                var anunciadas = string.Join(", ", suportadas.Select(v => v.ToString()));
                contexto.Response.Headers["api-supported-versions"] = anunciadas;

                await Results.Problem(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Versão de API não suportada.",
                    Detail = $"A versão '{correspondencia.Groups["versao"].Value}' não existe. Versões disponíveis: {anunciadas}.",
                    Extensions = { ["code"] = "UnsupportedApiVersion" },
                }).ExecuteAsync(contexto);
                return;
            }
        }

        await proximo(contexto);
    }
}
