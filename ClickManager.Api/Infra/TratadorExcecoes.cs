using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClickManager.Api.Infra;

/// <summary>
/// Violação de regra de negócio detectada por um serviço, com o código HTTP
/// que melhor a descreve (409 para conflito, 422 para regra, 404, 403...).
/// </summary>
public sealed class RegraNegocioException(string mensagem, int status = StatusCodes.Status422UnprocessableEntity)
    : Exception(mensagem)
{
    public int Status { get; } = status;

    public static RegraNegocioException NaoEncontrado(string recurso) =>
        new($"{recurso} não encontrado.", StatusCodes.Status404NotFound);

    public static RegraNegocioException Conflito(string mensagem) =>
        new(mensagem, StatusCodes.Status409Conflict);
}

/// <summary>
/// Converte em ProblemDetails, com mensagem legível, as recusas vindas das três
/// camadas de regra: serviço, domínio e banco (gatilhos e restrições).
/// O aplicativo exibe o campo <c>detail</c> diretamente ao fotógrafo.
/// </summary>
public sealed class TratadorExcecoes(IProblemDetailsService problemas) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var traducao = Traduzir(exception);
        if (traducao is null)
            return false;   // falha inesperada: segue para o 500 padrão

        var (status, titulo, detalhe) = traducao.Value;
        httpContext.Response.StatusCode = status;

        return await problemas.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = { Status = status, Title = titulo, Detail = detalhe },
        });
    }

    private static (int Status, string Titulo, string Detalhe)? Traduzir(Exception excecao)
    {
        if (excecao is RegraNegocioException regra)
            return (regra.Status, "Operação não permitida.", regra.Message);

        // Regras do domínio: só as lançadas pelas próprias entidades, para
        // não mascarar como 422 uma falha interna do framework.
        var origem = excecao.TargetSite?.DeclaringType?.Namespace ?? string.Empty;
        if (origem.StartsWith("ClickManager.Api.Domain", StringComparison.Ordinal))
        {
            return excecao switch
            {
                InvalidOperationException => (StatusCodes.Status422UnprocessableEntity,
                                              "Operação não permitida.", excecao.Message),
                ArgumentException => (StatusCodes.Status400BadRequest,
                                      "Dados inválidos.", excecao.Message),
                _ => null,
            };
        }

        // Regras do banco: o gatilho ou a restrição recusou a escrita.
        var pg = excecao as PostgresException
                 ?? (excecao as DbUpdateException)?.InnerException as PostgresException;

        if (pg is not null)
        {
            var status = pg.SqlState switch
            {
                PostgresErrorCodes.UniqueViolation => StatusCodes.Status409Conflict,
                PostgresErrorCodes.InsufficientPrivilege => StatusCodes.Status403Forbidden,
                PostgresErrorCodes.ForeignKeyViolation => StatusCodes.Status409Conflict,
                _ => StatusCodes.Status422UnprocessableEntity,
            };

            return (status, "Operação recusada pelo banco de dados.", pg.MessageText);
        }

        return null;
    }
}
